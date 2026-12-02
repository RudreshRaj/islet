namespace Islet.Core.Display;

// Monitors report brightness (VCP code 0x10) on their own scale, usually 0-100 but not always.
public static class BrightnessLevel
{
    public static int ToPercent(uint current, uint maximum) =>
        maximum == 0 ? 0 : (int)Math.Round(Math.Min(current, maximum) * 100.0 / maximum);

    public static uint FromPercent(int percent, uint maximum) =>
        (uint)Math.Round(Math.Clamp(percent, 0, 100) * maximum / 100.0);

    // Steps snap to the step grid so 47 + 10 lands on 50, not 57.
    public static int Step(int percent, int step)
    {
        if (step == 0)
            return Math.Clamp(percent, 0, 100);
        var size = Math.Abs(step);
        var snapped = step > 0
            ? (percent / size + 1) * size
            : (percent + size - 1) / size * size - size;
        return Math.Clamp(snapped, 0, 100);
    }
}
