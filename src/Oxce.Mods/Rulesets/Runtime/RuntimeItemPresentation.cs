using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.Items;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// An animation of an item rule: its first frame in the set (-1 for none) and how many frames it has (<c>hitAnimFrames</c> and the others; 0 or less is the kind of animation's own number,
/// <c>Explosion::animate</c>).
/// </summary>
public readonly record struct RuntimeItemAnimation(int Sprite, int Frames)
{
    public static RuntimeItemAnimation None { get; } = new(-1, -1);
}

/// <summary>What a projectile leaves behind it (<c>RuleItem::getVaporColor</c>, <c>getVaporDensity</c>, <c>getVaporProbability</c>): the colour (an index of the transparency tables, -1 for none), the particles of a cloud and the chance in percent of one at each voxel.</summary>
public readonly record struct RuntimeItemVapor(int Color, int Density, int Probability)
{
    public static RuntimeItemVapor None { get; } = new(-1, 0, 15);
}

/// <summary>
/// The keys of an item rule that only its drawing and its sounds read (<c>RuleItem::load</c>), with every index moved into its mod's range as <c>Mod::loadOffsetNode</c> does. Sprites are frames
/// of <c>Projectiles</c> (or <c>UnderwaterProjectiles</c>, by the battle's depth), <c>SMOKE.PCK</c> (<c>X1.PCK</c> for a blast) and <c>HIT.PCK</c>; sounds are of <c>BATTLE.CAT</c>.
/// A list of sounds is what one is drawn from (<c>getRandomSound</c>); an empty list and -1 are no sound.
/// </summary>
public sealed record RuntimeItemPresentation
{
    public static RuntimeItemPresentation Default { get; } = new();

    /// <summary>RuleItem::getFloorSprite: the frame of <c>FLOOROB.PCK</c> that the item lies on a floor with, -1 for none.</summary>
    public int FloorSprite { get; init; } = -1;

    /// <summary>RuleItem::getHandSprite: the first of the eight frames of <c>HANDOB.PCK</c>, one for each direction, that a unit holds the item with.</summary>
    public int HandSprite { get; init; } = 120;

    /// <summary>RuleItem::getBigSprite: the frame of <c>BIGOBS.PCK</c> that the item is shown with in a hand of the panel and in an inventory, -1 for none.</summary>
    public int BigSprite { get; init; } = -1;

    /// <summary>RuleItem::getSpecialIconSprite: the frame of <c>SPICONS.DAT</c> of the special weapon's button, -1 for none.</summary>
    public int SpecialIconSprite { get; init; } = -1;

    /// <summary>RuleItem::getFixedShow (<c>fixedWeaponShow</c>): a built-in weapon is drawn in the hand.</summary>
    public bool ShowsFixed { get; init; }

    /// <summary>RuleItem::isHiddenOnMinimap (<c>hiddenOnMinimap</c>): the minimap does not show it on the ground.</summary>
    public bool HiddenOnMinimap { get; init; }

    /// <summary>RuleItem::getPrimeActionMessage and getUnprimeActionMessage: what the battlescape says of an item that was primed or unprimed.</summary>
    public string PrimedMessage { get; init; } = "STR_GRENADE_IS_ACTIVATED";
    public string UnprimedMessage { get; init; } = "STR_GRENADE_IS_DEACTIVATED";

    /// <summary>RuleItem::getBulletSprite: the first of the 35 particle frames of the bullet, -1 for none.</summary>
    public int BulletSprite { get; init; } = -1;

    /// <summary>RuleItem::getPowerForAnimation: the power a blast is drawn and heard with, 0 or less for its own.</summary>
    public int PowerForAnimation { get; init; }

    /// <summary>RuleItem::getBulletSpeed, added to <c>Options::battleFireSpeed</c>, and getExplosionSpeed.</summary>
    public int BulletSpeed { get; init; }
    public int ExplosionSpeed { get; init; }

    /// <summary>The vapour in the depths and at the surface (<see cref="VaporAt"/>).</summary>
    public RuntimeItemVapor Vapor { get; init; } = RuntimeItemVapor.None;
    public RuntimeItemVapor VaporSurface { get; init; } = RuntimeItemVapor.None;

    /// <summary>The vapour in a battle at that depth (0 is the surface).</summary>
    public RuntimeItemVapor VaporAt(int depth) => depth == 0 ? VaporSurface : Vapor;

