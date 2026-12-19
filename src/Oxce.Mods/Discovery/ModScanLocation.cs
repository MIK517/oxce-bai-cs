namespace Oxce.Mods.Discovery;

/// <summary>A folder of mods, each a folder or a ZIP (<c>scanModDir</c>, <c>FileMap.cpp:1035-1192</c>).</summary>
public sealed record ModScanLocation(string DirectoryPath)
{
    /// <summary>A ZIP of mods scanned before the folder, when it exists: the reference reads <c>mods.zip</c> beside <c>mods</c>.</summary>
    public string? ArchivePath { get; init; }

    /// <summary>Whether a missing folder is an error; the reference scans nothing then.</summary>
    public bool IsRequired { get; init; } = true;

    /// <summary>The reference's <c>protectedLocation</c>: only folders named in <see cref="GameFolders.StandardMods"/> are scanned, and no file.</summary>
    public bool StandardModsOnly { get; init; }
}
