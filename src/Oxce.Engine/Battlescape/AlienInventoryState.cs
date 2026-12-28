using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>AlienInventoryState</c>: a unit that the side sees, of any side, with its paperdoll, what it holds in its hands, and its wounds and fire where the mod has pictures for them. A left or right click and
/// <c>keyCancel</c> close it.
/// </summary>
/// <remarks>
/// It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first. The numbers of the weapons in the hands and the key that shows them are the
/// debug mode's (Phase 8 branch 11).
/// </remarks>
public sealed class AlienInventoryState : ScreenState
{
    private const string Category = "inventory";
    private const byte MiddleButton = 2;
    private static readonly string[] BodyParts = ["STR_HEAD", "STR_TORSO", "STR_RIGHT_ARM", "STR_LEFT_ARM", "STR_RIGHT_LEG", "STR_LEFT_LEG"];

    private readonly BattleUiContext _battle;
    private readonly BattleSprites _sprites;
    private readonly bool _disabled;

    /// <summary>The battle's revision that is shown.</summary>
    private long? _revision;
    private bool _closed;

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="model">The battle as the map shows it.</param>
    /// <param name="view">What the host tells of the unit.</param>
    public AlienInventoryState(BattleUiContext battle, BattlePresentationModel model, BattleAlienInventoryView view)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        ArgumentNullException.ThrowIfNull(view);
        _battle = battle;
        _revision = battle.Queries.QueryBattleRevision();
        var content = battle.Content ?? throw new InvalidOperationException("The unit's inventory needs the content it is drawn with.");
        _sprites = content.Sprites;
        _disabled = Context.Ui.DisablesAlienInventory;
        var offset = content.Look.AlienInventoryOffsetX;
        Background = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        Soldier = new Surface(ScreenContext.OriginalWidth - offset, ScreenContext.OriginalHeight, offset);
        UnitName = new Text(308, 17, 6, 6);
        FatalWounds = new Text(100, 48, 6, 32);
        ArmorButton = new BattlescapeButton(40, 70, 140, 65);
        Items = new AlienInventory(Context, content, model, ScreenContext.OriginalWidth, ScreenContext.OriginalHeight) { Dismissed = Close, Inspected = _ => ShowArticle() };

        SetStandardPalette("PAL_BATTLESCAPE");
        Add(Background);
        Add(Soldier);
        Add(UnitName, "textName", Category, Background);
        Add(FatalWounds, "textName", Category, Background);
        Add(ArmorButton, "buttonOK", Category, Background);
        Add(Items);
        CenterAllSurfaces();

        if ((view.Soldier is null ? null : _sprites.FindPanel("AlienInventory2")) is { } own) Background.Buffer!.BlitShaded(own, 0, 0, 0);
        else if (_sprites.FindPanel("AlienInventory") is { } picture) Background.Buffer!.BlitShaded(picture, 0, 0, 0);
        UnitName.SetBig();
        UnitName.SetHighContrast(true);
        UnitName.SetAlign(TextHorizontalAlign.Center);
        ArmorButton.OnKeyboardPress(_ => Close(), Context.Keys["keyCancel"]);
        if (_disabled)
        {
            UnitName.SetHeight(UnitName.Height * 9);
            UnitName.SetWordWrap(true);
            UnitName.SetText(Tr("STR_THIS_FEATURE_IS_DISABLED_5").Text);
            Soldier.SetVisible(false);
            Items.SetVisible(false);
            return;
        }
        FatalWounds.SetHighContrast(true);
        ArmorButton.OnMouseClick(_ => ShowArticle(), MiddleButton);
        Show(view);
    }

    public Surface Background { get; }

    /// <summary>The paperdoll with the marks of its wounds and fire.</summary>
    public Surface Soldier { get; }
    public Text UnitName { get; }

    /// <summary>The body parts with a fatal wound.</summary>
    public Text FatalWounds { get; }

    /// <summary>The paperdoll's place, without a picture of its own.</summary>
    public BattlescapeButton ArmorButton { get; }
    public AlienInventory Items { get; }

    /// <summary>Another player's action may have changed what is shown, taken the unit out or out of sight.</summary>
    public override void Think()
    {
        base.Think();
        if (_closed || _disabled || _battle.Queries.Busy || _battle.Queries.QueryBattleRevision() is var revision && revision == _revision) return;
        _revision = revision;
        if (Items.View is { } shown && _battle.Queries.QueryAlienInventory(shown.UnitId) is { } view) Show(view);
        else Close();
    }

    private void Show(BattleAlienInventoryView view)
    {
        UnitName.SetText(view.Name.NameId.Length != 0 ? Tr(view.Name.NameId).Text : view.Name.Name);
        var picture = Soldier.Buffer!;
        picture.Clear();
        if (view.Soldier is { } soldier)
        {
            foreach (var image in _sprites.SoldierImages(soldier.Armor, soldier)) picture.BlitShaded(image, 0, 0, 0);
        }
        else if (_sprites.UnitImage(view.ArmorId) is { } image)
        {
            picture.BlitShaded(image, 0, 0, 0);
        }
        Items.Show(view);

        var wounds = "";
        if (view.FatalWounds.Sum() > 0 && _sprites.FindPanel("BigWoundIndicator") is { } wounded)
        {
            picture.BlitShaded(wounded, 32, 32, 0);
            // The mod may turn the list off by the name's element.
            if (Context.Content.GetInterface(Category).TryGetElement("textName") is { Custom: 0 })
                wounds = string.Concat(BodyParts.Where((_, part) => part < view.FatalWounds.Count && view.FatalWounds[part] != 0).Select(part => Tr(part).Text + "\n"));
        }
        FatalWounds.SetText(wounds);
        if (view.Burns && _sprites.FindPanel("BigBurnIndicator") is { } burning) picture.BlitShaded(burning, 112, 32, 0);
    }

    /// <summary>Ufopaedia::openArticle for the armor or an item in a hand, which the Ufopaedia's branch brings.</summary>
    private void ShowArticle()
    {
        // The item and the armor below it both hear a click that is on both.
        if (!_closed && ReferenceEquals(_battle.Screens.Top, this)) _battle.Screens.Push(new InfoboxState(Context, BattleViewModel.UfopaediaCode));
    }

    private void Close()
    {
        if (_closed) return;
        _closed = true;
        PopState();
        _battle.Screens.CloseInfoScreen();
    }
}
