using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>
/// The reference's <c>Inventory</c> (Inventory.cpp): a unit's sections with what it carries and what lies at its feet, drawn from the host's view, with the item that the pointer holds and a line for what
/// cannot be done. What is where, what a move costs and which items make one pile is the host's word; the ground's layout is the client's (<see cref="InventoryGround"/>).
/// </summary>
public sealed partial class Inventory : InteractiveSurface
{
    /// <summary>The milliseconds between two steps of the animation.</summary>
    public const int AnimationInterval = 100;

    private const int CellSize = BigItemSprite.CellSize;
    private const int HandWidth = BigItemSprite.HandCellsAcross * CellSize, HandHeight = BigItemSprite.HandCellsDown * CellSize;

    private readonly ScreenContext _context;
    private readonly BattleSprites _sprites;
    private readonly BattlePresentationModel _model;
    private readonly Scene _scene;
    private readonly BigItemSprite _items;
    private readonly IReadOnlyList<RuntimeInventorySectionLook> _sections;

    /// <summary>The sections by their ID, the order in which <c>Mod::getInventories</c> has them.</summary>
    private readonly RuntimeInventorySectionLook[] _sectionsById;
    private readonly RuntimeInventorySectionLook _groundSection;
    private readonly Surface _grid, _itemLayer, _numbers, _labels, _selection;
    private readonly Text _label;
    private readonly NumberText _number = new(15, 15) { Bordered = true };
    private readonly NumberText _twoHanded = new(10, 5);
    private readonly WarningMessage _warning;
    private readonly WidgetTimer _animationTimer;
    private readonly Action _animate;
    private readonly byte _twoHandedRed, _twoHandedGreen, _gridColor, _stackColor, _woundColor;
    private readonly IndexedSurface? _stunned, _wounded, _burning, _shocked;
    private readonly HashSet<(int X, int Y)> _drawn = [];
    private RuntimeLanguage? _language;
    private string _search = "";
    private int _frame;

    /// <summary>Where the pointer was last on the surface.</summary>
    private (int X, int Y) _pointer;

    /// <summary>The place whose pile has the held item in its number again, since the ground was arranged while it was held; null for none.</summary>
    private (int X, int Y)? _countedAgain;

    /// <param name="context">The application's context.</param>
    /// <param name="sprites">The battle's sprites.</param>
    /// <param name="scripts">The content's presentation scripts.</param>
    /// <param name="model">The battle as the player is shown it.</param>
    /// <param name="width">The size.</param>
    /// <param name="height">The size.</param>
    /// <param name="x">The position.</param>
    /// <param name="y">The position.</param>
    public Inventory(ScreenContext context, BattleSprites sprites, IBattlePresentationScripts scripts, BattlePresentationModel model, int width, int height, int x = 0, int y = 0)
        : base(width, height, x, y)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _sprites = sprites ?? throw new ArgumentNullException(nameof(sprites));
        _model = model ?? throw new ArgumentNullException(nameof(model));
        ArgumentNullException.ThrowIfNull(scripts);
        _scene = new Scene(model);
        _items = new BigItemSprite(sprites, scripts.Over(_scene));
        _sections = sprites.InventorySections;
        _sectionsById = [.. _sections.OrderBy(static section => section.Id, StringComparer.Ordinal)];
        _groundSection = _sections.FirstOrDefault(static section => section.Id == "STR_GROUND") ?? throw new InvalidOperationException("The mod has no inventory section STR_GROUND.");
        Ground = new InventoryGround((ScreenContext.OriginalWidth - _groundSection.X) / CellSize, (ScreenContext.OriginalHeight - _groundSection.Y) / CellSize);

