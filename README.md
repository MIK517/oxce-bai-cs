# OXCE .NET

This repository is the compatibility-focused .NET 10 port of OpenXcom Extended (OXCE).
The C++ reference engine is maintained as a separate checkout. A sibling directory
named `oxce-bai` (`../oxce-bai`) is the conventional local layout, but tools and tests
must not require a machine-specific absolute path.

The goal is to run existing OXCE mods and scripts, read and write compatible save
files, consume the same original X-COM assets, and reproduce the same game rules.
It is not a goal to reproduce the C++ engine's random sequence, pixel output, or UI
layout exactly.

The repository is an active compatibility implementation. Phases 0–7 of the
[implementation plan](docs/implementation-plan.md) are closed: original assets, mods and typed rules, the
script language, the strategic campaign and the battlescape run headlessly and in an indexed SDL client, and
campaign and battle saves load in both engines. Phase 8 (feature breadth and user experience) is next. Read these
documents before adding a subsystem:

- [Agent onboarding](AGENTS.md)
- [Documentation index](docs/README.md) (every plan, status record, audit and decision record)
- [Compatibility contract](docs/compatibility-contract.md)
- [Architecture](docs/architecture.md)
- [Implementation plan](docs/implementation-plan.md)
- [Testing strategy](docs/testing-strategy.md)
- [Latest project audit, 2026-12-13](docs/project-audit-2026-12-13.md)
- Code map: every type by project and folder; not committed, `python3 tools/generate-code-map.py` writes `docs/code-map.md`

## Initial commands

Install a .NET 10 SDK, then run:

```bash
dotnet build Oxce.slnx
python tools/verify-local.py --routine
```

