using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// The sounds with which X-COM's units answer the player (<c>enableUnitResponseSounds</c>, <c>unitResponseSounds</c>). Every list of lists has one for each response, by the reference's numbers: selected, sent to walk, its
/// weapon chosen, and annoyed by a second click. The sounds are of <c>BATTLE.CAT</c>.
/// </summary>
/// <param name="Enabled">Mod::getEnableUnitResponseSounds. Without it no unit answers, whatever the lists say.</param>
/// <param name="ByName">The lists of the soldiers of a name (<c>getSelectUnitSounds</c> and the others), null for a response that the rules leave out there. A name that is here has no others.</param>
public sealed record RuntimeUnitResponses(bool Enabled, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<int>?>> ByName)
{
    /// <summary>How many responses there are.</summary>
    public const int Count = 4;

    /// <summary>The names of the responses in the rules, which end with <c>Sound</c>, or with <c>Male</c> and <c>Female</c>.</summary>
    internal static readonly string[] Keys = ["selectUnit", "startMoving", "selectWeapon", "annoyed"];

    public static RuntimeUnitResponses None { get; } = new(false, new Dictionary<string, IReadOnlyList<IReadOnlyList<int>?>>().AsReadOnly());

    internal static IReadOnlyList<IReadOnlyList<int>> NoLists { get; } = Array.AsReadOnly(Enumerable.Repeat<IReadOnlyList<int>>([], Count).ToArray());

    internal static IReadOnlyList<RuntimeSoundsByGender> NoGenderLists { get; } = Array.AsReadOnly(Enumerable.Repeat(RuntimeSoundsByGender.None, Count).ToArray());

    internal static RuntimeUnitResponses Of(PresentationSpecialRules? special, ResolvedResourceCatalog resources) => special?.UnitResponses is { Enabled: true } rules
        ? new(true, rules.ByName.ToDictionary(static name => name.Key, name => (IReadOnlyList<IReadOnlyList<int>?>)Array.AsReadOnly(
            Keys.Select(key => name.Value.TryGetValue(key, out var sounds) ? RuntimeItemPresentation.Sounds(sounds, resources) : null).ToArray()), StringComparer.Ordinal).AsReadOnly())
        : None;

    /// <summary>A unit rule's lists.</summary>
    internal static IReadOnlyList<IReadOnlyList<int>> OfUnit(IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>> lists, ResolvedResourceCatalog resources) =>
        Array.AsReadOnly(Keys.Select(key => RuntimeItemPresentation.Sounds(lists[key + "Sound"], resources)).ToArray());

    /// <summary>A soldier's or armor rule's lists.</summary>
    internal static IReadOnlyList<RuntimeSoundsByGender> ByGender(IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>> lists, ResolvedResourceCatalog resources) =>
        Array.AsReadOnly(Keys.Select(key => RuntimeSoundsByGender.Of(lists, key, resources)).ToArray());
}
