using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Contracts;
using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Battles;

/// <summary>
/// The const getters of <c>BattleGame</c>, <c>GeoscapeGame</c>, <c>Time</c>, <c>Country</c> and <c>RuleCountry</c> (Phase 7 branch 8 S1), from
/// <c>SavedBattleGame::ScriptRegister</c> (<c>SavedBattleGame.cpp:3708</c>), <c>SavedGame::ScriptRegister</c> (<c>SavedGame.cpp:3695</c>) and <c>Country::ScriptRegister</c>. A script
/// holds a <c>BattleGame</c> where a writable parser hands it the battle (the receiver is <see cref="BattleState"/>) and reaches the geoscape through it: the game is
/// the <see cref="CampaignState"/> the battle's link names, its time the <see cref="CampaignTime"/>, its countries <see cref="CampaignState.CountryState"/>. A null receiver
/// answers the default of each result, as the reference's wrappers do; a battle with no campaign link has no geoscape game (null). The tag getters are in
/// <c>BattleScriptTagBindings.cs</c>.
/// </summary>
internal static partial class BattleScriptBindings
{
    private static void RegisterGame()
    {
        // BattleGame (SavedBattleGame).
        Int<BattleState>("BattleGame.difficultyLevel", (_, b, _) => b.CampaignLink?.Difficulty ?? 0);
        Int<BattleState>("BattleGame.getAlienItemLevel", (_, b, _) => b.AlienItemLevel);
        Int<BattleState>("BattleGame.getReinforcementsItemLevel", (_, b, _) => b.ReinforcementsItemLevel);
        Int<BattleState>("BattleGame.getAnimFrame", (_, b, _) => b.AnimFrame);
        Int<BattleState>("BattleGame.getDepth", (_, b, _) => b.Depth);
        Int<BattleState>("BattleGame.getGlobalShade", (_, b, _) => b.GlobalShade);
        Int<BattleState>("BattleGame.getSize.getX", (_, b, _) => b.Map.Width);
        Int<BattleState>("BattleGame.getSize.getY", (_, b, _) => b.Map.Length);
        Int<BattleState>("BattleGame.getSize.getZ", (_, b, _) => b.Map.Height);
        Int<BattleState>("BattleGame.getTurn", (_, b, _) => b.Turn);
        Int<BattleState>("BattleGame.getTurnSide", (_, b, _) => (int)b.Side);
        Ref<BattleState>("BattleGame.getGeoscapeGame", (_, b, _) => b.CampaignLink?.Campaign);
        // getTile(x, y, z): SavedBattleGame::getTile answers null for a position off the map.
        Ref<BattleState>("BattleGame.getTile", (h, b, a) =>
        {
            var (x, y, z) = (a[2].Scalar, a[3].Scalar, a[4].Scalar);
            var map = b.Map;
            return (uint)x < (uint)map.Width && (uint)y < (uint)map.Length && (uint)z < (uint)map.Height ? h.Tile(map.TileIndex(new BattlePosition(x, y, z))) : null;
        });

        // GeoscapeGame (SavedGame).
        Int<CampaignState>("GeoscapeGame.difficultyLevel", (_, c, _) => (int)c.Difficulty);
        Int<CampaignState>("GeoscapeGame.getDaysPassed", (_, c, _) => c.DaysPassed);
        Int<CampaignState>("GeoscapeGame.getMonthsPassed", (_, c, _) => c.MonthsPassed);
        // The time is one object for a battle's whole run (the reference's getTime returns the game's own), so two reads compare equal.
        Ref<CampaignState>("GeoscapeGame.getTime", (h, c, _) => h.GameTime is CampaignTime time && time == c.Time ? h.GameTime : h.GameTime = c.Time);
        Int<CampaignState>("GeoscapeGame.isResearched", (_, c, a) => a[2].Reference is string id && c.IsResearchFinished(id) ? 1 : 0);
        foreach (var name in new[] { "GeoscapeGame.getCountries.init", "GeoscapeGame.getCountries.list" })
            Raw(name, (_, _, a) => GeoscapeCountryQueries.InvokeList(name, a, a[0].Reference is CampaignState campaign ? campaign.CountryStates : []));

        // Time (GameTime).
        foreach (var name in new[] { "getSecond", "getMinute", "getHour", "getDay", "getMonth", "getYear", "getDaysPastEpoch", "getSecondsPastMidnight" })
            Raw("Time." + name, (_, declaration, a) => Set(a, a[0].Reference is CampaignTime time ? CampaignTimeScriptValues.Value(declaration.Name, time) : 0));

        // Country and RuleCountry.
        foreach (var name in new[] { "getCurrentActivityAlien", "getCurrentActivityXcom", "getCurrentFunding", "getPact" })
            Int<CampaignState.CountryState>("Country." + name, (_, c, _) => GeoscapeCountryQueries.Value("Country." + name, c));
        Ref<CampaignState.CountryState>("Country.getRuleCountry", (h, c, _) => h.Rules.Countries[c.Rule].Value);
        Int<RuntimeCountryRule>("RuleCountry.getFundingCap", (_, r, _) => r.FundingCap);
    }
}
