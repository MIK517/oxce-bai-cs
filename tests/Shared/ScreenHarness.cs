using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Oxce.Core.Graphics;
using Oxce.Core.Options;
using Oxce.Engine.Input;
using Oxce.Engine.Widgets;
using Oxce.Formats.Binary;
using Oxce.Formats.Images;
using Oxce.Mods.Rulesets.Content;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Rendering;
using Xunit;

namespace Oxce.TestSupport;

/// <summary>
/// ADR 0049's screen harness (Phase 8 branch 1 S15): a <see cref="ScreenApp"/> driven as the SDL host drives it, without
/// a window. A test pushes a screen, scripts input in logical coordinates (clicks, keys by their key option, text), runs
/// the host's cycle and reads the structural dump, or compares the indexed frame with a snapshot. A screen that needs a
/// session port (ADR 0053) takes it in its own constructor.
/// </summary>
internal sealed class ScreenHarness
{
    /// <summary>The switch that writes snapshots instead of comparing them.</summary>
    internal const string UpdateSnapshotsVariable = "OXCE_UPDATE_SNAPSHOTS";

    private static readonly Lazy<RuntimePresentationContent> FixtureContent = new(static () =>
        ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(TestFixtures.PublicModsPath("screen-harness"))).Content.Presentation);

    private uint _now;

    /// <param name="content">The presentation content; <see cref="PublicContent"/> by default.</param>
    /// <param name="options">The user options; the defaults by default.</param>
    /// <param name="strings">The <c>en-US</c> strings the screens translate.</param>
    /// <param name="baseWidth">The base resolution's width, which a screen centres on.</param>
    /// <param name="baseHeight">The base resolution's height.</param>
    internal ScreenHarness(
        RuntimePresentationContent? content = null,
        UserOptions? options = null,
        IReadOnlyDictionary<string, string>? strings = null,
        int baseWidth = ScreenContext.OriginalWidth,
        int baseHeight = ScreenContext.OriginalHeight)
    {
        var extra = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en-US"] = strings ?? new Dictionary<string, string>(),
        };
        App = new ScreenApp(content ?? PublicContent, options ?? UserOptions.Defaults, () => _now, o =>
            RuntimeLanguage.Load("en-US", o.GetInt("wordwrap"), "en-US", static _ => [], static _ => false, extra));
        App.Display.BaseWidth = baseWidth;
        App.Display.BaseHeight = baseHeight;
        App.Display.ResetDisplay();
    }

    /// <summary>
    /// The public fixture mod <c>fixtures/public/mods/screen-harness</c>: the fonts <c>FONT_BIG</c> (8x9) and
    /// <c>FONT_SMALL</c> (4x5) whose glyphs (A-Z, 0-9, <c>.:-?|</c>) are blocks of colour 1, one to three columns wide by
    /// their index; five synthetic palettes; the 320x200 <c>BACK_HARNESS</c>; and the interface category <c>harness</c>.
    /// </summary>
    internal static RuntimePresentationContent PublicContent => FixtureContent.Value;

    private static readonly Lazy<RuntimePresentationContent> RestyledFixtureContent = new(static () =>
        ContentSnapshotBuilder.Build(TestFixtures.CreatePlan(TestFixtures.PublicModsPath("screen-harness"), "fixture", ["fixture", "restyle"]))
            .Content.Presentation);

    /// <summary>
    /// <see cref="PublicContent"/> with the add-on <c>restyle</c> of the same folder, which recolours the
    /// <c>battlescape</c> category's message windows (Phase 8 branch 1 S16's acceptance) and the <c>briefing</c> category, whose lines the
    /// base fixture's deployment moves (S17).
    /// </summary>
    internal static RuntimePresentationContent RestyledContent => RestyledFixtureContent.Value;

    /// <summary>
    /// The context of an application of its own (<see cref="ScreenApp"/>, a 640x400 window over the original base resolution), on whose stack a battle's
    /// screens open and which <see cref="BattleScreensInput"/> drives; on <paramref name="content"/> (<see cref="PublicContent"/> by default) with the <c>en-US</c> <see cref="BattleLayerStrings"/> and <paramref name="strings"/> and the clock at
    /// <paramref name="clock"/> (0 without one); <paramref name="language"/> gives the plural rules.
    /// </summary>
    internal static ScreenContext BattleLayer(IReadOnlyDictionary<string, string>? strings = null, Func<long>? clock = null,
        RuntimePresentationContent? content = null, string language = RuntimeLanguage.DefaultLanguage, UserOptions? options = null)
    {
        var extra = new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["en-US"] = BattleLayerStrings.Concat(strings ?? new Dictionary<string, string>())
                .GroupBy(static pair => pair.Key).ToDictionary(static group => group.Key, static group => group.Last().Value),
        };
        var app = new ScreenApp(content ?? PublicContent, options ?? UserOptions.Defaults, static () => 0, o =>
            RuntimeLanguage.Load(language, o.GetInt("wordwrap"), "en-US", static _ => [], static _ => true, extra));
        app.Display.UpdateBattlescapeScale(change: false);
        app.Display.UseBase(static _ => (ScreenContext.OriginalWidth, ScreenContext.OriginalHeight));
        app.Context.Clock = clock ?? (static () => 0);
        BattleScreensInput.Register(app);
        return app.Context;
    }

    /// <summary>The strings of <see cref="BattleLayer"/> without others: the turn and side lines name their argument after the key.</summary>
    internal static readonly IReadOnlyDictionary<string, string> BattleLayerStrings = new Dictionary<string, string>
    {
        ["STR_TURN"] = "STR_TURN {0}",
        ["STR_SIDE"] = "STR_SIDE {0}",
    };

    /// <summary>
    /// What a <see cref="Oxce.Engine.Battlescape.NextTurnState"/> shows, top to bottom: the alert when there is one, the
    /// title, the turn, the side, the prompt and the environmental lines that have a text.
    /// </summary>
    internal static string[] NextTurnLines(Oxce.Engine.Battlescape.NextTurnState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var lines = new List<string>();
        if (state.Reinforcements.Content.Length != 0) lines.Add(state.Reinforcements.Content);
        lines.AddRange([state.Title.Content, state.Turn.Content, state.Side.Content, state.Message.Content]);
        lines.AddRange(new[] { state.Message2.Content, state.Message3.Content }.Where(static line => line.Length != 0));
        return [.. lines];
    }

    /// <summary>The lines an <see cref="Oxce.Engine.Battlescape.AbortMissionState"/> shows, top to bottom: the entrance, exit and outside lines that are visible.</summary>
    internal static string[] AbortLines(Oxce.Engine.Battlescape.AbortMissionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return [.. new[] { state.InEntrance, state.InExit, state.Outside }.Where(static line => line.Visible).Select(static line => line.Content)];
    }

    /// <summary>A wave's custom briefing, with its own background and the craft line hidden, for the next turn screen's "tell me more".</summary>
    internal static readonly Oxce.Gameplay.Contracts.BattleBriefing WaveBriefing = new("STR_WAVE", "STR_WAVE_BRIEFING", "GMWAVE", "BACK_HARNESS", "", 1, 0,
        true, false, false, "ALPHA", "CRAFT 1", Oxce.Gameplay.Contracts.BattlePhase.InProgress);

    /// <summary>A press of the left button at a logical position of the stack's top, in the application's window.</summary>
    internal static GameInputEvent LayerPress(ScreenContext layer, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var (windowX, windowY) = ToWindow(BattleScreensInput.App(layer), x, y);
        return GameInputEvent.PointerButtonChange(GameInputEventKind.PointerPressed, 0, 0, windowX, windowY, 1, 1);
    }

    /// <summary>A click (press and release of the left button) at a logical position of the state on top of <paramref name="screens"/>.</summary>
    internal static void LayerClick(Oxce.Engine.Battlescape.BattleScreens screens, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(screens);
        var press = LayerPress(screens.Layer, x, y);
        screens.HandleInput(press);
        screens.HandleInput(press with { Kind = GameInputEventKind.PointerReleased, PointerButtons = 0 });
    }

    /// <summary>The state of the layer on top of <paramref name="screens"/>, of type <typeparamref name="T"/>.</summary>
    internal static T LayerTop<T>(Oxce.Engine.Battlescape.BattleScreens screens)
        where T : ScreenState
    {
        ArgumentNullException.ThrowIfNull(screens);
        return Assert.IsType<T>(screens.Top);
    }

    /// <summary>Whether the top of <paramref name="screens"/> is a <typeparamref name="T"/>.</summary>
    internal static bool IsLayerTop<T>(Oxce.Engine.Battlescape.BattleScreens screens)
        where T : ScreenState => screens?.Top is T;

    internal ScreenApp App { get; }

    internal ScreenContext Context => App.Context;

    internal ScreenCompositor Compositor => App.Compositor;

    /// <summary>The top state, which the dump describes.</summary>
    internal ScreenState Top => Compositor.Top ?? throw new InvalidOperationException("No screen is pushed.");

    /// <summary>The pointer's logical position, sent with every click and as the refresh motion of a new top.</summary>
    internal (int X, int Y) Pointer { get; private set; }

    /// <summary>Pushes a screen and runs a cycle, which initialises it.</summary>
    internal T Push<T>(Func<ScreenContext, T> create)
        where T : ScreenState
    {
        ArgumentNullException.ThrowIfNull(create);
        var state = create(Context);
        Compositor.Push(state);
        Cycle();
        return state;
    }

    /// <summary>
    /// One pass of the host's loop (<c>Game::run</c>, <c>SdlScreenHost</c>): the cycle (a new top initialised with the
    /// pointer, the events kept since a stack change handed out), the pass's <paramref name="events"/> as the poll, the
    /// poll's end (<see cref="ScreenApp.FlushInput"/>), and the top's think unless paused, so a top pushed by an event
    /// thinks once before its init in the next pass, as in the reference.
    /// </summary>
    internal ScreenHostRequest Cycle(params GameInputEvent[] events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var request = App.BeginCycle(Compositor.Initialized ? null : ToWindow(Pointer.X, Pointer.Y));
        foreach (var input in events) request |= App.HandleInput(input);
        request |= App.FlushInput();
        if (App.RunningState != ScreenRunningState.Paused) request |= App.Think();
        return request;
    }

    /// <summary>Moves the clock (SDL_GetTicks) on, then runs <paramref name="cycles"/> cycles.</summary>
    internal void Advance(uint milliseconds, int cycles = 1)
    {
        _now += milliseconds;
        for (var cycle = 0; cycle < cycles; cycle++) Cycle();
    }

    /// <summary>Moves the pointer to a logical position.</summary>
    internal void Move(int x, int y)
    {
        var from = ToWindow(Pointer.X, Pointer.Y);
        Pointer = (x, y);
        var to = ToWindow(x, y);
        Cycle(GameInputEvent.PointerMotion(0, 1, to.X, to.Y, to.X - from.X, to.Y - from.Y, 0));
    }

    /// <summary>A press and a release of SDL's <paramref name="button"/> (1 left, 3 right) at a logical position.</summary>
    internal void Click(int x, int y, byte button = 1)
    {
        Press(x, y, button);
        Release(x, y, button);
    }

    internal void Press(int x, int y, byte button = 1) => SendButton(GameInputEventKind.PointerPressed, x, y, button);

    internal void Release(int x, int y, byte button = 1) => SendButton(GameInputEventKind.PointerReleased, x, y, button);

    /// <summary>One notch of the wheel at a logical position: up for a positive <paramref name="notches"/>.</summary>
    internal void Wheel(int x, int y, float notches)
    {
        Move(x, y);
        var (windowX, windowY) = ToWindow(x, y);
        Cycle(GameInputEvent.PointerWheel(0, 1, windowX, windowY, 0, notches));
    }

    /// <summary>Clicks the middle of a surface.</summary>
    internal void Click(Surface surface, byte button = 1)
    {
        ArgumentNullException.ThrowIfNull(surface);
        Click(surface.X + surface.Width / 2, surface.Y + surface.Height / 2, button);
    }

    /// <summary>A press and a release of the key the key option <paramref name="option"/> binds (<see cref="ScreenContext.Keys"/>).</summary>
    internal void Key(string option, InputKeyModifiers modifiers = InputKeyModifiers.None)
    {
        var code = Context.Keys[option];
        if (code == 0) throw new InvalidOperationException($"The key option {option} binds no key.");
        KeyCode(unchecked((uint)code), modifiers);
    }

    /// <summary>A press and a release of an SDL3 key code, without text.</summary>
    internal void KeyCode(uint key, InputKeyModifiers modifiers = InputKeyModifiers.None)
    {
        Cycle(GameInputEvent.Key(GameInputEventKind.KeyPressed, 0, 1, 0, key, modifiers, false));
        Cycle(GameInputEvent.Key(GameInputEventKind.KeyReleased, 0, 1, 0, key, modifiers, false));
    }

    /// <summary>SDL3's text input of <paramref name="text"/>, without a key: each code point a press of <c>SDLK_UNKNOWN</c>.</summary>
    internal void Type(string text)
    {
        Cycle(GameInputEvent.TextEntry(0, 1, text));
    }

    /// <summary>The frame as the host would present it.</summary>
    internal IndexedSurface Frame() => Compositor.Draw();

    /// <summary>
    /// The structural dump: the stack's state types, the top's modal, the screen palette's hash and one line per surface of
    /// the top state in adding order: its index, interface id (<c>-</c> without one), type, rectangle, visibility (and
    /// <c>hidden</c> for the separate popup flag), colours, and text (a text list's rows, cells separated by <c>|</c>).
    /// </summary>
    internal string Dump()
    {
        var top = Top;
        var builder = new StringBuilder();
        builder.Append("stack ").AppendJoin(" > ", Compositor.States.Select(static s => s.GetType().Name)).Append('\n');
        builder.Append("palette ").Append(PaletteHash(Compositor.Palette)).Append('\n');
        if (top.Modal is { } modal) builder.Append("modal #").Append(Index(top, modal)).Append('\n');
        for (var index = 0; index < top.Surfaces.Count; index++)
        {
            builder.Append(Describe(index, top.Surfaces[index])).Append('\n');
        }
        return builder.ToString();
    }

    /// <summary>One surface's dump line.</summary>
    internal static string Describe(int index, Surface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var line = new StringBuilder();
        line.Append(CultureInfo.InvariantCulture, $"#{index} {surface.InterfaceId ?? "-"} {surface.GetType().Name} ");
        line.Append(CultureInfo.InvariantCulture, $"{surface.X},{surface.Y} {surface.Width}x{surface.Height} ");
        line.Append(surface.Visible ? "visible" : "invisible");
        if (surface.Hidden) line.Append(" hidden");
        foreach (var name in ColorProperties)
        {
            if (surface.GetType().GetProperty(name)?.GetValue(surface) is byte color)
            {
                line.Append(CultureInfo.InvariantCulture, $" {char.ToLowerInvariant(name[0])}{name[1..]}={color}");
            }
        }
        if (TextOf(surface) is { } text) line.Append(" \"").Append(text).Append('"');
        return line.ToString();
    }

    /// <summary>
    /// Compares the frame and the screen palette with the indexed PNG at <paramref name="path"/> (beside the test, for
    /// public fixtures). With <c>OXCE_UPDATE_SNAPSHOTS=1</c> the PNG is written instead; without it a missing file fails.
    /// </summary>
    internal void MatchSnapshot(string path) => MatchSnapshot(path, Frame(), Compositor.Palette);

    /// <summary>Compares a frame and a palette with the indexed PNG at <paramref name="path"/>, as <see cref="MatchSnapshot(string)"/>.</summary>
    internal static void MatchSnapshot(string path, IndexedSurface frame, IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(palette);
        if (UpdateSnapshots)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllBytes(path, EncodePng(frame, palette));
            return;
        }
        Assert.True(File.Exists(path), $"No snapshot at {path}; run with {UpdateSnapshotsVariable}=1 to write it.");
        var expected = IndexedPngCodec.Decode(new BinaryDataReader(File.ReadAllBytes(path)));
        Assert.Equal((expected.Width, expected.Height), (frame.Width, frame.Height));
        var pixels = expected.Pixels.Span;
        for (var y = 0; y < frame.Height; y++)
        {
            for (var x = 0; x < frame.Width; x++)
            {
                if (pixels[y * frame.Width + x] != frame.GetPixel(x, y))
                {
                    Assert.Fail($"The frame differs from {path} first at ({x}, {y}): {frame.GetPixel(x, y)} for {pixels[y * frame.Width + x]}.");
                }
            }
        }
        for (var color = 0; color < IndexedPalette.ColorCount; color++)
        {
            var (want, got) = (expected.Palette[color], palette[(byte)color]);
            Assert.True((want.Red, want.Green, want.Blue) == (got.Red, got.Green, got.Blue), $"The palette differs from {path} at {color}.");
        }
    }

    /// <summary>
    /// ADR 0049's snapshot of a frame drawn from owned assets: the hash of its pixels and palette is compared with the one
    /// kept in the test; the PNG is written under the ignored <c>fixtures/private/snapshots/</c> (always under the update
    /// switch, else on a mismatch) for a look, never committed.
    /// </summary>
    internal void MatchSnapshotHash(string expectedHash, string name)
    {
        ArgumentNullException.ThrowIfNull(expectedHash);
        ArgumentNullException.ThrowIfNull(name);
        var frame = Frame();
        var actual = FrameHash(frame, Compositor.Palette);
        if (UpdateSnapshots || actual != expectedHash)
        {
            var path = TestFixtures.RepositoryPath("fixtures", "private", "snapshots", name + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, EncodePng(frame, Compositor.Palette));
        }
        Assert.True(actual == expectedHash, $"The frame's hash is {actual}, not {expectedHash}; its PNG is fixtures/private/snapshots/{name}.png.");
    }

    /// <summary>SHA-256 of the frame's size, pixels and the palette's RGB, in lower-case hex.</summary>
    internal static string FrameHash(IndexedSurface frame, IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(palette);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> size = stackalloc byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(size, frame.Width);
        BinaryPrimitives.WriteInt32LittleEndian(size[4..], frame.Height);
        hash.AppendData(size);
        hash.AppendData(frame.Pixels);
        hash.AppendData(PaletteBytes(palette));
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>An 8-bit indexed PNG of the frame with the palette's 256 colours (no transparency).</summary>
    internal static byte[] EncodePng(IndexedSurface frame, IndexedPalette palette)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(palette);
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, frame.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), frame.Height);
        header[8] = 8;
        header[9] = 3;
        WriteChunk(output, "IHDR", header);
        WriteChunk(output, "PLTE", PaletteBytes(palette));
        using (var data = new MemoryStream())
        {
            using (var zlib = new ZLibStream(data, CompressionLevel.Optimal, leaveOpen: true))
            {
                for (var y = 0; y < frame.Height; y++)
                {
                    zlib.WriteByte(0);
                    zlib.Write(frame.GetRow(y));
                }
            }
            WriteChunk(output, "IDAT", data.ToArray());
        }
        WriteChunk(output, "IEND", []);
        return output.ToArray();
    }

    private static readonly string[] ColorProperties = ["Color", "SecondaryColor", "BorderColor", "TextColor", "ArrowColor", "InnerColor"];

    internal static bool UpdateSnapshots => Environment.GetEnvironmentVariable(UpdateSnapshotsVariable) == "1";

    private static string? TextOf(Surface surface) => surface switch
    {
        Text text => text.Content,
        TextButton button => button.Content,
        TextEdit edit => edit.Content,
        NumberText number => number.Value.ToString(CultureInfo.InvariantCulture),
        TextList list => string.Join(" / ", Enumerable.Range(0, list.TextRowCount)
            .Select(row => string.Join('|', Enumerable.Range(0, list.CellCount(row)).Select(column => list.GetCellText(row, column))))),
        _ => null,
    };

    private static int Index(ScreenState state, Surface surface)
    {
        for (var index = 0; index < state.Surfaces.Count; index++)
        {
            if (ReferenceEquals(state.Surfaces[index], surface)) return index;
        }
        return -1;
    }

    private static string PaletteHash(IndexedPalette palette) => Convert.ToHexStringLower(SHA256.HashData(PaletteBytes(palette)))[..16];

    private static byte[] PaletteBytes(IndexedPalette palette)
    {
        var bytes = new byte[IndexedPalette.ColorCount * 3];
        for (var color = 0; color < IndexedPalette.ColorCount; color++)
        {
            Rgba32 rgba = palette[(byte)color];
            (bytes[color * 3], bytes[color * 3 + 1], bytes[color * 3 + 2]) = (rgba.Red, rgba.Green, rgba.Blue);
        }
        return bytes;
    }

    // The pointer in window coordinates whose logical position (ScreenApp.ToLogical, truncated) is (x, y).
    private (float X, float Y) ToWindow(int x, int y) => ToWindow(App, x, y);

    private static (float X, float Y) ToWindow(ScreenApp app, int x, int y)
    {
        // The states over a 640x400 screen are doubled in its frame.
        var (offsetX, offsetY) = app.Compositor.LegacyOffset;
        var (frameX, frameY) = app.Compositor.LegacyFrame ? (2 * x + offsetX, 2 * y + offsetY) : (x, y);
        var fit = app.Placement;
        var window = ((float)Math.Ceiling(frameX * fit.ScaleX) + fit.CursorLeft, (float)Math.Ceiling(frameY * fit.ScaleY) + fit.CursorTop);
        var back = app.ToLogical((int)window.Item1, (int)window.Item2);
        if ((int)back.X != x || (int)back.Y != y) throw new InvalidOperationException($"The logical position ({x}, {y}) has no window position at this display's scale.");
        return window;
    }

    private void SendButton(GameInputEventKind kind, int x, int y, byte button)
    {
        Pointer = (x, y);
        var (windowX, windowY) = ToWindow(x, y);
        Cycle(GameInputEvent.PointerButtonChange(kind, 0, 1, windowX, windowY, button, 1));
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
        output.Write(word);
        var typed = new byte[4 + data.Length];
        Encoding.ASCII.GetBytes(type, typed);
        data.CopyTo(typed, 4);
        output.Write(typed);
        BinaryPrimitives.WriteUInt32BigEndian(word, Crc32(typed));
        output.Write(word);
    }

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return ~crc;
    }
}
