using System.Globalization;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>MedikitState</c>: a medikit that is used on a unit, with the unit's body, the part of it that is chosen with its wounds, and the three actions with what is left of each. A use that the rules refuse closes it, as
/// does one after which the medikit cannot go on; the end button, the right button and <c>keyCancel</c> close it too. An empty medikit stays open.
/// </summary>
/// <remarks>It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first.</remarks>
public sealed class MedikitState : ScreenState
{
    private const string Category = "medikit", NoUsesLeft = "STR_NO_USES_LEFT";

    private readonly BattleUiContext _battle;
    private readonly int _unitId, _itemId;

    /// <summary>The battle's revision that is shown.</summary>
    private long? _revision;

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="unitId">Who uses the medikit.</param>
    /// <param name="itemId">The medikit.</param>
    /// <param name="view">What the host tells of it and of the unit that it is used on.</param>
    public MedikitState(BattleUiContext battle, int depth, int unitId, int itemId, BattleMedikitView view)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        (_battle, _unitId, _itemId, View) = (battle, unitId, itemId, view ?? throw new ArgumentNullException(nameof(view)));
        _revision = battle.Queries.QueryBattleRevision();
        var content = battle.Content ?? throw new InvalidOperationException("The medikit needs the content it is drawn with.");
        var look = content.Look.Medikit(view.ItemType);

        SetPaletteByDepth(depth);
        Background = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        if (Context.DY > 50)
        {
            ToggleScreen();
            Background.DrawRect(67, 44, 190, 100, 255);
        }
        PartText = new Text(62, 9, 82, 120);
        WoundText = new Text(14, 9, 145, 120);
        Body = new MedikitView(content.Sprites, Context.Content, 52, 58, 95, 60) { PartShown = ShowPart };
        EndButton = new InteractiveSurface(20, 20, 220, 140);
        Add(Background);
        Add(Body, "body", Category, Background);
        Add(EndButton, "buttonEnd", Category, Background);
        PainKillerTitle = Title(37, look.PainKiller, "textPK");
        StimulantTitle = Title(73, look.Stimulant, "textStim");
        HealTitle = Title(109, look.Heal, "textHeal");
        HealButton = Button(120, "buttonHeal");
        StimulantButton = Button(84, "buttonStim");
        PainKillerButton = Button(48, "buttonPK");
        PainKillerText = Number(52, "numPK");
        StimulantText = Number(88, "numStim");
        HealText = Number(124, "numHeal");
        Add(PartText, "textPart", Category, Background);
        Add(WoundText, "numWounds", Category, Background);
        CenterAllSurfaces();

        Background.Buffer!.BlitShaded((look.Background.Length == 0 ? null : content.Sprites.FindPanel(look.Background)) ?? content.Sprites.Panel("MEDIBORD.PCK"), 0, 0, 0);
        PartText.SetHighContrast(true);
        WoundText.SetHighContrast(true);
        EndButton.OnMouseClick(_ => Close());
        EndButton.OnKeyboardPress(_ => Close(), Context.Keys["keyCancel"]);
        Hook(HealButton, Heal, '3');
        Hook(StimulantButton, Stimulate, '2');
        Hook(PainKillerButton, KillPain, '1');
        Body.SelectWounded(view.Wounds);
        Show(view);

        Text Title(int y, string text, string id)
        {
            var title = new Text(133, 9, 156, y);
            title.SetHighContrast(true);
            title.SetAlign(TextHorizontalAlign.Center);
            Add(title, id, Category, Background);
            title.SetText(Tr(text).Text);
            return title;
        }

        InteractiveSurface Button(int y, string id)
        {
            var button = new InteractiveSurface(30, 20, 190, y);
            Add(button, id, Category, Background);
            return button;
        }

        Text Number(int y, string id)
        {
            var number = new Text(33, 17, 220, y);
            number.SetColor(16);
            number.SetHighContrast(true);
            number.SetAlign(TextHorizontalAlign.Center);
            Add(number, id, Category, Background);
            number.SetBig();
            return number;
        }

