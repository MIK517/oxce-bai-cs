using Oxce.Gameplay.Battles;
using Oxce.Gameplay.Battles.Terrain;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

// Types in a namespace of their own, each naming a Battles type (or CampaignState) in one way. NamespaceLayeringTests points a rule at this
// namespace and requires every one to be found; PlantedClean must not be.
namespace Oxce.UnitTests.Architecture.Planted;

internal interface PlantedInterface
{
    void Take(BattleEventSink sink);
}

internal sealed class PlantedField
{
    internal BattleEventSink? Field = new();
}

internal sealed class PlantedProperty
{
    internal BattleEventSink? Value { get; set; }
}

internal sealed class PlantedParameter
{
    internal static void Take(BattleEventSink? holder) => _ = holder;
}

internal sealed class PlantedGeneric
{
    internal static List<BattleEventSink>? Items { get; set; }
}

internal sealed class PlantedBody
{
    internal static object Make() => new BattleEventSink();
}

internal sealed class PlantedStaticCall
{
    internal static int Count() => BattleUnitStats.Keys.Count;
}

internal sealed class PlantedLambda
{
    internal static Func<int> Make() => () => BattleUnitStats.Keys.Count;
}

internal sealed class PlantedTypeTest
{
    internal static bool Is(object value) => value is BattleUnitStats;
}

internal sealed class PlantedCampaign
{
    internal CampaignState? Campaign { get; set; }
}

internal sealed class PlantedClean
{
    internal static int Count(IReadOnlyList<int> values) => values.Count;
}

internal sealed class PlantedImplements : IBattleTerrainFiles
{
    public ReadOnlyMemory<byte>? Read(string virtualPath) => null;
}

internal sealed class PlantedLocal
{
    internal static int Count()
    {
        // Only the local's type names Battles: no token in the body does. The local is read inside a loop so a Release build keeps its slot: a
        // local whose reads all follow its write in one block is kept on the stack and drops out of the method's local signature.
        BattleEventSink? sink = null;
        var count = 0;
        for (var i = 0; i < 2; i++)
        {
            if (sink is null)
                count++;
        }

        return count;
    }
}

internal sealed class PlantedRoot
{
    internal static Type Marker() => typeof(Oxce.Gameplay.AssemblyMarker);
}

internal sealed class PlantedAllowed
{
    internal static PlayerId Player() => PlayerId.Local;

    internal static Type Event() => typeof(ICampaignEvent);
}
