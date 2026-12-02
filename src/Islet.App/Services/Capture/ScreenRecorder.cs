using System.Runtime.InteropServices.WindowsRuntime;
using Islet.App.Interop;
using Islet.Core.Recording;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Vortice.Mathematics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Islet.App.Services;

// Records one monitor to an H.264 MP4: Windows.Graphics.Capture frames are copied into textures we own and fed to
// MediaTranscoder through a MediaStreamSource, which uses the hardware encoder when there is one.
// The transcoder pulls samples on its own thread; it waits there for the next captured frame.
// Optional sound (speakers and/or microphone) goes in as 20 ms PCM blocks encoded to AAC. Video and audio share one
// clock origin; each audio block is read once real time has passed its end plus a margin for the capture delay.
internal sealed class ScreenRecorder : IDisposable
{
    private const uint FrameRate = 60;
    private const int AudioBlockFrames = RecordingAudio.SampleRate / 50;
    private static readonly TimeSpan AudioBlock = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan AudioMargin = TimeSpan.FromMilliseconds(120);

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Islet");

    private readonly ID3D11Device _device;
    private readonly ID3D11DeviceContext _context;
    private readonly Direct3D11CaptureFramePool _pool;
    private readonly GraphicsCaptureSession _session;
    private readonly int _width;
    private readonly int _height;
    private readonly AutoResetEvent _frameReady = new(false);
    private readonly Lock _sync = new();
    private Direct3D11CaptureFrame? _latest;
    private static readonly TimeSpan RepeatAfter = TimeSpan.FromMilliseconds(250);

    private readonly RecordingAudioSource _audio;
    private ID3D11Texture2D? _held;
    private TimeSpan _origin;
    private long _stoppedAtTicks = long.MaxValue;
    private long _audioBlocks;
    private TimeSpan? _lastTime;
    private bool _ended;
    private volatile bool _stopping;
    private Task? _transcode;

    public string FilePath { get; }

    private ScreenRecorder(nint monitor, bool systemSound, bool microphone)
    {
        D3D11.D3D11CreateDevice(null, DriverType.Hardware, DeviceCreationFlags.BgraSupport, [FeatureLevel.Level_11_0], out _device!, out _context!).CheckError();
        using (var multithread = _device.QueryInterface<ID3D11Multithread>())
            multithread.SetMultithreadProtected(true);
        using var dxgi = _device.QueryInterface<IDXGIDevice>();
        var device = CaptureInterop.CreateDevice(dxgi.NativePointer);

        var item = CaptureInterop.CreateItemForMonitor(monitor);
        // H.264 needs even dimensions.
        _width = item.Size.Width & ~1;
        _height = item.Size.Height & ~1;
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, item.Size);
        _pool.FrameArrived += OnFrameArrived;
        // Windows draws its yellow capture border around the monitor; IsBorderRequired is not in the 19041 projection.
        _session = _pool.CreateCaptureSession(item);

