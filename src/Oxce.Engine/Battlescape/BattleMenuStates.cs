using System.Globalization;
using Oxce.Core.Text;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;

namespace Oxce.Engine.Battlescape;

/// <summary>A line of <see cref="ActionMenuState"/>: its three texts, and the key option that chooses it, or null.</summary>
internal readonly record struct BattleMenuLine(string Description, string Accuracy, string Cost, string? KeyOption);

/// <summary><c>ActionMenuItem</c>: a line of the action menu in a frame of its own.</summary>
public sealed class ActionMenuItem : InteractiveSurface
{
    private const int LineWidth = 272, LineHeight = 40;

    private readonly Frame _frame = new(LineWidth, LineHeight);
    private readonly byte _highlight;

    internal ActionMenuItem(int index, int x, int y, RuntimeInterfaceElement look, string? keyOption)
        : base(LineWidth, LineHeight, x + 24, y - index * LineHeight)
    {
        KeyOption = keyOption;
        _highlight = (byte)(look.TftdMode ? 12 : 3);
        _frame.SetHighContrast(true);
        _frame.SetColor(unchecked((byte)(look.Border ?? int.MaxValue)));
        _frame.SetSecondaryColor(unchecked((byte)(look.Color2 ?? int.MaxValue)));
        _frame.SetThickness(8);
        foreach (var text in Texts)
        {
            text.SetBig();
            text.SetHighContrast(true);
            text.SetColor(unchecked((byte)(look.Color ?? int.MaxValue)));
        }
    }

    internal string? KeyOption { get; }

    public Text Description { get; } = new(200, 20, 10, 13);
    public Text Accuracy { get; } = new(100, 20, 140, 13);
    public Text Cost { get; } = new(80, 20, 210, 13);

    /// <summary>The colour in the frame, which the pointer over the line changes.</summary>
    public byte FillColor => _frame.SecondaryColor;

    private Text[] Texts => [Description, Accuracy, Cost];

    /// <summary><c>ActionMenuItem::setAction</c>: the line is drawn with its texts before the pointer comes over it.</summary>
    internal void SetTexts(BattleMenuLine line)
    {
        Description.SetText(line.Description);
        Accuracy.SetText(line.Accuracy);
        Cost.SetText(line.Cost);
        Invalidate();
    }

    public override void InitText(RuntimeFont big, RuntimeFont small, RuntimeLanguage language, UiOptions ui)
    {
        foreach (var text in Texts) text.InitText(big, small, language, ui);
    }

    public override void SetPalette(IndexedPalette palette)
    {
        base.SetPalette(palette);
        _frame.SetPalette(palette);
        foreach (var text in Texts) text.SetPalette(palette);
    }

    public override void Draw()
    {
        base.Draw();
        if (Buffer is not { } buffer) return;
        _frame.Blit(buffer);
        foreach (var text in Texts) text.Blit(buffer);
    }

    public override void MouseIn(InterfaceAction action)
    {
        _frame.SetSecondaryColor(unchecked((byte)(_frame.SecondaryColor - _highlight)));
        Invalidate();
        base.MouseIn(action);
    }

    public override void MouseOut(InterfaceAction action)
    {
        _frame.SetSecondaryColor(unchecked((byte)(_frame.SecondaryColor + _highlight)));
        Invalidate();
        base.MouseOut(action);
    }
}

/// <summary>
/// <c>ActionMenuState</c> and <c>SkillMenuState</c>: what a weapon, or a soldier's skills, can do, a line each from the panel upwards. A line is chosen by a click or its key; the right button, <c>keyCancel</c>
/// and the hands' keys close the menu. The menu only tells which line was chosen: the battlescape closes it and acts.
/// </summary>
public sealed class ActionMenuState : ScreenState
{
    private static readonly string[] ActionKeys = ["keyBattleActionItem1", "keyBattleActionItem2", "keyBattleActionItem3", "keyBattleActionItem4", "keyBattleActionItem5"];
    private static readonly string[] CloseKeys = ["keyCancel", "keyBattleUseLeftHand", "keyBattleUseRightHand"];

    private readonly Action<ActionMenuState, int> _chosen;
    private readonly Action _dismissed;
    private bool _closed;

