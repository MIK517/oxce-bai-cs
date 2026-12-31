# ADR 0057: Game audio played: the service, its sources, the lookup and who chooses a sound

Status: accepted for Phase 8 (branch 5 planning slice, 2026-12-28). Implemented by Phase 8 branch 5 ([Phase 8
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
- The geoscape is still the 640x400 client, which branch 7 rebuilds. Its dogfights and base defences raised no sounds before S13.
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

**AdLib is synthesised at a fixed rate**, 44,100 Hz whatever `audioSampleRate` says ("As built in S9"), with the reference's tick of 629 frames, and resampled by the mixer like every other source. `audioBitDepth` 8 turns it off, as in the
reference. The port of `fmopl` is a derived work of LGPL 2.1+ code and that of `adlplayer` of GPL 3 code: both keep their notices, and `NOTICE.md` names them; `LICENSE-LGPL-2.1.txt` is the text of the first licence. The chip's
state belongs to a source, not to the process, so two sources can exist at once.

**MIDI needs a sound font: the system's or the player's own.** Decided by the maintainer on 2026-12-29. The port ships none; S11b built what differs from S11 ("As built in S11b" below).

- **The default** is the instruments that the operating system provides, where there are any.
- **In the settings** the player can choose a font file of their own instead. The instructions for players name [GeneralUser GS](https://github.com/mrbumpy409/GeneralUser-GS) as recommended, and the player decides.
- **What was decided before, and why it changed:** first only the player was to bring a font; then, earlier on the same day, the port was to ship one of medium size as the default, with the player's own file or the system's instruments as the other choices.
  GeneralUser GS 2.0.3 was the candidate ("The sound fonts reviewed in S11" below), and the maintainer heard a TFTD battle with it and found its music very alike. But its licence only implies that the file may be passed on, and the origin of some of its samples is uncertain. So the port only recommends it.
- **The system's instruments** (S11b): reading an installed SF2 on Linux, and converting the system's DLS file in memory (Windows' `System32\drivers\gm.dls`, macOS's built-in one), so that they play through the port's own synthesizer and
  mixer. The port never ships or copies the system's file.
- The option is `portSoundFont` (the port's own list, ADR 0046). Empty, the default, is the system's instruments, and so is the name `system`. Anything else is the name of a file in the user folder's `SoundFonts`, or a whole path. The port's own list of the options lists the `.sf2` files of that folder (since S17; the audio page before); none is taken by itself.
  The option is marked as the player's alone (`UserOptionInfo.PlayerOnly`), so that no mod can recommend or fix it, and with it a path that the game would open. Its category only gives it its group in the list.

Without the system's instruments and without a file that can be read, MIDI and GM CAT are passed over with one diagnostic that names the option. UFO then still has AdLib; **the original TFTD has no music**, since it has
MIDI only. The font is read once, bounded in size, and a damaged one counts as none.

**Packages** are reviewed in the slice that adds them (ADR 0052). As of 2026-12-28 NuGet has NVorbis 0.10.5 (from 2022; 1.0 is a release
candidate), NLayer 3.1.1 (MIT, no dependencies) and MeltySynth 2.4.1 (MIT, .NET Standard 2.1). NVorbis's page names no licence; the review takes it
from the package itself. The reviews are below. Input is a mod's file and so untrusted: each source has limits on its rate, channels, length and header sizes, tested with cut and damaged files.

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
- **A file is heard at its own speed**, whatever its rate is, unless the option `portOriginalSampleSpeed` asks for the reference's ("As built in S17" below). The reference converts by SDL 1.2, which only halves or doubles a rate and leaves the rest as it is (`SDL_BuildAudioCVT`), so that a file whose rate is not the device's times a power of two is heard at another speed and pitch.
  At the default `audioSampleRate` of 22,050 one of 48,000 Hz plays there at 0.92 of its speed, one and a half semitones lower, one of 36,000 at 0.61, of 32,000 at 0.69 and of 16,000 at 1.38. With another `audioSampleRate` it is another speed, so this is a fault of the library and no choice of the game. It concerns these files, whether a rule names them or not:
  363 of Rosigma (351 of about 48,000 Hz, 7 of 32,000, 3 of 36,000, 2 of 16,000), 38 of 40k (34 of about 48,000, 4 of 32,000) and 4 of the Final Mod Packs. Files of 11,025, 22,050 and 44,100 Hz, all of the original games and most of the mods', are alike in both at the default.
- The window's regained focus always ends the silence of `backgroundMute`. In the reference a game whose option is turned off in the background stays silent.
- `StereoSound` counts from the next sound, not only after a restart.
- A second loop of the ambience, or a second response, finds the channel in use also while the first one's sound is still being loaded.
- The unattended runs of the game, `--sdl-menu-smoke` and `--campaign-sdl-smoke`, use SDL's dummy driver, whatever the environment asks for, and fail without a device. `--sdl-audio-smoke` is there to test a device: it plays a tone on the system's unless the environment names the dummy driver, as CI does.

**As built in S3.** How a track is streamed, where this record left it open:

- Each track has a thread of its own that decodes 2 s ahead and closes the file; one that never got its thread is closed by whoever drops it. The device's callback shares two counters with it and no lock. It does not wake the thread, which looks for room every quarter of a second.
- A track is opened on another thread, with its first piece decoded. The one that plays goes on until then, where the reference changes them at once, and stays if the new one cannot be opened. Of several tracks asked for meanwhile only the last is played; the others are logged as dropped.
- A track shorter than a piece (4,096 frames) is kept in memory and read once: an archive's entry is opened again at each repeat, which for a track of a few frames would be thousands of times a second. A longer one is opened again at most once in a piece.
- Damage further on in a file ends the track there: the pieces before it are heard, and one diagnostic tells of it, when the end is reached or the track is stopped before. What was decoded together with the damage is lost: up to the 16 KiB that a WAV file is read in, and of the piece what came before them, which is about 1.7 s of mono ADPCM at 22,050 Hz. A track whose first piece cannot be decoded, or whose samples are told to go on past the end of a file, counts as one that cannot be opened. In an archive a cut file shows only when the cut is reached, since the length of an entry is not relied on.
- Where the decoder is late, the track waits for it and loses nothing. Such buffers are counted from the first frame heard on.
- One reader has the header of a WAV sound and of a WAV track, from a folder and from an archive (`WavePcmSource.ReadHeader`, S16). As in the reference, it does not look at what writers get wrong and nobody needs: the size of the whole file in its first chunk, also where that is 0 or too large, and the block alignment of plain samples. A part of a frame or of a block at the end of the samples is cut, and what lies behind the samples is not looked at.
  Samples that lie before their format are refused, as SDL refuses them in a sound: an archive's entry could not go back to them.
- A track without samples is silence, and ends the one that plays, as `Music::play` does.

What differs from the reference in a WAV file:

- **An ADPCM file as a track** plays here. There only plain samples of 8 or 16 bits do, so that its lookup goes on to AdLib or MIDI, and another file is heard.
- **A track that is cut** plays there to its last byte, and is repeated from an archive but silent from then on from a folder. Here one in a folder cannot be opened, so that the lookup goes on, and one in an archive ends at the cut with a diagnostic.
- **An AIFF file as a track** plays there, and is of no known format here, as are AIFF and VOC files as sounds.
- **Another chunk before the format** than `fact` and `LIST`, such as `JUNK` or `bext`, makes the reference refuse the file, as a sound and as a track. Here it is passed over.
- **A chunk of odd length** ends with a pad byte, as the format wants, and the port skips it. The reference never does: it misreads a file that has the byte, which plays here, and plays one without it, which is refused here. No file of the corpus is read differently for it.

No rule of the corpus has a WAV file as its track.

**The packages reviewed in S4** (2026-12-28), each as nuget.org serves it, by its metadata and its decompiled code, before anything of it ran:

| | NVorbis 0.10.5 | NLayer 3.1.1 |
|---|---|---|
| Licence | MIT, by the file `LICENSE` in the package | MIT, by the expression in its `nuspec` and the repository's file |
| Owner, repository | `ioctlLR`; `NVorbis/NVorbis`, alive, but the last stable version is of 2022 | `markheath`; `naudio/NLayer`, a version of 2026 |
| Dependencies on .NET 10 | `System.Memory`, `System.ValueTuple`, both part of it | none |
| Contents | managed code for .NET Standard 2.0; no build scripts, targets, analyzers or native files | managed code for .NET 8 and .NET Standard 2.0; the same |
| Network, processes, reflection, native calls | none | none |
| Files | only by the constructor that takes a path | only by the constructor that takes a path |
| Damaged and hostile files | **fails** | the decoder of frames passes, the reader of files **fails** |
| Result | not added | added, its decoder of frames alone |

- **NVorbis** reads zeros past the end of a packet. A codebook whose list of ordered lengths is cut therefore never ends (`Codebook.InitTree`: zero entries of each length, for ever). A few bytes of a header, with a right checksum, are enough, and a thread that is held so cannot be stopped.
  The headers' sizes are taken as they are: a codebook of up to 2^31 numbers, comments in an array of any 32-bit length. All this lies on the only way to its decoder, in the comments and the codebooks. A check before it would have to read the pages, the packets, the comments' counts and the codebooks, which is a good part of the owned decoder though not all of it,
  and every other loop and size of the package would still have to be right, in one that has had no stable version since 2022. So OGG has an owned decoder (S4b).
- **NLayer's** `MpegFile` looks for a WAV header also behind a tag, and steps through its chunks by a signed size: one of -8 is read for ever (`RiffHeaderFrame.Validate`). For a file that cannot seek it allocates what a tag claims, up to 256 MiB, and counts bytes for the whole process. None of it is used. The maintainer confirmed on 2026-12-29 that NLayer stays, with its decoder of frames alone (`MpegFrameDecoder`), as built in S4.
  Its `MpegFrameDecoder` takes a frame from the caller. Each loop there is bounded by the lines of a frame, its arrays have fixed sizes, and damage ends in an exception, of several kinds, or is heard as noise. Its `Reset` leaves some of what a damaged frame may read, so a file that starts again gets a new one. Its tables are filled at the first use without a lock, so that the port decodes one frame at a time in the whole process.
  A test holds the port to the reviewed types. Another version of the package needs the review again.
- Neither uses reflection, so Native AOT has nothing to object to; it was not tried.

**As built in S4.** How an MP3 file is read. The reference leaves it to SDL_mixer and mpg123; made files were decoded by its own `libmpg123-0.dll` to compare the numbers of samples and, but for rounding, the samples:

- The port finds the frames itself (`Mp3Source`): all versions and layers with a rate of the tables. The first frame has to be followed by one of its kind, by the end or by a tag that ends a file.
- As in the reference, the sound goes on behind a tag in the middle, which files that were joined have: ID3v1 and v2, APE and Lyrics3. A damaged frame is silent for its time, as is a first one that needs data from before the file. A file that is cut ends before the cut frame, without a diagnostic.
- As in the reference, the frame with the encoder's notes ("Xing", "Info") is no sound, and if they count the frames, the silence that the encoder and the decoder added is left out at both ends of the counted ones, so that a loop has no gap; frames behind the counted ones are heard whole.
  Without such notes nothing is left out, and the file has the encoder's silence in its loop. Notes of the kind "VBRI" are not known there, and their frame is silent.
- A file is MP3 by its first bytes, also of version 2.5: a tag or a frame. One that begins with anything else is of no known format.

What differs from the reference:

- **Frames of another rate, version, layer or number of channels than the first** are played there, and passed over here, since a source has one rate and one number of channels for the mixer (`PcmAudioSource`). They count as what is no frame of the track, so more than 64 KiB of them in a row end it with a diagnostic.
  Up to 64 KiB, about 4 s at 128,000 bits a second, are left out without one.
- **The limits.** The track ends with a diagnostic, or the sound is refused, after 64 frames in a row that cannot be decoded, where the reference stays silent for as long as they last, and after 64 KiB without a frame, where mpg123 already gives up after about 1 KiB. A tag may have 16 MiB, and the tags in a row without a frame 64 MiB, since a small entry of an archive could otherwise unpack to gigabytes of them.
  The 64 KiB hold behind a tag that ends a file too: with more of other bytes there a track ends with a diagnostic after all of its sound, and a sound is refused. A file may be hostile, and silence without an end tells nobody of it.
- **The "free" bit rate**, whose frames do not tell their length, is played there behind a tag, and refused here by name: the length would have to be guessed from the next frame, and no file of the corpus has it.
- **Behind bytes that are no frame or tag, and behind a damaged frame,** the first samples differ: mpg123 may mute a frame or keep the end of the one before, while the port plays the frame, after damage with a decoder that begins anew. The time is the same.
- **An MP3 file as a sound** (`extraSounds`) is heard here. The reference's `Mix_LoadWAV_RW` knows no MP3, so there it is silent with an error in the log. As a track, a file of version 2.5 without a tag is taken for a tracker module there and fails. To play them harms nobody, and no rule of the corpus names such a file.

**As built in S4b.** How an OGG Vorbis file is read (`VorbisSource`): by a decoder of the port's own, written from the Vorbis I specification and RFC 3533, with all that the format has: floors 0 and 1, residues 0 to 2, coupled channels, several submaps, blocks of 64 to 8,192 samples.
The reference leaves it to SDL_mixer and libvorbisfile. Its own `libvorbisfile-3.dll` (libvorbis 1.3.5) decoded the same files to compare them:

- All 1,947 files of the corpus have the same number of samples in both, and no sample differs by more than 1, but for one track (twice there), whose first page leaves out 2 samples (below). The same holds for 1,120 made files of every kind of floor and residue, also with heights beyond the range of floor 1, as a damaged file may have them.
  Where floor 0 or the samples go far beyond the range, the two round or overflow differently: by at most 0.002% of the largest line of the block's spectrum, and beyond 32 bits the reference falls to the lowest sample.
- As in the reference, the sound goes on behind a damaged or missing page, with the blocks on both sides of it over each other, and its time is missing. A file that is cut ends with its last whole page, without a diagnostic. The position of the last page cuts the end.
- Streams that lie behind each other in one file are one track. Streams of something else beside or behind them are passed over.
- Where its decoder leaves the specification, the port follows it: a residue none of whose classes has a book has no bits in the packet, an entry that stands for no classes ends the packet, a loudness of more than 32 bits in floor 0 makes the packet silent, and a residue whose book has too few entries for its classes refuses the file.
- The comments are not read, so marks for a loop in them ("LOOPSTART") count for nothing, as in the reference.

What differs from the reference:

- **A stream of another rate or number of channels** behind the first is played there. Here it ends the track with a diagnostic, and a sound is refused, since a source has one rate and one number of channels.
- **More than two channels** are heard as the mean of them all, from the middle. The reference's SDL takes the first two of 6 channels, the means of pairs of 4 or 8, and plays 3 or 5 as if they were stereo. No file of the corpus has more than two.
- **What the first page leaves out** goes from the start of the sound, as the specification has it. The reference takes it from the last block of that page, so that a few samples are missing further on, and no more than that block.
- **Two streams with the same number** behind each other, and a stream of something else or without sound behind the sound: the port plays all sound. The reference plays the second part wrongly, or cannot open the file.
- **The end of a sound:** the reference makes a sound as long as its last page tells. So does the port if that page is marked as the last one and the sound is not shorter; what the reference has beyond the samples is whatever lay in its memory.
  A track is read in the reference without that length: there the last page cuts no more than its last packet, while the port cuts all packets of that page in a track as in a sound. An encoder's last page cuts only the last one.
- **A packet that is begun on a page and not continued on the next one** is dropped. The reference's samples differ from there to the next block or two; the length is the same.
- **Residue 2 whose first line or partition length is no multiple of the channels that share it:** the port follows the specification, the reference rounds each partition down to whole lines. No encoder writes one.
- **A codebook whose lengths leave codes over or need more than there are** refuses the file. The reference opens it with an error for the first piece.
- **A loudness of exactly 32 bits in floor 0** is played as one of 31 bits is. In the reference it overflows: one with the highest bit set is silent, any other is infinitely loud. No encoder writes one.
- **An empty packet** takes no time here; the reference loses a block at it.
- **The limits:** 96 KiB in a row without an undamaged page, 64 MiB of undamaged pages in a row without a packet of the sound, 16 MiB for a packet, 1,048,576 entries and 4,194,304 numbers in all codebooks together (an encoder's have some ten thousand entries), 8 channels, 384,000 Hz.
  So that no small file holds its thread for long, what gives no sound is limited too, by the work and not by the clock, each with a named refusal:
  262,144 lines of the spectrum decoded without a sample, which is 64 of the largest blocks (each stream counts as one more, and a packet without a block as a line), and 1 MiB of pages with a wrong checksum.
  These and the numbers of the codebooks are counted over all streams of a file. What is heard pays for them: a sample frame for 2 lines, an entry and 4 numbers, and an undamaged page for 16 times its size of damaged ones. So a file is not refused for its length, nor for the number of its streams if each is heard for about a quarter of a second or more. The reference has none of these limits.
  What is heard has no other limit than the length of a sound, which is held in memory: 16,777,216 frames of one or two channels, and as many samples as those of two, 33,554,432, in all channels together (`SoundFileCodec`, for every format). A made file with floor 0 of the highest order takes about 5 s for as much, on a worker's thread.
  They begin anew when a track is repeated, so that one that was played once is played again. Each list of a header is refused where the packet ends, and nothing is allocated for more than the packet holds or these limits allow.

**As built in S5.** How a FLAC file is read (`FlacSource`): by a decoder of the port's own, written from RFC 9639, with all that the format has: 1 to 8 channels of 4 to 32 bits, all kinds of subframes and residuals, the three ways to store a difference of two channels.
Samples of more than 16 bits lose the lowest ones. The reference leaves the format to SDL_mixer and its `libFLAC-8.dll` (1.3.0), which decoded the same files to compare them: the four of the corpus and 3,000 made ones have the same samples but for the first difference below. So have all but 6 of 4,000 made files with one to three changed bits;
in 5 of these 6 the reference's library gives up at the damage. In the sixth a changed bit tells more partitions than the samples can be shared among: the port gives up that frame, as RFC 9639 has it, while the library rounds, reads on and loses the next three frames too.

- As in the reference, a frame with a wrong checksum is silent for its time, a frame that cannot be read is missing, and the sound goes on at the next one. A track that is cut ends with its last whole frame. None of this has a diagnostic.
- A file that is cut before its first frame cannot be opened, as in the reference, so the lookup goes on to the next format. As a track, one that ends just there opens in both and has no sound; as a sound the port refuses it ("The sound has no samples."), and what the reference does with one was not asked.
- Nothing is read behind the frame that has the last sample by the stream's information. That frame is heard whole.

What differs from the reference:

- **A partition of zeros stored with numbers of no bits** ends the sound in the reference's library, a fault of it. The port reads it, as the format has it.
- **Only stereo of 16 bits whose information tells the length** is played there, as a track and as a sound; anything else is an error in the log and silence. Here all are heard, the four files of the corpus among them, mono of 24 bits, which no rule names. To play them harms nobody.
- **A length that is less than the file's samples** ended the program that asked the reference's SDL_mixer for such a sound, probably since it writes past the memory that it took by that length. As a track it plays. The port gives the sound as it gives the track.
- **An ID3 tag before the file** is passed over, for a track and for a sound. The reference goes by the first bytes: it takes such a track for an MP3 file that it cannot open, and such a sound for a file of no known type.
- **A sound that is cut or damaged:** the reference refuses one that is cut in a frame. The port plays its whole frames, as in a track.
  Where the information tells more samples than there are, also since a frame is missing, the reference's sound is as long as told, and its end is whatever lay in its memory. The port's sound ends with the samples.
- **A frame of 65,536 samples**, which the format forbids, is played there and left out here. **A number of seven bytes** in the header of a frame that counts frames and not samples makes the reference give the frame up; the port does not look at the number. No encoder writes either.
- **The end by the length** is found there by the numbers of the frames, and here by counting the samples that were given. They differ only for a file that was cut out of a longer one without new numbers, which the reference ends too early, and behind frames that are missing.
- **A frame of another rate or number of channels** ends the track with a diagnostic, or the sound is refused, since a source has one of each. One of other bits is played with its own.
- **The limits:** 384,000 Hz; 64 MiB before the first frame, ID3 tags included, and 16 MiB for one such tag; 16 MiB in a row without an undamaged frame, which also holds for the length of a frame; and 4,194,304 samples of all channels, eight of the largest frames, decoded in frames that are then given up. The samples that are heard pay for as many of these, and they begin anew when a track is repeated.
  The reference has none of these limits.

**As built in S6.** How a track is found and asked for: `RuntimeMusicTracks` notes at the load which files each track of the `musics` rules has, `MusicLibrary` draws a track and opens its first file that can be opened, and `AudioService.PlayMusic(name, number)` is `Mod::playMusic`.

- The files are looked up by name in the folder `SOUND` itself, without its subfolders, whatever the case of the letters. Without a preferred format, a rule's name that has its extension already is looked up first, as `MUSIC_AUTO` does there.
- The name asked for last is kept, not the track: asking for it again changes nothing, also after a stop of the music. The next content begins without a name.
- The track is drawn where it is opened, by the thread that opens it. A file that fails, its first piece included, is told once and not tried again before the content is loaded again. A track without another file is gone, and another one is drawn.
- `GeoscapeState::init` before the first base stands plays the exact track `GMGEO1`; a new campaign starts with it, not only the quick battle.
- The geoscape of the present client has no states. So each tick looks at what is on top: the globe is initialised when it becomes the top, and between two windows of the queue, but not between a window and the one that its button pushes.

What differs from the reference:

- **An exact track that is missing** (`GMGEO1`) ends the reference's program with an exception. Here it is a diagnostic, and what plays goes on, as for any name without a track.
- **A track that fails when it is opened** was found at the load there, so it never was one. Here the name counts as not asked for once that is known, and the one before it as the last one again.
- **A number out of range** in `preferredMusic` counts as a preferred format without a file here. The reference would read beside its table of extensions.
- **A tracker module** beside other files is passed over with a diagnostic at the load, also when it is the preferred format.
- **GM CAT and MIDI** need a sound font ("As built in S11").
- **The interfaces of the geoscape's own screens** (the geoscape, its windows as the monthly report, the events and the research, and the base screens): a mod's `music` on them is silent, since the present client draws them without a `ScreenState`, which alone plays it. Of the private mods' rules only `soldierMemorial` names music there. Each screen gets it when it becomes a `ScreenState` (branches 7 to 10).
- **The debriefing's cutscene and the briefing's** are not played yet (branch 11). The briefing's music plays at once instead of after its cutscene.

**As built in S7.** How a battle is heard: the host tells the battle's music and its terrain's ambience with the rest of `BattleOverview`, and `BattleUiContext` (`BattleUiContext.Audio.cs`) does what `BattlescapeState`, `Map::animate` and `finishBattle` do.

- The music plays where the reference makes a `BattlescapeState`: when the briefing is confirmed, before the inventory, also when no alien is left to fight; at a load; and again after the OK of the options, though not after their Cancel, which makes none. With `oxcePlayBriefingMusicDuringEquipment` it waits for the battlescape's first `init`. Without a name of its own the battle plays `GMTACTIC`.
- `BATTLE.CAT` or `BATTLE2.CAT` goes by the battle's depth for the inventory too, but for the drop of its unload button, which is the surface's there as in the reference (`getSoundByDepth(0, Mod::ITEM_DROP)`); the Shift click's goes by the depth.
- What counts as over: the battlescape and the inventory are both gone from the stack. A sound that is loaded only then is dropped.
- New options leave the time until the next random ambience as it is.

What differs from the reference:

- **The ambience's volume** is set at each `init` of the battlescape, where the reference sets it only with a looped sound. A terrain with random sounds alone so has its own `ambientVolume` here; there it has the volume that was set last, by the options or by another battle.
- **At the battle's end** the volume outside a battle holds at once. The looped sound is stopped then, as there; a random one of a terrain without a loop is heard to its end, as there, but at that volume.
- **While a battle's end is still shown** (its last steps, the aliens' crash window), the music and the ambience are those that the host told when the screens were made, as it may have no battle any more.

**As built in S8.** The chip's state: `OplTables`, `OplOperator` and `OplChip` in `Oxce.Formats.Audio` are `fmopl.cpp` as the reference compiles it, for its one clock (3,579,545 Hz) and 44,100 Hz. All of its state after random writes, resets, timers and envelope steps is the reference's at that rate, and so is each table.

- **There are 12 channels**, as in the reference's version of `fmopl`. The registers of the last three are the ones that a real chip leaves free.
- **The register 0x08 does nothing.** The reference compiles it only with the parts of the Y8950, so that the chip's composite mode and its other split of the keyboard are never on there. Neither is ported.
- **The timers** have their registers, their flags and the interrupt's flag. The reference sets no handler for them, and its player asks for no status.
- **The highest rate with the highest key** (rate 15, the highest octave, the upper half of its frequencies, with the key's scaling) reads one entry behind the reference's tables, which is undefined. A 0 of the next table lies there in its memory, so that an attack never rises, and a decay and a release never fall: a note that is let go with such a release stays as loud as it was then. The port has this 0 in its tables.
- **A rhythm instrument** whose key is down when the rhythm ends, or at a reset, is not released, as there.
- **Write takes bytes.** The reference's takes integers. Its player gives more than a byte only for the key of a note that is bent below 0, of which the chip takes the low bits alone, so it makes no difference.

**As built in S9.** The chip's output is `OplChip.Step`, and `OplSource` is `AdlibMusic::player` with two chips and a tick of the player before each 629 frames. At 44,100 Hz every sample of two chips that take turns is the reference's, also with the rhythm, before the volume and the limit.

- **The rate** is 44,100 Hz always. The reference makes its chips for `audioSampleRate`, by default 22,050, so what is said of equal samples holds for a game with 44,100 there. With the default the feedback of a voice, which bends a wave by its last two samples, reaches over half the time here, so its timbre is another one, and every voice of the original UFO has a feedback.
  A tick there is 314 of its frames, 70.22 in a second against 70.11 here, so that the music is 0.16% slower here, and the fastest attack takes 0.09 ms there and 0.045 ms here. For a rate that its list does not have, such as 96,000, the reference's callback never comes back. The port's rate is nearer to the real chip's 49,716 Hz. How the two sound beside each other was not compared.
- **Where the volume goes.** The reference multiplies the sum of all channels with the volume and limits it to 16 bits only then. The port decodes ahead, so the mixer applies the volume, to be heard at once. The original tracks reach 1.9 times the loudest sample (`GMTACTIC`, by the reference's own
  player at each track's `normalization`), so a limit before the volume would cut what the reference plays whole at a lower volume. The source therefore gives a quarter of its samples (`PcmAudioSource.Scale` is 4), and the mixer multiplies by it with the volume and limits the track after that. The two bits that
  are lost make a difference of 4 of 32,768 at most. Only a sum beyond four times the loudest sample is cut before the volume.
- **The volume's curve** is the option's own, without the mixer's whole steps, as `AdlibMusic::player` takes it (`PcmAudioSource.HasOwnVolume`). A file's track has the whole steps, as there.
- **It stands still** where the mixer's whole steps are 0: at the option's 0 to 4 and by `backgroundMute`. Its voice is paused then, and goes on from the same place.
- **The noise** of the rhythm comes from a generator of the source's own (`RNG::seedless` there), one for both sides, and is the same each time that a track is opened. None of the original tracks uses the rhythm.
- **The channels 9 to 11** are never heard, as there: `YM3812UpdateOne` plays nine.
- **A track starts with a tick at once.** In the reference the rest of the last track's tick, at most 14 ms, passes first.
- **A track starts on silent chips**, as each source has its own. The reference has one pair for all tracks. Its player lets the keys go at a change of tracks and sets the registers to 0, but then puts the levels of the last notes back (`func_set_music_volume`): an operator that still sounded
  stays at a constant output, neither fading nor swinging, until its channel gets its next key, and shifts the new track by it. The slow oscillators go on from where they were there, and start again here. Only a track that is over and starts again (`musicAlwaysLoop`, S10) meets the chips as it left them, as there.

**As built in S10.** The player is `AdlibPlayer`, `adlplayer.cpp` for `OplSource`, and `OplSource.Open` is what a track is opened with. All of both chips' state is the reference's after each tick of six made tracks, and every 50 ticks over four minutes of each track of `ADLIB.CAT` and `AINTRO.CAT`.

- **The lookup** counts the entries of both files at the load and opens a track's when it is asked for. `AINTRO.CAT` goes on where `ADLIB.CAT` ends and is not looked for without it, as there; `audioBitDepth` other than 16 leaves AdLib out.
- **The volume** of a track (`normalization`) goes into the level of each note.
- **The end:** a track that is over lets no key go, as there: what its last notes leave goes on until other music comes. For the service such a track still plays (`IsMusicPlaying`); the reference's `AdlibMusic::isPlaying` would say no, but nobody asks it.
- **`musicAlwaysLoop`** starts a track that is over again, on chips that still sound, and counts at once, also for a track that is over already. In the original files only `GMSTORY`, `GMWIN`, `GMLOSE` and the three of the intro have an end; all others repeat by themselves.
- **The fade** (`func_fade`) has only the videos for a caller, so it comes with them (branch 11). The saved states and the tempo's factor have no caller there.

What differs from the reference:

- **What the last track told an instrument** (its sample, its volume, the command that is repeated without being named) is still known to the next track there, and is 0 here, as at the start of the game. It matters only for a track that plays notes before it sets them. A track that starts again has its own, as there.
- **A track that starts again** does so at the next tick, at most 14 ms after its end. There it is the next of the device's buffers, which is silent itself.
- **A track is a mod's, and the reference reads it without looking for its end.** Here a list that does not lie inside the track refuses it, so that the lookup goes on, and damage further on ends it with a diagnostic, like a damaged file: the end of its bytes, a subtrack or an instrument that there is not,
  a note outside the player's tables (above the 108th, or the lowest one bent down), a delay of more than five bytes, and more than 4,096 commands in one tick, as a track that never waits would hold its thread. The original tracks have 29 at most.
  A track may have 128 subtracks and, without a title, 16 instruments, which are the sizes of the reference's arrays; one that counts more instruments but ends before the 17th plays, as there. A file of more than 16 MiB is not opened.
- **A sample beyond the track's list** is read from what lies behind it, as there, while that is inside the track.

**The package reviewed in S11** (2026-12-29), MeltySynth 2.4.1 as nuget.org serves it, by its metadata and its decompiled code, before anything of it ran. MIT by `LICENSE.txt` in the package; owner Nobuaki Tanaka, `sinshu/meltysynth`; one managed file for .NET Standard 2.1, no dependencies,
build scripts, targets or native files; no network, processes, reflection or native calls; files only by the constructors that take a path. NuGet's repository signature is valid (SHA-256 of the package `c88ef3f36bbabd7f0bf63d2223712208080ef962b1604d080d1be385ccabee90`). Native AOT was not tried.

- **The synthesizer passes.** Its voices and loops are bounded. It trusts the loops of the samples, and one that is too short ends in an exception, which the port takes for a damaged track.
- **The reader of sound fonts (`SoundFont`) fails alone and passes behind a check of the port's.** It follows a negative size of a part back and reads the same part for ever, allocates up to 2 GiB that a size claims, and copies the zones of lists that overlap, up to billions from a small file.
  `SoundFontBank` therefore checks the file first: 256 MiB at most, the three lists in their order, every part inside its list and there once, indexes that only rise, 256 generators in a zone, 16,384 regions in a preset (one of an instrument without any counts too, as it is searched for each note) and 64 of them for one key and loudness at most. The last limit bounds what a note costs, since each region starts a voice: a made font with 16,384 regions for every note took 28.7 s for the first 93 ms of a track with 4,000 notes at once,
  and one with 64 for every note, the most that is still read, about 0.6 s (Debug builds). A track may have twice as many messages in that time, 4,096 at once and 64 in each block, which was not measured.
  The 64 are counted where the ranges of the preset and of its instruments meet, so that a drum kit whose keys stand only in its instruments is read. That exact count is made only for presets that a quick bound does not pass, and for 1,048,576 regions over all of them at most.
  The synthesizer plays 64 voices at once, so no more could be heard.
- **It leaves the modulators of a font out** (`pmod` and `imod` are read over), with which a font ties its filters, loudness and vibrato to the velocity and the controllers. A font that needs them sounds otherwise than its author meant; how much so was not heard.
- **The reader of MIDI files (`MidiFile`) and its sequencer fail** and are not used. They allocate what a message claims, take time by messages times tracks, misread the time unit of films and may repeat a loop without a length for ever. The port has its own, `MidiSequence`.
- SF3, whose samples are OGG Vorbis, is refused.
- A test holds the port to the reviewed types. Another version of the package needs the review again.

**The sound fonts reviewed in S11** (2026-12-29), by reading only; none was downloaded or heard for the review:

| | Size | Licence | Samples | Result |
|---|---|---|---|---|
| [GeneralUser GS 2.0.3](https://github.com/mrbumpy409/GeneralUser-GS) (2026-02-22), `GeneralUser-GS.sf2` | 32,319,396 bytes | GeneralUser GS License v2.0 (`documentation/LICENSE.txt`): use in software projects and changes to the bank and its packaging are allowed; free "without restriction" for one's own music, private or commercial; it warns of the samples' origin for commercial software. No sentence grants passing the file on; "provide your own local copy" on a website implies it. It asks not to link to the download files directly | many are the author's own, others come from freely available banks; by the author none from commercial packages, no complaint since 2000, but not certain for every one | not shipped, **recommended to the players** ("MIDI needs a sound font" above); heard once, below |
| FluidR3 GM (Frank Wen) | about 145 MB | MIT | the author's own recordings and public domain | too large |
| FluidR3Mono GM (Michael Cowgill), SF3 | 14,563,174 bytes | MIT | from FluidR3 | not playable without a conversion |
| MuseScore General | 208 MB; SF3 35.9 MB | MIT, parts public domain or CC0 | from FluidR3 and others | too large; SF3 as above |
| TimGM6mb | 5.7 MB | GPL-2 | | the licence, and smaller than asked for |

GeneralUser GS is the only one of medium size whose format the synthesizer reads as it is. **It may sound wrong here.** Its documentation (`documentation/README.md`) says that it depends on a synthesizer that keeps to the standard and that most others "will not properly render many of the presets and should be avoided".
It rates TinySoundFont "Poor", for "no modulator support" among other things; MeltySynth, which it does not name, comes from TinySoundFont and has none either. So it had to be heard through `MidiSource` first. The maintainer heard a TFTD battle with it on a real device (2026-12-29): "mostly fine; not exactly how it was, but very alike". The other tracks of TFTD and `GM.CAT` were not judged one by one. If one of them fails, the choices are to apply the modulators in the port (a synthesizer of its own or a changed MeltySynth),
or another font that does without them. The other weak points are the origin of some samples, which its author states openly, and that the right to pass the file on is only implied; the author could be asked. For these two the port does not ship it. The page of the author's own site could not be read; the facts are from the repository's files. The file has git's blob hash `298b552d2e9d1307e03e5c5c99d2c046aaed9ec3`.

**As built in S11.** `MidiSource` plays a `.mid` file, or an entry of `GM.CAT` through `GmCatMusicCodec`, by the synthesizer, at 44,100 Hz. The lookup has `GM.CAT` by the rules' positions and then `.mid`, behind AdLib or first when preferred.

- **The font** (`SoundFontFile`) is read when the first MIDI track asks for it, on the thread that opens the track. Without one there is a single diagnostic, `OXCE-MOD-0047`, with the path and the option's name, and a name whose tracks have only MIDI is not told as missing again.
- **Shipping:** what S11 built to put a font beside the program is removed, as the port ships none.
- **What it sounds like is the port's own:** the reference leaves MIDI to SDL_mixer, which gives it to the system's synthesizer or to Timidity. No test compares the two.
- **A file is MIDI by its first bytes,** whatever its name is, as SDL_mixer has it, and another format plays under the name of a MIDI file (S16). Without instruments each MIDI file is passed over, and the one diagnostic of the font tells it.
- **The parameters of GS and XG** (controllers 98 and 99) are not known to the synthesizer, and their values are left out until a registered parameter is chosen again (S16). It would otherwise take them for the range of the bend.
- **A message** is heard at the next of the blocks of 64 frames, at most 1.5 ms late.
- **The end** is the last tick of the longest track. A track that is repeated lets its notes go there; they fade into the new beginning, whose channels are as at the start. One that plays once is cut there.
- **Refused files:** format 2 (tracks that are songs of their own), a tempo of 0, a time unit of 0, a message without a status, more than 4 MiB, and a file that is cut. The lookup goes on behind them. More than 4,096 messages at once, or 44,100 in a second over a longer time, end the track with a diagnostic, as each costs time.
- **The font is chosen** in the main menu only, and a change restarts the content like another format. A font that lies elsewhere is shown with its folder. The list was on the audio page until S17.
- **A loop that is too short for a high note**, whose step is longer than the loop, lets the note run on through the samples that lie behind it in the font: it sounds as noise of other instruments, without a diagnostic. Only at the end of all the font's samples does the whole track end with one: at once in the tests' tiny font, after minutes in a font of 30 MB unless the sample lies near its end.
  How high is too high depends on the sample's key, rate and tuning: in the tests' font (key 69, 44,100 Hz) a loop of 8 frames is too short 39 semitones higher and one of 32 for no key, while a sample of key 36 steps 192 frames at key 127.

**As built in S11b.** `SoundFontFile.FindSystemFiles` names the system's files, and `DlsSoundFont` makes a DLS file into an SF2 in memory, which then passes the same check and reader as any font.

- **Where the instruments are.** Windows: `drivers\gm.dls` in the system folder. macOS: `gs_instruments.dls` of its CoreAudio component. Linux: the `.sf2` files of `/usr/share/sounds/sf2`, `/usr/share/soundfonts` and `/usr/local/share/soundfonts`, those with all instruments by their usual names first
  (`default-GM`, `default`, FluidR3, TimGM6mb), then the others by folder and name. The first that can be read is taken. Only when none can, the one diagnostic tells of all of them, or that the system has none, and names the option.
- **What was tried:** the file of Windows 11 (235 instruments), with all original tracks of both games; over the first 40 s of each their loudness is within 4 dB of GeneralUser GS's. The files of macOS and Linux were not at hand, so their paths and names are from documentation only.
- **What a DLS file may be:** 64 MiB, samples of one channel with 8 or 16 bits, and 128 MiB of them as written. Loading allocates about five times the size of a file with 8 bits, and three times with 16: the file, the font made of it and the synthesizer's samples, each once. Anything damaged refuses the file, but a key above 127 for a sample's own height counts as 127.
- **What is read of it:** level 1 whole, but for the connections of the controllers, since the synthesizer has a vibrato of its own for the modulation wheel. Of level 2 its regions, articulations and the loop that ends with the key are read as far as they are those of level 1. Left out without a word in the log:
  its filter, its second oscillator, its conditions, the delay and the hold of both envelopes, a gain or a pitch that an articulation gives without a source, and the channel of a region's sample (`wlnk`), so that both sides of a stereo pair sound from the middle. Windows' file has none of these.
- **A key that is struck again** lets its earlier note on its channel go, which then fades by its own release, unless its region allows both (`F_RGN_OPTION_SELFNONEXCLUSIVE`; in Windows' file 98 of 1,498 regions do). By Microsoft's text on the flag the engine "forces a note-off of the first note".
  So nothing changes for a note that was let go already. The drums of Windows' file fade so slowly by themselves (mostly 40 s for 96 dB, a crash cymbal 4 s) that two strokes of a cymbal still sound together. What Windows' own synthesizer does there was not compared. SF2 knows no such rule, so a font keeps both notes, as before.
  `DlsChannels` does this by MeltySynth's public `NoteOff`, for a DLS file only, and follows the bank and program of each channel to find the region. MeltySynth's own hold pedal would delay that note-off until it is lifted, and four entries of `GM.CAT` use the pedal, so `DlsChannels` holds the pedal itself and tells the synthesizer of a key only when nothing holds it any more.
  One difference is left: with the pedal down, an earlier note whose region allows both stays until its key is let go again, and not only until the pedal is lifted. A strike for which nothing sounds, as the instrument of the moment has no region for its key and loudness, changes nothing for the earlier note.
- **"The system has instruments"** (`HasSystemInstruments`, the options) says that a file is there, not that it can be read, as the page does not wait for it. With one that cannot be read the page still says "System", no MIDI is played, and only the log tells why.
- **The articulation** becomes generators, a region's in place of its instrument's as a whole. The values are the ones with which MeltySynth sounds as the file asks, not those that the standard of SF2 would want: it takes 40% of an attenuation, falls by 80 dB in the time that DLS gives for 96, and shortens the second envelope's attack by the velocity.
  A time that depends on the velocity is taken for the velocity 100, as a sound font has no such times without modulators.
- **A loop of less than 256 frames** is written several times over, so that no key is too high for it (compare the end of "As built in S11"). A bend can still be, with a range or a tuning far beyond the usual: the limit is 108 semitones above the key of a sample of 22,050 Hz. The original file has many such loops.
- **Banks:** MeltySynth knows the coarse number only. Of two instruments that the fine one alone tells apart, the lower is taken.
- **A DLS file of the player's own** can be named by its path too, but the list shows only `.sf2` files.

**As built in S12b.** `portAmbienceVolume` is the percentage of the reference's level that a battle's ambience has, 0 to 100, for the looped and the random one. The mixer applies it without its whole steps, as few would be left of a low volume. The default, 100, is exactly the reference's level.

- It cannot make the ambience louder: the wish was for less of it, and the terrain's `ambientVolume` can already reach the mixer's most.
- It can be changed in a battle too, and each change is heard at once. No mod sets it, like `portSoundFont`.
- Until S17 it was a slider on the audio page, whose left column was nearer together for it.

**As built in S17.** The maintainer asked for both on 2026-12-31: the reference's speed of files as an option, and a list of the port's own options.

- **`portOriginalSampleSpeed`**, off by default. With it a sound or a track of a file plays as fast as in the reference, at the present `audioSampleRate`. `OriginalSampleSpeed.RateOf` gives, for the rates of the file and of the output, the rate at which the reference in effect plays the file: the output's, times or divided by a power of two. The mixer takes that rate for the file's when a voice starts.
- **Held against the reference's own `SDL.dll` and `SDL_mixer.dll`** (`sample-rate`, `SampleRateFixtureTests`): 15 rates, mono and stereo, for outputs of 11,025, 22,050, 44,100 and 48,000 Hz. The DLL does what its source says. The rates are compared in hundreds, by which a file of 44,099 Hz at an output of 11,025 is halved once and not twice, and plays at half its speed.
- **All formats of files follow it.** SDL_mixer converts each of them by the same function: WAV, OGG Vorbis and FLAC as sounds, and WAV, OGG Vorbis, FLAC and MP3 as tracks. Made files of nine rates (MP3 of its own eight) were played by that DLL on the dummy driver at 22,050, 44,100 and 48,000 Hz, and the frames until their ends were counted: WAV follows the rule to the frame, the others but for the whole buffers in which the DLL plays and the ends of the made files, less than a fifth, where the rule's rates are a factor of two apart.
  What the reference refuses (MP3 as a sound, FLAC with one channel) follows the same rule here.
- **AdLib and MIDI are left out** (`PcmAudioSource.IsSynthesized`): they are made as they play, at a rate that is the port's choice.
- **What it does not copy** is the sound of the conversion: SDL leaves out or repeats whole frames, and so does the mixer, but not the same ones. A speed that is no whole number of frames in a second is rounded to one.
  Nor does it copy what happens to a file whose rate is about ten doublings or more from the output's, such as 20 Hz or less at 22,050: SDL has room for ten steps of a conversion and does not check it, and the reference's DLL ended with an access violation for a file of 1 Hz. The port follows the rule there too, with at least one frame in a second. No real file is concerned.
- **When it counts:** from the options' OK on, for each sound and track that starts then, as `StereoSound` does. What plays already keeps its speed, a repeated ambience and a repeated track too, until it starts again.
- **The port's own options** are a fourth list of the advanced options, behind the button "C# PORT" beside OXC, OXCE and BOXCE ([ADR 0046](0046-user-options.md), "The port's own list"). `portSoundFont` and `portAmbienceVolume` are there and not on the audio page, which has the reference's layout again, and `portOthersPlayPress` is there and not under BOXCE.

**As built in S12.** The host resolves a unit's lists when a client asks (`IBattleViewQuery.QueryUnitResponses`), and the client draws the chance and the sound from its own source.

- **The panic's sound** is on `UnitPanicked.Sound`: null when the rules have none, and -1 for an entry that names none, which is silent but still makes the short pause that `noAlienPanicMessages` leaves of an unseen unit, as there.
- **What the soldier's name and stats say now, not when the unit was made:** the reference looks the lists up once, when the unit is made or loaded, with the soldier's name and stat string of that moment. Here they are those of the question. So two changes in a battle are heard at once that the reference hears only after a load:
  a soldier whom the inventory renames answers by the new name, or no longer by the old one, where the reference changes the unit's name but not its sounds; and one whose stat string becomes another, as when a script writes the soldier's stats, answers by the new string.
  The stat string itself is already worked out at each question by [ADR 0055](0055-battle-map.md) ("A soldier's stat string"), and the reason is the same: a copy would be state of the host that no save has, and a battle that goes on would differ from the same battle loaded. After a load both answer the same.
- **A walk that the host refuses at its first step** (time units, energy, the reserve, a unit in the way, a step that cannot be taken) is answered, as there, where the walk begins before it asks. One without a way is not. A walk of several steps, each a command (ADR 0055), is answered once.
- **A muted or unopened device** counts for nothing: the choice is made all the same, as it takes no draw from the game.
- **What another player does with a unit** is not answered here, as only the client that sent the order plays the answer.

**As built in S13.** The host tells what happens in a fight as events, and `GeoscapeClient.Sounds.cs` plays them from `GEO.CAT`. Order and step of every sound of an interception, and order and time of those of a base defense, are the reference's in the scenarios of both oracles.

- **An interception's facts** (`InterceptionAction`) come with the step in which they happen, window by window. Only a shot has a sound of its own on it; a UFO whose rule has none is told with -1, for which the client plays `ufoFire`. A craft weapon without a sound is silent, where the reference logs an error for each shot.
- **`startDogfightSound`** is chosen by the client from its own numbers. The reference draws it from the game's stream, which takes a number of it also where there is only one such sound (40k), so a game with any goes on with other numbers here. It is played at the first step of a window, also of a minimized one, as there.
- **A base defense's rounds** are resolved in one command, which tells each facility's turn (`BaseDefenseFired`). The client plays them in the time that `BaseDefenseState` takes: a step each 250 ms, 416 ms from a shot to its hit, and three explosions for a UFO that is destroyed.
  The code asks for 333 ms between shot and hit, but `Timer::think` moves the start of the next interval by the new one too, so that it takes 2 x 333 - 250. A facility without ammunition takes its time without a sound.
- **The windows do not wait for that.** What follows the firing is on the screen at once, and the sounds go on beside it until they are over, a battle's screens open or another campaign is loaded. The pause menu and the screens that are opened over the geoscape hold them, as it does not tick under these, and they go on after it. A base's screens and the geoscape's own windows do not hold them. In the reference the window shows the rounds one by one and only then has its OK. That comes with the window itself (branch 7), and with it these times. Until then the sounds may play behind windows that are already open: accepted by the maintainer on 2026-12-30.
- **A rule's sound that the set does not have** is told when it is first played, not at the load as by `RuleBaseFacility::afterLoad`. An unknown mod, an index below -1 and one past the mod's size stop the load, as there; for `startDogfightSound` only an unknown mod does, as for all sounds with the offsets of `BATTLE.CAT` ([ADR 0039](0039-battle-save-intentional-differences.md)).
- A facility without `fireSound` or `hitSound` has the first sound of the set, not none, as there. A UFO's `hitSound` is played by nothing in the reference's fights, nor here; the window of a base that it destroyed has it (S14).
- Only the client whose command fired a base's defenses hears them, as only it is shown their outcome.

**As built in S14.** What the geoscape's windows open with, a take-off, a hunt that begins, and `SelectMusicTrackState`.

- **A window's sound** is played when it is on top for the first time (`State::init`), so that a window which waits below another one is heard only behind it. The host tells the rule's sound with the fact: a UFO's `alertSound` only while it has no number yet, a deployment's for its site, a UFO's `hitSound` for a base that it destroyed or damaged.
- **`selectBaseSound`, `selectSound` and `takeoffSound`** are chosen by the client from its own numbers, where the reference draws them from the game's stream, as `startDogfightSound`. The first two are heard only for a target that is clicked on the globe or chosen from the list of several, as there; Enter on the target that is selected by the port's own keys counts as such a click. The host says which craft takes off (`TakesOff`): the first of a wing, not one that is its own target.
- **With several clients** a take-off is heard only by the one that sent the craft, as it comes with the result of that command, like the defenses of a base. The sounds of the alerts and of a hunt that begins come with the host's notices, once to each client.
- **`huntAlertSound`** is played at once, not by its window. With `oxceGeoSuppressRedundantHKAlert`, the default, a craft that already pursues the UFO gets no window but the sound, and time goes on. So `UfoHuntHeard` is an event over which the clock does not pause.
- **A UFO that was found without an alert** (`noAlert`) has no number. The reference numbers it when it is clicked, and that window has the `alertSound`. The port does not number it on a click, so this window is silent. The same click gives a landed UFO that has no landing number yet one (`STR_LANDING_SITE`), which the port does not do either. Both change the campaign, so the click has to become an act of the host. For branch 7, with the window itself (the plan's hand-off table).
- **`SelectMusicTrackState`** lists the tracks that the lookup has a source for. A chosen track of a file or of MIDI loops, whatever its name; one of AdLib starts again only by its own data or with `musicAlwaysLoop` ("How often a track plays"). The choice leaves the name that was asked for last, so that the globe's or the battle's own music does not end it until another name is asked for. A track that turns out to be damaged leaves the music that plays, with the lookup's diagnostic. If a name was still being opened when it was chosen, that name counts as never asked for, so that it plays when it is asked for again.
  On the geoscape only the key opens it as yet; the button is in the extended links (branch 7).

**As built in S15.** The device measures its own callback (`AudioCallbackCost`): the time of the last 1,024 calls, the slowest one, and the bytes that the calls have allocated. The first call is left out, in which the runtime compiles the code and looks SDL's function up, for which that allocates 32 bytes once.
A collection of the garbage may count what is left of a thread's allocation buffer as allocated, so one call with bytes is no fault and a second one is. The unattended runs print the numbers with the tracks they have asked for, in their order.
`--sdl-audio-smoke` plays on every voice of the mixer and a streamed track, by the way that the game takes, and fails when one of them does not play or the callback allocates. How long the callback took does not fail it, as that is the machine's too. It plays for a second, and waits up to 30 s longer for the device's first call, which a busy machine can delay; without one it fails.

## Consequences

- Loading a mod costs no decoding of audio; memory is bounded by the cache, and the first use pays.
- Each later branch hands the service its screens' cues: facility placing (8), selling (9), the articles' music (10), videos with their fades, slideshows and the quick battle's
  music (11). `FlcPlayer`'s sound becomes one more source.
- What the mixer makes of the sounds is not compared with the reference, but for AdLib's loud notes. Tests compare lookups, cue logs, durations, loop points, the AdLib chip's samples and the events of its player.
- New compiled rule fields raise the compiled cache's format (ADR 0022).
- Whether it sounds right on a real device can only be judged by a person.
