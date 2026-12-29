using System.Collections.Frozen;
using System.Collections.ObjectModel;
using Oxce.Mods.Resources;
using Oxce.Mods.Rulesets.MissionEvents;
using Oxce.Mods.Rulesets.Presentation;
using Oxce.Mods.Rulesets.TerrainDeployment;

namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// The rule families only the battlescape reads (Phase 7, ADR 0038), linked as one group by <see cref="Link"/>, apart
/// from the strategic families. Terrain files (MCD, MAP, RMP) load when a battle needs them, as
/// <c>MapDataSet::loadData</c> and <c>BattlescapeGenerator::loadMAP</c> do.
/// </summary>
public sealed class RuntimeBattleRules
{
    private RuntimeBattleRules(IReadOnlyList<string> terrainOrder, IReadOnlyDictionary<string, RuntimeTerrain> terrains,
        IReadOnlyDictionary<string, RuntimeMcdPatch> mcdPatches, IReadOnlyDictionary<string, RuntimeMapScript> mapScripts)
    {
        TerrainOrder = terrainOrder;
        Terrains = terrains;
        McdPatches = mcdPatches;
        MapScripts = mapScripts;
    }

    public static RuntimeBattleRules Empty { get; } = new(Array.AsReadOnly(Array.Empty<string>()),
        new ReadOnlyDictionary<string, RuntimeTerrain>(new Dictionary<string, RuntimeTerrain>(StringComparer.Ordinal)),
        new ReadOnlyDictionary<string, RuntimeMcdPatch>(new Dictionary<string, RuntimeMcdPatch>(StringComparer.Ordinal)),
        new ReadOnlyDictionary<string, RuntimeMapScript>(new Dictionary<string, RuntimeMapScript>(StringComparer.Ordinal)));

    /// <summary>Mod::getTerrainList: terrain IDs in rule order (the first is the generator's last resort).</summary>
    public IReadOnlyList<string> TerrainOrder { get; }

    public IReadOnlyDictionary<string, RuntimeTerrain> Terrains { get; }

    /// <summary>Mod::getMCDPatch, by map data set name.</summary>
    public IReadOnlyDictionary<string, RuntimeMcdPatch> McdPatches { get; }

    /// <summary>Mod::getMapScript, by ID.</summary>
    public IReadOnlyDictionary<string, RuntimeMapScript> MapScripts { get; }

