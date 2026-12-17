using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Awam.Core;

/// <summary>
/// Per-process IPv4/IPv6 TCP+UDP byte attribution from a private ETW kernel-network session. The ETW consumer runs
/// on a dedicated below-normal thread; events accumulate locally and are flushed to a small shared map on buffer
/// boundaries or every 256 events, so high packet rates never take a per-packet lock. Sampling only drains the
/// shared map once per tick. If the platform refuses ETW rights, the sampler degrades to unavailable (zero rates)
/// without affecting any other process metrics.
/// </summary>
internal sealed unsafe class KernelNetworkSampler : IDisposable
{
    const uint ErrorSuccess = 0;
    const uint ErrorAlreadyExists = 183;
    const uint EventTraceRealtimeMode = 0x00000100;
    const uint EventTraceSystemLoggerMode = 0x02000000;
    const uint EventTraceFlagNetworkTcpIp = 0x00010000;
    const uint WnodeFlagTracedGuid = 0x00020000;
    const uint ProcessTraceModeRealtime = 0x00000100;
    const uint ProcessTraceModeEventRecord = 0x10000000;
    const uint EventControlCodeEnableProvider = 5;
    const byte TraceLevelInformation = 4;
    const uint EventTraceControlStop = 1;
    const ulong InvalidTrace = ulong.MaxValue;
    const int LocalFlushBatch = 256;

    static readonly Guid KernelNetworkProvider = new("7dd42a49-5329-4832-8dfd-43d979153a88");
    static readonly Guid TcpIpProvider = new("9a280ac0-c8e0-11d1-84e2-00c04fb998a2");
    static readonly Guid UdpIpProvider = new("bf3a50c5-a9c9-4988-a005-2df0b7c80f80");
    static int s_nextInstance;

    readonly string _sessionName;
    readonly int _instanceId;
    readonly object _gate = new();
    readonly Dictionary<int, Counters> _shared = new(128);
    readonly Dictionary<uint, Counters> _local = new(128);
    GCHandle _contextHandle;
    IntPtr _loggerNamePtr;
    ulong _session;
    ulong _trace;
    Thread? _consumer;
    int _pendingEvents;
    volatile bool _active;
    bool _disposed;

    struct Counters
    {
        public long Sent;
        public long Recv;
    }

    public KernelNetworkSampler()
    {
        _instanceId = Interlocked.Increment(ref s_nextInstance);
        _sessionName = _instanceId == 1 ? "Awam.Network" : "Awam.Network." + _instanceId;
        if (!TryStart(Source.System) && !TryStart(Source.Manifest))
        {
            _session = 0;
            _trace = 0;
            return;
        }
        _active = true;
    }

    public bool IsActive => _active;
    public string? StartError { get; private set; }
    public string SessionName => _sessionName;

