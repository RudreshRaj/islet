using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Islet.Core.Updates;

namespace Islet.App.Services;

// Checks the GitHub releases of this project, downloads a newer build in the background and hands over to it.
internal sealed class UpdateService(Action<string> onReady) : IDisposable
{
    public const string Repository = "RudreshRaj/islet";
    public const string ApplyArgument = "--apply-update";
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private Timer? _timer;
    private int _busy;

    public static Version Current { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public static string InstallFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Islet");

    private static string UpdatesFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Islet", "updates");

    // Development builds never replace the installed copy.
    public static bool IsInstalledCopy =>
        Environment.ProcessPath is { } exe && Path.GetDirectoryName(exe)!.Equals(InstallFolder, StringComparison.OrdinalIgnoreCase);

    public string? ReadyVersion { get; private set; }
    private string? ReadyExe { get; set; }

    public void Start()
    {
        if (!IsInstalledCopy)
            return;
        RemoveInstalledDownloads();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Islet/{Current}");
        _timer = new Timer(_ => _ = CheckAsync(), null, TimeSpan.FromSeconds(30), Interval);
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _http.Dispose();
    }

    private static void RemoveInstalledDownloads()
    {
        if (!Directory.Exists(UpdatesFolder))
            return;
        foreach (var folder in Directory.EnumerateDirectories(UpdatesFolder))
        {
            if (ReleaseVersion.IsNewer(Path.GetFileName(folder), Current))
                continue;
            try
            {
                Directory.Delete(folder, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still in use by the hand-over; next start cleans it.
            }
        }
    }

    // Starts the downloaded build, which waits for this process to exit, copies itself over the install and relaunches.
    public bool Apply()
    {
        if (ReadyExe is null || !File.Exists(ReadyExe))
            return false;
        Process.Start(new ProcessStartInfo(ReadyExe)
        {
            ArgumentList = { ApplyArgument, InstallFolder, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            UseShellExecute = false,
        });
        return true;
    }

    private async Task CheckAsync()
    {
        if (ReadyVersion is not null || Interlocked.Exchange(ref _busy, 1) == 1)
            return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await _http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
                return;
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var tag = doc.RootElement.GetProperty("tag_name").GetString();
            if (!ReleaseVersion.IsNewer(tag, Current))
                return;
            var asset = doc.RootElement.GetProperty("assets").EnumerateArray()
                .FirstOrDefault(a => a.GetProperty("name").GetString() == ReleaseVersion.AssetName);
            if (asset.ValueKind != JsonValueKind.Object)
                return;

            var folder = Path.Combine(UpdatesFolder, tag!);
            await DownloadAsync(asset.GetProperty("url").GetString()!, folder);
            ReadyExe = Path.Combine(folder, "Islet.exe");
            if (!File.Exists(ReadyExe))
                return;
            ReadyVersion = tag!.TrimStart('v');
            onReady(ReadyVersion);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException or InvalidDataException or KeyNotFoundException)
        {
            CrashLog.Write("update-check", e.Message);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    private async Task DownloadAsync(string assetUrl, string folder)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, assetUrl);
        request.Headers.Accept.ParseAdd("application/octet-stream");
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var zip = Path.Combine(UpdatesFolder, ReleaseVersion.AssetName);
        Directory.CreateDirectory(UpdatesFolder);
        await using (var file = File.Create(zip))
            await response.Content.CopyToAsync(file);
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
        ZipFile.ExtractToDirectory(zip, folder);
        File.Delete(zip);
    }

    // Runs in the new build: wait for the old process, copy this folder over the install, start it.
    public static void RunApply(string[] args)
    {
        if (args.Length < 3 || !int.TryParse(args[2], out var pid))
            return;
        var target = args[1];
        try
        {
            using var old = Process.GetProcessById(pid);
            old.WaitForExit(30_000);
        }
        catch (ArgumentException)
        {
            // Already gone.
        }

        var source = AppContext.BaseDirectory;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(source))
                    File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
                break;
            }
            catch (IOException)
            {
                Thread.Sleep(500);
            }
        }
        Process.Start(new ProcessStartInfo(Path.Combine(target, "Islet.exe")) { UseShellExecute = false });
    }
}
