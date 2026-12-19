using Oxce.Core.Graphics;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's state stack and compositor for the screens built on the layer (Game.cpp's <c>_states</c>,
/// <c>pushState</c>, <c>popState</c>, <c>setState</c> and <c>run</c>'s cycle; ADR 0049's composition): a pushed or popped
/// stack initialises its new top at the next cycle, popped states are released at the start of the next cycle, only the
/// top state thinks and is handed actions, and the frame is drawn from the last full screen up with the palette the last
/// <see cref="ScreenState.Init"/> pushed, and the game <see cref="Cursor"/> over it. The FPS counter is branch 11's.
/// </summary>
public sealed class ScreenCompositor
{
    private readonly List<ScreenState> _states = [];
    private readonly List<ScreenState> _deleted = [];
    private readonly ScreenContext _context;
    private IndexedSurface? _frame;
    private IndexedSurface? _legacy;
    private IndexedSurface? _logical;
    private byte[]? _remap;
    private IndexedPalette? _remapFrom;
    private IndexedPalette? _remapTo;
    private bool _init;
    private bool _mouseActive = true;

    /// <summary>The compositor becomes the context's screen, whose palette <see cref="ScreenState.Init"/> sets.</summary>
    public ScreenCompositor(ScreenContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _context.ScreenPalette = SetPalette;
        _context.Screens = this;
        _context.CursorPosition = () => (Cursor.X, Cursor.Y);
        _context.InitCursor = (palette, color) =>
        {
            Cursor.SetPalette(palette);
            Cursor.SetColor(color);
            Cursor.Draw();
        };
        _context.ModPalette = palette =>
        {
            Cursor.SetPalette(palette);
            Cursor.Draw();
        };
    }

    /// <summary>
    /// Game::getCursor: the game cursor, drawn over every frame while visible. A state that hides it alone
    /// (<c>getCursor()->setVisible(false)</c>) still gets the mouse's events.
    /// </summary>
    public Cursor Cursor { get; } = new();

    /// <summary>
    /// Game::setMouseActive (<c>_mouseActive</c>, a flag apart from the cursor's visibility): without the mouse, its events are
    /// dropped (by <see cref="ScreenApp"/>) and the cursor hidden; with it again, the cursor shows.
    /// </summary>
    public bool MouseActive
    {
        get => _mouseActive;
        set
        {
            _mouseActive = value;
            Cursor.SetVisible(value);
        }
    }

    /// <summary>The states, bottom first.</summary>
    public IReadOnlyList<ScreenState> States => _states;

    public ScreenState? Top => _states.Count == 0 ? null : _states[^1];

    /// <summary>Game::_init: false after the stack changed, until the next <see cref="BeginCycle"/> initialises the top.</summary>
    public bool Initialized => _init;

    /// <summary>The screen's palette (<c>Screen::setPalette</c>): the top state's at its init, all black before any.</summary>
    public IndexedPalette Palette { get; private set; } = new(new Rgba32[IndexedPalette.ColorCount]);

    /// <summary>Increases whenever <see cref="Draw"/> composes a frame or the palette changes.</summary>
    public long Revision { get; private set; }

