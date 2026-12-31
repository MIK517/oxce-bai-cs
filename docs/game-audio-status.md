# Game audio status

Phase 8 branch 5 (`claude/game-audio`), from `main` after PR #103 (`e6553767`). Plan: [Phase 8 branch
5](phase-8-plan.md#branch-5--game-audio). Decisions: [ADR 0057](decisions/0057-game-audio-playback.md) (this branch's own), [ADR
0052](decisions/0052-game-audio.md), [ADR 0006](decisions/0006-sdl3-audio-and-owned-mixer.md) and [ADR
0007](decisions/0007-music-decoding-and-synthesis.md); [ADR 0050](decisions/0050-battle-presentation.md) for the battle's cues, [ADR
0046](decisions/0046-user-options.md) for the options, [ADR 0037](decisions/0037-host-authoritative-session.md) for the session rules.

## Progress

| Slice | State |
|---|---|
| S0 planning | Done (2026-12-28): the slices, ADR 0057, this record |
| S1 the sound sets, headless | Done (2026-12-28) |
| S2 the service in the app, the interface's sounds | Done (2026-12-28) |
| S3 streamed voices, WAV | Done (2026-12-28) |
| S4 the packages' reviews, MP3 | Done (2026-12-28); NVorbis is not added |
| S4b OGG Vorbis, an owned decoder | Done (2026-12-29) |
| S5 FLAC, an owned decoder | Done (2026-12-29) |
| S6 the music's lookup and its callers outside the battle | Done (2026-12-29) |
| S7 the battle heard: cues, music, ambience | Done (2026-12-29) |
| S8 AdLib, the chip's state | Done (2026-12-29) |
| S9 AdLib, the chip's output and the source | Done (2026-12-29) |
| S10 AdLib, the player | Done (2026-12-29) |
| S11 MIDI and the sound font | Done (2026-12-29); the port ships no font (the maintainer, 2026-12-29) |
| S12 the unit responses, panic and berserk | Done (2026-12-29) |
| S12b an option for the volume of the battle's ambience | Done (2026-12-30) |
| S11b the system's instruments as the default, no shipped font, the instructions for players | Done (2026-12-30) |
| S13 the geoscape's fights heard | Done (2026-12-30) |
| S14 the geoscape's windows heard, `SelectMusicTrackState` | Done (2026-12-30) |
| S15 acceptance, the unattended part | Done (2026-12-30); [a person's part](#for-a-person-on-a-real-device) is the maintainer's |
| S16 branch audit | Done (2026-12-31) |
| S17 the reference's speed of files as an option, the port's own list of options | Done (2026-12-31); [what is left](#next) is a person's |

## S0 — Planning (2026-12-28)

The scope of each slice is in the [plan](phase-8-plan.md#branch-5--game-audio), the decisions in [ADR
0057](decisions/0057-game-audio-playback.md). Nothing was built or run for this slice but a scan of the private corpus' files.

**Sizes.** Estimates in changed lines of source and tests together, from the reference's line counts (`fmopl.cpp` 1,407, `adlplayer.cpp` 880, `GMCat.cpp` 394,
`SoundSet.cpp` 249, `AdlibMusic.cpp` 175, `Music.cpp` 160, `ExtraSounds.cpp` 152, `SelectMusicTrackState.cpp` 148, `Sound.cpp` 132) and the size of
branch 4's slices:

| Slice | Estimate | Slice | Estimate | Slice | Estimate |
|---|---|---|---|---|---|
| S1 | 1,180 | S7 | 1,050 | S13 | 1,000 |
| S2 | 1,200 | S8 | 750 | S14 | 1,050 |
| S3 | 1,050 | S9 | 850 | S15 | 800 |
| S4 (without OGG) | 700 | S10 | 950 | S16 | by its findings |
| S4b (OGG) | 1,200 | S11 | 950 | | |
| S5 | 650 | S12 | 1,200 | | |
| S6 | 1,000 | | | | |

Three have little room. If one grows, its last piece becomes the next part: in S1 the interfaces' `sound` and `getSoundByDepth` with its rule, in S2 the audio page's
samples and format with the reopening at a restart, in S12 the panic and berserk sounds.

**Order.** S1 and S2 make the original games' sounds and WAV sounds heard. S3 to S5 come before the music, since most mod sounds are OGG too. S6 needs S2 and S3; it
plays files, and S10 and S11 add their formats to its lookup. S7 needs S2 and S6. S8 to S11 need only S3 and S6. S12 needs S2 and S7 (which first sets
`BattleUiContext.PlaySound`), S13 only S2, S14 S2, S6 (the track window) and S13 (the sounds of UFOs). So S8 to S11 may change places with S12 to S14, and S12 with S13 and S14. S15 needs all.

**The private corpus** (all of `fixtures/private/mods`, 4,276 files, 531 MB):

| Format | Files | Where |
|---|---|---|
| WAV | 2,303 | sounds; the largest 13.9 MB (Rosigma) |
| OGG | 1,947, all Vorbis; mono and stereo, 16 to 48 kHz | 105 in a `SOUND` folder (music), the rest sounds |
| MP3 | 22 | 20 beside Rosigma's sounds, which no rule names (S1), 1 in 40k's `SOUND`, 1 in Final Mod Pack |
| FLAC | 4 | beside Rosigma's sounds; their rules are commented out (S1) |

Beside the mods: TFTD's 20 MIDI files, UFO's `ADLIB.CAT`, `AINTRO.CAT` and `GM.CAT`. No MOD file, no rule with `ambienceRandom`.

**Found in the code while planning**, for the slices named:

- An interface's `music` is read and not resolved (`RuntimeInterface`) (S6).
- `ManagedAudioMixer` has the buses, but stops the oldest interface sound at a third, refuses a gain above 1 and mixes clips only (S2, S3).
  `SdlAudioPlaybackDevice` is opened by `--sdl-audio-smoke` alone (S2).
- The hooks wait: `ScreenContext.WindowPopupSound` and `ButtonPressSound`, `Window.Mute`, `ScreenApp.VolumesChanged`, `Volumes` and `BackgroundMute`,
  `GameApplication.Mute` (always false; `OptionsBaseState` opens `OptionsNoAudioState` by it), `OptionsAudioState.NoMusicFormat` and `NoSoundFormat` (S2, S6).
- `ResourceDescriptorResolver.MusicExtensions` takes the first file that exists and knows no catalog and no preferred format (S6).
- `BriefingState` has its `playMusic` parameter, which nobody passes (S6). `BattleState.Music`, `Ambience`, `AmbientVolume` and `AmbienceRandom` with its delays are kept and
  saved, but no query tells them (S7: `BattleOverview` does).
- `BattleUiContext.PlaySound` gets every cue of the battle and the inventory with its angle, and nobody sets it (S7).
- Not read from the rules at all: `goodDebriefingMusic`
  and `badDebriefingMusic` (S6), `enableUnitResponseSounds`, `unitResponseSounds`, `unitResponseSoundsFrequency` (S12), `startDogfightSound` (S13),
  `selectBaseSound` (S14). A deployment's `alertSound` is deferred (`TerrainDeploymentRuleLoaders.cs`, S14); the sounds of UFOs, craft weapons and
  facilities (S13) and of crafts (S14) are read raw.
  New compiled fields need the compiled cache's format raised (PR #97).
- `UnitPanicked.SoundPlayed` says only whether the rules have a sound (`BattlePanic.HasPanicSound`) (S12).
- `Dogfight.cs` and `BaseDefense.cs` tell texts of what happened, no hits or shots as facts (S13).
- The screen inventory has one state of this branch, `SelectMusicTrackState`; the refusal inventory has no sentence about sound or music. The branch's own
  refusal is the client's `BattlescapeState.MusicTrackCode` (S14).

**A bug placed: it is fixed.** A new campaign of 40k without Rosigma stopped at 12:29:55 of its first day with "Craft weapon service values exceed the supported
range.": 40k lowers `STR_CANNON_UC` to 50 rounds, while its starting interceptors carry 100. By reading: `b8975152` took the comparison with
`ammoMax` out of `PreflightServicing` (`CampaignServicing.cs`), with a test in `CraftServicingTests`; `71e4561a` warns of such a craft at the load (`OXCE-MOD-0042`), and
`ff095423` leaves a disabled weapon out of the rearming. All three are on `main` before this branch ([record](strategic-readiness-status.md)). The sentence
is left for negative values and for sums beyond an integer. No slice here has it. The campaign was not run again for this check.

**Changed in the plan.** The branch's hand-off rows stay. New rows give the sounds of screens that later branches bring to those branches (7 to 11), and the
fades that ADR 0052 names to branch 11, since only `VideoState` fades. ADR 0057 amends ADR 0042 on the panic sounds; ADR 0042 says so.

**Not settled here:**

- Which sound font the port ships: none. The maintainer decided on 2026-12-29 (ADR 0057, "MIDI needs a sound font") that MIDI plays with the operating system's instruments by default, that the player can choose a file of their own instead, and that the instructions for players recommend GeneralUser GS.
- MeltySynth passed its review for the synthesizer and, behind a check of the port's, for its reader of fonts (S11). NLayer passed for its decoder of frames, NVorbis did not (S4); that NLayer stays with that decoder alone is settled (the maintainer, 2026-12-29).

## S1 — The sound sets (2026-12-28)

Reference: `Mod::loadVanillaResources` (`Mod.cpp:5620-5715`, `:5774-5792`), `getSound`, `getSoundByDepth`, `loadSoundOffset`, `loadConstants` (`:2701-2711`), `SoundSet.cpp`, `SoundDefinition.cpp`, `ExtraSounds.cpp`, `CatFile.cpp`,
`RuleInterface::load`. Nothing is played yet.

- **The sets** (`RuntimeSoundSets`, by `RuntimePresentationContent.LoadSoundSets(options)`): each sound's source by set and index, without decoding. `preferredSound` first, then the Windows files, then the DOS ones, for each of the
  two sets on its own; the last one found is `Format`. With `soundDefs` the indices run on, an entry that the file lacks included. The mods' `extraSounds` go over them, from the resolver's descriptors.
- **The samples** (`SoundLibrary`, in `Oxce.Resources`): `Load` answers `Ready`, `Silent` (an entry too short to be a sound, as the reference has it), `Missing` or `NotDecodable`; the last two are one diagnostic for
  each sound (`OXCE-MOD-0043`, `-0044`). The decoder is chosen by the content (`SoundFileCodec`). `ByteBoundedCache` is `ResourceRuntime`'s cache taken out, now used by both.
- **The rules:** `RuntimePresentationContent.InterfaceSounds` (button, popups, the six of the dogfight) and `RuntimeInterface.Sound` are in their mod's range, -1 for none; `disableUnderwaterSounds` decides `BattleSoundSet`. An index
  that names a mod not loaded, is below -1 or is past the mod's size refuses the content, as `Mod::loadOffsetNode` does; the battle's sounds go without the last two checks
  ([ADR 0039](decisions/0039-battle-save-intentional-differences.md), "The sound index's mod size limit"). Only the value that is left after all rules is checked, where the reference checks each as it reads it: a wrong one that a later rule replaces stops
  the reference's load and not the port's. The compiled cache is at `CompilerRevision` 90.
- **A set without sounds:** one diagnostic when neither of its files is there or the one found has no sounds; a `soundDefs` rule without `file`, or whose file
  lies in the mod's root and not in `SOUND`, is one too and shares no sounds. One whose file lies in neither refuses the content in both input modes (`OXCE-MOD-0023`, a declared resource that is missing), where the reference logs it and goes on. A `soundDefs` rule of more than
  65,536 sounds, the limit of a CAT file here, stops the load; the reference has no limit.
- **Left out:** AIFF and VOC files, which SDL_mixer can read too, are "of no known sound format", an AIFF track too (S3). The corpus has none.
- **Fixed on the way:** the shared count of a `soundDefs` set took a range that ends before it starts for a negative number, and a second rule's ranges were put before the first one's single sounds.
  The ranges came back from the compiled cache as zeros, since `System.Text.Json` writes a tuple without its values: they are records now, and a test refuses tuples in the types that the cache writes.
- **The shared counts do not follow `preferredSound`:** they are part of the compiled content and always come from the Windows file if it is there. In the reference they come from the file that is loaded. The two editions have equally many
  sounds (14 and 55), so it makes no difference for the original games (ADR 0057, "The shared sounds").

**Measured** (`PrivateSoundSetCorpusTests`, every index of every set, the same after a load that compiles the rules and after one from the compiled cache):

| Content | Sounds | Decoded | OGG among them (S4b) | Bytes decoded |
|---|---|---|---|---|
| UFO, Windows and DOS files | 126 | 126; 124 and 2 silent | | 2.8 MiB |
| TFTD | 152 | 152 | | 2.1 MiB |
| 40k | 1,399 | all | 991 | 318 MiB |
| 40k with Rosigma | 3,436 | all | 1,655 | 622 MiB |

The largest decoded sound has 10 MiB, the average with Rosigma 190 KiB. The cache's bound stays 128 MiB (`SoundLibraryOptions`), about 700 sounds: a battle uses far fewer, and one that was dropped is decoded again in some milliseconds. No rule of the corpus names an MP3 or FLAC sound: Rosigma's files of these formats lie unused.

## S2 — The service in the app and the interface's sounds (2026-12-28)

Reference: `Game::initAudio`, `setVolume`, `volumeExponent` and the focus in `Game::run`, `Sound.cpp`, `State::init` (`State.cpp:285-329`), `TextButton::soundPress`, `Window::popup`, `StartState::init`, `OptionsAudioState`, `Mix_SetPosition` of
SDL_mixer 1.2.

- **The service** (`AudioService`, in `Oxce.Engine.Audio`): sounds by set and index on the reference's channels, the volumes in the mixer's whole steps, `StereoSound`, `backgroundMute`, the log of the last 1,024 cues (`Cues`). A sound that is not in the cache is
  loaded by a worker, once however many cues wait for it, and starts in `Update`, which `ScreenApp.Think` calls; the cue is dropped if its state has left the stack by then, except a button's press, which mostly closes its screen. The press and the three popups
  are read with the content, so they are heard at once. The loads run on the thread pool, or on the scheduler that the service is given: the tests give `HeldLoads` and run them themselves, as a test that holds a pool
  thread and waits for another can wait for minutes on a busy machine.
- **The device** (`SdlAudioDevice`): `audioSampleRate` and `audioChunkSize`, at least 512 frames for each 11,025 Hz, by SDL's hint. `CampaignComposition.OpenAudioDevice` opens it, `UseAudio` gives it to the application, `GameApplication` and
  `CampaignSdlCommand` use both.
- **Mute** (no device, or one that stopped working): no sound file is read, the cues are logged as `Muted`, and the audio page is `OptionsNoAudioState`. It stays for the process, as `Options::mute` does.
- **The mixer:** a third interface sound takes a free effect voice with the effects' volume, or is dropped.
- **The screens:** a state's own sound (`ScreenState.CustomSound`, else its interface's, also when the custom one is -1) once, its windows then silent; the button press, the popups, the samples of the audio page and the sounds' edition on it; a restart stops the sounds and opens the device again.
- **Unattended runs are never heard:** `--sdl-menu-smoke` and `--campaign-sdl-smoke` force SDL's dummy driver over the environment, refuse any other, print what became of the cues and fail without a device; the second plays the button's press once and fails unless it is played. `--sdl-audio-smoke` still plays a tone on the system's device unless the environment names the dummy driver. The tests of the app use `RecordingAudioDevice`.
- **S1's review:** its five findings are closed: the refusal of a `soundDefs` file that lies nowhere (with a test) and the check of the final value only (both in S1 above), the sounds that have the checks (ADR 0039), the two sounds with `BATTLE.CAT`'s offsets
  ("Left to build on"), and the test of too many sounds, which now fails at the build.