    /// <summary>RuleEnviroEffects::getArmorTransformation sources and targets, by enviro effects ID.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> EnviroArmorTransformations { get; private init; } =
        new ReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>(new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal));

    /// <summary>
    /// RuleEnviroEffects::getEnvironmetalCondition's <c>globalChance</c> for STR_FRIENDLY, STR_HOSTILE and STR_NEUTRAL (100
    /// for a faction without a condition), by enviro effects ID.
    /// </summary>
    public IReadOnlyDictionary<string, RuntimeEnviroChances> EnviroGlobalChances { get; private init; } =
        new ReadOnlyDictionary<string, RuntimeEnviroChances>(new Dictionary<string, RuntimeEnviroChances>(StringComparer.Ordinal));

    /// <summary>RuleEnviroEffects::getEnvironmetalCondition for STR_FRIENDLY, STR_HOSTILE and STR_NEUTRAL (a faction without one has no chance per turn), by enviro effects ID.</summary>
    public IReadOnlyDictionary<string, RuntimeEnviroConditions> EnviroConditions { get; private init; } =
        new ReadOnlyDictionary<string, RuntimeEnviroConditions>(new Dictionary<string, RuntimeEnviroConditions>(StringComparer.Ordinal));

    /// <summary>RuleEnviroEffects::getMapBackgroundColor (15 unless the rule sets it) by enviro effects ID.</summary>
    public IReadOnlyDictionary<string, int> EnviroMapBackgroundColors { get; private init; } =
        new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(StringComparer.Ordinal));

    /// <summary>The enviro effects in whose battles the night vision does not go on by itself (<c>ignoreAutoNightVisionUserSetting</c>).</summary>
    public IReadOnlyList<string> EnviroWithoutAutoNightVision { get; private init; } = [];

    /// <summary>The enviro effects with a <c>mapShockIndicator</c>, which takes the place of <c>FloorShockIndicator</c> in their battles, and the image it names, null where no mod has it.</summary>
    public IReadOnlyDictionary<string, string?> EnviroShockMarks { get; private init; } = new ReadOnlyDictionary<string, string?>(new Dictionary<string, string?>(StringComparer.Ordinal));

    /// <summary>RuleEnviroEffects::getInventoryShockIndicator (<c>inventoryShockIndicator</c>), by enviro effects ID, of those that name an image; it takes the place of <c>BigShockIndicator</c>, also where no mod has it.</summary>
    public IReadOnlyDictionary<string, string> EnviroInventoryShockMarks { get; private init; } = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>RuleEnviroEffects::getPaletteTransformations (<c>paletteTransformations</c>), by enviro effects ID: the palettes that take another's colours in the battle, in the order they do.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<KeyValuePair<string, string>>> EnviroPalettes { get; private init; } =
        new ReadOnlyDictionary<string, IReadOnlyList<KeyValuePair<string, string>>>(new Dictionary<string, IReadOnlyList<KeyValuePair<string, string>>>(StringComparer.Ordinal));

    /// <summary>The Ufopaedia's articles that a research opens or closes (<c>ArticleDefinition::_requires</c>, <c>disabledBy</c>), by their ID. One that is not here is open from the start, or does not exist.</summary>
    public IReadOnlyDictionary<string, RuntimeArticleResearch> ArticleResearch { get; private init; } =
        new ReadOnlyDictionary<string, RuntimeArticleResearch>(new Dictionary<string, RuntimeArticleResearch>(StringComparer.Ordinal));

    /// <summary>The IDs of the Ufopaedia's articles (<c>Mod::getUfopaediaArticle</c>).</summary>
    public IReadOnlySet<string> Articles { get; private init; } = FrozenSet<string>.Empty;

    /// <summary>The articles that the Ufopaedia lists, which are those of every section but <c>STR_NOT_AVAILABLE</c>.</summary>
    public IReadOnlyList<RuntimeListedArticle> ListedArticles { get; private init; } = [];

    /// <summary>The rules the battle reads when it equips units.</summary>
    public RuntimeBattleEquipment Equipment { get; private init; } = RuntimeBattleEquipment.Empty;

    /// <summary>The sounds and sprites of the <c>constants</c> section.</summary>
    public RuntimeBattlePresentation Presentation { get; private init; } = RuntimeBattlePresentation.Default;

    /// <summary>The sounds with which the units answer the player.</summary>
    public RuntimeUnitResponses Responses { get; private init; } = RuntimeUnitResponses.None;

    internal static RuntimeBattleRules Link(TerrainDeploymentRuleCatalog content, ResolvedResourceCatalog resources,
        RuntimeBattleEquipment? equipment = null, PresentationSpecialRules? special = null, IReadOnlyDictionary<string, UfopaediaArticleRule>? articles = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(resources);
        var terrains = new Dictionary<string, RuntimeTerrain>(StringComparer.Ordinal);
        foreach (var rule in content.Terrains.Rules) terrains.Add(rule.Id, Terrain(rule.Id, rule.Value, resources));
        var patches = new Dictionary<string, RuntimeMcdPatch>(StringComparer.Ordinal);
        foreach (var (id, patch) in content.McdPatches) patches.Add(id, new RuntimeMcdPatch(List(patch.Entries.Select(static entry =>
            new RuntimeMcdPatchEntry(entry.Index, Map(entry.Integers), Map(entry.Booleans), entry.Lofts is null ? null : List(entry.Lofts))))));
        var scripts = content.MapScripts.ToDictionary(static pair => pair.Key, static pair => RuntimeMapScriptProjection.Project(pair.Value),
            StringComparer.Ordinal);
        var enviro = content.EnviroEffects.Rules.ToDictionary(static rule => rule.Id,
            static rule => (IReadOnlyDictionary<string, string>)Map(rule.Value.ArmorTransformations), StringComparer.Ordinal);
        return new(List(content.Terrains.Rules.Select(static rule => rule.Id)),
            new ReadOnlyDictionary<string, RuntimeTerrain>(terrains), new ReadOnlyDictionary<string, RuntimeMcdPatch>(patches),
            new ReadOnlyDictionary<string, RuntimeMapScript>(scripts))
        {
            EnviroArmorTransformations = new ReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>(enviro),
            EnviroGlobalChances = new ReadOnlyDictionary<string, RuntimeEnviroChances>(content.EnviroEffects.Rules.ToDictionary(
                static rule => rule.Id, static rule => new RuntimeEnviroChances(Chance(rule.Value, "STR_FRIENDLY"),
                    Chance(rule.Value, "STR_HOSTILE"), Chance(rule.Value, "STR_NEUTRAL")), StringComparer.Ordinal)),
            EnviroConditions = new ReadOnlyDictionary<string, RuntimeEnviroConditions>(content.EnviroEffects.Rules.ToDictionary(
                static rule => rule.Id, static rule => new RuntimeEnviroConditions(Condition(rule.Value, "STR_FRIENDLY"),
                    Condition(rule.Value, "STR_HOSTILE"), Condition(rule.Value, "STR_NEUTRAL")), StringComparer.Ordinal)),
            EnviroMapBackgroundColors = new ReadOnlyDictionary<string, int>(content.EnviroEffects.Rules.ToDictionary(
                static rule => rule.Id, static rule => rule.Value.MapBackgroundColor, StringComparer.Ordinal)),
            EnviroWithoutAutoNightVision = List(content.EnviroEffects.Rules.Where(static rule => rule.Value.IgnoreAutoNightVisionUserSetting).Select(static rule => rule.Id)),
            EnviroShockMarks = new ReadOnlyDictionary<string, string?>(content.EnviroEffects.Rules.Where(static rule => rule.Value.MapShockIndicator.Length != 0).ToDictionary(
                static rule => rule.Id, rule => RuntimeBattlePresentation.HasImage(special, rule.Value.MapShockIndicator) ? rule.Value.MapShockIndicator : null, StringComparer.Ordinal)),
            EnviroInventoryShockMarks = Map(content.EnviroEffects.Rules.Where(static rule => rule.Value.InventoryShockIndicator.Length != 0).ToDictionary(
                static rule => rule.Id, static rule => rule.Value.InventoryShockIndicator, StringComparer.Ordinal)),
            EnviroPalettes = new ReadOnlyDictionary<string, IReadOnlyList<KeyValuePair<string, string>>>(content.EnviroEffects.Rules.Where(static rule => rule.Value.PaletteTransformations.Count != 0).ToDictionary(
                static rule => rule.Id, static rule => (IReadOnlyList<KeyValuePair<string, string>>)List(rule.Value.PaletteTransformations.OrderBy(static change => change.Key, StringComparer.Ordinal)), StringComparer.Ordinal)),
            ArticleResearch = new ReadOnlyDictionary<string, RuntimeArticleResearch>((articles ?? new Dictionary<string, UfopaediaArticleRule>())
                .Where(static article => article.Value.Requires.Count + article.Value.DisabledBy.Count != 0).ToDictionary(
                    static article => article.Key, static article => new RuntimeArticleResearch(List(article.Value.Requires), List(article.Value.DisabledBy)), StringComparer.Ordinal)),
            Articles = (articles?.Keys ?? []).ToFrozenSet(StringComparer.Ordinal),
            ListedArticles = List((articles ?? new Dictionary<string, UfopaediaArticleRule>()).Where(static article => article.Value.Section != "STR_NOT_AVAILABLE").Select(static article =>
                new RuntimeListedArticle(article.Key, List(article.Value.Requires),
                    !article.Value.HiddenCommendation ? null : article.Value.Section == "STR_COMMENDATIONS_UC" ? article.Value.Pages[0].Title : ""))),
            Equipment = equipment ?? RuntimeBattleEquipment.Empty,
            Presentation = RuntimeBattlePresentation.Of(special, resources),
            Responses = RuntimeUnitResponses.Of(special, resources),
        };
    }

    private static RuntimeEnviroCondition Condition(EnviroEffectsRule rule, string faction) =>
        rule.EnvironmentalConditions.TryGetValue(faction, out var condition)
            ? new(condition.ChancePerTurn, condition.FirstTurn, condition.LastTurn, condition.WeaponOrAmmo, condition.Side, condition.BodyPart) { Message = condition.Message, Color = condition.Color }
            : RuntimeEnviroCondition.None;

    private static int Chance(EnviroEffectsRule rule, string faction) =>
        rule.EnvironmentalConditions.TryGetValue(faction, out var condition) ? condition.GlobalChance : 100;

    /// <summary>A craft's or UFO's own terrain, projected like the terrains section's.</summary>
    internal static RuntimeTerrain? Inline(InlineTerrainRule? rule, ResolvedResourceCatalog resources) =>
        rule is null ? null : Terrain(rule.Name, rule.Rule, resources);

    private static RuntimeTerrain Terrain(string id, TerrainRule rule, ResolvedResourceCatalog resources) => new(id, List(rule.MapDataSets),
        List(rule.MapBlocks.Select(static block => new RuntimeMapBlock(block.Name, block.Width, block.Length, block.Height,
            List(block.Groups), List(block.RevealedFloors), List(block.CraftInventoryTile))
        {
            Items = RuntimeMapBlockItems.Read(block.Items, block.FuseTimers, block.RandomizedItems, block.ExtendedItems, out var invalid)
                ?? RuntimeMapBlockItems.None,
            ItemsInvalid = invalid,
        })),
        rule.EnviroEffects, List(rule.CivilianTypes), rule.MinimumDepth, rule.MaximumDepth, rule.MapScript, List(rule.MapScripts))
    {
        Music = List(rule.Music),
        Ambience = Sound(rule.Ambience, resources),
        AmbientVolume = rule.AmbientVolume,
        RandomAmbience = List(rule.RandomAmbience.Select(reference => Sound(reference, resources))),
        MinimumAmbienceDelay = rule.MinimumAmbienceDelay,
        MaximumAmbienceDelay = rule.MaximumAmbienceDelay,
    };

    /// <summary>
    /// Mod::loadSoundOffset into BATTLE.CAT (loadOffsetNode): an index at or above the set's shared sounds is offset into
    /// the declaring mod's range, whether or not the mod supplies that sound; a shared index and -1 (Mod::NO_SOUND) stay.
    /// </summary>
    private static int Sound(RuleIndexReference reference, ResolvedResourceCatalog resources) =>
        RuntimeItemPresentation.Sound(reference, resources);

    private static ReadOnlyCollection<T> List<T>(IEnumerable<T> source) => Array.AsReadOnly(source.ToArray());

    private static ReadOnlyDictionary<string, T> Map<T>(IReadOnlyDictionary<string, T> source) =>
        new(source.ToDictionary(static pair => pair.Key, static pair => pair.Value, StringComparer.Ordinal));
}

