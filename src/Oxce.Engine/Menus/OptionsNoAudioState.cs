using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary><c>OptionsNoAudioState</c>: the audio page without a sound device.</summary>
public sealed class OptionsNoAudioState : OptionsBaseState
{
    private const string PageCategory = "audioMenu";

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsNoAudioState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth)
    {
        SetCategory(Audio);

        Error = new Text(218, 136, 94, 8);
        Add(Error, "text", PageCategory);
        CenterAllSurfaces();

        Error.SetAlign(TextHorizontalAlign.Center);
        Error.SetVerticalAlign(TextVerticalAlign.Middle);
        Error.SetBig();
        Error.SetWordWrap(true);
        Error.SetText(Tr("STR_NO_AUDIO_HARDWARE_DETECTED").Text);
    }

    public Text Error { get; }
}
