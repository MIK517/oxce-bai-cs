namespace Oxce.Platform.Sdl;

/// <summary>What <see cref="SdlScreenHost"/> gives its window; its size, mode and position are the user options' (<c>ScreenApp.WindowMode</c>).</summary>
/// <param name="Title">The caption (Game::Game's <c>SDL_WM_SetCaption</c>).</param>
public sealed record SdlWindowOptions(string Title)
{
    /// <summary>The window's icon as a PNG file (CrossPlatform::setWindowIcon); empty for the system's own.</summary>
    public ReadOnlyMemory<byte> Icon { get; init; }

    /// <summary>Ends the run after this time, for an unattended one.</summary>
    public TimeSpan? MaximumRunTime { get; init; }

    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Title);
        if (MaximumRunTime is { } maximumRunTime)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(maximumRunTime, TimeSpan.Zero, nameof(MaximumRunTime));
        }
    }
}