`verify-local.py` without `--routine` also runs the private corpus and the reference battle oracle (about
half an hour; see [running the suites](docs/testing-strategy.md#running-the-suites)). A plain `dotnet test`
runs every test in Debug, which takes over an hour.

Tests use xUnit v3 on Microsoft Testing Platform. Compatibility artifacts are managed
with `tools/Oxce.FixtureTool`; see [the fixture guide](fixtures/README.md).

The optional SDL3 indexed-window and input-loop smoke test requires an
[SDL 3.4.10](https://github.com/libsdl-org/SDL/releases/tag/release-3.4.10) native runtime
beside the published application or on the library search path. On Windows, the staging
helper downloads and checksum-verifies the official x64 VC runtime:

```powershell
dotnet publish src\Oxce.App\Oxce.App.csproj --configuration Release --output artifacts\sdl-publish
.\tools\stage-sdl3-windows.ps1 -DestinationDirectory artifacts\sdl-publish -WorkDirectory artifacts\sdl-work
dotnet artifacts\sdl-publish\Oxce.App.dll --sdl-smoke
```

For local runs on Windows, building `Oxce.App` copies a pinned SDL3.dll that is already staged
under `artifacts/` (`artifacts/sdl3-3.4.10/SDL3-3.4.10/lib/x64` or the helper's
`artifacts/sdl-work/expanded/SDL3-3.4.10/lib/x64`) beside the build output after verifying its
checksum, so `dotnet run --project src/Oxce.App` finds it. Use `-p:OxceSdl3Library=<path>` to copy
another file or `-p:OxceSdl3Disable=true` to copy nothing; `dotnet publish` output is unchanged.

The existing interactive helper can instead use an already available SDL directory:

```powershell
.\tools\run-sdl-smoke.ps1 -SdlDirectory <path-to-SDL3-x64-directory>
```

The smoke window presents through the real frame loop and may be closed early with
Escape, the window close control, or the platform quit shortcut. SDL remains isolated
behind `Oxce.Platform.Sdl`; headless tests and content tooling do not require it.

The same helper can validate managed-mixer playback through an SDL3 audio stream. It
plays a quiet 440 Hz tone for a second, on every voice of the mixer and as a streamed track,
and fails when one of them or the device's callback does not do its work, or when the callback
allocates; use `-DummyAudio` for a silent device:

```powershell
.\tools\run-sdl-smoke.ps1 -Audio -DummyAudio `
    -SdlDirectory <path-to-SDL3-x64-directory>
```

## The game

Without a command the app starts the game itself and opens its main menu; its buttons say which screens are still missing
([status](docs/menus-saves-options-status.md)). `-data` names the folder with `standard` and `common` (and the original
games' `UFO` and `TFTD`), `-master` the game at the first start:

```powershell
dotnet run --project src\Oxce.App --configuration Release -- -data artifacts\private-install -master xcom1
```

`-help` lists the other options. `--sdl-menu-smoke` before them runs the same start unattended, opens the
options' pages, changes the display and brings it back, opens a new campaign from the main menu, loads the first save of the list when there is one, and
ends on the geoscape. It saves options, so it needs a user folder of its own (`-user <folder>`). A failed start shows its reason on the screen and in `openxcom.log` in the user folder.

### MIDI music

Terror from the Deep has only MIDI music, and UFO has it besides its AdLib music. The game ships no instruments for it:

- By default it plays with the system's own: those of Windows or macOS, or a sound font (SF2) that a Linux distribution has installed. This has been tried on Windows only so far.
- We recommend [GeneralUser GS](https://github.com/mrbumpy409/GeneralUser-GS), which is free. Get it from its project's page, put its `.sf2` file into the
  folder `SoundFonts` of the user folder (make the folder if there is none), and choose it in the main menu under Options, Advanced, "C# PORT": click "Instruments for MIDI music" until it shows the file's name.
  Other SF2 fonts are chosen the same way, but not every one works: a font of more than 256 MiB, or with more than 64 regions for one note, is refused, and one that depends on its modulators sounds different from what its author meant.
- Without either, or when the file cannot be read, there is no MIDI music, and `openxcom.log` says so once.

### Sound files that OXCE plays too slow or too fast

OXCE plays sound and music files of some sample rates at a wrong speed: those of 48,000 Hz, which some mods have, a little lower and slower. This game plays them as they were made. If you want them as you know them from
OXCE, turn on "Original speed of sound files" under Options, Advanced, "C# PORT".

## Campaign view

The campaign runs through the indexed SDL client (geoscape, bases, logistics, interception and the
battlescape) on a self-contained installation:

```powershell
dotnet run --project src\Oxce.App --configuration Release -- `
    --campaign-sdl artifacts\private-install xcom1 - artifacts\campaign-foundation\campaign.sav
```

Replace `xcom1` and `-` with a master and add-on ID for a modded campaign. The last argument is the save
path (`-` runs without saving); append `--load` to load that save at the start. Put `--user-folder=<path>`
before `--campaign-sdl` to choose the user folder that holds `options.cfg`
([ADR 0046](docs/decisions/0046-user-options.md)); each launch starts `openxcom.log` anew there. Malformed mod input is rejected by default; put
`--input-mode=compatibility` before `--campaign-sdl` to accept it the way OXCE does
([ADR 0026](docs/decisions/0026-input-validation-modes.md)). Warnings, for example about legacy-encoded
(non-UTF-8) mod files, are printed to stderr. The screens' controls and current boundaries are in the
[strategic world UI](docs/strategic-world-ui-status.md), [logistics](docs/strategic-logistics-status.md) and
[battle session and UI](docs/battle-session-ui-status.md) records.

## Resource browser

The Phase 2 resource browser layers game data and optional overlays through the same
virtual-file catalog used by the content pipeline. It composes representative geoscape
and battlescape resources without requiring SDL:

```bash
dotnet run --project tools/Oxce.ResourceBrowser -- --root data/UFO --output artifacts/ufo-preview.ppm
dotnet run --project tools/Oxce.ResourceBrowser -- --root data/TFTD --output artifacts/tftd-preview.ppm
```

Pass additional `--root` arguments in ascending priority order to inspect overrides.
Add `--show` to present the preview through SDL3; `--scale` and `--duration` control the
temporary preview window. Original assets and private mods remain ignored and must not
be committed.

## Licensing

This project is free software licensed under the
[GNU General Public License, version 3 or later](LICENSE.txt). It is an independent
.NET port derived from the behavior and design of OpenXcom Extended and OpenXcom.
See [NOTICE.md](NOTICE.md) for attribution. Original X-COM game data is not included.
