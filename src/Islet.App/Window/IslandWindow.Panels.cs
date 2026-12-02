using System.Diagnostics;
using System.Text.Json;
using Islet.App.Scene;
using Islet.App.Services;
using Islet.Core.Agents;
using Islet.Core.Audio;
using Islet.Core.Clipboard;
using Islet.Core.Controls;
using Islet.Core.Island;
using Windows.Win32;

namespace Islet.App.Window;

internal sealed partial class IslandWindow
{
    private static readonly TimeSpan PinnedWithoutPointer = TimeSpan.FromSeconds(8);

    private int _scroll;
    private int _selected = -1;
    private int _hovered = -1;
    private TimeSpan? _pinDeadline;
    private bool _pointerInside;
    private bool _openedByKeyboard;

    private readonly Islet.Core.Stats.SystemStats _stats = new();
    private SystemStatsService? _statsService;
    private DeviceBatteryService? _deviceBatteries;
    private NotificationMirror? _notifications;
    private IReadOnlyList<Islet.Core.Notifications.NotificationGroup> _notificationGroups = [];

    private PanelView View => new(_history, _shelf, ControlsView, _stats, _agents, FocusViewState, _weather, _nextEvent, _fpsReading, _fps?.Status ?? FpsStatus.Off, _notificationGroups, appId => _notifications?.Icon(appId), Demo || PackageIdentity.Present, _scroll, _selected, _hovered, _openedByKeyboard && _island.Panel == IslandPanel.Clipboard, ClipMatches, _clipQuery, _notes, _noteDraft, _inputHovered, CallPanel.View, _chat, ChatStatusLine, _shelfMenu);

    private void InitPanels()
    {
        _clipboard = new ClipboardService(_hwnd);
        _controls = new QuickControlsService(Post, () => _dirty = true);
        _statsService = new SystemStatsService(sample => Post(() =>
        {
            _stats.Add(sample);
            if (_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Stats)
                _dirty = true;
            if (_agents.Expire(DateTimeOffset.Now))
                AgentsChanged();
            CheckTimer();
            CheckReminders();
            UpdateChatActivity();
            if (_calendarTicks++ % 300 == 0)
                _ = RefreshCalendarAsync();
        }));
        _statsService.Start();
        _deviceBatteries = new DeviceBatteryService(alerts => Post(() =>
        {
            var alert = alerts[^1];
            var label = alert.Kind == Islet.Core.Devices.DeviceAlertKind.Connected ? Loc.F(Strings.Devices_Connected, alert.Device.Name) : Loc.F(Strings.Devices_BatteryLow, alert.Device.Name);
            ShowHud(new HudState(HudKind.Power, alert.Device.Percent / 100f, IsOn: false, Label: label));
        }));
        _deviceBatteries.Start();
        _notifications = new NotificationMirror(n => Post(() =>
        {
            if (!Demo && _settings.MirrorNotifications && _island.Mode != IslandMode.Expanded)
                Change(() => _island.ShowHud(HudState.Notification(n.App, n.Title), Now, TimeSpan.FromSeconds(4)));
        }), items => Post(() =>
        {
            if (Demo)
                return;
            _notificationGroups = Islet.Core.Notifications.NotificationFeed.Group(items);
            _taskbar.SetNotificationCount(items.Count);
            _scroll = Math.Min(_scroll, Math.Max(0, _notificationGroups.Count - 1));
            if (_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Notifications)
                _dirty = true;
        }));
        _ = _notifications.StartAsync();
        _weatherService = new WeatherService(weather => Post(() => Change(() => _weather = Demo ? _weather : weather)));
        _dropTarget = new ShelfDropTarget(
            onEnter: () => Change(() =>
            {
                _island.Pin(IslandPanel.Shelf, Now);
                _pinDeadline = null;
            }),
            onLeave: () => ClosePinned(),
            onDrop: files => Change(() =>
            {
                if (_shelf.Add(files) > 0)
                    SaveShelf();
                _pinDeadline = Now + ShelfAfterDrop;
            }));
        PInvoke.RegisterDragDrop(_hwnd, _dropTarget);
        LoadClipboard();
        LoadNotes();
    }

    private void DisposePanels()
    {
        StopRecordingForExit();
        PInvoke.RevokeDragDrop(_hwnd);
        _controls?.Dispose();
        _statsService?.Dispose();
        _agentServer?.Dispose();
        _chatService?.Dispose();
        _weatherService?.Dispose();
        _deviceBatteries?.Dispose();
        _notifications?.Dispose();
        _callService?.Dispose();
        _fps?.Dispose();
        _fpsOverlay.Close();
        _clipboard?.Dispose();
    }

    // From the taskbar's bell: open the Notifications tab and keep it open until the pointer has been and gone.
    private void OpenNotificationsPanel()
    {
        Change(() =>
        {
            _scroll = 0;
            _openedByKeyboard = false;
            _pointerInside = false;
            _pinDeadline = Now + PinnedWithoutPointer;
            _island.Pin(IslandPanel.Notifications, Now);
        });
    }

