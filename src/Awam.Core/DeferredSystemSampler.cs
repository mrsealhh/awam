using System;
using System.Threading;
using System.Threading.Tasks;

namespace Awam.Core;

/// <summary>
/// Defers native sampler construction / PDH priming until the background sampling thread takes its first
/// sample, so UI startup never blocks on counter discovery or hardware collection. <see cref="IsDemo"/> is
/// synchronously false for live mode and never touches the inner sampler.
/// </summary>
public sealed class DeferredSystemSampler : IMonitorSampler
{
    readonly Func<IMonitorSampler> _factory;
    readonly object _gate = new();
    IMonitorSampler? _inner;
    bool _disposed;
    volatile bool _vendorGpuTelemetry;

    public void SetVendorGpuTelemetry(bool enabled)
    {
        _vendorGpuTelemetry = enabled;
        if (enabled && Volatile.Read(ref _inner) is WindowsSystemSampler windows)
            windows.SetVendorGpuTelemetry(true);
    }

    void ApplyVendorGpuTelemetry(IMonitorSampler sampler)
    {
        if (_vendorGpuTelemetry && sampler is WindowsSystemSampler windows)
            windows.SetVendorGpuTelemetry(true);
    }

    public DeferredSystemSampler(Func<IMonitorSampler> factory)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    public string Name => Localizer.T("系统采样器");
    public bool IsDemo => false;

    /// <summary>Inner sampler once the background thread has created it; null before that without forcing creation.</summary>
    public IMonitorSampler? InnerSampler => Volatile.Read(ref _inner);

    /// <summary>
    /// Starts constructing the inner sampler on a background thread immediately (still off the UI thread).
    /// Called by the live store at startup so PDH counter discovery overlaps UI/framework initialization
    /// instead of starting only when the sampling loop is first scheduled. Safe to call before or after
    /// <see cref="Sample"/>; concurrent construction is prevented by the same gate.
    /// </summary>
    public void StartWarmup()
    {
        _ = Task.Run(() =>
        {
            lock (_gate)
            {
                if (_disposed || _inner is not null) return;
                try
                {
                    var sampler = _factory();
                    if (_disposed)
                    {
                        sampler.Dispose();
                        return;
                    }
                    Volatile.Write(ref _inner, sampler);
                    ApplyVendorGpuTelemetry(sampler);
                }
                catch
                {
                    // Leave lazy creation for the first Sample() retry.
                }
            }
        });
    }

    public MonitorSnapshot Sample(DateTimeOffset timestamp)
    {
        lock (_gate)
        {
            if (_disposed)
                return MonitorSnapshot.Empty with { Timestamp = timestamp, IsEmpty = true };
            var sampler = _inner;
            if (sampler is null)
            {
                sampler = _factory();
                Volatile.Write(ref _inner, sampler);
                ApplyVendorGpuTelemetry(sampler);
            }
            // Hold the gate across sampling so Dispose cannot free native buffers while a sample is in flight.
            return sampler.Sample(timestamp);
        }
    }

    public void Dispose()
    {
        IMonitorSampler? inner;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            inner = _inner;
            Volatile.Write(ref _inner, null);
        }
        inner?.Dispose();
    }
}
