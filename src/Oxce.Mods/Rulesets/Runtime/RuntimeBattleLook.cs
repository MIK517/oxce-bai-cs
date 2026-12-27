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

    /// <summary>What a medikit's screen is drawn with.</summary>
    public RuntimeMedikitLook Medikit(string itemType) => _rules.BattleItem(itemType).MedikitLook;

    /// <summary>Whether an item is a grenade, a proximity grenade or a flare, whose priming has a key in the action menu.</summary>
    public bool IsThrownPrimed(string itemType) =>
        _rules.Items.GetRequiredValue(itemType).BattleType is RuntimeBattleItem.GrenadeBattleType or RuntimeBattleItem.ProximityGrenadeBattleType or RuntimeBattleItem.FlareBattleType;

    /// <summary>What a unit's drawing reads of the item in a hand.</summary>
    public RuntimeHeldItemLook HeldItem(string itemType)
    {
        var rule = _rules.Items.GetRequiredValue(itemType);
        return new(rule.Battle.Presentation.HandSprite, rule.TwoHanded, rule.Battle.Fixed, rule.Battle.Presentation.ShowsFixed);
    }

    /// <summary>What the panel reads of the item in a hand.</summary>
    public RuntimeHandItemLook HandItem(string itemType)
    {
        var rule = _rules.Items.GetRequiredValue(itemType);
        var battle = rule.Battle;
        return new(battle.Presentation.BigSprite, battle.InventoryWidth, battle.InventoryHeight, rule.TwoHanded, rule.BlockingBothHands, rule.BattleType == RuntimeBattleItem.MedikitBattleType,
            Array.AsReadOnly(AmmoShown(rule)))
        {
            ListOrder = rule.ListOrder,
            IsAmmo = rule.BattleType == RuntimeBattleItem.AmmoBattleType,
            IsBuiltInAndUseless = battle.Fixed && rule.BattleType == RuntimeBattleItem.NoneBattleType,
        };
    }

    /// <summary>The sections of an inventory where they are drawn, by the mod's list order (<c>Mod::getInvsList</c>).</summary>
    public IReadOnlyList<RuntimeInventorySectionLook> InventorySections => _sections ??= Array.AsReadOnly([.. _rules.Battle.Equipment.Inventories.Select(static section =>
        new RuntimeInventorySectionLook(section.Id, section.Type, section.X, section.Y, section.Slots))]);

    private IReadOnlyList<RuntimeInventorySectionLook>? _sections;

    /// <summary><c>Mod::getInventoryOverlapsPaperdoll</c>: a cell of a section lies on the paperdoll's place, or touches it, so that the paperdoll takes no clicks.</summary>
    public bool InventoryOverlapsPaperdoll => InventorySections.Any(static section => section.Cells.Any(cell =>
    {
        const int cellSize = 16, left = 60, top = 65, width = 40, height = 70;
        var (x, y) = (section.X + cell.X * cellSize, section.Y + cell.Y * cellSize);
        return left + width >= x && x + cellSize >= left && top + height >= y && y + cellSize >= top;
    }));

    /// <summary><c>Mod::getMaxDarknessToSeeUnits</c>: above it the shade of a battle counts as night.</summary>
    public int MaximumDarknessToSeeUnits => _rules.Campaign.MaximumDarknessToSeeUnits;

    /// <summary>How far right the alien's inventory has the paperdoll and the hands, and how much farther apart those of a big unit.</summary>
    public int AlienInventoryOffsetX => _rules.Campaign.AlienInventory.OffsetX;
    public int AlienInventoryOffsetBigUnit => _rules.Campaign.AlienInventory.OffsetBigUnit;

    /// <summary>The image of the mark in the inventory on the body of a unit that loses health (<c>Inventory::Inventory</c>): the environment's own, if it names one, which no mod may have.</summary>
    public string InventoryShockMarkImage(string enviroEffectsId) => _rules.Battle.EnviroInventoryShockMarks.GetValueOrDefault(enviroEffectsId) ?? "BigShockIndicator";

    /// <summary>BattleItem::BattleItem's <c>_ammoVisibility</c>: the slots of ammunition an action uses; of those that take none, the first alone, for an item with rounds of its own.</summary>
    private static bool[] AmmoShown(RuntimeItemRule rule)
    {
        var shown = new bool[rule.Battle.Combat.CompatibleAmmo.Count];
        if (rule.BattleType is not (RuntimeBattleItem.FirearmBattleType or RuntimeBattleItem.MeleeBattleType)) return shown;
        var own = rule.ClipSize > 0;
        for (var slot = 0; slot < shown.Length; slot++)
        {
            shown[slot] = rule.Battle.ActionAmmoSlots.Contains(slot);
            if (rule.Battle.Combat.CompatibleAmmo[slot].Count != 0) continue;
            shown[slot] &= own;
            if (shown[slot]) own = false;
        }
        return shown;
    }

    /// <summary>What the panel reads of a soldier's type.</summary>
    public RuntimeSoldierLook Soldier(string soldierType) => _rules.Soldiers.GetRequiredValue(soldierType).Look;

    /// <summary>The names of a soldier's images in an armor: the start of the name, or the layers by gender and look.</summary>
    public RuntimeAvatarLook Avatar(string armorType)
    {
        var look = _rules.Armors.GetRequiredValue(armorType).Battle.Presentation;
        return new(look.SpriteInventory, look.Layers);
    }

    /// <summary>The palettes that take another's colours in a battle with those enviro effects (empty for none), in their order.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> EnviroPalettes(string enviroEffectsId) => _rules.Battle.EnviroPalettes.GetValueOrDefault(enviroEffectsId) ?? [];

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

/// <summary>
/// An item in a hand of the panel: its frame of <c>BIGOBS.PCK</c> (-1 for none), its size in an inventory, whether it takes both hands and blocks both, whether it is a medikit, whose three
/// quantities are shown, and which slots' rounds are shown.
/// </summary>
public sealed record RuntimeHandItemLook(int BigSprite, int Width, int Height, bool TwoHanded, bool BlocksBothHands, bool IsMedikit, IReadOnlyList<bool> AmmoShown)
{
    /// <summary>Where the item comes among those on the ground (<c>listOrder</c>).</summary>
    public int ListOrder { get; init; }

    /// <summary>Whether it is ammunition (<c>BT_AMMO</c>).</summary>
    public bool IsAmmo { get; init; }

    /// <summary>A built-in item that nothing can be done with, which the inventory says nothing of (<c>Inventory::setMouseOverItem</c>).</summary>
    public bool IsBuiltInAndUseless { get; init; }
}

/// <summary>A section of an inventory where it is drawn on the screen of 320x200: its type (<see cref="RuntimeBattleInventory.Slot"/>, <see cref="RuntimeBattleInventory.Hand"/> or <see cref="RuntimeBattleInventory.Ground"/>) and the cells of a grid.</summary>
public sealed record RuntimeInventorySectionLook(string Id, int Type, int X, int Y, IReadOnlyList<RuntimeInventorySlot> Cells);

/// <summary>An armor's images of a soldier (<see cref="RuntimeArmorPresentation"/>).</summary>
public sealed record RuntimeAvatarLook(string Image, IReadOnlyDictionary<string, IReadOnlyList<string>>? Layers);

/// <summary>An armor's sheet, the torso it forces (0 by gender, 1 always male, 2 always female), its drawing routine, the frames of its collapse and whether it breathes bubbles in the depths.</summary>
public sealed record RuntimeArmorLook(string SpriteSheet, int ForcedTorso, int DrawingRoutine, int DeathFrames, bool DrawBubbles);
