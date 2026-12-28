# ADR 0057: Game audio played: the service, its sources, the lookup and who chooses a sound

Status: accepted for Phase 8 (branch 5 planning slice, 2026-12-28). To be implemented by Phase 8 branch 5 ([Phase 8
plan](../phase-8-plan.md#branch-5--game-audio)), which records what it changes. Builds on [ADR
0006](0006-sdl3-audio-and-owned-mixer.md), [ADR 0007](0007-music-decoding-and-synthesis.md), [ADR
0037](0037-host-authoritative-session.md), [ADR 0049](0049-presentation-layer.md), [ADR 0050](0050-battle-presentation.md)
and [ADR 0052](0052-game-audio.md), whose decisions stand.

## Context

ADR 0052 chose the parts: a client audio service, streamed sources, two decoder packages, an owned FLAC decoder, a
managed SF2 synthesizer and a port of the reference's AdLib player. Reading the reference and the corpus against the port
shows what is still to be decided:

- `Mod::loadVanillaResources` and `Mod::loadExtraResources` decode every sound and open every track at the start. The private mods hold over
  4,200 audio files, about 530 MB; one Rosigma WAV alone has 13.9 MB.
- Most of the mods' OGG files are sounds and not music: 1,049 files of 40k and 790 of Rosigma are under `Resources`, 38 and 67 under
  `SOUND`; the sound sets name 991 for 40k and 1,655 with Rosigma. So its decoder serves both. Rosigma's MP3 (20) and FLAC (4) files there are named by no
  rule, but the reference takes both formats as sounds, so their decoders serve both too.
- The mixer plays clips held in memory only, and its device callback holds the mixer's lock.
- The reference opens a track when the mod is loaded and thus knows then which format works. The port's resolver takes the first
  file that exists, with no preferred format, no catalogs and no way on after a decoder's failure.
- TFTD's music is MIDI and nothing else. The port has no sound font, and none may be shipped without a documented licence.
- Some sounds are chosen outside the game's stream (`RNG::seedless`: a popup's sound, a track, a unit's response, a random ambience), others with a draw
  from it (`RNG::generate`: panic and berserk, `selectBaseSound`, `startDogfightSound`, a craft's `selectSound` and `takeoffSound` by
  `RuleCraft::getRandomSound`).
- The geoscape is still the 640x400 client, which branch 7 rebuilds. Its dogfights and base defences raise no sounds.
- `selectBaseSound` and `startDogfightSound` are read with the offsets of `BATTLE.CAT` and played from `GEO.CAT` (`Mod.cpp:3432-3433`,
  `InterceptState.cpp:68`, `DogfightState.cpp:769`).

## Decision

**One service, named sounds.** `Oxce.Engine` has one audio service for each client. The app makes it and hands it to the screens through
`ScreenContext` and `BattleUiContext`. A screen names a sound (its set, index, depth and angle) or a track (its name, as
`Mod::playMusic` takes it) and never a file, a clip or a bus. The service decides nothing about gameplay, and nothing in gameplay waits for it or
knows whether anything was heard. The state of the music (`_playingMusic`, the current track of `SelectMusicTrackState`) is the service's.

**A cue log.** The service keeps the last cues that it was given, bounded: what was asked for (sound or track, bus, angle, loop, stop) and what became of
it (played, dropped, missing, not decodable, muted). It does so without a device too, so tests, the unattended runs and the phase's full-flow acceptance
read what a player would have heard. It holds names and indices, no samples.

**Buses follow the reference's channels** (`Game::initAudio`): 11 effect voices, 2 for the interface, 1 each for the ambience, the unit
responses and the music.

- A new effect without a free voice is dropped, as in the reference. A third interface sound takes a free effect voice, as `Mix_GroupAvailable`
  answers -1 for a full group; today's mixer stops the oldest one instead.
- The terrain's looped ambience starts only when nothing plays on its channel (`Sound::loop`), a unit's response likewise. A random ambience
  does not ask: it replaces what plays there, the loop included (`SavedBattleGame::playRandomAmbientSound`, `play(3)`), and the loop comes back
  at the next `BattlescapeState::init`, once the random one has ended. The port does the same.
- The volumes go through `AudioVolumeCurve`. The ambience has the sound volume times the terrain's `ambientVolume` in a battle, limited to the
  maximum as `Mix_Volume` limits it (40k's rules go up to 1.20), and half of the sound volume elsewhere.
- `StereoSound` off plays every sound in the middle. `backgroundMute` sets the volumes to 0 while the window is minimised or without focus.
- At a music volume of 0, by `backgroundMute` or by the slider, streamed and MIDI music goes on unheard, but AdLib stands still and goes on from the
  same place later: `AdlibMusic::player` returns before any tick when the option or the mixer's volume is 0 (cut to whole steps, so at the option's 0
  to 4). The port does the same: the AdLib voice takes nothing from its buffer meanwhile.
- The service has no fades, which ADR 0052 names: only `VideoState` fades (the channels and the music, 900 ms, `VideoState.cpp:486-506`), so branch 11
  adds them with the videos.

**Sounds are decoded when first asked for**, off the frame loop, into a cache bounded by bytes; the cue starts when its clip is ready. A sound that
cannot be decoded is one diagnostic and silence, and its later cues are silent without another. This differs from the reference, which has all in
memory: the first use of a long sound may start some milliseconds late. A cue whose screen or battle is gone before its clip is ready is dropped.

**The shared sounds are counted in the Windows file.** The number of sounds of `GEO.CAT` and `BATTLE.CAT` that all mods share is part of the compiled content, which does not depend on the
options, and comes from the Windows edition's file wherever it is there. The reference counts the file that `preferredSound` had it load. The original editions have equally many (14 and 55); only a mod that
replaces one edition's file by one of another length, for a player who prefers the DOS files, gives other indices than the reference.

**Music is streamed.** A source gives PCM on demand (ADR 0007). A worker decodes ahead into a buffer; the device's callback only copies from it and never
reads a file, decodes, allocates or waits for the worker. An empty buffer is silence, counted in the service's telemetry. A loop goes on without a
gap, by a seek or by opening the source again. No format's type leaves the formats and engine projects.

**The lookup goes on until a track opens.** The order is the reference's: `preferredMusic` first, then FLAC, OGG, MP3, MOD, WAV, AdLib, GM CAT, MIDI
(`Mod.cpp:6101-6160`, `loadMusic`). A format is passed over when its file or catalog entry is missing, when its source cannot be opened, or when it is MOD
(ADR 0052). The mod's load only
notes which files and catalog entries each track has; the first use opens one, and the format found is kept until the options or the mods change.
`Mod::getRandomMusic` and `SelectMusicTrackState` know only tracks that loaded. So here a track without a file or entry is in neither, and one whose sources
all fail to open leaves both and another is drawn. A name without any track is one diagnostic, and what plays goes on, as in the reference (`_muteMusic`). A stream of
`GM.CAT` that cannot be converted is passed over too, where the reference keeps an empty, silent track.

**How often a track plays** depends on its source, as in the reference. A file or a MIDI track loops, but `GMSTORY`, `GMWIN` and `GMLOSE` play once
unless `musicAlwaysLoop` is on (`Mod::playMusic`). That holds for `playMusic` only: a track that the player chooses in `SelectMusicTrackState` is played by
`Music::play` with its default of -1 and loops, those three too. That screen sets only the current track and leaves `_playingMusic`, so a later `playMusic` of the name
that was playing before does not replace the choice. AdLib ignores that count (`AdlibMusic::play(int)`): a track repeats where its own data says so (the
loop opcode), those three get no special treatment, and one that reaches its end stays silent, or with `musicAlwaysLoop` starts again.

**AdLib is synthesised at a fixed rate**, 44,100 Hz with the reference's tick of 629 frames, and resampled by the mixer like every other source. `audioBitDepth` 8 turns it off, as in the
reference. The port of `fmopl` is a derived work of LGPL 2.1+ code and that of `adlplayer` of GPL 3 code: both keep their notices, and `NOTICE.md` names them. The chip's
state belongs to a source, not to the process, so two sources can exist at once.

**MIDI needs the user's sound font.** The option `portSoundFont` (the port's own list, ADR 0046) names an SF2 file; empty, the first `.sf2` by name in the user
folder's `SoundFonts` is taken. Without one, MIDI and GM CAT are passed over with one diagnostic that names the option and the folder. UFO then still has AdLib;
**the original TFTD has no music**, since it has MIDI only. The port ships and downloads no font until the maintainer has chosen one with a documented
licence. The font is read once, bounded in size, and a damaged one counts as none.

