using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using Islet.App.Settings;
using ManagedShell.ShellFolders;

namespace Islet.App.Services;

internal sealed record SourceApp(string Name, byte[]? Icon);

// Name and icon of the app behind a media session, for players that publish no artwork (Netflix or YouTube in a
// browser). Sessions are identified by an app user model ID: a Start-menu app ID ("Chrome", "Pkg!App") or an exe name.
internal static class MediaSourceApp
{
    private static readonly Dictionary<string, SourceApp?> s_cache = [];

    public static void Resolve(string appId, Action<SourceApp?> done) => WpfHost.Dispatcher.BeginInvoke(() =>
    {
        if (s_cache.TryGetValue(appId, out var known))
        {
            done(known);
            return;
        }
        if (ShellPath(appId) is not { } path)
        {
            s_cache[appId] = null;
            done(null);
            return;
        }
        var item = new ShellItem(path);
        void Finish()
        {
            var app = new SourceApp(Clean(item.DisplayName, appId), Encode(item.ExtraLargeIcon as BitmapSource));
            s_cache[appId] = app;
            done(app);
        }
        if (item.ExtraLargeIcon is not null)
        {
            Finish();
            return;
        }
        PropertyChangedEventHandler? handler = null;
        handler = (_, e) =>
        {
            if (e.PropertyName != nameof(ShellItem.ExtraLargeIcon) || item.ExtraLargeIcon is null)
                return;
            item.PropertyChanged -= handler;
            Finish();
        };
        item.PropertyChanged += handler;
    });

    private static string? ShellPath(string appId)
    {
        if (appId.Length == 0)
            return null;
        if (appId.Contains('!') || AppCatalog.Apps.Any(a => a.Target.Equals(appId, StringComparison.OrdinalIgnoreCase)))
            return AppCatalog.ShellPath(appId);
        var exe = Path.GetFileNameWithoutExtension(appId);
        foreach (var process in Process.GetProcessesByName(exe))
        {
            using (process)
            {
                try
                {
                    if (process.MainModule?.FileName is { } file)
                        return file;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                    // Elevated or exiting process; try the next one.
                }
            }
        }
        return null;
    }

    private static string Clean(string? name, string appId)
    {
        var text = string.IsNullOrWhiteSpace(name) ? appId : name;
        return text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? text[..^4] : text;
    }

    private static byte[]? Encode(BitmapSource? icon)
    {
        if (icon is null)
            return null;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(icon));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
