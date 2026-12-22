using System.Globalization;

namespace Oxce.Engine.Input;

/// <summary>
/// ADR 0051's fixed table between the reference's SDL 1.2 key codes (<c>SDLKey</c>, as <c>options.cfg</c> stores the key
/// options) and SDL3's key codes (<c>SDL_Keycode</c>, as the host's events carry them). Backspace, Tab, Return, Escape,
/// the printable ASCII keys and Delete are the same in both; SDL 1.2's keypad, arrows, function keys, locks and
/// modifiers become SDL3's scancode-based codes. SDL 1.2's world keys (160 to 255), Break and Euro have no SDL3 code.
/// </summary>
public static class LegacyKeyCodes
{
    /// <summary>SDLK_SCANCODE_MASK: an SDL3 key code without a character is its scancode with this bit.</summary>
    public const int ScancodeMask = 0x40000000;

    // SDL 1.2 code, SDL3 scancode. The first row of an SDL3 code is the one written back.
    private static readonly (int Legacy, int Scancode)[] Special =
    [
        (12, 156), // CLEAR
        (19, 72), // PAUSE
        (256, 98), // KP0
        (257, 89), (258, 90), (259, 91), (260, 92), (261, 93), (262, 94), (263, 95), (264, 96), (265, 97), // KP1-KP9
        (266, 99), // KP_PERIOD
        (267, 84), // KP_DIVIDE
        (268, 85), // KP_MULTIPLY
        (269, 86), // KP_MINUS
        (270, 87), // KP_PLUS
        (271, 88), // KP_ENTER
        (272, 103), // KP_EQUALS
        (273, 82), // UP
        (274, 81), // DOWN
        (275, 79), // RIGHT
        (276, 80), // LEFT
        (277, 73), // INSERT
        (278, 74), // HOME
        (279, 77), // END
        (280, 75), // PAGEUP
        (281, 78), // PAGEDOWN
        (282, 58), (283, 59), (284, 60), (285, 61), (286, 62), (287, 63), // F1-F6
        (288, 64), (289, 65), (290, 66), (291, 67), (292, 68), (293, 69), // F7-F12
        (294, 104), (295, 105), (296, 106), // F13-F15
        (300, 83), // NUMLOCK (SDL3's NUMLOCKCLEAR)
        (301, 57), // CAPSLOCK
        (302, 71), // SCROLLOCK
        (303, 229), // RSHIFT
        (304, 225), // LSHIFT
        (305, 228), // RCTRL
        (306, 224), // LCTRL
        (307, 230), // RALT
        (308, 226), // LALT
        (311, 227), // LSUPER (SDL3's LGUI; SDL 1.2 gave it for the Windows key)
        (312, 231), // RSUPER (RGUI)
        (310, 227), // LMETA (LGUI)
        (309, 231), // RMETA (RGUI)
        (313, 257), // MODE
        (314, 101), // COMPOSE (SDL3's APPLICATION)
        (315, 117), // HELP
        (316, 70), // PRINT (PRINTSCREEN)
        (317, 154), // SYSREQ
        (319, 118), // MENU
        (320, 102), // POWER
        (322, 122), // UNDO
    ];

    private static readonly Dictionary<int, int> ToNew = BuildToNew();
    private static readonly Dictionary<int, int> ToOld = BuildToOld();

    /// <summary>
    /// The SDL3 code of an SDL 1.2 code, or <see langword="null"/> for one the table lacks. 0 (<c>SDLK_UNKNOWN</c>, an
    /// unbound key) is 0.
    /// </summary>
    public static int? ToSdl3(int legacy) =>
        IsShared(legacy) ? legacy : ToNew.TryGetValue(legacy, out var code) ? code : null;

    /// <summary>The SDL 1.2 code of an SDL3 code, as the key binding screen writes it back; <see langword="null"/> for none.</summary>
    public static int? ToLegacy(int sdl3) =>
        IsShared(sdl3) ? sdl3 : ToOld.TryGetValue(sdl3, out var code) ? code : null;

    /// <summary><c>SDL_GetKeyName</c> of SDL 1.2: its English name of a key, <c>unknown key</c> for a code without one.</summary>
    public static string GetName(int legacy) => legacy switch
    {
        8 => "backspace",
        9 => "tab",
        12 => "clear",
        13 => "return",
        19 => "pause",
        27 => "escape",
        32 => "space",
        // SDL 1.2 has no code for the percent sign.
        (> 32 and <= 64 and not '%') or (>= 91 and <= 122) => ((char)legacy).ToString(),
        127 => "delete",
        >= 160 and <= 255 => string.Create(CultureInfo.InvariantCulture, $"world {legacy - 160}"),
        >= 256 and <= 265 => string.Create(CultureInfo.InvariantCulture, $"[{legacy - 256}]"),
        266 => "[.]",
        267 => "[/]",
        268 => "[*]",
        269 => "[-]",
        270 => "[+]",
        271 => "enter",
        272 => "equals",
        273 => "up",
        274 => "down",
        275 => "right",
        276 => "left",
        277 => "insert",
        278 => "home",
        279 => "end",
        280 => "page up",
        281 => "page down",
        >= 282 and <= 296 => string.Create(CultureInfo.InvariantCulture, $"f{legacy - 281}"),
        300 => "numlock",
        301 => "caps lock",
        302 => "scroll lock",
        303 => "right shift",
        304 => "left shift",
        305 => "right ctrl",
        306 => "left ctrl",
        307 => "right alt",
        308 => "left alt",
        309 => "right meta",
        310 => "left meta",
        311 => "left super",
        312 => "right super",
        313 => "alt gr",
        314 => "compose",
        315 => "help",
        316 => "print screen",
        317 => "sys req",
        318 => "break",
        319 => "menu",
        320 => "power",
        321 => "euro",
        322 => "undo",
        _ => "unknown key",
    };

    // 0, Backspace, Tab, Return, Escape, the printable ASCII range and Delete.
    private static bool IsShared(int code) => code is 0 or 8 or 9 or 13 or 27 or (>= 32 and <= 127);

    private static Dictionary<int, int> BuildToNew()
    {
        var map = new Dictionary<int, int>();
        foreach (var (legacy, scancode) in Special) map.Add(legacy, scancode | ScancodeMask);
        return map;
    }

    private static Dictionary<int, int> BuildToOld()
    {
        var map = new Dictionary<int, int>();
        foreach (var (legacy, scancode) in Special) map.TryAdd(scancode | ScancodeMask, legacy);
        return map;
    }
}