        (_twoHandedRed, _twoHandedGreen) = (Color("battlescape", "twoHandedRed"), Color("battlescape", "twoHandedGreen"));
        var stack = Element("inventory", "numStack");
        (_gridColor, _stackColor, _woundColor) = (Color("inventory", "grid"), ByteOf(stack.Color), ByteOf(stack.Color2));
        (_grid, _itemLayer, _numbers, _labels) = (new Surface(width, height), new Surface(width, height), new Surface(width, height), new Surface(width, height));
        _selection = new Surface(HandWidth, HandHeight, x, y);
        _twoHanded.SetValue(2);
        _label = new Text(90, 9);
        _label.SetColor(Color("inventory", "textSlots"));
        _label.SetHighContrast(true);
        _warning = new WarningMessage(224, 24, 48, 176, () => _context.Clock());
        var warning = Element("battlescape", "warning");
        _warning.SetColor(ByteOf(warning.Color2));
        _warning.SetTextColor(ByteOf(warning.Color));
        (_stunned, _wounded, _burning) = (sprites.FindPanel("BigStunIndicator"), sprites.FindPanel("BigWoundIndicator"), sprites.FindPanel("BigBurnIndicator"));
        _shocked = sprites.FindPanel(sprites.InventoryShockMark(model.EnviroEffectsId));
        _animate = Animate;
        _animationTimer = new WidgetTimer(AnimationInterval, () => _context.Clock());
        _animationTimer.Start();
        DrawGrid();
        Invalidate();

