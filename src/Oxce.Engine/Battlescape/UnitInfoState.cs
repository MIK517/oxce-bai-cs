using System.Globalization;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>UnitInfoState</c>: a unit's values, statistics and armor as numbers and bars, one of the player's own from the battlescape or the inventory with the previous and next unit, or the one under a mind
/// probe. A click below the name, the right button, <c>keyCancel</c> and <c>keyBattleStats</c> close it.
/// </summary>
/// <remarks>It is laid out in the base resolution of when it is made: whoever makes it calls <see cref="BattleScreens.OpenInfoScreen"/> first, but for the inventory, which has done so for itself.</remarks>
public sealed class UnitInfoState : ScreenState
{
    private const string Category = "stats";
    private const byte FirstThumbButton = 6, SecondThumbButton = 7;
    private const int RowHeight = 9, FirstRow = 38, FirstRowWithMana = 30;

    /// <summary>From this maximum on the health's bar leaves the screen, so its number is shown.</summary>
    private const int LongHealth = 147;

    private readonly BattleUiContext _battle;
    private readonly Func<bool, int?>? _next;
    private readonly bool _overInventory;
    private BattleUnitStatsView _stats;

    /// <summary>The battle's revision that is shown.</summary>
    private long? _revision;
    private bool _closed;

    /// <summary>The page of a unit under a mind probe, as it was then.</summary>
    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="probed">The page.</param>
    public UnitInfoState(BattleUiContext battle, BattleUnitStatsView probed)
        : this(battle, probed, null, overInventory: false)
    {
    }

    /// <param name="battle">What the battle's screens share.</param>
    /// <param name="stats">The page of the unit that is selected.</param>
    /// <param name="next">Selects the next unit, or the previous one for true, and answers which is selected then, or null when the host refused it, as while it runs another command; there is none under a mind probe, which has no other unit.</param>
    /// <param name="overInventory">The inventory is below, which keeps its base resolution.</param>
    public UnitInfoState(BattleUiContext battle, BattleUnitStatsView stats, Func<bool, int?>? next, bool overInventory)
        : base((battle ?? throw new ArgumentNullException(nameof(battle))).Layer)
    {
        (_battle, _stats, _next, _overInventory) = (battle, stats ?? throw new ArgumentNullException(nameof(stats)), next, overInventory);
        _revision = battle.Queries.QueryBattleRevision();
        var sprites = (battle.Content ?? throw new InvalidOperationException("The unit's page needs the content it is drawn with.")).Sprites;
        var look = Context.Content.GetInterface(Category);
        var (text, maximum) = (look.GetElement("text"), look.GetElement("numMaxHealth"));
        var (textColor, numberColor) = (unchecked((byte)(text.Color ?? int.MaxValue)), unchecked((byte)(text.Color2 ?? int.MaxValue)));
        MaxHealthFlags = maximum.Custom;

        SetStandardPalette("PAL_BATTLESCAPE");
        Background = new Surface(ScreenContext.OriginalWidth, ScreenContext.OriginalHeight);
        Add(Background);
        Exit = new InteractiveSurface(ScreenContext.OriginalWidth, 180, 0, 20);
        Add(Exit);
        UnitName = new Text(288, 17, 16, 4);
        Add(UnitName, "textName", Category);
        var y = stats.HasMana ? FirstRowWithMana : FirstRow;
        TimeUnits = Row("STR_TIME_UNITS", "barTUs");
        Energy = Row("STR_ENERGY", "barEnergy");
        MaxHealth = new Text(40, 9, maximum.X ?? ScreenContext.OriginalWidth, y);
        Health = Row("STR_HEALTH", "barHealth");
        Add(MaxHealth, "numMaxHealth", Category);
        FatalWounds = Row("STR_FATAL_WOUNDS", "barWounds");
        Bravery = Row("STR_BRAVERY", "barBravery");
        Morale = Row("STR_MORALE", "barMorale");
        Reactions = Row("STR_REACTIONS", "barReactions");
        Firing = Row("STR_FIRING_ACCURACY", "barFiring");
        Throwing = Row("STR_THROWING_ACCURACY", "barThrowing");
        Melee = Row("STR_MELEE_ACCURACY", "barMelee");
        Strength = Row("STR_STRENGTH", "barStrength");
        Mana = stats.HasMana ? Row("STR_MANA", "barMana") : null;
        PsiStrength = Row("STR_PSIONIC_STRENGTH", "barPsiStrength");
        PsiSkill = Row("STR_PSIONIC_SKILL", "barPsiSkill");
        Armor =
        [
            Row("STR_FRONT_ARMOR_UC", "barFrontArmor"), Row("STR_LEFT_ARMOR_UC", "barLeftArmor"), Row("STR_RIGHT_ARMOR_UC", "barRightArmor"), Row("STR_REAR_ARMOR_UC", "barRearArmor"),
            Row("STR_UNDER_ARMOR_UC", "barUnderArmor"),
        ];
        if (next is not null)
        {
            Add(PreviousButton = new TextButton(14, 18, 2, 2), "button", Category);
            Add(NextButton = new TextButton(14, 18, 304, 2), "button", Category);
            Hook(PreviousButton, "<<", backwards: true, "keyBattlePrevUnit");
            Hook(NextButton, ">>", backwards: false, "keyBattleNextUnit");
        }
        CenterAllSurfaces();

        Background.Buffer!.BlitShaded(sprites.Panel("UNIBORD.PCK"), 0, 0, 0);
        Exit.OnMouseClick(_ => Close());
        foreach (var key in new[] { "keyCancel", "keyBattleStats" }) Exit.OnKeyboardPress(_ => Close(), Context.Keys[key]);
        UnitName.SetAlign(TextHorizontalAlign.Center);
        UnitName.SetBig();
        UnitName.SetHighContrast(true);
        MaxHealth.SetHighContrast(true);
        MaxHealth.SetAlign(TextHorizontalAlign.Right);

        UnitInfoRow Row(string label, string bar)
        {
            var row = new UnitInfoRow(new Text(140, 9, 8, y), new Text(18, 9, 150, y), new Bar(150, 5, 170, y + 1));
            y += RowHeight;
            Add(row.Label);
            Add(row.Number);
            Add(row.Bar, bar, Category);
            row.Label.SetColor(textColor);
            row.Label.SetHighContrast(true);
            row.Label.SetText(Tr(label).Text);
            row.Number.SetColor(numberColor);
            row.Number.SetHighContrast(true);
            row.Bar.SetScale(1.0);
            return row;
        }

        void Hook(TextButton button, string label, bool backwards, string key)
        {
            button.SetText(label);
            button.OnMouseClick(_ => ShowNext(backwards));
            button.OnKeyboardPress(_ => ShowNext(backwards), Context.Keys[key]);
        }
    }

