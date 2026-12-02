namespace Islet.Core.Launcher;

// Which top-level folders of a drive are searched by default: the user's own folders, not Windows, installed programs,
// the profile (already in the Windows index) or toolchains full of files nobody opens by name.
public static class SearchFolders
{
    private static readonly string[] Excluded =
    [
        "Windows", "Program Files", "Program Files (x86)", "ProgramData", "Users", "Documents and Settings",
        "System Volume Information", "Recovery", "PerfLogs", "found.000", "Config.Msi", "OneDriveTemp", "Intel", "AMD", "NVIDIA",
        "msys64", "cygwin64", "nvm4w", "venv", "mongodb-tools", "GradleBuilds", "inetpub", "eSupport", "tmp", "temp", "Drivers",
    ];

    private static readonly string[] ExcludedPrefixes = ["$", ".", "Ruby", "Python", "MinGW", "Strawberry"];

    public static bool IsDefaultRoot(string name, FileAttributes attributes) =>
        (attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0
        && !Excluded.Contains(name, StringComparer.OrdinalIgnoreCase)
        && !ExcludedPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase));
}
