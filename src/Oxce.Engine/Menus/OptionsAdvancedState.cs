using System.Globalization;
using Oxce.Core.Options;
using Oxce.Engine.Widgets;

namespace Oxce.Engine.Menus;

/// <summary>
/// <c>OptionsAdvancedState</c>: the flags and the numbers without a page of their own. A left click raises a number, a right click lowers
/// it, and past an end of its range it goes on at the other. An option the mods fix is greyed and stays.
/// </summary>
public sealed class OptionsAdvancedState : OptionsListState
{
    private const string PageCategory = "advancedMenu";

    private readonly bool _tftd;
    private readonly byte _fixedColor;

    /// <param name="context">The screen context.</param>
    /// <param name="application">The application, whose options are being edited (<see cref="GameOptions.Begin"/>).</param>
    /// <param name="origin">The section of the game the options were opened from.</param>
    /// <param name="battleDepth">The running battle's depth, whose palette the screen takes; null without a battle.</param>
    public OptionsAdvancedState(ScreenContext context, IGameApplication application, OptionsOrigin origin, int? battleDepth = null)
        : base(context, application, origin, battleDepth, PageCategory,
            ["STR_GENERAL", "STR_GEOSCAPE", "STR_BASESCAPE", "STR_BATTLESCAPE", "STR_AI", "STR_AUTO"])
    {
        SetCategory(Advanced);
        _tftd = Application.IsModActive("xcom2");
        // An unset colour is INT_MAX in the reference, which setRowColor(Uint8) truncates to 255.
        _fixedColor = unchecked((byte)(Context.Content.GetInterface(ListCategory).GetElement("disabledUserOption").Color ?? int.MaxValue));

        // How much room YES and NO need.
        var right = Math.Max(Measure("STR_YES"), Measure("STR_NO")) + 2;
        List.SetAlign(TextHorizontalAlign.Right, 1);
        List.SetColumns(List.Width - right, right);
        List.OnMouseClick(Change, 0);
        List.OnMouseOver(_ => Tooltip.SetText(OptionAt(List.SelectedRow) is { } option ? OptionText(option.Description + "_DESC") : ""));
        List.OnMouseOut(_ => Tooltip.SetText(""));

        int Measure(string id)
        {
            var text = new Text(100, 9, 0, 0);
            text.InitText(Context.Content.GetFont("FONT_BIG"), Context.Content.GetFont("FONT_SMALL"), Context.Language!, Context.Ui);
            text.SetText(Tr(id).Text);
            return text.GetTextWidth();
        }
    }

    private protected override bool IsListed(UserOptionInfo option) => option.Type != UserOptionType.KeyBinding;

    private protected override string ValueText(UserOptionInfo option) => option.Type switch
    {
        UserOptionType.Boolean => Tr(Application.Options.Draft.GetBool(option.Id) ? "STR_YES" : "STR_NO").Text,
        UserOptionType.Number => Application.Options.Draft.GetInt(option.Id).ToString(CultureInfo.InvariantCulture),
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
        List.SetCellText(row, 1, ValueText(option));
    }

    /// <summary>The number after a click.</summary>
    public static int Step(string id, int value, bool up, bool tftd)
    {
        var step = (up ? 1 : -1) * id switch
        {
            "changeValueByMouseWheel" or "FPS" or "FPSInactive" or "oxceWoundedDefendBaseIf" => 10,
            "oxceResearchScrollSpeedWithCtrl" or "oxceManufactureScrollSpeedWithCtrl" or "oxceReactionFireThreshold" => 5,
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
        "changeValueByMouseWheel" or "oxceWoundedDefendBaseIf" or "oxceReactionFireThreshold" => (0, 100),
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
