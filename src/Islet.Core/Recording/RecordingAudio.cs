namespace Islet.Core.Recording;

// Audio for screen recordings: each capture device's packets are turned into 48 kHz stereo float and queued per
// source; the encoder pulls fixed-length blocks that mix every source and fill the gaps with silence.
public static class RecordingAudio
{
    public const int SampleRate = 48000;
    public const int Channels = 2;

    // Decodes interleaved PCM (16/24/32-bit integer or 32-bit float) with any channel count into stereo floats.
    public static void ToStereo(ReadOnlySpan<byte> data, bool isFloat, int bitsPerSample, int channels, List<float> output)
    {
        var bytes = bitsPerSample / 8;
        var frame = bytes * channels;
        if (frame == 0)
            return;
        for (var i = 0; i + frame <= data.Length; i += frame)
        {
            var left = Read(data[i..], isFloat, bytes);
            var right = channels > 1 ? Read(data[(i + bytes)..], isFloat, bytes) : left;
            output.Add(left);
            output.Add(right);
        }
    }

    private static float Read(ReadOnlySpan<byte> data, bool isFloat, int bytes) => (isFloat, bytes) switch
    {
        (true, 4) => BitConverter.ToSingle(data),
        (false, 2) => BitConverter.ToInt16(data) / 32768f,
        (false, 3) => ((data[0] << 8) | (data[1] << 16) | (data[2] << 24)) / 2147483648f,
        (false, 4) => BitConverter.ToInt32(data) / 2147483648f,
        _ => 0f,
    };
}

// Linear-interpolation resampler for interleaved stereo; keeps its position between packets.
public sealed class StereoResampler(int sourceRate, int targetRate = RecordingAudio.SampleRate)
{
    private readonly double _step = sourceRate / (double)targetRate;
    private double _position = 1;
    private float _lastLeft;
    private float _lastRight;

    public void Process(List<float> stereo, List<float> output)
    {
        if (sourceRate == targetRate)
        {
            output.AddRange(stereo);
            return;
        }
        var frames = stereo.Count / 2;
        // Position is measured from the frame before this packet (the last one of the previous packet), so index -1.
        while (_position < frames)
        {
            var index = (int)Math.Floor(_position);
            var t = (float)(_position - index);
            var (l0, r0) = index == 0 ? (_lastLeft, _lastRight) : (stereo[(index - 1) * 2], stereo[(index - 1) * 2 + 1]);
            var (l1, r1) = (stereo[index * 2], stereo[index * 2 + 1]);
            output.Add(l0 + (l1 - l0) * t);
            output.Add(r0 + (r1 - r0) * t);
            _position += _step;
        }
        if (frames > 0)
        {
            _lastLeft = stereo[^2];
            _lastRight = stereo[^1];
        }
        _position -= frames;
    }
}

// Per-source timelines of 48 kHz stereo float, counted in frames since the recording started. Each packet is placed
// by its arrival time: a source that went quiet (loopback delivers nothing while nothing plays) gets silence for the
// gap, and one that runs ahead of real time is trimmed. Read mixes the sources block by block, so the encoder may pull
// late or in bursts without shifting the sound against the video.
public sealed class AudioMixBuffer(int sources)
{
    public const int GapTolerance = RecordingAudio.SampleRate / 25;
    public const int AheadTolerance = RecordingAudio.SampleRate / 10;

    private readonly Queue<float>[] _queues = [.. Enumerable.Range(0, sources).Select(_ => new Queue<float>())];
    private readonly long[] _start = new long[sources];
    private readonly Lock _sync = new();
    private long _cursor;

    // endFrame: frames since the start at the moment the packet arrived, i.e. where its last frame belongs.
    public void Write(int source, List<float> stereo, long endFrame)
    {
        lock (_sync)
        {
            var queue = _queues[source];
            var frames = stereo.Count / 2;
            var head = _start[source] + queue.Count / 2;
            var start = endFrame - frames;
            // Nothing queued means the reader may already have passed this point: that part of the packet is dropped.
            var skip = queue.Count == 0 ? (int)Math.Clamp(_cursor - start, 0, frames) : 0;
            start += skip;
            if (start - head > GapTolerance)
            {
                for (var i = 0; i < (start - head) * 2; i++)
                    queue.Enqueue(0f);
                head = start;
            }
            var keep = Math.Min(frames - skip, Math.Max(0, endFrame + AheadTolerance - head));
            for (var i = skip * 2; i < (skip + keep) * 2; i++)
                queue.Enqueue(stereo[i]);
        }
    }

    // Returns the next frames * 2 interleaved 16-bit samples; audio that has not arrived yet is silence.
    public short[] Read(int frames)
    {
        var mix = new float[frames * 2];
        lock (_sync)
        {
            for (var s = 0; s < _queues.Length; s++)
            {
                var queue = _queues[s];
                while (_start[s] < _cursor && queue.Count > 0)
                {
                    queue.Dequeue();
                    queue.Dequeue();
                    _start[s]++;
                }
                for (var i = 0; i < mix.Length && queue.Count > 0; i += 2)
                {
                    mix[i] += queue.Dequeue();
                    mix[i + 1] += queue.Dequeue();
                    _start[s]++;
                }
                _start[s] = Math.Max(_start[s], _cursor + frames);
            }
            _cursor += frames;
        }
        var output = new short[mix.Length];
        for (var i = 0; i < mix.Length; i++)
            output[i] = (short)(Math.Clamp(mix[i], -1f, 1f) * 32767f);
        return output;
    }
}
