using Islet.Core.Launcher;

namespace Islet.Core.Tests;

public class LauncherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private static LaunchItem App(string name) => new(LaunchKind.App, name, name);

    [Theory]
    [InlineData("chrome", "Google Chrome", LaunchMatch.WordStart - 7)]
    [InlineData("goo", "Google Chrome", LaunchMatch.Prefix - 10)]
    [InlineData("Notepad", "notepad", LaunchMatch.Exact)]
    [InlineData("vsc", "Visual Studio Code", LaunchMatch.Initials)]
    [InlineData("ogle", "Google Chrome", LaunchMatch.Substring)]
    [InlineData("chr goo", "Google Chrome", LaunchMatch.Words)]
    [InlineData("wifi", "Wi-Fi settings", LaunchMatch.WordStart)]
    [InlineData("drive", "One-Dri ve", LaunchMatch.Substring)]
    [InlineData("Code", "VisualStudioCode", LaunchMatch.WordStart - 12)]
    public void Scores_by_match_kind(string query, string name, int expected)
    {
        Assert.Equal(expected, LaunchMatch.Score(query, name));
    }

    [Fact]
    public void Letters_in_order_match_weakly_and_tighter_runs_score_higher()
    {
        var loose = LaunchMatch.Score("gcm", "Google Chrome");
        var tight = LaunchMatch.Score("gle", "Google Chrome");
        Assert.InRange(loose, 1, LaunchMatch.Fuzzy);
        Assert.True(tight > LaunchMatch.Fuzzy);
        Assert.Equal(0, LaunchMatch.Score("xyz", "Google Chrome"));
        Assert.Equal(0, LaunchMatch.Score("  ", "Google Chrome"));
    }

    [Fact]
    public void Ranks_prefix_before_word_start_before_substring()
    {
        var items = new[] { App("Microsoft Teams"), App("Steam"), App("Teams Admin"), App("Downstream") };
        var ranked = LaunchRanking.Rank("team", items, new LaunchHistory(), Now, 10);
        Assert.Equal(["Teams Admin", "Microsoft Teams", "Steam"], ranked.Select(i => i.Name));
    }

    [Fact]
    public void Apps_win_ties_over_files()
    {
        var items = new[] { new LaunchItem(LaunchKind.File, "Notes", @"C:\Notes"), App("Notes") };
        var ranked = LaunchRanking.Rank("notes", items, new LaunchHistory(), Now, 10);
        Assert.Equal(LaunchKind.App, ranked[0].Kind);
    }

    [Fact]
    public void Frequent_recent_launches_rise_within_a_match_level_but_not_across_far_levels()
    {
        var history = new LaunchHistory();
        var gamesteam = App("Gamesteam");
        for (var i = 0; i < 5; i++)
            history.Record(gamesteam, Now.AddHours(-1));
        var ranked = LaunchRanking.Rank("team", [App("Steam"), gamesteam], history, Now, 10);
        Assert.Equal("Gamesteam", ranked[0].Name);

        var gimp = App("GNU Image Manipulation Program");
        for (var i = 0; i < 10; i++)
            history.Record(gimp, Now);
        var prefix = LaunchRanking.Rank("gi", [App("Git Bash"), gimp], history, Now, 10);
        Assert.Equal("Git Bash", prefix[0].Name);
    }

    [Fact]
    public void Ranking_drops_duplicates_and_respects_the_limit()
    {
        var ranked = LaunchRanking.Rank("a", [App("Alpha"), App("Alpha"), App("Atlas"), App("Axe")], new LaunchHistory(), Now, 2);
        Assert.Equal(2, ranked.Count);
        Assert.Single(ranked, i => i.Name == "Alpha");
    }

    [Fact]
    public void Apps_come_before_better_matching_files_and_files_keep_a_few_places()
    {
        var files = Enumerable.Range(0, 6).Select(i => new LaunchItem(LaunchKind.File, $"code{i}.go", $@"C:\src\code{i}.go"));
        var apps = Enumerable.Range(0, 7).Select(i => App($"Code Tool {i}")).Prepend(App("Visual Studio Code"));

        var ranked = LaunchRanking.Rank("code", [.. files, .. apps], new LaunchHistory(), Now, 8);

        Assert.Equal(8, ranked.Count);
        Assert.All(ranked.Take(5), i => Assert.Equal(LaunchKind.App, i.Kind));
        Assert.All(ranked.Skip(5), i => Assert.Equal(LaunchKind.File, i.Kind));
        Assert.Equal("code0.go", ranked[5].Name);
    }

    [Fact]
    public void Letters_in_order_matches_only_show_when_nothing_matches_properly()
    {
        var firewall = App("Windows Firewall");
        Assert.Equal(["Wifi Analyzer"], LaunchRanking.Rank("wifi", [firewall, App("Wifi Analyzer")], new LaunchHistory(), Now, 8).Select(i => i.Name));
        Assert.Equal([firewall], LaunchRanking.Rank("wifi", [firewall], new LaunchHistory(), Now, 8));
    }

    [Fact]
    public void History_lists_recent_first_and_counts_launches()
    {
        var history = new LaunchHistory();
        history.Record(App("Chrome"), Now.AddMinutes(-10));
        history.Record(App("Code"), Now.AddMinutes(-5));
        history.Record(App("Chrome"), Now);
        history.Record(new LaunchItem(LaunchKind.Calculation, "4", "4"), Now);

        Assert.Equal(["Chrome", "Code"], history.Recent(5).Select(i => i.Name));
        Assert.Equal(2, history.Uses.Single(u => u.Name == "Chrome").Count);
        Assert.Equal(2 * 15 + 100, history.Boost(App("Chrome"), Now));
        Assert.Equal(0, history.Boost(App("Paint"), Now));

        history.Forget(App("Chrome"));
        Assert.Equal(["Code"], history.Recent(5).Select(i => i.Name));
    }

    [Fact]
    public void History_keeps_the_newest_entries_within_capacity()
    {
        var history = new LaunchHistory();
        for (var i = 0; i <= LaunchHistory.Capacity; i++)
            history.Record(App($"App {i}"), Now.AddMinutes(i));
        Assert.Equal(LaunchHistory.Capacity, history.Uses.Count());
        Assert.DoesNotContain(history.Uses, u => u.Name == "App 0");

        var restored = new LaunchHistory();
        restored.Restore(history.Uses);
        Assert.Equal(history.Recent(3), restored.Recent(3));
    }

    [Theory]
    [InlineData("2+3*4", 14)]
    [InlineData("(2+3)*4", 20)]
    [InlineData("2^3^2", 512)]
    [InlineData("-5 + 2", -3)]
    [InlineData("10 / 4", 2.5)]
    [InlineData("7 % 3", 1)]
    [InlineData("3x4", 12)]
    [InlineData("1,5*2", 3)]
    [InlineData("100/8=", 12.5)]
    public void Evaluates_arithmetic(string text, double expected)
    {
        Assert.True(Calculator.TryEvaluate(text, out var value));
        Assert.Equal(expected, value, 9);
    }

    [Theory]
    [InlineData("chrome")]
    [InlineData("42")]
    [InlineData("2+")]
    [InlineData("(2+3")]
    [InlineData("1/0")]
    [InlineData("notepad 2+2")]
    [InlineData("x")]
    public void Ignores_text_that_is_not_arithmetic(string text)
    {
        Assert.False(Calculator.TryEvaluate(text, out _));
    }

    [Theory]
    [InlineData(@"C:\Users\me\Documents\Resume.pdf", false)]
    [InlineData(@"C:\Users\me\Work\app\node_modules\x\index.js", true)]
    [InlineData(@"C:\Users\me\.rustup\toolchains\a.html", true)]
    [InlineData(@"C:\Users\me\AppData\Local\Packages\Foo", true)]
    [InlineData(@"C:\Users\me\Work\proj\bin\Release\app.dll", true)]
    [InlineData(@"C:\Users\me\Work\app\.vscode", true)]
    [InlineData(@"C:\Users\me\Work\bin-tools\run.cmd", false)]
    [InlineData(@"C:\Users\me\Work\bin", false)]
    public void Filters_developer_and_app_data_noise(string path, bool noise)
    {
        Assert.Equal(noise, FileFilter.IsNoise(path));
    }

    [Theory]
    [InlineData("  resume ", "resume")]
    [InlineData("it's \"q*\"", "its q")]
    [InlineData("\"*'", null)]
    public void Cleans_search_terms(string query, string? expected)
    {
        Assert.Equal(expected, FileFilter.SearchTerm(query));
    }

    [Fact]
    public void Settings_pages_open_ms_settings_uris()
    {
        Assert.All(SettingsPages.All, p => Assert.StartsWith("ms-settings:", p.Target, StringComparison.Ordinal));
        Assert.Contains(LaunchRanking.Rank("wifi", SettingsPages.All, new LaunchHistory(), Now, 3), p => p.Target == "ms-settings:network-wifi");
    }

    [Theory]
    [InlineData("work", FileAttributes.Directory, true)]
    [InlineData("programming", FileAttributes.Directory, true)]
    [InlineData("Windows", FileAttributes.Directory, false)]
    [InlineData("Program Files (x86)", FileAttributes.Directory, false)]
    [InlineData("Users", FileAttributes.Directory, false)]
    [InlineData("$Recycle.Bin", FileAttributes.Directory, false)]
    [InlineData("msys64", FileAttributes.Directory, false)]
    [InlineData("Ruby34-x64", FileAttributes.Directory, false)]
    [InlineData(".cache", FileAttributes.Directory, false)]
    [InlineData("Documents and Settings", FileAttributes.Directory | FileAttributes.ReparsePoint, false)]
    [InlineData("secret", FileAttributes.Directory | FileAttributes.Hidden, false)]
    public void Default_search_folders_skip_system_and_toolchain_roots(string name, FileAttributes attributes, bool expected) =>
        Assert.Equal(expected, SearchFolders.IsDefaultRoot(name, attributes));

    [Fact]
    public void Noise_folders_are_skipped_by_name()
    {
        Assert.True(FileFilter.IsNoiseFolder("node_modules"));
        Assert.True(FileFilter.IsNoiseFolder(".git"));
        Assert.False(FileFilter.IsNoiseFolder("src"));
    }

    [Fact]
    public void Name_index_finds_proper_matches_best_then_newest()
    {
        var index = new NameIndex();
        var work = index.AddFolder(@"C:\work");
        var docs = index.AddFolder(@"C:\work\docs");
        index.Add("notch-windows", work, true, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        index.Add("old-notch.txt", docs, false, new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        index.Add("new-notch.txt", docs, false, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        index.Add("nxoxtxcxh.txt", docs, false, DateTime.UtcNow);

        var hits = index.Find("notch", 10);

        Assert.Equal([@"C:\work\notch-windows", @"C:\work\docs\new-notch.txt", @"C:\work\docs\old-notch.txt"], hits.Select(h => h.Target));
        Assert.Equal(LaunchKind.Folder, hits[0].Kind);
        Assert.Empty(index.Find("  ", 10));
        Assert.Single(index.Find("notch windows", 10));
    }

    [Fact]
    public void Launcher_folders_stay_unset_until_edited()
    {
        var json = Islet.Core.Settings.SettingsSerializer.Serialize(new Islet.Core.Settings.AppSettings());
        Assert.Null(Islet.Core.Settings.SettingsSerializer.Deserialize(json, out _).LauncherFolders);

        var edited = new Islet.Core.Settings.AppSettings { LauncherFolders = [@"D:\projects"] };
        var back = Islet.Core.Settings.SettingsSerializer.Deserialize(Islet.Core.Settings.SettingsSerializer.Serialize(edited), out _);
        Assert.Equal([@"D:\projects"], back.LauncherFolders!);
    }
}
