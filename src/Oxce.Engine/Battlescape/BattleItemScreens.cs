using System.Globalization;
using Oxce.Engine.Input;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// <c>MedikitState</c> (Phase 7 branch 6 S27): the screen a medikit's use line opens on the unit it chose. It shows the unit's bars, the wounds of each body part and the uses the medikit has
/// left, and sends <see cref="UseMedikit"/> for a body part's heal (keys 1 to 6 or the line), the stimulant (S) and the painkillers (P); what the rules answer (the refreshed
/// <see cref="BattleMedikitView"/>, or the reason a use was refused) is all it knows. It closes with Escape or when the rules say the screen cannot go on.
/// </summary>
public sealed class BattleMedikitScreen : BattleScreenBase
{
    /// <summary>The body parts in the order of <see cref="UseMedikit.BodyPart"/>.</summary>
    public static readonly IReadOnlyList<string> BodyPartNames = ["STR_HEAD", "STR_TORSO", "STR_RIGHT_ARM", "STR_LEFT_ARM", "STR_RIGHT_LEG", "STR_LEFT_LEG"];

    private const int LinesY = 120, LineHeight = 14, LinesX = 16;

    private readonly int _unitId, _itemId;

    public BattleMedikitScreen(BattleUiContext context, int unitId, int itemId, BattleMedikitView view) : base(context)
    {
        (_unitId, _itemId) = (unitId, itemId);
        View = view ?? throw new ArgumentNullException(nameof(view));
        Changed();
    }

    private const string NoUsesLeft = "STR_NO_USES_LEFT";

    /// <summary>The reason a use could not be paid and closed the screen ("" otherwise): the battlescape shows it when the screen is gone.</summary>
    public string ClosedWith { get; private set; } = "";

    /// <summary>What the screen shows now: the last answer of the rules.</summary>
    public BattleMedikitView View { get; private set; }

    /// <summary>The use at a row: 0 to 5 heal that body part, 6 is the stimulant and 7 the painkillers.</summary>
    public bool Use(int line)
    {
        Message = "";
        var command = line switch
        {
            >= 0 and < 6 => new UseMedikit(_unitId, _itemId, BattleMedikitAction.Heal, line),
            6 => new UseMedikit(_unitId, _itemId, BattleMedikitAction.Stimulant),
            7 => new UseMedikit(_unitId, _itemId, BattleMedikitAction.PainKiller),
            _ => null,
        };
        if (command is null) return false;
        var result = Context.Commands.Execute(command);
        if (result.Events.OfType<CampaignActionBlocked>().FirstOrDefault() is { } blocked)
        {
            // MedikitState: a use with none left returns silently and the screen stays; one that cannot be paid closes it, and the battlescape shows the shortfall (_action->result).
            if (blocked.TextKey != NoUsesLeft)
            {
                ClosedWith = blocked.TextKey ?? blocked.Code;
                ExitRequested = true;
            }
            return false;
        }
        if (result.Events.OfType<MedikitUsed>().LastOrDefault() is { } used)
        {
            // TileEngine::medikitUse; the battlescape hears of it when the screen is gone.
            if (used.Sound is { } sound) Context.PlaySound?.Invoke(new BattleSoundCue(sound.Index, Map.MiddleAngle));
            if (used.Screen is { } shown) View = shown;
            // MedikitState::onHealClick and the others close the screen when the use says it cannot go on (the target woke with no wounds left, the medikit is used up).
            if (!used.CanContinue) ExitRequested = true;
        }
        Context.Model.Refresh();
        return true;
    }

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind == GameInputEventKind.KeyPressed && !input.IsRepeat)
        {
            switch (input.KeyCode)
            {
                case KeyEscape: ExitRequested = true; return true;
                case >= '1' and <= '6': Use((int)(input.KeyCode - '1')); return true;
                case 's' or 'S': Use(6); return true;
                case 'p' or 'P': Use(7); return true;
            }
            return false;
        }
        // MedikitState::handle: a right click closes the screen.
        if (input.Kind == GameInputEventKind.PointerPressed && input.PointerButton == 3)
        {
            ExitRequested = true;
            return true;
        }
        if (input.Kind != GameInputEventKind.PointerPressed || input.PointerButton != 1 || input.X < LinesX || input.Y < LinesY) return false;
        var line = ((int)input.Y - LinesY) / LineHeight;
        if (line >= 8) return false;
        Use(line);
        return true;
    }

    protected override void Draw()
    {
        Text($"{Context.Localize("STR_MEDIKIT")}  {View.UnitType} #{View.TargetUnitId}", LinesX, 16, BattleUiContext.Color.Green);
        Text(Port("PORT_MEDIKIT_STATS", View.Health, View.MaxHealth, View.Stun, View.Morale, View.Energy, View.MaxEnergy), LinesX, 40);
        for (var part = 0; part < BodyPartNames.Count; part++)
        {
            var wounds = part < View.Wounds.Count ? View.Wounds[part] : 0;
            Text(Port("PORT_MEDIKIT_WOUNDS", part + 1, Context.Localize(BodyPartNames[part]), wounds), LinesX, LinesY + part * LineHeight, wounds > 0 ? BattleUiContext.Color.Orange : BattleUiContext.Color.White);
        }
        Text($"S {Context.Localize("STR_STIMULANT")}", LinesX, LinesY + 6 * LineHeight);
        Text($"P {Context.Localize("STR_PAINKILLER")}", LinesX, LinesY + 7 * LineHeight);
        Text(Port("PORT_MEDIKIT_USES", View.HealUses, View.StimulantUses, View.PainKillerUses), LinesX, 80);
        if (Message.Length != 0) Text(Message, LinesX, 300, BattleUiContext.Color.Orange);
    }
}

