using Oxce.Core.Text;
using Oxce.Engine.Widgets;
using Oxce.Rendering;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>LoadGameState</c>: "loading" over the screen that opened it, in that screen's palette, for the ten passes that show it; then
/// the application loads the save, after the step of X-COM's AI that the host may be at: the campaign's end would wait for it with the window frozen. After a failure the message is shown and the campaign that was open goes on.
/// </summary>
public sealed class LoadGameState : ScreenState
{
    private const int PassesBeforeLoad = 10;

    private readonly IGameApplication _application;
    private readonly OptionsOrigin _origin;
    private readonly string? _fileName;
    private int _passes;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application.</param>
    /// <param name="origin">The section of the game that opened it.</param>
    /// <param name="fileName">The save (<see cref="SaveEntry.FileName"/>, or <see cref="ISaveCatalogue.QuickSave"/> for the quick load); null for the file of <c>-load</c>.</param>
    /// <param name="palette">The palette of the state that opened it.</param>
    public LoadGameState(ScreenContext context, IGameApplication application, OptionsOrigin origin, string? fileName, IndexedPalette palette)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        ArgumentNullException.ThrowIfNull(palette);
        (_origin, _fileName) = (origin, fileName);
        ToggleScreen();

        Status = new Text(320, 17, 0, 92);

        SetStatePalette(palette);

        // The battle's ambient sound, which stops here, is the audio branch's (Phase 8 branch 5).
        Add(Status, "textLoad", origin == OptionsOrigin.Battlescape ? "battlescape" : "geoscape");
        if (origin == OptionsOrigin.Battlescape) Status.SetHighContrast(true);

        CenterAllSurfaces();

        Status.SetBig();
        Status.SetAlign(TextHorizontalAlign.Center);
        Status.SetText(Tr("STR_LOADING_GAME").Text);
    }

    public Text Status { get; }

    /// <summary>A quick load without a quick save does nothing.</summary>
    public override void Init()
    {
        base.Init();
        if (_fileName is not null && _fileName == _application.Saves.QuickSave && !_application.Saves.Exists(_fileName)) PopState();
    }

    public override void Think()
    {
        base.Think();
        if (_passes < PassesBeforeLoad)
        {
            _passes++;
            return;
        }
        if (_application.SaveWaits) return;

        PopState();
        if (_application.LoadCampaign(_fileName) is { } failure)
        {
            Context.Screens!.Push(failure.Unsupported
                ? ErrorMessageState.ForUnsupported(this, failure.Message, _origin)
                : ErrorMessageState.ForMenu(Context, Tr("STR_LOAD_UNSUCCESSFUL").Text + (char)UnicodeText.SmallLine + failure.Message, Palette, _origin));
        }
        else
        {
            Context.DiscardInput?.Invoke();
        }

        Context.FlashWindow?.Invoke();
    }
}
