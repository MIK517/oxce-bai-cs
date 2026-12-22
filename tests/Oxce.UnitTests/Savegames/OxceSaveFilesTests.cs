using Oxce.Core.Options;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Savegames.Oxce;
using Xunit;

namespace Oxce.UnitTests.Savegames;

/// <summary>The names of the save files: SaveGameState's constructors and sanitizeFilename (Phase 8 branch 2 S6).</summary>
public sealed class OxceSaveFilesTests
{
    [Theory]
    [InlineData("0", "5", 20, "_autogeo_.asav")]
    [InlineData("-1", "5", 20, "_autogeo_.asav")]
    [InlineData("5", "1", 20, "_autogeo_.asav")]
    [InlineData("5", "11", 20, "_autogeo_.asav")]
    [InlineData("5", "3", 0, "_autogeo_.asav")]
    [InlineData("5", "2", 5, "_1_autogeo_.asav")]
    [InlineData("5", "10", 49, "_9_autogeo_.asav")]
    [InlineData("5", "3", 15, "_0_autogeo_.asav")]
    public void TheGeoscapesAutosaveTakesItsSlotsInTurn(string frequency, string slots, int day, string file) =>
        Assert.Equal(file, OxceSaveFiles.ForGeoscape(UserOptions.Defaults.With("oxceGeoAutosaveFrequency", frequency).With("oxceGeoAutosaveSlots", slots), day));

    [Theory]
    [InlineData("5", "1", 20, "_autobattle_.asav")]
    [InlineData("5", "11", 20, "_autobattle_.asav")]
    [InlineData("5", "3", 0, "_autobattle_.asav")]
    [InlineData("5", "2", 1, "_0_autobattle_.asav")]
    [InlineData("5", "2", 5, "_1_autobattle_.asav")]
    [InlineData("5", "10", 49, "_9_autobattle_.asav")]
    // The reference divides by zero.
    [InlineData("0", "3", 5, "_autobattle_.asav")]
    public void TheBattlesAutosaveTakesItsSlotsInTurn(string frequency, string slots, int turn, string file) =>
        Assert.Equal(file, OxceSaveFiles.ForBattle(UserOptions.Defaults.With("autosaveFrequency", frequency).With("autosaveSlots", slots), turn));

    [Theory]
    [InlineData(CampaignSaveKind.Ironman, false, false, "save.sav")]
    [InlineData(CampaignSaveKind.Autosave, true, false, "_1_autogeo_.asav", 4)]
    [InlineData(CampaignSaveKind.Autosave, true, false, "_autogeo_.asav")]
    [InlineData(CampaignSaveKind.BattleTurnOne, true, true, "save.sav")]
    [InlineData(CampaignSaveKind.BattleTurnOne, true, false, "save.sav")]
    [InlineData(CampaignSaveKind.BattleTurnOne, false, true, "_2_autobattle_.asav")]
    [InlineData(CampaignSaveKind.BattleTurnOne, false, false, null)]
    public void ARequestedSaveHasItsFile(CampaignSaveKind kind, bool ironman, bool autosave, string? file, int day = 0)
    {
        var options = UserOptions.Defaults.With("autosaveSlots", "3").With("oxceGeoAutosaveFrequency", "1").With("oxceGeoAutosaveSlots", "3");
        Assert.Equal(file, OxceSaveFiles.ForRequest(new CampaignSaveRequested(kind, Day: day), ironman, autosave, "save.sav", options, 10));
    }

    [Fact]
    public void AnInstantSaveIsNamedByItsSecond() =>
        Assert.Equal("Instasave_2026-02-03_04-05-06.sav", OxceSaveFiles.ForInstant(new DateTime(2026, 2, 3, 4, 5, 6, 789)));

    [Theory]
    [InlineData("a<b>c:d*e|f\"g'h/i?j\0k\\l", "a_b_c_d_e_f_g_h_i_j_k_l.sav")]
    [InlineData("Кампания 1.5 (é)!", "Кампания 1.5 (é)!.sav")]
    [InlineData("..", "...sav")]
    [InlineData("", ".sav")]
    public void ANameLosesTheCharactersAFileCannotHave(string name, string file) => Assert.Equal(file, OxceSaveFiles.ForName(name));
}
