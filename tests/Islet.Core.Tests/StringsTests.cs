using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Islet.Core.Tests;

public partial class StringsTests
{
    private static readonly string Repo = FindRepo();
    private static readonly string StringsFolder = Path.Combine(Repo, "src", "Islet.App", "Strings");

    private static readonly Dictionary<string, string> English = Load("Strings.resx");

    public static TheoryData<string> Languages => ["hi"];

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_string_is_translated(string language)
    {
        var translated = Load($"Strings.{language}.resx");
        Assert.Empty(English.Keys.Except(translated.Keys));
        Assert.Empty(translated.Keys.Except(English.Keys));
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Translations_keep_the_placeholders(string language)
    {
        var translated = Load($"Strings.{language}.resx");
        var mismatched = English
            .Where(e => translated.TryGetValue(e.Key, out var t) && !Placeholders(e.Value).SetEquals(Placeholders(t)))
            .Select(e => e.Key);
        Assert.Empty(mismatched);
    }

    [Fact]
    public void Core_text_keys_exist_with_the_same_English()
    {
        var used = Directory.EnumerateFiles(Path.Combine(Repo, "src", "Islet.Core"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => CoreText().Matches(File.ReadAllText(f)))
            .Select(m => (Key: m.Groups["key"].Value, Text: Regex.Unescape(m.Groups["text"].Value)))
            .ToList();
        Assert.NotEmpty(used);
        Assert.DoesNotContain(used, u => !English.TryGetValue(u.Key, out var text) || text != u.Text);
    }

    private static HashSet<string> Placeholders(string text) => [.. Placeholder().Matches(text).Select(m => m.Value)];

    private static Dictionary<string, string> Load(string file) =>
        XDocument.Load(Path.Combine(StringsFolder, file)).Root!.Elements("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!);

    private static string FindRepo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Islet.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"UiText\.(?:Get|Format)\(""(?<key>[A-Za-z0-9_]+)"", ""(?<text>(?:[^""\\]|\\.)*)""")]
    private static partial Regex CoreText();
}
