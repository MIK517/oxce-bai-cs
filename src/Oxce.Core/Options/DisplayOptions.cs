namespace Oxce.Core.Options;

/// <summary>
/// The options that have a second set while the player edits them (the reference's <c>new*</c> variables, <c>Options::backupDisplay</c> and
/// <c>switchDisplay</c>), so that the display in use can come back.
/// </summary>
public static class DisplayOptions
{
    /// <summary>The fifteen options of <c>switchDisplay</c>.</summary>
    public static IReadOnlyList<string> Ids { get; } =
    [
        "displayWidth", "displayHeight", "useOpenGL", "useScaleFilter", "battlescapeScale", "geoscapeScale", "useHQXFilter", "useOpenGLShader",
        "useXBRZFilter", "rootWindowedMode", "windowedModePositionX", "windowedModePositionY", "fullscreen", "allowResize", "borderless",
    ];

    /// <summary>The ones whose change the player must confirm (<c>OptionsBaseState::btnOkClick</c>): neither the window's mode nor the scales nor the xBRZ filter.</summary>
    private static readonly string[] Confirmed =
        ["displayWidth", "displayHeight", "useOpenGL", "useScaleFilter", "useHQXFilter", "useOpenGLShader"];

    /// <summary>Whether a change from one display to the other is asked about.</summary>
    public static bool NeedConfirmation(UserOptions before, UserOptions after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return Confirmed.Any(id => before.Get(id) != after.Get(id));
    }
}
