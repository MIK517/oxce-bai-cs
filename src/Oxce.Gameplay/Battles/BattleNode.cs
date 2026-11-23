using Oxce.Gameplay.Contracts;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// A route node (Node): spawn and patrol points from the map blocks' RMP files. Links are node IDs, or the
/// reference's special values while unconnected: -1 unused, -2 north, -3 east, -4 south, -5 west. A culled node stays
/// in the list as a dummy so the IDs keep lining up.
/// </summary>
internal sealed class BattleNode
{
    public BattleNode(int id, BattlePosition position, int segment, int type, int rank, int flags, int reserved, int priority,
        IEnumerable<int> links)
    {
        Id = id;
        Position = position;
        Segment = segment;
        Type = type;
        Rank = rank;
        Flags = flags;
        Reserved = reserved;
        Priority = priority;
        Links = [.. links];
    }

    private BattleNode() => Links = [];

    /// <summary>Node(): a culled node.</summary>
    public static BattleNode Dummy() => new() { IsDummy = true };

    /// <summary>Node::load: a saved node, a dummy included (it keeps whatever the save gives it); the segment is not saved.</summary>
    public static BattleNode Restore(int id, BattlePosition position, int type, int rank, int flags, int reserved, int priority,
        bool allocated, IEnumerable<int> links, bool dummy) =>
        new(id, position, 0, type, rank, flags, reserved, priority, links) { Allocated = allocated, IsDummy = dummy };

    public int Id { get; }
    public BattlePosition Position { get; }
    public int Segment { get; }
    /// <summary>Node::getType; <see cref="TypeDangerous"/> is added when a hostile unit dies near the node.</summary>
    public int Type { get; set; }

    /// <summary>Node::TYPE_DANGEROUS: an alien was shot here, so units stop patrolling to it.</summary>
    public const int TypeDangerous = 0x04;

    /// <summary>Node::TYPE_FLYING and TYPE_SMALL: a non-flying unit cannot use the node, and a large unit cannot.</summary>
    public const int TypeFlying = 0x01, TypeSmall = 0x02;
    public int Rank { get; }
    public int Flags { get; }
    public int Reserved { get; }
    public int Priority { get; }
    public List<int> Links { get; }
    public bool IsDummy { get; private init; }

    /// <summary>Node::isAllocated: an AI unit has claimed the node as its target.</summary>
    public bool Allocated { get; set; }
}
