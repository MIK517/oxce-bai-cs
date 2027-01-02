using System.Runtime.CompilerServices;
using Oxce.Gameplay.Campaigns;

namespace Oxce.TestSupport;

/// <summary>Turns on the gameplay self-checks that only tests run.</summary>
internal static class GameplayVerification
{
    /// <summary>
    /// Every test compares the first shadow copies of each campaign with it, and has each campaign without a battle judged after every command,
    /// with the next tick tried on a copy of its own where time could go on (ADR 0058). With <c>OXCE_VERIFY_STAGING=1</c>, the staged mode, the
    /// five-second ticks without an event run on an adopted shadow too, as every longer tick does (on real mods a part of them),
    /// and every shadow is compared; that run is slower and is made at slice validation rather than on every build.
    /// </summary>
    [ModuleInitializer]
    internal static void Enable()
    {
        CampaignState.CompareNewShadows = true;
        CampaignState.StageEveryTickEverywhere = Environment.GetEnvironmentVariable("OXCE_VERIFY_STAGING") == "1";
    }
}
