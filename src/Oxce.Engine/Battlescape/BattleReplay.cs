using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// One beat of a replayed action: the unit it concerns, where a unit that moved now stands (a step or a fall; null for the others) and the line
/// the screen shows. A command resolves fully in the rules (ADR 0037); the replay is presentation that plays its events back one after another.
/// </summary>
public readonly record struct BattleReplayFrame(int UnitId, BattlePosition? Position, string Text, BattlePosition? Marker = null)
{
    /// <summary>The camera centres on the unit when the frame plays (<c>handlePanickingUnit</c>'s <c>centerOnPosition</c>).</summary>
    public bool Center { get; init; }
}

/// <summary>
/// Turns the events of a command into the frames the battlescape replays: the walk's steps and the shots, hits, blasts, deaths and reactions of an attack (a unit that
/// is not on turn fires in a reaction; its shot shows the same way). <see cref="BattleReplayFrame.Marker"/> is the tile a shot ended in or a blast centred on.
/// </summary>
public static class BattleReplay
{
    /// <summary>The frames of the events, in order; events that are not part of a movement are skipped.</summary>
    public static IReadOnlyList<BattleReplayFrame> From(IReadOnlyList<ICampaignEvent> events, Func<string, string>? localize = null)
    {
        ArgumentNullException.ThrowIfNull(events);
        localize ??= static key => key;
        var frames = new List<BattleReplayFrame>();
        foreach (var raised in events)
            switch (raised)
            {
                case UnitKneeled kneeled:
                    frames.Add(new(kneeled.UnitId, null, $"{(kneeled.Kneeling ? "Kneels" : "Stands up")} ({kneeled.TimeUnitsSpent} TU)"));
                    break;
                case UnitTurned turned:
                    var door = turned.Door == BattleDoorResult.None ? "" : $", door {turned.Door} ({turned.DoorsOpened} opened, {turned.TimeUnitsSpent} TU)";
                    frames.Add(new(turned.UnitId, null, turned.Stop == BattleTurnStop.NoTurn
                        ? $"Faces {turned.Direction}{door}"
                        : $"Turns to {turned.Direction}: {turned.Stop} ({turned.Eighths} eighths, {turned.TimeUnitsSpent} TU)"));
                    break;
                case UnitWalkTurned walkTurned:
                    frames.Add(new(walkTurned.UnitId, null, $"Turns to {walkTurned.Direction}"));
                    break;
                case UnitWalkOpenedDoor opened:
                    frames.Add(new(opened.UnitId, null, $"Door {opened.Door} ({opened.DoorsOpened} opened, {opened.TimeUnitsSpent} TU)"));
                    break;
                case UnitStepped step:
                    frames.Add(new(step.UnitId, step.To, $"Step {step.Direction} ({step.TimeUnitsSpent} TU, {step.EnergySpent} En)"));
                    break;
                case UnitFell fell:
                    frames.Add(new(fell.UnitId, fell.To, "Falls"));
                    break;
                case UnitsSpotted spotted:
                    frames.Add(new(spotted.UnitId, null, $"Spots {spotted.Spotted.Count} unit(s)"));
                    break;
                case UnitFired fired:
                    frames.Add(new(fired.UnitId, null, $"Unit {fired.UnitId} fires {fired.Kind} ({Impact(fired.Impact)})", fired.Trajectory.Count == 0 ? null : TileOf(fired.Trajectory[^1])));
                    break;
                case UnitAttackStopped stopped:
                    frames.Add(new(stopped.UnitId, null, stopped.Reason.Length == 0 ? $"{stopped.Kind} stops" : $"{stopped.Kind} stops: {stopped.Reason}"));
                    break;
                case UnitCloseQuartersFailed close:
                    frames.Add(new(close.UnitId, null, $"Close quarters: unit {close.DefenderId} strikes first", close.Target));
                    break;
                case UnitMeleeAttacked melee:
                    frames.Add(new(melee.UnitId, null, $"Unit {melee.UnitId} strikes {(melee.Hit ? "and hits" : "and misses")}", TileOf(melee.Voxel)));
                    break;
                case BattleExploded blast:
                    frames.Add(new(-1, null, $"{(blast.Terrain ? "Terrain explosion" : "Explosion")} power {blast.Power} radius {blast.Radius}", TileOf(blast.Center)));
                    break;
                case UnitHit hit:
                    frames.Add(new(hit.UnitId, null, $"Unit {hit.UnitId} takes {hit.HealthLost} damage ({hit.Health} left)"));
                    break;
                case UnitDied died:
                    frames.Add(new(died.UnitId, null, $"Unit {died.UnitId} dies"));
                    break;
                case UnitKnockedOut knockedOut:
                    frames.Add(new(knockedOut.UnitId, null, $"Unit {knockedOut.UnitId} is knocked out"));
                    break;
                case UnitConverted converted:
                    frames.Add(new(converted.UnitId, null, $"Unit {converted.UnitId} turns into unit {converted.NewUnitId}"));
                    break;
                case UnitIgnited ignited:
                    frames.Add(new(ignited.UnitId, null, $"Unit {ignited.UnitId} burns"));
                    break;
                case ItemPrimed primed:
                    frames.Add(new(primed.UnitId, null, $"Primed: {primed.Turns} turns"));
                    break;
                case ItemUnprimed unprimed:
                    frames.Add(new(unprimed.UnitId, null, "Unprimed"));
                    break;
                case UnitPsiAttacked psi:
                    frames.Add(new(psi.UnitId, null, $"Unit {psi.UnitId} uses {psi.Kind} on unit {psi.TargetUnitId}: {(psi.Success ? "it works" : "it fails")}"));
                    break;
                case UnitMindControlled controlled:
                    frames.Add(new(controlled.UnitId, null, $"Unit {controlled.UnitId} is under the control of unit {controlled.ControllerUnitId}"));
                    break;
                case UnitPanicked panicked:
                    frames.Add(new(panicked.UnitId, null, PanicText(panicked, localize)) { Center = true });
                    break;
                case UnitWalkEnded ended:
                    frames.Add(new(ended.UnitId, null, $"Walk ends: {ended.Stop} after {ended.Steps} steps ({ended.TimeUnitsSpent} TU, {ended.EnergySpent} En)"));
                    break;
            }
        return frames;
    }

