namespace Dockwright.Core.DockWake;

/// <summary>
/// Decides when to lock after a time without input. Asked only when its own timer fires, so there
/// is no polling. Times are any monotonic clock.
/// </summary>
public sealed class IdleLock(TimeSpan limit)
{
    TimeSpan _lastVideo = TimeSpan.MinValue;

    /// <param name="lastInput">Time of the last key press or mouse movement.</param>
    /// <param name="displayInUse">Another program keeps the display on: a video, call or presentation.</param>
    /// <returns>Time until the next check, or null: lock now.</returns>
    public TimeSpan? Check(TimeSpan now, TimeSpan lastInput, bool displayInUse)
    {
        var last = lastInput > _lastVideo ? lastInput : _lastVideo;
        var left = limit - (now - last);
        if (left > TimeSpan.Zero) return left;
        if (!displayInUse) return null;
        // Counts as use; from here the whole time runs again.
        _lastVideo = now;
        return limit;
    }
}