/// <summary>
/// <c>ScannerState</c> and <c>ScannerView</c>: the 19 by 19 tiles around the unit that used a motion scanner, with a blip for each unit that moved (its frame is a fifth of the unit's motion
/// points). The rules worked the blips out; this lays them out around the user's tile. Any key or click closes it.
/// </summary>
public sealed class BattleScannerScreen : BattleScreenBase
{
    private const int Cell = 16, Side = 19, Left = 16, Top = 40;

    public BattleScannerScreen(BattleUiContext context, ItemScanned scan) : base(context)
    {
        Scan = scan ?? throw new ArgumentNullException(nameof(scan));
        Origin = context.Model.Overview?.Units.FirstOrDefault(unit => unit.Id == scan.UnitId)?.Position;
        Changed();
    }

    public ItemScanned Scan { get; }

    /// <summary>The user's tile, the middle of the view; null when the overview does not list the user on the map.</summary>
    public BattlePosition? Origin { get; }

    /// <summary>The cell of a blip in the grid (0 to 18 each way), or null when it is outside the scanner's reach or the user's position is unknown.</summary>
    public (int Column, int Row)? CellOf(BattleScanBlip blip) =>
        Origin is { } origin && Math.Abs(blip.Position.X - origin.X) <= Side / 2 && Math.Abs(blip.Position.Y - origin.Y) <= Side / 2
            ? (blip.Position.X - origin.X + Side / 2, blip.Position.Y - origin.Y + Side / 2)
            : null;

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind != GameInputEventKind.PointerPressed && !(input.Kind == GameInputEventKind.KeyPressed && !input.IsRepeat)) return false;
        ExitRequested = true;
        return true;
    }

    protected override void Draw()
    {
        Text($"{Context.Localize("STR_USE_SCANNER")}  {Port("PORT_SCANNER_FACING", Scan.Direction)}", Left, 16, BattleUiContext.Color.Green);
        Frame.FillRectangle(Left, Top, Side * Cell, Side * Cell, BattleUiContext.Color.Frame);
        Frame.FillRectangle(Left + Side / 2 * Cell + 4, Top + Side / 2 * Cell + 4, Cell - 8, Cell - 8, BattleUiContext.Color.Selected);
        foreach (var blip in Scan.Blips)
            if (CellOf(blip) is var (column, row))
                Frame.FillRectangle(Left + column * Cell + 2, Top + row * Cell + 2, Cell - 4, Cell - 4, blip.Position.Z == (Origin?.Z ?? 0) ? BattleUiContext.Color.Hostile : BattleUiContext.Color.Fire);
        Text(Port("PORT_SCANNER_BLIPS", Scan.Blips.Count), Left + Side * Cell + 16, Top);
    }
}