    public RuntimeItemAnimation Hit { get; init; } = new(0, -1);
    public RuntimeItemAnimation HitMiss { get; init; } = RuntimeItemAnimation.None;
    public RuntimeItemAnimation Melee { get; init; } = new(0, -1);
    public RuntimeItemAnimation MeleeMiss { get; init; } = RuntimeItemAnimation.None;
    public RuntimeItemAnimation Psi { get; init; } = RuntimeItemAnimation.None;
    public RuntimeItemAnimation PsiMiss { get; init; } = RuntimeItemAnimation.None;

    public IReadOnlyList<int> ReloadSounds { get; init; } = [];
    public IReadOnlyList<int> FireSounds { get; init; } = [];
    public IReadOnlyList<int> HitSounds { get; init; } = [];
    public IReadOnlyList<int> HitMissSounds { get; init; } = [];

    /// <summary>RuleItem::getMeleeSound draws from these, and gives sound 39 when the list is empty (<see cref="DefaultMeleeSound"/>).</summary>
    public IReadOnlyList<int> MeleeSounds { get; init; } = [];
    public IReadOnlyList<int> MeleeHitSounds { get; init; } = [];
    public IReadOnlyList<int> MeleeMissSounds { get; init; } = [];
    public IReadOnlyList<int> PsiSounds { get; init; } = [];
    public IReadOnlyList<int> PsiMissSounds { get; init; } = [];
    public IReadOnlyList<int> ExplosionHitSounds { get; init; } = [];
    public IReadOnlyList<int> PrimeSounds { get; init; } = [];
    public IReadOnlyList<int> UnprimeSounds { get; init; } = [];

    public const int DefaultMeleeSound = 39;

    /// <summary>The particle frames of one bullet (<c>Map::BULLET_SPRITES</c>): <c>bulletSprite</c> counts bullets, the set counts frames.</summary>
    public const int BulletFrames = 35;

    /// <summary><c>ModTransparencySizeReduction</c>: a mod's range of transparency tables is this much smaller than its range of sprites.</summary>
    private const int TransparencyReduction = 100;

    internal static RuntimeItemPresentation Of(ItemRule rule, ResolvedResourceCatalog resources)
    {
        var values = rule.Values;
        RuntimeItemAnimation Animation(string set, string sprite, string frames) => new(Sprite(rule.ResourceIndexes[sprite], set, resources), values.GetInteger(frames));
        RuntimeItemVapor VaporOf(string suffix) => new(Transparency(rule.ResourceIndexes["vaporColor" + suffix], resources), values.GetInteger("vaporDensity" + suffix),
            values.GetInteger("vaporProbability" + suffix));
        IReadOnlyList<int> Sounds(string key) => RuntimeItemPresentation.Sounds(rule.ResourceIndexLists[key], resources);
        return new RuntimeItemPresentation
        {
            FloorSprite = Sprite(rule.ResourceIndexes["floorSprite"], "FLOOROB.PCK", resources),
            HandSprite = Sprite(rule.ResourceIndexes["handSprite"], "HANDOB.PCK", resources),
            BigSprite = Sprite(rule.ResourceIndexes["bigSprite"], "BIGOBS.PCK", resources),
            SpecialIconSprite = Sprite(rule.ResourceIndexes["specialIconSprite"], "SPICONS.DAT", resources),
            ShowsFixed = values.Boolean("fixedWeaponShow"),
            HiddenOnMinimap = values.Boolean("hiddenOnMinimap"),
            PrimedMessage = values.GetString("primeActionMessage"),
            UnprimedMessage = values.GetString("unprimeActionMessage"),
            BulletSprite = Sprite(rule.ResourceIndexes["bulletSprite"], "Projectiles", resources, BulletFrames),
            BulletSpeed = values.GetInteger("bulletSpeed"),
            ExplosionSpeed = values.GetInteger("explosionSpeed"),
            PowerForAnimation = values.GetInteger("powerForAnimation"),
            Vapor = VaporOf(""),
            VaporSurface = VaporOf("Surface"),
            Hit = Animation("SMOKE.PCK", "hitAnimation", "hitAnimFrames"),
            HitMiss = Animation("SMOKE.PCK", "hitMissAnimation", "hitMissAnimFrames"),
            Melee = Animation("HIT.PCK", "meleeAnimation", "meleeAnimFrames"),
            MeleeMiss = Animation("HIT.PCK", "meleeMissAnimation", "meleeMissAnimFrames"),
            Psi = Animation("HIT.PCK", "psiAnimation", "psiAnimFrames"),
            PsiMiss = Animation("HIT.PCK", "psiMissAnimation", "psiMissAnimFrames"),
            ReloadSounds = Sounds("reloadSound"),
            FireSounds = Sounds("fireSound"),
            HitSounds = Sounds("hitSound"),
            HitMissSounds = Sounds("hitMissSound"),
            MeleeSounds = Sounds("meleeSound"),
            MeleeHitSounds = Sounds("meleeHitSound"),
            MeleeMissSounds = Sounds("meleeMissSound"),
            PsiSounds = Sounds("psiSound"),
            PsiMissSounds = Sounds("psiMissSound"),
            ExplosionHitSounds = Sounds("explosionHitSound"),
            PrimeSounds = Sounds("primeSound"),
            UnprimeSounds = Sounds("unprimeSound"),
        };
    }

