using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Islet.Core.Audio;
using NAudio.CoreAudioApi;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace Islet.App.Services;

// Pixels are BGRA, premultiplied, Width x Height.
internal sealed record CameraFrame(byte[] Pixels, int Width, int Height, long Version);

internal sealed record CallView(string Microphone, string Speakers, float MicrophoneLevel, bool CameraOn, string? CameraProblem, CameraFrame? Frame);

// Everything behind the Call panel. Devices are only opened while the panel is on screen: the microphone meter
// whenever it is visible, the camera only after the user turns the preview on. The camera is opened shared and
// read-only, so it works next to the call app that already owns it.
internal sealed class CallService(Action onChanged) : IDisposable
{
    private const long FrameIntervalMs = 66;

    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly Lock _sync = new();
    private Timer? _meter;
    private MMDevice? _meterDevice;
    private float _level;
    private MediaCapture? _camera;
    private MediaFrameReader? _reader;
    private CameraFrame? _frame;
    private long _frameVersion;
    private long _lastFrameAt;
    private bool _visible;
    private bool _cameraWanted;
    private string? _cameraProblem;
    private string _microphone = "";
    private string _speakers = "";

    public CallView View
    {
        get
        {
            lock (_sync)
                return new CallView(_microphone, _speakers, _level, _cameraWanted, _cameraProblem, _frame);
        }
    }

    public void SetVisible(bool visible)
    {
        if (visible == _visible)
            return;
        _visible = visible;
        if (visible)
        {
            ReadDeviceNames();
            StartMeter();
            if (_cameraWanted)
                _ = StartCameraAsync();
        }
        else
        {
            StopMeter();
            StopCamera();
        }
    }

    public void ToggleCamera()
    {
        _cameraWanted = !_cameraWanted;
        lock (_sync)
            _cameraProblem = null;
        if (_cameraWanted && _visible)
            _ = StartCameraAsync();
        else
            StopCamera();
        onChanged();
    }

    public void Dispose()
    {
        StopMeter();
        StopCamera();
        _enumerator.Dispose();
    }

    private void ReadDeviceNames()
    {
        var microphone = Name(DataFlow.Capture, Role.Communications) ?? Strings.Call_NoMicrophone;
        var speakers = Name(DataFlow.Render, Role.Multimedia) ?? Strings.Call_NoSpeakers;
        lock (_sync)
        {
            _microphone = microphone;
            _speakers = speakers;
        }
    }

    private string? Name(DataFlow flow, Role role)
    {
        try
        {
            using var device = _enumerator.GetDefaultAudioEndpoint(flow, role);
            return device.FriendlyName;
        }
        catch (COMException)
        {
            return null;
        }
    }

    // Reads the endpoint's peak meter instead of opening a capture stream, so no consent prompt and we never count as a mic user.
    private void StartMeter()
    {
        try
        {
            _meterDevice = _enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications);
            _meter = new Timer(_ => ReadMeter(), null, 0, 50);
        }
        catch (COMException)
        {
            _meterDevice = null;
        }
    }

    private void StopMeter()
    {
        _meter?.Dispose();
        _meter = null;
        _meterDevice?.Dispose();
        _meterDevice = null;
        _level = 0f;
    }

    private void ReadMeter()
    {
        try
        {
            if (_meterDevice is not { } device)
                return;
            _level = AudioPeak.Smooth(_level, device.AudioMeterInformation.MasterPeakValue);
            onChanged();
        }
        catch (Exception e) when (e is COMException or ObjectDisposedException or NullReferenceException)
        {
        }
    }

    private async Task StartCameraAsync()
    {
        if (_camera is not null)
            return;
        try
        {
            var groups = await MediaFrameSourceGroup.FindAllAsync();
            var group = groups.FirstOrDefault(g => g.SourceInfos.Any(s => s.SourceKind == MediaFrameSourceKind.Color));
            if (group is null)
            {
                SetProblem(Strings.Call_NoCamera);
                return;
            }
            var camera = new MediaCapture();
            await camera.InitializeAsync(new MediaCaptureInitializationSettings
            {
                SourceGroup = group,
                SharingMode = MediaCaptureSharingMode.SharedReadOnly,
                StreamingCaptureMode = StreamingCaptureMode.Video,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            });
            if (!_visible || !_cameraWanted || _camera is not null)
            {
                camera.Dispose();
                return;
            }
            var source = camera.FrameSources.Values.First(s => s.Info.SourceKind == MediaFrameSourceKind.Color);
            var reader = await camera.CreateFrameReaderAsync(source);
            reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
            reader.FrameArrived += OnFrame;
            _camera = camera;
            _reader = reader;
            await reader.StartAsync();
        }
        catch (Exception e) when (e is UnauthorizedAccessException or COMException or InvalidOperationException)
        {
            StopCamera();
            SetProblem(e is UnauthorizedAccessException ? Strings.Call_CameraBlocked : Strings.Call_CameraUnavailable);
        }
    }

    private void SetProblem(string problem)
    {
        lock (_sync)
            _cameraProblem = problem;
        onChanged();
    }

    private void StopCamera()
    {
        var reader = _reader;
        var camera = _camera;
        _reader = null;
        _camera = null;
        if (reader is not null)
        {
            reader.FrameArrived -= OnFrame;
            _ = reader.StopAsync().AsTask().ContinueWith(_ =>
            {
                reader.Dispose();
                camera?.Dispose();
            }, TaskScheduler.Default);
        }
        else
        {
            camera?.Dispose();
        }
        lock (_sync)
            _frame = null;
    }

    private void OnFrame(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        var now = Environment.TickCount64;
        if (now - _lastFrameAt < FrameIntervalMs)
            return;
        using var reference = sender.TryAcquireLatestFrame();
        if (reference?.VideoMediaFrame?.SoftwareBitmap is not { } raw)
            return;
        _lastFrameAt = now;
        using var bitmap = SoftwareBitmap.Convert(raw, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyToBuffer(pixels.AsBuffer());
        lock (_sync)
            _frame = new CameraFrame(pixels, bitmap.PixelWidth, bitmap.PixelHeight, ++_frameVersion);
        onChanged();
    }
}
