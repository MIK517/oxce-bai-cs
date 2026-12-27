using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Battlescape;

/// <summary>The reference's <c>AlienInventory</c> (AlienInventory.cpp): the two hands of a unit with what they hold, moved to the right of where the inventory has them, and farther apart for a big unit.</summary>
public sealed class AlienInventory : InteractiveSurface
{
    /// <summary>The milliseconds between two steps of the animation, which is this widget's own.</summary>
    public const int AnimationInterval = 100;

    private const byte MiddleButton = 2;

    private readonly ScreenContext _context;
    private readonly BattleSprites _sprites;
    private readonly int _offset, _bigUnitOffset;
    private readonly RuntimeInventorySectionLook[] _sections;
    private readonly InventoryScene _scene;
    private readonly BigItemSprite _items;
    private readonly Surface _grid, _itemLayer;
    private readonly WidgetTimer _animationTimer;
    private readonly Action _animate;
    private readonly byte _gridColor;

    /// <summary>How far each hand of a big unit is moved outwards (<c>_dynamicOffset</c>).</summary>
    private int _spread;
    private int _frame;

    /// <param name="context">The application's context.</param>
    /// <param name="content">What the battle's screens are drawn with.</param>
    /// <param name="model">The battle as the player is shown it.</param>
    /// <param name="width">The size.</param>
    /// <param name="height">The size.</param>
    public AlienInventory(ScreenContext context, BattleScreenContent content, BattlePresentationModel model, int width, int height)
        : base(width, height)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        ArgumentNullException.ThrowIfNull(content);
        (_sprites, _offset, _bigUnitOffset) = (content.Sprites, content.Look.AlienInventoryOffsetX, content.Look.AlienInventoryOffsetBigUnit);
        _sections = InventoryGrid.ById(_sprites.InventorySections);
        _scene = new InventoryScene(model ?? throw new ArgumentNullException(nameof(model)));
        _items = new BigItemSprite(_sprites, content.Scripts.Over(_scene));
        (_grid, _itemLayer) = (new Surface(width, height), new Surface(width, height));
        _gridColor = unchecked((byte)(context.Content.GetInterface("inventory").GetElement("grid").Color ?? int.MaxValue));
        _animate = Animate;
        _animationTimer = new WidgetTimer(AnimationInterval, () => _context.Clock());
        _animationTimer.Start();
    }

    /// <summary>What is shown, null until <see cref="Show"/>.</summary>
    public BattleAlienInventoryView? View { get; private set; }

    /// <summary>The left or the right click, which closes the screen.</summary>
    public Action? Dismissed { get; set; }

    /// <summary>The middle click on an item in a hand.</summary>
    public Action<BattleHandItemView>? Inspected { get; set; }

    /// <summary>AlienInventory::setSelectedUnit and draw.</summary>
    public void Show(BattleAlienInventoryView view)
    {
        View = view ?? throw new ArgumentNullException(nameof(view));
        _spread = view.IsBig ? _bigUnitOffset : 0;
        _scene.Take(view.ItemScripts);
        DrawGrid();
        DrawItems();
    }

    /// <summary>AlienInventory::mouseClick.</summary>
    public override void MouseClick(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Button is LeftButton or RightButton) Dismissed?.Invoke();
        else if (action.Button == MiddleButton && ItemAt((int)Math.Floor(action.AbsoluteXMouse) - X, (int)Math.Floor(action.AbsoluteYMouse) - Y) is { } item) Inspected?.Invoke(item);
        base.MouseClick(action);
    }

    public override void Think() => _animationTimer.Think(_animate);

    /// <summary>AlienInventory::blit.</summary>
    public override void Draw()
    {
        base.Draw();
        if (Buffer is not { } buffer) return;
        _grid.Blit(buffer);
        _itemLayer.Blit(buffer);
    }

    private void Animate()
    {
        _frame++;
        DrawItems();
    }

    private BattleHandItemView? ItemAt(int x, int y)
    {
        // The hands of the screen's two halves are moved apart, so that a place between them can be a hand's of the other half.
        x += (x >= ScreenContext.OriginalWidth / 2 ? -_spread : _spread) - _offset;
        return InventoryGrid.CellAt(_sections, x, y) is { Section: { Type: RuntimeBattleInventory.Hand } hand } ? View?.Hands.FirstOrDefault(item => item.Slot == hand.Id) : null;
    }

    /// <summary>Where a hand is drawn.</summary>
    private int LeftOf(RuntimeInventorySectionLook hand) => hand.X + _offset + hand.Id switch
    {
        "STR_RIGHT_HAND" => -_spread,
        "STR_LEFT_HAND" => _spread,
        _ => 0,
    };

    /// <summary>AlienInventory::drawGrid.</summary>
    private void DrawGrid()
    {
        _grid.Buffer?.Clear();
        foreach (var section in _sections)
            if (section.Type == RuntimeBattleInventory.Hand) InventoryGrid.DrawFrame(_grid, LeftOf(section), section.Y, InventoryGrid.HandWidth, InventoryGrid.HandHeight, _gridColor);
        Invalidate();
    }

    /// <summary>AlienInventory::drawItems.</summary>
    private void DrawItems()
    {
        if (_itemLayer.Buffer is not { } layer || View is not { } view) return;
        layer.Clear();
        Invalidate();
        // Each step of the animation comes here: a list walked by its index makes nothing.
        for (var index = 0; index < view.Hands.Count; index++)
        {
            var item = view.Hands[index];
            foreach (var section in _sections)
            {
                if (section.Id != item.Slot) continue;
                var (left, top) = BigItemSprite.HandOffset(_sprites.HandItem(item.ItemType));
                _items.Draw(layer, item.ItemId, item.ItemType, LeftOf(section) + left, section.Y + top, _frame);
            }
        }
    }
}
