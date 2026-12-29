using Oxce.Core.Diagnostics;
using Oxce.Formats.Audio;
using Oxce.Mods;

namespace Oxce.Resources;

/// <summary>The sound font that MIDI music is played with (ADR 0057, "MIDI needs a sound font"): a file of the player's or the game's own, read when the first track asks for it, and told once when it cannot be. Any thread may ask.</summary>
public sealed class SoundFontFile
{
    /// <summary>The folder of the fonts: the game's own beside the program, and the player's in the user folder.</summary>
    public const string FolderName = "SoundFonts";

    /// <summary>The game's own font, which the build puts there under this name.</summary>
    public const string ShippedName = "default.sf2";

    /// <summary>The option's value for the operating system's instruments, which are refused until they are ported (Phase 8 branch 5, S11b).</summary>
    public const string SystemOption = "system";

    private readonly Lazy<SoundFontBank?> _bank;

    public SoundFontFile(string path, IDiagnosticSink? diagnostics = null)
    {
        Path = path ?? throw new ArgumentNullException(nameof(path));
        _bank = new Lazy<SoundFontBank?>(() => Read(path, diagnostics ?? NullDiagnosticSink.Instance));
    }

    public string Path { get; }

    /// <summary>The font, which the first call reads; null when it cannot be read.</summary>
    public SoundFontBank? Load() => _bank.Value;

    /// <summary>The file that <see cref="Oxce.Core.Options.UserOptionCatalog.SoundFontId"/> names.</summary>
    /// <param name="option">Empty for the game's own font, a file in the user folder's <see cref="FolderName"/>, a whole path, or <see cref="SystemOption"/>, which is no file and the answer itself.</param>
    /// <param name="programFolder">The program's folder.</param>
    /// <param name="userFolder">The user folder.</param>
    public static string Find(string option, string programFolder, string userFolder)
    {
        ArgumentNullException.ThrowIfNull(option);
        if (IsSystem(option)) return SystemOption;
        return option.Length == 0 ? System.IO.Path.Combine(programFolder, FolderName, ShippedName) : System.IO.Path.Combine(userFolder, FolderName, option);
    }

    /// <summary>Whether the option asks for the system's instruments, in any case, as names of files are told apart by it on some systems only.</summary>
    public static bool IsSystem(string option) => string.Equals(option, SystemOption, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the game has its own font beside the program.</summary>
    public static bool IsShipped(string programFolder) => File.Exists(Find("", programFolder, ""));

    /// <summary>The names of the fonts in the user folder's <see cref="FolderName"/>, in order; none without the folder.</summary>
    public static IReadOnlyList<string> List(string userFolder)
    {
        try
        {
            return [.. Directory.EnumerateFiles(System.IO.Path.Combine(userFolder, FolderName)).Select(static file => System.IO.Path.GetFileName(file))
                .Where(static name => name.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).ThenBy(static name => name, StringComparer.Ordinal)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static SoundFontBank? Read(string path, IDiagnosticSink diagnostics)
    {
        if (path == SystemOption)
        {
            diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingSoundFont, DiagnosticSeverity.Warning,
                $"MIDI music and GM.CAT are not played: the system's instruments, which the option {Oxce.Core.Options.UserOptionCatalog.SoundFontId} names, are not supported yet (Phase 8 branch 5, S11b)"));
            return null;
        }
        try
        {
            using var file = File.OpenRead(path);
            return SoundFontBank.Load(file);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            var reason = error is FileNotFoundException or DirectoryNotFoundException ? "there is no such file" : error.Message;
            diagnostics.Report(new DiagnosticEvent(ModDiagnosticCodes.MissingSoundFont, DiagnosticSeverity.Warning,
                $"MIDI music and GM.CAT are not played without a sound font. '{path}' cannot be used: {reason}. The option {Oxce.Core.Options.UserOptionCatalog.SoundFontId} names another SF2 file"));
            return null;
        }
    }
}
