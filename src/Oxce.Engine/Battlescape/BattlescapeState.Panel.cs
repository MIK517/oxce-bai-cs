using System.Globalization;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

public sealed partial class BattlescapeState
{
    private const int NoUnit = -1;
    private const int MoraleMaximum = 100;
    private const string LeftHandSection = "STR_LEFT_HAND";
    private const string RightHandSection = "STR_RIGHT_HAND";

    /// <summary>RuleSoldier::LookVariantBits.</summary>
    private const int LookVariantBits = 6;

    private const int AvatarWidth = 26;
    private const int AvatarHeight = 23;

    /// <summary>BattlescapeState::drawItem's <c>Pulsate</c>: the shades of the mark on a primed grenade.</summary>
    private static ReadOnlySpan<byte> PrimedPulse => [0, 1, 2, 3, 4, 3, 2, 1];

    /// <summary>What the panel was last drawn from: the unit, the battle's events and the options.</summary>
    private (int Unit, long Events, int Options)? _shown;

    /// <summary>Whether the host answered then: while it runs a command it does not.</summary>
    private bool _answered;

    private BattleUnitInfo? _info;
    private string _currentTooltip = "";
    private bool _blinkSkips;
    private int _blink;

    private BattlePresentationModel Model => Map.Model;

    /// <summary>
    /// BattlescapeGame::playableUnitSelected: the selected unit on its side's own turn, null for none. The debug mode's play of the other sides is Phase 8 branch 11's.
    /// </summary>
    private BattleUnitView? PlayableUnit => Model.Side == Model.Viewer.Faction && Model.Units.TryGetValue(Model.Screen.SelectedUnitId, out var unit) ? unit : null;

    /// <summary>BattlescapeState::allowButtons: on the player's own turn, while the host runs no command and the screen shows none.</summary>
    private bool AllowsButtons => Model.Side == Model.Viewer.Faction && !IsBusy;

    /// <summary>
    /// Shows what the model and the host say now, when the selection, the battle or the options changed since. While the host runs a command it answers nothing: the panel keeps
    /// the last answer of the same unit and asks again after.
    /// </summary>
    public void Refresh()
    {
        var wanted = (Model.Screen.SelectedUnitId, Model.EventRevision, Context.Ui.Revision);
        // What the rules have done already is not told before it is shown.
        var answered = !_queries.Busy && (_info is null || !IsBehind);
        if (_shown == wanted && (_answered || !answered)) return;
        if (_info?.UnitId != wanted.SelectedUnitId) _info = null;
        if (answered && PlayableUnit is { } unit && _queries.QueryUnitInfo(unit.Id) is { } info) _info = info;
        UpdateSoldierInfo();
        if (_queries.QuerySelection() is { } selection) ShowReserve(selection);
        (_shown, _answered) = (wanted, answered);
    }

    /// <summary>BattlescapeState::updateSoldierInfo.</summary>
    private void UpdateSoldierInfo()
    {
        var unit = PlayableUnit;
        var playable = unit is not null;
        foreach (var surface in new Surface?[] { Rank, RankTiny, TimeUnits, TimeUnitsBar, Energy, EnergyBar, Health, HealthBar, Morale, MoraleBar, ManaBar, LeftHand.Picture, RightHand.Picture })
            surface?.SetVisible(playable);
        DrawHands();
        ShowKneeling(unit is { Kneeled: true });
        ShowSpecialButtons(playable ? _info : null);
        ShowVisibleUnits(playable ? _info : null);
        if (unit is null)
        {
            UnitName.SetText("");
            return;
        }
        UnitName.SetText(_info is null ? "" : _info.NameId.Length != 0 ? Tr(_info.NameId).Text : _info.Name);
        if (_info is { Soldier: { } soldier }) DrawSoldier(soldier);
        else
        {
            // Also of a unit of which nothing is known yet, instead of the last one's.
            Rank.Buffer?.Clear();
            RankTiny.Buffer?.Clear();
        }
        // Only a unit of another side has no numbers.
        if (unit.Values is not { } values) return;
        Show(TimeUnits, TimeUnitsBar, values.TimeUnits, _info?.MaxTimeUnits);
        Show(Energy, EnergyBar, values.Energy, _info?.MaxEnergy);
        Show(Health, HealthBar, values.Health, _info?.MaxHealth);
        HealthBar.SetValue2(values.Stun);
        Show(Morale, MoraleBar, values.Morale, MoraleMaximum);
        if (ManaBar is not null) Show(null, ManaBar, values.Mana, _info?.MaxMana);

        static void Show(NumberText? number, Bar bar, int value, int? maximum)
        {
            number?.SetValue(unchecked((uint)value));
            bar.SetMax(maximum ?? value);
            bar.SetValue(value);
        }
    }