    /// <param name="context">The screen context.</param>
    /// <param name="lines">The lines, from the lowest.</param>
    /// <param name="x">The panel's x.</param>
    /// <param name="y">The y of the lowest line.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="chosen">Told the line that was chosen; the menu stays until <see cref="Close"/>.</param>
    /// <param name="dismissed">Told that the menu closed without a choice.</param>
    internal ActionMenuState(ScreenContext context, IReadOnlyList<BattleMenuLine> lines, int x, int y, int depth, Action<ActionMenuState, int> chosen, Action dismissed)
        : base(context)
    {
        (_chosen, _dismissed) = (chosen, dismissed);
        ToggleScreen();
        SetPaletteByDepth(depth);
        var look = context.Content.GetInterface("battlescape").GetElement("actionMenu");
        var items = new ActionMenuItem[lines.Count];
        for (var index = 0; index < items.Length; index++)
        {
            var (line, at) = (lines[index], index);
            var item = items[index] = new ActionMenuItem(index, x, y, look, line.KeyOption);
            Add(item);
            item.SetTexts(line);
            item.OnMouseClick(_ => Choose(at));
            if (line.KeyOption is { } key) item.OnKeyboardPress(_ => Choose(at), Context.Keys[key]);
        }
        Items = items;
    }

    public IReadOnlyList<ActionMenuItem> Items { get; }

    /// <summary>The lines of a weapon's menu (<c>ActionMenuState</c>'s constructor and <c>addItem</c>). <paramref name="thrownPrimed"/>: priming has a key for a grenade or flare alone.</summary>
    internal static IReadOnlyList<BattleMenuLine> LinesOf(ScreenState screen, BattleAimMenuView menu, bool thrownPrimed) =>
        [.. menu.Items.Select(item => new BattleMenuLine(screen.Tr(item.Name).Text, AccuracyOf(screen, item.Kind, item.Accuracy),
            Short(screen, "STR_TIME_UNITS_SHORT", item.TimeUnits), item.Kind switch
            {
                BattleAimKind.Throw => ActionKeys[4],
                BattleAimKind.Hit => ActionKeys[3],
                BattleAimKind.AutoShot or BattleAimKind.MindControl => ActionKeys[2],
                BattleAimKind.SnapShot or BattleAimKind.Panic => ActionKeys[1],
                BattleAimKind.Prime => thrownPrimed ? ActionKeys[0] : null,
                BattleAimKind.Unprime => thrownPrimed ? ActionKeys[1] : null,
                _ => ActionKeys[0],
            }))];

    /// <summary>The lines of a soldier's skills (<c>SkillMenuState</c>'s constructor and <c>addItem</c>).</summary>
    internal static IReadOnlyList<BattleMenuLine> LinesOf(ScreenState screen, BattleSkillMenuView menu) =>
        [.. menu.Items.Take(ActionKeys.Length).Select((item, index) => new BattleMenuLine(screen.Tr(item.SkillId).Text,
            item is { HasAccuracy: true, Kind: { } kind } ? AccuracyOf(screen, kind, item.Accuracy) : "",
            item.TimeUnits > 0 ? Short(screen, "STR_TIME_UNITS_SHORT", item.TimeUnits) : item.Mana > 0 ? Short(screen, "STR_MANA_SHORT", item.Mana) : "", ActionKeys[index]))];

    private static string AccuracyOf(ScreenState screen, BattleAimKind kind, int accuracy) =>
        kind is BattleAimKind.Throw or BattleAimKind.AimedShot or BattleAimKind.SnapShot or BattleAimKind.AutoShot or BattleAimKind.Launch or BattleAimKind.Hit
            ? screen.Tr("STR_ACCURACY_SHORT").Arg(UnicodeText.FormatPercentage(accuracy)).Text
            : "";

    private static string Short(ScreenState screen, string id, int value) => screen.Tr(id).Arg(value.ToString(CultureInfo.InvariantCulture)).Text;

    /// <summary>Takes the menu, which is on top, off the stack.</summary>
    internal void Close()
    {
        _closed = true;
        PopState();
    }

    /// <summary>ActionMenuState::init: a menu without a line closes at once.</summary>
    public override void Init()
    {
        base.Init();
        if (Items.Count == 0) Dismiss();
    }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        // A choice that opened the fuse's window has it on top.
        if (_closed || !ReferenceEquals(Context.Screens?.Top, this)) return;
        if (action is { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton }) Dismiss();
        else if (action.Kind == InterfaceActionKind.KeyDown && Array.Exists(CloseKeys, key => Context.Keys.Is(action, key)) && !Array.Exists(ActionKeys, key => Context.Keys.Is(action, key))) Dismiss();
    }

    /// <summary>ActionMenuState::resize: the menu goes down with the panel, all of the way.</summary>
    public override void Resize(ref int deltaX, ref int deltaY) => Recenter(deltaX, deltaY * 2);

    private void Choose(int line)
    {
        if (!_closed) _chosen(this, line);
    }

    private void Dismiss()
    {
        Close();
        _dismissed();
    }
}

