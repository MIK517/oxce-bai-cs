// Port to C# of a part of fmopl.c, the software implementation of an FM sound generator, version 0.37a.
//
// Copyright (C) 1999,2000 Tatsuyuki Satoh , MultiArcadeMachineEmurator development
// Modified version for X-COM (increased polyphony) by Volutar
// Ported to C# and changed for OXCE .NET in 2026
//
// The version that this was ported from (src/Engine/Adlib/fmopl.cpp of OpenXcom Extended) is a fork of the MAME one, relicensed under the LGPL.
//
// This library is free software; you can redistribute it and/or modify it under the terms of the GNU Lesser General Public License as published by the
// Free Software Foundation; either version 2.1 of the License, or (at your option) any later version.
//
// This library is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or
// FITNESS FOR A PARTICULAR PURPOSE. See the GNU Lesser General Public License for more details.
//
// You should have received a copy of the GNU Lesser General Public License along with this library; if not, write to the Free Software Foundation, Inc.,
// 51 Franklin Street, Fifth Floor, Boston, MA 02110-1301 USA

namespace Oxce.Formats.Audio;

/// <summary>
/// The tables of <see cref="OplChip"/>, for the one clock of the game and the one rate that the port synthesises at, where the reference takes <c>audioSampleRate</c> (<c>OPLOpenTable</c>, <c>OPL_initalize</c>). They never change, so all chips share them.
/// </summary>
internal static class OplTables
{
    /// <summary>The clock of an AdLib card's YM3812, in Hz.</summary>
    public const int Clock = 3_579_545;

    public const int SampleRate = 44_100;

    /// <summary>The steps of 96 dB (<c>EG_ENT</c>), the unit of all levels.</summary>
    public const int LevelSteps = 4096;

    /// <summary>The level from which on nothing is heard.</summary>
    public const int SilentLevel = LevelSteps - 1;

    /// <summary>The steps of a wave (<c>SIN_ENT</c>).</summary>
    public const int WaveSteps = 2048;

    /// <summary>The steps of the slow oscillators (<c>AMS_ENT</c>, <c>VIB_ENT</c>).</summary>
    public const int OscillatorSteps = 512;

    /// <summary>The bits of an oscillator's 32-bit counter below its step (<c>AMS_SHIFT</c>, <c>VIB_SHIFT</c>).</summary>
    public const int OscillatorShift = 32 - 9;

    /// <summary>What a vibrato that changes nothing is (<c>VIB_RATE</c>).</summary>
    public const int EvenVibrato = 256;

    /// <summary>The lower bits of an envelope's counter (<c>ENV_BITS</c>).</summary>
    public const int EnvelopeBits = 16;

    /// <summary>The envelope's counter at the end of the attack, where the decay starts (<c>EG_DST</c>), and where nothing is heard any more (<c>EG_OFF</c>). The attack starts at 0.</summary>
    public const int EnvelopeDecay = LevelSteps << EnvelopeBits, EnvelopeOff = 2 * EnvelopeDecay;

    private const double DecibelsPerStep = 96.0 / LevelSteps;
    private const double FrequencyBase = (double)Clock / SampleRate / 72;

    /// <summary>
    /// The step of the envelope for four times the rate and the key's part, 0 to 15 (<c>AR_TABLE</c>, <c>DR_TABLE</c>). The highest rate with the highest key is one behind the reference's tables. What
    /// lies there in its memory is a 0, so that such an attack, decay or release stands still; the 0 is a part of the table here.
    /// </summary>
    public static int[] AttackSteps { get; } = CreateRates(141280, EnvelopeDecay - 1);
    public static int[] DecaySteps { get; } = CreateRates(1956000, null);

    /// <summary>The step of the phase for a frequency's number in the highest octave (<c>FN_TABLE</c>).</summary>
    public static uint[] PhaseSteps { get; } = Create(1024, static number => (uint)(FrequencyBase * number * 16 * 128 / 2));

    /// <summary>How much softer a high key is, by the octave and the highest four bits of the frequency's number (<c>KSL_TABLE</c>): 3 dB for each octave, counted at 6 dB.</summary>
    public static int[] KeyLevels { get; } = Create(8 * 16, static key => Math.Max(0, HighestOctaveLevels[key & 15] - 256 * (7 - (key >> 4))));

    /// <summary>The envelope's counter where the decay ends (<c>SL_TABLE</c>): steps of 3 dB, but 93 dB for the last.</summary>
    public static int[] SustainLevels { get; } = Create(16, static level => (LevelSteps + 128 * (level == 15 ? 31 : level)) << EnvelopeBits);

    /// <summary>Twice the multiple of the channel's frequency (<c>MUL_TABLE</c>).</summary>
    public static ReadOnlySpan<byte> Multiples => [1, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20, 20, 24, 24, 30, 30];

