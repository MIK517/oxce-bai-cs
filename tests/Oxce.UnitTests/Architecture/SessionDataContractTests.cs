using System.Reflection;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Gameplay.Sessions;
using Xunit;

namespace Oxce.UnitTests.Architecture;

/// <summary>
/// ADR 0053 and ADR 0037 rule 1: what crosses the session port is data (primitives, strings, enums, stable IDs, and records and lists of them), so a wire
/// form can be added with multiplayer. The check walks the public properties of every command and event type of <c>Oxce.Gameplay</c>, through the records,
/// value types and read-only lists they hold.
/// </summary>
public sealed class SessionDataContractTests
{
    [Fact]
    public void CommandsAndEventsHoldOnlyData()
    {
        var gameplay = typeof(Oxce.Gameplay.AssemblyMarker).Assembly;
        var roots = gameplay.GetTypes()
            .Where(static type => !type.IsAbstract && !type.IsInterface && (typeof(ICampaignCommand).IsAssignableFrom(type) || typeof(ICampaignEvent).IsAssignableFrom(type)))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(roots);

        var violations = new List<string>();
        var seen = new HashSet<Type>();
        foreach (var root in roots) Walk(root, root.Name, violations, seen, root: true);
        Assert.True(violations.Count == 0, "Not data:\n" + string.Join("\n", violations.Distinct().Order(StringComparer.Ordinal)));
    }

    /// <summary>
    /// The views a screen reads through the port: what the registered client queries and the player's battle queries return, and the port's own records
    /// (the clock, an event batch, a host notice).
    /// </summary>
    [Fact]
    public void ViewsReadThroughThePortHoldOnlyData()
    {
        var roots = new List<(Type Type, string Path)>
        {
            (typeof(SessionClockView), nameof(SessionClockView)),
            (typeof(SessionEvents), nameof(SessionEvents)),
            (typeof(HostNotice), nameof(HostNotice)),
        };
        foreach (var query in SessionClientQueries.Types.Append(typeof(IBattlePlayerQueries)))
            foreach (var face in query.GetInterfaces().Append(query))
            {
                foreach (var method in face.GetMethods().Where(static method => !method.IsSpecialName && method.ReturnType != typeof(void)))
                    roots.Add((method.ReturnType, face.Name + "." + method.Name + "()"));
                foreach (var property in face.GetProperties())
                    roots.Add((property.PropertyType, face.Name + "." + property.Name));
            }
        Assert.Contains(roots, static root => root.Type == typeof(CampaignOverview));

        var violations = new List<string>();
        var seen = new HashSet<Type>();
        foreach (var (type, path) in roots) Walk(type, path, violations, seen, root: !type.IsInterface);
        Assert.True(violations.Count == 0, "Not data:\n" + string.Join("\n", violations.Distinct().Order(StringComparer.Ordinal)));
    }

    private sealed record PlantedCommand(Func<int> Callback, IReadOnlyList<int> Units, string Name) : ICampaignCommand;

    private sealed record PlantedEvent(CampaignState Campaign, CampaignTime Time) : ICampaignEvent;

    [Fact]
    public void TheCheckFindsPlantedLiveReferences()
    {
        var violations = new List<string>();
        Walk(typeof(PlantedCommand), nameof(PlantedCommand), violations, [], root: true);
        Walk(typeof(PlantedEvent), nameof(PlantedEvent), violations, [], root: true);
        Assert.Equal(2, violations.Count);
        Assert.StartsWith("PlantedCommand.Callback: System.Func`1", violations[0], StringComparison.Ordinal);
        Assert.Equal("PlantedEvent.Campaign: Oxce.Gameplay.Campaigns.CampaignState is a class, not a record", violations[1]);
    }

    private static void Walk(Type type, string path, List<string> violations, HashSet<Type> seen, bool root = false)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) type = underlying;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(Guid)) return;
        if (type.IsArray) { Walk(type.GetElementType()!, path + "[]", violations, seen); return; }
        if (type.IsGenericType && type.GetGenericTypeDefinition() is var definition &&
            (definition == typeof(IReadOnlyList<>) || definition == typeof(IReadOnlyCollection<>) || definition == typeof(IReadOnlyDictionary<,>) || definition == typeof(KeyValuePair<,>)
             || definition == typeof(ValueTuple<,>) || definition == typeof(ValueTuple<,,>)))
        {
            foreach (var argument in type.GetGenericArguments()) Walk(argument, path + "<>", violations, seen);
            return;
        }
        if (typeof(Delegate).IsAssignableFrom(type) || type == typeof(object) || type.IsInterface && !root && !typeof(ICampaignCommand).IsAssignableFrom(type) && !typeof(ICampaignEvent).IsAssignableFrom(type)
            || !root && type.Assembly != typeof(Oxce.Gameplay.AssemblyMarker).Assembly && type.Assembly != typeof(object).Assembly)
        {
            violations.Add($"{path}: {type.FullName}");
            return;
        }
        if (type.IsInterface) return;
        // A class is data when it is a record (no live entity, state or service), a value type when its properties are.
        if (type.IsClass && type.GetProperty("EqualityContract", BindingFlags.NonPublic | BindingFlags.Instance) is null)
        {
            violations.Add($"{path}: {type.FullName} is a class, not a record");
            return;
        }
        if (!seen.Add(type)) return;
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length != 0 || property.Name == "EqualityContract") continue;
            Walk(property.PropertyType, path + "." + property.Name, violations, seen);
        }
    }
}
