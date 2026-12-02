using Windows.ApplicationModel.Appointments;

namespace Islet.App.Services;

internal sealed record NextEvent(string Subject, DateTimeOffset Start, bool AllDay);

// Reads the Windows calendar store (accounts added to the Windows Calendar / Mail apps); needs the package identity.
internal static class CalendarReader
{
    public static async Task<NextEvent?> NextAsync()
    {
        if (!PackageIdentity.Present)
            return null;
        try
        {
            var store = await AppointmentManager.RequestStoreAsync(AppointmentStoreAccessType.AllCalendarsReadOnly);
            var options = new FindAppointmentsOptions { MaxCount = 10 };
            options.FetchProperties.Add(AppointmentProperties.Subject);
            options.FetchProperties.Add(AppointmentProperties.StartTime);
            options.FetchProperties.Add(AppointmentProperties.Duration);
            options.FetchProperties.Add(AppointmentProperties.AllDay);
            var now = DateTimeOffset.Now;
            var found = await store.FindAppointmentsAsync(now.Date, TimeSpan.FromDays(2), options);
            var next = found
                .Where(a => a.StartTime + a.Duration > now)
                .OrderBy(a => a.AllDay)
                .ThenBy(a => a.StartTime)
                .FirstOrDefault();
            return next is null ? null : new NextEvent(next.Subject, next.StartTime, next.AllDay);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
