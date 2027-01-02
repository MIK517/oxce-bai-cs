namespace Oxce.Formats.Yaml;

public sealed record YamlWriteOptions
{
    public int MaxBytes { get; init; } = YamlReadOptions.DefaultMaxBytes;

    public int MaxDepth { get; init; } = 128;

    /// <summary>Counted as the reader counts, so that a document that it would refuse is not written.</summary>
    public int MaxNodes { get; init; } = YamlReadOptions.DefaultMaxNodes;

    public int IndentSize { get; init; } = 2;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxNodes);
        ArgumentOutOfRangeException.ThrowIfLessThan(IndentSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(IndentSize, 8);
    }
}