- **Differences:** [ADR 0057](decisions/0057-game-audio-playback.md), "As built in S2".
- **Left out:** `audioBitDepth` (the output has always 16 bits; 8 turns AdLib off, S10); the current music format (S6). `PlayResponse` has no caller yet (S12), and no state sets `CustomSound` (S14).
- **Not shown by the smoke runs:** how it sounds, and a device that is really lost. On 2026-12-29 the maintainer listened to the build of `416770cd` on a real device under Windows: the interface's sounds (button presses, popups, the audio page's samples) seem to work fine.
  Later that day they listened to all that S1 to S7 brought, the battles and Rosigma's music too: it sounds fine. Still untried there: a device that is really lost.

## S3 — Streamed voices, WAV (2026-12-28)

Reference: `Music::play`, `stop`, `pause`, `resume`, `isPlaying` (`Music.cpp`), the music line of `StartState::init`. `isPlaying` asks `Mix_Playing(-1)`, which counts the sound channels and not the music, and nobody calls it; `IsMusicPlaying` tells of the music, and is false while the first track is still being opened. How a track is streamed is the port's own (ADR 0057, "Music is streamed"). Nothing in the game asks for a track yet (S6).

- **The source** (`PcmAudioSource`, in `Oxce.Formats.Audio`): the rate, the channels, `Read`, `Rewind`. `SoundFileCodec.OpenStream` chooses it by the content. `WavePcmSource` reads what `WavePcmCodec` does, ADPCM too, in pieces of 16 KiB;
  a file that cannot seek (an archive's entry) is opened again at each loop, and a cut in it shows only when it is reached.
- **The buffer** (`StreamedAudio`): one thread for each track ("Music decoder") decodes ahead and closes the source (one that is stopped before its thread began is closed by whoever stops it), the mixer reads; they share two counters and no lock. The callback signals nothing, so the thread looks for room every eighth of the buffer. A track is repeated without a gap, also one of a few frames, which is kept in memory when it is shorter than a piece.
- **The voice:** `IAudioOutput.PlayStream`, with a clip's rate conversion; `IAudioPlayback.SetPaused`. Where the decoder is late there is silence, the track stays where it is, and each such buffer of the device is counted once (`AudioService.EmptyMusicBuffers`).
- **The service** (`AudioService.Music.cs`): `PlayMusic(name, open, loop)`, `StopMusic`, `IsMusicPlaying`; the cues `Track` and `LoopedTrack`. The track is opened beside the loop with its first piece decoded; until then the old one plays on, and it stays if the new one cannot be opened
  (`OXCE-UI-0005`). Only the last track asked for counts. `StopSounds` leaves the music, `StartState` stops it, and a restart, a lost device and the end of the service close it.
- **Limits:** 384,000 Hz, 8 channels, 16 MiB before the samples, 65,553 bytes of a format; a track without samples ends also when it is endless.
- **S2's review:** a load whose cue was stopped just as it was ready leaves the service at the next update (F1), and the half of an assertion that could not fail is gone (G1).
- **Differences:** [ADR 0057](decisions/0057-game-audio-playback.md), "As built in S3".
- **Checked:** each branch above was undone once to see its test fail; what waits for another thread has a limit (`WithinLimit`), so that a broken decoder fails its test and does not hang the run. Three have no test, since they change nothing that a test can see without a clock: how often the thread looks for room and that a stop wakes it, the bound on the frames that the mixer gives back (without it the counters agree again by themselves), and the check that leaves the shared stopped voice unpaused.

**The buffer** is 2 s (352 KiB for stereo at 44,100 Hz), looked after every quarter of a second, so a hold-up of 1.75 s is not heard. Measured in Release on the 2,303 WAV files of the private mods, 5,416 s in 35,124 pieces of 4,096 frames; the system may have held
some of the files in memory already:

| | Median | 99.9% | Worst |
|---|---|---|---|
| A piece, first pass | 0.011 ms | 0.63 ms | 4.4 ms |
| A piece, second pass | 0.011 ms | 0.23 ms | 0.3 ms |
| A piece of the largest file (13.9 MB, 1,703 pieces), first pass | 0.010 ms | | 0.29 ms |
| Opening, first pass | 6.6 ms | | 20 ms |

## S4 — The packages' reviews and MP3 (2026-12-28)

Reference: `Mod::loadMusic` and `ExtraSounds::loadSound` leave the formats to SDL_mixer. A track is read there by mpg123, whose `libmpg123-0.dll` was asked what made files give; as a sound SDL_mixer reads no MP3 at all, so that a mod's MP3 sound is silent there and heard here. The differences are in ADR 0057, "As built in S4".

- **The reviews** are in [ADR 0057](decisions/0057-game-audio-playback.md), "The packages reviewed in S4". NVorbis 0.10.5 is **not added**: a cut codebook in a header holds its thread for ever, and the header's sizes are allocated unchecked. OGG has an owned decoder instead (S4b). NLayer 3.1.1 is added for its decoder of frames alone; `ProjectDependencyTests` holds the port to the reviewed types.
- **MP3** (`Mp3Source`, `Mp3FrameHeader`, in `Oxce.Formats.Audio`): the frames, the tags (ID3v2, ID3v1, APE, Lyrics3) and the encoder's notes are read by the port, in a window of 16 KiB; layers I and II come with it. `SoundFileCodec.OpenStream` has it for tracks, `Decode` for whole sounds through `ReadAll`, which bounds the frames of any source.
- **Limits:** 16 MiB for a tag, 64 MiB for tags in a row (S16), 64 KiB without a frame of the track, be it other bytes or frames of another rate or number of channels, 64 frames in a row that cannot be decoded, each silent for its time; the rate and the channels are bounded by the format itself. What a damaged file does is in ADR 0057, "As built in S4".
- **`SoundFileCodec.Identify`** now also knows MPEG version 2.5, which one file of the corpus has.
- **S3's review:** its finding F1 is closed: ADR 0057 tells rightly what is lost with a damage and when a track counts as one that cannot be opened.
- **The corpus** (`EveryMp3FileOfTheModsDecodesWholeAndInPieces`): all 22 files, 1,785,024 sample frames, as many as their headers tell when they are counted without the port; `BRIEFGENERIC` of 40k is the only one that a rule names. None has an encoder's notes, so the part of the loop without a gap is tested by made files only.
- **Tests** use frames made by hand (`Mp3TestFile`). Each branch was undone once to see its test fail. S4b added a test of what may follow a last tag (G3 of S4's review). Four were not: the lock around NLayer's decoder and the condition for moving the window, which change nothing that a test can see without chance or a clock; that a lack of memory is no damaged frame; and the end of a file inside a tag that cannot be sought over, whose loss would be a test that does not end (its case is among the cut files).
- **Measured:** in Release on those 22 files, a piece of 4,096 frames takes 0.31 ms (median of 449), the slowest 11.7 ms with the first use of the decoder in it, against the 1.75 s that S3's buffer bridges.

## S4b — OGG Vorbis (2026-12-29)

Reference: `Mod::loadMusic` and `ExtraSounds::loadSound` leave the format to SDL_mixer and libvorbisfile. The decoder is written from the Vorbis I specification and RFC 3533 and complete, floor 0 included; no package. What it does and where it differs: ADR 0057, "As built in S4b".

- **The parts** (in `Oxce.Formats.Audio`): `OggPackets` (the pages with their checksums, the packets of one Vorbis stream after the other), `VorbisCodebook` with `VorbisBits`, `VorbisFloor`, `VorbisSetup` (the headers, the mappings, the residues), `VorbisDecoder` with `VorbisTransform` (the inverse MDCT), and `VorbisSource`, the only public one. `SoundFileCodec` has it for tracks and for sounds.
- **Limits:** 96 KiB in a row without an undamaged page, 64 MiB of pages without a packet of the sound (S16), 16 MiB for a packet, 1,048,576 entries and 4,194,304 numbers in all codebooks together; 262,144 lines decoded without a sample, a line for each packet without a block among them, and 1 MiB of damaged pages.
  The last three hold over all streams of a file, are paid for by the sound (by undamaged pages) and begin anew at `Rewind` (ADR 0057). With them the worst made file, floor 0 of order 255 in 8 channels whose blocks are all cut away, holds its thread for 0.3 s; without them 155 KiB took 22 s. Everything that a header names is checked when it is read. In a packet with sound the reader tells its end, which ends every loop.
- **Held against the reference:** its own `libvorbisfile-3.dll` decoded the 1,947 files of the corpus (917,693,771 sample frames) and 1,120 made ones in a script, those with heights beyond floor 1's range among them, which the first comparison had left out. The lengths are equal, and so are the samples of the corpus but for 1 step of rounding, except in one track whose first page cuts the start; of the made ones 959 are equal so, and each other difference is rounding or overflow far beyond the range (ADR 0057).
  `VorbisSourceTests.Setups` keeps numbers of that library for twelve made files, and more tests its sums.
  8,000 cut corpus files with changed bits behind right checksums were all decoded or refused, none for longer than 57 ms.
- **S4's review:** its three findings are closed: ADR 0057 says that up to 64 KiB of another rate are left out silently (G1), the summaries of `Mp3Source`'s limits are right (G2), and what may lie behind a last tag has a test and a sentence in the ADR (G3).
- **Tests** use files whose setup and packets are made up from a seed (`VorbisTestFile`), since every bit pattern is a sound when a codebook uses all its codes. Every bit of three setups is changed once, and the number of those that are refused holds the checks of the headers.
  Each branch was undone once to see a test fail. Some change nothing that a test can see, most since a later check does the same: the limit of floor 0's step below its last one, which the formula never reaches; the end of a packet inside floor 1, behind which there are no lines either; and the refusal of a cut list at its first item, since the header's last bit is missing then too; the same for a cut codebook; the packet that is kept at a new stream; the end of a packet at floor 0's loudness; and an end before the start of a block.

Measured in Release on all 1,947 files, 225,113 pieces of 4,096 frames: a piece takes 0.14 ms (median), 0.82 ms (99.9%), 12 ms at worst, against the 1.75 s that S3's buffer bridges; opening takes 0.45 ms (median), 3.9 ms at worst.

## S5 — FLAC (2026-12-29)

Reference: `Mod::loadMusic` and `ExtraSounds::loadSound` leave the format to SDL_mixer and libFLAC. The decoder is written from RFC 9639 and complete. What it does and where it differs: ADR 0057, "As built in S5".

- **The parts** (in `Oxce.Formats.Audio`): `FlacBits` (the bits with the checksum of the frame), `FlacFormat`, `FlacFrameHeader` and `FlacFrameDecoder`, and `FlacSource`, the only public one. `SoundFileCodec` has it for tracks and for sounds, also behind an ID3 tag. No known format is without a decoder now, so that refusal is gone.
- **Limits:** in ADR 0057. A frame's memory is 5.1 MiB at most, for the largest one. The worst made files hold their thread for 0.16 s (40 MB without a frame) and 0.08 s (frames that are given up).
- **Held against the reference:** its `libFLAC-8.dll` decoded the corpus, 3,000 made files and 4,000 damaged ones in a script (`.agent-tmp/s5-probe`), and its `SDL_mixer.dll` was asked on the dummy driver which kinds it plays. The numbers are in the ADR.
- **The corpus** (`EveryFlacFileOfTheModsHasTheSamplesOfTheReferencesDecoder`): four mono files of 24 bits, 120,960 sample frames. The test keeps sums of the samples that the reference's library gives, which have the MD5 sums that the files tell.
- **S4b's review of the fixes:** its four findings are closed: a stream pays for itself if it is heard for about a quarter of a second (H1); a loudness of exactly 32 bits in floor 0 was asked of the reference's library, which overflows, and is named in the ADR (H2); the rounding is told of the largest line of the spectrum (H3); a test of 1,100 streams holds that a frame pays for two lines (H4).
- **Tests** make files from given samples (`FlacTestFile`), so that what is decoded has to be these again. Each branch was undone once to see a test fail, some only after the audit had named them; without the end of a file inside a block that cannot be sought over, the test does not end. These change nothing that a test can see. A later check does the same: a first byte of the number that is 0xFF, a size and bits of code 0 or 3, and the value of a unary number behind the file's end.
  They only save time: the seek over what lies before the frames, and the looks for the file's end after each subframe and each partition. And the bits that are kept clear behind the held ones.
- **The audit** (1 High, 4 Medium, 3 Low): all closed. A file that is cut in its last block before the frames is refused, so that S6's lookup goes on (F1); ADR 0057 has the ID3 tag, cut and damaged sounds, the sixth damaged file and two frames that no encoder writes among the differences (F2, F3, F6, F7); tests hold the branches that had none (F4); this record is right about them and about the memory (F5, F8).

Measured in Release: a piece of 4,096 stereo frames takes 0.09 to 0.2 ms by the kind of its subframes, and 1.1 ms on average, 19 ms at worst, with the largest frames of 8 channels and 24 bits, against the 1.75 s that S3's buffer bridges.

## S6 — The music's lookup and its callers outside the battle (2026-12-29)

Reference: `Mod::loadExtraResources`, `loadMusic`, `getRandomMusic`, `playMusic`, `State::init`, `GeoscapeState::init` and its dogfights' start, `MonthlyReportState`, `GeoscapeEventState`, `BriefingState`, `DebriefingState`. What it does and where it differs: ADR 0057, "As built in S6".

- **The parts:** `RuntimeMusicTracks` (`RuntimePresentationContent.LoadMusicTracks`, no file opened), `MusicLibrary` (`Draw`, `Open`, `Tracks`), `AudioService.PlayMusic(name, number)` with `CurrentTrack`, `MusicFormat` and `MusicAlwaysLoops`, and `CampaignComposition.LoadMusic` for the game and the campaign's own command. `AudioCue.Track` tells which track a name became.
- **The callers:** `ScreenState.Init` for the interface's `music`; `GeoscapeClient.Music` for the globe (`GMGEO1` before the first base, `GMGEO`, `GMINTER`), a dogfight that starts, `GeoscapePopup.Music` (the event's, and `GMLOSE` of the failure's window); the briefing, a reinforcement wave's too; the debriefing; the audio page's current format.
- **Compiled fields:** `goodDebriefingMusic`, `badDebriefingMusic` and the event's `music`; the compiler's revision is 91.
- **Gone:** the resource descriptors `music/...`, which took the first file that exists and which nothing read; `BriefingState`'s parameter `playMusic`.
- **The corpus** (`EveryTrackWithAFileOpens`): 40k has 42 tracks with files (41 OGG, one MP3) and Rosigma 103, all OGG; every file opens, and no name that the screens ask for, the briefings' of deployments and reinforcement waves among them, is without a track. The original games have none before S10.
- **Found while building:** the plan had `GMGEO1` as the quick battle's alone; a new campaign starts with it. The plan is corrected.
- **S5's review of the fixes:** its three findings are closed: the plan and ADR 0052 name the shipped font, the player's own and the system's instruments (G1); ADR 0057 tells apart a track and a sound that end before the first frame (G2); a test's comment has the right size (G3).
- **The unattended runs** print the last track, whether it plays, its format and the empty buffers; `--campaign-sdl-smoke` fails when the content has a track for `GMGEO` and none plays at the end. No run reaches a briefing, a dogfight, an event or the failure's window.
- **The fixture `resource-resolution`** has the track's file under `music`, from the new lookup, where it had the descriptor `music/TRACK`: its expected file was written by hand from the reference's sources, not captured. It is the file that the lookup tries, not one that opens: the fixture's `SOUND/track.ogg` is no music, and the reference's `Music::load` would throw for it.
- **The audit** (3 Medium, 5 Low): all closed. The fixture (F1); tests of the option `preferredMusic` and of the log in the game's own load (F2, F8) and of four branches of the geoscape's music (F3); the runs' output and check (F4); ADR 0057 names the interfaces whose music waits for their screens (F5); the assets matrix (F6); the briefings in the corpus test (F7).
- **Heard by the maintainer** on a real device (2026-12-29): Rosigma's music sounds fine.

## S7 — The battle heard: cues, music, ambience (2026-12-29)

Reference: `BattlescapeState`'s constructor, `init` and `finishBattle`, `BriefingState::btnOkClick`, `Map::animate`, `SavedBattleGame::getMusic`, `playRandomAmbientSound` and `resetCurrentAmbienceDelay`, `Mod::getSoundByDepth`, the constructor of `LoadGameState`, `AbandonGameState::btnYesClick`. What it does and where it differs: ADR 0057, "As built in S7".

- **The parts:** `BattleOverview.Music` and `Ambience` (`BattleAmbience`, whose `DrawDelay` the save's restore uses too); `BattleUiContext.Audio.cs`; `RuntimePresentationContent.BattleSoundSet(depth)`; `AudioService.LeaveBattle`, called at a battle's end, by a load and by an abandon that come from the battlescape.
- **Heard now:** all cues of the battle and the inventory that branches 3 and 4 told, from their side of the screen, and in the set of the depth; the battle's music; the terrain's looped and random ambience.
- **Left out:** the sounds of panic and berserk and the units' responses (S12); the unload's sound in a base's inventory, which comes with that screen.
- **No battle play changed:** the host draws what it drew, and the saved `currentAmbienceDelay` stays as it is.
- **The corpus** has no terrain with random ambience, so a made battle tests it. The original games have no music in a battle before S10.
- **The unattended runs:** `--sdl-menu-smoke` prints what was heard in the battle, from its load until the end of its turn, and fails, with a line of its own, when the content has a file for the battle's music and none plays. A UFO and a TFTD save each play dozens of the battle's sounds without music; one of Rosigma has `GMTACTIC8`, no missing sound and no empty buffer. No run reaches the inventory or the next stage of a battle.
- **S6's review of the fixes:** its three findings are closed: the summary of `LacksMusic` says that a file that cannot be opened counts (G1), the fixture's comment and this record say that the file is the one tried (G2), and the rulesets' matrix has no number of descriptors that goes stale (G3).
- **Two differences gone after the audit:** the inventory's unload button is heard as on the surface also under water, which branch 4 had kept as a difference (`BattleSoundCue.OnSurface`); and only the options' OK plays the battle's music again (`BattlescapeState.Remake`, called by `GameSession.Reopen`).
- **The audit** (2 Medium, 5 Low): all closed. The unload's sound (F1); the inventory before the battle wants its sounds (F2); the options' Cancel (F3); a delay below an int's range has a test, and the two conditions that did nothing, the loop's own check and the one of the music's two places in `init`, are gone (F4); the run's own line for missing music (F5) and its count from the battle's load (F6); S2's section (F7).
- **Heard by the maintainer** on a real device (2026-12-29): battles sound fine.

## S8 — AdLib, the chip's state (2026-12-29)

Reference: `src/Engine/Adlib/fmopl.cpp`. What it does and what is left out: ADR 0057, "As built in S8".

- **The parts** (internal, in `Oxce.Formats.Audio`): `OplTables` (shared by all chips), `OplOperator` (a slot: registers, envelope, phase), `OplChip` with `OplChannel` (the registers, the keys, the rhythm's instruments, the timers, the reset). The unit tests see the project's internal types now.
- **Held against the reference:** `tools/capture-opl-state-reference.ps1` compiles its own `fmopl.cpp` and drives it through 20,000 random writes, resets and timers with up to 1,500 samples of every channel after each; every field of all 24 slots is in the hash (manifest `opl-state`), but for the modulator's outputs, which S9's runs compare. The tables are compared one by one.
  Another system's `sin` or `pow` should cut no entry of the tables differently. Some are whole numbers before the cut (the first of `TL_TABLE`, `ENV_CURVE[2047]` with 16, the sines' zeros and peaks) and come out exactly with every usual `pow`, or with a
  `sin` that is off in its last digit too; the attack's curve ends just above 0, which is cut to 0 either way; and no other entry is nearer to a whole number than 0.0002.
- **Notices:** the three files keep `fmopl`'s, and `NOTICE.md` names it. The LGPL's own text is `LICENSE-LGPL-2.1.txt` since S9, as the maintainer decided.
- **Tests:** 38 deliberate faults were made one by one, and 34 fail `OplChipTests`. Three branches that nothing could tell apart are gone, as something else does the same: the check for an unchanged frequency, the wave at a reset (the register 0x01 has set it) and the second look at the interrupt after a new mask. The fourth, the order of the registers at a reset, makes no difference either and stays as there.
- **S7's review of the fixes:** its two findings are closed. The options' Cancel leaves the battle's view as it is; only their OK starts it anew (`BattlescapeState.Remake`), also when the host is busy until later (G1, from branch 3, ADR 0055). The application's test says what its Cancel half holds (G2).

## S9 — AdLib, the chip's output and the source (2026-12-29)

Reference: `OPL_CALC_CH`, `OPL_CALC_RH` and `YM3812UpdateOne` (`fmopl.cpp`), `AdlibMusic.cpp`. What it does and where it differs: ADR 0057, "As built in S9". Nothing in the game plays it before S10.

- **The parts:** `OplChip.Step` (the sum of all channels for one sample), `OplChannel.Step` and `StepBassDrum`, `OplOperator.Output`; `OplSource` with `IOplPlayer`; `PcmAudioSource.Scale` and `HasOwnVolume`, which `StreamedAudio`, the mixer and `AudioService.HoldTrack` and `SetMusicGain` follow.
- **Held against the reference:** the probe and the manifest `opl-state` have the output too: 1,000 groups of random writes for each of four seeds to two chips that take turns, with the rhythm and the same draws for its noise, 3.6 million samples and the state after each group. And six loud notes at the option's 96 through the source and the mixer, where the reference cuts some and leaves others whole.
- **How loud the original tracks are:** the reference's own player, run over the 22 tracks of `ADLIB.CAT` for four minutes or to their end, reaches 1.85 times the loudest sample; eight tracks go beyond 1, for 0.65% of their samples at most.
- **The licence:** `LICENSE-LGPL-2.1.txt` beside `LICENSE.txt`, unchanged from a local copy, and named in `NOTICE.md`. Nothing that is built or published carries the licence files along yet; there is no release, and it is a row of the plan's hand-off table for branch 12.
- **Tests:** 48 deliberate faults were made one by one in the output, the source, the mixer and the service. 45 failed at once, and one more, a file's track that is held at the volume 0, fails since a test for it was added. Two make no difference: the snare and the tom at the very last level, whose output is 0 anyway.
- **The audit** (3 Medium, 2 Low): all closed. ADR 0057 names the silent chips of a new track, and a test holds them (A1); a test of the limit of the source's own samples (A2); where S10 writes down that AdLib was not heard (A3); the largest difference is 4 (A4); the chip's summary (A5).

## S10 — AdLib, the player (2026-12-29)

Reference: `adlplayer.cpp`, `AdlibMusic::play` and `player`, the AdLib part of `Mod::loadExtraResources` and `loadMusic`. What it does and where it differs: ADR 0057, "As built in S10".

- **The parts:** `AdlibPlayer` (an `IOplPlayer`, with its notice; `NOTICE.md` names it), `OplSource.Open`; `RuntimeMusicSource.CatEntry` and `Normalization`, `RuntimeMusicTracks` with `ADLIB.CAT` and `AINTRO.CAT` behind WAV or first when preferred; `MusicLibrary.Open` with `startsAgain`, which `AudioService.MusicAlwaysLoops` answers.
- **Held against the reference:** `tools/capture-adlib-player-reference.ps1` compiles its own `adlplayer.cpp` with its `fmopl.cpp` (manifest `adlib-player`): six made tracks of both formats, whose bytes are in the fixture, with all of both chips' state after each of 6,000 ticks.
  With `-CatPath` it plays a file of the original game: `PrivateAdlibCorpusTests` keeps one hash for each of the 25 entries of UFO's two files, over 17,000 ticks (four minutes).
- **Settled:** a track that is over still counts as playing (`IsMusicPlaying`), as its last notes may sound and `musicAlwaysLoop` may start it again.
- **Left out:** the fade, which only the videos ask for (branch 11).
- **The corpus** (`EveryTrackWithAFileOpens`): UFO has 14 tracks, and no name that its screens ask for is silent. 40k, with Rosigma or without, gets the three of UFO's intro (`GMINTRO1` to `3`) from AdLib and has files for all others. TFTD has no music before S11.
- **The unattended runs:** in UFO's geoscape `GMGEO2` plays as AdLib, and in its battle `GMTACTIC`, both without an empty buffer. The runs fail by themselves if a UFO without mods has no music now. TFTD's have none, and tell each name once.
- **The audit:** its three findings are closed: the longest title, the longest delay and `audioBitDepth` above 16 have tests (A1); a track without a title that counts more than 16 instruments but ends before the 17th plays, as in the reference (A2); `Read`, not `Rewind`, is named as what starts a track again (A3).
- **Tests:** 72 deliberate faults were made one by one in the player, the source, the lookup and the service, and 65 fail a test, some only since a test was added or the made tracks were changed. The seven others make no difference: the keys let go before the registers are set to 0, and once more behind that, as those writes do the same; the registers of a sample that its channel has already;
  the choice between two notes of the same age, which there are none of; a byte of a note's frequency on the right chip that it has already; and the count of `AINTRO.CAT`'s entries without `ADLIB.CAT`, but for a damaged one's diagnostic.

Measured in Release on UFO's 22 entries, a minute of each: a piece of 4,096 frames takes 0.78 ms (median), 14 ms (99.9%) and 20 ms at worst, against the 1.75 s that S3's buffer bridges. A made track with 4,000 notes in every tick or two takes 9 ms for a piece, which is 93 ms of sound.

## S11 — MIDI and the sound font (2026-12-29)

Reference: the GM and MIDI parts of `Mod::loadMusic`, `GMCatFile::loadMIDI`, `Music.cpp`. What it does and where it differs: ADR 0057, "As built in S11", with both reviews above it.

- **The parts:** `SoundFontBank` (the check of a font's file, then MeltySynth's reader), `MidiSequence` (the port's own reader of MIDI files), `MidiSource`; `SoundFontFile` (which file, read once, told once); `GM.CAT` and `.mid` in `RuntimeMusicTracks`; `UserOptionCatalog.SoundFontId` and the list on the audio page.
- **No font is shipped,** as the maintainer decided after S12 (ADR 0057). What S11 built for one went with S11b.
- **Split off:** the system's instruments (S11b).
- **The corpus:** all 14 tracks of UFO's rules by `GM.CAT` and all 21 of TFTD's play to their ends with a made font, without a diagnostic (`EveryOriginalMidiTrackPlaysToItsEnd`, which holds their lengths; those of three TFTD files were also computed by a separate script). TFTD's `GMDEFEND` and `GMLOSE` stay silent: its rules have no file for them, as in the reference.
- **The unattended runs**, with a made font: TFTD plays `GMGEO6` or `GMGEO2` on the geoscape and `GMTACDRY` in a battle, UFO with `preferredMusic` 7 `GMGEO1`, `GMGEO2` and `GMTACTIC`, all without an empty buffer. Without a font TFTD's runs pass in silence (`LacksMusic` does not count MIDI then), and the log has the diagnostic once for each load of the content.
- **With a real font** MIDI was first heard after this slice, at S12 below; the tests' synthesizer has only played made ones.
- **Tests:** 48 deliberate faults were made one by one in the reader, the source, the font's check, the lookup, the option's list and the app's composition; all fail a test, four only since a test was strengthened.

- **The audit** (3 Medium, 5 Low): the font's modulators and its licence are told as they are, and its recommendation hangs on a listening test (G1, G4); the audio page tells of the missing font, and the system's instruments are refused by name (G2); a note has 64 regions at most (G3); the notice of MeltySynth is the package's text (G5);
  fonts of one name are told apart, and one name in two cases is one file on Windows and macOS (G6); two fonts to ship stop the build, tried by hand (G7). A loop too short for a high note (G8) stays as ADR 0057 tells it. 16 faults made in these fixes all fail a test.

Measured in Release on TFTD's 20 files with the made font, which has one region to a note: a piece of 4,096 frames takes 0.53 ms (median), 1.9 ms (99.9%) and 10 ms at worst, for 93 ms of sound. Large fonts: [performance baselines](performance-baselines.md#the-audio-callback-and-midi-phase-8-branch-5-s15-2026-12-30).

## S12 — The unit responses, panic and berserk (2026-12-29)

Reference: `BattleUnit::prepareUnitResponseSounds`, `BattlescapeGame::playUnitResponseSound` and its four callers, `handlePanickingUnit`, `BattlescapeState.cpp:2885-2891`, `Mod.cpp:3418-3431` and `:3472-3476`. What it does and where it differs: ADR 0057, "As built in S12"; ADR 0042, "The panic message".

- **The rules:** `UnitResponseRules` (the switch, the chances, the lists by name) and `RuntimeUnitResponses`; the lists of soldiers, units and armors in `RuntimeBattleEquipment` and `RuntimeArmorPresentation`; the panic lists as sounds in place of "has some".
- **The host:** `BattleState.UnitResponses` behind `QueryUnitResponses`, `UnitPanicked.Sound`. No battle play changed: nothing is drawn.
- **The client:** `BattleUiContext.Respond`, called for the four answers; Ctrl and X, without a message, only where the mod has responses.
- **The review of S11's fixes** (2 Medium, 5 Low) is closed: a font is refused for the regions that one note reaches, counted exactly (H1); ADR 0057 calls GeneralUser GS the candidate (H2) and tells what a loop that is too short does (H3) and which font the 0.6 s are of, and regions of empty instruments count (H4);
  the shipped font is tested as there (H5); the page's texts for the standard font and `system` (H6); `system` in any case (H7).
- **Heard by the maintainer** on a real device (2026-12-29): TFTD's battle, with GeneralUser GS as the font. The verdict on its music: "mostly fine; not exactly how it was, but very alike". Not each track was heard. TFTD's bubbles and waves were too loud against gunfire. Their level was checked and is the reference's, so that is a preference and no fault: S12b.
- **The maintainer's decision on the font** (2026-12-29): the port ships none, recommends GeneralUser GS in the instructions for players, and plays MIDI with the system's instruments by default (ADR 0057, "MIDI needs a sound font"). S11b builds it.
- **The audit** (3 Medium, 2 Low): all closed. Each refusal after which a walk is answered has a test (I1); so have the rules' chances, fresh and from the cache, and their defaults (I2); ADR 0057 tells the two cases in which a soldier's lists differ from the reference until a load, a new name and new stats, and a test holds them (I3); an empty line (I4) and a comment (I5).

## S11b and S12b — The system's instruments and the ambience's volume (2026-12-30)

No reference: both are the port's own. What they do and why: ADR 0057, "As built in S11b" and "As built in S12b".

- **The parts:** `DlsSoundFont` (DLS to SF2 in memory) behind `SoundFontBank.Load`, which tells the two kinds of file apart; `DlsChannels`, by which `MidiSource` lets the earlier note of a key that is struck again go, with the hold pedal; `SoundFontFile.FindSystemFiles` and `Find`; `IGameApplication.HasSystemInstruments`; `UserOptionCatalog.AmbienceVolumeId`, `AudioService.SetVolumes`, the slider on the audio page; `README.md`, "MIDI music".
- **Removed:** `OxceSoundFont` with its check, the font beside the program, "Standard", and the refusal of the name `system`.
- **The corpus:** all 14 tracks of `GM.CAT` and all 21 MIDI files of TFTD play to their ends with Windows' `gm.dls`, read where it lies (`EveryOriginalMidiTrackPlaysWithTheSystemsInstruments`, skipped on a system without instruments). Loading it takes 0.02 to 0.14 s in Release.
  The loudness of each track was compared by hand with GeneralUser GS: within 4 dB.
- **The unattended run** of TFTD without `portSoundFont` plays `GMGEO5` with `GS sound set (16 bit)`, without an empty buffer; UFO's still plays AdLib.
- **The audit** (1 High, 1 Medium, 5 Low): all closed. A struck key lets its earlier note go (A1); tests hold the places of the system's files and that nobody has to name them (A2); a large DLS file is held once in each form (A3); ADR 0057 and `README.md` tell what a found file does not promise, what is left out of level 2 and which fonts do not work (A4 to A6);
  the smoke run's user folder has the default options again, and the clamp of a sample's key has a test (A7).
- **The review of its fixes** (1 High, 3 Medium, 3 Low) is closed: the earlier note fades by its release and is not cut, also under the pedal (F1); without reflection into MeltySynth, by its public `NoteOff` (F2, F3, F6); a test holds that a font keeps both notes (F4); the lookup for each note allocates nothing (F5), and a font has nothing made for it (F7).
- **Not tried:** macOS and Linux.

## S13 — The geoscape's fights heard (2026-12-30)

Reference: `DogfightState::think`, `update`, `fireWeapon`, `ufoFireWeapon`; `BaseDefenseState::nextStep`; `Timer::think`; `RuleCraftWeapon`, `RuleUfo` and `RuleBaseFacility` for their sounds. What differs: ADR 0057, "As built in S13".

- **The rules:** `RuntimeCraftWeaponRule.Sound`, `RuntimeUfoRule.FireSound`, `AlertSound` and `HuntAlertSound` (S14 plays these two), a facility's `FireSound`, `HitSound` and `PlaceSound` as indices in their mod's range, with faults told by the linker; `RuntimeInterfaceSounds.DogfightStart`. The compiled cache's format is raised.
- **The host:** `Dogfight.TakeActions` with an `InterceptionAction` at each of the reference's places. The forecast of a step runs on copies, whose facts are dropped. `BaseDefense.Fire` tells each shot, and `ResolveBaseDefense` a `BaseDefenseFired` for each before `BaseDefenseResolved`. No draw has changed.
- **The client:** `GeoscapeClient.Hear` for every batch of events; the defenses' sounds wait in a queue that the client's ticks advance.
- **The oracles** `strategic-dogfight` and `strategic-base-defense` log the sounds now, the second one with the reference's own `Timer`, one loop a millisecond. All that they told before is unchanged. New scenarios: a UFO brought down by another craft, a craft and a missile destroyed, a window that starts minimized.
- **From the review of S11b's fixes:** under the pedal, a strike for which nothing sounds leaves the earlier note to the pedal (K1), and the note that may sound with the new one has its test (K2).
- **No unattended run reaches a fight.** They are held by the client's cue log in `StrategicInterceptionTests` and `StrategicBaseAttackTests`.

## S14 — The geoscape's windows heard, and the track window (2026-12-30)

Reference: `State::init` (`_customSound`), `UfoDetectedState`, `MissionDetectedState`, `BaseDestroyedState`, `GeoscapeCraftState`, `InterceptState`, `ConfirmDestinationState`, `MultipleTargetsState`, `GeoscapeState.cpp:1678`, `SelectMusicTrackState`. What differs: ADR 0057, "As built in S14".

- **The rules:** `RuntimeAlienDeploymentRule.AlertSound`, `RuntimeCraftRule.SelectSounds` and `TakeoffSounds`, `RuntimeUfoRule.HitSound`, `RuntimeInterfaceSounds.BaseSelect`. The compiled cache's format is raised.
- **The host:** a `Sound` on `UfoContactDetected`, `MissionSiteDetected`, `BaseDestroyed`, `BaseDamagedByMissiles` and `UfoStartedHunting`; `CraftDestinationChanged.TakesOff`; `UfoHuntHeard` for a hunt without a window, the first `IPassingCampaignEvent`, over which the clock runs on. No draw has changed.
- **The client:** `GeoscapePopup.Sounds`, one of which is played when the window is on top for the first time; take-off and hunt in `GeoscapeClient.Hear`.
- **The track window** from the battlescape's key and its extended links, and from the geoscape's key. `AudioService.PlayTrack` and `Tracks`. `BattlescapeState.MusicTrackCode` is gone.
- **The corpus** (`PrivateSoundSetCorpusTests`): both original games have none of these sounds, 40k has 420 and all of them exist. Four numbers of Rosigma (36, 43, 46 and 56 without `mod: 40k`) name sounds that it does not have: silent with a diagnostic, as in the reference (all 25 such numbers: S15).

## S15 — The acceptance, unattended (2026-12-30)

No reference but the acceptance in the [plan](phase-8-plan.md#branch-5--game-audio). What was added to the code: ADR 0057, "As built in S15".

- **A fault found and closed:** with the music volume at its maximum the first track of AdLib ended the game. The curve gives 1.0000000000000002 there by rounding, and the mixer refuses more than 1. The tests' device took any gain; now it refuses what the mixer refuses.
- **Three campaigns heard** (`PrivateCampaignHeardUfoTests`, `...TftdTests`, `...RosigmaTests`), from an early save over the globe through a fight, a landing and a battle with a turn of both sides to the debriefing and the globe, over the real mixer and the mods' files read as the game reads them. The tracks:
  - UFO: `GMGEO`, `GMINTER`, `GMGEO`, `GMDEFEND`, `GMTACTIC`, `GMMARS`, `GMGEO`. Without a device the same cues follow each other, each of them muted.
  - TFTD: `GMGEO`, `GMINTER`, `GMISPOSH`, `GMTACWET`, `GMDEBPOR`, `GMGEO`. No window covers the globe between the fight and the landing, so `GMINTER` goes on until the briefing, as in the reference (`GeoscapeState::init`).
  - Rosigma: `GMGEO`, `GMINTER`, `GMGEO`, `gmstory2`, `GMTACTIC`, `GMDEBGOO`, `GMLOSE`, `GMGEO`.

  Each track opens, each sound is there and can be decoded, no diagnostic is told, and the mixer allocates nothing for its buffers, with the sounds and the tracks, which are decoded as they are heard and never late (with every voice in use: `StreamedAudioTests`). A buffer in which the garbage collector pauses the threads is not counted, as it may count the rest of the thread's allocation buffer.
  TFTD's MIDI plays with a made font there. The names were compared with the reference's code by reading; no run of the reference was recorded.
- **The rules** (`EverySoundAndMusicOfTheRulesIsThere`): a walk over the compiled content finds every property for a sound or a music by its name, so that a new one is looked up too, and one with a kind of value that the walk does not know fails the test. UFO, TFTD and 40k have all their sounds. Rosigma names 25 numbers without `mod: 40k` that it does not have itself: they are listed in the test, and silent there too.
  All music has a track but TFTD's `GMDEFEND`, for which it has no file. That each sound and track can be decoded is held by the tests beside it (`PrivateSoundSetCorpusTests`).
- **The unattended runs** in Release, on the dummy device: `--campaign-sdl-smoke` with UFO, TFTD and Rosigma, and `--sdl-menu-smoke` from the main menu into a new campaign, a battle save, its turn, the debriefing and the globe with all three.
  So the plan's way from the main menu through a fight to the debriefing is held in two halves and by no single run, and nobody reads the cues of the menu with the real games: its tests have made files. The maintainer's list below begins at the menu for all three. No empty buffer, no missing sound; UFO by AdLib, TFTD by `gm.dls`, Rosigma from its files.
- **The package:** `tools/run-sdl-smoke.ps1 -Audio -DummyAudio` publishes in Release and passes with 15 of 15 voices and the track.
- **The callback** allocates nothing and stays far within its target once its code is compiled. In the first second of a process, with every voice in use, it misses the target at times (19 to 30% of a buffer against 25%), but no buffer was late: [performance baselines](performance-baselines.md#the-audio-callback-and-midi-phase-8-branch-5-s15-2026-12-30), with MIDI by both sets of instruments.
- **The hand-off table:** no client code refuses what branch 5 owns; the refusal inventory has nothing of sound or music, the screen inventory has the audio pages and `SelectMusicTrackState` as ported.
- **The matrices:** sounds, music and the battlescape's screen; the audio device stays partial until physical devices are tried on all systems (Phase 9).

The options, each read where the table says and named by a test:

| Option | Read by | Test |
|---|---|---|
| `audioSampleRate`, `audioChunkSize` | `CampaignComposition.OpenAudioDevice`, at the start and at a restart | `AudioSmokeCommandTests`, `GameApplicationTests` |
| `audioBitDepth` | `RuntimePresentationContent.LoadMusicTracks`: 8 turns AdLib off, as there; the output has always 16 bits | `MusicLibraryTests` |
| `soundVolume`, `musicVolume`, `uiVolume`, `portAmbienceVolume` | `ScreenApp`, at once with each change in the options | `GameApplicationTests`, `OptionsPageTests`, `OptionsListStateTests`, `AudioServiceTests` |
| `StereoSound`, `backgroundMute`, `musicAlwaysLoop` | `ScreenApp` for `AudioService` | `GameApplicationTests`, `AudioServiceTests`, `AudioServiceNamedMusicTests` |
| `preferredSound`, `preferredMusic` | `RuntimePresentationContent`, at a load of the content | `SoundLibraryTests`, `MusicLibraryTests` |
| `portSoundFont` | `CampaignComposition`, at a load of the content | `GameApplicationTests` |
| `portOriginalSampleSpeed` (S17) | `ScreenApp` for `AudioService`, for what starts after the OK | `GameApplicationTests`, `AudioServiceMusicTests`, `ManagedAudioMixerTests`, `SampleRateFixtureTests` |
| `oxceEnableUnitResponseSounds`, `oxcePlayBriefingMusicDuringEquipment` | `UiOptions` for `BattleUiContext` | `BattlescapePlayTests`, `BattleHeardTests` |
| `keySelectMusicTrack` | `BattlescapeState`, `GeoscapeClient` | `BattlescapePlayTests`, `GeoscapeWindowSoundTests` |
| `mute` | Not an option of the file: set without a device (`AudioService.Mute`) | `GameApplicationTests` |

### For a person, on a real device

The maintainer's part of the acceptance. `artifacts/play-test` starts each game with a battle save (`Play UFO.cmd`, `Play TFTD.cmd`, `Play Rosigma.cmd`); its `app` has to be published from this commit first. Tick what sounds right.

| | What to do | What should be heard |
|---|---|---|
| Heard, fine (2026-12-29) | Click through the menus and the audio page | The press, the popups, the samples at a slider's release |
| Heard, fine (2026-12-29) | A battle of UFO and of Rosigma, Rosigma's music | Steps, shots, hits, doors, deaths, from their side of the screen; Rosigma's tracks |
| Heard, "mostly fine; very alike" (2026-12-29) | A TFTD battle with GeneralUser GS as "Instruments for MIDI music" | TFTD's music, not each track heard; the ambience was too loud, see the slider |
| [ ] | UFO from the menu on, with the music volume at its maximum too | AdLib's music on the menu, the globe, in a battle and at the debriefing |
| [ ] | TFTD without a chosen font, from the menu on, on the globe and in a battle | Its music with Windows' own instruments; no burst of noise on high notes, no track that ends early, no instrument that is plainly wrong |
| [ ] | The same for the tracks not heard yet with GeneralUser GS, and UFO with `preferredMusic: 7` in `options.cfg`, with both sets of instruments; the End key lists the tracks | The same |
| [ ] | TFTD's battle, "Battle ambience" under Options, Advanced, "C# PORT" | Bubbles and waves softer at once with each click, and silent at 0 |
| [ ] | Rosigma from the menu on | The menu's music and presses, then the globe's |
| [ ] | Rosigma's sounds of 48,000 Hz, without and with "Original speed of sound files" (Options, Advanced, "C# PORT"), if you know them from OXCE | Without: a little higher and faster than there. With: as there |
| [ ] | Rosigma: select a soldier, start a walk, click a weapon; then Ctrl and X | An answer now and then, one at a time; none after Ctrl and X |
| [ ] | A soldier of Rosigma who panics or goes berserk | The unit's sound with the message |
| [ ] | An interception, better one with an escort or two crafts | The shots, hits and the crash in time with the window; `GMINTER` while it lasts |
| [ ] | A base defense with facilities that fire | The rounds one after the other. That they play behind the windows that are open already is accepted until branch 7 brings the base defense's window (the maintainer, 2026-12-30) |
| [ ] | 40k's or Rosigma's globe: click a base and a craft, send a craft, wait for an alert | The sounds of each, once |
| [ ] | On the globe, press End and choose a track; then a fight or a battle | It repeats; it stays until music of another name is asked for |
| [ ] | Pull the headphones out or turn the device off while the game plays | The sound goes on with another device, or the game goes on without it |
| [ ] | macOS and Linux, once there is a build | The device opens; TFTD's music by the system's instruments, or by a font that the distribution has installed |

## S16 — The branch's audit (2026-12-31)

The whole branch, S1 to S15, was read in eight ranges against the reference, the plan's acceptance and its own documents: 2 High, 5 Medium and 20 Low, all closed. Each change of behaviour has a test, which was seen to fail with the change undone. What differs from the reference is in ADR 0057, under the slice that it belongs to.

- **High.** A WAV file whose sizes do not fit exactly was refused where the reference plays it: sounds and tracks have one reader now, which passes over a wrong size of the whole file and cuts a part of a frame (R2-1). A file was MIDI by its name: it is by its first bytes, so that a MIDI file with another name plays and one without instruments is no damaged file (R6-1).
- **Medium.** The values of GS and XG parameters changed the range of the bend (R6-2). In the documents: the speed of files whose rate SDL 1.2 cannot convert (R1-2; the maintainer decided for an option, S17), how WAV tracks differ (R2-2), AdLib's fixed rate against `audioSampleRate` (R5-1), and four that told the state before the branch (R8-1).
- **Low, in the code.** `soundDefs` outside the `resourceConfig` file no longer ask for their files (R1-1). A track without samples ends the one before it (R2-3). The samples of all channels count for the longest sound, and pages, tags and other bytes without sound have limits together, not only one by one, also for MP3, which the audit did not name (R2-4, R3-1, R3-2).
  The messages of a panic, of a soldier who falls and of one under alien control have the soldier's stat string (R4-1). A damaged track that the player chooses while a name is being opened does not silence that name (R7-1), and one that opens then ends the name before it. An index near the largest number is refused and does not end the load with an overflow (R7-2). Whatever a decoder throws, but for a lack of memory, makes the file one that cannot be played, once (R8-6). A pause that nobody asked for and a second way to the battle's set are gone (R8-4).
- **Low, in the tests, the documents and the build.** AdLib's track that repeats and ends in one step has a test (R5-2); more than two channels (R3-3); the note that a bend can still take too high (R6-3); which screens hold a base defense's sounds (R7-3); `selectBaseSound` since S14 (R7-4); the licence texts as branch 12's (R8-2); the engine's use of the audio sources in `architecture.md`, which `AGENTS.md` allows (R8-3); the native validation runs when the decoders change (R8-5); the acceptance in two halves (R8-7).
  The test of what the callback costs could fail on a busy machine (R7-5): S15 has a clock of the test's own there since it was amended.

## S17 — The reference's speed of files, and the port's own list of options (2026-12-31)

Asked for by the maintainer after S16. Reference: `SDL_BuildAudioCVT` of SDL 1.2 (`SDL_audiocvt.c`), `OptionsAdvancedState`, `OptionsAudioState`. What was built: ADR 0057, "As built in S17", and ADR 0046, "The port's own list".

- **Proven first:** the reference's `SDL.dll` halves and doubles only, as R1-2 of S16 read it, and every format of SDL_mixer goes through it. The capture is `sample-rate` (`tools/capture-sample-rate-reference.ps1`): what the function answers, and how many frames `Mix_LoadWAV_RW` makes of a sound.
  The tracks, those of WAV files among them, and the other formats were counted by a script only (`.agent-tmp/s17/probe.py`), each to its end, for the three outputs that ADR 0057 names.
- **The parts:** `OriginalSampleSpeed.RateOf`; `AudioPlaybackOptions.OriginalSpeed` and the parameter of `IAudioOutput.PlayStream`, by which the mixer chooses the rate when a voice starts; `PcmAudioSource.IsSynthesized`; `AudioService.OriginalSpeed`.
- **The list:** `UserOptionOwner.Port`, `OptionsListState.Port` with the button "C# PORT" on the advanced page only, `UserOptionInfo.PlayerOnly` for what no mod sets. All four options of the port are there: `portOthersPlayPress`, `portSoundFont`, `portAmbienceVolume`, `portOriginalSampleSpeed`. A search of the catalog and the pages found no other.
- **The audio page** is the reference's again: its snapshot is, byte for byte, the one from before the port's own controls came.
- **Changed by the move:** the ambience goes by clicks in steps of 5 and not by a slider, and the fonts one after the other and not from a list that opens. The list is there also in a game without a sound device, where the audio page is a message.

## Left to build on

From earlier branches, by the name of the entry in their own "Left to build on":

- **Every screen and test:** [branch 3](battle-map-status.md#left-to-build-on)'s "Host and stack", "Widgets and input", "Tests" and "Tests (S23)"
  (`ScreenHarness`, `BattleScreenMods`, `BattleTestSupport`).
- **To repeat when a battle screen is touched:** branch 4's "S21" (`--sdl-menu-smoke` with a UFO and a TFTD battle save).

From this branch:

- **S1:** `SoundLibrary` (`Load`, `TryGetLoaded`; any thread), `RuntimePresentationContent.BattleSoundSet(depth)` for the battle's set, `RuntimeSoundSets.Format` for the audio page, `RuntimePresentationContent.InterfaceSounds` and `RuntimeInterface.Sound`; `RuntimeItemPresentation.GeoSound(reference, resources)`
  resolves a rule's sound of `GEO.CAT` with the reference's limits, but `selectBaseSound` and `startDogfightSound` take the offsets of `BATTLE.CAT` (`PresentationLinkContext.BattleSounds`).
  Fixtures: `SoundLibraryTests` (made CATs), `SoundFileCodecTests.Wave`.
- **S2:** `Context.Audio` (`AudioService`; null without `ScreenApp.UseAudio`): `Play(set, index, angle, wanted)` for an effect, `wanted: IsOnStack` for a state's; `PlayResponse`,
  `StopSounds`. `ScreenState.CustomSound` is set in a constructor; a rule's -1 may be given as it is. Tests: `RecordingAudioDevice` with `AudioServiceTests.Settle`, `GameApplicationTests.InstallSounds`; one that calls SDL itself takes the collection `NativeSdl` and its `Require`, so that no window opens and nothing is heard.
- **S3:** `PcmAudioSource` with `SoundFileCodec.OpenStream` for a format's source (S11): `Read` gives fewer samples than there is room for only at the end, a damaged file throws `InvalidDataException` or `IOException`, and the source is closed by the decoder's thread, or by another one if the track was never started: the loop's (dropped, silent or without a voice) or the opening's (damaged in its first piece). `Dispose` may throw. `Rewind` is not called for a track shorter than a piece.
  `AudioService.PlayMusic(name, open, loop)`: `open` runs on another thread and answers null for no track. `IAudioPlayback.SetPaused` holds a voice. Tests: `MadeAudioSource`,
  `RecordingAudioDevice.Streams`, `WavePcmSourceTests.All`; `HeldLoads` and `decode:` of the service's constructor, so that the test opens and decodes itself; `WithinLimit` where it waits for a real thread.

- **S4, S4b, S5:** `SoundFileCodec.OpenStream` and `Decode` know all file formats of the lookup but MOD; a file of no known format is an `InvalidDataException` like a damaged one. Tests: `WavePcmSourceTests.Open` with `Opened` (a file, or an archive's entry), `FlacTestFile` for a made file of given samples (`Head`, `Frame`).
- **S6:** `Context.Audio?.PlayMusic(name)` for any caller, with a number for one exact track; nothing has to be asked before, as a name that plays already or has no track changes nothing. A new kind of source joins `RuntimeMusicTracks.Priority` as S10's and S11's did: `RuntimeMusicSource.CatEntry` for an entry of `GM.CAT`, `CountEntries` for its size, `MusicLibrary.Open` for the source and `AudioService.FormatOf` for its name.
  Tests: `MusicLibraryTests.Library(game)` over `SoundLibraryTests.Game` with made WAV files; an `AudioService` without a device logs the names, which is enough for a screen's test.
- **S7:** `BattleUiContext.Hear` is where every sound of the battle ends, and `IsShown` says whether it is still wanted; the choices of the client alone come from `BattleUiContext.Seedless`. A new fact for the ears goes into `BattleOverview` and `MakeBattlescape`. Tests: `BattleHeardTests` (the cue log of a service without a device, `ScriptedDraws` for the client's choices).
- **S9:** `PcmAudioSource.Scale` for a source that is louder than its samples (S11's synthesizer, if it needs it). Tests: `MadeAudioSource.Louder` and `OwnVolume`.
- **S10:** the fade of `func_fade` for AdLib comes with the videos (branch 11). Tests: `AdlibTestTrack` (made tracks and the CAT file around them).
- **S11, S11b:** Tests: `SoundFontTestFile`, `MidiTestFile` and `DlsTestFile` (`tests/Shared`); a test of the application has no system's instruments unless it names a file in `_systemInstruments`.
  GeneralUser GS lies in `artifacts/play-test` (ignored by git).
- **S12:** `RuntimeSoundsByGender.Of(lists, key, resources)` for lists by gender; `WalkUnit.FoundWay` tells a walk refused at its first step from one without a way. Tests: `Playing(changes:)` for rules of the client's content, `BattlescapePlayTests.Heard` for a cue log on a played battle.
- **S13:** `GeoscapeClient.Hear` is where an event becomes a sound, `PlayNow` plays one unless a battle covers the globe, and `AudioService.PlayOneOf(set, indices, wanted)` chooses one with the client's own numbers. Tests: `StrategicInterceptionTests.Listening` with `Fights` for the cue log of a geoscape.
- **S14:** an event that opens no window and must not stop the clock is an `IPassingCampaignEvent`; a window's sound goes into `GeoscapePopup.Sounds`, or `ScreenState.CustomSound` once the window is a state (branch 7). For branch 7: the button of the track window in `ExtendedGeoscapeLinksState`, and the number and `alertSound` of a UFO that was found without an alert, and the landing number of a landed one, when it is clicked (ADR 0057; both in the plan's hand-off table).
  Tests: `GeoscapeWindowSoundTests.Geoscape` for the cue log of the geoscape's windows; `GameApplicationTests.TheKeyOfTheMusicLetsThePlayerChooseATrackOfTheCampaignsGlobe` for the track window in the application.
- **S15:** a new rule with a sound needs nothing in `EverySoundAndMusicOfTheRulesIsThere` if "Sound" is in its name and its rule's set is the right one of `NamedSounds.OfTheGeoscape`. `PrivateCampaignHeardTests` plays a campaign over the mixer: a later branch that changes what is heard from the globe to the debriefing changes the names there, with the reference's place. `InstallationContentLoader` reads strictly by default;
  a test that draws or plays a mod's files takes `InputValidationMode.Compatibility`, as the game does (`WithFamily(mode:)`).
- **S16:** a new format's source is chosen by the first bytes in `SoundFileCodec`, and every loop over what gives no sound needs a limit of its sum, as an archive's entry may unpack to gigabytes. A sound's length is checked by `SoundFileCodec.CheckLength`. Tests: `JoinedStream` for such an entry without its memory.
- **S17:** a new option of the port goes into `UserOptionCatalog.PortOnly` with `UserOptionOwner.Port`, a category that `OptionsAdvancedState` lists and texts in `PortStrings`, and is in the list then; a number needs its range there. A new kind of source that is made as it plays says so by `PcmAudioSource.IsSynthesized`.

## Next

Nothing is left to build in this branch. The question of S16, at which speed files of other rates play, is decided: at their own, and at the reference's with an option (S17). What is left is the maintainer's:

- **Listening on a real device:** the open lines of [the list](#for-a-person-on-a-real-device). What they find is fixed before the branch is merged, or named here.
