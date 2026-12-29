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
| S4b OGG Vorbis, an owned decoder | Next |
| S5 FLAC | Open |
| S6 the music's lookup and its callers outside the battle | Open |
| S7 the battle heard: cues, music, ambience | Open |
| S8 AdLib, the chip's state | Open |
| S9 AdLib, the chip's output and the source | Open |
| S10 AdLib, the player | Open |
| S11 MIDI and the sound font | Open |
| S12 the unit responses, panic and berserk | Open |
| S13 the geoscape's fights heard | Open |
| S14 the geoscape's windows heard, `SelectMusicTrackState` | Open |
| S15 acceptance | Open |
| S16 branch audit | Open |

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
  saved, but no query tells them (S7).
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

- Which sound font, if any, the port may ship: the maintainer's choice, after a look at its licence. Until then MIDI needs the player's own, and the original TFTD has no music without it.
- Whether MeltySynth passes its review (S11). NLayer passed for its decoder of frames, NVorbis did not (S4).

## S1 — The sound sets (2026-12-28)

Reference: `Mod::loadVanillaResources` (`Mod.cpp:5620-5715`, `:5774-5792`), `getSound`, `getSoundByDepth`, `loadSoundOffset`, `loadConstants` (`:2701-2711`), `SoundSet.cpp`, `SoundDefinition.cpp`, `ExtraSounds.cpp`, `CatFile.cpp`,
`RuleInterface::load`. Nothing is played yet.

- **The sets** (`RuntimeSoundSets`, by `RuntimePresentationContent.LoadSoundSets(options)`): each sound's source by set and index, without decoding. `preferredSound` first, then the Windows files, then the DOS ones, for each of the
  two sets on its own; the last one found is `Format`. With `soundDefs` the indices run on, an entry that the file lacks included. The mods' `extraSounds` go over them, from the resolver's descriptors.
- **The samples** (`SoundLibrary`, in `Oxce.Resources`): `Load` and `LoadByDepth` answer `Ready`, `Silent` (an entry too short to be a sound, as the reference has it), `Missing` or `NotDecodable`; the last two are one diagnostic for
  each sound (`OXCE-MOD-0043`, `-0044`). The decoder is chosen by the content (`SoundFileCodec`). `ByteBoundedCache` is `ResourceRuntime`'s cache taken out, now used by both.
- **The rules:** `RuntimePresentationContent.InterfaceSounds` (button, popups, the six of the dogfight) and `RuntimeInterface.Sound` are in their mod's range, -1 for none; `disableUnderwaterSounds` decides `BattleSet`. An index
  that names a mod not loaded, is below -1 or is past the mod's size refuses the content, as `Mod::loadOffsetNode` does; the battle's sounds go without the last two checks
  ([ADR 0039](decisions/0039-battle-save-intentional-differences.md), "The sound index's mod size limit"). Only the value that is left after all rules is checked, where the reference checks each as it reads it: a wrong one that a later rule replaces stops
  the reference's load and not the port's. The compiled cache is at `CompilerRevision` 90.
- **A set without sounds:** one diagnostic when neither of its files is there or the one found has no sounds; a `soundDefs` rule without `file`, or whose file
  lies in the mod's root and not in `SOUND`, is one too and shares no sounds. One whose file lies in neither refuses the content in both input modes (`OXCE-MOD-0023`, a declared resource that is missing), where the reference logs it and goes on. A `soundDefs` rule of more than
  65,536 sounds, the limit of a CAT file here, stops the load; the reference has no limit.
- **Left out:** AIFF and VOC files, which SDL_mixer can read too, are "of no known sound format". The corpus has none.
- **Fixed on the way:** the shared count of a `soundDefs` set took a range that ends before it starts for a negative number, and a second rule's ranges were put before the first one's single sounds.
  The ranges came back from the compiled cache as zeros, since `System.Text.Json` writes a tuple without its values: they are records now, and a test refuses tuples in the types that the cache writes.
- **The shared counts do not follow `preferredSound`:** they are part of the compiled content and always come from the Windows file if it is there. In the reference they come from the file that is loaded. The two editions have equally many
  sounds (14 and 55), so it makes no difference for the original games (ADR 0057, "The shared sounds").

**Measured** (`PrivateSoundSetCorpusTests`, every index of every set, the same after a load that compiles the rules and after one from the compiled cache):

| Content | Sounds | Decoded | OGG, a diagnostic until S4b | Bytes decoded |
|---|---|---|---|---|
| UFO, Windows and DOS files | 126 | 126; 124 and 2 silent | | 2.8 MiB |
| TFTD | 152 | 152 | | 2.1 MiB |
| 40k | 1,399 | 408 | 991 | 49 MiB |
| 40k with Rosigma | 3,436 | 1,781 | 1,655 | 219 MiB |

