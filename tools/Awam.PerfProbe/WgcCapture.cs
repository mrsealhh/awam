using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace Awam.PerfProbe;

/// <summary>
/// External Windows Graphics Capture observer for an arbitrary top-level HWND.
/// Streams composited window frames through Direct3D11CaptureFramePool.CreateFreeThreaded and additionally
/// detects visual content changes by copying each captured texture to a small GPU staging texture and hashing
/// a 2-pixel-stride grid. This provides both display composition cadence (WGC frames) and actual content-update
/// cadence (changed frames) without injecting into the target process.
/// </summary>
internal sealed class WgcWindowCapture : IDisposable
{
    const uint D3D11UsageStaging = 3;
    const uint D3D11CpuAccessRead = 0x20000;
    const uint DxgiFormatB8G8R8A8Unorm = 87;
    const uint D3D11MapRead = 1;

    readonly object _gate = new();
    readonly object _diffGate = new();
    readonly List<WgcFrameSample> _frames = new();
    IDirect3DDevice? _device;
    Direct3D11CaptureFramePool? _pool;
    GraphicsCaptureSession? _session;
    GraphicsCaptureItem? _item;
    IntPtr _d3dDevice;
    IntPtr _d3dContext;
    IntPtr _stagingTexture;
    int _stagingWidth;
    int _stagingHeight;
    uint _stagingFormat;
    uint _stagingMipLevels;
    uint _stagingArraySize;
    uint _stagingSampleCount;
    IntPtr _lastSourceTexture;
    GetDescDelegate? _getDesc;
    CreateTexture2DDelegate? _createTexture2D;
    CopyResourceDelegate? _copyResource;
    MapDelegate? _map;
    UnmapDelegate? _unmap;
    ulong _previousHash;
    bool _hasPrevious;
    bool _diffAvailable;
    string _diffError = "";
    bool _disposed;
    bool _started;

    public bool IsAvailable { get; private set; }
    public string Reason { get; private set; } = "";
    public bool ContentDiffAvailable => _diffAvailable && string.IsNullOrEmpty(_diffError);
    public string DiffError => _diffError;

