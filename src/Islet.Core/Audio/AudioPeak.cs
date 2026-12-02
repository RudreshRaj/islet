namespace Islet.Core.Audio;

// Level meter smoothing for the microphone peak.
public static class AudioPeak
{
    // Rises at once and falls back slowly, so speech reads as a steady bar rather than flicker.
    public static float Smooth(float previous, float peak) =>
        peak >= previous ? peak : Math.Max(peak, previous * 0.85f);
}