The largest decoded sound has 5.4 MiB, the average of Rosigma's 128 KiB. The cache's bound is 128 MiB (`SoundLibraryOptions`). No rule of the corpus names an MP3 or FLAC sound: Rosigma's files of these formats lie unused.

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
- **Left out:** `audioBitDepth` (the output has always 16 bits; 8 turns AdLib off, S10); the current music format (S6). `LoopAmbience`, `PlayAmbience`, `PlayResponse` and `AmbientVolume` have no caller yet (S7, S12), and no state sets `CustomSound` (S14).
- **Not shown by the smoke runs:** how it sounds, and a device that is really lost. Nobody has listened to a real device yet (S15).

## S3 — Streamed voices, WAV (2026-12-28)

Reference: `Music::play`, `stop`, `pause`, `resume`, `isPlaying` (`Music.cpp`), the music line of `StartState::init`. `isPlaying` asks `Mix_Playing(-1)`, which counts the sound channels and not the music, and nobody calls it; `IsMusicPlaying` tells of the music, and is false while the first track is still being opened. How a track is streamed is the port's own (ADR 0057, "Music is streamed"). Nothing in the game asks for a track yet (S6).

- **The source** (`PcmAudioSource`, in `Oxce.Formats.Audio`): the rate, the channels, `Read`, `Rewind`. `SoundFileCodec.OpenStream` chooses it by the content. `WavePcmSource` reads what `WavePcmCodec` does, ADPCM too, in pieces of 16 KiB;
  a file that cannot seek (an archive's entry) is opened again at each loop, and a cut in it shows only when it is reached.
- **The buffer** (`StreamedAudio`): one thread for each track ("Music decoder") decodes ahead and closes the source (one that is stopped before its thread began is closed by whoever stops it), the mixer reads; they share two counters and no lock. The callback signals nothing, so the thread looks for room every eighth of the buffer. A track is repeated without a gap, also one of a few frames, which is kept in memory when it is shorter than a piece.
- **The voice:** `IAudioOutput.PlayStream`, with a clip's rate conversion; `IAudioPlayback.SetPaused`. Where the decoder is late there is silence, the track stays where it is, and each such buffer of the device is counted once (`AudioService.EmptyMusicBuffers`).
- **The service** (`AudioService.Music.cs`): `PlayMusic(name, open, loop)`, `StopMusic`, `PauseMusic`, `ResumeMusic`, `IsMusicPlaying`; the cues `Track` and `LoopedTrack`. The track is opened beside the loop with its first piece decoded; until then the old one plays on, and it stays if the new one cannot be opened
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

- **The reviews** are in [ADR 0057](decisions/0057-game-audio-playback.md), "The packages reviewed in S4". NVorbis 0.10.5 is **not added**: a cut codebook in a header holds its thread for ever, and the header's sizes are allocated unchecked. OGG stays "no decoder for the sound format OggVorbis", and
  the plan has S4b for an owned one. NLayer 3.1.1 is added for its decoder of frames alone; `ProjectDependencyTests` holds the port to the reviewed types.
- **MP3** (`Mp3Source`, `Mp3FrameHeader`, in `Oxce.Formats.Audio`): the frames, the tags (ID3v2, ID3v1, APE, Lyrics3) and the encoder's notes are read by the port, in a window of 16 KiB; layers I and II come with it. `SoundFileCodec.OpenStream` has it for tracks, `Decode` for whole sounds through `ReadAll`, which bounds the frames of any source.
- **Limits:** 16 MiB for a tag, 64 KiB without a frame of the track, be it other bytes or frames of another rate or number of channels, 64 frames in a row that cannot be decoded, each silent for its time; the rate and the channels are bounded by the format itself. What a damaged file does is in ADR 0057, "As built in S4".
- **`SoundFileCodec.Identify`** now also knows MPEG version 2.5, which one file of the corpus has.
- **S3's review:** its finding F1 is closed: ADR 0057 tells rightly what is lost with a damage and when a track counts as one that cannot be opened.
- **The corpus** (`EveryMp3FileOfTheModsDecodesWholeAndInPieces`): all 22 files, 1,785,024 sample frames, as many as their headers tell when they are counted without the port; `BRIEFGENERIC` of 40k is the only one that a rule names. None has an encoder's notes, so the part of the loop without a gap is tested by made files only.
- **Tests** use frames made by hand (`Mp3TestFile`). Each branch was undone once to see its test fail. Four were not: the lock around NLayer's decoder and the condition for moving the window, which change nothing that a test can see without chance or a clock; that a lack of memory is no damaged frame; and the end of a file inside a tag that cannot be sought over, whose loss would be a test that does not end (its case is among the cut files).
- **Measured:** in Release on those 22 files, a piece of 4,096 frames takes 0.31 ms (median of 449), the slowest 11.7 ms with the first use of the decoder in it, against the 1.75 s that S3's buffer bridges.

## Left to build on

From earlier branches, by the name of the entry in their own "Left to build on":

- **Every screen and test:** [branch 3](battle-map-status.md#left-to-build-on)'s "Host and stack", "Widgets and input", "Tests" and "Tests (S23)"
  (`ScreenHarness`, `BattleScreenMods`, `BattleTestSupport`).
- **The battle heard (S7):** branch 3's "S5" (`RuntimeItemPresentation`), "S6" and "S22" (`BattleSoundHeard`), "S10" (`Map.SoundAngle`; Ctrl and X) and "S18b, S19"
  (`BattleUiContext.PlaySound` through `BattlescapeState.Play`).
- **The unit responses and panic (S12):** branch 3's "S6" (`BattleState.DrawSound`, `SoundAt`), "Events and queries"; `BattleEventFilterTests` for who is told.
- **The debriefing's music (S6), the track window (S14):** [branch 4](battle-screens-inventory-status.md#left-to-build-on)'s "S16", "S15"; "S20" for a new key of the battlescape.
- **To repeat when a battle screen is touched:** branch 4's "S21" (`--sdl-menu-smoke` with a UFO and a TFTD battle save).

From this branch:

- **S1:** `SoundLibrary` (`Load`, `LoadByDepth`, `TryGetLoaded`; any thread), `RuntimeSoundSets.Format` for the audio page, `RuntimePresentationContent.InterfaceSounds` and `RuntimeInterface.Sound`; `RuntimeItemPresentation.GeoSound(reference, resources)`
  resolves a rule's sound of `GEO.CAT` with the reference's limits (S13, S14), but `startDogfightSound` (S13) and `selectBaseSound` (S14) take the offsets of `BATTLE.CAT` and so `RuntimeItemPresentation.Sound(reference, resources)`. S4b takes OGG out of `PrivateSoundSetCorpusTests`' numbers and measures the cache's bound again with the OGG sounds.
  Fixtures: `SoundLibraryTests` (made CATs), `SoundFileCodecTests.Wave`.
- **S2:** `Context.Audio` (`AudioService`; null without `ScreenApp.UseAudio`): `Play(set, index, angle, wanted)` for an effect, `wanted: IsOnStack` for a state's; `PlayAmbience`, `LoopAmbience`, `StopAmbience`, `AmbientVolume` (S7; null again after the battle), `PlayResponse`
  (S12), `StopSounds`. `ScreenState.CustomSound` is set in a constructor (S14); a rule's -1 may be given as it is. Tests: `RecordingAudioDevice` with `AudioServiceTests.Settle`, `GameApplicationTests.InstallSounds`; one that calls SDL itself takes the collection `NativeSdl` and its `Require`, so that no window opens and nothing is heard.
- **S3:** `PcmAudioSource` with `SoundFileCodec.OpenStream` for a format's source (S4b, S5, S9, S11): `Read` gives fewer samples than there is room for only at the end, a damaged file throws `InvalidDataException` or `IOException`, and the source is closed by the decoder's thread, or by another one if the track was never started: the loop's (dropped, silent or without a voice) or the opening's (damaged in its first piece). `Dispose` may throw. `Rewind` is not called for a track shorter than a piece.
  `AudioService.PlayMusic(name, open, loop)` (S6, S14): `open` runs on another thread, is where the lookup goes, and answers null for no track; `loop: false` for `GMSTORY`, `GMWIN` and `GMLOSE`. `IAudioPlayback.SetPaused` holds a voice, as AdLib has to be at volume 0 (S9). Tests: `MadeAudioSource`,
  `RecordingAudioDevice.Streams`, `WavePcmSourceTests.All`; `HeldLoads` and `decode:` of the service's constructor, so that the test opens and decodes itself; `WithinLimit` where it waits for a real thread.

- **S4:** `ReadAll` in `SoundFileCodec` makes a whole sound of any `PcmAudioSource`, so S4b and S5 write one decoder each and add a line to `Decode` and to `OpenStream`. Tests: `WavePcmSourceTests.Open` with `Opened` (a file, or an archive's entry), `Mp3TestFile` as the pattern of made files.

## Next

**S4b, OGG Vorbis by an owned decoder** ([scope](phase-8-plan.md#branch-5--game-audio); about 1,200 lines, so floor 0 may come after it).

- **Why owned:** NVorbis did not pass (ADR 0057, "The packages reviewed in S4"). Most of the mods' sounds are OGG: 991 of 40k, 1,655 with Rosigma, and 26 of 40k's 27 tracks.
- **To do:** a `PcmAudioSource` (`VorbisSource`) in `Oxce.Formats.Audio`, one line each in `SoundFileCodec.OpenStream` and `Decode` ("S4" and "S3" above). From the Vorbis I specification of Xiph.org, not from NVorbis' code. Loops without a gap; a file that cannot seek is opened again.
- **Traps:** what NVorbis fell over: a packet that ends early has to end every loop over it, and each size of a header is bounded before it is allocated. A page with a wrong checksum is passed over. A file of several streams may change its rate or channels, which the contract forbids. The last page's position cuts the last block.
- **To measure:** `PrivateSoundSetCorpusTests` with the OGG sounds decoded: its numbers change, and with them perhaps the bound of the sound cache (128 MiB now). It also compares each file in pieces with the whole one. A piece's decoding time against S3's buffer.

After it, S5: the owned FLAC decoder.
