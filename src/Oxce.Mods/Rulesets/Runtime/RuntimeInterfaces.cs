using System.Collections.Frozen;
using System.Collections.Immutable;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// One element of an interface rule (RuleInterface.h <c>Element</c>). A value the rule leaves out is
/// <see langword="null"/> where the reference keeps <c>INT_MAX</c>, and <c>State::add</c> then keeps the widget's own.
/// </summary>
public sealed record RuntimeInterfaceElement(
    int? X,
    int? Y,
    int? Width,
    int? Height,
    int? Color,
    int? Color2,
    int? Border,
    int Custom,
    bool TftdMode)
{
    internal static RuntimeInterfaceElement From(InterfaceElement element) => new(
        Set(element.X), Set(element.Y), Set(element.Width), Set(element.Height),
        Set(element.Color), Set(element.Color2), Set(element.Border), element.Custom, element.TftdMode);

    private static int? Set(int value) => value == int.MaxValue ? null : value;
}

/// <summary>An <c>interfaces</c> rule as the screens read it (RuleInterface.cpp).</summary>
public sealed class RuntimeInterface
{
    internal RuntimeInterface(string id, InterfaceRule rule, int sound)
    {
        Id = id;
        Palette = rule.Palette;
        Parent = rule.Parent;
        BackgroundImage = rule.BackgroundImage;
        AlternateBackgroundImage = rule.AlternateBackgroundImage;
        UpgradedBackgroundImages = [.. rule.UpgradedBackgroundImages];
        Music = rule.Music;
        Sound = sound;
        Elements = rule.Elements.ToFrozenDictionary(static pair => pair.Key,
            static pair => RuntimeInterfaceElement.From(pair.Value), StringComparer.Ordinal);
    }

    public string Id { get; }
    public string Palette { get; }
    public string Parent { get; }
    public string BackgroundImage { get; }

    /// <summary>The background of the battlescape theme (<c>getAltBackgroundImage</c>).</summary>
    public string AlternateBackgroundImage { get; }

    /// <summary>Research and image pairs, tried in order by <see cref="GetBackgroundImage"/>.</summary>
    public ImmutableArray<KeyValuePair<string, string>> UpgradedBackgroundImages { get; }

    /// <summary>RuleInterface::getMusic: what <c>State::init</c> plays, empty for none.</summary>
    public string Music { get; }

    /// <summary>
    /// RuleInterface::getSound: the sound of <c>GEO.CAT</c> that the screen opens with in place of the popup's, in its mod's range;
    /// <see cref="RuntimeInterfaceSounds.None"/> for a rule without one.
    /// </summary>
    public int Sound { get; }

    public FrozenDictionary<string, RuntimeInterfaceElement> Elements { get; }

    /// <summary>RuleInterface::getElementOptional.</summary>
    public RuntimeInterfaceElement? TryGetElement(string id) =>
        Elements.TryGetValue(id, out var element) ? element : null;

    /// <summary>RuleInterface::getElement: a missing element is the reference's exception.</summary>
    public RuntimeInterfaceElement GetElement(string id) =>
        TryGetElement(id) ?? throw new InvalidOperationException($"Missing interface Element '{id}' in '{Id}'");

    /// <summary>
    /// RuleInterface::getBackgroundImage: with a saved game, the first upgrade whose research is done; otherwise
    /// the rule's image. <paramref name="isResearched"/> is <see langword="null"/> without a saved game and answers
    /// <see langword="false"/> for a research the rules do not define.
    /// </summary>
    public string GetBackgroundImage(Func<string, bool>? isResearched)
    {
        if (isResearched is not null)
        {
            foreach (var (research, image) in UpgradedBackgroundImages)
            {
                if (isResearched(research)) return image;
            }
        }
        return BackgroundImage;
    }
}