        Directory.CreateDirectory(Folder);
        FilePath = Path.Combine(Folder, $"Recording {DateTime.Now:yyyy-MM-dd HH.mm.ss}.mp4");
        _audio = new RecordingAudioSource(systemSound, microphone);
    }

    public static ScreenRecorder Start(nint monitor, bool systemSound, bool microphone)
    {
        var recorder = new ScreenRecorder(monitor, systemSound, microphone);
        recorder._origin = Now;
        recorder._transcode = recorder.RunAsync();
        recorder._session.StartCapture();
        recorder._audio.Start(recorder._origin);
        return recorder;
    }

    // Finishes the file; returns its path, or null when nothing could be written.
    public async Task<string?> StopAsync()
    {
        MarkStopped();
        _stopping = true;
        _frameReady.Set();
        try
        {
            if (_transcode is not null)
                await _transcode.ConfigureAwait(false);
            return File.Exists(FilePath) && new FileInfo(FilePath).Length > 0 ? FilePath : null;
        }
        catch (Exception e)
        {
            CrashLog.Write("recording", e.ToString());
            return null;
        }
        finally
        {
            Dispose();
        }
    }

    public void Dispose()
    {
        MarkStopped();
        _stopping = true;
        _frameReady.Set();
        _session.Dispose();
        _pool.FrameArrived -= OnFrameArrived;
        _pool.Dispose();
        lock (_sync)
        {
            _latest?.Dispose();
            _latest = null;
        }
        _held?.Dispose();
        _held = null;
        _audio.Dispose();
    }

    private async Task RunAsync()
    {
        var video = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)_width, (uint)_height);
        var videoStream = new VideoStreamDescriptor(video);
        var source = _audio.HasAudio
            ? new MediaStreamSource(videoStream, new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(RecordingAudio.SampleRate, RecordingAudio.Channels, 16)))
            : new MediaStreamSource(videoStream);
        source.BufferTime = TimeSpan.Zero;
        source.SampleRequested += OnSampleRequested;

        var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio = _audio.HasAudio ? AudioEncodingProperties.CreateAac(RecordingAudio.SampleRate, RecordingAudio.Channels, 192_000) : null;
        profile.Video.Width = (uint)_width;
        profile.Video.Height = (uint)_height;
        profile.Video.FrameRate.Numerator = FrameRate;
        profile.Video.FrameRate.Denominator = 1;
        profile.Video.Bitrate = (uint)Math.Clamp(_width * _height * 4L, 4_000_000L, 30_000_000L);

        using var stream = await FileRandomAccessStream.OpenAsync(FilePath, FileAccessMode.ReadWrite, StorageOpenOptions.None, FileOpenDisposition.CreateNew);
        var transcoder = new MediaTranscoder { HardwareAccelerationEnabled = true };
        var prepared = await transcoder.PrepareMediaStreamSourceTranscodeAsync(source, stream, profile);
        if (!prepared.CanTranscode)
            throw new InvalidOperationException($"Cannot encode the recording: {prepared.FailureReason}");
        await prepared.TranscodeAsync();
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args)
    {
        var frame = sender.TryGetNextFrame();
        if (frame is null)
            return;
        lock (_sync)
        {
            _latest?.Dispose();
            _latest = frame;
        }
        _frameReady.Set();
    }

    // Capture only delivers frames when something on screen changes. When nothing has changed for a while the
    // last frame is sent again, so a still screen still takes real time in the video and the end is not cut short.
    private void OnSampleRequested(MediaStreamSource sender, MediaStreamSourceSampleRequestedEventArgs args)
    {
        if (args.Request.StreamDescriptor is AudioStreamDescriptor)
        {
            args.Request.Sample = NextAudioSample();
            return;
        }
        while (true)
        {
            Direct3D11CaptureFrame? frame;
            lock (_sync)
            {
                frame = _latest;
                _latest = null;
            }
            if (frame is not null)
            {
                using (frame)
                using (var texture = new ID3D11Texture2D(CaptureInterop.GetInterface(frame.Surface, typeof(ID3D11Texture2D).GUID)))
                {
                    _held ??= CreateFrameTexture();
                    Copy(texture, _held);
                    args.Request.Sample = ToSample(_held, frame.SystemRelativeTime);
                }
                return;
            }
            if (_stopping)
            {
                args.Request.Sample = _held is not null && !_ended ? ToSample(_held, Now) : null;
                _ended = true;
                return;
            }
            if (!_frameReady.WaitOne(RepeatAfter) && _held is not null)
            {
                args.Request.Sample = ToSample(_held, Now);
                return;
            }
        }
    }

    private MediaStreamSample? NextAudioSample()
    {
        var start = AudioBlock * _audioBlocks;
        if (start.Ticks >= Volatile.Read(ref _stoppedAtTicks))
            return null;
        var due = _origin + start + AudioBlock + AudioMargin;
        while (Now < due)
            Thread.Sleep(due - Now > TimeSpan.Zero ? due - Now : TimeSpan.Zero);
        var pcm = _audio.Read(AudioBlockFrames);
        var bytes = new byte[pcm.Length * sizeof(short)];
        System.Buffer.BlockCopy(pcm, 0, bytes, 0, bytes.Length);
        var sample = MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(), start);
        sample.Duration = AudioBlock;
        _audioBlocks++;
        return sample;
    }

    private void MarkStopped() =>
        Interlocked.CompareExchange(ref _stoppedAtTicks, (Now - _origin).Ticks, long.MaxValue);

    // Same clock as Direct3D11CaptureFrame.SystemRelativeTime (QueryPerformanceCounter).
    private static TimeSpan Now => TimeSpan.FromSeconds(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);

    private ID3D11Texture2D CreateFrameTexture() =>
        _device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)_width, (uint)_height, 1, 1, BindFlags.ShaderResource | BindFlags.RenderTarget));

    private void Copy(ID3D11Texture2D source, ID3D11Texture2D destination)
    {
        var size = source.Description;
        var box = new Box(0, 0, 0, Math.Min(_width, (int)size.Width), Math.Min(_height, (int)size.Height), 1);
        _context.CopySubresourceRegion(destination, 0, 0, 0, 0, source, 0, box);
    }

    // Each sample gets its own texture: the encoder reads it later, after the next frame has replaced the held one.
    private MediaStreamSample ToSample(ID3D11Texture2D frame, TimeSpan time)
    {
        if (time < _origin)
            time = _origin;
        // A frame captured just before a repeat was sent can arrive after it; timestamps must keep increasing.
        if (_lastTime is { } last && time <= last)
            time = last + TimeSpan.FromMilliseconds(1);
        _lastTime = time;
        var copy = CreateFrameTexture();
        _context.CopyResource(copy, frame);
        using var dxgiSurface = copy.QueryInterface<IDXGISurface>();
        var surface = CaptureInterop.CreateSurface(dxgiSurface.NativePointer);
        var sample = MediaStreamSample.CreateFromDirect3D11Surface(surface, time - _origin);
        sample.Processed += (_, _) =>
        {
            surface.Dispose();
            copy.Dispose();
        };
        return sample;
    }
}
