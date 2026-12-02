using Islet.Core.Geometry;
using Islet.Core.Island;
using Islet.Core.Rules;

namespace Islet.Core.Tests;

public class RulesAndLayoutTests
{
    private static readonly RectI Monitor = new(0, 0, 1920, 1080);

    [Fact]
    public void Fullscreen_window_hides()
    {
        Assert.True(OcclusionRules.ShouldHide(Monitor, Monitor, false, false, UserNotificationState.AcceptsNotifications));
    }

    [Fact]
    public void Maximized_window_does_not_hide()
    {
        var maximized = new RectI(0, 0, 1920, 1032);

        Assert.False(OcclusionRules.ShouldHide(maximized, Monitor, false, true, UserNotificationState.AcceptsNotifications));
    }

    [Fact]
    public void Maximized_window_spilling_past_edges_does_not_hide()
    {
        var maximized = new RectI(-9, -9, 1929, 1089);

        Assert.False(OcclusionRules.ShouldHide(maximized, Monitor, false, true, UserNotificationState.AcceptsNotifications));
    }

    [Fact]
    public void Desktop_shell_does_not_hide()
    {
        Assert.False(OcclusionRules.ShouldHide(Monitor, Monitor, true, false, UserNotificationState.AcceptsNotifications));
    }

    [Theory]
    [InlineData(UserNotificationState.RunningD3DFullScreen)]
    [InlineData(UserNotificationState.PresentationMode)]
    public void Exclusive_fullscreen_states_hide(UserNotificationState state)
    {
        Assert.True(OcclusionRules.ShouldHide(null, Monitor, false, false, state));
    }

    [Fact]
    public void Island_is_centered_in_canvas()
    {
        var rect = IslandLayout.IslandRect(200f, 32f);

        Assert.Equal(IslandLayout.CanvasWidth / 2f, rect.CenterX);
        Assert.Equal(IslandLayout.TopMargin, rect.Y);
    }

    [Theory]
    [InlineData(MediaAction.Previous)]
    [InlineData(MediaAction.PlayPause)]
    [InlineData(MediaAction.Next)]
    public void Button_centers_hit_their_action(MediaAction action)
    {
        var shape = IslandLayout.For(IslandMode.Expanded);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        var button = IslandLayout.ButtonRect(island, action);

        Assert.Equal(action, IslandLayout.HitTestMedia(island, button.CenterX, button.CenterY, canSeek: true)?.Action);
    }

    [Fact]
    public void Artwork_area_is_not_a_button()
    {
        var shape = IslandLayout.For(IslandMode.Expanded);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        var art = IslandLayout.Artwork(island);

        Assert.Null(IslandLayout.HitTestMedia(island, art.CenterX, art.CenterY, canSeek: true));
    }

    [Fact]
    public void Expanded_island_fits_canvas()
    {
        var shape = IslandLayout.For(IslandMode.Expanded);

        Assert.True(shape.Width <= IslandLayout.CanvasWidth);
        Assert.True(shape.Height + IslandLayout.TopMargin <= IslandLayout.CanvasHeight);
    }

    [Fact]
    public void Progress_bar_maps_click_to_fraction()
    {
        var shape = IslandLayout.For(IslandMode.Expanded);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        var bar = IslandLayout.ProgressBar(island);

        var hit = IslandLayout.HitTestMedia(island, bar.X + bar.Width * 0.25f, bar.CenterY, canSeek: true);

        Assert.Equal(MediaAction.Seek, hit?.Action);
        Assert.Equal(0.25f, hit!.Value.SeekFraction, 3);
        Assert.Null(IslandLayout.HitTestMedia(island, bar.CenterX, bar.CenterY, canSeek: false));
    }

    [Fact]
    public void Expanded_controls_do_not_overlap()
    {
        var shape = IslandLayout.For(IslandMode.Expanded);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);

        Assert.True(IslandLayout.Artwork(island).Bottom < IslandLayout.ProgressBar(island).Y);
        Assert.True(IslandLayout.ProgressBar(island).Bottom + 8f < IslandLayout.ButtonRect(island, MediaAction.PlayPause).Y);
        Assert.True(IslandLayout.ButtonRect(island, MediaAction.PlayPause).Bottom <= island.Bottom);
    }
}
