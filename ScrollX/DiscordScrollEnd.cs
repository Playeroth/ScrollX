using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Automation;

namespace ScrollX;

internal sealed class DiscordScrollEnd(nint window)
{
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromMilliseconds(250);
    private readonly DiscordScrollStability _stability = new();
    private AutomationElement? _pane;
    private Task<Position?>? _pending;
    private int _wheelAttempts;
    private int _generation;
    private long _lastProbe;

    internal bool HasQuietBottom => _stability.HasQuietBottom;

    internal static DiscordScrollEnd? TryCreate(nint window)
    {
        try
        {
            using Process process = Process.GetProcessById((int)NativeCapture.GetProcessId(window));
            return process.ProcessName is "Discord" or "DiscordPTB" or "DiscordCanary"
                ? new DiscordScrollEnd(window)
                : null;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    internal bool ShouldStop(Point point, bool quietViewport)
    {
        _stability.ObserveViewport(quietViewport);
        if (_pending is { IsCompleted: true } completed)
        {
            _pending = null;
            if (completed.IsCompletedSuccessfully && completed.Result is { } sample &&
                sample.Generation == _generation &&
                sample.Bounds.Contains(new System.Windows.Point(point.X, point.Y)))
            {
                if (!ReferenceEquals(sample.Pane, _pane))
                {
                    _pane = sample.Pane;
                    _stability.Reset();
                }

                bool settled = _stability.Observe(sample.Value, sample.WheelAttempts, sample.Timestamp);
                ScrollTrace.Write($"discord sample position={sample.Value:F4} attempt={sample.WheelAttempts} pane={sample.Bounds.Width:F0}x{sample.Bounds.Height:F0} settled={settled}");
                if (settled)
                {
                    return true;
                }
            }
            else
            {
                ScrollTrace.Write($"discord sample unavailable taskStatus={completed.Status} hadReading={completed.IsCompletedSuccessfully && completed.Result.HasValue}");
                _pane = null;
                _stability.Reset();
            }
        }

        if (_pending == null && (_lastProbe == 0 || Stopwatch.GetElapsedTime(_lastProbe) >= ProbeInterval))
        {
            _lastProbe = Stopwatch.GetTimestamp();
            AutomationElement? pane = _pane;
            int wheelAttempts = _wheelAttempts;
            int generation = _generation;
            ScrollTrace.Write($"discord probe request attempt={wheelAttempts} cachedPane={pane != null}");
            // A slow provider must not block capture or its manual stop controls.
            _pending = Task.Run(() => ReadPosition(window, point, pane, wheelAttempts, generation));
        }

        return false;
    }

    internal void WheelSent() => _wheelAttempts++;

    internal void Reset()
    {
        _generation++;
        _pane = null;
        _stability.Reset();
    }

    private static Position? ReadPosition(nint window, Point point, AutomationElement? pane, int attempts, int generation)
    {
        if (!NativeCapture.IsForeground(window) || !NativeCapture.IsPointOver(window, point))
        {
            return null;
        }

        try
        {
            System.Windows.Point target = new(point.X, point.Y);
            if (pane != null && ReadPane(pane, target, attempts, generation) is { } cached)
            {
                return cached;
            }

            return FindPane(window, target, attempts, generation);
        }
        catch (Exception error) when (error is ElementNotAvailableException or InvalidOperationException or COMException or TimeoutException)
        {
            ScrollTrace.Write($"discord probe error={error.GetType().Name} hresult={error.HResult:X8}");
            return null;
        }
    }

    private static Position? FindPane(nint window, System.Windows.Point point, int attempts, int generation)
    {
        // Live Discord reports ScrollPattern on some individual text rows too.
        // Look for the enclosing scrollable group under the pointer.
        AutomationElement root = AutomationElement.FromHandle(window);
        AutomationElementCollection groups = root.FindAll(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group),
            new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty, true)));

        Position? best = null;
        foreach (AutomationElement group in groups)
        {
            if (ReadPane(group, point, attempts, generation) is { } candidate &&
                (best is not { } current || candidate.Bounds.Width * candidate.Bounds.Height >
                    current.Bounds.Width * current.Bounds.Height))
            {
                best = candidate;
            }
        }

        return best;
    }

    private static Position? ReadPane(AutomationElement pane, System.Windows.Point point, int attempts, int generation)
    {
        System.Windows.Rect bounds = pane.Current.BoundingRectangle;
        if (bounds.Height < 96 || !bounds.Contains(point) ||
            !pane.TryGetCurrentPattern(ScrollPattern.Pattern, out object? pattern) || pattern is not ScrollPattern scroll)
        {
            return null;
        }

        ScrollPattern.ScrollPatternInformation state = scroll.Current;
        double value = state.VerticalScrollPercent;
        return state.VerticallyScrollable && double.IsFinite(value)
            ? new Position(pane, bounds, value, attempts, Stopwatch.GetTimestamp(), generation)
            : null;
    }

    private readonly record struct Position(AutomationElement Pane, System.Windows.Rect Bounds, double Value,
        int WheelAttempts, long Timestamp, int Generation);
}
