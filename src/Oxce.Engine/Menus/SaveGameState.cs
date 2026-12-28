using Oxce.Core.Text;
using Oxce.Engine.Widgets;
using Oxce.Rendering;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>SaveGameState</c>: "saving" over the screen that opened it, in that screen's palette, for the ten passes that show it; then
/// the application writes the save, after the step of X-COM's AI that the host may be at. A failure is shown over the game, which goes on.
/// </summary>
public sealed class SaveGameState : ScreenState
{
    private const int PassesBeforeSave = 10;

    private readonly IGameApplication _application;
    private readonly OptionsOrigin _origin;
    private readonly SaveRequest _request;
    private int _passes;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="request">The save to write.</param>
    /// <param name="palette">The palette of the state that opened it.</param>
    public SaveGameState(ScreenContext context, IGameApplication application, OptionsOrigin origin, SaveRequest request, IndexedPalette palette)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _request = request ?? throw new ArgumentNullException(nameof(request));
        ArgumentNullException.ThrowIfNull(palette);
        _origin = origin;
        ToggleScreen();

        Status = new Text(320, 17, 0, 92);

        SetStatePalette(palette);

        Add(Status, "textLoad", origin == OptionsOrigin.Battlescape ? "battlescape" : "geoscape");
        if (origin == OptionsOrigin.Battlescape) Status.SetHighContrast(true);

        CenterAllSurfaces();

        Status.SetBig();
        Status.SetAlign(TextHorizontalAlign.Center);
        Status.SetText(Tr("STR_SAVING_GAME").Text);
    }

    public Text Status { get; }

    public override void Think()
    {
        base.Think();
        if (_passes < PassesBeforeSave)
        {
            _passes++;
            return;
        }
        if (_application.SaveWaits) return;

        PopState();
        if (_request.Kind == SaveKind.Named)
        {
            // The list of saves, and the pause below it, which an ironman campaign's first save does not have.
            PopState();
            if (!_application.Ironman) PopState();
        }

        if (_application.SaveCampaign(_request) is { } failure)
        {
            Context.Screens!.Push(ErrorMessageState.ForMenu(
                Context, Tr("STR_SAVE_UNSUCCESSFUL").Text + (char)UnicodeText.SmallLine + failure, Palette, _origin));
            return;
        }

        if (_request.Kind == SaveKind.IronmanEnd)
        {
            var display = Context.Display ?? throw new InvalidOperationException("Leaving a campaign needs the application's display.");
            display.UpdateGeoscapeScale(change: true);
            display.ResetDisplay();
            Context.Screens!.SetState(new MainMenuState(Context, _application));
            _application.CloseCampaign();
        }

        Context.DiscardInput?.Invoke();
    }
}
