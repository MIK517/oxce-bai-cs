using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.PersonnelTactical;
using Oxce.Mods.Rulesets.Presentation;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>The marks over an unconscious unit's body that a mod has an image for.</summary>
[Flags]
public enum RuntimeBodyMarks
{
    None = 0,
    Stunned = 1,
    Shocked = 2,
    Wounded = 4,
    Burning = 8,
}

/// <summary>
/// The battle's sounds and sprites of the <c>constants</c> section (<c>Mod::loadConstants</c>, with <c>Mod::resetGlobalStatics</c>'s defaults), moved into their mod's range. Sounds are of
/// <c>BATTLE.CAT</c> (-1 for none), <see cref="ExplosionSprite"/> is a frame of <c>X1.PCK</c> and the smoke's of <c>SMOKE.PCK</c>.
/// </summary>
public sealed record RuntimeBattlePresentation
{
    public static RuntimeBattlePresentation Default { get; } = new();

    public int DoorOpenSound { get; init; } = 3;
    public int SlidingDoorOpenSound { get; init; } = 20;
    public int SlidingDoorCloseSound { get; init; } = 21;
    public int SmallExplosionSound { get; init; } = 2;
    public int LargeExplosionSound { get; init; } = 5;
    public int ItemDropSound { get; init; } = 38;
    public int ItemThrowSound { get; init; } = 39;
    public int ItemReloadSound { get; init; } = 17;

    /// <summary>Mod::WALK_OFFSET: the first of the footsteps, two for each kind of ground.</summary>
    public int WalkSound { get; init; } = 22;
    public int FlyingSound { get; init; } = 15;

    /// <summary>The first sprite of a blast that no item set off.</summary>
    public int ExplosionSprite { get; init; }
    public int SmokeSprite { get; init; } = 8;
    public int UnderwaterSmokeSprite { get; init; }

    /// <summary>
    /// <c>Mod::EXTENDED_SMOKE_OFFSET</c>: 0 for three densities a frame apart, which share frames; 1 for the same three with four frames of their own each; any other number for as many densities as five points of
    /// smoke each make, with four frames each.
    /// </summary>
    public int ExtendedSmokeOffset { get; init; }

    /// <summary>The first of the four frames of <c>SMOKE.PCK</c> for a tile's smoke that does not burn (<c>Map::drawTerrain</c>); a fire's is 0.</summary>
    /// <param name="smoke">The tile's smoke, above 0.</param>
    /// <param name="depth">The battle's depth, 0 on the surface.</param>
    public int SmokeFrame(int smoke, int depth)
    {
        var density = (int)Math.Floor(smoke / 6.0 - 0.1);
        return (depth > 0 ? UnderwaterSmokeSprite : SmokeSprite) + ExtendedSmokeOffset switch
        {
            0 => density,
            1 => density * 4,
            _ => (smoke - 1) / 5 * 4,
        };
    }

    /// <summary>
    /// The marks of <c>Map::Map</c> that a mod gives an image (<c>FloorStunIndicator</c>, <c>FloorShockIndicator</c>, <c>FloorWoundIndicator</c>, <c>FloorBurnIndicator</c>, each a single image of
    /// <c>extraSprites</c>); the plain games have none. An environment's own <c>mapShockIndicator</c> is in <see cref="RuntimeBattleRules.EnviroShockMarks"/>.
    /// </summary>
    public RuntimeBodyMarks BodyMarks { get; init; }

    /// <summary>Whether <c>extraSprites</c> has a single image of the name, which <c>Mod::getSurface</c> then finds.</summary>
    internal static bool HasImage(PresentationSpecialRules? special, string name) =>
        special is not null && special.Sprites.TryGetValue(name, out var packs) && packs.Any(static pack => pack.SingleImage);

    internal static RuntimeBattlePresentation Of(PresentationSpecialRules? special, ResolvedResourceCatalog resources)
    {
        var constants = special?.Constants ?? PresentationConstants.Default;
        RuntimeBodyMarks Mark(string name, RuntimeBodyMarks mark) => HasImage(special, name) ? mark : RuntimeBodyMarks.None;
        int Sound(string key, int value) => constants.BattleIndexes.TryGetValue(key, out var index) ? RuntimeItemPresentation.Sound(index, resources) : value;
        int Sprite(string key, string set, int value) => constants.BattleIndexes.TryGetValue(key, out var index) ? RuntimeItemPresentation.Sprite(index, set, resources) : value;
        return new RuntimeBattlePresentation
        {
            DoorOpenSound = Sound("doorSound", Default.DoorOpenSound),
            SlidingDoorOpenSound = Sound("slidingDoorSound", Default.SlidingDoorOpenSound),
            SlidingDoorCloseSound = Sound("slidingDoorClose", Default.SlidingDoorCloseSound),
            SmallExplosionSound = Sound("smallExplosion", Default.SmallExplosionSound),
            LargeExplosionSound = Sound("largeExplosion", Default.LargeExplosionSound),
            ItemDropSound = Sound("itemDrop", Default.ItemDropSound),
            ItemThrowSound = Sound("itemThrow", Default.ItemThrowSound),
            ItemReloadSound = Sound("itemReload", Default.ItemReloadSound),
            WalkSound = Sound("walkOffset", Default.WalkSound),
            FlyingSound = Sound("flyingSound", Default.FlyingSound),
            ExplosionSprite = Sprite("explosionOffset", "X1.PCK", Default.ExplosionSprite),
            SmokeSprite = Sprite("smokeOffset", "SMOKE.PCK", Default.SmokeSprite),
            UnderwaterSmokeSprite = Sprite("underwaterSmokeOffset", "SMOKE.PCK", Default.UnderwaterSmokeSprite),
            ExtendedSmokeOffset = constants.ExtendedSmokeOffset,
            BodyMarks = Mark("FloorStunIndicator", RuntimeBodyMarks.Stunned) | Mark("FloorShockIndicator", RuntimeBodyMarks.Shocked) |
                Mark("FloorWoundIndicator", RuntimeBodyMarks.Wounded) | Mark("FloorBurnIndicator", RuntimeBodyMarks.Burning),
        };
    }
}

