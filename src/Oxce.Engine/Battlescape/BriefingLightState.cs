using Oxce.Core.Text;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns.World;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>BriefingLightState</c>: what is known of a mission before the flight there, and in its place, while the button for it is pressed, the armors that its starting condition forbids or allows. The window of the
/// target opens it (Phase 8 branch 7).
/// </summary>
public sealed class BriefingLightState : ScreenState
{
    private const string Category = "briefing";

    /// <param name="context">The screen context.</param>
    /// <param name="mission">What is told of the mission.</param>
    /// <param name="openArticle">Opens an armor's article in the Ufopaedia (Phase 8 branch 10).</param>
    public BriefingLightState(ScreenContext context, MissionInfoView mission, Action<string> openArticle)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(openArticle);
        Window = new Window(this, 320, 200);
        Ok = new TextButton(140, 18, 164, 164);
        ArmorsButton = new ToggleTextButton(140, 18, 16, 164);
        Title = new Text(300, 32, 16, 24);
        Description = new Text(288, 104, 16, 56);
        ArmorsText = new Text(288, 25, 16, 56);
        Armors = new TextList(288, 80, 8, 81);

        SetStandardPalette("PAL_GEOSCAPE", mission.Palette);
        SetWindowBackgroundImage(Window, mission.Background);

        Add(Window, "window", Category);
        Add(Ok, "button", Category);
        Add(ArmorsButton, "button", Category);
        Add(Title, "text", Category);
        Add(Description, "text", Category);
        Add(ArmorsText, "text", Category);
        Add(Armors, "text", Category);

        CenterAllSurfaces();

        Ok.SetText(Tr("STR_OK").Text);
        Ok.OnMouseClick(_ => PopState());
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyOk"]);
        Ok.OnKeyboardPress(_ => PopState(), Context.Keys["keyCancel"]);

        ArmorsButton.SetText(Tr("STR_WHAT_CAN_I_WEAR").Text);
        ArmorsButton.OnMouseClick(_ => ShowArmors(ArmorsButton.IsPressed));
        ArmorsButton.SetVisible(mission.Armors is not null);

        Title.SetBig();
        Title.SetText(Tr(mission.Title).Text);

        Description.SetWordWrap(true);
        Description.SetText(Tr(mission.Description).Text);

        ArmorsText.SetWordWrap(true);

        Armors.SetColumns(148, 132);
        Armors.Selectable = true;
        Armors.SetBackground(Window);
        Armors.Margin = 8;
        ShowArmors(false);

        if (mission.Armors is not { } named) return;
        ArmorsText.SetText(Tr(mission.ArmorsForbidden ? "STR_STARTING_CONDITION_ARMORS_FORBIDDEN" : "STR_STARTING_CONDITION_ARMORS_ALLOWED").Arg("").Text);
        // Down the left column and then down the right one.
        var cells = named.DefaultIfEmpty(new("STR_UNKNOWN", "")).Select(armor => (Name: Tr(armor.ArmorId).Text, armor.ArticleId)).OrderBy(static armor => armor.Name, NaturalOrder.Instance).ToList();
        if (cells.Count % 2 != 0) cells.Add(("", ""));
        var half = cells.Count / 2;
        for (var row = 0; row < half; row++) Armors.AddRow(cells[row].Name, cells[row + half].Name);
        Armors.OnMouseClick(action =>
        {
            var article = cells[Armors.SelectedRow + (action.AbsoluteXMouse < Ok.X ? 0 : half)].ArticleId;
            if (article.Length != 0) openArticle(article);
        }, MiddleMouseButton);
    }

    private const byte MiddleMouseButton = 2;

    public Window Window { get; }

    public TextButton Ok { get; }

    /// <summary>Shows the armors while it is pressed; only there when the starting condition names some.</summary>
    public ToggleTextButton ArmorsButton { get; }

    public Text Title { get; }

    public Text Description { get; }

    public Text ArmorsText { get; }

    public TextList Armors { get; }

    private void ShowArmors(bool shown)
    {
        ArmorsText.SetVisible(shown);
        Armors.SetVisible(shown);
        Description.SetVisible(!shown);
    }
}
