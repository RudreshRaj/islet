namespace Islet.Core.Media;

public sealed record MediaInfo(string Title, string Artist, bool IsPlaying, byte[]? Artwork, MediaTimeline? Timeline = null, string Source = "", byte[]? SourceIcon = null)
{
    public bool HasContent => Title.Length > 0 || Artist.Length > 0;
}

// Position was sampled by the media app at UpdatedAt; while playing it advances with wall-clock time.
public sealed record MediaTimeline(TimeSpan Position, TimeSpan Duration, DateTimeOffset UpdatedAt)
{
    public bool IsKnown => Duration > TimeSpan.Zero;

    public TimeSpan PositionAt(DateTimeOffset now, bool playing)
    {
        var position = playing ? Position + (now - UpdatedAt) : Position;
        if (position < TimeSpan.Zero)
            return TimeSpan.Zero;
        return position > Duration ? Duration : position;
    }

    public float ProgressAt(DateTimeOffset now, bool playing) =>
        IsKnown ? (float)(PositionAt(now, playing).TotalSeconds / Duration.TotalSeconds) : 0f;

    public static string Format(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"m\:ss");
}
