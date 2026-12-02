using Islet.App.Services;
using Islet.App.Settings;
using Islet.Core.Agents;
using Islet.Core.Audio;
using Islet.Core.Clipboard;
using Islet.Core.Island;
using Islet.Core.Media;
using Islet.Core.Notes;
using Islet.Core.Notifications;
using Islet.Core.Streams;
using Islet.Core.Widgets;
using SkiaSharp;
using Wpf = System.Windows.Media;

namespace Islet.App.Window;

// Developer switch for screenshots and videos without personal data: ISLET_DEMO=1 fills every panel with sample
// data and stops the live sources (and saving) from touching it; ISLET_DEMO=tour also walks through the panels on a
// loop; ISLET_DEMO_STAGE=1 puts a plain gradient behind the island.
internal sealed partial class IslandWindow
{
    private static readonly string? DemoMode = Environment.GetEnvironmentVariable("ISLET_DEMO");
    private static bool Demo => DemoMode is { Length: > 0 };
    private const string DemoNetwork = "Studio";

    private (double At, Action Step)[] _tour = [];
    private int _tourStep;
    private TimeSpan _tourStart;

    private TimeSpan? TourDeadline => _tour.Length == 0 ? null : _tourStart + TimeSpan.FromSeconds(_tour[_tourStep].At);

    private void StartDemo()
    {
        var now = DateTimeOffset.Now;
        _island.SetMedia(DemoMedia(now), Now);

        _notificationGroups = NotificationFeed.Group(
        [
            new NotificationItem(1, "demo.mail", "Mail", "Maya Chen", "Final cut looks great, ship it", now.AddMinutes(-2)),
            new NotificationItem(2, "demo.github", "GitHub", "CI passed on main", "Build #482 succeeded in 3m 12s", now.AddMinutes(-9)),
            new NotificationItem(3, "demo.github", "GitHub", "Review requested", "Spring tuning for the expand animation", now.AddMinutes(-31)),
            new NotificationItem(4, "demo.calendar", "Calendar", "Design review", "In 30 minutes · Studio room", now.AddMinutes(-40)),
            new NotificationItem(5, "demo.messages", "Messages", "Arjun", "Coffee after the demo?", now.AddHours(-1)),
        ]);

        _history.Add(ClipItem.FromText("#7C5CFF", now.AddMinutes(-40)));
        _history.Add(ClipItem.FromImage(Tile(320, 200, new SKColor(0x3A, 0x7B, 0xFF), new SKColor(0xB4, 0x5C, 0xFF)), 320, 200, now.AddMinutes(-25)));
        _history.Add(ClipItem.FromText("dotnet run --project src/Islet.App", now.AddMinutes(-12)));
        _history.Add(ClipItem.FromText("https://github.com/RudreshRaj/islet", now.AddMinutes(-6)));
        _history.Add(ClipItem.FromText("A dynamic island for Windows: media, alerts, timers and agents in one glass pill.", now.AddMinutes(-1)));

        _shelf.Add(DemoFiles());
        _notes.Restore(
        [
            new Note("Record the launch video", now.AddHours(-3)),
            new Note("Reply to Maya about the colour grade", now.AddHours(-1)),
            new Note("Call with the design team", now.AddMinutes(-20), now.AddMinutes(45)),
        ]);

        _agents.Apply(new AgentEvent("demo-1", "UserPromptSubmit", @"C:\dev\aurora-web", null, null, null), now.AddMinutes(-3));
        _agents.Apply(new AgentEvent("demo-1", "PreToolUse", null, "Edit", @"C:\dev\aurora-web\src\hero.tsx", null), now.AddSeconds(-8));
        _agents.Apply(new AgentEvent("demo-2", "PermissionRequest", @"C:\dev\pulse-api", "Bash", "npm test", null) { Held = true }, now.AddSeconds(-30));
        _agents.Apply(new AgentEvent("demo-3", "UserPromptSubmit", @"C:\dev\docs-site", null, null, null), now.AddMinutes(-12));
        _agents.Apply(new AgentEvent("demo-3", "Stop", null, null, null, null), now.AddMinutes(-4));
        _island.SetAgentActive(_agents.AnyWorking, Now);

        _weather = new WeatherNow("San Francisco", 18, 1, true);
        _nextEvent = new NextEvent("Design review", now.AddMinutes(30), false);

        var history = new List<FocusEntry>();
        int[] week = [4, 3, 5, 2, 6, 4];
        for (var day = 0; day < week.Length; day++)
            for (var i = 0; i < week[day]; i++)
                history.Add(new FocusEntry(now.AddDays(-(day + 1)).AddHours(-i), 25, "Islet"));
        history.Add(new FocusEntry(now.AddHours(-2), 25, "Launch video"));
        history.Add(new FocusEntry(now.AddMinutes(-50), 25, "Launch video"));
        _focusHistory.Restore(history);
        var left = TimeSpan.FromMinutes(17) + TimeSpan.FromSeconds(42);
        _timer.Restore(new FocusSnapshot(TimerKind.Focus, TimerState.Running, now + left, left, TimeSpan.FromMinutes(25), 2, "Polish the launch video"), now);
        _island.SetTimerActive(_timer.IsActive, Now);

        foreach (var (author, color, text, ago) in new[]
        {
            ("pixelpilot", "#9B7BFF", "that expand animation is so smooth", 9),
            ("devnull_dan", "#4FC3F7", "is this open source?", 8),
            ("mira", "#FF8A65", "need this on my setup asap", 7),
            ("kestrel", "#81C784", "how does it get the blur behind it?", 6),
            ("pixelpilot", "#9B7BFF", "the agents tab is genius", 5),
        })
            _chat.Add(new ChatMessage(ChatSource.Twitch, author, text, color, now.AddMinutes(-ago)));
        _chatConfigured = true;
        _island.SetChat(true, false, Now);

        if (DemoMode == "tour")
            StartTour();
        _dirty = true;
    }