**Packages** are reviewed in the slice that adds them (ADR 0052). As of 2026-12-28 NuGet has NVorbis 0.10.5 (from 2022; 1.0 is a release
candidate), NLayer 3.1.1 (MIT, no dependencies) and MeltySynth 2.4.1 (MIT, .NET Standard 2.1). NVorbis's page names no licence; the review takes it
from the package itself. Input is a mod's file and so untrusted: each source has limits on its rate, channels, length and header sizes, tested with cut and damaged files.

**Who chooses a sound.**

- The client, with randomness of its own that touches no game stream: a window's popup sound, one of several tracks, whether a unit responds and with which sound, the
  next random ambience and the time until it, one of `selectBaseSound`, of `startDogfightSound` and of a craft's `selectSound` and
  `takeoffSound` (no draw from the game's stream, where the reference takes one: a difference like that of ADR 0042). The saved `currentAmbienceDelay` stays as the host has it (ADR 0039): it is presentation only.
- The host, without a draw (`BattleState.DrawSound`), for all that several players hear alike: the battle's sounds as before, and now the panic and berserk sounds.
  This replaces two points of [ADR 0042](0042-battle-turns-intentional-differences.md) ("The panic message"): the sound is no longer the client's choice, and
  `UnitPanicked` carries the chosen sound in place of the yes or no, also to X-COM's viewers of a unit they do not see. That tells them which
  sound it was, as the reference plays it to its player, seen or not. Who receives the event and what else is left out of it stay as ADR 0042 has them, and
  so does the missing draw from the game's stream.
- A unit's lists of responses are resolved by the host (`BattleUnit::prepareUnitResponseSounds`) and told for the viewer's own units only. The
  soldier's name comes first, as `Soldier::getName(true)` gives it, with the stat string ("Name/stats") if there is one: if one of the four lists has it, the
  search ends, and the lists without it stay empty. A unit that is no soldier has no name there (`BattleUnit::_name` is empty). It takes its type's lists, as does a
  soldier whose name is in none (by gender), each replaced by the armor's list for its gender where that is not empty.

**The geoscape's sounds are the host's facts and the client's cues.** The dogfight and the base defence say what happened (a shot, a hit, an explosion, with the rule's sound index) at the
places where the reference plays; the client names the sound. Branch 5 plays them, the alerts and the music on the present client. The 640x400 screens get no button and popup sounds:
these come with the widgets, screen by screen, in branches 7 to 9. `selectBaseSound` and `startDogfightSound` keep the offsets of `BATTLE.CAT` and the set `GEO.CAT`,
as the mods are written for them.