    /// <summary>The rank, or a soldier's face over the mod's background with the small rank before the name.</summary>
    private void DrawSoldier(BattleSoldierLook soldier)
    {
        var type = _sprites.Soldier(soldier.SoldierType);
        if (_sprites.FindPanel("AvatarBackground") is not { } background)
        {
            if (_sprites.Set("SMOKE.PCK").Frame(type.RankSprite + soldier.Rank) is { } rank) Rank.Buffer?.BlitShaded(rank, 0, 0, 0);
            return;
        }
        if (_sprites.Set("TinyRanks").Frame(type.TinyRankSprite + soldier.Rank) is { } tiny) RankTiny.Buffer?.BlitShaded(tiny, 0, 0, 0);
        Rank.Buffer?.BlitShaded(background, 0, 0, 0);
        var armor = type.AvatarArmor.Length != 0 ? type.AvatarArmor : soldier.Armor;
        foreach (var image in AvatarImages(_sprites.Avatar(armor), armor, soldier))
            Rank.Buffer?.BlitShaded(image, -type.AvatarX, -type.AvatarY, 0, new SurfaceRegion(0, 0, AvatarWidth, AvatarHeight));
    }

    /// <summary>Soldier::getArmorLayers, or the image by the gender and the look, then by the armor alone.</summary>
    private IEnumerable<IndexedSurface> AvatarImages(RuntimeAvatarLook look, string armor, BattleSoldierLook soldier)
    {
        var gender = soldier.Female ? "F" : "M";
        // The variant's highest bits count first: what a mod has no image for falls back to fewer of them.
        var faces = Enumerable.Range(0, LookVariantBits + 1).Select(bits => string.Create(CultureInfo.InvariantCulture, $"{gender}{soldier.Look + (soldier.LookVariant & ((1 << LookVariantBits) - 1 >> bits)) * 4}"));
        if (look.Layers is { } layers)
        {
            var found = faces.Append(gender + "0").FirstOrDefault(layers.ContainsKey) ?? throw new InvalidOperationException($"Layered armor sprite definition ({armor}) not found!");
            return layers[found].Select(_sprites.Panel);
        }
        return [faces.Select(face => _sprites.FindPanel($"{look.Image}{face}.SPK")).FirstOrDefault(static image => image is not null) ?? _sprites.FindPanel(look.Image + ".SPK") ?? _sprites.Panel(look.Image)];
    }

    /// <summary>BattlescapeState::toggleKneelButton.</summary>
    private void ShowKneeling(bool kneeled)
    {
        if (KneelButton.TftdMode) KneelButton.Toggle(kneeled);
        else DrawOn(KneelButton, "KneelButton", kneeled ? 1 : 0);
    }