/// <summary>RuleTerrain as the battle generator reads it (sprites stay with presentation).</summary>
public sealed record RuntimeTerrain(
    string Id,
    IReadOnlyList<string> MapDataSets,
    IReadOnlyList<RuntimeMapBlock> MapBlocks,
    string EnviroEffects,
    IReadOnlyList<string> CivilianTypes,
    int MinimumDepth,
    int MaximumDepth,
    string MapScript,
    IReadOnlyList<string> MapScripts)
{
    /// <summary>RuleTerrain <c>music</c>: the battle picks one when its deployment has none (BattlescapeGenerator::setMusic).</summary>
    public IReadOnlyList<string> Music { get; init; } = [];

    /// <summary>
    /// RuleTerrain <c>ambience</c> (a BATTLE.CAT sound, -1 for none), <c>ambientVolume</c>, <c>ambienceRandom</c> and
    /// <c>ambienceRandomDelay</c>, which generateMap copies to the battle.
    /// </summary>
    public int Ambience { get; init; } = -1;
    public double AmbientVolume { get; init; } = 0.5;
    public IReadOnlyList<int> RandomAmbience { get; init; } = [];
    public int MinimumAmbienceDelay { get; init; } = 20;
    public int MaximumAmbienceDelay { get; init; } = 60;
}