**A restart of the content** (`StartState`) stops everything and opens the device again, since the sample rate may have changed. A device that fails or is lost
leaves the service on `NullAudioOutput`, and `OptionsNoAudioState` stands in for the audio page.

**As built in S2.** Where the service differs from the reference, or this record left it open:

- A button's press is heard also when its screen is gone before the sound is ready, unlike other cues: most presses close their screen. It and the popups are read with the content, so this matters only after the cache has dropped them.
- A game that is mute logs the cues with the same names and the outcome "muted", and reads no sound file. It stays mute until the program ends, as `Options::mute` does.
- A device counts as lost when its callback fails. SDL itself moves the stream when the system's default device changes.
- `audioChunkSize` is a wish that the system may not follow, and the raised value (512 frames for each 11,025 Hz) is not written back into the options, as the reference does. A sample rate that the port does not support leaves the game mute.
- The output has always 16 bits. `audioBitDepth` 8 only turns AdLib off.
- The window's regained focus always ends the silence of `backgroundMute`. In the reference a game whose option is turned off in the background stays silent.
- `StereoSound` counts from the next sound, not only after a restart.
- A second loop of the ambience, or a second response, finds the channel in use also while the first one's sound is still being loaded.
- The unattended runs of the game, `--sdl-menu-smoke` and `--campaign-sdl-smoke`, use SDL's dummy driver, whatever the environment asks for, and fail without a device. `--sdl-audio-smoke` is there to test a device: it plays a tone on the system's unless the environment names the dummy driver, as CI does.

**As built in S3.** How a track is streamed, where this record left it open:

- Each track has a thread of its own that decodes 2 s ahead and closes the file; one that never got its thread is closed by whoever drops it. The device's callback shares two counters with it and no lock. It does not wake the thread, which looks for room every quarter of a second.
- A track is opened on another thread, with its first piece decoded. The one that plays goes on until then, where the reference changes them at once, and stays if the new one cannot be opened. Of several tracks asked for meanwhile only the last is played; the others are logged as dropped. A pause meanwhile holds the new track too.
- A track shorter than a piece (4,096 frames) is kept in memory and read once: an archive's entry is opened again at each repeat, which for a track of a few frames would be thousands of times a second. A longer one is opened again at most once in a piece.
- Damage further on in a file ends the track there: the pieces before it are heard, and one diagnostic tells of it, when the end is reached or the track is stopped before. What lies before the damage in the same piece is lost, 16 KiB of a WAV file, which is up to 1.5 s of mono ADPCM at 22,050 Hz. A track whose first piece is damaged counts as one that cannot be opened. In an archive a cut file shows only when the cut is reached, since the length of an entry is not relied on.
- Where the decoder is late, the track waits for it and loses nothing. Such buffers are counted from the first frame heard on.
- A WAV track may have any encoding that a WAV sound may, ADPCM too. One whose samples lie before their format is refused as a track, though not as a sound: an archive's entry could not go back to them.

## Consequences

- Loading a mod costs no decoding of audio; memory is bounded by the cache, and the first use pays.
- Each later branch hands the service its screens' cues: facility placing (8), selling (9), the articles' music (10), videos with their fades, slideshows and the quick battle's
  music (11). `FlcPlayer`'s sound becomes one more source.
- Waveforms are not compared with the reference. Tests compare lookups, cue logs, durations, loop points and AdLib's events.
- New compiled rule fields raise the compiled cache's format (ADR 0022).
- Whether it sounds right on a real device can only be judged by a person.