    /// <summary>BattlescapeState::updateUiButton and resetUiButton: the special weapon's, the skills' and the psi amplifier's button from the right, those that the unit has.</summary>
    private void ShowSpecialButtons(BattleUnitInfo? info)
    {
        foreach (var button in new[] { PsiButton, SkillsButton, SpecialButton })
        {
            button.SetVisible(false);
            button.SetX(_specialPositions[0]);
        }
        if (info is null) return;
        var shown = 0;
        if (info.SpecialIconItem is { } item) Show(SpecialButton, _sprites.SpecialIcon(item.ItemType));
        if (info is { HasSkills: true, Soldier: { } soldier }) Show(SkillsButton, _sprites.Soldier(soldier.SoldierType).SkillIconSprite);
        if (info.PsiButton is not null) Show(PsiButton, 1);

        void Show(BattlescapeButton button, int frame)
        {
            DrawOn(button, "SPICONS.DAT", frame);
            button.SetVisible(true);
            button.SetX(_specialPositions[shown++]);
        }
    }

    /// <summary>The pressed ones of the reserve buttons.</summary>
    private void ShowReserve(BattleSelectionView selection)
    {
        var button = selection.TimeUnitReserve switch
        {
            BattleReserveKind.SnapShot => ReserveSnapButton,
            BattleReserveKind.AimedShot => ReserveAimedButton,
            BattleReserveKind.AutoShot => ReserveAutoButton,
            _ => ReserveNoneButton,
        };
        if (!ReferenceEquals(_reserve.Selected, button))
        {
            _reserve.Selected?.Toggle(false);
            _reserve.Selected = button;
        }
        button.SetGroup(_reserve);
        ReserveKneelButton.Toggle(selection.KneelReserved);
    }

    /// <summary>BattlescapeState::drawHandsItems.</summary>
    private void DrawHands()
    {
        var unit = PlayableUnit;
        var (left, right) = (Item(unit?.LeftHand), Item(unit?.RightHand));
        // A special weapon that is used with an empty hand is shown in one of them, the left one before the right.
        if (unit is not null && _info?.ShownEmptyHandItem is { } empty)
        {
            if (left is null) left = (empty.ItemId, empty.ItemType);
            else right ??= (empty.ItemId, empty.ItemType);
        }
        var reacts = unit is null ? "" : _info?.PreferredHandForReactions ?? "";
        LeftHand.Draw(left, reacts == LeftHandSection, unit is not null && _info is { LeftHandDisabledForReactions: true });
        RightHand.Draw(right, reacts == RightHandSection, unit is not null && _info is { RightHandDisabledForReactions: true });

        static (int Id, string Type)? Item(BattleHeldItemView? held) => held is null ? null : (held.ItemId, held.ItemType);
    }

    private int? HeldItem(bool right) => (right ? PlayableUnit?.RightHand : PlayableUnit?.LeftHand)?.ItemId;

    /// <summary>BattlescapeState::blinkHealthBar: at every second step the bar of a unit with a fatal wound takes the next of four shades.</summary>
    private void BlinkHealthBar()
    {
        _blinkSkips = !_blinkSkips;
        if (!_blinkSkips || PlayableUnit is not { } unit) return;
        _blink = (_blink + 1) % 4;
        var color = unit.Values is { } values && IsWounded(values.FatalWounds) ? unchecked((byte)(_healthColor + _blink)) : _healthColor;
        if (HealthBar.Color != color) HealthBar.SetColor(color);

        // By index, as an enumerator would allocate at every step.
        static bool IsWounded(IReadOnlyList<int> wounds)
        {
            for (var part = 0; part < wounds.Count; part++)
                if (wounds[part] > 0) return true;
            return false;
        }
    }

    /// <summary>BattlescapeState::warning, by the string's ID.</summary>
    public void Warn(string id) => Warning.ShowMessage(Tr(id).Text);

    /// <summary>BattlescapeState::warningRaw, and with <paramref name="longer"/> warningLongRaw.</summary>
    public void WarnRaw(string message, bool longer = false) => Warning.ShowMessage(message, longer ? 8 : 2);

    /// <summary>The button says what it does while the pointer is on it: txtTooltipIn, or <paramref name="show"/>, and txtTooltipOut.</summary>
    private void Explain(InteractiveSurface surface, string tooltip, Action<InteractiveSurface>? show = null)
    {
        surface.Tooltip = tooltip;
        surface.OnMouseIn(_ =>
        {
            if (AllowsButtons && Context.Ui.BattleTooltips) (show ?? ShowTooltip)(surface);
        });
        surface.OnMouseOut(_ =>
        {
            Tooltip.SetColor(_tooltipColor);
            if (AllowsButtons && Context.Ui.BattleTooltips && _currentTooltip == surface.Tooltip) Tooltip.SetText("");
        });
    }

