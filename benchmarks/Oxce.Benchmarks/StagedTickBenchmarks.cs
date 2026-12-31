using BenchmarkDotNet.Attributes;
using Oxce.Core.Random;
using Oxce.Gameplay.Campaigns;
using Oxce.Mods.Rulesets.Content;
using static Oxce.Benchmarks.PublicCampaignFixtures;

namespace Oxce.Benchmarks;

/// <summary>
/// One midnight tick of a populated world, run on a shadow copy that is adopted, as every ten-minute and longer tick is (Phase 8
/// branch 6, ADR 0058), and with the same steps directly on the campaign. The difference is the cost of a promotion: a
/// capture, a restore, the validators and the adoption, 144 times a day.
/// </summary>
[MemoryDiagnoser]
[InvocationCount(1)]
public class StagedTickBenchmarks
{
    private RuntimeContent _content = null!;
    private CampaignSnapshot _snapshot = null!;
    private CampaignState _campaign = null!;

    /// <summary>Flying UFOs in the world.</summary>
    [Params(8, 128)]
    public int Ufos { get; set; }

    [Params(false, true)]
    public bool Promoted { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _content = LoadContent(["strategic-world.rul"]);
        var initial = PlacedCampaign(_content, new CampaignTime(5, 1, 1, 1999, 23, 59, 55));
        initial = initial with
        {
            World = initial.World with
            {
                Missions = [Mission(4, "MISSION_SCOUT", Ufos)],
                Ufos = [.. Enumerable.Range(0, Ufos).Select(index => FlyingUfo(10 + index, 4 + index, "UFO_SCOUT", 4,
                    1.0 + index * 0.01, -0.2 - index * 0.002, 50))],
            },
        };
        _snapshot = WithNextId(initial, "STR_UFO", 4 + Ufos);
        Restore();
        if (Advance() != 1) throw new InvalidOperationException("The midnight tick did not run.");
    }

    /// <summary>Every invocation is a fresh midnight tick; the promotion level is set outside the measurement.</summary>
    [IterationSetup]
    public void Restore()
    {
        CampaignState.PromotedFrom = Promoted ? CampaignState.PromotionLevel : CampaignState.NeverPromoted;
        _campaign = CampaignState.Restore(_snapshot, _content, new SplitMix64RandomSource(40));
    }

    [Benchmark]
    public int Advance() =>
        ((CampaignTimeAdvanced)_campaign.Execute(new AdvanceCampaignTime(1)).Events[0]).Summary.TickCount;
}
