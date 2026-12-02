using System.Runtime.InteropServices;
using Islet.Core.Recording;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Islet.App.Services;

// Same as AudioVisualizer: NAudio 3 marks the classic capture classes obsolete, but they do exactly what is needed.
#pragma warning disable CS0618

// Captures what the speakers play (loopback) and/or the default communications microphone into one mix buffer.
internal sealed class RecordingAudioSource : IDisposable
{
    private readonly List<WasapiCapture> _captures = [];
    private readonly AudioMixBuffer _mix;
    private TimeSpan _origin;

    public RecordingAudioSource(bool systemSound, bool microphone)
    {
        _mix = new AudioMixBuffer(2);
        if (systemSound)
            Add(() => new WasapiLoopbackCapture(), 0);
        if (microphone)
        {
            Add(() =>
            {
                using var enumerator = new MMDeviceEnumerator();
                return new WasapiCapture(enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications), true, 50);
            }, 1);
        }
    }

    public bool HasAudio => _captures.Count > 0;

    // origin: the recording's start on the QueryPerformanceCounter clock, shared with the video timestamps.
    public void Start(TimeSpan origin)
    {
        _origin = origin;
        foreach (var capture in _captures.ToList())
        {
            try
            {
                capture.StartRecording();
            }
            catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException)
            {
                CrashLog.Write("recording-audio", e.Message);
                capture.Dispose();
                _captures.Remove(capture);
            }
        }
    }

    public short[] Read(int frames) => _mix.Read(frames);

    public void Dispose()
    {
        foreach (var capture in _captures)
        {
            try
            {
                capture.StopRecording();
            }
            catch (COMException)
            {
            }
            capture.Dispose();
        }
        _captures.Clear();
    }

    private void Add(Func<WasapiCapture> create, int source)
    {
        try
        {
            var capture = create();
            var format = capture.WaveFormat;
            var isFloat = format.Encoding == WaveFormatEncoding.IeeeFloat || (format.Encoding == WaveFormatEncoding.Extensible && format.BitsPerSample == 32);
            var resampler = new StereoResampler(format.SampleRate);
            var stereo = new List<float>();
            var resampled = new List<float>();
            capture.DataAvailable += (_, e) =>
            {
                stereo.Clear();
                resampled.Clear();
                RecordingAudio.ToStereo(e.Buffer.AsSpan(0, e.BytesRecorded), isFloat, format.BitsPerSample, format.Channels, stereo);
                resampler.Process(stereo, resampled);
                var now = TimeSpan.FromSeconds(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);
                _mix.Write(source, resampled, (long)((now - _origin).TotalSeconds * RecordingAudio.SampleRate));
            };
            _captures.Add(capture);
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException)
        {
            CrashLog.Write("recording-audio", e.Message);
        }
    }
}
