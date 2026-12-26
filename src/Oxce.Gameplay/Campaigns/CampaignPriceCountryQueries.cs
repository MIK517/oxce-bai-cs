using Oxce.Mods.Rulesets.Runtime;
using Oxce.Scripting.Runtime;

namespace Oxce.Gameplay.Campaigns;

public sealed partial class CampaignState
{
    private static bool PriceCountryQuerySupported(string name) => name is
        "GeoscapeGame.getCountries.init" or "GeoscapeGame.getCountries.list" or
        "Country.getRuleCountry" or "Country.getCurrentFunding" or "RuleCountry.getFundingCap" or
        "Country.getPact" or "Country.getCurrentActivityXcom" or "Country.getCurrentActivityAlien";

    private ScriptBindingResult InvokePriceCountryQuery(string name, Span<ScriptRuntimeValue> args)
    {
        var receiver = args[0].Reference;
        if (GeoscapeCountryQueries.IsList(name))
        {
            GeoscapeCountryQueries.InvokeList(name, args, _countries);
            return ScriptBindingResult.Success;
        }
        switch (name)
        {
            case "Country.getRuleCountry":
                args[1] = ScriptRuntimeValue.FromReference(receiver is CountryState country ? _content.RuntimeRules.Countries[country.Rule].Value : null);
                break;
            default:
                args[1] = ScriptRuntimeValue.FromScalar(receiver switch
                {
                    CountryState owner => GeoscapeCountryQueries.Value(name, owner),
                    RuntimeCountryRule rule => rule.FundingCap,
                    _ => 0,
                });
                break;
        }
        return ScriptBindingResult.Success;
    }
}
