using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Islet.App.Services;
using Islet.Core.Settings;

namespace Islet.App.Settings;

public sealed class RuleRow : INotifyPropertyChanged
{
    private string _process = "";
    private RuleBehaviour _behaviour = RuleBehaviour.Hide;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Process
    {
        get => _process;
        set { _process = value; PropertyChanged?.Invoke(this, new(nameof(Process))); }
    }

    public RuleBehaviour Behaviour
    {
        get => _behaviour;
        set { _behaviour = value; PropertyChanged?.Invoke(this, new(nameof(Behaviour))); }
    }
}

internal sealed partial class SettingsWindow : System.Windows.Window
{
    // Same order as the Language combo box items.
    private static readonly string[] Languages = ["", "en", "hi"];

    private readonly SettingsStore _store;
    private readonly ObservableCollection<RuleRow> _rules = [];
    private readonly ObservableCollection<string> _searchFolders = [];
    private bool _searchFoldersEdited;
    private readonly DispatcherTimer _saveTimer;
    private bool _loading;

    public SettingsWindow(SettingsStore store)
    {
        _store = store;
#pragma warning disable WPF0001
        ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
        InitializeComponent();

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _saveTimer.Tick += (_, _) =>
        {
            _saveTimer.Stop();
            Save();
        };

        BehaviourColumn.ItemsSource = Enum.GetValues<RuleBehaviour>();
        Rules.ItemsSource = _rules;
        FilePath.Text = SettingsStore.FilePath;
        SidebarVersion.Text = Services.UpdateService.Current.ToString(3);
        Load(store.Current);
        Wire();
        Nav.SelectionChanged += (_, _) => ShowSection();
        // Developer switch for screenshots: ISLET_SETTINGS_PAGE=<sidebar index> opens on that page.
        Nav.SelectedIndex = int.TryParse(Environment.GetEnvironmentVariable("ISLET_SETTINGS_PAGE"), out var page) ? page : 0;
        SourceInitialized += (_, _) => UseDarkTitleBar();
    }

    private void Load(AppSettings s)
    {
        _loading = true;
        StartWithWindows.IsChecked = StartupRegistration.IsEnabled;
        ExpandOnHover.IsChecked = s.ExpandOnHover;
        AutoHide.IsChecked = s.AutoHide;
        HideInFullscreen.IsChecked = s.HideInFullscreen;
        Monitor.SelectedIndex = s.Monitor == MonitorMode.FollowActiveWindow ? 1 : 0;
        LanguageChoice.SelectedIndex = Array.IndexOf(Languages, s.Language) is var i and >= 0 ? i : 0;
        GlassTint.Value = Math.Round(s.GlassTint * 100);
        TintValue.Text = $"{GlassTint.Value:0}%";
        PrivacyDots.IsChecked = s.PrivacyDots;
        HudVolume.IsChecked = s.Huds.Volume;
        HudReplaceFlyout.IsChecked = s.Huds.ReplaceVolumeFlyout;
        HudBrightness.IsChecked = s.Huds.Brightness;
        HudLockKeys.IsChecked = s.Huds.LockKeys;
        HudPower.IsChecked = s.Huds.Power;
        HudAudioDevice.IsChecked = s.Huds.AudioDevice;
        HudMicrophone.IsChecked = s.Huds.Microphone;
        HudCopied.IsChecked = s.Huds.Copied;
        ClipboardHistory.IsChecked = s.ClipboardHistory;
        GlassTaskbar.IsChecked = s.GlassTaskbar;
        TaskbarAllDisplays.IsChecked = s.TaskbarAllDisplays;
        AgentActivity.IsChecked = s.AgentActivity;
        Lyrics.IsChecked = s.Lyrics;
        WeatherCity.Text = s.WeatherCity;
        LoadFocusFields(s.Focus);
        StreamChat.IsChecked = s.StreamChat;
        TwitchChannel.Text = s.TwitchChannel;
        YouTubeChat.Text = s.YouTubeChat;
        YouTubeApiKey.Password = s.YouTubeApiKey;
        WallpaperVideo.Text = s.WallpaperVideo;
        AutoUpdate.IsChecked = s.AutoUpdate;
        MirrorNotifications.IsChecked = s.MirrorNotifications;
        FpsCounter.IsChecked = s.FpsCounter;
        FpsOverlay.IsChecked = s.FpsOverlay;
        RecordSystemSound.IsChecked = s.RecordSystemSound;
        RecordMicrophone.IsChecked = s.RecordMicrophone;
        VersionText.Text = Loc.F(Strings.Settings_VersionLine, Services.UpdateService.Current.ToString(3), Services.UpdateService.Repository);
        ClipHotkey.Text = s.ClipboardHotkey;
        MicHotkey.Text = s.MicrophoneMuteHotkey;
        BrightnessUpHotkey.Text = s.BrightnessUpHotkey;
        BrightnessDownHotkey.Text = s.BrightnessDownHotkey;
        LauncherEnabled.IsChecked = s.Launcher;
        LauncherHotkey.Text = s.LauncherHotkey;
        ShowLauncherStatus();
        _searchFolders.Clear();
        foreach (var folder in s.LauncherFolders ?? FolderIndex.DefaultFolders())
            _searchFolders.Add(folder);
        _searchFoldersEdited = s.LauncherFolders is not null;
        _rules.Clear();
        foreach (var rule in s.Rules)
            _rules.Add(new RuleRow { Process = rule.Process, Behaviour = rule.Behaviour });
        ShowError(_store.LastError is { } error ? Loc.F(Strings.Settings_ReadFailed, error) : null);
        _loading = false;
    }