/// <summary>The environmental conditions' global chances per faction (EnvironmentalCondition::globalChance).</summary>
public readonly record struct RuntimeEnviroChances(int Friendly, int Hostile, int Neutral);

/// <summary>An environmental condition's per-turn damage (EnvironmentalCondition: chance, turn range, the weapon or ammunition whose damage it deals, the side and body part, -1 for random).</summary>
public sealed record RuntimeEnviroCondition(int ChancePerTurn, int FirstTurn, int LastTurn, string WeaponOrAmmo, int Side, int BodyPart)
{
    /// <summary>The next-turn screen's message key and its colour (the rule's <c>message</c> and <c>color</c>, default 29).</summary>
    public string Message { get; init; } = "";

    public int Color { get; init; } = 29;

    /// <summary>EnvironmentalCondition's defaults: no chance per turn.</summary>
    public static RuntimeEnviroCondition None { get; } = new(0, 1, 1000, "", -1, -1);
}

/// <summary>The friendly, hostile and neutral environmental conditions of an enviro effects rule.</summary>
public sealed record RuntimeEnviroConditions(RuntimeEnviroCondition Friendly, RuntimeEnviroCondition Hostile, RuntimeEnviroCondition Neutral);

/// <summary>MapBlock: size (the MAP header's height replaces <see cref="Height"/> when loaded), groups and revealed floors.</summary>
public sealed record RuntimeMapBlock(
    string Name,
    int Width,
    int Length,
    int Height,
    IReadOnlyList<int> Groups,
    IReadOnlyList<int> RevealedFloors,
    IReadOnlyList<int> CraftInventoryTile)
{
    /// <summary>The items the block places when it is loaded.</summary>
    public RuntimeMapBlockItems Items { get; init; } = RuntimeMapBlockItems.None;

    /// <summary>Why the block's item nodes are unusable (the reference fails to load them), or null.</summary>
    public string? ItemsInvalid { get; init; }
}

