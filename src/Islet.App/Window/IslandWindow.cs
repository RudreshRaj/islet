using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Islet.App.Interop;
using Islet.App.Rendering;
using Islet.App.Scene;
using Islet.App.Services;
using Islet.App.Settings;
using Islet.Core.Audio;
using Islet.Core.Island;
using Islet.Core.Rules;
using Islet.Core.Settings;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Window;

internal sealed partial class IslandWindow : IDisposable
{
    public const string ClassName = "Islet.Island";
    public const uint OpenSettingsMessage = PInvoke.WM_APP + 2;

    private static readonly HWND TopMost = new(-1);
    private static readonly WNDPROC Procedure = WndProc;
    private static IslandWindow? s_instance;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly IslandController _island = new();
    private readonly IslandScene _scene = new();
    private readonly DispatcherQueue _dispatcher;
    private readonly HWND _hwnd;
    private readonly GpuRenderer _renderer;
    private readonly Compositor _compositor;
    private readonly DesktopWindowTarget _target;
    private readonly SpriteVisual _backdrop;
    private readonly SpriteVisual _content;
    private readonly CompositionRoundedRectangleGeometry _clip;
    private readonly TrayIcon _tray;
    private readonly AudioVisualizer _visualizer = new();
    private readonly LyricsService _lyricsService = new();
    private Core.Media.Lyrics? _lyrics;
    private string? _lyricsFor;
    private readonly float[] _levels = new float[AudioVisualizer.Bands];
    private readonly Taskbar.TaskbarHost _taskbar;
    private readonly Wallpaper.WallpaperHost _wallpaper = new();
    private UpdateService? _updates;
    private readonly HotkeyService _hotkeys;
    private readonly OcclusionService _occlusion;
    private readonly MediaService _media;
    private readonly AudioService _audio;
    private readonly BrightnessService _brightness;
    private readonly PrivacyService _privacy;
    private readonly KeyboardHookService _keyboard;
    private PowerStatus? _power;
    private readonly SettingsStore _settingsStore;
    private AppSettings _settings;
    private HMONITOR _monitor;
    private float _scale = 1f;
    private bool _tracking;
    private bool _dirty = true;
    private (int X, int Y, int W, int H) _region;
    private TimeSpan _lastFrame;
    private readonly uint _taskbarCreated;
    private bool _demoPinned;

