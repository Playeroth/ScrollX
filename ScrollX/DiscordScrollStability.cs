using System;
using System.Diagnostics;

namespace ScrollX;

internal sealed class DiscordScrollStability
{
    private const double PositionTolerance = 0.05;
    private double? _position;
    private int _firstAttempt;
    private int _lastAttempt;
    private long _stableSince;
    private bool _hasMoved;
    private int _quietFrames;

    internal void ObserveViewport(bool quiet) => _quietFrames = quiet ? Math.Min(3, _quietFrames + 1) : 0;

    internal bool Observe(double position, int wheelAttempts, long timestamp)
    {
        // Discord's live pane reported positions above 100 while it was still moving.
        // Only compare its raw position across separate downward wheel sends.
        if (_position is not { } previous || Math.Abs(position - previous) > PositionTolerance)
        {
            _hasMoved |= _position.HasValue;
            _quietFrames = 0;
            _position = position;
            _firstAttempt = _lastAttempt = wheelAttempts;
            _stableSince = timestamp;
            return false;
        }

        if (wheelAttempts <= _lastAttempt)
        {
            return false;
        }

        _lastAttempt = wheelAttempts;
        int attempts = wheelAttempts - _firstAttempt;
        TimeSpan elapsed = Stopwatch.GetElapsedTime(_stableSince, timestamp);

        // The live trace showed additional content after Discord first reported 100%.
        // Finish sooner only after the position and viewport have both settled.
        if (_hasMoved && _quietFrames >= 3 && attempts >= 3 && elapsed >= TimeSpan.FromMilliseconds(750))
        {
            return true;
        }

        return attempts >= 4 && elapsed >= TimeSpan.FromSeconds(_hasMoved ? 2 : 4);
    }

    internal void Reset()
    {
        _position = null;
        _hasMoved = false;
        _quietFrames = 0;
    }
}
