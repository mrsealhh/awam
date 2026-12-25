using System;

namespace Awam.App;

/// <summary>
/// Detects a stalled desktop render loop: live snapshots are arriving, but the main window has not completed
/// a frame for a few seconds (for example after a missed paint/timer wake-up) and requests one native repaint.
/// The watchdog is deliberately timer/thread agnostic so its decisions can be tested without a real window.
/// </summary>
internal sealed class RenderStallWatchdog
{
    internal const int StartupGraceMs = 3000;
    internal const int FrameStallMs = 2000;
    internal const int SnapshotFreshMs = 4000;
    internal const int RetryMs = 3000;

    readonly Func<long> _nowMs;
    readonly Func<long> _lastSnapshotMs;
    readonly Func<long> _lastFrameMs;
    readonly Func<bool> _shouldPresent;
    readonly Action _repaint;
    readonly Action<string>? _log;
    long _visibleSinceMs;
    long _lastAttemptMs = long.MinValue;

    public RenderStallWatchdog(
        Func<long> nowMs,
        Func<long> lastSnapshotMs,
        Func<long> lastFrameMs,
        Func<bool> shouldPresent,
        Action repaint,
        Action<string>? log = null)
    {
        _nowMs = nowMs ?? throw new ArgumentNullException(nameof(nowMs));
        _lastSnapshotMs = lastSnapshotMs ?? throw new ArgumentNullException(nameof(lastSnapshotMs));
        _lastFrameMs = lastFrameMs ?? throw new ArgumentNullException(nameof(lastFrameMs));
        _shouldPresent = shouldPresent ?? throw new ArgumentNullException(nameof(shouldPresent));
        _repaint = repaint ?? throw new ArgumentNullException(nameof(repaint));
        _log = log;
    }

    internal int RepaintRequests { get; private set; }

    public bool Check()
    {
        long now = _nowMs();
        if (!_shouldPresent())
        {
            _visibleSinceMs = 0;
            return false;
        }
        if (_visibleSinceMs == 0) _visibleSinceMs = now;
        if (_lastAttemptMs != long.MinValue && now - _lastAttemptMs < RetryMs) return false;

        long frameMs = _lastFrameMs();
        long snapshotMs = _lastSnapshotMs();
        bool neverPainted = frameMs <= 0 && now - _visibleSinceMs >= StartupGraceMs;
        bool staleLiveSnapshot = frameMs > 0 && snapshotMs > 0
            && now - snapshotMs <= SnapshotFreshMs
            && now - frameMs >= FrameStallMs;
        if (!neverPainted && !staleLiveSnapshot) return false;

        _lastAttemptMs = now;
        RepaintRequests++;
        _repaint();
        if (RepaintRequests <= 2 || RepaintRequests % 10 == 0)
        {
            _log?.Invoke(neverPainted
                ? $"Main window has not rendered a frame after {now - _visibleSinceMs} ms; requested a native repaint."
                : $"Live snapshots are arriving, but the last rendered frame is {now - frameMs} ms old; requested a native repaint.");
        }
        return true;
    }
}