    public WgcWindowCapture(long hwnd)
    {
        try
        {
            if (!GraphicsCaptureSession.IsSupported())
            {
                Reason = "Windows.Graphics.Capture is not supported in this environment.";
                return;
            }
            if (hwnd == 0) { Reason = "No valid target window handle."; return; }
            _item = CreateItemForWindow(new IntPtr(hwnd));
            _device = CreateD3DDevice(out _d3dDevice, out _d3dContext);
            _createTexture2D = GetVtableDelegate<CreateTexture2DDelegate>(_d3dDevice, 5);
            _copyResource = GetVtableDelegate<CopyResourceDelegate>(_d3dContext, 47);
            _map = GetVtableDelegate<MapDelegate>(_d3dContext, 14);
            _unmap = GetVtableDelegate<UnmapDelegate>(_d3dContext, 15);
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 4, _item.Size);
            _session = _pool.CreateCaptureSession(_item);
            _session.IsCursorCaptureEnabled = false;
            _pool.FrameArrived += OnFrameArrived;
            _session.StartCapture();
            _diffAvailable = true;
            _started = true;
            IsAvailable = true;
            Reason = "Windows.Graphics.Capture Direct3D11CaptureFramePool.CreateFreeThreaded; frames=Direct3D11CaptureFrame.SystemRelativeTime; contentChanged=full-frame pixel hash on staging texture.";
        }
        catch (Exception ex)
        {
            Reason = "WGC capture unavailable: " + ex.Message;
            Cleanup();
        }
    }

    void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        try
        {
            using Direct3D11CaptureFrame? frame = sender.TryGetNextFrame();
            if (frame is null) return;
            bool diffAvailable = false;
            bool changed = true;
            ulong hashValue = 0;
            int nonZeroPixels = 0;
            try
            {
                changed = DetectChange(frame, out diffAvailable, out hashValue, out nonZeroPixels);
            }
            catch (Exception ex)
            {
                lock (_diffGate)
                {
                    if (_diffError.Length == 0) _diffError = ex.Message;
                }
                diffAvailable = false;
                changed = true;
            }
            var sample = new WgcFrameSample
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                RelativeMs = frame.SystemRelativeTime.TotalMilliseconds,
                Width = frame.ContentSize.Width,
                Height = frame.ContentSize.Height,
                DiffAvailable = diffAvailable,
                Changed = changed,
                ContentHash = unchecked((long)hashValue),
                NonZeroPixels = nonZeroPixels,
            };
            lock (_gate) _frames.Add(sample);
        }
        catch { }
    }

    bool DetectChange(Direct3D11CaptureFrame frame, out bool diffAvailable, out ulong hashValue, out int nonZeroPixels)
    {
        diffAvailable = false;
        hashValue = 0;
        nonZeroPixels = 0;
        if (_d3dDevice == 0 || _d3dContext == 0 || _createTexture2D is null || _copyResource is null || _map is null || _unmap is null) return true;
        var surface = frame.Surface;
        if (surface is null) return true;
        var access = surface.As<IDirect3DDxgiInterfaceAccess>();
        Guid texIid = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        IntPtr texture = IntPtr.Zero;
        int hr;
        try { hr = access.GetInterface(ref texIid, out texture); }
        finally { if (Marshal.IsComObject(access)) Marshal.ReleaseComObject(access); }
        if (hr != 0 || texture == 0) return true;
        try
        {
            int w = frame.ContentSize.Width, h = frame.ContentSize.Height;
            if (w <= 0 || h <= 0) return true;
            lock (_diffGate)
            {
                if (texture != _lastSourceTexture || _getDesc is null)
                {
                    _getDesc = GetVtableDelegate<GetDescDelegate>(texture, 10);
                    _lastSourceTexture = texture;
                }
                _getDesc.Invoke(texture, out D3D11Texture2DDesc sourceDesc);
                if (!EnsureStaging(sourceDesc)) return true;
                _copyResource!.Invoke(_d3dContext, _stagingTexture, texture);
                hr = _map!.Invoke(_d3dContext, _stagingTexture, 0, D3D11MapRead, 0, out D3D11MappedSubresource mapped);
                if (hr != 0 || mapped.Data == IntPtr.Zero) return true;
                try
                {
                    ulong hash = HashSampledGrid(mapped, Math.Min(w, _stagingWidth), Math.Min(h, _stagingHeight), out nonZeroPixels);
                    hashValue = hash;
                    diffAvailable = true;
                    _diffAvailable = true;
                    if (!_hasPrevious)
                    {
                        _previousHash = hash;
                        _hasPrevious = true;
                        return true;
                    }
                    bool changed = hash != _previousHash;
                    _previousHash = hash;
                    return changed;
                }
                finally
                {
                    _unmap!.Invoke(_d3dContext, _stagingTexture, 0);
                }
            }
        }
        finally
        {
            Marshal.Release(texture);
        }
    }

    static unsafe ulong HashSampledGrid(D3D11MappedSubresource mapped, int width, int height, out int nonZeroPixels)
    {
        const int step = 1;
        byte* data = (byte*)mapped.Data;
        int rowPitch = (int)mapped.RowPitch;
        ulong hash = 14695981039346656037UL;
        int nonZero = 0;
        for (int y = 0; y < height; y += step)
        {
            uint* row = (uint*)(data + (long)y * rowPitch);
            int count = (width + step - 1) / step;
            for (int i = 0; i < count; i++)
            {
                int x = i * step;
                if (x >= width) break;
                uint pixel = row[x];
                if (pixel != 0) nonZero++;
                hash ^= pixel;
                hash *= 1099511628211UL;
            }
        }
        nonZeroPixels = nonZero;
        return hash;
    }

    bool EnsureStaging(D3D11Texture2DDesc source)
    {
        if (_stagingTexture != 0
            && _stagingWidth == (int)source.Width && _stagingHeight == (int)source.Height
            && _stagingFormat == source.Format && _stagingMipLevels == source.MipLevels
            && _stagingArraySize == source.ArraySize && _stagingSampleCount == source.SampleCount)
            return true;
        if (_stagingTexture != 0) { Marshal.Release(_stagingTexture); _stagingTexture = 0; }
        var desc = source;
        desc.Usage = D3D11UsageStaging;
        desc.BindFlags = 0;
        desc.CPUAccessFlags = D3D11CpuAccessRead;
        desc.MiscFlags = 0;
        int hr = _createTexture2D!.Invoke(_d3dDevice, ref desc, IntPtr.Zero, out _stagingTexture);
        if (hr != 0 || _stagingTexture == 0)
        {
            _stagingTexture = 0;
            throw new InvalidOperationException("ID3D11Device.CreateTexture2D staging failed HRESULT 0x" + hr.ToString("X8"));
        }
        _stagingWidth = (int)source.Width;
        _stagingHeight = (int)source.Height;
        _stagingFormat = source.Format;
        _stagingMipLevels = source.MipLevels;
        _stagingArraySize = source.ArraySize;
        _stagingSampleCount = source.SampleCount;
        _hasPrevious = false;
        return true;
    }

    public List<WgcFrameSample> GetFrames()
    {
        lock (_gate) return new List<WgcFrameSample>(_frames);
    }

    static T GetVtableDelegate<T>(IntPtr comObject, int slot) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comObject);
        IntPtr fn = Marshal.ReadIntPtr(vtable, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fn);
    }

    static GraphicsCaptureItem CreateItemForWindow(IntPtr hwnd)
    {
        Guid interopIid = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
        using IObjectReference factoryRef = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem", interopIid);
        IntPtr interop = factoryRef.ThisPtr;
        Guid itemIid = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        var createForWindow = Marshal.GetDelegateForFunctionPointer<CreateForWindowDelegate>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(interop), 3 * IntPtr.Size));
        int hr = createForWindow(interop, hwnd, ref itemIid, out IntPtr itemPtr);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        try { return GraphicsCaptureItem.FromAbi(itemPtr); }
        finally { Marshal.Release(itemPtr); }
    }

    static IDirect3DDevice CreateD3DDevice(out IntPtr d3dDevice, out IntPtr d3dContext)
    {
        uint hr = D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out d3dDevice, out _, out d3dContext);
        if (hr != 0)
        {
            d3dDevice = 0; d3dContext = 0;
            Marshal.ThrowExceptionForHR(unchecked((int)hr));
        }
        try
        {
            Guid dxgiIid = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
            Marshal.QueryInterface(d3dDevice, in dxgiIid, out IntPtr dxgi);
            try
            {
                hr = CreateDirect3D11DeviceFromDXGIDevice(dxgi, out IntPtr inspectable);
                if (hr != 0) Marshal.ThrowExceptionForHR(unchecked((int)hr));
                try { return MarshalInspectable<IDirect3DDevice>.FromAbi(inspectable); }
                finally { Marshal.Release(inspectable); }
            }
            finally { Marshal.Release(dxgi); }
        }
        catch
        {
            if (d3dContext != 0) Marshal.Release(d3dContext);
            if (d3dDevice != 0) Marshal.Release(d3dDevice);
            d3dDevice = 0; d3dContext = 0;
            throw;
        }
    }

    void Cleanup()
    {
        try { if (_pool is not null) _pool.FrameArrived -= OnFrameArrived; } catch { }
        try { if (_started) _session?.Dispose(); } catch { }
        try { _pool?.Dispose(); } catch { }
        try { _session?.Dispose(); } catch { }
        try { _device?.Dispose(); } catch { }
        if (_stagingTexture != 0) { try { Marshal.Release(_stagingTexture); } catch { } _stagingTexture = 0; }
        if (_d3dContext != 0) { try { Marshal.Release(_d3dContext); } catch { } _d3dContext = 0; }
        if (_d3dDevice != 0) { try { Marshal.Release(_d3dDevice); } catch { } _d3dDevice = 0; }
        _pool = null; _session = null; _device = null; _item = null;
        _createTexture2D = null; _copyResource = null; _map = null; _unmap = null;
        _started = false;
        IsAvailable = false;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Cleanup();
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")]
    interface IDirect3DDxgiInterfaceAccess
    {
        [PreserveSig] int GetInterface(ref Guid iid, out IntPtr ppv);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D3D11Texture2DDesc
    {
        public uint Width, Height, MipLevels, ArraySize, Format;
        public uint SampleCount, SampleQuality;
        public uint Usage, BindFlags, CPUAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct D3D11MappedSubresource
    {
        public IntPtr Data;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateForWindowDelegate(IntPtr thisPtr, IntPtr hwnd, ref Guid iid, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void GetDescDelegate(IntPtr texture, out D3D11Texture2DDesc desc);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateTexture2DDelegate(IntPtr device, ref D3D11Texture2DDesc desc, IntPtr initialData, out IntPtr texture);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void CopyResourceDelegate(IntPtr context, IntPtr destination, IntPtr source);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int MapDelegate(IntPtr context, IntPtr resource, uint subresource, uint mapType, uint mapFlags, out D3D11MappedSubresource mapped);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate void UnmapDelegate(IntPtr context, IntPtr resource, uint subresource);

    [DllImport("d3d11.dll")]
    static extern uint D3D11CreateDevice(IntPtr adapter, uint driverType, IntPtr software, uint flags, IntPtr featureLevels, uint featureLevelsCount, uint sdkVersion, out IntPtr device, out uint featureLevel, out IntPtr context);
    [DllImport("d3d11.dll")]
    static extern uint CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);
}