/// <summary>MCDPatch: entries in rule order.</summary>
public sealed record RuntimeMcdPatch(IReadOnlyList<RuntimeMcdPatchEntry> Entries);

/// <summary>One MCDPatch data entry: the integer and boolean properties it sets and its LOFTS, if any.</summary>
public sealed record RuntimeMcdPatchEntry(
    ulong Index,
    IReadOnlyDictionary<string, int> Integers,
    IReadOnlyDictionary<string, bool> Booleans,
    IReadOnlyList<int>? Lofts);

/// <summary>An article that the Ufopaedia lists.</summary>
/// <param name="HiddenMedal">For a <c>hiddenCommendation</c> the medal that shows the article once a soldier has it, "" outside the medals' section, where none does; null for an article that is not hidden.</param>
public sealed record RuntimeListedArticle(string Id, IReadOnlyList<string> Requires, string? HiddenMedal);

/// <summary>What research an article of the Ufopaedia needs, and which closes it once all of it is done.</summary>
public sealed record RuntimeArticleResearch(IReadOnlyList<string> Requires, IReadOnlyList<string> DisabledBy)
{
    /// <summary><c>Ufopaedia::isArticleAvailable</c>. The debug mode has all research but the one that closes an article.</summary>
    public bool IsOpen(Func<string, bool> isResearched, bool debugMode)
    {
        ArgumentNullException.ThrowIfNull(isResearched);
        return !(DisabledBy.Count != 0 && DisabledBy.All(isResearched)) && (debugMode || Requires.All(isResearched));
    }
}
