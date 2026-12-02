using Islet.Core.Recording;

namespace Islet.Core.Tests;

public class RecordingAudioTests
{
    [Fact]
    public void Decodes_pcm_and_float_and_spreads_mono_to_both_channels()
    {
        var pcm = new byte[4];
        BitConverter.TryWriteBytes(pcm.AsSpan(0), (short)16384);
        BitConverter.TryWriteBytes(pcm.AsSpan(2), (short)-16384);
        var output = new List<float>();
        RecordingAudio.ToStereo(pcm, isFloat: false, 16, 1, output);
        Assert.Equal([0.5f, 0.5f, -0.5f, -0.5f], output);

        var floats = new byte[24];
        float[] frame = [0.1f, 0.2f, 0.9f];
        for (var i = 0; i < 6; i++)
            BitConverter.TryWriteBytes(floats.AsSpan(i * 4), frame[i % 3]);
        output.Clear();
        RecordingAudio.ToStereo(floats, isFloat: true, 32, 3, output);
        Assert.Equal([0.1f, 0.2f, 0.1f, 0.2f], output);
    }

    [Fact]
    public void Resampler_produces_the_target_rate_across_packets()
    {
        var resampler = new StereoResampler(44100);
        var output = new List<float>();
        for (var packet = 0; packet < 100; packet++)
            resampler.Process([.. Enumerable.Repeat(0.25f, 441 * 2)], output);
        Assert.InRange(output.Count / 2, 47999, 48001);
        Assert.All(output, s => Assert.Equal(0.25f, s, 4));
    }

    [Fact]
    public void Resampler_passes_matching_rate_through()
    {
        var output = new List<float>();
        new StereoResampler(48000).Process([0.1f, 0.2f], output);
        Assert.Equal([0.1f, 0.2f], output);
    }

    [Fact]
    public void Mix_adds_sources_and_pads_silence()
    {
        var mix = new AudioMixBuffer(2);
        mix.Write(0, Frames(2, 0.25f), endFrame: 2);
        mix.Write(1, Frames(1, 0.25f), endFrame: 1);
        var block = mix.Read(3);
        Assert.Equal(6, block.Length);
        Assert.Equal(16383, block[0]);
        Assert.Equal(8191, block[2]);
        Assert.Equal(0, block[4]);
    }

    [Fact]
    public void Mix_clips_loud_sums()
    {
        var mix = new AudioMixBuffer(2);
        mix.Write(0, Frames(1, 0.8f), endFrame: 1);
        mix.Write(1, Frames(1, 0.8f), endFrame: 1);
        Assert.Equal(short.MaxValue, mix.Read(1)[0]);
    }

    [Fact]
    public void A_quiet_gap_becomes_silence_even_when_read_late()
    {
        var mix = new AudioMixBuffer(1);
        var gap = AudioMixBuffer.GapTolerance * 3;
        mix.Write(0, Frames(100, 0.5f), endFrame: gap + 100);
        var block = mix.Read(gap + 100);
        Assert.Equal(0, block[(gap - 1) * 2]);
        Assert.Equal(16383, block[gap * 2]);
    }

    [Fact]
    public void Audio_that_arrives_after_its_time_was_read_is_dropped_not_shifted()
    {
        var mix = new AudioMixBuffer(1);
        mix.Read(50);
        mix.Write(0, Frames(100, 0.5f), endFrame: 100);
        var block = mix.Read(50);
        Assert.All(block, s => Assert.Equal(16383, s));
        Assert.All(mix.Read(10), s => Assert.Equal(0, s));
    }

    [Fact]
    public void A_source_running_ahead_of_real_time_is_trimmed()
    {
        const int t = AudioMixBuffer.AheadTolerance;
        var mix = new AudioMixBuffer(1);
        mix.Write(0, Frames(t, 0.5f), endFrame: t);
        mix.Write(0, Frames(t * 3, 0.5f), endFrame: t);
        var block = mix.Read(t * 3);
        Assert.Equal(16383, block[(t * 2 - 1) * 2]);
        Assert.Equal(0, block[t * 2 * 2]);
    }

    private static List<float> Frames(int count, float value) => [.. Enumerable.Repeat(value, count * 2)];
}
