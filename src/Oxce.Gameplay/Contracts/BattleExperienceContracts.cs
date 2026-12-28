namespace Oxce.Gameplay.Contracts;

/// <summary>What X-COM's soldiers have learned in this battle, in the battle's order, without the dead and those that have left. <paramref name="TellsMana"/>: the mod trains mana by its use, so its column is shown.</summary>
public sealed record BattleExperienceView(bool TellsMana, IReadOnlyList<BattleSoldierExperience> Soldiers)
{
    /// <summary>The soldiers that are not in <see cref="Soldiers"/>, dead or gone, for a list that was made while they were: the unit and where it lies, null for a body that is carried or that X-COM does not see while another side holds it.</summary>
    public IReadOnlyList<(int UnitId, BattlePosition? Position)> Lost { get; init; } = [];
}

/// <summary>What one soldier has learned (<c>BattleUnit::getExpStats</c>).</summary>
/// <param name="UnitId">The soldier's unit.</param>
/// <param name="Name">Its name as the battle shows it.</param>
/// <param name="Position">Where it stands or lies; null for one that is carried, and for one under another side's control that X-COM does not see.</param>
/// <param name="Selectable">It is on its feet and under the control of the side on turn.</param>
/// <param name="NothingYet">It is on its feet and has gained nothing that counts at the battle's end (<c>hasGainedAnyExperience</c>).</param>
public sealed record BattleSoldierExperience(int UnitId, string Name, BattlePosition? Position, bool Selectable, bool NothingYet)
{
    public int Bravery { get; init; }
    public int Reactions { get; init; }
    public int Firing { get; init; }
    public int Throwing { get; init; }
    public int PsiSkill { get; init; }
    public int PsiStrength { get; init; }
    public int Melee { get; init; }
    public int Mana { get; init; }
}

/// <summary>
/// The damage that a strike with a weapon does before any armor (<c>BattlescapeState::getMeleeDamagePreview</c>). <paramref name="Range"/> is null while the weapon's own article of the Ufopaedia is not open or
/// does not exist. <paramref name="TwoDice"/>: the damage is the sum of two rolls.
/// </summary>
public sealed record BattleMeleePreview(string ItemType, (int Least, int Most)? Range, bool TwoDice);
