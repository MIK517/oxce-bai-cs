using Oxce.Engine.Widgets;

namespace Oxce.Engine.Geoscape;

/// <summary>
/// <c>SelectMusicTrackState</c>: the tracks of the globe or of the battles and the one that plays, whose row has the other colour. A click starts one, by <see cref="Audio.AudioService.PlayTrack"/> (ADR 0057).
/// </summary>
public sealed class SelectMusicTrackState : ScreenState
{
    private const string Category = "selectMusicTrack";

    /// <param name="context">The screen context.</param>
    /// <param name="battleDepth">The depth of the battle it is opened over (<c>SMT_BATTLESCAPE</c>), which picks the palette; null on the geoscape.</param>
    public SelectMusicTrackState(ScreenContext context, int? battleDepth = null)
        : base(context)
    {
        ToggleScreen();

        var x = battleDepth is null ? 20 : 52;
        Window = new Window(this, 216, 160, x, 20, WindowPopup.Both);
        Title = new Text(206, 17, x + 5, 32);
        Cancel = new TextButton(140, 16, x + 38, 156);
        List = new TextList(180, 96, x + 13, 52);

        SetInterface(Category, battleDepth: battleDepth);

        Add(Window, "window", Category);
        Add(Title, "text", Category);
        Add(Cancel, "button", Category);
        Add(List, "list", Category);

        CenterAllSurfaces();

        SetWindowBackground(Window, Category);

        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetText(Tr("STR_SELECT_MUSIC_TRACK").Text);

        Cancel.SetText(Tr("STR_CANCEL_UC").Text);
        Cancel.OnMouseClick(_ => PopState());
        Cancel.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        List.SetColumns(172);
        List.Selectable = true;
        List.SetBackground(Window);
        List.Margin = 8;
        List.SetAlign(TextHorizontalAlign.Center);
        List.OnMouseClick(_ =>
        {
            Context.Audio?.PlayTrack(Tracks![List.SelectedRow]);
            PopState();
        });

        var name = battleDepth is null ? "GMGEO" : "GMTAC";
        var current = Context.Audio?.CurrentTrack ?? "";
        Tracks = [.. (Context.Audio?.Tracks ?? []).Where(track => track == current || track.Contains(name, StringComparison.Ordinal))];
        foreach (var track in Tracks) List.AddRow(Tr(track).Text);
        var row = Tracks.ToList().IndexOf(current);
        if (row >= 0) List.SetRowColor(row, List.SecondaryColor);

        if (battleDepth is null) return;
        ApplyBattlescapeTheme(Category);
        if (row >= 0) List.SetRowColor(row, unchecked((byte)(Context.Content.GetInterface("battlescape").GetElement("optionLists").Color2 ?? int.MaxValue)));
    }

    public Window Window { get; }

    public Text Title { get; }

    public TextButton Cancel { get; }

    public TextList List { get; }

    /// <summary>The tracks of the rows.</summary>
    public IReadOnlyList<string> Tracks { get; }
}
