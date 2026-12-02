# Notifications

Other apps' Windows notifications, mirrored into the island and the taskbar. Needs the package identity ([packaging.md](packaging.md)).

## What the user sees

- **New notification:** a 4-second HUD with the app and title (not while the card is open).
- **Notifications tab:** notifications grouped by app, with the app's icon (or a coloured initial), the latest title and text, how long ago, and "+N" for more from the same app.
  - Scroll for more.
  - Right-click a group to dismiss it; "Clear all" is at the bottom.
  - Clicking a row opens that app and clears its group; when the app has no ID to launch it by, the Windows notification centre opens instead.
- **Taskbar bell:** shows the count and opens the Notifications tab.
- **Our own notifications:** a coding agent finishing posts a Windows notification ("<project> is done"), so it also stays in the notification centre.

## How it works

- `NotificationMirror` uses `UserNotificationListener`. On first start Windows asks the user for access. It polls the toast list every 2 s, because the change event needs a background-task registration. Each new item fires the HUD callback, and the full list goes to the tab. Our own package's toasts are skipped, and app logos are loaded once per app and cached.
- `NotificationFeed` (Core) groups the items by app, newest first, and formats "ago".
- `NotificationMirror.OpenApp` launches the app by its AppUserModelID (`explorer.exe shell:AppsFolder\<AUMID>`), falling back to `ms-actioncenter:`.
- `OwnToast` posts toasts with `ToastNotificationManager`; it needs identity too.
- `TaskbarHost.SetNotificationCount` updates the bell badge.

## Key files

- `src/Islet.Core/Notifications/NotificationFeed.cs`
- `src/Islet.App/Services/Notifications/NotificationMirror.cs`, `OwnToast.cs`, `PackageIdentity.cs`
- `src/Islet.App/Window/IslandWindow.Panels.cs` (`InitPanels`, `OpenNotificationsPanel`, click and right-click)
- `src/Islet.App/Scene/IslandScene.Notifications.cs`

## Settings

Alerts and notifications > Show other apps' notifications (controls the HUDs; the tab always lists them). Windows' own access switch is in Settings > Privacy & security > Notifications.

## Testing by hand

- Send yourself a message (WhatsApp, Teams, Outlook): a HUD appears, and the tab and the bell update.
- Without identity, the tab says "Notifications need the package" until `scripts\register-package.ps1` is run.

## Known limits

- Clicking opens the app, not the specific conversation or item the notification was about.
- Do Not Disturb suppresses Windows' banners, but the list still fills.