    private void ClosePinned()
    {
        if (!_island.IsPinned)
            return;
        Change(() =>
        {
            _pinDeadline = null;
            _openedByKeyboard = false;
            _selected = -1;
            _clipQuery = "";
            _noteDraft = null;
            _taskDraft = null;
            _island.Unpin(Now);
        });
    }

    private Core.Geometry.RectF CurrentRect => IslandLayout.IslandRect(_island.Width, _island.Height);

    private int PanelItemCount => _island.Panel switch
    {
        IslandPanel.Clipboard => ClipMatches.Count,
        IslandPanel.Notes => _notes.Notes.Count,
        IslandPanel.Shelf => _shelf.Files.Count,
        IslandPanel.Agents => _agents.Sessions.Count,
        IslandPanel.Notifications => _notificationGroups.Count,
        _ => 0,
    };

    private IslandHit? PanelHitTest(float x, float y)
    {
        var hit = IslandLayout.HitTest(CurrentRect, _island.Panel, x, y, _island.Media?.Timeline is { IsKnown: true }, PanelItemCount, _scroll, _island.ChatTab);
        if (hit is { Kind: HitKind.Tab })
            return hit;
        // A waiting question replaces the session list; an open shelf menu sits on top of its tile.
        if (_island.Panel == IslandPanel.Agents && _agents.Asking?.Ask?.Current is { } question)
            return IslandLayout.AskHitTest(CurrentRect, question.Options.Count, question.MultiSelect, x, y);
        if (_island.Panel == IslandPanel.Shelf && (uint)_shelfMenu < (uint)_shelf.Files.Count && IslandLayout.ShelfMenuHitTest(CurrentRect, _shelfMenu, x, y) is { } menu)
            return menu;
        return hit;
    }

    private void OnPanelClick(IslandHit hit)
    {
        switch (hit.Kind)
        {
            case HitKind.Tab:
                Change(() =>
                {
                    _scroll = 0;
                    _hovered = -1;
                    _noteDraft = null;
                    _taskDraft = null;
                    _island.ShowPanel(hit.Panel, Now);
                });
                if (hit.Panel == IslandPanel.Controls)
                    _controls?.Refresh();
                break;
            case HitKind.Tile:
                OnTile((QuickTile)hit.Index);
                break;
            case HitKind.NotificationRow when hit.Index < _notificationGroups.Count:
                var group = _notificationGroups[hit.Index];
                ClosePinned();
                Change(() => _island.SetHovered(false, Now));
                NotificationMirror.OpenApp(group.AppId);
                _notifications?.Remove(group.Ids);
                break;
            case HitKind.NotificationsClear:
                _notifications?.ClearAll();
                break;
            case HitKind.TimerButton:
                OnTimerButton(hit.Index);
                break;
            case HitKind.TimerCard:
                OpenFocusView(true);
                break;
            case HitKind.FocusBack:
                OpenFocusView(false);
                break;
            case HitKind.FocusRing:
                OnFocusControl(0);
                break;
            case HitKind.FocusControl:
                OnFocusControl(hit.Index);
                break;
            case HitKind.FocusStep:
                AdjustFocus(hit.Index == 0 ? -1 : 1);
                break;
            case HitKind.FocusChip:
                OnFocusChip(hit.Index);
                break;
            case HitKind.FocusTask:
                StartTask();
                break;
            case HitKind.AgentAllow or HitKind.AgentDeny when hit.Index < _agents.Sessions.Count && _agents.Sessions[hit.Index].CanDecide:
                Decide(_agents.Sessions[hit.Index], hit.Kind == HitKind.AgentAllow ? PermissionDecision.Allow : PermissionDecision.Deny);
                break;
            case HitKind.AskOption:
                AnswerAsk(ask => ask.Choose(hit.Index));
                break;
            case HitKind.AskNext:
                AnswerAsk(ask => ask.Next());
                break;
            case HitKind.AskTerminal when _agents.Asking is { } asking:
                Decide(asking, PermissionDecision.Ask);
                AgentWindows.Focus(asking);
                break;
            case HitKind.AgentRow or HitKind.AgentAllow or HitKind.AgentDeny when hit.Index < _agents.Sessions.Count:
                var session = _agents.Sessions[hit.Index];
                if (session.CanDecide)
                    Decide(session, PermissionDecision.Ask);
                AgentWindows.Focus(session);
                break;
            case HitKind.NoteInput:
                StartNote();
                break;
            case HitKind.NoteDone:
                RemoveNote(hit.Index);
                break;
            case HitKind.CallButton:
                OnCallButton(hit.Index);
                break;
            case HitKind.Media:
                _ = _media.ExecuteAsync(hit.Media);
                break;
            case HitKind.ClipRow when ClipIndex(hit.Index) is { } index:
                PasteItem(index);
                break;
            case HitKind.ClipPin when ClipIndex(hit.Index) is { } index:
                Change(() => _history.TogglePin(index));
                SaveClipboard();
                break;
            case HitKind.ShelfTile:
                Open(_shelf.Files[hit.Index]);
                break;
            case HitKind.ShelfShare when hit.Index < _shelf.Files.Count:
                ShareService.Share(_hwnd, _shelf.Files[hit.Index], () => Post(() => ShowHud(HudState.Copied(Strings.Shelf_ShareFailed))));
                Change(() => _shelfMenu = -1);
                break;
            case HitKind.ShelfRemove when hit.Index < _shelf.Files.Count:
                Change(() =>
                {
                    _shelf.Remove(hit.Index);
                    _shelfMenu = -1;
                });
                SaveShelf();
                break;
            case HitKind.ShelfCopyAll:
                _clipboard?.Write(ClipItem.FromFiles([.. _shelf.Files], DateTimeOffset.Now));
                ShowHud(HudState.Copied(Loc.F(Strings.Shelf_Copied, _shelf.Files.Count)));
                break;
            case HitKind.ShelfClear:
                Change(_shelf.Clear);
                SaveShelf();
                break;
        }
    }

