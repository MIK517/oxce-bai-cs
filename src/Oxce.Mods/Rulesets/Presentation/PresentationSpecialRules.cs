using System.Collections.ObjectModel;
using Oxce.Formats.Yaml;

namespace Oxce.Mods.Rulesets.Presentation;

public sealed record ExtraSpriteDeclaration(
    string Type,
    int Width,
    int Height,
    bool SingleImage,
    int SubX,
    int SubY,
    IReadOnlyDictionary<int, string> Files,
    RuleOperationSource Source);

public sealed record ExtraSoundDeclaration(
    string Type,
    IReadOnlyDictionary<int, string> Files,
    RuleOperationSource Source);

/// <summary>One level of a tint of <c>transparencyLUTs</c>: what is added to a colour and how much of the colour stays, 0 to 255 (<c>Mod::_transparencies</c>).</summary>
public readonly record struct TransparencyTint(byte Red, byte Green, byte Blue, byte Weight);

/// <summary>The <c>transparencyLUTs</c> of a mod's <c>resourceConfig</c> file (<c>Mod::loadResourceConfigFile</c>).</summary>
/// <param name="ModId">The mod.</param>
/// <param name="Limit">The number of tints that the mod's reserved space has room for.</param>
/// <param name="Levels">The four levels of opacity of each tint, one tint after the other.</param>
public sealed record ModTransparencies(string ModId, int Limit, IReadOnlyList<TransparencyTint> Levels)
{
    /// <summary>ModTransparencySizeReduction: a mod's range has one tint for each hundred of its other indices.</summary>
    internal const int SizeReduction = 100;
}

public sealed class PresentationSpecialRules
{
    public string FontName { get; init; } = "Font.dat";

    /// <summary>The presentation keys of the <c>constants</c> section (Mod::loadConstants).</summary>
    public PresentationConstants Constants { get; init; } = PresentationConstants.Default;

    /// <summary>Mod::getHiddenMovementBackgrounds: the surfaces the battle's hidden movement and next turn screens pick from (<c>hiddenMovementBackgrounds</c>); none for <c>TAC00.SCR</c>.</summary>
    public IReadOnlyList<string> HiddenMovementBackgrounds { get; init; } = Array.AsReadOnly(Array.Empty<string>());

    /// <summary><c>Mod::_disableUnderwaterSounds</c>: a battle under water takes its sounds from <c>BATTLE.CAT</c> too.</summary>
    public bool DisableUnderwaterSounds { get; init; }

    /// <summary>What the units answer the player with.</summary>
    public UnitResponseRules UnitResponses { get; init; } = UnitResponseRules.Default;

    /// <summary><c>startDogfightSound</c>, before their mod's offset in <c>BATTLE.CAT</c>.</summary>
    public IReadOnlyList<RuleIndexReference> DogfightStartSounds { get; init; } = Array.AsReadOnly(Array.Empty<RuleIndexReference>());

    /// <summary><c>selectBaseSound</c>, before the same offset.</summary>
    public IReadOnlyList<RuleIndexReference> BaseSelectSounds { get; init; } = Array.AsReadOnly(Array.Empty<RuleIndexReference>());

    /// <summary>The tints of the projectiles' vapour, by mod in load order.</summary>
    public IReadOnlyList<ModTransparencies> Transparencies { get; init; } = Array.AsReadOnly(Array.Empty<ModTransparencies>());

    internal PresentationSpecialRules(
        IDictionary<string, SortedDictionary<string, string>> strings,
        IDictionary<string, List<ExtraSpriteDeclaration>> sprites,
        IEnumerable<ExtraSoundDeclaration> sounds)
    {
        Strings = new ReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>(
            strings.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyDictionary<string, string>)new ReadOnlyDictionary<string, string>(pair.Value),
                StringComparer.Ordinal));
        Sprites = new ReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>>(
            sprites.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlyList<ExtraSpriteDeclaration>)pair.Value.AsReadOnly(),
                StringComparer.Ordinal));
        Sounds = Array.AsReadOnly(sounds.ToArray());
    }

    [System.Text.Json.Serialization.JsonConstructor]
    internal PresentationSpecialRules(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> strings,
        IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> sprites,
        IReadOnlyList<ExtraSoundDeclaration> sounds)
    {
        Strings = new ReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>(
            new Dictionary<string, IReadOnlyDictionary<string, string>>(strings, StringComparer.Ordinal));
        Sprites = new ReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>>(
            new Dictionary<string, IReadOnlyList<ExtraSpriteDeclaration>>(sprites, StringComparer.Ordinal));
        Sounds = Array.AsReadOnly(sounds.ToArray());
    }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Strings { get; }

    public IReadOnlyDictionary<string, IReadOnlyList<ExtraSpriteDeclaration>> Sprites { get; }

    public IReadOnlyList<ExtraSoundDeclaration> Sounds { get; }
}