/// <summary>
/// The page a mind probe shows (<c>UnitInfoState</c> in the reference): the unit's bars, fatal wounds, statistics and the armor on each side, as the rules left them in <see cref="MindProbed"/>.
/// Any key or click closes it.
/// </summary>
public sealed class BattleMindProbeScreen : BattleScreenBase
{
    public BattleMindProbeScreen(BattleUiContext context, BattleMindProbeView probe) : base(context)
    {
        Probe = probe ?? throw new ArgumentNullException(nameof(probe));
        Lines = BuildLines();
        Changed();
    }

    public BattleMindProbeView Probe { get; }

    /// <summary>The text of the page, top to bottom.</summary>
    public IReadOnlyList<string> Lines { get; }

    private string[] BuildLines()
    {
        static string N(int value) => value.ToString(CultureInfo.InvariantCulture);
        var probe = Probe;
        string[] armor = ["STR_FRONT_ARMOR", "STR_LEFT_ARMOR", "STR_RIGHT_ARMOR", "STR_REAR_ARMOR", "STR_UNDER_ARMOR"];
        var lines = new List<string>
        {
            $"{Context.Localize(probe.UnitType)} ({Context.FactionName(probe.Faction)}){(probe.SoldierId is { } soldier ? " " + Port("PORT_PROBE_SOLDIER", N(soldier)) : "")}",
            $"{Context.Localize("STR_TIME_UNITS")} {N(probe.TimeUnits)}/{N(probe.MaxTimeUnits)}   {Context.Localize("STR_ENERGY")} {N(probe.Energy)}/{N(probe.MaxEnergy)}",
            $"{Context.Localize("STR_HEALTH")} {N(probe.Health)}/{N(probe.MaxHealth)}   {Context.Localize("STR_STUN")} {N(probe.Stun)}   {Context.Localize("STR_MORALE")} {N(probe.Morale)}",
            $"{Context.Localize("STR_MANA")} {N(probe.Mana)}/{N(probe.MaxMana)}   {Context.Localize("STR_FATAL_WOUNDS")} {N(probe.FatalWounds)}",
            $"{Context.Localize("STR_FIRING_ACCURACY")} {N(probe.Firing)}   {Context.Localize("STR_THROWING_ACCURACY")} {N(probe.Throwing)}   {Context.Localize("STR_STRENGTH")} {N(probe.Strength)}",
            $"{Context.Localize("STR_REACTIONS")} {N(probe.Reactions)}   {Context.Localize("STR_MELEE_ACCURACY")} {N(probe.Melee)}   {Context.Localize("STR_BRAVERY")} {N(probe.Bravery)}",
            $"{Context.Localize("STR_PSIONIC_STRENGTH")} {N(probe.PsiStrength)}   {Context.Localize("STR_PSIONIC_SKILL")} {N(probe.PsiSkill)}",
        };
        for (var side = 0; side < armor.Length && side < probe.Armor.Count; side++) lines.Add($"{Context.Localize(armor[side])} {N(probe.Armor[side])}");
        return [.. lines];
    }

    protected override bool Handle(in GameInputEvent input)
    {
        if (input.Kind != GameInputEventKind.PointerPressed && !(input.Kind == GameInputEventKind.KeyPressed && !input.IsRepeat)) return false;
        ExitRequested = true;
        return true;
    }

    protected override void Draw()
    {
        for (var index = 0; index < Lines.Count; index++) Text(Lines[index], 16, 24 + index * 16, index == 0 ? BattleUiContext.Color.Green : BattleUiContext.Color.White);
    }
}
