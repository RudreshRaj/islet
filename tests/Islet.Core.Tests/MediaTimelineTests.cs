using Islet.Core.Island;
using Islet.Core.Media;

namespace Islet.Core.Tests;

public class MediaTimelineTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly MediaTimeline Timeline = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(120), T0);

    [Fact]
    public void Advances_while_playing()
    {
        Assert.Equal(TimeSpan.FromSeconds(40), Timeline.PositionAt(T0.AddSeconds(10), playing: true));
    }

    [Fact]
    public void Holds_while_paused()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), Timeline.PositionAt(T0.AddSeconds(10), playing: false));
    }

    [Fact]
    public void Clamps_to_duration()
    {
        Assert.Equal(TimeSpan.FromSeconds(120), Timeline.PositionAt(T0.AddHours(1), playing: true));
        Assert.Equal(1f, Timeline.ProgressAt(T0.AddHours(1), playing: true));
    }

    [Fact]
    public void Unknown_duration_has_no_progress()
    {
        var live = Timeline with { Duration = TimeSpan.Zero };

        Assert.False(live.IsKnown);
        Assert.Equal(0f, live.ProgressAt(T0, playing: true));
    }

    [Theory]
    [InlineData(65, "1:05")]
    [InlineData(3725, "1:02:05")]
    public void Formats_time(int seconds, string expected)
    {
        Assert.Equal(expected, MediaTimeline.Format(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void Live_frames_only_when_content_moves()
    {
        var island = new IslandController();
        Assert.Null(island.LiveFrameInterval);

        island.SetMedia(new MediaInfo("Song", "Artist", true, null, Timeline), TimeSpan.Zero);
        Assert.NotNull(island.LiveFrameInterval);

        island.SetMedia(new MediaInfo("Song", "Artist", false, null, Timeline), TimeSpan.Zero);
        Assert.Null(island.LiveFrameInterval);
    }
}
