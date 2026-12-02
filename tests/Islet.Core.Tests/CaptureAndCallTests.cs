using Islet.Core.Audio;
using Islet.Core.Controls;
using Islet.Core.Island;

namespace Islet.Core.Tests;

public class CaptureAndCallTests
{
    [Fact]
    public void Recording_stays_out_even_when_auto_hidden()
    {
        var island = new IslandController();
        island.SetAutoHide(true, TimeSpan.Zero);
        island.SetRecording(true, TimeSpan.Zero);
        Assert.Equal(IslandMode.Compact, island.Mode);
        Assert.Equal(TimeSpan.FromMilliseconds(250), island.LiveFrameInterval);
        island.SetHovered(true, TimeSpan.Zero);
        Assert.Equal(IslandPanel.Controls, island.Panel);
        island.SetHovered(false, TimeSpan.Zero);
        island.Update(TimeSpan.FromSeconds(1));

        island.SetRecording(false, TimeSpan.Zero);
        Assert.Equal(IslandMode.Tucked, island.Mode);
        Assert.Equal(IslandPanel.Media, island.Panel);
    }

    [Fact]
    public void Record_tile_shows_elapsed_time_while_recording()
    {
        Assert.Equal("Record", new ControlsState().Label(QuickTile.Record));
        var recording = new ControlsState(Recording: TimeSpan.FromSeconds(83));
        Assert.Equal("Stop 01:23", recording.Label(QuickTile.Record));
        Assert.True(recording.IsActive(QuickTile.Record));
    }

    [Fact]
    public void Island_opens_on_the_call_panel_during_a_call()
    {
        var island = new IslandController();
        island.SetInCall(true);
        island.SetHovered(true, TimeSpan.Zero);
        Assert.Equal(IslandPanel.Call, island.Panel);

        island.ShowPanel(IslandPanel.Media, TimeSpan.Zero);
        island.SetHovered(false, TimeSpan.Zero);
        island.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(IslandPanel.Call, island.Panel);

        island.SetInCall(false);
        Assert.Equal(IslandPanel.Media, island.Panel);
    }

    [Fact]
    public void Call_buttons_are_hit_and_fit_the_panel()
    {
        var shape = IslandLayout.For(IslandMode.Expanded, IslandPanel.Call);
        var island = IslandLayout.IslandRect(shape.Width, shape.Height);
        for (var i = 0; i < 2; i++)
        {
            var button = IslandLayout.CallButton(island, i);
            Assert.True(button.Right <= island.Right && button.Bottom <= island.Bottom);
            Assert.Equal(new IslandHit(HitKind.CallButton, i), IslandLayout.HitTest(island, IslandPanel.Call, button.CenterX, button.CenterY, false, 0, 0));
        }
        Assert.True(IslandLayout.CallPreview(island).Bottom <= island.Bottom);
    }

    [Fact]
    public void Microphone_meter_rises_fast_and_falls_slowly()
    {
        Assert.Equal(0.8f, AudioPeak.Smooth(0.2f, 0.8f));
        Assert.Equal(0.68f, AudioPeak.Smooth(0.8f, 0f), 3);
    }
}
