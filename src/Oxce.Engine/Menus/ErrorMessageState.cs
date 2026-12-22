using Oxce.Engine.Widgets;
using Oxce.Rendering;

namespace Oxce.Engine.Menus;

/// <summary><c>ErrorMessageState</c>: a message over the screen that opened it, in that screen's palette, closed by OK.</summary>
public sealed class ErrorMessageState : ScreenState
{
    /// <param name="context">The screen context.</param>
    /// <param name="message">The translated message.</param>
    /// <param name="palette">The palette of the state that opened it.</param>
    /// <param name="color">The controls' colour, cut to a byte as the reference's <c>Uint8</c> parameter does.</param>
    /// <param name="background">The window's background image.</param>
    /// <param name="backgroundColor">The background palette's block, or -1 for the battlescape's high contrast.</param>
    /// <param name="secondaryColor">The message's second colour; 0 for none.</param>
    public ErrorMessageState(ScreenContext context, string message, IndexedPalette palette, int color, string background, int backgroundColor, byte secondaryColor = 0)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(palette);
        ToggleScreen();

        Window = new Window(this, 256, 160, 32, 20, WindowPopup.Both);
        Ok = new TextButton(120, 18, 100, 154);
        Message = new Text(246, 80, 37, 50);

        SetStatePalette(palette);
        if (backgroundColor != -1) SetBackgroundPalette(backgroundColor);

        Add(Window);
        Add(Ok);
        Add(Message);

        CenterAllSurfaces();

        var controls = unchecked((byte)color);
        Window.SetColor(controls);
        SetWindowBackgroundImage(Window, background);

        Ok.SetColor(controls);
        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyOk"]);
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        Message.SetColor(controls);
        if (secondaryColor != 0) Message.SetSecondaryColor(secondaryColor);
        Message.SetAlign(TextHorizontalAlign.Center);
        Message.SetVerticalAlign(TextVerticalAlign.Middle);
        Message.SetBig();
        Message.SetWordWrap(true);
        Message.SetText(message);

        if (backgroundColor == -1)
        {
            Window.SetHighContrast(true);
            Ok.SetHighContrast(true);
            Message.SetHighContrast(true);
        }
    }

    public Window Window { get; }

    public TextButton Ok { get; }

    public Text Message { get; }

    /// <summary>The message as the menus open it (<c>LoadGameState::error</c>): the <c>errorMessages</c> category's geoscape colours, or its battlescape ones in a battle.</summary>
    public static ErrorMessageState ForMenu(ScreenContext context, string message, IndexedPalette palette, OptionsOrigin origin = OptionsOrigin.Menu)
    {
        ArgumentNullException.ThrowIfNull(context);
        var rule = context.Content.GetInterface("errorMessages");
        return origin == OptionsOrigin.Battlescape
            ? new ErrorMessageState(context, message, palette, rule.GetElement("battlescapeColor").Color ?? int.MaxValue, "TAC00.SCR",
                rule.GetElement("battlescapePalette").Color ?? int.MaxValue)
            : new ErrorMessageState(context, message, palette, rule.GetElement("geoscapeColor").Color ?? int.MaxValue, "BACK01.SCR",
                rule.GetElement("geoscapePalette").Color ?? int.MaxValue);
    }

    /// <summary>The message of a button whose screen a later slice or branch ports, over <paramref name="opener"/>.</summary>
    internal static ErrorMessageState ForUnsupported(ScreenState opener, string code, OptionsOrigin origin = OptionsOrigin.Menu)
    {
        ArgumentNullException.ThrowIfNull(opener);
        return ForMenu(opener.Context, PortStrings.Get(key => opener.Tr(key).Text, "PORT_MENU_UNSUPPORTED", code), opener.Palette, origin);
    }
}
