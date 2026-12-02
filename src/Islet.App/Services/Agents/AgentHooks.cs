using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Islet.Core.Agents;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Islet.App.Services;

internal static class AgentHooks
{
    private static readonly string[] Events = ["SessionStart", "UserPromptSubmit", "PreToolUse", "PermissionRequest", "Notification", "Stop", "StopFailure", "SessionEnd"];

    public static string SetupJson { get; } = Build();

    private static string Build()
    {
        var hooks = new JsonObject();
        foreach (var name in Events)
        {
            hooks[name] = new JsonArray(new JsonObject
            {
                ["hooks"] = new JsonArray(name == "PermissionRequest"
                    ? new JsonObject { ["type"] = "http", ["url"] = $"{AgentHookServer.HookUrl}?hold={AgentHookServer.SuggestedHold}", ["timeout"] = AgentHookServer.SuggestedHold + 10 }
                    : new JsonObject { ["type"] = "http", ["url"] = AgentHookServer.HookUrl, ["timeout"] = 3 }),
            });
        }
        return new JsonObject { ["hooks"] = hooks }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }
}

internal static class AgentWindows
{
    private static readonly string[] Terminals = ["WindowsTerminal", "Code", "Cursor", "pwsh", "powershell", "cmd", "wezterm-gui", "alacritty"];

    // Hook events carry no window handle, so pick the terminal-like window whose title mentions the project,
    // or failing that the most likely terminal.
    public static void Focus(AgentSession session)
    {
        var candidates = Process.GetProcesses()
            .Where(p => p.MainWindowHandle != 0 && !string.IsNullOrEmpty(p.MainWindowTitle))
            .ToList();
        var window = candidates.FirstOrDefault(p => p.MainWindowTitle.Contains(session.Project, StringComparison.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(p => Terminals.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase));
        foreach (var p in candidates)
        {
            if (p != window)
                p.Dispose();
        }
        if (window is null)
            return;
        var hwnd = new HWND(window.MainWindowHandle);
        if (PInvoke.IsIconic(hwnd))
            PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
        PInvoke.SetForegroundWindow(hwnd);
        window.Dispose();
    }
}
