using Islet.Core.Geometry;

namespace Islet.Core.Rules;

// Values mirror QUERY_USER_NOTIFICATION_STATE from shellapi.h.
public enum UserNotificationState
{
    NotPresent = 1,
    Busy = 2,
    RunningD3DFullScreen = 3,
    PresentationMode = 4,
    AcceptsNotifications = 5,
    QuietTime = 6,
    App = 7,
}

public static class OcclusionRules
{
    // A maximized window with an auto-hidden taskbar also covers the monitor (its frame even spills past the edges),
    // so only caption-less windows such as F11 browsers, games and video players count as fullscreen.
    public static bool ShouldHide(RectI? foreground, RectI monitor, bool foregroundIsShell, bool foregroundHasCaption, UserNotificationState state)
    {
        if (state is UserNotificationState.RunningD3DFullScreen or UserNotificationState.PresentationMode)
            return true;

        if (foreground is not { } fg || foregroundIsShell || foregroundHasCaption)
            return false;

        return fg.Covers(monitor);
    }
}
