namespace Oxce.Gameplay.Contracts;

/// <summary>What a player aims (<c>BattleAction</c> while it is <c>targeting</c>): the unit, the weapon and its action, whether a spray's waypoints are set, and the skill whose action it is, or "".</summary>
public sealed record BattleCursorAim(int UnitId, int ItemId, BattleAimKind Kind, bool Spray = false, string Skill = "");

/// <summary>The colours of the text at the map's cursor (<c>Map.cpp</c>'s <c>TXT_*</c>). <see cref="Unchanged"/>: the reference sets none there, so the text keeps the last one's.</summary>
public enum BattleCursorColor
{
    Unchanged,
    Green,
    Yellow,
    Red,
    Brown,
    White,
}

/// <summary>
/// What the map's cursor says of the tile that is aimed at (<c>Map::drawTerrain</c>, <c>Map.cpp:1413-1838</c>), all of it in numbers: the client writes the text and decides by its options and by Alt and Ctrl what it shows.
/// </summary>
/// <param name="Target">The tile.</param>
/// <param name="Chance">The accuracy or the chance to hit, in percent; null where the reference writes none (the classic accuracy for a psi attack or a launch, the realistic one for the unit's own tile).</param>
/// <param name="Color">The number's colour.</param>
/// <param name="InRange">Whether the weapon reaches the tile; a psi attack's and a launch's cursor say 0% where it does not.</param>
public sealed record BattleCursorView(BattlePosition Target, int? Chance, BattleCursorColor Color, bool InRange)
{
    /// <summary>The realistic accuracy wrote the number, whose colours no mod changes (Map.cpp's <c>TXT_*</c>); the classic one's are those of the path's preview.</summary>
    public bool Realistic { get; init; }

    /// <summary>With Ctrl, under the realistic accuracy, how much of the target the shooter can hit, in percent, which stands in the chance's place; else null.</summary>
    public int? Exposure { get; init; }
    public BattleCursorColor ExposureColor { get; init; }

    /// <summary>Whether the player knows the numbers that Alt shows: the weapon has ammunition, and the Ufopaedia's articles of both are open.</summary>
    public bool NumbersKnown { get; init; }

    /// <summary>For Alt, a psi weapon's success before the victim's own defence: the lowest, which is 55 less than the highest. Null for another weapon.</summary>
    public int? PsiStrength { get; init; }

    /// <summary>For Alt, the lowest and highest damage, with the power lost over the distance; null for a psi weapon's mind control and panic.</summary>
    public (int Low, int High)? Damage { get; init; }

    /// <summary>The damage is the sum of two dice (<c>DRT_UFO_WITH_TWO_DICE</c>), so its ends are rare: a star says so.</summary>
    public bool TwoDice { get; init; }
}

/// <summary>
/// A mark that Alt shows for a living unit of another side (<c>Map.cpp:1998-2056</c>): where X-COM last saw it, at most a turn ago, or (<paramref name="Scanned"/>) the column in which it stands now, when a motion scanner showed it
/// in this turn. It has no unit's ID.
/// </summary>
/// <param name="Position">The tile; of a scanned unit only X and Y count, and Z is 0.</param>
/// <param name="Scanned">A scanner showed it.</param>
/// <param name="Large">The unit covers more than one tile.</param>
/// <param name="Kneeled">It kneels.</param>
/// <param name="UnitHeight">Its height in voxels; 0 for a scanned one, which the reference does not tell.</param>
public readonly record struct BattleContactMark(BattlePosition Position, bool Scanned, bool Large, bool Kneeled, int UnitHeight);

/// <summary>What the map's drawing asks of the host while the player aims or holds Alt.</summary>
public interface IBattleCursorQueries
{
    /// <summary>True while a background command runs (ADR 0043): every query but the run's progress answers null, the refusal is <c>session.command-running</c> and the viewer is the one snapshotted at the submit.</summary>
    bool Busy { get; }

    /// <inheritdoc cref="IBattleViewQuery.QueryCursor"/>
    BattleCursorView? QueryCursor(BattleCursorAim aim, BattlePosition target, bool ctrl);

    /// <inheritdoc cref="IBattleViewQuery.QueryContacts"/>
    IReadOnlyList<BattleContactMark>? QueryContacts();
}
