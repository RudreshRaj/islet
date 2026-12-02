namespace Islet.Core.Updates;

public static class ReleaseVersion
{
    public const string AssetName = "Islet-win-x64.zip";

    // Release tags look like "v1.2.3"; anything else is ignored rather than treated as newer.
    public static Version? Parse(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;
        var text = tag.Trim().TrimStart('v', 'V');
        var plus = text.IndexOfAny(['-', '+']);
        if (plus >= 0)
            text = text[..plus];
        return Version.TryParse(text, out var version) ? Normalize(version) : null;
    }

    public static bool IsNewer(string? tag, Version current) =>
        Parse(tag) is { } latest && latest > Normalize(current);

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}