    public unsafe IslandWindow(DispatcherQueue dispatcher, SettingsStore settings)
    {
        _dispatcher = dispatcher;
        _settingsStore = settings;
        _settings = settings.Current;
        _monitor = PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        s_instance = this;
        _hwnd = CreateNativeWindow();
        _scale = PInvoke.GetDpiForWindow(_hwnd) / 96f;
        var (width, height) = PixelSize();

        // Without this opt-in the host backdrop brush renders solid black on Windows 11.
        BOOL useHostBackdrop = true;
        PInvoke.DwmSetWindowAttribute(_hwnd, DWMWINDOWATTRIBUTE.DWMWA_USE_HOSTBACKDROPBRUSH, &useHostBackdrop, (uint)sizeof(BOOL));

        _renderer = new GpuRenderer(width, height);
        _compositor = new Compositor();
        _target = CompositionInterop.CreateDesktopWindowTarget(_compositor, _hwnd, topmost: true);

        _clip = _compositor.CreateRoundedRectangleGeometry();
        _backdrop = _compositor.CreateSpriteVisual();
        _backdrop.Brush = _compositor.CreateHostBackdropBrush();
        _backdrop.Clip = _compositor.CreateGeometricClip(_clip);

        var surface = CompositionInterop.CreateSurfaceForSwapChain(_compositor, _renderer.SwapChainPointer);
        var brush = _compositor.CreateSurfaceBrush(surface);
        brush.Stretch = CompositionStretch.None;
        brush.HorizontalAlignmentRatio = 0f;
        brush.VerticalAlignmentRatio = 0f;
        _content = _compositor.CreateSpriteVisual();
        _content.Brush = brush;
        _content.Size = new Vector2(width, height);

        var root = _compositor.CreateContainerVisual();
        root.RelativeSizeAdjustment = Vector2.One;
        root.Children.InsertAtTop(_backdrop);
        root.Children.InsertAtTop(_content);
        _target.Root = root;

        PlaceWindow();
        PInvoke.ShowWindow(_hwnd, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

        fixed (char* name = "TaskbarCreated")
            _taskbarCreated = PInvoke.RegisterWindowMessage(name);
        _tray = new TrayIcon(_hwnd);
        _taskbar = new Taskbar.TaskbarHost(
            () => SettingsUi.Show(_settingsStore),
            () => _settingsStore.Save(_settingsStore.Current with { GlassTaskbar = false }),
            () => Post(OpenNotificationsPanel));
        _hotkeys = new HotkeyService(_hwnd);
        _occlusion = new OcclusionService(_hwnd, OnVisibility, MoveToMonitor);
        _media = new MediaService(info => Post(() =>
        {
            if (Demo)
                return;
            Change(() => _island.SetMedia(info, Now));
            UpdateLyrics(info);
        }));
        _audio = new AudioService(Post, ShowHudFromAnyThread);
        _brightness = new BrightnessService(ShowHudFromAnyThread);
        _privacy = new PrivacyService(state => Post(() =>
        {
            _privacyState = state;
            _island.SetInCall(state.Any);
            Change(() => _island.SetPrivacy(_settings.PrivacyDots ? state : default));
        }));
        _keyboard = new KeyboardHookService(OnKeyDown, OnKeyUp, WantsText, OnChar);
        InitPanels();
    }

    private PrivacyState _privacyState;

    private void ShowHudFromAnyThread(HudState hud) => Post(() => ShowHud(hud));

    private void ShowHud(HudState hud)
    {
        var huds = _settings.Huds;
        var enabled = hud.Kind switch
        {
            HudKind.Volume => huds.Volume,
            HudKind.Brightness => huds.Brightness,
            HudKind.CapsLock or HudKind.NumLock => huds.LockKeys,
            HudKind.Power => huds.Power,
            HudKind.AudioDevice => huds.AudioDevice,
            HudKind.Microphone => huds.Microphone,
            HudKind.Copied => huds.Copied,
            _ => true,
        };
        if (enabled)
            Change(() => _island.ShowHud(hud, Now));
    }

    private void UpdateLyrics(Core.Media.MediaInfo? info)
    {
        var key = info is { HasContent: true } && _settings.Lyrics ? $"{info.Artist}\n{info.Title}" : null;
        if (key == _lyricsFor)
            return;
        _lyricsFor = key;
        _lyrics = null;
        if (key is null || info is null)
            return;
        _lyricsService.Request(info.Title, info.Artist, info.Timeline?.Duration ?? TimeSpan.Zero, lyrics => Post(() =>
        {
            if (_lyricsFor == key)
                Change(() => _lyrics = lyrics);
        }));
    }

    private void ApplySettings(AppSettings settings)
    {
        if (Demo)
            settings = settings with { AutoHide = false, GlassTaskbar = settings.GlassTaskbar && DemoMode != "tour" };
        _settings = settings;
        Loc.Apply(settings.Language);
        _scene.GlassTint = settings.GlassTint;
        _hotkeys.Register(HotkeyService.MicrophoneMuteId, settings.MicrophoneMuteHotkey);
        _hotkeys.Register(HotkeyService.ClipboardId, settings.ClipboardHistory ? settings.ClipboardHotkey : "");
        _hotkeys.Register(HotkeyService.BrightnessUpId, settings.BrightnessUpHotkey);
        _hotkeys.Register(HotkeyService.BrightnessDownId, settings.BrightnessDownHotkey);
        ApplyLauncherSettings(settings);
        ApplyFocusSettings(settings);
        _island.SetPrivacy(settings.PrivacyDots ? _privacyState : default);
        if (settings.Monitor == MonitorMode.Primary)
            MoveToMonitor(PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY));
        if (!settings.ExpandOnHover)
            _island.SetHovered(false, Now);
        _island.SetAutoHide(settings.AutoHide && settings.ExpandOnHover, Now);
        _occlusion.Apply(settings);
        _taskbar.Apply(settings.GlassTaskbar, settings.TaskbarAllDisplays);
        _wallpaper.Apply(settings.WallpaperVideo);
        ApplyFpsSettings(settings.FpsCounter, settings.FpsOverlay);
        if (settings.AutoUpdate && _updates is null)
        {
            _updates = new UpdateService(version => Post(() => ShowHud(HudState.Copied(Loc.F(Strings.Update_Ready, version)))));
            _updates.Start();
        }
        else if (!settings.AutoUpdate && _updates is not null)
        {
            _updates.Dispose();
            _updates = null;
        }
        ApplyAgentSettings(settings.AgentActivity);
        ApplyChatSettings(settings);
        UpdateLyrics(_island.Media);
        _weatherService?.SetCity(settings.WeatherCity);
        _dirty = true;
    }