/// <summary>
/// <c>PrimeGrenadeState</c> over the action menu: 24 buttons with the turns until a grenade goes off. A choice closes both windows; the right button and <c>keyCancel</c> close this one alone.
/// The inventory opens it alone (<see cref="Inventory"/>), before the battle, with the palette of depth 0.
/// </summary>
public sealed class PrimeGrenadeState : ScreenState
{
    public const int ButtonCount = 24;
    private const int PerRow = 8, ZeroReleaseKey = 'q';

    private readonly Action? _dismissed;

    /// <param name="context">The screen context.</param>
    /// <param name="depth">The battle's depth, which picks the palette.</param>
    /// <param name="chosen">Told the turns, after this window closed.</param>
    /// <param name="dismissed">Told that the window closed without a choice.</param>
    public PrimeGrenadeState(ScreenContext context, int depth, Action<int> chosen, Action? dismissed = null)
        : base(context)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        _dismissed = dismissed;
        ToggleScreen();
        SetPaletteByDepth(depth);
        var look = Context.Content.GetInterface("battlescape").GetElement("grenadeBackground");
        Background = new Surface(192, 93, 65, 45);
        Add(Background);
        Background.DrawRect(0, 0, Background.Width, Background.Height, Color(look.Color));
        Frame = new Frame(192, 27, 65, 37);
        Add(Frame, "grenadeMenu", "battlescape");
        Frame.SetThickness(3);
        Frame.SetHighContrast(true);
        Title = new Text(192, 24, 65, 44);
        Add(Title, "grenadeMenu", "battlescape");
        Title.SetAlign(TextHorizontalAlign.Center);
        Title.SetBig();
        Title.SetText(Tr("STR_SET_TIMER").Text);
        Title.SetHighContrast(true);
        var buttons = new InteractiveSurface[ButtonCount];
        for (var index = 0; index < ButtonCount; index++)
        {
            var turns = index;
            var (x, y) = (67 + index % PerRow * 24, 68 + index / PerRow * 25);
            var button = buttons[index] = new InteractiveSurface(22, 22, x - 1, y - 4);
            Add(button);
            button.OnMouseClick(_ => Choose(turns));
            button.DrawRect(0, 0, button.Width, button.Height, Color(look.Border));
            button.DrawRect(1, 1, button.Width - 2, button.Height - 2, Color(look.Color2));
            var number = new Text(20, 20, x, y - 1);
            Add(number, "grenadeMenu", "battlescape");
            number.SetBig();
            number.SetText(index.ToString(CultureInfo.InvariantCulture));
            number.SetHighContrast(true);
            number.SetAlign(TextHorizontalAlign.Center);
            number.SetVerticalAlign(TextVerticalAlign.Middle);
            if (index <= 3) button.OnKeyboardPress(_ => Choose(turns), '0' + index);
        }
        buttons[0].OnKeyboardRelease(_ => Choose(0), ZeroReleaseKey);
        Buttons = buttons;
        CenterAllSurfaces();
        LowerAllSurfaces();

        static byte Color(int? color) => unchecked((byte)(color ?? int.MaxValue));

        void Choose(int turns)
        {
            PopState();
            chosen(turns);
        }
    }

    public Surface Background { get; }
    public Frame Frame { get; }
    public Text Title { get; }

    /// <summary>The buttons, each for its index in turns.</summary>
    public IReadOnlyList<InteractiveSurface> Buttons { get; }

    public override void Handle(InterfaceAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        base.Handle(action);
        // A number that was chosen has closed the window.
        if (!ReferenceEquals(Context.Screens?.Top, this)) return;
        if (action is not { Kind: InterfaceActionKind.MouseButtonDown, Button: InteractiveSurface.RightButton } && (action.Kind != InterfaceActionKind.KeyDown || !Context.Keys.Is(action, "keyCancel"))) return;
        PopState();
        _dismissed?.Invoke();
    }
}
