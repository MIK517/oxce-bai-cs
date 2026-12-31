using Oxce.Engine.Audio;
using Oxce.Gameplay.Campaigns;
using Oxce.Gameplay.Campaigns.World;
using Oxce.Mods.Rulesets.Runtime;

namespace Oxce.Engine.Geoscape;

/// <summary>
/// The sounds of what happens on the geoscape: a craft that takes off, a UFO that begins to hunt one, and the fights: each fact of an interception (<c>DogfightState</c>) at once, and the rounds of a base defense, which the host resolves in one command, in the time that <c>BaseDefenseState::nextStep</c> takes for them.
/// </summary>
public sealed partial class GeoscapeClient
{
    // BaseDefenseState's timer between two steps.
    private static readonly TimeSpan DefenseStep = TimeSpan.FromMilliseconds(250);

    // From a shot to its hit. The step of the shot sets the interval to 333, by which Timer::think then moves the start of the next one too: twice 333 without the 250 that are over.
    private static readonly TimeSpan DefenseFlight = TimeSpan.FromMilliseconds(2 * 333 - 250);

    private const int DefenseExplosions = 3;

    // The sounds of the last base defense that are still to come, by the time since its start.
    private readonly Queue<(TimeSpan At, int Sound)> _defenseSounds = new();
    private TimeSpan _defenseElapsed;

    private AudioService? Audio => _setup.Layer?.Audio;

    // Mod::getSound gives a silent one for Mod::NO_SOUND. One that has to be read first is not heard over a battle's screens.
    private void PlayNow(int sound)
    {
        if (sound != RuntimeInterfaceSounds.None) Audio?.Play(AudioService.GeoscapeSet, sound, wanted: () => !_battleShown);
    }

    /// <summary>What can be heard of a command's or a step's events.</summary>
    private void Hear(IReadOnlyList<ICampaignEvent> events)
    {
        if (Audio is not { } audio) return;
        var sounds = audio.Named;
        if (events.Any(static happened => happened is BaseDefenseFired))
        {
            // The defenses of another base may still be heard.
            ForgetSounds();
            foreach (var sound in DefenseSounds(events, sounds.UfoExplode)) _defenseSounds.Enqueue(sound);
        }
        foreach (var happened in events)
        {
            switch (happened)
            {
                case CraftDestinationChanged { TakesOff: true } leaving when _setup.Rules.Crafts.TryGet(leaving.CraftTypeId, out var craft):
                    audio.PlayOneOf(AudioService.GeoscapeSet, _setup.Rules.Crafts[craft].Value.TakeoffSounds, () => !_battleShown);
                    break;
                case UfoStartedHunting hunting:
                    PlayNow(hunting.Sound);
                    break;
                case UfoHuntHeard hunting:
                    PlayNow(hunting.Sound);
                    break;
                case InterceptionAction { Fact: InterceptionFact.Began }:
                    audio.PlayOneOf(AudioService.GeoscapeSet, sounds.DogfightStart, () => !_battleShown);
                    break;
                case InterceptionAction action:
                    PlayNow(action.Fact switch
                    {
                        InterceptionFact.CraftFired => action.Sound,
                        InterceptionFact.UfoFired => action.Sound == RuntimeInterfaceSounds.None ? sounds.UfoFire : action.Sound,
                        InterceptionFact.UfoHit => sounds.UfoHit,
                        InterceptionFact.CraftHit => sounds.InterceptorHit,
                        InterceptionFact.CraftDestroyed => sounds.InterceptorExplode,
                        InterceptionFact.UfoDestroyed => sounds.UfoExplode,
                        InterceptionFact.UfoCrashed => sounds.UfoCrash,
                        _ => RuntimeInterfaceSounds.None,
                    });
                    break;
            }
        }
    }

    /// <summary>The sounds of a base defense with their times since the firing began.</summary>
    /// <param name="events">The events of the command that resolved it.</param>
    /// <param name="explosion">The sound of a UFO that is destroyed.</param>
    public static IEnumerable<(TimeSpan At, int Sound)> DefenseSounds(IReadOnlyList<ICampaignEvent> events, int explosion)
    {
        // The first step only shows that the defenses begin.
        var (pass, time) = (0, DefenseStep);
        foreach (var happened in events)
        {
            if (happened is BaseDefenseFired shot)
            {
                // STR_GRAV_SHIELD_REPELS_UFO takes a step of its own, and one more names the facility before the one that fires it.
                time += (shot.Pass - pass + 2) * DefenseStep;
                pass = shot.Pass;
                if (shot.Result != BaseDefenseShotResult.NoAmmo) yield return (time, shot.FireSound);
                time += DefenseFlight;
                if (shot.Result == BaseDefenseShotResult.Hit) yield return (time, shot.HitSound);
            }
            else if (happened is BaseDefenseResolved { UfoDestroyed: true })
            {
                for (var count = 0; count < DefenseExplosions; count++) yield return (time += DefenseStep, explosion);
            }
        }
    }

    private void HearDefenses(TimeSpan elapsed)
    {
        if (_defenseSounds.Count == 0) return;
        _defenseElapsed += elapsed;
        while (_defenseSounds.TryPeek(out var next) && next.At <= _defenseElapsed)
        {
            _defenseSounds.Dequeue();
            PlayNow(next.Sound);
        }
    }

    /// <summary>A battle opens or another campaign is loaded: what is left of a base defense is not heard any more.</summary>
    private void ForgetSounds()
    {
        _defenseSounds.Clear();
        _defenseElapsed = TimeSpan.Zero;
    }
}
