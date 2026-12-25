namespace Reelhouse.Domain.Playback;

/// <summary>
/// How far one account has watched one media file. There is at most one row per account and file.
/// Never holds a path: the file is referred to by its id.
/// </summary>
public sealed class WatchProgress
{
    public const int MaxUserIdLength = 450;

    private WatchProgress()
    {
        UserId = string.Empty;
    }

    private WatchProgress(Guid id, string userId, Guid mediaFileId, double positionSeconds, double durationSeconds, bool watched, DateTime nowUtc)
    {
        Id = id;
        UserId = userId;
        MediaFileId = mediaFileId;
        PositionSeconds = positionSeconds;
        DurationSeconds = durationSeconds;
        Watched = watched;
        UpdatedUtc = nowUtc;
    }

    public Guid Id { get; private set; }

    public string UserId { get; private set; }

    public Guid MediaFileId { get; private set; }

    public double PositionSeconds { get; private set; }

    public double DurationSeconds { get; private set; }

    public bool Watched { get; private set; }

    public DateTime UpdatedUtc { get; private set; }

    public static WatchProgress Create(string userId, Guid mediaFileId, double positionSeconds, double durationSeconds, bool watched, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(userId) || userId.Length > MaxUserIdLength)
        {
            throw new ArgumentException("A user id is required.", nameof(userId));
        }

        if (mediaFileId == Guid.Empty)
        {
            throw new ArgumentException("A media file id is required.", nameof(mediaFileId));
        }

        return new WatchProgress(Guid.NewGuid(), userId, mediaFileId, positionSeconds, durationSeconds, watched, nowUtc);
    }

    public void Update(double positionSeconds, double durationSeconds, bool watched, DateTime nowUtc)
    {
        PositionSeconds = positionSeconds;
        DurationSeconds = durationSeconds;
        Watched = watched;
        UpdatedUtc = nowUtc;
    }
}