    /// <summary>
    /// The infobox of <c>handlePanickingUnit</c>: the gendered "has panicked" or "has gone berserk" string with the unit's name at its <c>{0}</c>. An alien is named by its localized
    /// type; a soldier's name is the campaign's and the battle's view has none (Phase 8's unit info screens bring it), so the line names it by its unit ID.
    /// </summary>
    private static string PanicText(UnitPanicked panicked, Func<string, string> localize)
    {
        var key = $"{(panicked.Berserk ? "STR_HAS_GONE_BERSERK" : "STR_HAS_PANICKED")}_{(panicked.Gender == 1 ? "FEMALE" : "MALE")}";
        var name = panicked.UnitType.Length != 0 ? localize(panicked.UnitType) : $"Unit {panicked.UnitId}";
        var template = localize(key);
        var text = template.Contains("{0}", StringComparison.Ordinal) ? template.Replace("{0}", name, StringComparison.Ordinal) : $"{name} {template}";
        return text.Replace("{NEWLINE}", " ", StringComparison.Ordinal);
    }

    private static BattlePosition TileOf(BattlePosition voxel) => new(voxel.X / 16, voxel.Y / 16, voxel.Z / 24);

    private static string Impact(int voxelType) => voxelType switch
    {
        0 => "floor",
        1 or 2 => "wall",
        3 => "object",
        4 => "unit",
        5 => "out of the map",
        _ => "nothing",
    };
}
