using System.Text;
using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Menus;

/// <summary>What the start screen prints, which the app knows.</summary>
/// <param name="Prompt">CrossPlatform::getDosPath.</param>
/// <param name="Program">The program's name and version.</param>
/// <param name="LogPath">The log's file, for the advice after a failure.</param>
/// <param name="Restart">Options::reload.</param>
/// <param name="TextMode"><c>oxceStartUpTextMode</c>: 0 prints everything, 1 leaves out the jokes, 2 and above all but a failure.</param>
/// <param name="Mute">Options::mute: no sound device is open.</param>
/// <param name="MidiMusic"><c>preferredMusic</c> is <c>MUSIC_MIDI</c>.</param>
public sealed record StartScreenText(string Prompt, string Program, string LogPath, bool Restart, int TextMode, bool Mute, bool MidiMusic);

/// <summary>
/// <c>StartState</c>: the terminal shown while a worker loads the content, with a font and two colours of its own, since nothing
/// is loaded yet (ADR 0054). A loaded game goes on to the main menu; a failure shows its message, and a key then quits. It is
/// made once the window is open, as it takes the window's size for its base resolution.
/// </summary>
public sealed class StartState : ScreenState
{
    /// <summary>The interval of the cursor's blink and of the printed lines.</summary>
    public const int Interval = 150;

    private static readonly Rgba32[] TerminalColors = [new(0, 0, 0, 0), new(185, 185, 185)];

    private readonly IGameApplication _application;
    private readonly IGameLoad _load;
    private readonly StartScreenText _text;
    private readonly WidgetTimer _timer;
    private readonly StringBuilder _output = new();
    private int _ticks;
    private int _stageStart = -1;
    private string _stage = "";

    public StartState(ScreenContext context, IGameApplication application, IGameLoad load, StartScreenText text)
        : base(context)
    {
        _application = application ?? throw new ArgumentNullException(nameof(application));
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        var display = Context.Display ?? throw new InvalidOperationException("The start screen needs the application's display.");
        display.UpdateGeoscapeScale(change: false);
        display.UpdateBattlescapeScale(change: false);
        (display.BaseWidth, display.BaseHeight) = (display.Settings.DisplayWidth, display.Settings.DisplayHeight);
        display.ResetDisplay();

        var font = RuntimeFont.Terminal;
        var language = RuntimePresentationContent.Empty.LoadLanguage(UserOptions.Defaults, RuntimeLanguage.DefaultLanguage);
        Output = new Text(display.BaseWidth, display.BaseHeight);
        Cursor = new Text(font.Width, font.Height);
        _timer = new WidgetTimer(Interval, Context.Clock);

        SetStatePalette(TerminalColors, 0);

        Add(Output);
        Add(Cursor);

        Output.InitText(font, font, language, Context.Ui);
        Output.SetColor(0);
        Output.SetWordWrap(true);

        Cursor.InitText(font, font, language, Context.Ui);
        Cursor.SetColor(0);
        Cursor.SetText("_");

        _timer.Start();

        // The fps counter, hidden too, is branch 11's; the game logs its refusal when the option asks for it.
        Context.Screens?.Cursor.SetVisible(false);

        if (_text.TextMode >= 2) return;
        if (_text.Restart)
        {
            AddLine("Restarting...");
            AddLine("");
        }
        else
        {
            AddLine(_text.Prompt + ">openxcom");
        }
    }

    /// <summary>What the app gave it to print.</summary>
    public StartScreenText StartText => _text;

    public Text Output { get; }

    /// <summary>The terminal's cursor, after the last line.</summary>
    public Text Cursor { get; }

    /// <summary>Whether a failure is shown and a key quits.</summary>
    public bool Failed { get; private set; }

    /// <summary>Stops the sounds and the music, opens the device again at a restart, since its options may have changed, and starts the load.</summary>
    public override void Init()
    {
        base.Init();
        if (Context.Audio is { } audio)
        {
            audio.StopSounds();
            audio.StopMusic();
            if (_text.Restart) audio.Reopen();
        }
        _load.Start();
    }

    /// <summary>A failed load shows its error, a successful one moves on to the game.</summary>
    public override void Think()
    {
        base.Think();
        _timer.Think(Animate);
        if (Failed) return;
        switch (_load.Phase)
        {
            case GameLoadPhase.Failed:
                Fail(_load.Failure);
                break;
            case GameLoadPhase.Successful:
                _load.Publish();
                Context.FlashWindow?.Invoke();
                Context.Screens!.SetState(new GoToMainMenuState(Context, _application));
                Context.Screens.Cursor.SetVisible(true);
                break;
            default:
                ShowStage();
                break;
        }
    }

    /// <summary>Any key quits the game once an error is shown.</summary>
    public override void Handle(InterfaceAction action)
    {
        base.Handle(action);
        if (Failed && action.Kind == InterfaceActionKind.KeyDown) _application.Quit();
    }

    private void Fail(string error)
    {
        Context.FlashWindow?.Invoke();
        AddLine("");
        AddLine("ERROR: " + error);
        AddLine("");
        AddLine("More details here: " + _text.LogPath);
        AddLine("Make sure OpenXcom and any mods are installed correctly.");
        AddLine("");
        AddLine("Press any key to continue.");
        Failed = true;
    }

    // StartState::animate: the cursor blinks and the lines come one after another while the load runs.
    private void Animate()
    {
        Cursor.SetVisible(!Cursor.Visible);
        _ticks++;
        if (_load.Phase != GameLoadPhase.Started || _text.TextMode >= 2) return;
        if (_text.Restart)
        {
            if (_ticks == 2) AddLoadingLine();
            return;
        }
        switch (_ticks)
        {
            case 1 when _text.TextMode < 1:
                AddLine("DOS/4GW Protected Mode Run-time  Version 1.9");
                AddLine("Copyright (c) Rational Systems, Inc. 1990-1993");
                break;
            case 6:
                AddLine("");
                AddLine("OpenXcom initialisation");
                break;
            case 7:
                if (_text.TextMode < 1)
                {
                    AddLine("");
                    if (_text.Mute)
                    {
                        AddLine("No Sound Detected");
                    }
                    else
                    {
                        AddLine("SoundBlaster Sound Effects");
                        AddLine(_text.MidiMusic ? "General MIDI Music" : "SoundBlaster Music");
                        AddLine("Base Port 220  Irq 7  Dma 1");
                    }
                }
                AddLine("");
                break;
            case 9:
                AddLoadingLine();
                break;
        }
    }

    private void AddLoadingLine()
    {
        AddLine("Loading " + _text.Program + "...");
        _stageStart = _output.Length;
    }

    // The port's: the loader's stage in one line below "Loading", so that an error below it stays on the screen.
    private void ShowStage()
    {
        if (_stageStart < 0 || _load.Stage is not { Length: > 0 } stage || stage == _stage) return;
        _stage = stage;
        _output.Length = _stageStart;
        AddLine(stage);
    }

    private void AddLine(string line)
    {
        _output.Append('\n').Append(line);
        Output.SetText(_output.ToString());
        var font = RuntimeFont.Terminal;
        var y = Output.GetTextHeight() - font.Height;
        Cursor.SetX(Output.GetTextWidth(y / font.Height));
        Cursor.SetY(y);
    }
}
