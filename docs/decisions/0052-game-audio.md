# ADR 0052: Game audio: a client audio service, music sources, MIDI and AdLib

Status: accepted for Phase 8 (planning slice, 2026-12-13). Implemented by Phase 8 branch 5
([Phase 8 plan](../phase-8-plan.md)), whose own decisions are in [ADR 0057](0057-game-audio-playback.md); the fades named
below come with the videos, their only caller, in branch 11. Builds on [ADR 0006](0006-sdl3-audio-and-owned-mixer.md)
(SDL3 device, owned mixer) and [ADR 0007](0007-music-decoding-and-synthesis.md) (streamed music sources, corpus-driven
formats).

## Context

The managed mixer, the SDL3 playback device and the CAT, GM and WAVE codecs exist, but only the `--sdl-audio-smoke`
command uses them: the campaign opens no device, nothing projects `soundDefs` or `musics`, and no OGG, MP3, FLAC,
MIDI or OPL player exists ([audit](../project-audit-2026-12-13.md), UI5). ADR 0007 leaves package selection to this
phase.

## Decision

**A client audio service** in `Oxce.Engine` owns playback for the screens: music (one track, fades, the reference's
track choice per state and `SelectMusicTrackState`), UI sounds (button presses), the geoscape's and the battle's
sounds (positional by the camera, as the reference pans them). It plays sounds the screens name and the cues the
battle's event payloads carry (ADR 0050); it decides nothing about gameplay. The app opens the SDL3 device at start;
when that fails it falls back to `NullAudioOutput` and mutes, as the reference sets `Options::mute`
(`Game.cpp:696,716`), and the options screen shows `OptionsNoAudioState` in place of the audio page
(`OptionsBaseState.cpp:279-286`). The volumes apply live; the sample rate and the format options take effect after a
restart, as the reference's do (`OptionsAudioState.cpp:179`).

**Content.** The presentation projection (ADR 0049) gains the sound sets (the original CATs, `extraSounds` with the
reference's per-mod offsets), `soundDefs`, `musics` with the reference's lookup order (preferred format first, then
FLAC, OGG, MP3, MOD, WAV, AdLib, GM CAT, MIDI; `preferredMusic`, `preferredSound`).

**Decoders**, each a pull-based source (ADR 0007), reviewed for license, maintenance, allocation and Native AOT in
the slice that adds it: OGG Vorbis and MP3 by maintained managed packages (candidates NVorbis and NLayer, both MIT),
FLAC and WAV by owned decoders. (As reviewed in S4: NLayer passes for its decoder of MP3 frames, NVorbis does not, so OGG
has an owned decoder; [ADR 0057](0057-game-audio-playback.md), "The packages reviewed in S4" and "As built in S4b".) Tracker MOD is not supported: no corpus music rule selects it, the lookup moves to
the next format with a diagnostic, and the assets matrix records it as out of scope by this ADR.

**MIDI** (TFTD's files, UFO's `GM.CAT` through the existing converter) feeds a managed SF2 synthesizer (candidate
MeltySynth, MIT). The sound font is the user's choice in the options; the port ships a default only if one with a
documented redistribution licence is found, and without a font MIDI tracks fall to the next format in the lookup.
(As decided on 2026-12-29: the port ships a font of medium size as the default, once S11 has checked it, and the player can choose a file of their own or the system's
instruments instead; [ADR 0057](0057-game-audio-playback.md), "MIDI needs a sound font".)

**AdLib** (`ADLIB.CAT`, `AINTRO.CAT`) is a managed port of the reference's `src/Engine/Adlib` (`fmopl`, `adlplayer`),
under the reference's licence terms, producing PCM through the same source contract. Tests pin event progression,
looping and duration on bounded output; samples need not match.

## Consequences

- The assets matrix's sound and music rows become compatible, MOD out of scope by this ADR.
- New packages are added only after their review; a package that fails it is replaced by an owned decoder in the
  same slice.
- Video playback's sound (FLC's PCM records) uses the same service in branch 11.