    private static MediaInfo DemoMedia(DateTimeOffset now) => new(
        "Midnight Drive", "Neon Coast", true,
        Tile(512, 512, new SKColor(0xFF, 0x6B, 0x8B), new SKColor(0x5B, 0x3C, 0xFF), rings: true),
        new MediaTimeline(TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(228), now), "Music");

    private void StartTour()
    {
        var media = _island.Media;
        void Panel(IslandPanel panel) => Change(() =>
        {
            _scroll = 0;
            if (_island.IsPinned)
                _island.ShowPanel(panel, Now);
            else
                _island.Pin(panel, Now);
            _demoPinned = true;
        });
        void Collapse() => Change(() =>
        {
            _demoPinned = false;
            _island.Unpin(Now);
        });
        _tour =
        [
            (0.0, () => { Collapse(); Change(() => _island.SetMedia(null, Now)); }),
            (2.5, () => Change(() => _island.SetMedia(media, Now))),
            (6.0, () => Panel(IslandPanel.Media)),
            (10.0, () => Panel(IslandPanel.Notifications)),
            (13.5, () => Panel(IslandPanel.Today)),
            (17.0, () => Panel(IslandPanel.Focus)),
            (20.5, () => Panel(IslandPanel.Clipboard)),
            (24.0, () => Panel(IslandPanel.Shelf)),
            (27.5, () => Panel(IslandPanel.Notes)),
            (31.0, () => Panel(IslandPanel.Controls)),
            (34.5, () => Panel(IslandPanel.Stats)),
            (38.0, () => Panel(IslandPanel.Agents)),
            (41.5, () => Panel(IslandPanel.Chat)),
            (45.0, Collapse),
            (47.0, () => Change(() => _island.ShowHud(HudState.Volume(0.64f, false), Now))),
            (49.5, () => Change(() => _island.ShowHud(HudState.Microphone(true), Now))),
            (52.0, () => Change(() => _island.ShowHud(HudState.Agent("pulse-api", "Asks to use Bash", needsInput: true), Now, TimeSpan.FromSeconds(4)))),
            (57.0, () => { }),
        ];
        _tourStep = 0;
        _tourStart = Now + TimeSpan.FromSeconds(12);
    }

    // Called from the message loop; the last step's time is the loop length.
    private void StepTour()
    {
        if (TourDeadline is not { } due || Now < due)
            return;
        _tour[_tourStep].Step();
        if (++_tourStep == _tour.Length)
        {
            _tourStart += TimeSpan.FromSeconds(_tour[^1].At);
            _tourStep = 0;
        }
    }

