using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Mods;

namespace Oxce.Resources;

/// <summary>The instruments that MIDI music is played with (ADR 0057, "MIDI needs a sound font"): the system's or a file of the player's own, read when the first track asks for them, and told once when they cannot be. Any thread may ask.</summary>
public sealed class SoundFontFile
{
    /// <summary>The folder in the user folder for the player's fonts.</summary>
    public const string FolderName = "SoundFonts";

    /// <summary>The option's value for the system's instruments, like an empty one.</summary>
    public const string SystemOption = "system";

    // The fonts for all instruments of General MIDI that distributions name so, the one that the system's own settings choose first. Others may have only a part of them.
    private static readonly string[] KnownFonts = ["default-GM.sf2", "default.sf2", "FluidR3_GM.sf2", "FluidR3_GM2-2.sf2", "TimGM6mb.sf2"];

    private readonly Lazy<(SoundFontBank Bank, string Path)?> _bank;

    /// <param name="paths">The files, of which the first one that can be read is taken; none for a system without instruments.</param>
    /// <param name="diagnostics">Told once when none can be read.</param>
    public SoundFontFile(IReadOnlyList<string> paths, IDiagnosticSink? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        _bank = new(() => Read(paths, diagnostics ?? NullDiagnosticSink.Instance));
    }

    /// <summary>The file that was read; empty before <see cref="Load"/> and when none can be.</summary>
    public string Path => _bank.IsValueCreated ? _bank.Value?.Path ?? "" : "";

    /// <summary>The font, which the first call reads; null when none can be read.</summary>
    public SoundFontBank? Load() => _bank.Value?.Bank;

    /// <summary>The files that <see cref="Oxce.Core.Options.UserOptionCatalog.SoundFontId"/> names, the best first.</summary>
    /// <param name="option">Empty or <see cref="SystemOption"/> for the system's instruments, a file in the user folder's <see cref="FolderName"/>, or a whole path.</param>
    /// <param name="userFolder">The user folder.</param>
    /// <param name="systemFiles"><see cref="FindSystemFiles"/>.</param>
    public static IReadOnlyList<string> Find(string option, string userFolder, IReadOnlyList<string> systemFiles)
    {
        ArgumentNullException.ThrowIfNull(option);
        return IsSystem(option) ? systemFiles : [System.IO.Path.Combine(userFolder, FolderName, option)];
    }

    /// <summary>Whether the option asks for the system's instruments, by name in any case, as names of files are told apart by it on some systems only.</summary>
    public static bool IsSystem(string option)
    {
        ArgumentNullException.ThrowIfNull(option);
        return option.Length == 0 || option.Equals(SystemOption, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The files with the instruments of this system, which are only read where they lie: the DLS file of Windows or macOS, or the sound fonts that a Linux distribution has installed.</summary>
    public static IReadOnlyList<string> FindSystemFiles()
    {
        if (OperatingSystem.IsWindows()) return Existing(System.IO.Path.Combine(Environment.SystemDirectory, "drivers", "gm.dls"));
        if (OperatingSystem.IsMacOS()) return Existing("/System/Library/Components/CoreAudio.component/Contents/Resources/gs_instruments.dls");
        return FindFonts("/usr/share/sounds/sf2", "/usr/share/soundfonts", "/usr/local/share/soundfonts");

        static IReadOnlyList<string> Existing(string path) => File.Exists(path) ? [path] : [];
    }

    /// <summary>The fonts in folders of a system: those with all instruments by their usual names first, then the others in order.</summary>
    public static IReadOnlyList<string> FindFonts(params IReadOnlyList<string> folders)
    {
        var files = folders.SelectMany(static folder => FontsIn(folder).Select(name => System.IO.Path.Combine(folder, name))).ToArray();
        return [.. files.OrderBy(static file => Array.IndexOf(KnownFonts, System.IO.Path.GetFileName(file)) is >= 0 and var place ? place : KnownFonts.Length)];
    }

    /// <summary>The names of the fonts in the user folder's <see cref="FolderName"/>, in order; none without the folder.</summary>
    public static IReadOnlyList<string> List(string userFolder) => FontsIn(System.IO.Path.Combine(userFolder, FolderName));

    private static IReadOnlyList<string> FontsIn(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder).Select(static file => System.IO.Path.GetFileName(file))
                .Where(static name => name.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ThenBy(static name => name, StringComparer.Ordinal)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static (SoundFontBank, string)? Read(IReadOnlyList<string> paths, IDiagnosticSink diagnostics)
    {
        var reasons = new List<string>();
        foreach (var path in paths)
        {
            try
            {
                using var file = File.OpenRead(path);
                return (SoundFontBank.Load(file), path);
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                reasons.Add($"'{path}' cannot be used: {(error is FileNotFoundException or DirectoryNotFoundException ? "there is no such file" : error.Message.TrimEnd('.'))}. ");
            }
        }
        diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingSoundFont, DiagnosticSeverity.Warning,
            $"MIDI music and GM.CAT are not played without instruments. {(reasons.Count == 0 ? "The system has none. " : string.Concat(reasons))}The option {Oxce.Core.Options.UserOptionCatalog.SoundFontId} names an SF2 file"));
        return null;
    }
}
