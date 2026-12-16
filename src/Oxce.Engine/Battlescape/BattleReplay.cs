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

    /// <summary>The frame's line is an infobox (<c>handlePanickingUnit</c>'s <c>InfoboxState</c>), which the battlescape opens on the layer and waits for.</summary>
    public bool Infobox { get; init; }

    /// <summary>The infobox's message with the language's line breaks (<c>{NEWLINE}</c>), which <see cref="Text"/> shows on one line; empty for a frame without an infobox.</summary>
    public string InfoboxText { get; init; } = "";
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
        string P(string key, params object?[] arguments) => PortStrings.Get(localize, key, arguments);
        foreach (var raised in events)
            switch (raised)
            {
                case UnitKneeled kneeled:
                    frames.Add(new(kneeled.UnitId, null, P(kneeled.Kneeling ? "PORT_REPLAY_KNEELS" : "PORT_REPLAY_STANDS_UP", kneeled.TimeUnitsSpent)));
                    break;
                case UnitTurned turned:
                    var door = turned.Door == BattleDoorResult.None ? "" : P("PORT_REPLAY_DOOR_SUFFIX", turned.Door, turned.DoorsOpened, turned.TimeUnitsSpent);
                    frames.Add(new(turned.UnitId, null, turned.Stop == BattleTurnStop.NoTurn
                        ? P("PORT_REPLAY_FACES", turned.Direction, door)
                        : P("PORT_REPLAY_TURNS_STOP", turned.Direction, turned.Stop, turned.Eighths, turned.TimeUnitsSpent)));
                    break;
                case UnitWalkTurned walkTurned:
                    frames.Add(new(walkTurned.UnitId, null, P("PORT_REPLAY_TURNS", walkTurned.Direction)));
                    break;
                case UnitWalkOpenedDoor opened:
                    frames.Add(new(opened.UnitId, null, P("PORT_REPLAY_DOOR", opened.Door, opened.DoorsOpened, opened.TimeUnitsSpent)));
                    break;
                case UnitStepped step:
                    frames.Add(new(step.UnitId, step.To, P("PORT_REPLAY_STEP", step.Direction, step.TimeUnitsSpent, step.EnergySpent)));
                    break;
                case UnitFell fell:
                    frames.Add(new(fell.UnitId, fell.To, P("PORT_REPLAY_FALLS")));
                    break;
                case UnitsSpotted spotted:
                    frames.Add(new(spotted.UnitId, null, P("PORT_REPLAY_SPOTS", spotted.Spotted.Count)));
                    break;
                case UnitFired fired:
                    frames.Add(new(fired.UnitId, null, P("PORT_REPLAY_FIRES", fired.UnitId, fired.Kind, P(Impact(fired.Impact))), fired.Trajectory.Count == 0 ? null : TileOf(fired.Trajectory[^1])));
                    break;
                case UnitAttackStopped stopped:
                    frames.Add(new(stopped.UnitId, null, stopped.Reason.Length == 0 ? P("PORT_REPLAY_STOPS", stopped.Kind) : P("PORT_REPLAY_STOPS_REASON", stopped.Kind, stopped.Reason)));
                    break;
                case UnitCloseQuartersFailed close:
                    frames.Add(new(close.UnitId, null, P("PORT_REPLAY_CLOSE_QUARTERS", close.DefenderId), close.Target));
                    break;
                case UnitMeleeAttacked melee:
                    frames.Add(new(melee.UnitId, null, P(melee.Hit ? "PORT_REPLAY_MELEE_HITS" : "PORT_REPLAY_MELEE_MISSES", melee.UnitId), TileOf(melee.Voxel)));
                    break;
                case BattleExploded blast:
                    frames.Add(new(-1, null, P(blast.Terrain ? "PORT_REPLAY_TERRAIN_EXPLOSION" : "PORT_REPLAY_EXPLOSION", blast.Power, blast.Radius), TileOf(blast.Center)));
                    break;
                case UnitHit hit:
                    frames.Add(new(hit.UnitId, null, P("PORT_REPLAY_HIT", hit.UnitId, hit.HealthLost, hit.Health)));
                    break;
                case UnitDied died:
                    frames.Add(new(died.UnitId, null, P("PORT_REPLAY_DIES", died.UnitId)));
                    break;
                case UnitKnockedOut knockedOut:
                    frames.Add(new(knockedOut.UnitId, null, P("PORT_REPLAY_KNOCKED_OUT", knockedOut.UnitId)));
                    break;
                case UnitConverted converted:
                    frames.Add(new(converted.UnitId, null, P("PORT_REPLAY_CONVERTED", converted.UnitId, converted.NewUnitId)));
                    break;
                case UnitIgnited ignited:
                    frames.Add(new(ignited.UnitId, null, P("PORT_REPLAY_BURNS", ignited.UnitId)));
                    break;
                case ItemPrimed primed:
                    frames.Add(new(primed.UnitId, null, P("PORT_REPLAY_PRIMED", primed.Turns)));
                    break;
                case ItemUnprimed unprimed:
                    frames.Add(new(unprimed.UnitId, null, P("PORT_REPLAY_UNPRIMED")));
                    break;
                case UnitPsiAttacked psi:
                    frames.Add(new(psi.UnitId, null, P(psi.Success ? "PORT_REPLAY_PSI_WORKS" : "PORT_REPLAY_PSI_FAILS", psi.UnitId, psi.Kind, psi.TargetUnitId)));
                    break;
                case UnitMindControlled controlled:
                    frames.Add(new(controlled.UnitId, null, P("PORT_REPLAY_MIND_CONTROLLED", controlled.UnitId, controlled.ControllerUnitId)));
                    break;
                case UnitPanicked panicked:
                    {
                        var text = PanicText(panicked, localize);
                        frames.Add(new(panicked.UnitId, null, text.Replace("{NEWLINE}", " ", StringComparison.Ordinal)) { Center = true, Infobox = true, InfoboxText = text.Replace("{NEWLINE}", "\n", StringComparison.Ordinal) });
                    }
                    break;
                case UnitWalkEnded ended:
                    frames.Add(new(ended.UnitId, null, P("PORT_REPLAY_WALK_ENDS", ended.Stop, ended.Steps, ended.TimeUnitsSpent, ended.EnergySpent)));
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
        var name = panicked.UnitType.Length != 0 ? localize(panicked.UnitType) : PortStrings.Get(localize, "PORT_REPLAY_UNIT", panicked.UnitId);
        var template = localize(key);
        var text = template.Contains("{0}", StringComparison.Ordinal) ? template.Replace("{0}", name, StringComparison.Ordinal) : $"{name} {template}";
        return text;
    }

    private static BattlePosition TileOf(BattlePosition voxel) => new(voxel.X / 16, voxel.Y / 16, voxel.Z / 24);

    private static string Impact(int voxelType) => voxelType switch
    {
        0 => "PORT_IMPACT_FLOOR",
        1 or 2 => "PORT_IMPACT_WALL",
        3 => "PORT_IMPACT_OBJECT",
        4 => "PORT_IMPACT_UNIT",
        5 => "PORT_IMPACT_OUT_OF_MAP",
        _ => "PORT_IMPACT_NOTHING",
    };
}
