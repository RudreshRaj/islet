using Islet.Core.Notifications;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Islet.App.Services;

internal sealed record MirroredNotification(string App, string Title, string Body);

// Shows other apps' toasts in the island: a short alert for each new one, and the full list for the
// Notifications tab. Needs the package identity and the user's one-time consent.
internal sealed class NotificationMirror(
    Action<MirroredNotification> onNotification,
    Action<IReadOnlyList<NotificationItem>> onList) : IDisposable
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(2);

    private readonly HashSet<uint> _seen = [];
    private readonly Dictionary<string, byte[]?> _icons = [];
    private readonly object _iconGate = new();
    private UserNotificationListener? _listener;
    private Timer? _timer;
    private int _busy;
    private bool _primed;

    public byte[]? Icon(string appId)
    {
        lock (_iconGate)
            return _icons.GetValueOrDefault(appId);
    }

    public async Task StartAsync()
    {
        if (!PackageIdentity.Present)
            return;
        try
        {
            _listener = UserNotificationListener.Current;
            if (await _listener.RequestAccessAsync() != UserNotificationListenerAccessStatus.Allowed)
                return;
            // The NotificationChanged event needs a background task registration; polling is simpler and cheap.
            _timer = new Timer(_ => _ = CheckAsync(), null, TimeSpan.Zero, Poll);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            CrashLog.Write("notifications", e.Message);
        }
    }

    public void Remove(IEnumerable<uint> ids)
    {
        if (_listener is null)
            return;
        foreach (var id in ids)
            _listener.RemoveNotification(id);
        _ = CheckAsync();
    }

    // Classic apps register their AUMID with a Start menu shortcut, so shell:AppsFolder opens packaged and classic apps alike.
    public static void OpenApp(string appId)
    {
        if (appId.Length > 0)
            System.Diagnostics.Process.Start("explorer.exe", $@"shell:AppsFolder\{appId}");
        else
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-actioncenter:") { UseShellExecute = true });
    }

    public void ClearAll()
    {
        _listener?.ClearNotifications();
        _ = CheckAsync();
    }

    public void Dispose() => _timer?.Dispose();

    private async Task CheckAsync()
    {
        if (_listener is null || Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            var current = await _listener.GetNotificationsAsync(NotificationKinds.Toast);
            var items = new List<NotificationItem>();
            foreach (var notification in current.OrderBy(n => n.CreationTime))
            {
                var info = notification.AppInfo;
                var appId = info?.AppUserModelId ?? "";
                if (IsOurs(info))
                    continue;
                var binding = notification.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                var app = info?.DisplayInfo?.DisplayName is { Length: > 0 } name ? name : "Notification";
                var item = new NotificationItem(notification.Id, appId, app, texts.ElementAtOrDefault(0) ?? "", string.Join(" ", texts.Skip(1)), notification.CreationTime);
                items.Add(item);
                await LoadIconAsync(info);
                if (_seen.Add(notification.Id) && _primed)
                    onNotification(new MirroredNotification(app, item.Title, item.Body));
            }
            _seen.IntersectWith(current.Select(n => n.Id));
            _primed = true;
            onList(items);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private static bool IsOurs(Windows.ApplicationModel.AppInfo? info)
    {
        try
        {
            return info is not null && info.PackageFamilyName == Windows.ApplicationModel.Package.Current.Id.FamilyName;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private async Task LoadIconAsync(Windows.ApplicationModel.AppInfo? info)
    {
        if (info?.AppUserModelId is not { Length: > 0 })
            return;
        lock (_iconGate)
        {
            if (_icons.ContainsKey(info.AppUserModelId))
                return;
            _icons[info.AppUserModelId] = null;
        }
        try
        {
            // Classic (unpackaged) senders have no logo at all.
            if (info.DisplayInfo?.GetLogo(new Windows.Foundation.Size(64, 64)) is not { } logo)
                return;
            using var stream = await logo.OpenReadAsync();
            var bytes = new byte[stream.Size];
            using var reader = new Windows.Storage.Streams.DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            reader.ReadBytes(bytes);
            lock (_iconGate)
                _icons[info.AppUserModelId] = bytes;
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException or ArgumentException or FileNotFoundException)
        {
            // Some senders (classic apps without a package) have no logo; the row shows their initial instead.
        }
    }
}
