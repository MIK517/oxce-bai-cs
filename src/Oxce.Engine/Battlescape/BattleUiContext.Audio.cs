using Oxce.Gameplay.Contracts;

namespace Oxce.Engine.Battlescape;

/// <summary>What is heard of the battle (ADR 0057): the sounds of what its screens show, its music and the ambience of its terrain. The host says what there is, and nothing of the battle waits for it.</summary>
public sealed partial class BattleUiContext
{
    private const string DefaultMusic = "GMTACTIC";

    // As the host told the battle when its screens were made: while its end is still shown, the host may have none any more.
    private int _depth;
    private string _music = "";
    private BattleAmbience _ambience = BattleAmbience.None;

    /// <summary>The steps of the animation until the next random ambience.</summary>
    private int _ambienceDelay;

    /// <summary>
    /// What the battle, or its next stage, is heard by, and the music of <c>BattlescapeState</c>'s constructor. The reference makes that state when the briefing is confirmed, before the inventory and also when no alien is left to fight; with
    /// <c>oxcePlayBriefingMusicDuringEquipment</c> its first <c>init</c> plays the music instead, after the inventory.
    /// </summary>
    private void MakeBattlescape()
    {
        if (Queries.QueryBattle() is { } battle) (_depth, _music, _ambience, _ambienceDelay) = (battle.Depth, battle.Music, battle.Ambience, battle.Ambience.CurrentDelay);
        if (!Layer.Ui.BriefingMusicDuringEquipment) PlayMusic();
    }

    internal void PlayMusic() => Layer.Audio?.PlayMusic(_music.Length == 0 ? DefaultMusic : _music);

    /// <summary><c>BattlescapeState::init</c>: the terrain's repeated sound, unless it is heard already, and the ambience's volume.</summary>
    internal void LoopAmbience()
    {
        if (Layer.Audio is not { } audio) return;
        audio.AmbientVolume = _ambience.Volume;
        if (_ambience.Loop != BattleAmbience.NoSound) audio.LoopAmbience(Layer.Content.BattleSoundSet(_depth), _ambience.Loop);
    }

    /// <summary><c>Map::animate</c>: one of the terrain's random sounds when its time has come, over whatever plays as the ambience. The choices are this client's own.</summary>
    internal void StepAmbience()
    {
        if (_ambience.Random.Count == 0 || --_ambienceDelay > 0) return;
        _ambienceDelay = BattleAmbience.DrawDelay(_ambience.MinimumDelay, _ambience.MaximumDelay, Seedless);
        Layer.Audio?.PlayAmbience(Layer.Content.BattleSoundSet(_depth), _ambience.Random[Seedless.NextExclusive(_ambience.Random.Count)], IsShown);
    }

    /// <summary><c>playUnitResponseSound</c>: a unit of the player's answers, or not, by the rules' chance and this client's own choices. One that still speaks lets no other begin.</summary>
    internal void Respond(int unitId, BattleUnitResponse response)
    {
        if (!Layer.Content.HasUnitResponses || !Layer.Ui.UnitResponses || Layer.Audio is not { } audio) return;
        var chance = Layer.Content.UnitResponseChances[(int)response];
        if (chance < 100 && Seedless.NextInclusive(0, 99) >= chance) return;
        if (Queries.QueryUnitResponses(unitId, response) is not { Count: > 0 } sounds) return;
        var sound = sounds[sounds.Count == 1 ? 0 : Seedless.NextExclusive(sounds.Count)];
        if (sound >= 0) audio.PlayResponse(Layer.Content.BattleSoundSet(_depth), sound, IsShown);
    }

    private void Hear(BattleSoundCue cue) => Layer.Audio?.Play(Layer.Content.BattleSoundSet(cue.OnSurface ? 0 : _depth), cue.Sound, cue.Angle, IsShown);

    /// <summary>Whether a sound that had to be loaded first is still wanted: not once the battle's screens are gone. A window that closes with its own sound, as the medikit's, leaves the battlescape.</summary>
    private bool IsShown() => Layer.Screens?.States.Any(state => state is BattlescapeState or InventoryState) == true;
}