    /// <summary>The output for a level (<c>TL_TABLE</c>): the positive ones, 0 from the last level on, and as many negative ones.</summary>
    public static int[] Outputs { get; } = CreateOutputs();

    /// <summary>The four waves, one after the other, as the places in <see cref="Outputs"/> where the levels of each step begin (<c>SIN_TABLE</c>): the sine, its positive half, both halves positive, and the rising quarters of those.</summary>
    public static int[] Waves { get; } = CreateWaves();

    /// <summary>The level for the upper bits of an envelope's counter (<c>ENV_CURVE</c>): the attack's curve, the decay's and the end.</summary>
    public static int[] EnvelopeLevels { get; } = Create(2 * LevelSteps + 1, static place => place switch
    {
        < LevelSteps => (int)(Math.Pow((double)(LevelSteps - 1 - place) / LevelSteps, 8) * LevelSteps),
        < 2 * LevelSteps => place - LevelSteps,
        _ => LevelSteps - 1,
    });

    /// <summary>The levels that the tremolo adds, of 1 dB and then of 4.8 dB (<c>AMS_TABLE</c>).</summary>
    public static int[] Tremolo { get; } = CreateOscillator(static (sine, deep) => (deep ? 4.8 : 1.0) / DecibelsPerStep * ((1.0 + sine) / 2));

    /// <summary>What the vibrato makes of <see cref="EvenVibrato"/>, by 7 cents and then by 14 (<c>VIB_TABLE</c>).</summary>
    public static int[] Vibrato { get; } = CreateOscillator(static (sine, deep) => EvenVibrato + EvenVibrato * 0.06 * sine * (deep ? 0.14 : 0.07));

    /// <summary>The steps of the two oscillators' 32-bit counters for each sample (<c>amsIncr</c>, <c>vibIncr</c>).</summary>
    public static int TremoloStep { get; } = OscillatorStep(3.7);
    public static int VibratoStep { get; } = OscillatorStep(6.4);

    private static ReadOnlySpan<short> HighestOctaveLevels => [0, 768, 1024, 1184, 1280, 1376, 1440, 1504, 1536, 1600, 1632, 1664, 1696, 1728, 1760, 1792];

    private static int[] CreateRates(int time, int? highest)
    {
        // Four for no rate at all, 56 that double every fourth, and the 15 of the highest rate, which the key makes no faster.
        var steps = new int[76];
        for (var rate = 4; rate < 75; rate++)
        {
            var between = rate < 60 ? 1.0 + (rate & 3) * 0.25 : 1.0;
            steps[rate] = (int)(FrequencyBase * between * (1 << (Math.Min(rate >> 2, 15) - 1)) * EnvelopeDecay / time);
            if (rate >= 60 && highest is { } step) steps[rate] = step;
        }
        return steps;
    }

    private static int[] CreateOutputs()
    {
        var outputs = new int[4 * LevelSteps];
        for (var level = 0; level < LevelSteps - 1; level++)
        {
            outputs[level] = (int)(((1 << 26) - 1) / Math.Pow(10, DecibelsPerStep * level / 20));
            outputs[2 * LevelSteps + level] = -outputs[level];
        }
        return outputs;
    }

    private static int[] CreateWaves()
    {
        const int Half = WaveSteps / 2, Silent = LevelSteps;
        var waves = new int[4 * WaveSteps];
        waves[0] = waves[Half] = LevelSteps - 1;
        for (var step = 1; step <= WaveSteps / 4; step++)
        {
            var level = (int)(20 * Math.Log10(1 / Math.Sin(2 * Math.PI * step / WaveSteps)) / DecibelsPerStep);
            waves[step] = waves[Half - step] = level;
            waves[Half + step] = waves[WaveSteps - step] = 2 * LevelSteps + level;
        }
        for (var step = 0; step < WaveSteps; step++)
        {
            waves[WaveSteps + step] = step < Half ? waves[step] : Silent;
            waves[2 * WaveSteps + step] = waves[step % Half];
            waves[3 * WaveSteps + step] = (step / (WaveSteps / 4) & 1) != 0 ? Silent : waves[2 * WaveSteps + step];
        }
        return waves;
    }

    private static int[] CreateOscillator(Func<double, bool, double> value) =>
        Create(2 * OscillatorSteps, step => (int)value(Math.Sin(2 * Math.PI * (step % OscillatorSteps) / OscillatorSteps), step >= OscillatorSteps));

    private static int OscillatorStep(double hertz) => (int)((double)OscillatorSteps * (1 << OscillatorShift) / SampleRate * hertz * ((double)Clock / 3600000));

    private static T[] Create<T>(int count, Func<int, T> value) => [.. Enumerable.Range(0, count).Select(value)];
}
