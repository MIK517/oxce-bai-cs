namespace Oxce.Engine.Battlescape;

/// <summary>
/// The player's <c>autoCombat</c> (ADR 0056), one global in the reference: here the client's option (<see cref="Widgets.UiOptions.AutoCombat"/>) and the battle's switch of this player. The option goes to the battle
/// when the player changed it, by the key or in the options, and takes over what the battle did to its switch.
/// </summary>
internal sealed class AutoCombatSwitch(BattleUiContext battle)
{
    /// <summary>The battle's switch as this client knows it.</summary>
    private bool? _known;

    public bool On => battle.Layer.Ui.AutoCombat;

    /// <summary>The battle has turned the switch, or tells how it stands.</summary>
    public void Heard(bool on)
    {
        _known = on;
        battle.Layer.Ui.SetAutoCombat(on);
    }

    /// <summary>
    /// What a battle opens with, as a load tells no event of it (<c>autoCombatEachCombat</c>). A choice that the last stage was not told of any more is the player's still, and the next step sends it: had the rules
    /// turned the switch off since, this client would have heard it.
    /// </summary>
    public void Compare()
    {
        if (_known is { } known && known != On) return;
        if (battle.Queries.QueryAutoCombat() is { } view) Heard(view.On);
    }

    /// <summary>Tells the battle a choice that it does not have, once: what the host refuses is not asked again.</summary>
    public void Send()
    {
        if (_known == On) return;
        _known = On;
        battle.Model.SetAutoCombat(On);
    }
}