    /// <summary>
    /// Game::pushState: the state is used from the next cycle. A state already on the stack, which the reference would
    /// delete twice, is refused (ADR 0049).
    /// </summary>
    public void Push(ScreenState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_states.Contains(state)) throw new InvalidOperationException("The state is already on the stack.");
        _states.Add(state);
        _init = false;
    }

    /// <summary>
    /// Game::popState: the top state leaves the stack and is released at the start of the next cycle. An empty stack, whose
    /// <c>back()</c> the reference reads undefined, is refused (ADR 0049).
    /// </summary>
    public void Pop()
    {
        if (_states.Count == 0) throw new InvalidOperationException("The state stack is empty.");
        _deleted.Add(_states[^1]);
        _states.RemoveAt(_states.Count - 1);
        _init = false;
    }

    /// <summary>Game::setState: pops every state and pushes <paramref name="state"/>.</summary>
    public void SetState(ScreenState state)
    {
        while (_states.Count != 0) Pop();
        Push(state);
    }

    /// <summary>
    /// The start of Game::run's cycle: the popped states are deleted, newest first, each text edit released as its
    /// destructor does; then, after a change of the stack, the top state is initialised (its <see cref="ScreenState.Init"/>
    /// makes its palette the screen's and the cursor's, with its cursor colour) and its buttons unpressed. The
    /// mouse position the reference refreshes after that is the app's (<see cref="ScreenApp.BeginCycle"/>).
    /// </summary>
    public void BeginCycle()
    {
        while (_deleted.Count != 0)
        {
            var state = _deleted[^1];
            _deleted.RemoveAt(_deleted.Count - 1);
            // State::~State deletes _surfacesOwned in reverse order of adding; for the layer's Add that is Surfaces.
            for (var index = state.Surfaces.Count - 1; index >= 0; index--)
            {
                if (state.Surfaces[index] is TextEdit edit) edit.Release();
            }
        }
        if (_init || _states.Count == 0) return;
        _init = true;
        var top = _states[^1];
        top.Init();
        top.ResetAll();
    }

    /// <summary>
    /// Game::run's event dispatch to the initialised top state. <see cref="ScreenActionResult.Refused"/>: the action was not
    /// handed out (the stack changed and its top is not initialised yet, or it is empty), so the host keeps it and every
    /// later one queued for after the next <see cref="BeginCycle"/>, as the reference leaves them in SDL's queue;
    /// <see cref="ScreenActionResult.StackChanged"/>: handed out, and the stack changed, so the host stops handing actions
    /// until the next cycle.
    /// </summary>
    public ScreenActionResult Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!_init || _states.Count == 0) return ScreenActionResult.Refused;
        _states[^1].Handle(action);
        return _init ? ScreenActionResult.Handled : ScreenActionResult.StackChanged;
    }

    /// <summary>Game::run's "ctrl-u" in debug mode: the top state's texts drawn again (the option itself is the app's).</summary>
    public void RedrawText() => Top?.RedrawText();

    /// <summary>
    /// Game::run's "ctrl-u": <c>Options::debugUi</c> (the context's <see cref="ScreenContext.Ui"/>, which every text reads
    /// at draw time) flipped and written back to the options, and the top state's texts drawn again. <see cref="ScreenApp"/>
    /// binds the key, only in debug mode (<c>Options::debug</c>).
    /// </summary>
    public void ToggleDebugUi()
    {
        _context.Ui.ToggleDebugUi();
        RedrawText();
    }

    /// <summary>Game::run's logic step: the top state thinks.</summary>
    public void Think() => Top?.Think();

    /// <summary>
    /// Screen::setPalette: from <see cref="ScreenState.Init"/>, or from a state outside its init (the geoscape's palette
    /// changes) through <see cref="ScreenContext.ScreenPalette"/>.
    /// </summary>
    public void SetPalette(IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (ReferenceEquals(palette, Palette)) return;
        Palette = palette;
        Revision++;
    }

    /// <summary>
    /// Game::run's drawing: the frame of the base resolution (reallocated only when that changes, as
    /// <c>resetDisplay</c> keeps its surface) cleared, then from the topmost state that is a full screen (the bottom one
    /// when none is) up, each state blitted. While the stack is uninitialised (Game::run's <c>_init</c> false after events
    /// changed it) nothing is drawn: the last frame is returned unchanged. When the first drawn state is a
    /// <see cref="LegacyScreenState"/> (ADR 0049's transition), the frame is 640x400 instead: the legacy screen's indices
    /// remapped to <see cref="Palette"/> by the nearest colour, and the logical states above it drawn at the base
    /// resolution, doubled and centred over it (their index 0 transparent).
    /// </summary>
    public IndexedSurface Draw()
    {
        if (!_init && _frame is not null) return _frame;
        if (!_init)
        {
            // Nothing drawn yet: an empty frame until the first cycle.
            _frame = new IndexedSurface(_context.BaseWidth, _context.BaseHeight);
            return _frame;
        }
        var first = FirstDrawn();
        if (_states.Count != 0 && _states[first] is LegacyScreenState legacy)
        {
            _frame = DrawLegacyFrame(legacy, first);
        }
        else
        {
            _frame = Reuse(_frame, _context.BaseWidth, _context.BaseHeight);
            for (var index = first; index < _states.Count; index++) _states[index].Blit(_frame);
            Cursor.Blit(_frame);
        }
        Revision++;
        return _frame;
    }

    /// <summary>
    /// Whether the stack's frame is the 640x400 legacy one, which the pointer is mapped through. It is read from the stack
    /// rather than the last <see cref="Draw"/>: after a stack change the new top is handed the mouse's position and the kept
    /// events before any frame is drawn.
    /// </summary>
    public bool LegacyFrame => _states.Count != 0 && _states[FirstDrawn()] is LegacyScreenState;

    // Game::run's blit loop: the topmost full screen, or the bottom state when none is.
    private int FirstDrawn()
    {
        var first = Math.Max(_states.Count - 1, 0);
        while (first > 0 && !IsFullScreen(_states[first])) first--;
        return first;
    }

    /// <summary>
    /// Where the doubled logical states sit in a legacy frame: ((640 - 2 x base width) / 2, (400 - 2 x base height) / 2),
    /// which the pointer's mapping (<see cref="ScreenApp.ToLogical"/>) subtracts before halving.
    /// </summary>
    public (int X, int Y) LegacyOffset => (
        (LegacyScreenState.FrameWidth - 2 * _context.BaseWidth) / 2,
        (LegacyScreenState.FrameHeight - 2 * _context.BaseHeight) / 2);

    /// <summary>
    /// The transition's 256-entry table: for each index of <paramref name="from"/>, the first index of
    /// <paramref name="to"/> with the least squared RGB distance.
    /// </summary>
    public static byte[] NearestColorTable(IndexedPalette from, IndexedPalette to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var table = new byte[IndexedPalette.ColorCount];
        for (var source = 0; source < IndexedPalette.ColorCount; source++)
        {
            var color = from[(byte)source];
            var best = 0;
            var bestDistance = int.MaxValue;
            for (var target = 0; target < IndexedPalette.ColorCount; target++)
            {
                var candidate = to[(byte)target];
                var dr = color.Red - candidate.Red;
                var dg = color.Green - candidate.Green;
                var db = color.Blue - candidate.Blue;
                var distance = dr * dr + dg * dg + db * db;
                if (distance >= bestDistance) continue;
                best = target;
                bestDistance = distance;
                if (distance == 0) break;
            }
            table[source] = (byte)best;
        }
        return table;
    }

    // ADR 0049: a legacy screen always counts as a full screen; ToggleScreen on one changes nothing here.
    private static bool IsFullScreen(ScreenState state) => state.IsScreen || state is LegacyScreenState;

    private static IndexedSurface Reuse(IndexedSurface? surface, int width, int height)
    {
        if (surface is null || surface.Width != width || surface.Height != height) return new IndexedSurface(width, height);
        surface.Clear();
        return surface;
    }

    private IndexedSurface DrawLegacyFrame(LegacyScreenState legacy, int first)
    {
        const int width = LegacyScreenState.FrameWidth;
        const int height = LegacyScreenState.FrameHeight;
        _legacy = Reuse(_legacy, width, height);
        legacy.DrawLegacy(_legacy);
        var legacyPalette = legacy.LegacyPalette;
        // Built when either palette changes.
        if (_remap is null || !ReferenceEquals(_remapFrom, legacyPalette) || !ReferenceEquals(_remapTo, Palette))
        {
            _remap = NearestColorTable(legacyPalette, Palette);
            _remapFrom = legacyPalette;
            _remapTo = Palette;
        }
        var frame = Reuse(_frame, width, height);
        var source = _legacy.Pixels;
        var target = frame.Pixels;
        for (var index = 0; index < target.Length; index++) target[index] = _remap[source[index]];

        // The logical states above and the cursor, at the base resolution.
        _logical = Reuse(_logical, _context.BaseWidth, _context.BaseHeight);
        for (var index = first + 1; index < _states.Count; index++) _states[index].Blit(_logical);
        Cursor.Blit(_logical);
        var (offsetX, offsetY) = LegacyOffset;
        for (var y = 0; y < _logical.Height; y++)
        {
            var row = _logical.GetRow(y);
            for (var x = 0; x < row.Length; x++)
            {
                var color = row[x];
                if (color == 0) continue;
                for (var dy = 0; dy < 2; dy++)
                {
                    var ty = offsetY + 2 * y + dy;
                    if (ty < 0 || ty >= height) continue;
                    for (var dx = 0; dx < 2; dx++)
                    {
                        var tx = offsetX + 2 * x + dx;
                        if (tx >= 0 && tx < width) target[ty * width + tx] = color;
                    }
                }
            }
        }
        return frame;
    }
}

/// <summary>What <see cref="ScreenCompositor.Handle"/> did with an action.</summary>
public enum ScreenActionResult
{
    /// <summary>Not handed out: keep it for after the next cycle.</summary>
    Refused,

    /// <summary>Handed to the top state.</summary>
    Handled,

    /// <summary>Handed to the top state, which changed the stack: hand out no more until the next cycle.</summary>
    StackChanged,
}
