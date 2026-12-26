namespace Oxce.Gameplay.Battles;

/// <summary>What a stat bonus script is given (<see cref="IBattleHooks.StatBonus"/>): two equal questions run the same programs on the same inputs.</summary>
internal readonly struct BattleStatBonusQuestion(BattleStatBonusKind kind, string owner, in BattleBonusContext context, int external) : IEquatable<BattleStatBonusQuestion>
{
    private readonly BattleStatBonusKind _kind = kind;
    private readonly string _owner = owner;
    private readonly BattleBonusContext _context = context;
    private readonly int _external = external;

    public bool Equals(BattleStatBonusQuestion other) =>
        _kind == other._kind && _external == other._external && _context.Type == other._context.Type && ReferenceEquals(_context.Unit, other._context.Unit) &&
        ReferenceEquals(_context.Weapon, other._context.Weapon) && ReferenceEquals(_context.Ammo, other._context.Ammo) && ReferenceEquals(_context.Skill, other._context.Skill) && _owner == other._owner;

    public override bool Equals(object? obj) => obj is BattleStatBonusQuestion other && Equals(other);

    // The owner and the skill are left to Equals: a unit and a weapon nearly always have one of each.
    public override int GetHashCode() => HashCode.Combine(_kind, _context.Unit?.Id, _context.Weapon?.Id, _context.Ammo?.Id, _context.Type, _external);
}

internal sealed partial class BattleState
{
    private Dictionary<BattleStatBonusQuestion, int>? _thinkBonuses;
    private (long Changes, long ItemWrites) _thinkBonusesAt;

    /// <summary>
    /// The answers of the stat bonus scripts since the battle last changed, while the AI thinks about one unit; null at any other time. The brutal AI asks for the same accuracy and dodge for every
    /// tile it scores, millions of times a turn, and the mods' global events make each a run of several programs. The answer stands as long as nothing is written, since a stat bonus parser is
    /// const: its scripts can neither write nor draw a random number. They can read a few values whose writes <see cref="Changes"/> does not count (the animation frame, the campaign, what a side sees),
    /// so nothing is kept from one think to the next, between which those may change.
    /// </summary>
    internal Dictionary<BattleStatBonusQuestion, int>? ThinkStatBonuses
    {
        get
        {
            if (_thinkBonuses is null) return null;
            var now = (Changes, _changes.ItemWrites);
            if (now == _thinkBonusesAt) return _thinkBonuses;
            _thinkBonuses.Clear();
            _thinkBonusesAt = now;
            return _thinkBonuses;
        }
    }
}
