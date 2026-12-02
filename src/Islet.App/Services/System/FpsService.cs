using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;
using Windows.Win32;

namespace Islet.App.Services;

public enum FpsStatus
{
    Off,
    Running,
    NeedsPermission,
}

public readonly record struct FpsReading(int Fps, string App);

// Counts frames the foreground app presents, from the same ETW events PresentMon uses: DXGI Present start
// (Direct3D 10/11/12) and D3D9 Present start. Real-time ETW sessions need admin rights or membership of the
// "Performance Log Users" group.
internal sealed class FpsService(Action<FpsReading?> onReading) : IDisposable
{
    private const string SessionName = "Islet-Fps";
    private static readonly Guid Dxgi = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9 = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");

    private readonly ConcurrentDictionary<int, int> _frames = new();
    private TraceEventSession? _session;
    private Thread? _thread;
    private Timer? _timer;

    public FpsStatus Status { get; private set; }

    public void Start()
    {
        if (_session is not null)
            return;
        try
        {
            _session = new TraceEventSession(SessionName) { StopOnDispose = true };
            _session.EnableProvider(Dxgi, TraceEventLevel.Informational);
            _session.EnableProvider(D3D9, TraceEventLevel.Informational);
        }
        catch (UnauthorizedAccessException)
        {
            Fail();
            return;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            Fail();
            return;
        }

        _session.Source.AllEvents += OnEvent;
        _thread = new Thread(() =>
        {
            try
            {
                _session?.Source.Process();
            }
            catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException)
            {
                // Session stopped.
            }
        })
        { IsBackground = true, Name = "FpsTrace" };
        _thread.Start();
        _timer = new Timer(_ => Report(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Status = FpsStatus.Running;
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        _session?.Dispose();
        _session = null;
        _frames.Clear();
        if (Status == FpsStatus.Running)
            Status = FpsStatus.Off;
    }

    public void Dispose() => Stop();

    private void Fail()
    {
        _session?.Dispose();
        _session = null;
        Status = FpsStatus.NeedsPermission;
    }

    private void OnEvent(TraceEvent e)
    {
        if ((e.ProviderGuid == Dxgi && (int)e.ID == 42) || (e.ProviderGuid == D3D9 && (int)e.ID == 1))
            _frames.AddOrUpdate(e.ProcessID, 1, (_, n) => n + 1);
    }

    private unsafe void Report()
    {
        var foreground = PInvoke.GetForegroundWindow();
        uint pid = 0;
        if (!foreground.IsNull)
            PInvoke.GetWindowThreadProcessId(foreground, &pid);
        var frames = _frames.TryGetValue((int)pid, out var n) ? n : 0;
        _frames.Clear();
        if (frames == 0 || pid == (uint)Environment.ProcessId)
        {
            onReading(null);
            return;
        }
        string app;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            app = process.ProcessName;
        }
        catch (ArgumentException)
        {
            app = "";
        }
        onReading(new FpsReading(frames, app));
    }
}