    /// <summary>Mod::loadSoundOffset into <c>BATTLE.CAT</c>: an index at or above the set's shared sounds is moved into the declaring mod's range, whether or not the mod supplies the sound.</summary>
    internal static int Sound(RuleIndexReference reference, ResolvedResourceCatalog resources) =>
        Offset(reference, 1, resources.SharedSoundCounts.GetValueOrDefault("BATTLE.CAT"), 1, resources);

    /// <summary>The same for a sound of <c>GEO.CAT</c>, with the limits of <c>Mod::loadOffsetNode</c>, which the battle's sounds and the sprites go without (ADR 0039).</summary>
    /// <exception cref="InvalidDataException">No such mod is loaded, or the index is below -1 or past the mod's size.</exception>
    internal static int GeoSound(RuleIndexReference reference, ResolvedResourceCatalog resources)
    {
        // An unknown mod is an error whatever the index is.
        _ = resources.IndexOffset(reference);
        if (reference.Index < -1) throw new InvalidDataException($"The sound index {reference.Index} has an incorrect value in the set 'GEO.CAT'.");
        // An index equal to the size passes, as it does in the reference.
        var limit = resources.IndexLimit(reference);
        return reference.Index <= limit ? Offset(reference, 1, resources.SharedSoundCounts.GetValueOrDefault("GEO.CAT"), 1, resources) : throw new InvalidDataException($"The sound index {reference.Index} exceeds the mod's size limit {limit} in the set 'GEO.CAT'.");
    }

    /// <summary>The same for a rule's list of sounds.</summary>
    internal static IReadOnlyList<int> Sounds(IReadOnlyList<RuleIndexReference> references, ResolvedResourceCatalog resources) =>
        references.Count == 0 ? [] : Array.AsReadOnly(references.Select(sound => Sound(sound, resources)).ToArray());

    /// <summary>Mod::loadSpriteOffset: the same for a frame of a set, whose index may count groups of <paramref name="multiplier"/> frames.</summary>
    internal static int Sprite(RuleIndexReference reference, string set, ResolvedResourceCatalog resources, int multiplier = 1) =>
        Offset(reference, multiplier, ResourceDescriptorResolver.SharedFrames(resources.SharedSpriteCounts, set), 1, resources);

    /// <summary>Mod::loadTransparencyOffset: no table is shared, and a mod's range is a hundredth of its range of sprites.</summary>
    private static int Transparency(RuleIndexReference reference, ResolvedResourceCatalog resources) => Offset(reference, 1, 0, TransparencyReduction, resources);

    /// <summary>The end of Mod::loadOffsetNode; an index below 0 (<c>NO_SURFACE</c>, <c>NO_SOUND</c>) stays.</summary>
    private static int Offset(RuleIndexReference reference, int multiplier, int shared, int reduction, ResolvedResourceCatalog resources)
    {
        // An unknown mod is an error whatever the index is.
        var offset = resources.IndexOffset(reference);
        if (reference.Index < 0) return reference.Index;
        var index = (long)reference.Index * multiplier;
        if (index >= shared) index += offset / reduction;
        return index <= int.MaxValue ? (int)index : throw new InvalidDataException($"The sprite or sound index {reference.Index} is too large.");
    }
}