    private void OnVisibility(IslandVisibility visibility) => Change(() =>
    {
        if (Demo)
            return;
        _taskbar.SetFullScreen(visibility.FullScreen);
        _wallpaper.SetPaused(visibility.FullScreen);
        _island.SetOccluded(visibility.Hidden, Now);
        _island.SetSlim(visibility.Slim, Now);
    });

    // The display under the cursor, so the keys work on whichever monitor the user is looking at.
    private async Task StepBrightnessAsync(int step)
    {
        PInvoke.GetCursorPos(out var cursor);
        var monitor = PInvoke.MonitorFromPoint(cursor, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        if (await DisplayBrightness.StepAsync(monitor, step) is { } level)
            ShowHudFromAnyThread(HudState.Brightness(level / 100f));
    }

    private void MoveToMonitor(HMONITOR monitor)
    {
        if (monitor == _monitor)
            return;
        _monitor = monitor;
        PlaceWindow();
    }

    private bool OnKeyDown(HookedKey key)
    {
        if (key is HookedKey.Up or HookedKey.Down or HookedKey.Enter or HookedKey.Escape or HookedKey.Backspace)
            return OnNavigationKey(key);
        if (!_audio.HasSpeakers)
            return false;
        switch (key)
        {
            case HookedKey.VolumeUp or HookedKey.VolumeDown or HookedKey.VolumeMute when !(_settings.Huds.Volume && _settings.Huds.ReplaceVolumeFlyout):
                return false;
            case HookedKey.VolumeUp:
            case HookedKey.VolumeDown:
                _audio.StepVolume(key == HookedKey.VolumeUp);
                return true;
            case HookedKey.VolumeMute:
                _audio.ToggleSpeakerMute();
                return true;
            default:
                return false;
        }
    }

    // The toggle state flips after the hook returns, so read it once the key event has been processed.
    private void OnKeyUp(HookedKey key)
    {
        if (key is HookedKey.CapsLock or HookedKey.NumLock)
            Post(() => ShowHud(HudState.Lock(key == HookedKey.CapsLock ? HudKind.CapsLock : HudKind.NumLock, KeyboardHookService.IsToggled(key))));
    }

    private void OnPowerChanged()
    {
        PInvoke.GetSystemPowerStatus(out var status);
        var current = new PowerStatus(
            HasBattery: (status.BatteryFlag & 128) == 0,
            PluggedIn: status.ACLineStatus == 1,
            Percent: status.BatteryLifePercent <= 100 ? status.BatteryLifePercent : 100);
        if (PowerRules.Announce(_power, current) is { } hud)
            ShowHud(hud);
        _power = current;
    }

    private TimeSpan Now => _clock.Elapsed;

    public unsafe void Run()
    {
        ShowStage();
        _audio.Start();
        _brightness.Start();
        _privacy.Start();
        OnPowerChanged();
        ApplySettings(_settings);
        LoadFocus();
        if (Demo)
            StartDemo();
        _settingsStore.Changed += settings => Post(() => ApplySettings(settings));
        _ = StartMediaAsync();
        _ = _controls?.StartAsync();
        // Developer switch for checking a panel visually without hovering: ISLET_PIN_PANEL=Stats, Agents, ...
        if (Enum.TryParse<IslandPanel>(Environment.GetEnvironmentVariable("ISLET_PIN_PANEL"), out var demo))
        {
            _island.Pin(demo, Now);
            _demoPinned = true;
        }

        var frameHandle = (HANDLE)_renderer.FrameWaitHandle;
        while (true)
        {
            var wantFrame = _dirty || _island.IsAnimating;
            var timeout = TimeoutUntilDeadline();
            var result = wantFrame
                ? PInvoke.MsgWaitForMultipleObjectsEx(1, &frameHandle, timeout, QUEUE_STATUS_FLAGS.QS_ALLINPUT, MSG_WAIT_FOR_MULTIPLE_OBJECTS_EX_FLAGS.MWMO_INPUTAVAILABLE)
                : PInvoke.MsgWaitForMultipleObjectsEx(0, null, timeout, QUEUE_STATUS_FLAGS.QS_ALLINPUT, MSG_WAIT_FOR_MULTIPLE_OBJECTS_EX_FLAGS.MWMO_INPUTAVAILABLE);

            if (wantFrame && result == WAIT_EVENT.WAIT_OBJECT_0)
                RenderFrame();

            while (PInvoke.PeekMessage(out var msg, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
            {
                if (msg.message == PInvoke.WM_QUIT)
                    return;
                PInvoke.TranslateMessage(in msg);
                PInvoke.DispatchMessage(in msg);
            }

            if (_pinDeadline is { } pin && Now >= pin && !_pointerInside)
                ClosePinned();
            StepTour();
            if (NextWake() is { } wake && Now >= wake)
                Change(() => _island.Update(Now));
        }
    }

    public void Dispose()
    {
        _taskbar.Shutdown();
        _wallpaper.Shutdown();
        _updates?.Dispose();
        _visualizer.Dispose();
        _lyricsService.Dispose();
        DisposePanels();
        _keyboard.Dispose();
        _privacy.Dispose();
        _brightness.Dispose();
        _media.Dispose();
        _audio.Dispose();
        _occlusion.Dispose();
        _hotkeys.Dispose();
        _tray.Dispose();
        _target.Dispose();
        _compositor.Dispose();
        _renderer.Dispose();
        _scene.Dispose();
        if (!_hwnd.IsNull)
            PInvoke.DestroyWindow(_hwnd);
    }

    private async Task StartMediaAsync()
    {
        try
        {
            await _media.StartAsync();
        }
        catch (COMException)
        {
            // Media controls are unavailable (e.g. stripped-down Windows editions); the island still works without them.
        }
    }

    private void Post(Action action) => _dispatcher.TryEnqueue(() => action());

    private void Change(Action action)
    {
        action();
        _dirty = true;
    }

    private TimeSpan? NextWake()
    {
        var deadline = _island.NextDeadline();
        if (_pinDeadline is { } pin && (deadline is null || pin < deadline))
            deadline = pin;
        if (TourDeadline is { } tour && (deadline is null || tour < deadline))
            deadline = tour;
        if ((_noteDraft is not null || _taskDraft is not null) && _island.Mode == IslandMode.Expanded)
        {
            var blink = _lastFrame + CaretBlink;
            deadline = deadline is { } b && b < blink ? b : blink;
        }
        if (_island.LiveFrameInterval is { } interval)
        {
            var live = _lastFrame + interval;
            deadline = deadline is { } d && d < live ? d : live;
        }
        return deadline;
    }

    private uint TimeoutUntilDeadline()
    {
        if (NextWake() is not { } deadline)
            return PInvoke.INFINITE;
        var ms = (deadline - Now).TotalMilliseconds;
        return ms <= 0 ? 0u : (uint)Math.Ceiling(ms);
    }

    private void RenderFrame()
    {
        _island.Update(Now);
        _dirty = false;
        _lastFrame = Now;

        var hidden = _island.Mode == IslandMode.Hidden;
        if (hidden == PInvoke.IsWindowVisible(_hwnd))
            PInvoke.ShowWindow(_hwnd, hidden ? SHOW_WINDOW_CMD.SW_HIDE : SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

        var rect = IslandLayout.IslandRect(_island.Width, _island.Height);
        var offset = new Vector2(rect.X, rect.Y) * _scale;
        var size = new Vector2(rect.Width, rect.Height) * _scale;
        _backdrop.Offset = new Vector3(offset, 0f);
        _backdrop.Size = size;
        _clip.Size = size;
        _clip.CornerRadius = new Vector2(_island.CornerRadius * _scale);

        CallPanel.SetVisible(_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Call);
        UpdateRegion((int)offset.X, (int)offset.Y, (int)MathF.Ceiling(size.X), (int)MathF.Ceiling(size.Y), (int)(_island.CornerRadius * _scale * 2f));
        CheckTimer();
        var bars = _island.Mode == IslandMode.Compact && _island.Media is { IsPlaying: true };
        if (bars && !_visualizer.Running)
            _visualizer.Start();
        else if (!bars && _visualizer.Running)
            _visualizer.Stop();
        if (_visualizer.Running)
        {
            _visualizer.CopyLevels(_levels);
            if (Demo)
                DemoLevels(_levels);
            _scene.AudioLevels = _levels.Any(l => l > 0.02f) ? _levels : null;
        }
        else
            _scene.AudioLevels = null;
        _scene.Lyric = _lyrics is not null && _island.Media is { Timeline: { } timeline } media
            ? _lyrics.LineAt(timeline.PositionAt(DateTimeOffset.Now, media.IsPlaying))?.Text
            : null;

        var view = View;
        _renderer.Render(canvas => _scene.Draw(canvas, _island, _scale, Now, view));
    }

    // Everything outside the island shape must pass clicks through to the windows below. The strip along the
    // screen edge always stays hit-testable: it is how a tucked island comes back, and the pointer resting there
    // must not count as leaving.
    private void UpdateRegion(int x, int y, int w, int h, int diameter)
    {
        if (_region == (x, y, w, h))
            return;
        _region = (x, y, w, h);
        var zone = IslandLayout.RevealZone;
        var region = PInvoke.CreateRectRgn((int)(zone.X * _scale), 0, (int)MathF.Ceiling(zone.Right * _scale), (int)MathF.Ceiling(zone.Bottom * _scale));
        if (w > 0 && h > 0)
        {
            var island = PInvoke.CreateRoundRectRgn(x, y, x + w + 1, y + h + 1, diameter, diameter);
            PInvoke.CombineRgn(region, region, island, RGN_COMBINE_MODE.RGN_OR);
            PInvoke.DeleteObject(island);
        }
        PInvoke.SetWindowRgn(_hwnd, region, true);
    }

    private (int Width, int Height) PixelSize() =>
        ((int)MathF.Ceiling(IslandLayout.CanvasWidth * _scale), (int)MathF.Ceiling(IslandLayout.CanvasHeight * _scale));

    private void PlaceWindow()
    {
        var info = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
        // Monitor handles go stale when displays are added or removed; the zeroed rect put the island at the top-left corner.
        if (!PInvoke.GetMonitorInfo(_monitor, ref info))
        {
            _monitor = PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
            PInvoke.GetMonitorInfo(_monitor, ref info);
        }
        var monitor = info.rcMonitor;
        var dpi = PInvoke.GetDpiForWindow(_hwnd);
        var (width, height) = PixelSize();
        var x = monitor.left + (monitor.right - monitor.left - width) / 2;

        PInvoke.SetWindowPos(_hwnd, TopMost, x, monitor.top, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE | SET_WINDOW_POS_FLAGS.SWP_NOOWNERZORDER);
        _renderer?.Resize(width, height);
        if (_content is not null)
            _content.Size = new Vector2(width, height);
        _region = default;
        _dirty = true;
    }

    private unsafe void OnMouseMove()
    {
        if (!_tracking)
        {
            var track = new TRACKMOUSEEVENT
            {
                cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                hwndTrack = _hwnd,
            };
            _tracking = PInvoke.TrackMouseEvent(ref track);
        }
        if (!_settings.ExpandOnHover)
            return;
        if (_island.Mode is not (IslandMode.Expanded or IslandMode.Hud or IslandMode.Hidden))
            Change(() => _island.SetHovered(true, Now));
        else
            _island.SetHovered(true, Now);
    }

    private (float X, float Y) ToDip(LPARAM lParam) =>
        ((short)(lParam.Value & 0xFFFF) / _scale, (short)((lParam.Value >> 16) & 0xFFFF) / _scale);

    private void OnClick(LPARAM lParam, bool right)
    {
        if (_island.Mode == IslandMode.Compact && _island.Recording && !right)
        {
            ToggleRecording();
            return;
        }
        if (_island.Mode != IslandMode.Expanded || _island.Expansion < 0.9f)
            return;
        var (x, y) = ToDip(lParam);
        var found = PanelHitTest(x, y);
        if (_shelfMenu >= 0 && found?.Kind is not (HitKind.ShelfShare or HitKind.ShelfRemove))
            Change(() => _shelfMenu = -1);
        if (found is not { } hit)
            return;
        if (right)
            OnPanelRightClick(hit);
        else
            OnPanelClick(hit);
    }

    private LRESULT HandleMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_MOUSEACTIVATE:
                return (LRESULT)(nint)PInvoke.MA_NOACTIVATE;
            case PInvoke.WM_MOUSEMOVE:
                _pointerInside = true;
                if (_island.IsPinned)
                    _pinDeadline = null;
                OnMouseMove();
                if (ShelfDragStarts(lParam, wParam))
                    return default;
                var (px, py) = ToDip(lParam);
                UpdateHover(px, py);
                return default;
            case PInvoke.WM_MOUSELEAVE:
                _tracking = false;
                _pointerInside = false;
                _hovered = -1;
                _inputHovered = false;
                _shelfMenu = -1;
                if (_island.IsPinned && (_noteDraft is not null || _taskDraft is not null))
                    _pinDeadline = Now + TypingIdle;
                else if (_island.IsPinned && !_demoPinned)
                    ClosePinned();
                Change(() => _island.SetHovered(false, Now));
                return default;
            case PInvoke.WM_LBUTTONDOWN:
                OnPress(lParam);
                return default;
            case PInvoke.WM_LBUTTONUP:
                if (!EndPress())
                    OnClick(lParam, right: false);
                return default;
            case PInvoke.WM_RBUTTONUP:
                OnClick(lParam, right: true);
                return default;
            case PInvoke.WM_MOUSEWHEEL:
                OnWheel((short)((wParam.Value >> 16) & 0xFFFF));
                return default;
            case PInvoke.WM_CLIPBOARDUPDATE:
                OnClipboardUpdate();
                return default;
            case PInvoke.WM_HOTKEY when wParam.Value == HotkeyService.MicrophoneMuteId:
                _audio.ToggleMicrophoneMute();
                return default;
            case PInvoke.WM_HOTKEY when wParam.Value == HotkeyService.ClipboardId:
                OpenClipboardPanel();
                return default;
            case PInvoke.WM_HOTKEY when wParam.Value == HotkeyService.LauncherId:
                Launcher.LauncherHost.Toggle();
                return default;
            case PInvoke.WM_HOTKEY when wParam.Value is HotkeyService.BrightnessUpId or HotkeyService.BrightnessDownId:
                _ = StepBrightnessAsync(wParam.Value == HotkeyService.BrightnessUpId ? 10 : -10);
                return default;
            case OpenSettingsMessage:
                SettingsUi.Show(_settingsStore);
                return default;
            case TrayIcon.CallbackMessage:
                switch (_tray.HandleMessage(lParam, _settings.GlassTaskbar, _updates?.ReadyVersion))
                {
                    case TrayCommand.ApplyUpdate when _updates?.Apply() == true:
                        PInvoke.PostQuitMessage(0);
                        break;
                    case TrayCommand.ToggleTaskbar:
                        _settingsStore.Save(_settings with { GlassTaskbar = !_settings.GlassTaskbar });
                        break;
                    case TrayCommand.ToggleStartup:
                        StartupRegistration.Set(!StartupRegistration.IsEnabled);
                        break;
                    case TrayCommand.OpenSettings:
                        SettingsUi.Show(_settingsStore);
                        break;
                    case TrayCommand.Quit:
                        PInvoke.PostQuitMessage(0);
                        break;
                }
                return default;
            case var m when m == _taskbarCreated && m != 0:
                _tray.Add();
                return default;
            case PInvoke.WM_DPICHANGED:
                _scale = (wParam.Value & 0xFFFF) / 96f;
                PlaceWindow();
                return default;
            case PInvoke.WM_POWERBROADCAST when wParam.Value == PInvoke.PBT_APMPOWERSTATUSCHANGE:
                OnPowerChanged();
                return (LRESULT)1;
            case PInvoke.WM_DISPLAYCHANGE:
                if (_settings.Monitor == MonitorMode.Primary)
                    _monitor = PInvoke.MonitorFromPoint(default, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
                PlaceWindow();
                _occlusion.Evaluate();
                return default;
            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return default;
        }
        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam) =>
        s_instance is { _hwnd.IsNull: false } window
            ? window.HandleMessage(hwnd, msg, wParam, lParam)
            : PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

    private static unsafe HWND CreateNativeWindow()
    {
        var module = PInvoke.GetModuleHandle((char*)null);
        var instance = new HINSTANCE(module.Value);
        fixed (char* className = ClassName)
        fixed (char* title = "Islet")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = Procedure,
                hInstance = instance,
                hCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW),
                lpszClassName = className,
            };
            PInvoke.RegisterClassEx(in wc);

            var hwnd = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW |
                WINDOW_EX_STYLE.WS_EX_TOPMOST | WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                className, title, WINDOW_STYLE.WS_POPUP,
                0, 0, 1, 1, HWND.Null, HMENU.Null, instance, null);
            if (hwnd.IsNull)
                throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
            return hwnd;
        }
    }
}
