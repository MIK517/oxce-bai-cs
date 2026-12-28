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
| S1 the sound sets, headless | Next |
| S2 the service in the app, the interface's sounds | Open |
| S3 streamed voices, WAV | Open |
| S4 OGG Vorbis, MP3 | Open |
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
| S4 | 700 | S10 | 950 | S16 | by its findings |
| S5 | 650 | S11 | 950 | | |
| S6 | 1,000 | S12 | 1,200 | | |

Three have little room. If one grows, its last piece becomes the next part: in S1 the interfaces' `sound` and `getSoundByDepth` with its rule, in S2 the audio page's
samples and format with the reopening at a restart, in S12 the panic and berserk sounds.

**Order.** S1 and S2 make the original games' sounds and WAV sounds heard. S3 to S5 come before the music, since most mod sounds are OGG too. S6 needs S3; it
plays files, and S10 and S11 add their formats to its lookup. S7 needs S2 and S6. S8 to S11 need only S3 and S6; S12 and S13 only S2, S14 also S6 (the track
window). So S8 to S11 and S12 to S14 may change places. S15 needs all.

**The private corpus** (all of `fixtures/private/mods`, 4,276 files, 531 MB):

| Format | Files | Where |
|---|---|---|
| WAV | 2,303 | sounds; the largest 13.9 MB (Rosigma) |
| OGG | 1,947, all Vorbis; mono and stereo, 16 to 48 kHz | 105 in a `SOUND` folder (music), the rest sounds |
| MP3 | 22 | 20 Rosigma sounds, 1 in 40k's `SOUND`, 1 in Final Mod Pack |
| FLAC | 4 | Rosigma sounds |

Beside the mods: TFTD's 20 MIDI files, UFO's `ADLIB.CAT`, `AINTRO.CAT` and `GM.CAT`. No MOD file, no rule with `ambienceRandom`.

**Found in the code while planning**, for the slices named:

- `ResourceDescriptorResolver` resolves `extraSounds` with the mods' offsets, and the shared counts exist (`SharedSounds`); no code makes the original sound sets.
  An interface's `music` and `sound` are read and not resolved (`RuntimeInterface`) (S1).
- `ManagedAudioMixer` has the buses, but stops the oldest interface sound at a third, refuses a gain above 1 and mixes clips only (S2, S3).
  `SdlAudioPlaybackDevice` is opened by `--sdl-audio-smoke` alone (S2).
- The hooks wait: `ScreenContext.WindowPopupSound` and `ButtonPressSound`, `Window.Mute`, `ScreenApp.VolumesChanged`, `Volumes` and `BackgroundMute`,
  `GameApplication.Mute` (always false; `OptionsBaseState` opens `OptionsNoAudioState` by it), `OptionsAudioState.NoMusicFormat` and `NoSoundFormat` (S2, S6).
- `ResourceDescriptorResolver.MusicExtensions` takes the first file that exists and knows no catalog and no preferred format (S6).
- `BriefingState` has its `playMusic` parameter, which nobody passes (S6). `BattleState.Music`, `Ambience`, `AmbientVolume` and `AmbienceRandom` with its delays are kept and
  saved, but no query tells them (S7).
- `BattleUiContext.PlaySound` gets every cue of the battle and the inventory with its angle, and nobody sets it (S7).
- Not read from the rules at all: `disableUnderwaterSounds` and the six dogfight constants (S1; the audio page plays `ufoFire` in S2), `goodDebriefingMusic`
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
- Whether NVorbis (0.10.5 of 2022; its 1.0 is a release candidate), NLayer and MeltySynth pass their reviews (S4, S4, S11). One that does not is replaced by an
  owned decoder in the same slice (ADR 0052), which may then need a second part.
- The bounds of the sound cache and of the decoded-ahead buffer: S1 and S3 measure them on Rosigma.

## Left to build on

From earlier branches, by the name of the entry in their own "Left to build on":

- **Every screen and test:** [branch 3](battle-map-status.md#left-to-build-on)'s "Host and stack", "Widgets and input", "Tests" and "Tests (S23)"
  (`ScreenHarness`, `BattleScreenMods`, `BattleTestSupport`).
- **The battle heard (S7):** branch 3's "S5" (`RuntimeItemPresentation`), "S6" and "S22" (`BattleSoundHeard`), "S10" (`Map.SoundAngle`; Ctrl and X) and "S18b, S19"
  (`BattleUiContext.PlaySound` through `BattlescapeState.Play`).
- **The unit responses and panic (S12):** branch 3's "S6" (`BattleState.DrawSound`, `SoundAt`), "Events and queries"; `BattleEventFilterTests` for who is told.
- **The debriefing's music (S6), the track window (S14):** [branch 4](battle-screens-inventory-status.md#left-to-build-on)'s "S16", "S15"; "S20" for a new key of the battlescape.
- **To repeat when a battle screen is touched:** branch 4's "S21" (`--sdl-menu-smoke` with a UFO and a TFTD battle save).

From this branch: nothing yet.

## Next

**S1, the sound sets, headless** ([scope](phase-8-plan.md#branch-5--game-audio); about 1,180 lines). A content service that answers a sound by set and index with its PCM. Nothing is played yet.

- **Reference:** `Mod::loadVanillaResources` (`Mod.cpp:5620-5715`), `getSound`, `getSoundByDepth` (`:1083`), `SoundSet::loadCat` and `loadCatByIndex`, `ExtraSounds::loadSoundSet` and `loadSound`,
  `loadExtraResources` (`:6162-6176`), `SoundDefinition`.
- **In the port:** `CatSoundCodec`, `WavePcmCodec`, `ResourceDescriptorResolver`, `ResourceCache` (a cache bounded by bytes, to reuse), `SoundDefinitionRule`, `RuleIndexReference`, `RuntimeInterface.Sound`.
- **Traps:** `preferredSound` comes first, then the Windows files, then the DOS ones, and which one was found is told (S2's audio page shows it). With `soundDefs` (TFTD) the indices
  run on over the ranges. `BATTLE2.CAT` shares the count of `BATTLE.CAT`. An interface without `sound` has none, not index 0. The eight sound
  constants (`Mod.cpp:2701-2711`: button, popup, the six of the dogfight) have defaults (`:236-245`).
- **`disableUnderwaterSounds`** and the six dogfight constants are new rule fields: raise the compiled cache's format.
- **OGG, MP3 and FLAC** are diagnostics here, one for each sound, and S4 and S5 take them away. 1,839 sounds of 40k and Rosigma are OGG, so leave the decoder's choice open by the file's content.
- **Tests:** small CATs and WAVs made in the test; over the private UFO, TFTD, 40k and Rosigma content, every index of every set is there, and each sound decodes or has one of the
  expected diagnostics. Measure the bytes that Rosigma's sounds take decoded, and choose the cache's bound from that.
- **Decisions:** ADR 0057, "One service, named sounds" and "Sounds are decoded when first asked for". The service, the buses and the cue log are S2's.

After it, S2: the service in the app and the interface's sounds.
