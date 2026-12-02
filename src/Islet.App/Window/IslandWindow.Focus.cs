using Islet.App.Scene;
using Islet.App.Services;
using Islet.App.Settings;
using Islet.Core.Audio;
using Islet.Core.Island;
using Islet.Core.Settings;
using Islet.Core.Widgets;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private static readonly string FocusFile = Path.Combine(SettingsStore.Folder, "focus.json");
    private const int MaxTaskLength = 80;

    private static readonly int[] FocusPresets = [15, 25, 45, 60];
    private static readonly int[] ShortBreakPresets = [5, 10, 15, 20];
    private static readonly int[] LongBreakPresets = [10, 15, 20, 30];

    private readonly FocusTimer _timer = new();
    private readonly FocusHistory _focusHistory = new();
    private string? _taskDraft;

    private sealed record StoredFocus(FocusSnapshot? Timer, List<FocusEntry>? History);

    private static DateTimeOffset TimerNow => DateTimeOffset.Now;

    private static int[] PresetsFor(TimerKind kind) => kind switch
    {
        TimerKind.ShortBreak => ShortBreakPresets,
        TimerKind.LongBreak => LongBreakPresets,
        _ => FocusPresets,
    };

    // Called once at startup, after the settings are applied, so the restored phase uses the saved durations.
    private void LoadFocus()
    {
        if (ReadJson<StoredFocus>(FocusFile) is not { } stored)
            return;
        if (stored.History is { } history)
            _focusHistory.Restore(history);
        // A phase that ended while the app was closed is counted, without an alert long after the fact.
        if (stored.Timer is { } snapshot && _timer.Restore(snapshot, TimerNow) is { } ended)
            Record(ended);
        Change(() => _island.SetTimerActive(_timer.IsActive, Now));
    }

    private void SaveFocus() => WriteJson(FocusFile, new StoredFocus(_timer.Snapshot(TimerNow), [.. _focusHistory.Entries]));

    private void ApplyFocusSettings(AppSettings settings)
    {
        if (settings.Focus != _timer.Settings)
            Change(() => _timer.Configure(settings.Focus));
    }

    private void KeepFocusSetting() =>
        _settingsStore.Save(_settingsStore.Current with { Focus = _timer.Settings });

    private void FocusChanged()
    {
        Change(() => _island.SetTimerActive(_timer.IsActive, Now));
        SaveFocus();
    }

    // Today tab card: 0 = start / pause / resume, 1 = skip, 2 = reset.
    private void OnTimerButton(int index)
    {
        switch (index)
        {
            case 0:
                _timer.Toggle(TimerNow);
                break;
            case 1:
                _timer.Skip(TimerNow);
                break;
            default:
                _timer.Reset();
                break;
        }
        FocusChanged();
    }

    // Focus view: 0 = start / pause / resume, 1 = +5 min, 2 = skip, 3 = reset.
    private void OnFocusControl(int index)
    {
        switch (index)
        {
            case 0:
                _timer.Toggle(TimerNow);
                break;
            case 1 when _timer.IsActive:
                _timer.Adjust(TimeSpan.FromMinutes(5), TimerNow);
                break;
            case 1:
                return;
            case 2:
                _timer.Skip(TimerNow);
                break;
            default:
                _timer.Reset();
                break;
        }
        FocusChanged();
    }

    private void AdjustFocus(int minutes)
    {
        if (_timer.Adjust(TimeSpan.FromMinutes(minutes), TimerNow) is not null)
            KeepFocusSetting();
        FocusChanged();
    }

    private void OnFocusChip(int index)
    {
        var presets = PresetsFor(_timer.Kind);
        if ((uint)index >= (uint)presets.Length)
            return;
        _timer.SetMinutes(presets[index]);
        KeepFocusSetting();
        FocusChanged();
    }

    private void OpenFocusView(bool open) => Change(() =>
    {
        _hovered = -1;
        _taskDraft = null;
        _island.ShowPanel(open ? IslandPanel.Focus : IslandPanel.Today, Now);
    });

    private void CheckTimer()
    {
        if (_timer.Check(TimerNow) is not { } ended)
            return;
        Record(ended);
        SaveFocus();
        var minutes = (int)_timer.Length.TotalMinutes;
        var message = ended.Finished == TimerKind.Focus
            ? Loc.F(ended.Next == TimerKind.LongBreak ? Strings.Focus_DoneLongBreak : Strings.Focus_DoneShortBreak, minutes)
            : Strings.Focus_BreakOver;
        if (_timer.Settings.Sound)
            System.Media.SystemSounds.Asterisk.Play();
        OwnToast.Show(Strings.Focus_ToastTitle, message);
        // Already looking at the timer: the view itself shows the change, so no alert on top of it.
        var watching = _island.Mode == IslandMode.Expanded && _island.Panel is IslandPanel.Focus or IslandPanel.Today;
        Change(() =>
        {
            _island.SetTimerActive(_timer.IsActive, Now);
            if (!watching)
                _island.ShowHud(HudState.Timer(message), Now, TimeSpan.FromSeconds(5));
        });
    }

    private void Record(PhaseEnd ended)
    {
        if (ended.Finished != TimerKind.Focus)
            return;
        _focusHistory.Add(new FocusEntry(DateTimeOffset.Now, (int)Math.Round(ended.Length.TotalMinutes), _timer.Task));
    }

    private FocusView FocusViewState
    {
        get
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var (minutes, sessions) = _focusHistory.Day(today);
            return new FocusView(_timer, TimerNow, PresetsFor(_timer.Kind), minutes, sessions, _focusHistory.Week(today), _taskDraft);
        }
    }

    private bool TypingTask => _taskDraft is not null && _island.Panel == IslandPanel.Focus;

    private void StartTask() => Change(() =>
    {
        _taskDraft ??= _timer.Task;
        _openedByKeyboard = false;
        _island.Pin(IslandPanel.Focus, Now);
        _pinDeadline = _pointerInside ? null : Now + TypingIdle;
    });

    private bool OnTaskKey(HookedKey key)
    {
        switch (key)
        {
            case HookedKey.Escape:
                EndTask();
                return true;
            case HookedKey.Enter:
                _timer.Task = _taskDraft!.Trim();
                SaveFocus();
                EndTask();
                return true;
            case HookedKey.Backspace:
                if (_taskDraft!.Length > 0)
                    Change(() => _taskDraft = _taskDraft[..^1]);
                KeepTyping();
                return true;
            default:
                return false;
        }
    }

    private void OnTaskChar(char c)
    {
        if (_taskDraft!.Length < MaxTaskLength)
            Change(() => _taskDraft += c);
        KeepTyping();
    }

    private void EndTask() => Change(() =>
    {
        _taskDraft = null;
        if (!_pointerInside)
            _pinDeadline = Now + TimeSpan.FromSeconds(1.5);
    });
}