    enum Source
    {
        System,
        Manifest,
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WnodeHeader
    {
        public uint BufferSize;
        public uint ProviderId;
        public ulong HistoricalContext;
        public long TimeStamp;
        public Guid Guid;
        public uint ClientContext;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct EventTraceProperties
    {
        public WnodeHeader Wnode;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct EventTraceLogfile
    {
        public IntPtr LogFileName;
        public IntPtr LoggerName;
        public long CurrentTime;
        public uint BuffersRead;
        public uint ProcessTraceMode;
        public fixed byte CurrentEvent[88];
        public fixed byte LogfileHeader[280];
        public IntPtr BufferCallback;
        public uint BufferSize;
        public uint Filled;
        public uint EventsLost;
        public IntPtr EventRecordCallback;
        public uint IsKernelTrace;
        public IntPtr Context;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern uint ControlTraceW(ulong sessionHandle, string? sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern uint EnableTraceEx2(ulong traceHandle, ref Guid providerId, uint controlCode, byte level,
        ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern ulong OpenTraceW(ref EventTraceLogfile logfile);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern uint ProcessTrace(ulong* handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern uint CloseTrace(ulong traceHandle);

    IntPtr AllocateProperties(string sessionName, Source source)
    {
        int nameChars = Math.Max(1024, sessionName.Length + 1);
        int size = Marshal.SizeOf<EventTraceProperties>() + nameChars * 2;
        IntPtr raw = Marshal.AllocHGlobal(size);
        var bytes = new Span<byte>((void*)raw, size);
        bytes.Clear();
        var props = new EventTraceProperties
        {
            BufferSize = 64,
            FlushTimer = 1,
            MinimumBuffers = (uint)Math.Clamp(Environment.ProcessorCount / 2, 8, 32),
            MaximumBuffers = (uint)Math.Clamp(Environment.ProcessorCount * 2, 64, 256),
            LoggerNameOffset = (uint)Marshal.SizeOf<EventTraceProperties>(),
            LogFileMode = EventTraceRealtimeMode,
        };
        props.Wnode.BufferSize = (uint)size;
        props.Wnode.Flags = WnodeFlagTracedGuid;
        props.Wnode.ClientContext = 1; // QPC timestamps; prevents kernel time conversion allocation
        if (source == Source.System)
        {
            props.Wnode.Guid = Guid.NewGuid();
            props.LogFileMode |= EventTraceSystemLoggerMode;
            props.EnableFlags = EventTraceFlagNetworkTcpIp;
        }
        *(EventTraceProperties*)raw = props;
        char* dst = (char*)(raw + props.LoggerNameOffset);
        sessionName.AsSpan().CopyTo(new Span<char>(dst, sessionName.Length));
        dst[sessionName.Length] = '\0';
        return raw;
    }

    void StopSessionByName(string sessionName)
    {
        IntPtr props = AllocateProperties(sessionName, Source.Manifest);
        try { _ = ControlTraceW(0, sessionName, props, EventTraceControlStop); }
        finally { Marshal.FreeHGlobal(props); }
    }

    bool TryStart(Source source)
    {
        IntPtr props = IntPtr.Zero;
        ulong session = 0;
        try
        {
            props = AllocateProperties(_sessionName, source);
            uint status = StartTraceW(out session, _sessionName, props);
            if (status == ErrorAlreadyExists)
            {
                Marshal.FreeHGlobal(props);
                props = IntPtr.Zero;
                StopSessionByName(_sessionName);
                props = AllocateProperties(_sessionName, source);
                status = StartTraceW(out session, _sessionName, props);
            }
            if (status != ErrorSuccess)
            {
                StartError = $"StartTrace({source}): {status}";
                return false;
            }
            if (source == Source.Manifest)
            {
                Guid provider = KernelNetworkProvider;
                uint enabled = EnableTraceEx2(session, ref provider, EventControlCodeEnableProvider, TraceLevelInformation,
                    0x10 | 0x20, 0, 0, IntPtr.Zero);
                if (enabled != ErrorSuccess)
                {
                    StartError = $"EnableTraceEx2: {enabled}";
                    StopSessionByName(_sessionName);
                    return false;
                }
            }
            _session = session;
        }
        finally
        {
            if (props != IntPtr.Zero) Marshal.FreeHGlobal(props);
        }

        IntPtr logger = Marshal.StringToHGlobalUni(_sessionName);
        _loggerNamePtr = logger;
        _contextHandle = GCHandle.Alloc(this);
        var logfile = new EventTraceLogfile
        {
            LoggerName = logger,
            ProcessTraceMode = ProcessTraceModeRealtime | ProcessTraceModeEventRecord,
            BufferCallback = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&OnBuffer,
            EventRecordCallback = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, void>)&OnEvent,
            Context = GCHandle.ToIntPtr(_contextHandle),
        };
        ulong trace = OpenTraceW(ref logfile);
        if (trace == 0 || trace == InvalidTrace)
        {
            int err = Marshal.GetLastWin32Error();
            StartError = $"OpenTraceW: {err}";
            StopSessionByName(_sessionName);
            _contextHandle.Free();
            Marshal.FreeHGlobal(_loggerNamePtr);
            _loggerNamePtr = IntPtr.Zero;
            _session = 0;
            return false;
        }
        _trace = trace;
        ulong handleCopy = trace;
        _consumer = new Thread(() => ConsumerLoop(handleCopy))
        {
            IsBackground = true,
            Name = "Awam.KernelNetwork",
            Priority = ThreadPriority.BelowNormal,
        };
        _consumer.Start();
        return true;
    }

    void ConsumerLoop(ulong traceHandle)
    {
        try
        {
            ulong local = traceHandle;
            _ = ProcessTrace(&local, 1, IntPtr.Zero, IntPtr.Zero);
        }
        catch
        {
            // ETW consumer failures degrade to no per-process network data.
        }
        try { FlushLocal(); } catch { }
        _active = false;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void OnEvent(IntPtr record)
    {
        if (record == IntPtr.Zero) return;
        byte* r = (byte*)record;
        IntPtr ctx = *(IntPtr*)(r + 104); // EVENT_RECORD.UserContext
        if (ctx == IntPtr.Zero) return;
        var self = GCHandle.FromIntPtr(ctx).Target as KernelNetworkSampler;
        if (self is null) return;
        ushort dataLength = *(ushort*)(r + 86); // EVENT_RECORD.UserDataLength
        IntPtr data = *(IntPtr*)(r + 96); // EVENT_RECORD.UserData
        if (dataLength < 8 || data == IntPtr.Zero) return;
        Guid provider = *(Guid*)(r + 24); // EVENT_HEADER.ProviderId
        ushort id = *(ushort*)(r + 40); // EVENT_DESCRIPTOR.Id
        byte version = *(byte*)(r + 42);
        byte opcode = *(byte*)(r + 45);
        bool? sent = Direction(provider, id, opcode, version);
        if (sent is null) return;
        uint pid = *(uint*)data;
        uint size = *(uint*)(data + 4);
        if (pid == 0 || size == 0) return;
        self.Accumulate((int)pid, size, sent.Value);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static uint OnBuffer(IntPtr logfile)
    {
        if (logfile != IntPtr.Zero)
        {
            IntPtr ctx = *(IntPtr*)((byte*)logfile + 440); // EVENT_TRACE_LOGFILEW.Context
            if (ctx != IntPtr.Zero && GCHandle.FromIntPtr(ctx).Target is KernelNetworkSampler self)
            {
                try { self.FlushLocal(); } catch { }
            }
        }
        return 1; // continue processing
    }

    static bool? Direction(Guid provider, ushort id, byte opcode, byte version)
    {
        if (provider == KernelNetworkProvider)
        {
            return id switch
            {
                10 or 26 or 42 or 58 => true,
                11 or 27 or 43 or 59 => false,
                _ => null,
            };
        }
        // Microsoft-Windows-TCPIP / Microsoft-Windows-UDP-IP manifest events (fallback providers).
        if (version >= 2 && (provider == TcpIpProvider || provider == UdpIpProvider))
        {
            return opcode switch
            {
                10 or 26 => true,
                11 or 27 => false,
                _ => null,
            };
        }
        return null;
    }

    void Accumulate(int pid, uint size, bool sent)
    {
        uint key = (uint)pid;
        _local.TryGetValue(key, out Counters current);
        if (sent) current.Sent += size; else current.Recv += size;
        _local[key] = current;
        if (++_pendingEvents >= LocalFlushBatch) FlushLocal();
    }

    void FlushLocal()
    {
        if (_local.Count == 0)
        {
            _pendingEvents = 0;
            return;
        }
        lock (_gate)
        {
            foreach (var pair in _local)
            {
                int pid = (int)pair.Key;
                _shared.TryGetValue(pid, out Counters target);
                target.Sent += pair.Value.Sent;
                target.Recv += pair.Value.Recv;
                _shared[pid] = target;
            }
            _local.Clear();
            _pendingEvents = 0;
        }
    }

    /// <summary>Copies and clears byte deltas accumulated since the previous call. Called once per monitor tick.</summary>
    public void Drain(Dictionary<int, (long Sent, long Recv)> destination)
    {
        destination.Clear();
        if (!_active && _session == 0) return;
        lock (_gate)
        {
            foreach (var pair in _shared)
            {
                if (pair.Value.Sent == 0 && pair.Value.Recv == 0) continue;
                destination[pair.Key] = (pair.Value.Sent, pair.Value.Recv);
            }
            _shared.Clear();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _active = false;
        try
        {
            if (_session != 0) StopSessionByName(_sessionName);
            if (_trace != 0) _ = CloseTrace(_trace);
            _consumer?.Join(2000);
        }
        catch
        {
        }
        _consumer = null;
        _session = 0;
        _trace = 0;
        if (_contextHandle.IsAllocated) _contextHandle.Free();
        if (_loggerNamePtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_loggerNamePtr);
            _loggerNamePtr = IntPtr.Zero;
        }
    }
}
