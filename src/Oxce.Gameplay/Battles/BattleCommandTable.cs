using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// One command of the battle's runtime (<see cref="BattleRuntime.Commands"/>): its exact type, the reason the campaign refuses it with while it has no battle, the handler, and the
/// registration of its forward with the campaign, which needs the type the table was given.
/// </summary>
internal sealed record BattleCommandRegistration(Type Command, CampaignReason WithoutBattle, Func<BattleRuntime, IBattleCommand, CampaignCommandResult> Run,
    Action<CampaignCapabilityRegistry, Func<IBattleCommand, CampaignReason, CampaignCommandResult>> Forward);

/// <summary>Collects the runtime's commands in the order they are stated; a second handler for a type is a defect.</summary>
internal sealed class BattleCommandTable
{
    public List<BattleCommandRegistration> Registrations { get; } = [];

    public void Add<TCommand>(CampaignReason withoutBattle, Func<BattleRuntime, TCommand, CampaignCommandResult> handler)
        where TCommand : class, IBattleCommand
    {
        ArgumentNullException.ThrowIfNull(withoutBattle);
        ArgumentNullException.ThrowIfNull(handler);
        if (Registrations.Exists(static existing => existing.Command == typeof(TCommand)))
            throw new InvalidOperationException($"Battle command '{typeof(TCommand).Name}' has more than one handler.");
        Registrations.Add(new(typeof(TCommand), withoutBattle, (runtime, command) => handler(runtime, (TCommand)command),
            (registry, forward) => registry.Command<TCommand>(command => forward(command, withoutBattle))));
    }
}
