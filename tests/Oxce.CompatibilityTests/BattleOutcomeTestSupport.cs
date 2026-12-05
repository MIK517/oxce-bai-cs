using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Gameplay.Contracts;
using Xunit;
using static Oxce.CompatibilityTests.BattleSightTests;

namespace Oxce.CompatibilityTests;

/// <summary>The last part of the debriefing a test runs (the parts before it run too).</summary>
internal enum DebriefStage
{
    /// <summary>The refusal check and <c>PrepareToUnits</c>.</summary>
    ToUnits,

    /// <summary><c>ProcessUnits</c> too.</summary>
    Units,

    /// <summary><c>ProcessAfterUnits</c> too.</summary>
    AfterUnits,

    /// <summary><c>ProcessStatistics</c> too.</summary>
    Statistics,
}

/// <summary>Helpers the branch 7 outcome tests (the debriefing, finishing, containment and next stage) share: rule text, snapshot edits, a debriefing run to a stage and the win.</summary>
internal static class BattleOutcomeTestSupport
{
    internal const string Soldiers = "soldiers:\n  - type: RECRUIT\n    statCaps: {tu: 60, health: 40, strength: 40, stamina: 40, bravery: 100, reactions: 100, firing: 100, throwing: 100, melee: 100, psiSkill: 100, psiStrength: 100, mana: 100}\n";

    internal const string Body = "    width: 20\n    length: 20\n    height: 2\n    terrains: [TEST_TERRAIN]\n    script: BASIC\n    race: RACE_TEST\n";

    internal const string Data = "    data: [{alienRank: 2, lowQty: 2, highQty: 2, itemSets: [[GUN, CLIP]]}]\n";

    /// <summary>The test deployment of the type with the extra lines before its data, on a map of <paramref name="size"/> by <paramref name="size"/> tiles.</summary>
    internal static string DeploymentText(string type, string extra, int size = 20) =>
        $"  - type: {type}\n{Body.Replace("20", size.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)}{extra}{Data}";

    /// <summary>The refusal check, <c>PrepareToUnits</c> and the parts up to <paramref name="upTo"/>; <paramref name="beforeLast"/> reads the campaign's stream just before the last of them.</summary>
    internal static BattleDebriefing RunDebriefing(CampaignState campaign, BattleState battle, DebriefStage upTo, Action<ulong>? beforeLast = null)
    {
        Assert.Null(BattleDebriefing.Refusal(campaign, battle));
        Assert.True(beforeLast is null || upTo != DebriefStage.ToUnits, "The hook reads the stream before one of the parts, which ToUnits has none of.");
        var debriefing = BattleDebriefing.PrepareToUnits(campaign, battle);
        void Part(DebriefStage stage, Action run)
        {
            if (stage > upTo) return;
            if (stage == upTo) beforeLast?.Invoke(campaign.Capture().RandomState);
            run();
        }
        Part(DebriefStage.Units, debriefing.ProcessUnits);
        Part(DebriefStage.AfterUnits, debriefing.ProcessAfterUnits);
        Part(DebriefStage.Statistics, debriefing.ProcessStatistics);
        return debriefing;
    }

    /// <summary>The same on an arena, aborting its mission first when <paramref name="abort"/>.</summary>
    internal static BattleDebriefing RunDebriefing(Arena arena, DebriefStage upTo, bool abort = false, Action<ulong>? beforeLast = null)
    {
        if (abort) arena.Battle.AbortMission();
        return RunDebriefing(arena.Campaign, arena.Battle, upTo, beforeLast);
    }

    internal static (int Quantity, int Score) Stat(BattleDebriefing debriefing, string name)
    {
        var stat = debriefing.Stats.First(candidate => candidate.Item == name);
        return (stat.Quantity, stat.Score);
    }

    internal static SoldierPersonalState Personal(Arena arena, BattleUnit soldier) => arena.Campaign.BattleSoldier(soldier.SoldierId!.Value)!.Personal;

    internal static int Stored(Arena arena, string item) => arena.Campaign.Capture().Bases[0].Items.GetValueOrDefault(item);

    /// <summary>The first base's first soldier's personal state changed.</summary>
    internal static Func<CampaignSnapshot, CampaignSnapshot> WithSoldier(Func<SoldierPersonalState, SoldierPersonalState> change) => snapshot =>
        snapshot with
        {
            Bases =
            [
                snapshot.Bases[0] with
                {
                    Soldiers = [snapshot.Bases[0].Soldiers[0] with { Personal = change(snapshot.Bases[0].Soldiers[0].Personal!) }, .. snapshot.Bases[0].Soldiers.Skip(1)],
                },
                .. snapshot.Bases.Skip(1),
            ],
        };

    internal static Func<CampaignSnapshot, CampaignSnapshot> WithOptions(Func<CampaignOptions, CampaignOptions> change, Func<CampaignSnapshot, CampaignSnapshot>? next = null) =>
        snapshot => (next?.Invoke(snapshot) ?? snapshot) with { Options = change((next?.Invoke(snapshot) ?? snapshot).Options) };

    /// <summary>A UFO that hunts the craft SHIP of the first base and returns to <paramref name="original"/> when it stops.</summary>
    internal static UfoSnapshot Hunter(UfoSnapshot ufo, WorldPosition? original) => ufo with
    {
        UniqueId = 12,
        Id = 12,
        InBattlescape = false,
        Status = UfoStatus.Flying,
        Altitude = WorldAltitudes.High,
        Hunting = true,
        HuntMode = 0,
        HuntBehavior = 1,
        Destination = new WorldTargetReference(WorldTargetKind.Craft, "SHIP", 1, ufo.Longitude, ufo.Latitude),
        OriginalWaypoint = original,
    };

    /// <summary>An item of the type on the tile, after <paramref name="set"/> changed it; its ID is the next the battle takes.</summary>
    internal static BattleItem PutItem(Arena arena, string type, int x = 20, int y = 20, int z = 0, Action<BattleItem>? set = null)
    {
        var item = BattleState.ConstructItem(arena.Rules, arena.Battle.TakeItemId(), type);
        set?.Invoke(item);
        return arena.Battle.AddItemOnTile(item, new BattlePosition(x, y, z));
    }

    /// <summary>One prison for two aliens (type 0), whose facility the snapshot places with <see cref="WithPrisonFacility"/>.</summary>
    internal const string SimplePrison = "\nfacilities:\n  - type: PRISON\n    mapName: LOGISTICS\n    aliens: 2\n";

    /// <summary>The prison facility built at (5, 5) of the first base.</summary>
    internal static CampaignSnapshot WithPrisonFacility(CampaignSnapshot snapshot) => snapshot with
    {
        Bases = [snapshot.Bases[0] with { Facilities = [.. snapshot.Bases[0].Facilities, new FacilitySnapshot("PRISON", 5, 5, 0, 0, false, false, false)] }, .. snapshot.Bases.Skip(1)],
    };

    /// <summary>The unit dies, killed by X-COM.</summary>
    internal static void KillByXcom(BattleUnit unit) => (unit.Status, unit.KilledBy) = (BattleUnitStatus.Dead, (int)BattleFaction.Player);

    /// <summary>The last alien dies and the end check of the first turn's close records the win, with the soldier alive.</summary>
    internal static void Win(Arena arena)
    {
        KillByXcom(arena.Alien);
        Assert.True(arena.Battle.CloseFirstTurn());
    }

    /// <summary>The live battle of the arena's campaign.</summary>
    internal static BattleState Live(Arena arena) => BattleStartTests.Battle(arena.Campaign);
}
