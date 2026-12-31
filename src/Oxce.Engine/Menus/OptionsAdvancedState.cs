using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;
using Oxce.Resources;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>OptionsAdvancedState</c>: the flags and the numbers without a page of their own. A left click raises a number, a right click lowers
/// it, and past an end of its range it goes on at the other. An option the mods fix is greyed and stays.
/// The port's own options have a list of their own here, with the sound font as a row whose clicks go through the fonts.
/// </summary>
public sealed class OptionsAdvancedState : OptionsListState
{
    private const string PageCategory = "advancedMenu";

    private readonly bool _tftd;
    private readonly byte _fixedColor;
    // The width that YES and NO need, and the values of the sound font.
    private readonly int _valueWidth;
    private readonly string[] _fonts;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsAdvancedState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth, PageCategory,
            ["STR_GENERAL", "STR_GEOSCAPE", "STR_BASESCAPE", "STR_BATTLESCAPE", "STR_AI", "STR_AUTO", "PORT_AUDIO"], port: true)
    {
        SetCategory(Advanced);
        _tftd = Application.IsModActive("xcom2");
        // An unset colour is INT_MAX in the reference, which setRowColor(Uint8) truncates to 255.
        _fixedColor = unchecked((byte)(Context.Content.GetInterface(ListCategory).GetElement("disabledUserOption").Color ?? int.MaxValue));

        // How much room YES and NO need.
        _valueWidth = Math.Max(Measure(Tr("STR_YES").Text), Measure(Tr("STR_NO").Text)) + 2;
        List.SetAlign(TextHorizontalAlign.Right, 1);

        // A file that is not there, or that lies elsewhere, is one of them as long as it is chosen. One name in other cases is one file where the system has it so.
        var chosen = Font;
        _fonts = ["", .. application.SoundFonts.Append(chosen).Where(static font => font.Length != 0).Distinct(FontNames)];
        List.OnMouseClick(Change, 0);
        List.OnMouseOver(_ => Tooltip.SetText(OptionAt(List.SelectedRow) is { } option ? OptionText(TooltipOf(option)) : ""));
        List.OnMouseOut(_ => Tooltip.SetText(""));
    }

    private static StringComparer FontNames => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // The draft's sound font, empty for the system's.
    private string Font => Application.Options.Draft.GetString(UserOptionCatalog.SoundFontId) is var font && SoundFontFile.IsSystem(font) ? "" : font;

    private int ChosenFont => Array.FindIndex(_fonts, font => FontNames.Equals(font, Font));

    // The sound font needs a restart, so it is not offered over a campaign.
    private protected override bool IsListed(UserOptionInfo option) =>
        option.Type != UserOptionType.KeyBinding && (option.Id != UserOptionCatalog.SoundFontId || Origin == OptionsOrigin.Menu);

    private protected override void UpdateList()
    {
        // The names of the fonts need more room than YES and NO, but the options' names keep half of it.
        var right = Owner == UserOptionOwner.Port && Origin == OptionsOrigin.Menu
            ? Math.Clamp(_fonts.Max(font => Measure(NameOfFont(font))) + 2, _valueWidth, List.Width / 2)
            : _valueWidth;
        List.SetColumns(List.Width - right, right);
        base.UpdateList();
    }

    private int Measure(string content)
    {
        var text = new Text(100, 9, 0, 0);
        text.InitText(Context.Content.GetFont("FONT_BIG"), Context.Content.GetFont("FONT_SMALL"), Context.Language!, Context.Ui);
        text.SetText(content);
        return text.GetTextWidth();
    }

    private string TooltipOf(UserOptionInfo option) =>
        option.Id == UserOptionCatalog.SoundFontId && !Application.HasSystemInstruments ? "PORT_SOUND_FONT_NONE_DESC" : option.Description + "_DESC";

    // One that lies elsewhere has its folder's name too, as the user's folder may have a file of the same name.
    private string NameOfFont(string font)
    {
        if (font.Length == 0) return OptionText(Application.HasSystemInstruments ? "PORT_SOUND_FONT_SYSTEM" : "PORT_SOUND_FONT_NONE");
        return Path.GetFileName(Path.GetDirectoryName(font)) is { Length: > 0 } folder ? $"{folder}/{Path.GetFileName(font)}" : font;
    }

    // A name too long for its column loses its middle, so that what tells two versions of a font apart at either end stays.
    private string FittedNameOfFont(string font)
    {
        var name = NameOfFont(font);
        var fitted = name;
        for (var kept = name.Length - 1; kept > 0 && Measure(fitted) > List.Width / 2 - 2; kept--) fitted = $"{name[..((kept + 1) / 2)]}...{name[^(kept / 2)..]}";
        return fitted;
    }

    private protected override string ValueText(UserOptionInfo option) => option.Type switch
    {
        UserOptionType.Boolean => Tr(Application.Options.Draft.GetBool(option.Id) ? "STR_YES" : "STR_NO").Text,
        UserOptionType.Number => Application.Options.Draft.GetInt(option.Id).ToString(CultureInfo.InvariantCulture),
        UserOptionType.Text => FittedNameOfFont(_fonts[ChosenFont]),
        _ => "",
    };

    private protected override void Added(UserOptionInfo option, int row)
    {
        if (Application.FixedOptions.Contains(option.Id)) List.SetRowColor(row, _fixedColor);
    }

    // lstOptionsClick.
    private void Change(InterfaceAction action)
    {
        if (action.Button is not (InteractiveSurface.LeftButton or InteractiveSurface.RightButton)) return;
        var row = List.SelectedRow;
        if (OptionAt(row) is not { } option || Application.FixedOptions.Contains(option.Id)) return;
        var draft = Application.Options.Draft;
        if (option.Type == UserOptionType.Boolean)
        {
            var value = !draft.GetBool(option.Id);
            Set(option.Id, value);
            if (option.Id == "lazyLoadResources" && !value) Application.Options.RestartNeeded = true;
        }
        else if (option.Type == UserOptionType.Number)
        {
            Set(option.Id, Step(option.Id, draft.GetInt(option.Id), up: action.Button == InteractiveSurface.LeftButton, _tftd));
        }
        else if (option.Type == UserOptionType.Text && _fonts.Length > 1)
        {
            var next = ChosenFont + (action.Button == InteractiveSurface.LeftButton ? 1 : _fonts.Length - 1);
            Application.Options.Set(option.Id, _fonts[next % _fonts.Length]);
            Application.Options.RestartNeeded = true;
        }
        List.SetCellText(row, 1, ValueText(option));
    }

    /// <summary>The number after a click.</summary>
    public static int Step(string id, int value, bool up, bool tftd)
    {
        var step = (up ? 1 : -1) * id switch
        {
            "changeValueByMouseWheel" or "FPS" or "FPSInactive" or "oxceWoundedDefendBaseIf" => 10,
            "oxceResearchScrollSpeedWithCtrl" or "oxceManufactureScrollSpeedWithCtrl" or "oxceReactionFireThreshold" or UserOptionCatalog.AmbienceVolumeId => 5,
            "oxceInterceptTableSize" => 4,
            _ => 1,
        };
        value = unchecked(value + step);
        // The reference passes over these two with TFTD.
        if (tftd && id is "oxceNightVisionColor" or "oxceFOWColor" && value is 8 or 10) value += step;
        var (minimum, maximum) = Range(id, tftd);
        return value < minimum ? maximum : value > maximum ? minimum : value;
    }

    private static (int Minimum, int Maximum) Range(string id, bool tftd) => id switch
    {
        "aiCheatMode" => (-1, 2),
        "brutalAI" or "brutalCivilians" or "shootingSpreadMode" or "oxceFOW" or "displayHiddenAlienActivity" or "oxceInterceptGuiMaintenanceTime"
            or UserOptionCatalog.OthersPlayPressId or "oxceShowETAMode" or "oxceShowAccuracyOnCrosshair" or "oxceCrashedOrLanded" => (0, 2),
        "battleExplosionHeight" or "preprimeGrenades" => (0, 3),
        "battleRealisticShotDispersion" => (0, 1),
        "battleRealisticCoverEfficiency" => (0, 4),
        "battleTerrainSquishyness" => (0, 5),
        "changeValueByMouseWheel" or "oxceWoundedDefendBaseIf" or "oxceReactionFireThreshold" or UserOptionCatalog.AmbienceVolumeId => (0, 100),
        "FPS" => (0, 120),
        "FPSInactive" => (10, 120),
        "mousewheelSpeed" => (1, 7),
        "autosaveFrequency" => (1, 5),
        "oxceGeoAutosaveFrequency" => (0, 10),
        "autosaveSlots" or "oxceGeoAutosaveSlots" or "oxceResearchScrollSpeed" or "oxceManufactureScrollSpeed" => (1, 10),
        "oxceInterceptTableSize" => (8, 80),
        "oxceResearchScrollSpeedWithCtrl" or "oxceManufactureScrollSpeedWithCtrl" => (5, 50),
        "oxceAutoNightVisionThreshold" => (0, 15),
        "oxceNightVisionColor" or "oxceFOWColor" => tftd ? (2, 16) : (1, 15),
        "battleThrownSpeed" => (0, 20),
        _ => throw new ArgumentException($"The number '{id}' has no range.", nameof(id)),
    };
}
