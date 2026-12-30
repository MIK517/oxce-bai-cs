namespace Oxce.Engine.Audio;

public static class AudioVolumeCurve
{
    public const int MaximumSetting = 128;
    private const double Gradient = 10;

    public static double ToGain(int setting)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(setting);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(setting, MaximumSetting);
        // At the maximum the rounding would make it a little more than 1, which no bus takes.
        return Math.Min((Math.Exp(Math.Log(Gradient + 1) * setting / MaximumSetting) - 1) / Gradient, 1);
    }

    public static int ToLegacyMixerVolume(int setting) => (int)(ToGain(setting) * MaximumSetting);
}
