using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>The campaign's equipment layouts and the soldier's personal one, by keys and windows, and the window of links to them.</summary>
public sealed partial class InventoryState
{
    /// <summary>The campaign's layout that <see cref="Init"/> puts on the unit (<c>_globalLayoutIndex</c>).</summary>
    private int? _layoutToLoad;

    /// <summary>The number key pressed last (<c>_prev_key</c>, 0 for none) and how often again since (<c>_key_repeats</c>).</summary>
    private int _numberKey, _numberKeyRepeats;

    private void ForgetNumberKey() => (_numberKey, _numberKeyRepeats) = (0, 0);

    /// <summary>
    /// InventoryState::btnGlobalEquipmentLayoutClick: 1 to 9 and 0 for the tenth load one of the campaign's first ten layouts, and the same key again that of the next ten; with Ctrl what the unit carries
    /// is saved as one of the first ten, which keeps its name and loses its armor.
    /// </summary>
    private void UseNumberKey(int key, bool saves)
    {
        if (_inBattle || Items.HeldItem is not null) return;
        _numberKeyRepeats = key == _numberKey && !saves ? _numberKeyRepeats + 1 : 0;
        _numberKey = key;
        var index = 10 * _numberKeyRepeats + (key == '0' ? 10 : key - '0') - 1;
        if (index >= Context.Ui.EquipmentLayoutsShown) return;
        if (saves)
        {
            ForgetNumberKey();
            SaveLayout(index, null, withArmor: false);
        }
        else
        {
            _layoutToLoad = index;
            Init();
        }
        Items.SoundDrop();
    }

    /// <summary>InventoryState::saveGlobalLayout; without a name the layout keeps its own.</summary>
    /// <returns>Whether the host heard of it: false while it runs another player's command, so that the save can be tried again.</returns>
    private bool SaveLayout(int index, string? name, bool withArmor)
    {
        if (Items.View is not { } view || Refused(new SaveGlobalInventoryLayout(view.UnitId, index, name, withArmor)) is not { } blocked) return true;
        ShowRefusal(blocked);
        return blocked.Code != SessionReasons.CommandRunning;
    }

    private CampaignActionBlocked? Refused(ICampaignCommand command) => _battle.Commands.Execute(command).Events.OfType<CampaignActionBlocked>().FirstOrDefault();

    /// <summary>InventoryState::btnInventoryLoadClick.</summary>
    private void OpenLoad()
    {
        if (_inBattle || Items.HeldItem is not null || _battle.Queries.QueryGlobalInventoryLayouts() is not { } layouts) return;
        _battle.Screens.Push(new InventoryLoadState(Context, layouts, index => _layoutToLoad = index));
    }

    /// <summary>InventoryState::btnInventorySaveClick, also during the mission.</summary>
    private void OpenSave()
    {
        if (Items.HeldItem is not null || _battle.Queries.QueryGlobalInventoryLayouts() is not { } layouts) return;
        _battle.Screens.Push(new InventorySaveState(Context, layouts, SaveLayout));
    }

    /// <summary>InventoryState::btnCreatePersonalTemplateClick; nothing for a unit that is no soldier.</summary>
    private void SavePersonal()
    {
        if (_inBattle || SoldierUnit() is not { } unit) return;
        if (Refused(new SavePersonalInventoryLayout(unit, Context.Ui.PersonalLayoutWithArmor)) is { } blocked)
        {
            ShowRefusal(blocked);
            return;
        }
        Items.ShowWarning(Tr("STR_PERSONAL_EQUIPMENT_SAVED").Text);
        Items.SoundDrop();
    }

    /// <summary>InventoryState::btnApplyPersonalTemplateClick: without a layout too the ground is arranged and the sound heard.</summary>
    private void LoadPersonal()
    {
        if (_inBattle || SoldierUnit() is null) return;
        if (!Change(static unit => new LoadPersonalInventoryLayout(unit)))
        {
            Items.ArrangeGround();
            RefreshPointer();
        }
        Items.SoundDrop();
    }

    /// <summary>InventoryState::btnShowPersonalTemplateClick, also during the mission.</summary>
    private void ShowPersonal()
    {
        if (SoldierUnit() is not { } unit || _battle.Queries.QueryPersonalInventoryLayout(unit) is not { } layout) return;
        _battle.Screens.Push(new InventoryPersonalState(Context, layout, type => (_sprites.HandItem(type).ListOrder, _sprites.HandItem(type).IsAmmo)));
    }

    /// <summary>The unit shown when it is a soldier and the pointer holds nothing.</summary>
    private int? SoldierUnit() => Items.HeldItem is null && Items.View is { } view && _battle.Queries.QueryUnitInfo(view.UnitId)?.Soldier is not null ? view.UnitId : null;

    /// <summary>InventoryState::btnLinksClick: with an item held it is another way to the item's article.</summary>
    private void OpenLinks()
    {
        if (Items.HeldItem is not null)
        {
            Items.ShowWarning(BattleViewModel.UfopaediaCode);
            return;
        }
        var links = new InventoryLinks(OpenSave, OpenLoad, SavePersonal, LoadPersonal, () => Refuse(NotesCode), () => Refuse(BattleViewModel.UfopaediaCode), AutoEquip);
        _battle.Screens.Push(new ExtendedInventoryLinksState(Context, links, _battle.Model.Overview?.Depth ?? 0, inBase: false, beforeMission: !_inBattle));
    }
}
