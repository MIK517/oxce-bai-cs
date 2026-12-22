using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using static Oxce.CompatibilityTests.BattleScenario;
using static Oxce.CompatibilityTests.BattleTestSupport;

namespace Oxce.CompatibilityTests;

/// <summary>Plays commands and rules on an arena whose two sides are played by people, with a <see cref="BattleSideModel"/> of each that must equal its side's view after every one.</summary>
internal static class BattleSideFollower
{
    internal sealed record Rule(Action<BattleState> Run) : IBattleCommand;

    /// <summary>Gives the alien to a second player and lets the battle's runtime run a rule as a command.</summary>
    internal static Arena Shared(Arena arena)
    {
        arena.Alien.Controller = BattleController.Human(1);
        Runtime(arena).Register<Rule>(command =>
        {
            command.Run(arena.Battle);
            return new CampaignCommandResult([]);
        });
        return arena;
    }

    /// <summary>An arena at night whose soldier carries a light; both sides are played by people.</summary>
    internal static Arena Night(int distance = 5)
    {
        var arena = Flat(shade: 12, personalLight: true, distance: distance);
        return Shared(arena);
    }

    internal static BattleRuntime Runtime(Arena arena) => ((CampaignBattles)arena.Campaign.GetQuery<IBattleQuery>()!).Runtime!;

    /// <summary>Plays a command, follows it for both sides and returns its events.</summary>
    internal static IReadOnlyList<ICampaignEvent> Follow(Arena arena, Func<CampaignCommandResult> play)
    {
        BattleSideModel[] models = [new(arena.Battle, BattleFaction.Player), new(arena.Battle, BattleFaction.Hostile)];
        var events = Events(play());
        foreach (var model in models)
        {
            model.Apply(arena.Campaign, events);
            model.AssertIsTheView();
        }
        return events;
    }

    internal static IReadOnlyList<ICampaignEvent> Follow(Arena arena, ICampaignCommand command) => Follow(arena, () => arena.Campaign.Execute(command));

    /// <summary>Runs a rule as a command of the battle's runtime.</summary>
    internal static IReadOnlyList<ICampaignEvent> Follow(Arena arena, Action<BattleState> rule) => Follow(arena, () => Runtime(arena).Execute(new Rule(rule)));
}
