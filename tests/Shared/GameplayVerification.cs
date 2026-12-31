using System.Runtime.CompilerServices;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;

namespace Oxce.TestSupport;

/// <summary>Turns on the gameplay self-checks that only tests run.</summary>
internal static class GameplayVerification
{
    /// <summary>
    /// Every test recomputes each shared per-tick flight projection read (ADR 0033) and compares the first shadow
    /// copies of each campaign with it (ADR 0058). With <c>OXCE_VERIFY_STAGING=1</c>, the staged mode, ten-minute and
    /// five-second ticks run on an adopted shadow too, as every longer tick does (on real mods a part of the five-second ones),
    /// and every shadow is compared; that run is slower and is made at slice validation rather than on every build.
    /// </summary>
    [ModuleInitializer]
    internal static void Enable()
    {
        CampaignWorld.VerifySharedFlights = true;
        CampaignState.CompareNewShadows = true;
        // Fixture-sized forecast work bounds; tests on real mods switch to the production bounds.
        CampaignWorld.FixtureWorkBoundsEverywhere = true;
        CampaignState.StageEveryTickEverywhere = Environment.GetEnvironmentVariable("OXCE_VERIFY_STAGING") == "1";
    }
}