    private void ShowTooltip(InteractiveSurface surface) => ShowTooltip(surface, "");

    private void ShowTooltip(InteractiveSurface surface, string more)
    {
        _currentTooltip = surface.Tooltip;
        Tooltip.SetText(Tr(_currentTooltip).Text + more);
    }

    /// <summary>BattlescapeState::txtTooltipInEndTurn: with the turn and its limit.</summary>
    private void ShowTurnTooltip(InteractiveSurface surface) =>
        ShowTooltip(surface, string.Create(CultureInfo.InvariantCulture, $" {Model.Turn}{(Model.TurnLimit > 0 ? $"/{Model.TurnLimit}" : "")}"));

    /// <summary>BattlescapeState::txtTooltipInExtra: a medikit says whom it would treat, in the colour of the side.</summary>
    private void ShowItemTooltip(InteractiveSurface surface, int? itemId)
    {
        if (PlayableUnit is not { } unit || itemId is not { } item || _queries.QueryMedikitAim(unit.Id, item) is not { } aim)
        {
            ShowTooltip(surface);
            return;
        }
        var (color, text) = aim switch
        {
            { Self: true } => (_medikitBlue, "STR_TARGET_YOURSELF"),
            { Side: BattleFaction.Hostile } => (_medikitRed, "STR_TARGET_ENEMY"),
            { Side: BattleFaction.Neutral } => (_medikitOrange, "STR_TARGET_NEUTRAL"),
            _ => (_medikitGreen, "STR_TARGET_FRIEND"),
        };
        Tooltip.SetColor(color);
        ShowTooltip(surface, Tr(text).Text + (aim.OnGround ? Tr("STR_TARGET_ON_THE_GROUND").Text : ""));
    }

    /// <summary>A hand of the panel: the item's picture, which is a button, with its numbers.</summary>
    public sealed class HandPanel
    {
        private const int CellSize = 16;
        private const int CellsAcross = 2;
        private const int CellsDown = 3;
        private const int MarkX = 28;

        /// <summary>The frame of <c>SCANG.DAT</c> of a red dot, and of the mark of the hand that reacts.</summary>
        private const int Dot = 6;
        private const int Reacting = 0;

        // blitNShade's newBaseColor 32: a group beyond the palette's 16, which a byte cuts to the last.
        private const int DisabledFuseGroup = 15;

        private readonly BattlescapeState _state;

        internal HandPanel(BattlescapeState state, int x, int y, bool right)
        {
            _state = state;
            Picture = new InteractiveSurface(CellsAcross * CellSize, CellsDown * CellSize, x, y + 4);
            Ammo = [.. Enumerable.Range(0, AmmoSlots).Select(slot => Number(30, x, y + 4 + 6 * slot, 999))];
            Medikit = [.. Enumerable.Range(0, MedikitSlots).Select(slot => Number(30, x + 1, y + 32 + 7 * slot, 999))];
            TwoHanded = Number(10, x + 28, y + 46, 2);
            IsRight = right;

            static NumberText Number(int width, int left, int top, uint value)
            {
                var number = new NumberText(width, 5, left, top);
                number.SetValue(value);
                return number;
            }
        }

        public bool IsRight { get; }
        public InteractiveSurface Picture { get; }

        /// <summary>The rounds by ammunition slot.</summary>
        public IReadOnlyList<NumberText> Ammo { get; }

        /// <summary>A medikit's painkillers, stimulants and healing.</summary>
        public IReadOnlyList<NumberText> Medikit { get; }

        /// <summary>A 2 on an item for two hands.</summary>
        public NumberText TwoHanded { get; }

