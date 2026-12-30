using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// The sounds of <c>GEO.CAT</c> that belong to no rule of their own, moved into their mod's range: those of the <c>constants</c> section (<c>Mod::loadConstants</c>, with <c>Mod::resetGlobalStatics</c>'s defaults) and those that a dogfight starts with and a base is selected with.
/// </summary>
public sealed record RuntimeInterfaceSounds
{
    /// <summary>Mod::NO_SOUND.</summary>
    public const int None = -1;

    public static RuntimeInterfaceSounds Default { get; } = new();

    /// <summary>Mod::BUTTON_PRESS.</summary>
    public int ButtonPress { get; init; } = PresentationConstants.DefaultButtonPress;

    /// <summary>Mod::WINDOW_POPUP: the three sounds of a window that opens, of which one is drawn.</summary>
    public IReadOnlyList<int> WindowPopup { get; init; } = PresentationConstants.DefaultWindowPopup;

    public int UfoFire { get; init; } = 8;
    public int UfoHit { get; init; } = 12;
    public int UfoCrash { get; init; } = 10;
    public int UfoExplode { get; init; } = 11;
    public int InterceptorHit { get; init; } = 10;
    public int InterceptorExplode { get; init; } = 13;

    /// <summary>Mod::getStartDogfightSounds: a dogfight that starts plays one of them. They are offset as sounds of <c>BATTLE.CAT</c>, though they are played from <c>GEO.CAT</c>.</summary>
    public IReadOnlyList<int> DogfightStart { get; init; } = [];

    /// <summary>Mod::getSelectBaseSounds: the window of a base that is clicked on the globe opens with one of them. They have the offsets of <see cref="DogfightStart"/>.</summary>
    public IReadOnlyList<int> BaseSelect { get; init; } = [];

    /// <param name="constants">The rules' section.</param>
    /// <param name="dogfightStart">The sounds that a dogfight starts with, in their mod's range.</param>
    /// <param name="baseSelect">The sounds of a base that is selected, in their mod's range.</param>
    /// <param name="resolve">Moves the sound of a key into its mod's range.</param>
    internal static RuntimeInterfaceSounds Of(PresentationConstants constants, IReadOnlyList<int> dogfightStart, IReadOnlyList<int> baseSelect, Func<string, RuleIndexReference, int> resolve)
    {
        int Dogfight(string key, int value) => constants.DogfightSounds.TryGetValue(key, out var sound) ? resolve(key, sound) : value;
        return new RuntimeInterfaceSounds
        {
            ButtonPress = constants.ButtonPress is { } press ? resolve("buttonPress", press) : Default.ButtonPress,
            WindowPopup = Array.AsReadOnly(constants.WindowPopup.Select((sound, index) => sound is null ? Default.WindowPopup[index] : resolve("windowPopup", sound)).ToArray()),
            UfoFire = Dogfight("ufoFire", Default.UfoFire),
            UfoHit = Dogfight("ufoHit", Default.UfoHit),
            UfoCrash = Dogfight("ufoCrash", Default.UfoCrash),
            UfoExplode = Dogfight("ufoExplode", Default.UfoExplode),
            InterceptorHit = Dogfight("interceptorHit", Default.InterceptorHit),
            InterceptorExplode = Dogfight("interceptorExplode", Default.InterceptorExplode),
            DogfightStart = dogfightStart,
            BaseSelect = baseSelect,
        };
    }
}
