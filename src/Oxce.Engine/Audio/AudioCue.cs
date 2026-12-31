namespace Oxce.Engine.Audio;

public enum AudioCueKind
{
    /// <summary><c>Sound::play</c>.</summary>
    Sound,

    /// <summary><c>Sound::loop</c>.</summary>
    Loop,

    /// <summary><c>Music::play</c>, once.</summary>
    Track,

    /// <summary><c>Music::play</c>, for ever; a track of AdLib ignores that.</summary>
    LoopedTrack,

    /// <summary><c>Sound::stop</c>, or <c>Sound::stopLoop</c> and <c>Music::stop</c> for one bus.</summary>
    Stop,
}

public enum AudioCueOutcome
{
    /// <summary>The sound is being read, or the track opened; the cue starts when it is ready.</summary>
    Loading,

    /// <summary>A voice took it; for a stop, what played was stopped.</summary>
    Played,

    /// <summary>No voice was free, the channel was in use, or the screen was gone before the sound was ready; for a track, another one or a stop came before it was open.</summary>
    Dropped,

    /// <summary>The set has the index, or the track is there, but without samples.</summary>
    Silent,

    /// <summary>No set has the sound, or nothing has the track.</summary>
    Missing,

    /// <summary>The file is damaged or of a format without a decoder.</summary>
    NotDecodable,

    /// <summary>There is no device (<c>Options::mute</c>), or no content yet.</summary>
    Muted,
}

/// <summary>An entry of the cue log (ADR 0057): what a player would have heard, by name, without samples.</summary>
/// <param name="Kind">What was asked for.</param>
/// <param name="Set">The sound set, or the track's name; empty for a stop.</param>
/// <param name="Index">The sound's index in the set; 0 for a track.</param>
/// <param name="Bus">The bus asked for; null for a stop of every sound.</param>
/// <param name="Angle">The direction it comes from in degrees, 0 for the middle.</param>
/// <param name="Outcome">What became of it.</param>
/// <param name="Track">The track that <see cref="AudioService.PlayMusic(string, int)"/> chose and opened for the name; null for any other cue.</param>
public sealed record AudioCue(AudioCueKind Kind, string Set, int Index, AudioBus? Bus, int Angle, AudioCueOutcome Outcome, string? Track = null);