    /// <summary><c>numMaxHealth</c>'s <c>custom</c>: 1 shows the maximum also of a unit in full health, 2 with a slash before it.</summary>
    private int MaxHealthFlags { get; }

    public Surface Background { get; }

    /// <summary>All below the name.</summary>
    public InteractiveSurface Exit { get; }
    public Text UnitName { get; }
    public UnitInfoRow TimeUnits { get; }
    public UnitInfoRow Energy { get; }
    public UnitInfoRow Health { get; }
    public Text MaxHealth { get; }
    public UnitInfoRow FatalWounds { get; }
    public UnitInfoRow Bravery { get; }
    public UnitInfoRow Morale { get; }
    public UnitInfoRow Reactions { get; }
    public UnitInfoRow Firing { get; }
    public UnitInfoRow Throwing { get; }
    public UnitInfoRow Melee { get; }
    public UnitInfoRow Strength { get; }

    /// <summary>Null in a mod without mana.</summary>
    public UnitInfoRow? Mana { get; }
    public UnitInfoRow PsiStrength { get; }
    public UnitInfoRow PsiSkill { get; }

    /// <summary>The front, left, right, rear and under armor.</summary>
    public IReadOnlyList<UnitInfoRow> Armor { get; }

    /// <summary>Null under a mind probe, as <see cref="NextButton"/>.</summary>
    public TextButton? PreviousButton { get; }
    public TextButton? NextButton { get; }

    /// <summary>UnitInfoState::init, also for another unit.</summary>
    public override void Init()
    {
        base.Init();
        Show();
    }

