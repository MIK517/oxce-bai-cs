namespace Oxce.Engine.Audio;

/// <summary>
/// The speed that the reference gives a file whose rate is not the output's (ADR 0057). SDL 1.2 converts a rate by halving or doubling it alone (<c>SDL_BuildAudioCVT</c>) and leaves the rest as it is, so that
/// what then is not at the output's rate is heard too fast or too slow.
/// </summary>
public static class OriginalSampleSpeed
{
    /// <summary>How many frames of the file are heard in a second there, to the nearest whole one.</summary>
    /// <param name="fileRate">The file's rate.</param>
    /// <param name="outputRate">The output's.</param>
    public static int RateOf(int fileRate, int outputRate)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(fileRate, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(outputRate, 1);
        // Compared in hundreds, as there.
        var (low, high) = fileRate > outputRate ? ((long)outputRate, (long)fileRate) : (fileRate, outputRate);
        var factor = 1L;
        while (low / 100 != high / 100 && low * 2 / 100 <= high / 100)
        {
            low *= 2;
            factor *= 2;
        }
        return (int)(fileRate > outputRate ? outputRate * factor : Math.Max(1, (outputRate + factor / 2) / factor));
    }
}
