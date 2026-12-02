using NAudio.CoreAudioApi;
using NAudio.Dsp;
using NAudio.Wave;

namespace Islet.App.Services;

// NAudio 3 marks the classic loopback capture obsolete in favour of a builder API; the old one still does exactly
// system-wide loopback, which is all this needs.
#pragma warning disable CS0618

// Listens to what the speakers play (WASAPI loopback) and boils it down to a few smoothed band levels.
// Runs only while something on screen shows the bars.
internal sealed class AudioVisualizer : IDisposable
{
    public const int Bands = 4;
    private const int FftLog2 = 10;
    private const int FftSize = 1 << FftLog2;

    // Bass, low mids, high mids, treble, as FFT bin ranges at 48 kHz (about 47 Hz per bin).
    private static readonly (int From, int To)[] BandBins = [(1, 4), (4, 16), (16, 64), (64, 256)];

    private readonly float[] _window = new float[FftSize];
    private readonly Complex[] _fft = new Complex[FftSize];
    private readonly float[] _levels = new float[Bands];
    private readonly object _gate = new();
    private WasapiLoopbackCapture? _capture;
    private int _filled;

    public bool Running => _capture is not null;

    public void Start()
    {
        if (_capture is not null)
            return;
        try
        {
            _capture = new WasapiLoopbackCapture();
            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += (_, _) => Array.Clear(_levels);
            _capture.StartRecording();
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            _capture?.Dispose();
            _capture = null;
        }
    }

    public void Stop()
    {
        if (_capture is null)
            return;
        _capture.DataAvailable -= OnData;
        _capture.StopRecording();
        _capture.Dispose();
        _capture = null;
        lock (_gate)
            Array.Clear(_levels);
    }

    public void CopyLevels(Span<float> target)
    {
        lock (_gate)
            _levels.AsSpan().CopyTo(target);
    }

    public void Dispose() => Stop();

    private void OnData(object? sender, WaveInEventArgs e)
    {
        if (_capture?.WaveFormat is not { Encoding: WaveFormatEncoding.IeeeFloat or WaveFormatEncoding.Extensible, BitsPerSample: 32 } format)
            return;
        var channels = format.Channels;
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded));
        for (var i = 0; i + channels <= samples.Length; i += channels)
        {
            var mono = 0f;
            for (var c = 0; c < channels; c++)
                mono += samples[i + c];
            _window[_filled++] = mono / channels;
            if (_filled == FftSize)
            {
                Analyse();
                _filled = 0;
            }
        }
    }

    private void Analyse()
    {
        for (var i = 0; i < FftSize; i++)
        {
            _fft[i].X = (float)(_window[i] * FastFourierTransform.HannWindow(i, FftSize));
            _fft[i].Y = 0;
        }
        FastFourierTransform.FFT(true, FftLog2, _fft);

        Span<float> next = stackalloc float[Bands];
        for (var b = 0; b < Bands; b++)
        {
            var (from, to) = BandBins[b];
            var sum = 0f;
            for (var k = from; k < to; k++)
                sum += MathF.Sqrt(_fft[k].X * _fft[k].X + _fft[k].Y * _fft[k].Y);
            // Log scale so quiet passages still move; treble gets a lift because it carries less energy.
            var magnitude = sum / (to - from) * (1f + b * 0.8f);
            next[b] = Math.Clamp((20f * MathF.Log10(magnitude + 1e-6f) + 60f) / 50f, 0f, 1f);
        }
        lock (_gate)
        {
            for (var b = 0; b < Bands; b++)
                _levels[b] = next[b] > _levels[b] ? next[b] : _levels[b] * 0.7f + next[b] * 0.3f;
        }
    }
}
