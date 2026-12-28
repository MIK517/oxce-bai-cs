using System.Buffers.Binary;
using Oxce.Core.Compatibility;
using Oxce.Formats.Containers;
using Oxce.Mods.Files;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Resources;

// Keep resource resolution and cache dependency discovery on the same inventory and
// read boundary. These are the only asset bytes inspected while compiling content.
internal static class SharedResourceInputs
{
    internal static IReadOnlyList<(string SetId, string Path)> Sprites { get; } = Array.AsReadOnly(new[]
    {
        ("BIGOBS.PCK", "UNITS/BIGOBS.TAB"),
        ("FLOOROB.PCK", "UNITS/FLOOROB.TAB"),
        ("HANDOB.PCK", "UNITS/HANDOB.TAB"),
        ("SMOKE.PCK", "UFOGRAPH/SMOKE.TAB"),
        ("HIT.PCK", "UFOGRAPH/HIT.TAB"),
        ("BASEBITS.PCK", "GEOGRAPH/BASEBITS.TAB"),
        ("INTICON.PCK", "GEOGRAPH/INTICON.TAB"),
    });

    internal static IReadOnlyList<(string SetId, string Preferred, string Fallback)> Sounds { get; } =
        Array.AsReadOnly(new[]
        {
            ("GEO.CAT", "SOUND/SAMPLE.CAT", "SOUND/SOUND2.CAT"),
            ("BATTLE.CAT", "SOUND/SAMPLE2.CAT", "SOUND/SOUND1.CAT"),
        });

    internal static VirtualFileEntry? FindSound(VirtualFileCatalog files, string preferred, string fallback) =>
        files.TryGet(preferred, out var entry) || files.TryGet(fallback, out entry) ? entry : null;

    /// <summary>The CAT file of a <c>soundDefs</c> rule, which is looked for in <c>SOUND</c> only; a rule without a file or with a path that names none has none in either validation mode.</summary>
    internal static VirtualFileEntry? FindDefined(VirtualFileCatalog files, SoundDefinitionRule rule) =>
        VirtualPath.TryNormalizeLookup("SOUND/" + rule.File, directory: false, InputValidationMode.Compatibility, out var path) && files.TryGet(path, out var entry) ? entry : null;

    internal static SharedResourceHeader ReadHeader(VirtualFileEntry entry)
    {
        using var stream = entry.OpenRead();
        var length = stream.Length;
        Span<byte> prefix = stackalloc byte[sizeof(uint)];
        prefix.Clear();
        stream.ReadExactly(prefix[..(int)Math.Min(length, prefix.Length)]);
        return new SharedResourceHeader(length, BinaryPrimitives.ReadUInt32LittleEndian(prefix));
    }

    /// <summary>The number of frames of a PCK file, which <c>SurfaceSet::loadPck</c> takes from the offsets beside it; a rest that makes no whole offset is refused in strict mode only.</summary>
    internal static int ReadTabCount(VirtualFileEntry entry, InputValidationMode mode)
    {
        var header = ReadHeader(entry);
        if (header.Length == 0) return 0;
        if (header.Length < sizeof(uint)) return checked((int)(header.Length / sizeof(ushort)));
        var width = header.FirstWord == 0 ? sizeof(uint) : sizeof(ushort);
        if (mode == InputValidationMode.Strict && header.Length % width != 0) throw new InvalidDataException($"TAB resource '{entry.SourcePath}' is malformed.");
        return checked((int)(header.Length / width));
    }

    /// <summary>
    /// Number of sounds <c>CatFile</c> maps from a CAT file. Only the offset table is read;
    /// its validation follows <paramref name="mode"/>.
    /// </summary>
    internal static int ReadCatCount(VirtualFileEntry entry, InputValidationMode mode)
    {
        using var stream = entry.OpenRead();
        var length = stream.Length;
        Span<byte> prefix = stackalloc byte[sizeof(uint)];
        prefix.Clear();
        var prefixLength = (int)Math.Min(length, prefix.Length);
        stream.ReadExactly(prefix[..prefixLength]);
        var firstOffset = BinaryPrimitives.ReadUInt32LittleEndian(prefix);
        var tableLength = firstOffset >= length || firstOffset / 8 > CatArchive.DefaultMaximumEntries
            ? prefixLength
            : (int)(firstOffset / 8 * 8);
        if (tableLength <= prefixLength)
            return CatArchive.ReadEntryOffsets(prefix[..prefixLength], length, validationMode: mode).Length;
        var table = new byte[tableLength];
        prefix.CopyTo(table);
        stream.ReadExactly(table.AsSpan(prefix.Length));
        return CatArchive.ReadEntryOffsets(table, length, validationMode: mode).Length;
    }
}

internal readonly record struct SharedResourceHeader(long Length, uint FirstWord);
