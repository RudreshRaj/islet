using Windows.UI.Notifications;

namespace Islet.App.Services;

// Posts our own toast (for example "agent finished") so it also stays in Windows' notification centre.
internal static class OwnToast
{
    public static void Show(string title, string body)
    {
        if (!PackageIdentity.Present)
            return;
        try
        {
            var xml = new Windows.Data.Xml.Dom.XmlDocument();
            xml.LoadXml($"<toast><visual><binding template=\"ToastGeneric\"><text>{System.Security.SecurityElement.Escape(title)}</text><text>{System.Security.SecurityElement.Escape(body)}</text></binding></visual></toast>");
            ToastNotificationManager.CreateToastNotifier().Show(new ToastNotification(xml));
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or ArgumentException)
        {
            CrashLog.Write("toast", e.Message);
        }
    }
}
