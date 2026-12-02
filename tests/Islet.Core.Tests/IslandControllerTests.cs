using Islet.Core.Audio;
using Islet.Core.Island;
using Islet.Core.Media;

namespace Islet.Core.Tests;

public class IslandControllerTests
{
    private static readonly MediaInfo Playing = new("Song", "Artist", true, null);

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private static void RunUntilSettled(IslandController island, ref TimeSpan now)
    {
        for (var i = 0; i < 600; i++)
        {
            now += Ms(16);
            if (!island.Update(now))
                return;
        }
    }

    [Fact]
    public void Starts_idle()
    {
        var island = new IslandController();

        Assert.Equal(IslandMode.Idle, island.Mode);
        Assert.False(island.IsAnimating);
    }

    [Fact]
    public void Hover_expands_and_leave_collapses_after_delay()
    {
        var island = new IslandController();
        var now = Ms(1000);

        island.SetHovered(true, now);
        Assert.Equal(IslandMode.Expanded, island.Mode);
        RunUntilSettled(island, ref now);
        Assert.Equal(IslandLayout.For(IslandMode.Expanded).Width, island.Width);
        Assert.Equal(1f, island.Expansion);

        island.SetHovered(false, now);
        island.Update(now + Ms(100));
        Assert.Equal(IslandMode.Expanded, island.Mode);

        now += IslandController.CollapseDelay + Ms(1);
        island.Update(now);
        Assert.Equal(IslandMode.Idle, island.Mode);
        RunUntilSettled(island, ref now);
        Assert.Equal(IslandLayout.For(IslandMode.Idle).Width, island.Width);
    }

    [Fact]
    public void Playing_media_shows_compact()
    {
        var island = new IslandController();

        island.SetMedia(Playing, Ms(0));

        Assert.Equal(IslandMode.Compact, island.Mode);
    }

    [Fact]
    public void Paused_media_stays_idle()
    {
        var island = new IslandController();

        island.SetMedia(Playing with { IsPlaying = false }, Ms(0));

        Assert.Equal(IslandMode.Idle, island.Mode);
        Assert.NotNull(island.Media);
    }

    [Fact]
    public void Empty_media_is_ignored()
    {
        var island = new IslandController();

        island.SetMedia(new MediaInfo("", "", true, null), Ms(0));

        Assert.Null(island.Media);
        Assert.Equal(IslandMode.Idle, island.Mode);
    }

    [Fact]
    public void Hud_takes_precedence_then_expires()
    {
        var island = new IslandController();
        var now = Ms(500);
        island.SetHovered(true, now);

        island.ShowHud(HudState.Volume(0.4f, muted: false), now);
        Assert.Equal(IslandMode.Hud, island.Mode);
        Assert.Equal(now + IslandController.HudDuration, island.NextDeadline());

        island.Update(now + IslandController.HudDuration);
        Assert.Null(island.Hud);
        Assert.Equal(IslandMode.Expanded, island.Mode);
    }

    [Fact]
    public void Repeated_hud_extends_timeout()
    {
        var island = new IslandController();
        var hud = HudState.Volume(0.5f, muted: false);
        island.ShowHud(hud, Ms(0));
        island.ShowHud(hud, Ms(1000));

        island.Update(Ms(1600));

        Assert.Equal(IslandMode.Hud, island.Mode);
    }

    [Fact]
    public void Occlusion_hides_and_restores()
    {
        var island = new IslandController();
        island.SetMedia(Playing, Ms(0));

        island.SetOccluded(true, Ms(10));
        Assert.Equal(IslandMode.Hidden, island.Mode);

        island.SetOccluded(false, Ms(20));
        Assert.Equal(IslandMode.Compact, island.Mode);
    }

    [Fact]
    public void AutoHideTucksIdleIslandAndHoverBringsItBack()
    {
        var island = new IslandController();
        island.SetAutoHide(true, TimeSpan.Zero);
        Assert.Equal(IslandMode.Tucked, island.Mode);

        island.SetHovered(true, TimeSpan.FromSeconds(1));
        Assert.Equal(IslandMode.Expanded, island.Mode);

        island.SetHovered(false, TimeSpan.FromSeconds(2));
        island.Update(TimeSpan.FromSeconds(3));
        Assert.Equal(IslandMode.Tucked, island.Mode);
    }

    [Fact]
    public void AutoHideTucksLiveActivitiesButShowsHuds()
    {
        var island = new IslandController();
        island.SetAutoHide(true, TimeSpan.Zero);
        island.SetMedia(Playing, TimeSpan.Zero);
        Assert.Equal(IslandMode.Tucked, island.Mode);

        island.SetHovered(true, TimeSpan.Zero);
        Assert.Equal(IslandMode.Expanded, island.Mode);
        island.SetHovered(false, TimeSpan.Zero);
        island.Update(TimeSpan.FromSeconds(1));

        island.SetMedia(null, TimeSpan.Zero);
        island.ShowHud(HudState.Volume(0.5f, false), TimeSpan.Zero);
        Assert.Equal(IslandMode.Hud, island.Mode);
    }

    [Fact]
    public void A_running_focus_timer_opens_the_island_on_the_focus_view_unless_media_plays()
    {
        var island = new IslandController();
        var now = Ms(1000);
        island.SetTimerActive(true, now);
        Assert.Equal(IslandMode.Compact, island.Mode);
        island.SetHovered(true, now);
        Assert.Equal(IslandPanel.Focus, island.Panel);
        Assert.Equal(new IslandLayout.Shape(420f, 290f, 30f), IslandLayout.For(IslandMode.Expanded, island.Panel));

        var other = new IslandController();
        other.SetMedia(Playing, now);
        other.SetTimerActive(true, now);
        other.SetHovered(true, now);
        Assert.Equal(IslandPanel.Media, other.Panel);
    }
}
