namespace Islet.Core.Launcher;

// The search index also covers developer and app data, and hidden dot files and folders, that nobody looks for by name.
public static class FileFilter
{
    private static readonly string[] NoiseFolders =
    [
        "node_modules", "AppData", "ProgramData", "Start Menu", "__pycache__", "site-packages", "bin", "obj", "dist", "build", "target", "vendor", "packages", "pkg",
    ];

    public static bool IsNoiseFolder(string name) =>
        name.StartsWith('.') || NoiseFolders.Contains(name, StringComparer.OrdinalIgnoreCase);

    public static bool IsNoise(string path)
    {
        var parts = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith('.') || (i < parts.Length - 1 && NoiseFolders.Contains(parts[i], StringComparer.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    // Escapes text for use inside a quoted CONTAINS term of a Windows Search SQL query.
    public static string? SearchTerm(string query)
    {
        var cleaned = new string([.. query.Trim().Where(c => c != '"' && c != '\'' && c != '*' && !char.IsControl(c))]);
        return cleaned.Length == 0 ? null : cleaned;
    }
}
