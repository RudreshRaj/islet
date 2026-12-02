using Islet.Core.Island;
using Islet.Core.Settings;

namespace Islet.Core.Tests;

public class SettingsTests
{
    [Theory]
    [InlineData("Ctrl+Alt+M", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "M")]
    [InlineData("shift + win + f12", HotkeyModifiers.Shift | HotkeyModifiers.Win, "F12")]
    [InlineData("Control+7", HotkeyModifiers.Ctrl, "7")]
    [InlineData("Ctrl+Alt+pageup", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, "PageUp")]
    [InlineData("Ctrl+PgDn", HotkeyModifiers.Ctrl, "PageDown")]
    [InlineData("alt+space", HotkeyModifiers.Alt, "Space")]
    public void Parses_hotkeys(string text, HotkeyModifiers modifiers, string key)
    {
        Assert.True(Hotkey.TryParse(text, out var hotkey));
        Assert.Equal(new Hotkey(modifiers, key), hotkey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("M")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+M+N")]
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Enter")]
    public void Rejects_invalid_hotkeys(string text)
    {
        Assert.False(Hotkey.TryParse(text, out _));
    }

    [Fact]
    public void Hotkey_round_trips()
    {
        Assert.True(Hotkey.TryParse("alt+ctrl+m", out var hotkey));
        Assert.Equal("Ctrl+Alt+M", hotkey.ToString());
    }

    [Fact]
    public void Settings_round_trip_through_json()
    {
        var settings = new AppSettings
        {
            GlassTint = 0.4f,
            Monitor = MonitorMode.FollowActiveWindow,
            Huds = new HudSettings { Brightness = false },
            Rules = [new AppRule("obs64.exe", RuleBehaviour.Hide)],
        };

        var json = SettingsSerializer.Serialize(settings);
        var back = SettingsSerializer.Deserialize(json, out var error);

        Assert.Null(error);
        Assert.Contains("\"followActiveWindow\"", json);
        Assert.Equal(0.4f, back.GlassTint);
        Assert.False(back.Huds.Brightness);
        Assert.Equal(RuleBehaviour.Hide, back.BehaviourFor("OBS64"));
    }

    [Fact]
    public void Broken_json_falls_back_to_defaults()
    {
        var settings = SettingsSerializer.Deserialize("{ \"glassTint\": ", out var error);

        Assert.NotNull(error);
        Assert.Equal(new AppSettings().GlassTint, settings.GlassTint);
    }

    [Fact]
    public void Missing_sections_and_bad_values_are_sanitized()
    {
        var settings = SettingsSerializer.Deserialize("{ \"glassTint\": 7, \"huds\": null, \"rules\": [ { \"process\": \"\" } ] }", out var error);

        Assert.Null(error);
        Assert.Equal(1f, settings.GlassTint);
        Assert.True(settings.Huds.Volume);
        Assert.Empty(settings.Rules);
    }

    [Theory]
    [InlineData("vlc", RuleBehaviour.Slim)]
    [InlineData("VLC.EXE", RuleBehaviour.Slim)]
    [InlineData(@"C:\Program Files\VideoLAN\vlc.exe", RuleBehaviour.Slim)]
    [InlineData("code", RuleBehaviour.Normal)]
    [InlineData(null, RuleBehaviour.Normal)]
    public void Rules_match_process_names(string? process, RuleBehaviour expected)
    {
        var settings = new AppSettings { Rules = [new AppRule("vlc.exe", RuleBehaviour.Slim)] };

        Assert.Equal(expected, settings.BehaviourFor(process));
    }

    [Fact]
    public void Slim_overrides_hover_but_not_hud()
    {
        var island = new IslandController();
        var now = TimeSpan.FromSeconds(1);
        island.SetSlim(true, now);
        island.SetHovered(true, now);
        Assert.Equal(IslandMode.Slim, island.Mode);

        island.ShowHud(Audio.HudState.Volume(0.5f, false), now);
        Assert.Equal(IslandMode.Hud, island.Mode);
    }
}