        /// <summary>BattlescapeState::drawItem.</summary>
        public void Draw((int Id, string Type)? item, bool reacts, bool never)
        {
            var sprites = _state._sprites;
            if (Picture.Buffer is not { } picture) return;
            picture.Clear();
            for (var slot = 0; slot < Ammo.Count; slot++) Ammo[slot].SetVisible(false);
            for (var slot = 0; slot < Medikit.Count; slot++) Medikit[slot].SetVisible(false);
            TwoHanded.SetVisible(false);
            if (item is { } held) DrawItem(picture, held.Id, held.Type);
            if (reacts) Mark("reactionIndicator", Reacting);
            if (never) Mark("noReactionIndicator", Dot);

            void Mark(string image, int frame)
            {
                if (sprites.FindPanel(image) is { } own) picture.BlitShaded(own, 0, 0, 0);
                else picture.BlitShaded(ScannerFrame(frame), MarkX, 0, 0);
            }
        }

        private void DrawItem(IndexedSurface picture, int id, string type)
        {
            var look = _state._sprites.HandItem(type);
            var view = _state.Model.Items.GetValueOrDefault(id);
            var frame = _state.Map.AnimationFrame;
            var (x, y) = ((CellsAcross - look.Width) * CellSize / 2, (CellsDown - look.Height) * CellSize / 2);
            if (Sprite(look, id, type, frame) is { } sprite)
                ItemSprite.Blit(picture, sprite, x, y, new SurfaceRegion(0, 0, picture.Width, picture.Height), _state._scene.ItemColors(id, type, (int)DrawnPart.ItemInventory, frame, 0));
            TwoHanded.SetVisible(look.TwoHanded);
            TwoHanded.SetColor(look.BlocksBothHands ? _state._twoHandedRed : _state._twoHandedGreen);
            if (view?.Values is { } values)
            {
                for (var slot = 0; slot < Ammo.Count; slot++)
                {
                    if (!look.AmmoShown[slot] || Rounds(values, id, slot) is not { } rounds) continue;
                    Show(Ammo[slot], rounds);
                }
                if (look.IsMedikit)
                {
                    Show(Medikit[0], values.PainKillerQuantity);
                    Show(Medikit[1], values.StimulantQuantity);
                    Show(Medikit[2], values.HealQuantity);
                }
            }
            if (view is { Primed: true }) picture.BlitShaded(ScannerFrame(Dot), x, y, PrimedPulse[frame % PrimedPulse.Length], replacementColorGroup: view.FuseEnabled ? -1 : DisabledFuseGroup);

            static void Show(NumberText number, int value)
            {
                number.SetVisible(true);
                number.SetValue(unchecked((uint)value));
            }
        }

        /// <summary>The rounds in a slot, 0 for an empty one.</summary>
        private int? Rounds(BattleItemValues values, int id, int slot)
        {
            var ammo = slot < values.AmmoItemIds.Count ? values.AmmoItemIds[slot] : NoUnit;
            return ammo < 0 ? 0 : ammo == id ? values.AmmoQuantity : _state.Model.Items.GetValueOrDefault(ammo)?.Values?.AmmoQuantity;
        }

        /// <summary>BattleItem::getBigSprite: the rule's own frame where the script's does not exist.</summary>
        private IndexedSurface? Sprite(RuntimeHandItemLook look, int id, string type, int frame)
        {
            if (look.BigSprite == -1) return null;
            var set = _state._sprites.Set("BIGOBS.PCK");
            var usual = set.Frame(look.BigSprite) ?? throw new InvalidOperationException($"Image missing in 'BIGOBS.PCK' for item '{type}'");
            return set.Frame(_state._scene.ItemSprite(id, type, look.BigSprite, 0, (int)DrawnPart.ItemInventory, frame, 0)) ?? usual;
        }

        private IndexedSurface ScannerFrame(int frame) => _state._sprites.Set("SCANG.DAT").Frame(frame) ?? throw new InvalidOperationException($"Image {frame} missing in 'SCANG.DAT'");
    }
}
