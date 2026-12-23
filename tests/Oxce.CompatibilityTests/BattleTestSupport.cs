using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.TestSupport;
using Xunit;

namespace Oxce.CompatibilityTests;

/// <summary>Helpers the battle tests share: rule text edits, command results, a runtime over an arena, the walk's last event and a loaded gun.</summary>
internal static class BattleTestSupport
{
    /// <summary>The rules text with <paramref name="from"/> replaced, failing when it does not occur (so a stale edit cannot pass silently).</summary>
    public static string Replaced(string rules, string from, string to)
    {
        var result = rules.Replace(from, to, StringComparison.Ordinal);
        Assert.NotEqual(rules, result);
        return result;
    }

    /// <summary>The code of a command's refusal, which must be its only event.</summary>
    public static string Refusal(CampaignCommandResult result) => Assert.IsType<CampaignActionBlocked>(Assert.Single(result.Events)).Code;

    /// <summary>The code of the refusal the campaign answers a command with, which must be its only event.</summary>
    public static string Refusal(CampaignState campaign, ICampaignCommand command) => Refusal(campaign.Execute(command));

    /// <summary>A runtime over the arena's battle whose every draw is 0, with the given campaign link (none by default).</summary>
    public static BattleRuntime RuntimeOf(BattleScenario.Arena arena, IBattleCampaignLink? link = null) =>
        new(arena.Battle, arena.Rules, new ScriptedDraws(0), link);

    /// <summary>The events of a command that was not refused.</summary>
    public static IReadOnlyList<ICampaignEvent> Events(CampaignCommandResult result)
    {
        Assert.DoesNotContain(result.Events, static @event => @event is CampaignActionBlocked);
        return result.Events;
    }

    /// <summary>The events of what was done, without those of the map, the items, the units' values and what a side sees changed (<see cref="BattleMapEventTests"/>, <see cref="BattleItemEventTests"/> and <see cref="BattleUnitEventTests"/> test these).</summary>
    public static IReadOnlyList<ICampaignEvent> Actions(IReadOnlyList<ICampaignEvent> events) =>
        [.. events.Where(static raised => raised is not (TileSmokeChanged or TilePartChanged or TileDoorChanged or BattleDarkTerrainChanged or BattleScriptValuesChanged or BattleSightChanged or TileItemsChanged or BattleItemsChanged or BattleUnitsChanged))];

    /// <summary>The event without how it looks and sounds, which <see cref="BattleEffectEventTests"/> tests.</summary>
    public static T Outcome<T>(T raised) where T : ICampaignEvent => (T)(raised switch
    {
        BattleExploded blast => new BattleExploded(blast.Center, blast.Power, blast.Radius, blast.Terrain),
        UnitMeleeAttacked melee => melee with { Look = null, Sound = null, HitSound = null },
        UnitPsiAttacked psi => psi with { Voxel = null, Look = null, Sound = null },
        UnitDied died => new UnitDied(died.UnitId, died.KillerId),
        UnitKnockedOut down => new UnitKnockedOut(down.UnitId, down.KillerId),
        UnitStepped step => step with { Sounds = null },
        _ => (ICampaignEvent)raised,
    });

    /// <summary>The <see cref="UnitWalkEnded"/> a walk's events end with.</summary>
    public static UnitWalkEnded End(IReadOnlyList<ICampaignEvent> events) => Assert.IsType<UnitWalkEnded>(events[^1]);

    /// <summary>A GUN in the unit's right hand, loaded with a CLIP of five rounds.</summary>
    public static BattleItem GunFor(BattleState battle, BattleUnit unit)
    {
        var gun = new BattleItem(battle.TakeItemId(), "GUN") { OwnerUnitId = unit.Id, Slot = "STR_RIGHT_HAND", IsWeaponWithAmmo = true };
        battle.AddItem(gun);
        var clip = new BattleItem(battle.TakeItemId(), "CLIP") { AmmoQuantity = 5, IsAmmo = true };
        battle.AddItem(clip);
        gun.AmmoSlots[0] = clip.Id;
        return gun;
    }
}
