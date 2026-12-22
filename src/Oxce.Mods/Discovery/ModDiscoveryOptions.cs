using Oxce.Core.Compatibility;
using Oxce.Formats.Yaml;
using Oxce.Mods.Files;

namespace Oxce.Mods.Discovery;

public sealed record ModDiscoveryOptions
{
    public const int DefaultMaximumMods = 10_000;
    public const int DefaultMaximumArchives = 1_000;

    public int MaximumMods { get; init; } = DefaultMaximumMods;

    public int MaximumArchives { get; init; } = DefaultMaximumArchives;

    public DirectoryScanOptions LayerScan { get; init; } = new();

    public ZipArchiveScanOptions ArchiveScan { get; init; } = new();

    /// <summary>The folders searched for the game's own files (<c>UFO</c>, <c>TFTD</c>, <c>common</c>, as a folder or a ZIP); the first that has one wins.</summary>
    public IReadOnlyList<string> ExternalResourceRoots { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The game's data folder, searched after <see cref="ExternalResourceRoots"/>: a folder in it counts only with the reference's minimum of
    /// entries (<see cref="GameFolders.FindFolder"/>). Null when the roots are all there is.
    /// </summary>
    public string? DataFolder { get; init; }

    /// <summary>The last place after <see cref="DataFolder"/>, the reference's working directory; not searched without a data folder.</summary>
    public string? WorkingFolder { get; init; }

    /// <summary>
    /// Strict (the default) reports every mod that is left out as an error. Compatibility follows the reference: a mod that cannot be used is a warning, and only a
    /// <c>metadata.yml</c> that cannot be read is an error, because it stops the reference's start (ADR 0054).
    /// </summary>
    public InputValidationMode ValidationMode { get; init; } = InputValidationMode.Strict;

    public YamlReadOptions MetadataYaml { get; init; } = new();

    public CancellationToken CancellationToken { get; init; }

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumMods);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaximumArchives);
        ArgumentNullException.ThrowIfNull(LayerScan);
        ArgumentNullException.ThrowIfNull(ArchiveScan);
        ArgumentNullException.ThrowIfNull(ExternalResourceRoots);
        if (ExternalResourceRoots.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("External resource roots cannot contain empty paths.", nameof(ExternalResourceRoots));
        }

        if (DataFolder is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(DataFolder);
        }

        ValidationMode.Validate();
        ArgumentNullException.ThrowIfNull(MetadataYaml);
    }
}
