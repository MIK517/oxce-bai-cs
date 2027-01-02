using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Oxce.Gameplay.Campaigns;

/// <summary>
/// Test-only comparison of campaign snapshots (ADR 0035, ADR 0058): a new shadow must hold its original's state, and a run
/// whose ticks were promoted must end as one that made no shadow. Snapshots are compared as they are, without a load in
/// between that would lose the same thing on both sides, and as JSON with the keys of objects in ordinal order: the
/// enumeration order of a dictionary does not matter, the order of a list does, as it is state.
/// </summary>
internal static class StagingVerification
{
    private static readonly JsonSerializerOptions Options = new()
    {
        IncludeFields = false,
        MaxDepth = 256,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static void AssertSame(CampaignSnapshot expected, CampaignSnapshot actual, string what)
    {
        var (expectedJson, actualJson) = (Canonical(expected), Canonical(actual));
        if (expectedJson == actualJson) return;
        var index = 0;
        while (index < expectedJson.Length && index < actualJson.Length && expectedJson[index] == actualJson[index]) index++;
        var start = Math.Max(0, index - 120);
        throw new InvalidOperationException(
            $"The campaign differs from {what} near: {Excerpt(actualJson, start)} (expected {Excerpt(expectedJson, start)}).");
    }

    private static string Canonical(CampaignSnapshot snapshot) =>
        Sort(JsonSerializer.SerializeToNode(snapshot, Options))?.ToJsonString() ?? "null";

    private static string Excerpt(string text, int start) => text.Substring(start, Math.Min(240, text.Length - start));

    private static JsonNode? Sort(JsonNode? node) => node switch
    {
        JsonObject value => new JsonObject(value.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .Select(static pair => KeyValuePair.Create(pair.Key, Sort(pair.Value?.DeepClone())))),
        JsonArray array => new JsonArray([.. array.Select(static item => Sort(item?.DeepClone()))]),
        _ => node?.DeepClone(),
    };
}
