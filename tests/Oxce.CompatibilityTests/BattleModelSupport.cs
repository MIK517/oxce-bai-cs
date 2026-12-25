using Oxce.Engine.Battlescape;
using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Oxce.TestSupport;
using Xunit;
using static Oxce.CompatibilityTests.BattleScenario;

namespace Oxce.CompatibilityTests;

/// <summary>A battlescape client's view model (<see cref="BattleViewModel"/>) over an arena, without a screen.</summary>
internal static class BattleModelSupport
{
    /// <summary>The commands run through a battle runtime whose draws are scripted, and are listed in <paramref name="sent"/>.</summary>
    internal sealed class RuntimeTarget(BattleRuntime runtime, List<ICampaignCommand>? sent) : ICampaignCommandTarget
    {
        public CampaignCommandResult Execute(ICampaignCommand command)
        {
            sent?.Add(command);
            return command is IBattleCommand battleCommand ? runtime.Execute(battleCommand) : throw new InvalidOperationException(command.GetType().Name);
        }
    }

    /// <summary>The model with the arena's soldier selected, on the ground level; every draw is 0.</summary>
    internal static BattleViewModel ModelOf(Arena arena, List<ICampaignCommand>? sent = null) =>
        Opened(arena, new RuntimeTarget(new BattleRuntime(arena.Battle, arena.Rules, new ScriptedDraws(0), null), sent));

    /// <summary>The same over the campaign itself, with its own draws.</summary>
    internal static BattleViewModel CampaignModel(Arena arena) => Opened(arena, arena.Campaign);

    private static BattleViewModel Opened(Arena arena, ICampaignCommandTarget commands)
    {
        var model = new BattleViewModel(commands, BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer));
        Assert.True(model.Select(arena.Soldier.Id));
        model.ViewLevel = 0;
        model.Refresh();
        return model;
    }

    /// <summary>The line of an action in the right hand's menu.</summary>
    internal static bool Pick(BattleViewModel model, BattleAimKind kind, bool alt = false)
    {
        Assert.True(model.OpenMenu(true));
        return model.Choose(kind, alt);
    }

    /// <summary>A line of the skills' menu.</summary>
    internal static bool PickSkill(BattleViewModel model, int line = 0)
    {
        Assert.True(model.OpenSkills());
        return model.ChooseSkill(model.SkillMenu!.Items[line].SkillId);
    }

    /// <summary>What the cursor shows of the model's aim at a ground tile, as the map asks for it.</summary>
    internal static BattleAimView? TryAimAt(Arena arena, BattleViewModel model, int x, int y)
    {
        var (item, kind) = model.Aiming!.Value;
        return BattlePlayerQueries.ForViewer(arena.Campaign.GetQuery<IBattleHostQueries>()!, BattleViewer.LocalPlayer)
            .QueryAim(model.SelectedUnitId!.Value, item, kind, new BattlePosition(x, y, 0), skill: model.AimingSkill);
    }

    /// <inheritdoc cref="TryAimAt"/>
    internal static BattleAimView AimAt(Arena arena, BattleViewModel model, int x, int y) => Assert.IsType<BattleAimView>(TryAimAt(arena, model, x, y));
}
