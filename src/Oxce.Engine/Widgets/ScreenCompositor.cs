using Oxce.Core.Graphics;
using Oxce.Rendering;

namespace Oxce.Engine.Widgets;

/// <summary>
/// The reference's state stack and compositor for the screens built on the layer (Game.cpp's <c>_states</c>,
/// <c>pushState</c>, <c>popState</c>, <c>setState</c> and <c>run</c>'s cycle; ADR 0049's composition): a pushed or popped
/// stack initialises its new top at the next cycle, popped states are released at the start of the next cycle, only the
/// top state thinks and is handed actions, and the frame is drawn from the last full screen up with the palette the last
/// <see cref="ScreenState.Init"/> pushed. The cursor and the FPS counter drawn over it are S14's and branch 11's.
/// </summary>
public sealed class ScreenCompositor
{
    private readonly List<ScreenState> _states = [];
    private readonly List<ScreenState> _deleted = [];
    private readonly ScreenContext _context;
    private IndexedSurface? _frame;
    private bool _init;

    /// <summary>The compositor becomes the context's screen, whose palette <see cref="ScreenState.Init"/> sets.</summary>
    public ScreenCompositor(ScreenContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _context.ScreenPalette = SetPalette;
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
    /// makes its palette the screen's) and its buttons unpressed. The mouse position the reference refreshes after that is S14's.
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
    /// changed it) nothing is drawn: the last frame is returned unchanged.
    /// </summary>
    public IndexedSurface Draw()
    {
        if (!_init && _frame is not null) return _frame;
        if (_frame is null || _frame.Width != _context.BaseWidth || _frame.Height != _context.BaseHeight)
            _frame = new IndexedSurface(_context.BaseWidth, _context.BaseHeight);
        _frame.Clear();
        if (!_init)
        {
            // Nothing drawn yet: an empty frame until the first cycle.
            return _frame;
        }
        var first = _states.Count - 1;
        while (first > 0 && !_states[first].IsScreen) first--;
        for (var index = Math.Max(first, 0); index < _states.Count; index++) _states[index].Blit(_frame);
        Revision++;
        return _frame;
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