    // Stand-in levels for the compact equaliser, since nothing is really playing.
    private void DemoLevels(float[] levels)
    {
        var t = (float)Now.TotalSeconds;
        for (var i = 0; i < levels.Length; i++)
            levels[i] = 0.35f + 0.3f * MathF.Sin(t * (5.1f + i * 1.7f)) * MathF.Sin(t * 2.3f + i);
    }

    private static string[] DemoFiles()
    {
        var folder = Path.Combine(Path.GetTempPath(), "IsletDemo");
        Directory.CreateDirectory(Path.Combine(folder, "Brand kit"));
        File.WriteAllBytes(Path.Combine(folder, "Hero shot.png"), Tile(640, 400, new SKColor(0x1E, 0xC8, 0xFF), new SKColor(0x7C, 0x5C, 0xFF), rings: true));
        foreach (var name in new[] { "Launch deck.pdf", "Release notes.md", "Roadmap.xlsx" })
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path))
                File.WriteAllText(path, "");
        }
        return [Path.Combine(folder, "Hero shot.png"), Path.Combine(folder, "Launch deck.pdf"), Path.Combine(folder, "Brand kit"), Path.Combine(folder, "Release notes.md"), Path.Combine(folder, "Roadmap.xlsx")];
    }

    private static byte[] Tile(int width, int height, SKColor from, SKColor to, bool rings = false)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        using var paint = new SKPaint { IsAntialias = true };
        paint.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(width, height), [from, to], SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, width, height, paint);
        paint.Shader = SKShader.CreateRadialGradient(new SKPoint(width * 0.3f, height * 0.25f), width * 0.6f,
            [SKColors.White.WithAlpha(90), SKColors.White.WithAlpha(0)], SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, width, height, paint);
        if (rings)
        {
            paint.Shader = null;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = width * 0.012f;
            for (var i = 1; i <= 4; i++)
            {
                paint.Color = SKColors.White.WithAlpha((byte)(70 - i * 12));
                canvas.DrawCircle(width * 0.62f, height * 0.62f, width * 0.11f * i, paint);
            }
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // A plain wallpaper over the primary monitor. It is topmost so it covers whatever is open; it is shown before the
    // taskbar is created, and the island is raised above it again.
    private void ShowStage()
    {
        if (!Demo || Environment.GetEnvironmentVariable("ISLET_DEMO_STAGE") != "1")
            return;
        WpfHost.Dispatcher.BeginInvoke(() =>
        {
            var background = new Wpf.DrawingBrush
            {
                Drawing = new Wpf.DrawingGroup
                {
                    Children =
                    {
                        new Wpf.GeometryDrawing(new Wpf.LinearGradientBrush(Wpf.Color.FromRgb(0x0A, 0x0E, 0x24), Wpf.Color.FromRgb(0x24, 0x12, 0x46), 60), null, new Wpf.RectangleGeometry(new System.Windows.Rect(0, 0, 1, 1))),
                        new Wpf.GeometryDrawing(new Wpf.RadialGradientBrush(Wpf.Color.FromArgb(0x90, 0x5B, 0x3C, 0xFF), Wpf.Color.FromArgb(0, 0x5B, 0x3C, 0xFF)) { Center = new(0.5, 0), GradientOrigin = new(0.5, 0), RadiusX = 0.55, RadiusY = 0.7 }, null, new Wpf.RectangleGeometry(new System.Windows.Rect(0, 0, 1, 1))),
                        new Wpf.GeometryDrawing(new Wpf.RadialGradientBrush(Wpf.Color.FromArgb(0x50, 0xFF, 0x6B, 0x8B), Wpf.Color.FromArgb(0, 0xFF, 0x6B, 0x8B)) { Center = new(0.85, 1), GradientOrigin = new(0.85, 1), RadiusX = 0.5, RadiusY = 0.6 }, null, new Wpf.RectangleGeometry(new System.Windows.Rect(0, 0, 1, 1))),
                    },
                },
            };
            var stage = new global::System.Windows.Window
            {
                WindowStyle = global::System.Windows.WindowStyle.None,
                ResizeMode = global::System.Windows.ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                Topmost = true,
                Left = 0,
                Top = 0,
                Width = global::System.Windows.SystemParameters.PrimaryScreenWidth,
                Height = global::System.Windows.SystemParameters.PrimaryScreenHeight,
                Background = background,
            };
            stage.Show();
            Post(PlaceWindow);
        });
    }
}