/// <summary>A rule's sounds by gender (<c>deathMale</c>, <c>deathFemale</c> and the others); one is drawn from the list.</summary>
public sealed record RuntimeSoundsByGender(IReadOnlyList<int> Male, IReadOnlyList<int> Female)
{
    public static RuntimeSoundsByGender None { get; } = new([], []);

    public IReadOnlyList<int> For(bool female) => female ? Female : Male;

    internal static RuntimeSoundsByGender Of(IReadOnlyDictionary<string, IReadOnlyList<RuleIndexReference>> lists, string key, ResolvedResourceCatalog resources) =>
        new(RuntimeItemPresentation.Sounds(lists[key + "Male"], resources), RuntimeItemPresentation.Sounds(lists[key + "Female"], resources));
}

/// <summary>
/// The keys of an armor rule that only the drawing and the sounds of a unit read (<c>Armor::load</c>): the sheet of its sprites, the torso its drawing routine uses (<c>forcedTorso</c>: 0 by
/// gender, 1 always male, 2 always female), its move sound (-1 for the unit's own or the tiles') and its death's, which replace the soldier's or unit's when there are any.
/// </summary>
public sealed record RuntimeArmorPresentation(string SpriteSheet, int ForcedTorso, int MoveSound, RuntimeSoundsByGender DeathSounds)
{
    public static RuntimeArmorPresentation Default { get; } = new("", 0, -1, RuntimeSoundsByGender.None);

    /// <summary>The unit's responses (<see cref="RuntimeUnitResponses"/>), each of which replaces the soldier's or unit's when there are any.</summary>
    public IReadOnlyList<RuntimeSoundsByGender> Responses { get; init; } = RuntimeUnitResponses.NoGenderLists;

    /// <summary>Armor::getSpriteInventory: the start of the name of the images of a soldier in the armor.</summary>
    public string SpriteInventory { get; init; } = "";

    /// <summary>Armor::getLayersDefinition when hasLayersDefinition: the images of a soldier, one above the other, by gender and look; null for an armor whose images are whole.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? Layers { get; init; }

    internal static RuntimeArmorPresentation Of(ArmorRule rule, ResolvedResourceCatalog resources) => new(rule.Strings["spriteSheet"], rule.Integers["forcedTorso"],
        RuntimeItemPresentation.Sound(rule.ResourceIndexes["moveSound"], resources), RuntimeSoundsByGender.Of(rule.ResourceIndexLists, "death", resources))
    {
        Responses = RuntimeUnitResponses.ByGender(rule.ResourceIndexLists, resources),
        SpriteInventory = rule.Strings["spriteInv"],
        Layers = rule.Strings["layersDefaultPrefix"].Length == 0 ? null
            : rule.LayerDefinitions.Keys.ToDictionary(static version => version, rule.EffectiveLayers, StringComparer.Ordinal).AsReadOnly(),
    };
}

/// <summary>
/// What the battle's panel reads of a soldier's type (<c>RuleSoldier</c>): the first frames of the rank in <c>SMOKE.PCK</c> and in <c>TinyRanks</c>, the frame of <c>SPICONS.DAT</c> of the skills'
/// button, the armor whose images the avatar is cut from (empty for the soldier's own), the avatar's place in them, and whether the inventory names the type before the armor (<c>showTypeInInventory</c>).
/// </summary>
public sealed record RuntimeSoldierLook(int RankSprite, int TinyRankSprite, int SkillIconSprite, string AvatarArmor, int AvatarX, int AvatarY, bool ShowsType = false)
{
    internal static RuntimeSoldierLook Default { get; } = new(20, 0, 1, "", 67, 48);

    internal static RuntimeSoldierLook Of(SoldierRule rule, ResolvedResourceCatalog resources) => new(RuntimeItemPresentation.Sprite(rule.Sprites["rankBattleSprite"], "SMOKE.PCK", resources),
        RuntimeItemPresentation.Sprite(rule.Sprites["rankTinySprite"], "TinyRanks", resources), RuntimeItemPresentation.Sprite(rule.Sprites["skillIconSprite"], "SPICONS.DAT", resources),
        rule.Strings["armorForAvatar"], rule.Integers["avatarOffsetX"], rule.Integers["avatarOffsetY"], rule.Booleans["showTypeInInventory"]);
}