        static void Hook(InteractiveSurface button, Action use, int key)
        {
            button.OnMouseClick(_ => use());
            button.OnKeyboardPress(_ => use(), key);
        }
    }

    public Surface Background { get; }
    public MedikitView Body { get; }

    /// <summary>The body part that is chosen, and its wounds.</summary>
    public Text PartText { get; }
    public Text WoundText { get; }
    public InteractiveSurface EndButton { get; }
    public Text PainKillerTitle { get; }
    public Text StimulantTitle { get; }
    public Text HealTitle { get; }
    public InteractiveSurface PainKillerButton { get; }
    public InteractiveSurface StimulantButton { get; }
    public InteractiveSurface HealButton { get; }

    /// <summary>What is left of each.</summary>
    public Text PainKillerText { get; }
    public Text StimulantText { get; }
    public Text HealText { get; }

    /// <summary>What is shown: the last answer of the host.</summary>
    public BattleMedikitView View { get; private set; }

    internal bool IsClosed { get; private set; }

    /// <summary>The refused use that closed the screen, if one did: the battlescape says why.</summary>
    internal CampaignActionBlocked? ClosedWith { get; private set; }

    /// <summary>Another player's action may have changed what is shown, or ended it.</summary>
    public override void Think()
    {
        base.Think();
        if (IsClosed || _battle.Queries.Busy || _battle.Queries.QueryBattleRevision() is var revision && revision == _revision) return;
        _revision = revision;
        if (_battle.Queries.QueryMedikit(_unitId, _itemId) is { } view) Show(view);
        // A medikit that is used up is gone at the host before the reference removes it, which is when this closes.
        else if (View is not { HealUses: 0, StimulantUses: 0, PainKillerUses: 0 }) Close();
    }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton }) Close();
    }

    /// <summary>MedikitState::onHealClick, onStimulantClick and onPainKillerClick.</summary>
    private void Heal()
    {
        if (Use(new(_unitId, _itemId, BattleMedikitAction.Heal, Body.Part), View.HealUses)) Body.SelectWounded(View.Wounds);
    }

    private void Stimulate() => Use(new(_unitId, _itemId, BattleMedikitAction.Stimulant), View.StimulantUses);

    private void KillPain() => Use(new(_unitId, _itemId, BattleMedikitAction.PainKiller), View.PainKillerUses);

    /// <returns>Whether the medikit was used.</returns>
    private bool Use(UseMedikit command, int left)
    {
        // While the host runs another player's command it takes none.
        if (IsClosed || left == 0 || _battle.Queries.Busy) return false;
        var events = _battle.Commands.Execute(command).Events;
        if (events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            // Another player has just used the last one: the screen stays, as for a press with none left.
            if (blocked.TextKey == NoUsesLeft) return false;
            ClosedWith = blocked;
            Close();
            return false;
        }
        var used = events.OfType<MedikitUsed>().LastOrDefault();
        // TileEngine::medikitUse; the battlescape hears of it when the screen is gone.
        if (used?.Sound is { } sound) _battle.PlaySound?.Invoke(new BattleSoundCue(sound.Index, Map.MiddleAngle));
        _revision = _battle.Queries.QueryBattleRevision();
        if (used?.Screen is { } view) Show(view);
        if (used is { CanContinue: false }) Close();
        return true;
    }

    /// <summary>MedikitState::update.</summary>
    private void Show(BattleMedikitView view)
    {
        View = view;
        PainKillerText.SetText(view.PainKillerUses.ToString(CultureInfo.InvariantCulture));
        StimulantText.SetText(view.StimulantUses.ToString(CultureInfo.InvariantCulture));
        HealText.SetText(view.HealUses.ToString(CultureInfo.InvariantCulture));
        Body.Show(view.Wounds);
    }

    private void ShowPart(string part, int wounds)
    {
        PartText.SetText(Tr(part).Text);
        WoundText.SetText(wounds.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>MedikitState::onEndClick; the host has already removed a medikit that is used up.</summary>
    private void Close()
    {
        if (IsClosed) return;
        IsClosed = true;
        PopState();
        _battle.Screens.CloseInfoScreen();
    }
}