    private void OnPanelRightClick(IslandHit hit)
    {
        switch (hit.Kind)
        {
            case HitKind.ClipRow or HitKind.ClipPin when ClipIndex(hit.Index) is { } index:
                Change(() => _history.Remove(index));
                SaveClipboard();
                break;
            case HitKind.NoteRow or HitKind.NoteDone:
                RemoveNote(hit.Index);
                break;
            case HitKind.ShelfTile:
                Change(() => _shelfMenu = hit.Index);
                break;
            case HitKind.NotificationRow when hit.Index < _notificationGroups.Count:
                _notifications?.Remove(_notificationGroups[hit.Index].Ids);
                break;
        }
    }

    private void OnWheel(int delta)
    {
        if (_island.Mode == IslandMode.Expanded && _island.Panel == IslandPanel.Chat)
        {
            ScrollChat(delta);
            return;
        }
        if (_island.Mode == IslandMode.Expanded && _island.Panel is IslandPanel.Focus or IslandPanel.Today)
        {
            AdjustFocus(Math.Sign(delta));
            return;
        }
        if (_island.Mode != IslandMode.Expanded || _island.Panel is not (IslandPanel.Clipboard or IslandPanel.Notifications or IslandPanel.Notes))
            return;
        var max = _island.Panel switch
        {
            IslandPanel.Clipboard => Math.Max(0, ClipMatches.Count - IslandLayout.VisibleRows(CurrentRect)),
            IslandPanel.Notes => Math.Max(0, _notes.Notes.Count - IslandLayout.NoteRows(CurrentRect)),
            _ => Math.Max(0, _notificationGroups.Count - IslandLayout.NotificationRows(CurrentRect)),
        };
        Change(() => _scroll = Math.Clamp(_scroll - Math.Sign(delta), 0, max));
    }

    private void UpdateHover(float x, float y)
    {
        var hit = _island.Mode == IslandMode.Expanded ? PanelHitTest(x, y) : null;
        var hovered = hit is
        {
            Kind: HitKind.ClipRow or HitKind.ClipPin or HitKind.ShelfTile or HitKind.Tile or HitKind.AgentRow or HitKind.AgentAllow or HitKind.AgentDeny
            or HitKind.TimerButton or HitKind.NotificationRow or HitKind.NoteRow or HitKind.NoteDone or HitKind.CallButton
            or HitKind.ShelfShare or HitKind.ShelfRemove
        } ? hit.Value.Index : hit?.Kind switch
        {
            HitKind.AskOption => hit.Value.Index,
            HitKind.AskNext => 100,
            HitKind.AskTerminal => 101,
            HitKind.FocusControl => hit.Value.Index,
            HitKind.FocusStep => 10 + hit.Value.Index,
            HitKind.FocusChip => 20 + hit.Value.Index,
            HitKind.FocusBack => 30,
            HitKind.FocusRing => 31,
            HitKind.TimerCard => 40,
            _ => -1,
        };
        var inputHovered = hit?.Kind is HitKind.NoteInput or HitKind.FocusTask;
        if (hovered != _hovered || inputHovered != _inputHovered)
            Change(() =>
            {
                _hovered = hovered;
                _inputHovered = inputHovered;
            });
    }

    private static void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Moved or deleted since it was shelved.
        }
    }

    private static void WriteJson<T>(string path, T value)
    {
        if (Demo)
            return;
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(value));
        }
        catch (IOException)
        {
            // Not worth interrupting the user; the next change saves again.
        }
    }

    private static T? ReadJson<T>(string path)
    {
        try
        {
            return !Demo && File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : default;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return default;
        }
    }
}