/// <summary>The rules of the units' responses that belong to no unit (<c>Mod::loadFile</c>).</summary>
/// <param name="Enabled"><c>enableUnitResponseSounds</c>.</param>
/// <param name="Frequencies"><c>unitResponseSoundsFrequency</c> (<c>Mod::UNIT_RESPONSE_SOUNDS_FREQUENCY</c>): the chance of each response in percent, in the order of <see cref="Runtime.RuntimeUnitResponses.Keys"/>.</param>
/// <param name="ByName"><c>unitResponseSounds</c>: the sounds by the soldier's name and those keys, before their mod's offset. A key that the rules leave out is missing, one with an empty list is not.</param>
public sealed record UnitResponseRules(bool Enabled, IReadOnlyList<int> Frequencies, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>>> ByName)
{
    public static UnitResponseRules Default { get; } = new(false, Array.AsReadOnly([100, 100, 100, 20]), ReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>>>.Empty);
}

/// <summary>
/// The presentation keys of <c>Mod::loadConstants</c> the screen layer reads (the <c>constants</c> section), with the
/// reference's <c>Mod::resetGlobalStatics</c> defaults. A sound left <see langword="null"/> keeps the reference's default
/// <c>GEO.CAT</c> index (<see cref="DefaultButtonPress"/>, <see cref="DefaultWindowPopup"/>); a set one is the rule's index
/// before <c>Mod::loadSoundOffset</c> applies its mod's offset.
/// </summary>
public sealed record PresentationConstants
{
    public const int DefaultButtonPress = 0;

    public static IReadOnlyList<int> DefaultWindowPopup { get; } = [1, 2, 3];

    public static PresentationConstants Default { get; } = new();

    public int GeoscapeCursor { get; init; } = 252;
    public int BasescapeCursor { get; init; } = 252;
    public int BattlescapeCursor { get; init; } = 144;
    public int UfopaediaCursor { get; init; } = 252;
    public int GraphsCursor { get; init; } = 252;
    public RuleIndexReference? ButtonPress { get; init; }

    /// <summary>The three window popup sounds; an entry the rules did not set is <see langword="null"/>.</summary>
    public IReadOnlyList<RuleIndexReference?> WindowPopup { get; init; } = Array.AsReadOnly(new RuleIndexReference?[3]);

    /// <summary><c>extendedCurrencySymbol</c>: Unicode::formatFunding's symbol.</summary>
    public string CurrencySymbol { get; init; } = "$";

    /// <summary><c>extendedSmokeOffset</c> (<c>Mod::EXTENDED_SMOKE_OFFSET</c>): how the sprites of the smoke are laid out by its density.</summary>
    public int ExtendedSmokeOffset { get; init; }

    /// <summary><c>goodDebriefingMusic</c> (<c>Mod::DEBRIEF_MUSIC_GOOD</c>): the music of a debriefing with a score above zero.</summary>
    public string GoodDebriefingMusic { get; init; } = "GMMARS";

    /// <summary><c>badDebriefingMusic</c> (<c>Mod::DEBRIEF_MUSIC_BAD</c>): that of any other.</summary>
    public string BadDebriefingMusic { get; init; } = "GMMARS";

    /// <summary>The keys whose value is a sound of <c>BATTLE.CAT</c> or a sprite of the battle, which <see cref="Runtime.RuntimeBattlePresentation"/> moves into their mod's range.</summary>
    internal static readonly string[] BattleKeys = ["doorSound", "slidingDoorSound", "slidingDoorClose", "smallExplosion", "largeExplosion", "explosionOffset", "smokeOffset",
        "underwaterSmokeOffset", "itemDrop", "itemThrow", "itemReload", "walkOffset", "flyingSound"];

    /// <summary>The battle's sounds and sprites that the rules set, by key (<see cref="BattleKeys"/>), before their mod's offset; the reference's default holds for one that is missing.</summary>
    public IReadOnlyDictionary<string, RuleIndexReference> BattleIndexes { get; init; } = ReadOnlyDictionary<string, RuleIndexReference>.Empty;

    /// <summary>The keys of the dogfights' sounds of <c>GEO.CAT</c>, which <see cref="Runtime.RuntimeInterfaceSounds"/> moves into their mod's range.</summary>
    internal static readonly string[] DogfightKeys = ["ufoFire", "ufoHit", "ufoCrash", "ufoExplode", "interceptorHit", "interceptorExplode"];

    /// <summary>The dogfights' sounds that the rules set, by key (<see cref="DogfightKeys"/>), before their mod's offset; the reference's default holds for one that is missing.</summary>
    public IReadOnlyDictionary<string, RuleIndexReference> DogfightSounds { get; init; } = ReadOnlyDictionary<string, RuleIndexReference>.Empty;
}
