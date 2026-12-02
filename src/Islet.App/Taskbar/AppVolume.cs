using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace Islet.App.Taskbar;

// One app's audio session on the default speakers, as shown in the Quick Settings flyout.
internal sealed class AppVolume(AudioSessionControl session, string name)
{
    public string Name { get; } = name;

    public double Volume
    {
        get => Math.Round(session.SimpleAudioVolume.Volume * 100);
        set => session.SimpleAudioVolume.Volume = (float)Math.Clamp(value / 100, 0, 1);
    }

    public static List<AppVolume> Active(MMDevice speakers)
    {
        var result = new List<AppVolume>();
        var sessions = speakers.AudioSessionManager.Sessions;
        for (var i = 0; i < sessions.Count; i++)
        {
            var session = sessions[i];
            if (session.IsSystemSoundsSession || session.State == NAudio.CoreAudioApi.Interfaces.AudioSessionState.AudioSessionStateExpired)
                continue;
            if (NameOf(session) is { } name && result.All(r => r.Name != name))
                result.Add(new AppVolume(session, name));
        }
        return result;
    }

    private static string? NameOf(AudioSessionControl session)
    {
        if (!string.IsNullOrWhiteSpace(session.DisplayName) && !session.DisplayName.StartsWith('@'))
            return session.DisplayName;
        try
        {
            using var process = Process.GetProcessById((int)session.GetProcessID);
            var description = process.MainModule?.FileVersionInfo.FileDescription;
            return string.IsNullOrWhiteSpace(description) ? process.ProcessName : description;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