        RuntimeInterfaceElement Element(string category, string id) => context.Content.GetInterface(category).GetElement(id);
        byte Color(string category, string id) => ByteOf(Element(category, id).Color);
        static byte ByteOf(int? color) => unchecked((byte)(color ?? int.MaxValue));
    }

    /// <summary>What is shown, or null for nobody's inventory.</summary>
    public BattleInventoryView? View { get; private set; }

    /// <summary>Where the items on the ground lie, and which page of it is shown.</summary>
    public InventoryGround Ground { get; }

    /// <summary>The item that the pointer holds (<c>getSelectedItem</c>), which is drawn at the pointer and nowhere else.</summary>
    public BattleInventoryItemView? HeldItem { get; private set; }

    /// <summary>The item under the pointer (<c>getMouseOverItem</c>).</summary>
    public BattleInventoryItemView? HoveredItem { get; private set; }

    /// <summary>The line for what cannot be done.</summary>
    public string Warning => _warning.Visible ? _warning.Content : "";

    /// <summary>The animation's step: the battle's own in a running battle (<c>_tu</c>), before it a count of the inventory's.</summary>
    public int AnimationFrame => View is { ChargesTimeUnits: true } ? _model.Screen.AnimationFrame : _frame;

    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        base.InitText(big, small, language, ui);
        _language = language;
        _label.InitText(big, small, language, ui);
        _warning.InitText(big, small, language, ui);
        DrawLabels();
    }

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        _warning.SetPalette(palette);
    }

    /// <summary>
    /// The host's view after a change, or another unit's (<c>setSelectedUnit</c>). An item that came to the ground without a place has it arranged; anything else keeps the places, so that who changes an
    /// item that has one calls <see cref="ArrangeGround"/> where the reference does, as the clicks do (<see cref="Play"/>). The held item goes on being held while it is there: once the host has taken it,
    /// <see cref="Hold"/> lets it go before this, as the reference does, or an arrangement here counts it twice in its pile.
    /// </summary>
    /// <param name="view">The view, or null for nobody's.</param>
    /// <param name="firstPage">
    /// <c>resetGroundOffset</c>: the ground is arranged and its first page shown, as at the opening, for each unit shown in a running battle, and for a summoned one. Before the battle the units share a tile, whose page stays.
    /// </param>
    /// <param name="arrange">The ground is arranged on the page that is shown, as after a change of all that the unit carries.</param>
    public void Show(BattleInventoryView? view, bool firstPage = false, bool arrange = false)
    {
        if (firstPage) Ground.Reset();
        Take(view, arrange: firstPage || arrange);
    }

    /// <summary>An item that the unit carries or stands on, as it is shown now.</summary>
    internal BattleInventoryItemView? Item(int itemId) => Find(View, itemId);

    /// <summary>Draws an item of the view, or ammunition in one, where a hand would hold it, into a picture of a hand's size.</summary>
    internal void DrawInHand(IndexedSurface picture, int itemId, string itemType)
    {
        var (x, y) = BigItemSprite.HandOffset(_sprites.HandItem(itemType));
        _items.Draw(picture, itemId, itemType, x, y, AnimationFrame);
    }

    private void Take(BattleInventoryView? view, bool arrange)
    {
        View = view;
        if (view is not null) _inBattle = view.ChargesTimeUnits;
        _scene.Take(view?.ItemScripts);
        var held = HeldItem;
        HeldItem = Find(view, held?.ItemId);
        // Another player took it: it is in no pile's number any more.
        if (held is not null && HeldItem is null) _countedAgain = null;
        HoveredItem = Find(view, HoveredItem?.ItemId);
        if (arrange || view is null || !Ground.Knows(view.Ground))
        {
            ArrangeGround();
            return;
        }
        DrawItems();
        DrawHeldItem();
        DrawLabels();
    }

    private static BattleInventoryItemView? Find(BattleInventoryView? view, int? itemId)
    {
        if (itemId is not { } id || view is null) return null;
        // By index: the screen asks at every step while a weapon is under the pointer, and an enumerator of the interface is an allocation.
        return In(view.Carried, id) ?? In(view.Ground, id);

        static BattleInventoryItemView? In(IReadOnlyList<BattleInventoryItemView> items, int id)
        {
            for (var index = 0; index < items.Count; index++)
                if (items[index].ItemId == id) return items[index];
            return null;
        }
    }

    /// <summary>Inventory::arrangeGround: the items on the ground take their places anew, and with a <paramref name="step"/> another page is shown.</summary>
    public void ArrangeGround(int step = 0)
    {
        Ground.Arrange(View?.Ground ?? [], type => _sprites.HandItem(type).ListOrder, IsFound);
        _countedAgain = HeldItem is { } held ? Ground.PlaceOf(held.ItemId) : null;
        Ground.Turn(step);
        DrawItems();
        DrawHeldItem();
        DrawLabels();
    }

    /// <summary>Inventory::setSearchString: only the items that the text is found in lie on the ground; the next page is shown, as in the reference.</summary>
    public void SetSearch(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _search = text.ToUpperInvariant();
        ArrangeGround(1);
    }

    /// <summary>Inventory::setSelectedItem: the pointer takes an item, or none for null or a built-in one.</summary>
    public void Hold(BattleInventoryItemView? item)
    {
        HeldItem = item is { Fixed: false } ? item : null;
        DrawItems();
        DrawHeldItem();
        DrawLabels();
    }

    /// <summary>Inventory::showWarning.</summary>
    public void ShowWarning(string message)
    {
        _warning.ShowMessage(message);
        Invalidate();
    }

    /// <summary>Inventory::getSlotInPosition: the section at a place of the surface and the cell of it, whose column on the ground counts from the first page; null for none.</summary>
    public (string Section, int X, int Y)? CellAt(int x, int y)
    {
        foreach (var section in _sectionsById)
        {
            var (left, top) = (x - section.X, y - section.Y);
            switch (section.Type)
            {
                case RuntimeBattleInventory.Hand:
                    if (left is >= 0 and < HandWidth && top is >= 0 and < HandHeight) return (section.Id, 0, 0);
                    break;
                case RuntimeBattleInventory.Ground:
                    if (left >= 0 && top >= 0 && x < ScreenContext.OriginalWidth && y < ScreenContext.OriginalHeight) return (section.Id, left / CellSize + Ground.Offset, top / CellSize);
                    break;
                default:
                    foreach (var cell in section.Cells)
                        if (left >= cell.X * CellSize && left < (cell.X + 1) * CellSize && top >= cell.Y * CellSize && top < (cell.Y + 1) * CellSize) return (section.Id, cell.X, cell.Y);
                    break;
            }
        }
        return null;
    }

    /// <summary>BattleUnit::getItem: the item that covers a cell, on the ground the first of its pile.</summary>
    public BattleInventoryItemView? ItemAt(string section, int x, int y)
    {
        if (View is not { } view) return null;
        if (section == _groundSection.Id)
        {
            foreach (var item in view.Ground)
                if (Ground.PlaceOf(item.ItemId) is { } place && Covers(place.X, place.Y, item)) return item;
            return null;
        }
        foreach (var item in view.Carried)
            if (item.Slot == section && (SectionOf(section)?.Type == RuntimeBattleInventory.Hand || Covers(item.SlotX, item.SlotY, item))) return item;
        return null;

        bool Covers(int left, int top, BattleInventoryItemView item) => x >= left && x < left + item.Width && y >= top && y < top + item.Height;
    }

    /// <summary>Inventory::mouseOver: the held item goes with the pointer, and the item under it is the hovered one, unless it is built in and good for nothing.</summary>
    public override void MouseOver(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _pointer = PlaceOf(action);
        _selection.SetX(_pointer.X - HandWidth / 2);
        _selection.SetY(_pointer.Y - HandHeight / 2);
        if (HeldItem is not null) Invalidate();
        if (View is null) return;
        Hover();
        base.MouseOver(action);
    }

    /// <summary>What is under the pointer, also after a change under a pointer that rests (where <c>InventoryState::refreshMouse</c> moves the mouse for it).</summary>
    internal void Hover()
    {
        var item = IsHovered ? ItemUnder(_pointer.X, _pointer.Y) : null;
        HoveredItem = item is null || _sprites.HandItem(item.ItemType).IsBuiltInAndUseless ? null : item;
    }

    /// <summary>The pointer left (<c>InventoryState::invMouseOut</c>'s <c>setMouseOverItem</c>).</summary>
    internal void Leave() => HoveredItem = null;

    public override void Think()
    {
        var shown = _warning.Visible;
        _warning.Think();
        if (_warning.NeedsRedraw || shown != _warning.Visible) Invalidate();
        _animationTimer.Think(_animate);
    }

    /// <summary>Inventory::blit: the grid, the items, the labels, the held item and the warning over each other.</summary>
    public override void Draw()
    {
        base.Draw();
        if (Buffer is not { } buffer) return;
        _grid.Blit(buffer);
        _itemLayer.Blit(buffer);
        _labels.Blit(buffer);
        _selection.Blit(buffer);
        _warning.Blit(buffer);
    }

    /// <summary>Inventory::animate.</summary>
    private void Animate()
    {
        if (View is { ChargesTimeUnits: true }) _model.NextAnimationFrame();
        else _frame++;
        DrawItems();
        DrawHeldItem();
    }

    /// <summary>Inventory::drawGrid without the labels: it never changes.</summary>
    private void DrawGrid()
    {
        foreach (var section in _sectionsById)
        {
            switch (section.Type)
            {
                case RuntimeBattleInventory.Slot:
                    foreach (var cell in section.Cells) Frame(section.X + CellSize * cell.X, section.Y + CellSize * cell.Y, CellSize + 1, CellSize + 1);
                    break;
                case RuntimeBattleInventory.Hand:
                    Frame(section.X, section.Y, HandWidth, HandHeight);
                    break;
                case RuntimeBattleInventory.Ground:
                    for (var x = section.X; x <= ScreenContext.OriginalWidth; x += CellSize)
                        for (var y = section.Y; y <= ScreenContext.OriginalHeight; y += CellSize) Frame(x, y, CellSize + 1, CellSize + 1);
                    break;
            }
        }

        void Frame(int x, int y, int width, int height)
        {
            // SDL_FillRect cuts the rectangle at the surface's edge before the inner one is taken from it: the ground's last cells keep their border there.
            (width, height) = (Math.Min(width, _grid.Width - x), Math.Min(height, _grid.Height - y));
            if (width <= 0 || height <= 0) return;
            _grid.DrawRect(x, y, width, height, _gridColor);
            _grid.DrawRect(x + 1, y + 1, width - 2, height - 2, 0);
        }
    }

    /// <summary>
    /// Inventory::drawGridLabels: each section's name, the ground's with its page, and while the pointer holds an item in the battle what it costs to put it into another section. (The reference shows costs
    /// before the battle too, once the ground is arranged while an item is held; nothing is charged there.)
    /// </summary>
    private void DrawLabels()
    {
        if (_labels.Buffer is not { } buffer || _language is not { } language || _label.Font is not { } font) return;
        buffer.Clear();
        var costs = View is { ChargesTimeUnits: true } && !_context.Ui.HidesInventoryCosts ? HeldItem : null;
        foreach (var section in _sections)
        {
            _label.SetX(section.X);
            _label.SetY(section.Y - font.Height - font.Spacing);
            var name = language.GetString(section.Id).Arg(Ground.Page).Arg(Ground.Pages).Text;
            _label.SetText(costs is not null && costs.Slot != section.Id && costs.MoveCosts.TryGetValue(section.Id, out var cost) ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{name}:{cost}") : name);
            _label.Blit(buffer);
        }
        Invalidate();
    }

    /// <summary>Inventory::drawItems.</summary>
    private void DrawItems()
    {
        if (_itemLayer.Buffer is not { } layer || _numbers.Buffer is not { } numbers) return;
        layer.Clear();
        Invalidate();
        if (View is not { } view) return;
        var frame = AnimationFrame;
        // Each step of the animation comes here: a list walked by its index makes nothing.
        for (var index = 0; index < view.Carried.Count; index++)
        {
            var item = view.Carried[index];
            if (item.ItemId == HeldItem?.ItemId || SectionOf(item.Slot) is not { } section) continue;
            var look = _sprites.HandItem(item.ItemType);
            var (x, y) = (section.X + item.SlotX * CellSize, section.Y + item.SlotY * CellSize);
            if (section.Type == RuntimeBattleInventory.Hand)
            {
                var (left, top) = BigItemSprite.HandOffset(look);
                (x, y) = (section.X + left, section.Y + top);
            }
            else if (section.Type != RuntimeBattleInventory.Slot)
            {
                continue;
            }
            if (!_items.Draw(layer, item.ItemId, item.ItemType, x, y, frame)) continue;
            if (section.Type == RuntimeBattleInventory.Hand && (look.TwoHanded || look.BlocksBothHands))
            {
                _twoHanded.SetColor(look.BlocksBothHands ? _twoHandedRed : _twoHandedGreen);
                _twoHanded.SetX(section.X + HandWidth - 5);
                _twoHanded.SetY(section.Y + HandHeight - 7);
                _twoHanded.Blit(layer);
            }
            DrawPrimed(item, x, y);
        }

        // The numbers of all items lie over all items.
        numbers.Clear();
        _drawn.Clear();
        for (var index = 0; index < view.Ground.Count; index++)
        {
            var item = view.Ground[index];
            if (item.ItemId == HeldItem?.ItemId || item.Width <= 0 || item.Height <= 0 || Ground.PlaceOf(item.ItemId) is not { } place || place.X < Ground.Offset || place.X >= Ground.Offset + Ground.SlotsX) continue;
            if (_sprites.HandItem(item.ItemType).BigSprite == -1 || !_drawn.Add(place)) continue;
            var (x, y) = (_groundSection.X + (place.X - Ground.Offset) * CellSize, _groundSection.Y + place.Y * CellSize);
            _items.Draw(layer, item.ItemId, item.ItemType, x, y, frame);
            DrawPrimed(item, x, y);
            if (item.Body is { } body)
            {
                var mark = body.Burning && _burning is not null ? _burning : body.FatalWounds > 0 && _wounded is not null ? _wounded : body.LosesHealth && _shocked is not null ? _shocked : _stunned;
                if (mark is not null) layer.BlitShaded(mark, x, y, BigItemSprite.PulseAt(frame));
                if (body.FatalWounds > 0) DrawNumber(item, x, y, body.FatalWounds, _woundColor);
            }
            if (PileAt(place) is > 1 and var pile) DrawNumber(item, x, y, pile, _stackColor);
        }
        layer.BlitShaded(numbers, 0, 0, 0);

        void DrawPrimed(BattleInventoryItemView item, int x, int y)
        {
            if (item.FuseTimer >= 0 && item.Width > 0) _items.DrawPrimed(layer, x, y, frame, item.FuseEnabled);
        }

        // At the item's lower right corner.
        void DrawNumber(BattleInventoryItemView item, int x, int y, int value, byte color)
        {
            _number.SetX(x + item.Width * CellSize - (value > 9 ? 8 : 4));
            _number.SetY(y + item.Height * CellSize - 6);
            _number.SetValue((uint)value);
            _number.SetColor(color);
            _number.Blit(numbers);
        }

        // Inventory's _stackLevel: the items at a place but the held one, which arrangeGround counts again: until the next time the number is one too high, also once the item is put back.
        int PileAt((int X, int Y) place)
        {
            var count = _countedAgain == place ? 1 : 0;
            for (var index = 0; index < view.Ground.Count; index++)
                if (view.Ground[index].ItemId is var id && id != HeldItem?.ItemId && Ground.PlaceOf(id) == place) count++;
            return count;
        }
    }

    /// <summary>Inventory::drawSelectedItem.</summary>
    private void DrawHeldItem()
    {
        if (_selection.Buffer is not { } picture) return;
        picture.Clear();
        Invalidate();
        if (HeldItem is { } item) DrawInHand(picture, item.ItemId, item.ItemType);
    }

    /// <summary>Inventory::isInSearchString. The host names the item and the categories that count.</summary>
    private bool IsFound(BattleInventoryItemView item)
    {
        if (_search.Length == 0 || Has(item.Name)) return true;
        foreach (var name in item.SearchNames)
            if (Has(name)) return true;
        return false;

        bool Has(string id) => (_language?.GetString(id).Text ?? id).ToUpperInvariant().Contains(_search, StringComparison.Ordinal);
    }

    private RuntimeInventorySectionLook? SectionOf(string id)
    {
        foreach (var section in _sectionsById)
            if (section.Id == id) return section;
        return null;
    }

    /// <summary>The battle for the items' scripts, with what the host told of the items shown: of those on the ground, whose floor the side may not know, and of those carried as they are now.</summary>
    private sealed class Scene(BattlePresentationModel model) : IBattleScriptScene
    {
        private readonly IBattleScriptScene _battle = model;
        private Dictionary<int, BattleScriptItemValues> _items = [];
        private Dictionary<int, BattleScriptUnitValues> _units = [];
        private long _taken;

        public void Take(BattleScriptValuesView? items)
        {
            _items = items?.Items.ToDictionary(static item => item.ItemId) ?? [];
            _units = items?.Units.ToDictionary(static unit => unit.UnitId) ?? [];
            _taken++;
        }

        public int Width => _battle.Width;
        public int Length => _battle.Length;
        public int Height => _battle.Height;
        public int Turn => _battle.Turn;
        public BattleFaction Side => _battle.Side;
        public int Depth => _battle.Depth;
        public bool? PersonalLight => _battle.PersonalLight;
        public BattleScreenState Screen => _battle.Screen;
        public int SelectedUnitId => _battle.SelectedUnitId;
        public long Revision => _battle.Revision + _taken;
        public long MotionRevision => _battle.MotionRevision;
        public IReadOnlyList<int> ScriptBattleValues => _battle.ScriptBattleValues;
        public BattleScriptUnitValues? ScriptUnit(int unitId) => _units.GetValueOrDefault(unitId) ?? _battle.ScriptUnit(unitId);
        public BattleScriptItemValues? ScriptItem(int itemId) => _items.GetValueOrDefault(itemId) ?? _battle.ScriptItem(itemId);
        public BattleUnitView? Unit(int unitId) => _battle.Unit(unitId);
        public BattleUnitMotion MotionOf(int unitId) => _battle.MotionOf(unitId);
        public BattleTileView? Tile(BattlePosition position) => _battle.Tile(position);
        public BattleTileSight SightAt(BattlePosition position) => _battle.SightAt(position);
        public int? UnitOn(BattlePosition position) => _battle.UnitOn(position);
    }
}