    /// <summary>Another player's action may have changed what is shown of an own unit, or taken the unit out.</summary>
    public override void Think()
    {
        base.Think();
        if (_closed || _next is null || _battle.Queries.Busy || _battle.Queries.QueryBattleRevision() is var revision && revision == _revision) return;
        _revision = revision;
        Take(_stats.UnitId);
    }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        if (_closed || action.Kind != InterfaceActionKind.MouseButtonDown) return;
        if (action.Button == InteractiveSurface.RightButton) Close();
        else if (Context.Ui.ThumbButtons && action.Button is FirstThumbButton or SecondThumbButton) ShowNext(backwards: action.Button == SecondThumbButton);
    }

    /// <summary>UnitInfoState::btnPrevClick and btnNextClick.</summary>
    private void ShowNext(bool backwards)
    {
        // selectNextPlayerUnit does nothing without allowButtons: the page stays.
        if (_closed || _next?.Invoke(backwards) is not { } unit) return;
        _revision = _battle.Queries.QueryBattleRevision();
        Take(unit);
    }

    private void Take(int unit)
    {
        if (_battle.Queries.QueryUnitStats(unit) is { } stats)
        {
            _stats = stats;
            Init();
        }
        else Close();
    }

    private void Close()
    {
        if (_closed) return;
        _closed = true;
        PopState();
        if (!_overInventory) _battle.Screens.CloseInfoScreen();
    }

    private void Show()
    {
        var name = _stats.Name.NameId.Length != 0 ? Tr(_stats.Name.NameId).Text : _stats.Name.Name;
        // "Aliens have their rank in their name, soldiers don't."
        UnitName.SetText(_stats.Rank.Length != 0 ? $"{Tr(_stats.Rank).Text} {name}" : name);
        TimeUnits.Show(_stats.TimeUnits, _stats.MaxTimeUnits);
        Energy.Show(_stats.Energy, _stats.MaxEnergy);
        Health.Show(_stats.Health, _stats.MaxHealth);
        Health.Bar.SetValue2(_stats.Stun);
        MaxHealth.SetText(_stats.MaxHealth >= LongHealth && ((MaxHealthFlags & 1) != 0 || _stats.Health != _stats.MaxHealth)
            ? ((MaxHealthFlags & 2) != 0 ? "/" : "") + _stats.MaxHealth.ToString(CultureInfo.InvariantCulture) : "");
        ShowWhole(FatalWounds, _stats.FatalWounds);
        ShowWhole(Bravery, _stats.Bravery);
        Morale.Show(_stats.Morale, 100);
        ShowWhole(Reactions, _stats.Reactions);
        // The accuracy falls with the health, to three quarters.
        var percent = 75 + 25 * _stats.Health / Math.Max(1, _stats.MaxHealth);
        foreach (var (row, accuracy) in new[] { (Firing, _stats.Firing), (Throwing, _stats.Throwing), (Melee, _stats.Melee) }) row.Show(accuracy * percent / 100, accuracy);
        ShowWhole(Strength, _stats.Strength);
        if (_stats.ShowsMana) Mana?.Show(_stats.Mana, _stats.MaxMana);
        Mana?.SetVisible(_stats.ShowsMana);
        if (_stats.ShowsPsiStrength) ShowWhole(PsiStrength, _stats.PsiStrength);
        PsiStrength.SetVisible(_stats.ShowsPsiStrength);
        if (_stats.ShowsPsiSkill) ShowWhole(PsiSkill, _stats.PsiSkill);
        PsiSkill.SetVisible(_stats.ShowsPsiSkill);
        for (var side = 0; side < Armor.Count; side++) Armor[side].Show(_stats.Armor[side], _stats.MaxArmor[side]);

        static void ShowWhole(UnitInfoRow row, int value) => row.Show(value, value);
    }
}

/// <summary>A line of <see cref="UnitInfoState"/>.</summary>
public sealed record UnitInfoRow(Text Label, Text Number, Bar Bar)
{
    internal void Show(int value, int maximum)
    {
        Number.SetText(value.ToString(CultureInfo.InvariantCulture));
        Bar.SetMax(maximum);
        Bar.SetValue(value);
    }

    internal void SetVisible(bool visible)
    {
        Label.SetVisible(visible);
        Number.SetVisible(visible);
        Bar.SetVisible(visible);
    }
}
