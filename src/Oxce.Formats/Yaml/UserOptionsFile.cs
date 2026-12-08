using System.Text;
using Oxce.Core.Diagnostics;
using Oxce.Core.Options;

namespace Oxce.Formats.Yaml;

/// <summary>
/// The saved form of <see cref="UserOptions"/>: a YAML file with an <c>options</c> map, as the reference's <c>options.cfg</c> has
/// (<c>Options::load</c>, <c>Options::save</c>, <c>Options.cpp:1317-1406</c>). The reference file's <c>mods</c> list is not part of it
/// (Phase 8 owns the active mods).
/// </summary>
public static class UserOptionsFile
{
    private const string OptionsKey = "options";
    private const string OldFileMarker = "NewBattleMission";

    // SDLK_RSHIFT, SDLK_LSHIFT, SDLK_RCTRL, SDLK_LCTRL, SDLK_RALT, SDLK_LALT (SDL_keysym.h): a key binding of a modifier is dropped.
    private static readonly HashSet<int> ModifierKeys = [303, 304, 305, 306, 307, 308];

    /// <summary>
    /// Reads options from the text of a file. Every option takes its saved value, or its default when the entry is missing (<c>OptionInfo::load</c>);
    /// an entry that is no value of the option's type stops the load there, as it stops the reference's (that option and the ones after it, in
    /// registration order, keep their defaults); a key bound to a modifier key becomes unknown (0). An old file (one whose
    /// <c>options</c> map has <c>NewBattleMission</c>) is ignored, as the reference ignores it, and so is text that is not YAML: both
    /// give <see cref="UserOptions.Defaults"/>. Entries the catalog does not know are kept as <see cref="UserOptions.Unrecognized"/>.
    /// </summary>
    public static UserOptions Parse(string yaml, string sourceName = OptionsKey + ".cfg")
    {
        ArgumentNullException.ThrowIfNull(yaml);
        YamlDocumentSet documents;
        try
        {
            documents = YamlCompatibilityReader.Parse(yaml, sourceName);
        }
        catch (YamlFormatException)
        {
            return UserOptions.Defaults;
        }

        if (documents.Documents.Count == 0 ||
            documents.Documents[0].Root is not YamlMappingNode root ||
            !root.TryGet(OptionsKey, out var node) ||
            node is not YamlMappingNode options ||
            options.TryGet(OldFileMarker, out _))
            return UserOptions.Defaults;

        var unrecognized = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in options.Entries)
        {
            if (entry.ScalarKey is { } key && !UserOptionCatalog.TryGet(key, out _))
                unrecognized.TryAdd(key, ScalarText(entry.Value) ?? string.Empty);
        }

        var result = UserOptions.Defaults.WithUnrecognized(unrecognized);
        foreach (var info in UserOptionCatalog.All)
        {
            if (!options.TryGet(info.Id, out var entryNode))
                continue;
            // An entry that is no value of its option's type stops the reference's load (Yaml.h:474-485 throws, Options::load catches):
            // this option and every later one keep their defaults.
            if (ScalarText(entryNode!) is not { } text || !UserOptionCatalog.TryNormalize(info.Type, text, out var value))
                break;
            if (info.Type == UserOptionType.KeyBinding && ModifierKeys.Contains(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)))
                value = "0";
            result = result.With(info.Id, value);
        }

        return result;
    }

    /// <summary>
    /// Writes options as the file's text: the <c>options</c> map with every option of the catalog sorted by key, then the unrecognized
    /// entries sorted by key (<c>Options::save</c> sorts its own and appends the others in the old file's order; ADR 0046).
    /// </summary>
    public static string Emit(UserOptions options, string sourceName = OptionsKey + ".cfg")
    {
        ArgumentNullException.ThrowIfNull(options);
        var span = new SourceSpan(sourceName, new SourcePosition(1, 1, 0), new SourcePosition(1, 1, 0));
        var entries = UserOptionCatalog.All
            .Select(info => (info.Id, Value: options.Get(info.Id)))
            .OrderBy(static pair => pair.Id, StringComparer.Ordinal)
            .Concat(options.Unrecognized.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => (Id: pair.Key, Value: pair.Value)))
            .Select(pair => new YamlMappingEntry(
                new YamlScalarNode(span, pair.Id, YamlScalarStyle.Plain),
                new YamlScalarNode(span, pair.Value, YamlScalarStyle.Plain)));
        var root = new YamlMappingNode(span, [new YamlMappingEntry(
            new YamlScalarNode(span, OptionsKey, YamlScalarStyle.Plain),
            new YamlMappingNode(span, entries))]);
        return YamlCompatibilityWriter.Emit(new YamlDocumentSet(sourceName, [new YamlDocument(root, span)]));
    }

    private static string? ScalarText(YamlNode node) => node switch
    {
        YamlScalarNode scalar => scalar.Value,
        YamlNullNode empty => empty.Spelling,
        _ => null,
    };
}

/// <summary>A store that keeps the options in a YAML file (<see cref="UserOptionsFile"/>), written atomically.</summary>
public sealed class FileUserOptionsStore : IUserOptionsStore
{
    private readonly string _path;

    /// <summary>Creates a store for the file at <paramref name="path"/>; the file and its folder are created by the first save.</summary>
    public FileUserOptionsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
    }

    /// <inheritdoc />
    public UserOptions Load() =>
        File.Exists(_path) ? UserOptionsFile.Parse(File.ReadAllText(_path, Encoding.UTF8), _path) : UserOptions.Defaults;

    /// <inheritdoc />
    public void Save(UserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var directory = Path.GetDirectoryName(_path) ?? throw new InvalidOperationException("The options path has no parent directory.");
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".{Path.GetFileName(_path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, UserOptionsFile.Emit(options, _path), new UTF8Encoding(false));
            if (File.Exists(_path))
                File.Replace(temporary, _path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            else
                File.Move(temporary, _path);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }
}

/// <summary>The real file system for <see cref="UserFolderResolver"/>: a folder is usable when it can be created and a probe file written and read back in it.</summary>
public sealed class PhysicalUserFolderFileSystem : IUserFolderFileSystem
{
    /// <inheritdoc />
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc />
    public bool FolderExists(string path) => Directory.Exists(path);

    /// <inheritdoc />
    public bool CanReadWriteFile(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public bool TryEnsureWritableFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probe = Path.Combine(path, $".write-probe-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            try
            {
                return File.ReadAllText(probe) == "ok";
            }
            finally
            {
                File.Delete(probe);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }
}
