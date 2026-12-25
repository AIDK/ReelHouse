namespace Reelhouse.Application.Playback.Progress;

/// <summary>The rules for watched state and resuming. Pure, so they are easy to test.</summary>
public static class ProgressRules
{
    /// <summary>Past this share of the running time a title counts as watched.</summary>
    public const double WatchedFraction = 0.9;

    /// <summary>Less than this and there is nothing worth resuming.</summary>
    public const double MinResumeSeconds = 60;

    /// <summary>Position and duration as stored, or null when the values cannot be trusted.</summary>
    public static (double Position, double Duration)? Clean(double position, double duration)
    {
        if (!double.IsFinite(position) || !double.IsFinite(duration) || duration <= 0)
        {
            return null;
        }

        return (Math.Clamp(position, 0, duration), duration);
    }

    public static bool IsWatched(double position, double duration) =>
        duration > 0 && position >= duration * WatchedFraction;

    /// <summary>Where to resume, or null when the title is watched, barely started, or almost finished.</summary>
    public static double? ResumePoint(double position, double duration, bool watched)
    {
        if (watched || duration <= 0 || position < MinResumeSeconds || IsWatched(position, duration))
        {
            return null;
        }

        return position;
    }

    public static double Fraction(double position, double duration) =>
        duration <= 0 ? 0 : Math.Clamp(position / duration, 0, 1);

    /// <summary>For example 83:20 as "1:23:20" or 5:07 as "5:07".</summary>
    public static string Clock(double seconds)
    {
        var total = (int)Math.Max(0, Math.Floor(seconds));
        var time = TimeSpan.FromSeconds(total);
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}";
    }
}
