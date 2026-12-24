namespace Oxce.Mods.Rulesets.Runtime;

/// <summary>
/// What the battlescape's drawing reads of the rules: how things look, and nothing that a battle is decided by, so that the screens do not depend on the battle's rules.
/// </summary>
public sealed class RuntimeBattleLook
{
    private readonly RuntimeRuleCatalog _rules;
    private readonly RuntimePresentationContent _presentation;

    internal RuntimeBattleLook(RuntimeRuleCatalog rules, RuntimePresentationContent presentation) => (_rules, _presentation) = (rules, presentation);

    /// <summary>The battle's sprites and sounds of the <c>constants</c> section.</summary>
    public RuntimeBattlePresentation Constants => _rules.Battle.Presentation;

    /// <summary>An item's sprites and sounds.</summary>
    public RuntimeItemPresentation Item(string itemType) => _rules.BattleItem(itemType).Presentation;

    /// <summary>What a unit's drawing reads of the item in a hand.</summary>
    public RuntimeHeldItemLook HeldItem(string itemType)
    {
        var rule = _rules.Items.GetRequiredValue(itemType);
        return new(rule.Battle.Presentation.HandSprite, rule.TwoHanded, rule.Battle.Fixed, rule.Battle.Presentation.ShowsFixed);
    }

    /// <summary>What a unit's drawing reads of its armor.</summary>
    public RuntimeArmorLook Armor(string armorType)
    {
        var rule = _rules.Armors.GetRequiredValue(armorType);
        return new(rule.Battle.Presentation.SpriteSheet, rule.Battle.Presentation.ForcedTorso, rule.Script.DrawingRoutine, rule.Script.DeathFrames, rule.Script.DrawBubbles);
    }

    /// <summary>The image of the mark over the body of a unit that loses health (<c>Map::Map</c>): the environment's own, if it names one. <paramref name="enviroEffectsId"/> is empty for a battle without enviro effects.</summary>
    public string ShockMarkImage(string enviroEffectsId) => _rules.Battle.EnviroShockMarks.GetValueOrDefault(enviroEffectsId) ?? "FloorShockIndicator";

    /// <summary>MapDataSet::loadData's objects of a terrain's data set, with the rules' patch.</summary>
    public IReadOnlyList<RuntimeTerrainObject> TerrainObjects(string dataSet) => _presentation.LoadTerrainObjects(dataSet, _rules.Battle.McdPatches.GetValueOrDefault(dataSet));
}

/// <summary>An item in a hand: the first of its eight frames of <c>HANDOB.PCK</c>, and whether it takes both hands, is built in and is drawn although it is.</summary>
public sealed record RuntimeHeldItemLook(int HandSprite, bool TwoHanded, bool Fixed, bool ShowsFixed)
{
    /// <summary><c>getIfVisible</c> of <c>UnitSprite.cpp</c>.</summary>
    public bool IsDrawn => !Fixed || ShowsFixed;
}

/// <summary>An armor's sheet, the torso it forces (0 by gender, 1 always male, 2 always female), its drawing routine, the frames of its collapse and whether it breathes bubbles in the depths.</summary>
public sealed record RuntimeArmorLook(string SpriteSheet, int ForcedTorso, int DrawingRoutine, int DeathFrames, bool DrawBubbles);