    private void Wire()
    {
        foreach (var box in new[] { ExpandOnHover, AutoHide, HideInFullscreen, PrivacyDots, HudVolume, HudReplaceFlyout, HudBrightness, HudLockKeys, HudPower, HudAudioDevice, HudMicrophone, HudCopied, ClipboardHistory, LauncherEnabled, GlassTaskbar, TaskbarAllDisplays, AgentActivity, Lyrics, StreamChat, AutoUpdate, MirrorNotifications, FpsCounter, FpsOverlay, RecordSystemSound, RecordMicrophone, FocusAutoStart, FocusSound })
        {
            box.Checked += (_, _) => QueueSave();
            box.Unchecked += (_, _) => QueueSave();
        }
        StartWithWindows.Checked += (_, _) => StartupRegistration.Set(true);
        StartWithWindows.Unchecked += (_, _) => StartupRegistration.Set(false);
        Monitor.SelectionChanged += (_, _) => QueueSave();
        LanguageChoice.SelectionChanged += (_, _) => QueueSave();
        GlassTint.ValueChanged += (_, _) =>
        {
            TintValue.Text = $"{GlassTint.Value:0}%";
            QueueSave();
        };
        MicHotkey.TextChanged += (_, _) => QueueSave();
        ClipHotkey.TextChanged += (_, _) => QueueSave();
        BrightnessUpHotkey.TextChanged += (_, _) => QueueSave();
        BrightnessDownHotkey.TextChanged += (_, _) => QueueSave();
        LauncherHotkey.TextChanged += (_, _) => QueueSave();
        Launcher.LauncherHost.StatusChanged += OnLauncherStatus;
        Closed += (_, _) => Launcher.LauncherHost.StatusChanged -= OnLauncherStatus;
        WeatherCity.TextChanged += (_, _) => QueueSave();
        foreach (var box in new[] { FocusMinutes, ShortBreakMinutes, LongBreakMinutes, FocusCycle, FocusGoal })
            box.TextChanged += (_, _) => QueueSave();
        // The island changes durations too (wheel, steppers, chips); keep these fields in step so a save here doesn't undo that.
        _store.Changed += OnStoreChanged;
        Closed += (_, _) => _store.Changed -= OnStoreChanged;
        TwitchChannel.TextChanged += (_, _) => QueueSave();
        YouTubeChat.TextChanged += (_, _) => QueueSave();
        YouTubeApiKey.PasswordChanged += (_, _) => QueueSave();
        WallpaperVideo.TextChanged += (_, _) => QueueSave();
        BrowseWallpaper.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = Strings.Settings_ChooseVideo,
                Filter = Strings.Settings_VideoFilter,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            };
            if (dialog.ShowDialog(this) == true)
                WallpaperVideo.Text = dialog.FileName;
        };
        ClearWallpaper.Click += (_, _) => WallpaperVideo.Text = "";
        SearchFolderList.ItemsSource = _searchFolders;
        AddSearchFolder.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Strings.Settings_AddFolder, Multiselect = true };
            if (dialog.ShowDialog(this) != true)
                return;
            foreach (var folder in dialog.FolderNames)
            {
                if (!_searchFolders.Contains(folder, StringComparer.OrdinalIgnoreCase))
                    _searchFolders.Add(folder);
            }
            _searchFoldersEdited = true;
            QueueSave();
        };
        _rules.CollectionChanged += OnRulesChanged;
        Rules.RowEditEnding += (_, _) => QueueSave();
        RemoveRule.Click += (_, _) =>
        {
            if (Rules.SelectedItem is RuleRow row)
                _rules.Remove(row);
        };
        RunningApps.DropDownOpened += (_, _) => FillRunningApps();
        RunningApps.SelectionChanged += (_, _) =>
        {
            if (RunningApps.SelectedItem is not string name)
                return;
            if (!_rules.Any(r => string.Equals(r.Process, name, StringComparison.OrdinalIgnoreCase)))
                _rules.Add(new RuleRow { Process = name, Behaviour = RuleBehaviour.Hide });
            RunningApps.SelectedItem = null;
        };
        HookSetup.Text = Services.AgentHooks.SetupJson;
        CopyHookSetup.Click += (_, _) => System.Windows.Clipboard.SetText(Services.AgentHooks.SetupJson);
        OpenFile.Click += (_, _) => Process.Start(new ProcessStartInfo(SettingsStore.FilePath) { UseShellExecute = true });
    }

    // One section at a time, picked from the sidebar.
    private void ShowSection()
    {
        if (Nav.SelectedItem is not ListBoxItem { Tag: string tag } item)
            return;
        foreach (var section in new FrameworkElement[] { GeneralSection, IslandSection, AlertsSection, TaskbarSection, WidgetsSection, StreamsSection, AgentsSection, GamingSection, WallpaperSection, ClipboardSection, KeysSection, RulesSection, AboutSection })
            section.Visibility = Equals(section.Tag, tag) ? Visibility.Visible : Visibility.Collapsed;
        SectionTitle.Text = ((item.Content as StackPanel)?.Children.OfType<TextBlock>().LastOrDefault())?.Text ?? tag;
        ContentScroll.ScrollToTop();
    }

    private unsafe void UseDarkTitleBar()
    {
        var hwnd = new global::Windows.Win32.Foundation.HWND(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        global::Windows.Win32.Foundation.BOOL dark = true;
        global::Windows.Win32.PInvoke.DwmSetWindowAttribute(hwnd, global::Windows.Win32.Graphics.Dwm.DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, (uint)sizeof(global::Windows.Win32.Foundation.BOOL));
    }

    private void OnRemoveSearchFolder(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string folder })
            return;
        _searchFolders.Remove(folder);
        _searchFoldersEdited = true;
        QueueSave();
    }

    private void OnRulesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (RuleRow row in e.NewItems ?? Array.Empty<RuleRow>())
            row.PropertyChanged += (_, _) => QueueSave();
        QueueSave();
    }

    private void FillRunningApps()
    {
        var names = Process.GetProcesses()
            .Where(p =>
            {
                using (p)
                    return p.MainWindowHandle != 0 && p.Id != Environment.ProcessId;
            })
            .Select(p => p.ProcessName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        RunningApps.ItemsSource = names;
    }

    private void QueueSave()
    {
        if (_loading)
            return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void OnLauncherStatus() => Dispatcher.BeginInvoke(ShowLauncherStatus);

    private void ShowLauncherStatus()
    {
        var status = Launcher.LauncherHost.Status;
        string? text = status.Requested.Length == 0 || status.Active == status.Requested
            ? null
            : status.Active is { } active
                ? Loc.F(Strings.Settings_LauncherFallback, status.Requested, active)
                : Loc.F(Strings.Settings_LauncherTaken, status.Requested);
        LauncherHotkeyStatus.Text = text ?? "";
        LauncherHotkeyStatus.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void LoadFocusFields(Islet.Core.Widgets.FocusSettings focus)
    {
        var loading = _loading;
        _loading = true;
        FocusMinutes.Text = focus.FocusMinutes.ToString(System.Globalization.CultureInfo.CurrentCulture);
        ShortBreakMinutes.Text = focus.ShortBreakMinutes.ToString(System.Globalization.CultureInfo.CurrentCulture);
        LongBreakMinutes.Text = focus.LongBreakMinutes.ToString(System.Globalization.CultureInfo.CurrentCulture);
        FocusCycle.Text = focus.SessionsBeforeLongBreak.ToString(System.Globalization.CultureInfo.CurrentCulture);
        FocusGoal.Text = focus.DailyGoal.ToString(System.Globalization.CultureInfo.CurrentCulture);
        FocusAutoStart.IsChecked = focus.AutoStartNext;
        FocusSound.IsChecked = focus.Sound;
        _loading = loading;
    }

    private Islet.Core.Widgets.FocusSettings ReadFocusFields(Islet.Core.Widgets.FocusSettings saved)
    {
        static int Read(System.Windows.Controls.TextBox box, int fallback, int min, int max) =>
            int.TryParse(box.Text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.CurrentCulture, out var value)
                ? Math.Clamp(value, min, max)
                : fallback;
        const int min = Islet.Core.Widgets.FocusSettings.MinMinutes;
        const int max = Islet.Core.Widgets.FocusSettings.MaxMinutes;
        return saved with
        {
            FocusMinutes = Read(FocusMinutes, saved.FocusMinutes, min, max),
            ShortBreakMinutes = Read(ShortBreakMinutes, saved.ShortBreakMinutes, min, max),
            LongBreakMinutes = Read(LongBreakMinutes, saved.LongBreakMinutes, min, max),
            SessionsBeforeLongBreak = Read(FocusCycle, saved.SessionsBeforeLongBreak, 1, 12),
            DailyGoal = Read(FocusGoal, saved.DailyGoal, 1, 50),
            AutoStartNext = FocusAutoStart.IsChecked == true,
            Sound = FocusSound.IsChecked == true,
        };
    }

    private void OnStoreChanged(AppSettings settings) => Dispatcher.BeginInvoke(() =>
    {
        if (settings.Focus != ReadFocusFields(settings.Focus))
            LoadFocusFields(settings.Focus);
    });

    private void Save()
    {
        var current = _store.Current;
        var allValid = true;
        string Shortcut(System.Windows.Controls.TextBox box, string saved)
        {
            var text = box.Text.Trim();
            if (text.Length == 0)
                return "";
            if (Hotkey.TryParse(text, out var hotkey))
                return hotkey.ToString();
            allValid = false;
            return saved;
        }
        var mic = Shortcut(MicHotkey, current.MicrophoneMuteHotkey);
        var clip = Shortcut(ClipHotkey, current.ClipboardHotkey);
        var brightnessUp = Shortcut(BrightnessUpHotkey, current.BrightnessUpHotkey);
        var brightnessDown = Shortcut(BrightnessDownHotkey, current.BrightnessDownHotkey);
        var launcher = Shortcut(LauncherHotkey, current.LauncherHotkey);
        HotkeyHint.Text = allValid
            ? Strings.Settings_HotkeyHint
            : Strings.Settings_HotkeyInvalid;

        var settings = current with
        {
            ExpandOnHover = ExpandOnHover.IsChecked == true,
            AutoHide = AutoHide.IsChecked == true,
            HideInFullscreen = HideInFullscreen.IsChecked == true,
            Monitor = Monitor.SelectedIndex == 1 ? MonitorMode.FollowActiveWindow : MonitorMode.Primary,
            GlassTint = (float)(GlassTint.Value / 100.0),
            PrivacyDots = PrivacyDots.IsChecked == true,
            MicrophoneMuteHotkey = mic,
            ClipboardHotkey = clip,
            BrightnessUpHotkey = brightnessUp,
            BrightnessDownHotkey = brightnessDown,
            Launcher = LauncherEnabled.IsChecked == true,
            LauncherHotkey = launcher,
            LauncherFolders = _searchFoldersEdited ? [.. _searchFolders] : current.LauncherFolders,
            ClipboardHistory = ClipboardHistory.IsChecked == true,
            GlassTaskbar = GlassTaskbar.IsChecked == true,
            TaskbarAllDisplays = TaskbarAllDisplays.IsChecked == true,
            AgentActivity = AgentActivity.IsChecked == true,
            Lyrics = Lyrics.IsChecked == true,
            WeatherCity = WeatherCity.Text.Trim(),
            Focus = ReadFocusFields(current.Focus),
            StreamChat = StreamChat.IsChecked == true,
            TwitchChannel = TwitchChannel.Text.Trim(),
            YouTubeChat = YouTubeChat.Text.Trim(),
            YouTubeApiKey = YouTubeApiKey.Password.Trim(),
            WallpaperVideo = WallpaperVideo.Text,
            AutoUpdate = AutoUpdate.IsChecked == true,
            Language = Languages[Math.Max(0, LanguageChoice.SelectedIndex)],
            MirrorNotifications = MirrorNotifications.IsChecked == true,
            FpsCounter = FpsCounter.IsChecked == true,
            FpsOverlay = FpsOverlay.IsChecked == true,
            RecordSystemSound = RecordSystemSound.IsChecked == true,
            RecordMicrophone = RecordMicrophone.IsChecked == true,
            Huds = new HudSettings
            {
                Volume = HudVolume.IsChecked == true,
                ReplaceVolumeFlyout = HudReplaceFlyout.IsChecked == true,
                Brightness = HudBrightness.IsChecked == true,
                LockKeys = HudLockKeys.IsChecked == true,
                Power = HudPower.IsChecked == true,
                AudioDevice = HudAudioDevice.IsChecked == true,
                Microphone = HudMicrophone.IsChecked == true,
                Copied = HudCopied.IsChecked == true,
            },
            Rules = _rules
                .Where(r => !string.IsNullOrWhiteSpace(r.Process))
                .Select(r => new AppRule(r.Process.Trim(), r.Behaviour))
                .ToList(),
        };

        try
        {
            _store.Save(settings);
            ShowError(null);
        }
        catch (IOException e)
        {
            ShowError(Loc.F(Strings.Settings_SaveFailed, e.Message));
        }
    }

    private void ShowError(string? message)
    {
        ErrorText.Text = message ?? "";
        ErrorText.Visibility = message is null ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    }
}
