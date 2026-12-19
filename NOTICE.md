# Attribution and licensing notice

OXCE .NET is an independent .NET port of OpenXcom Extended (OXCE), itself derived from
OpenXcom. The C++ reference implementation is used as the behavioral specification for
mod, save, asset, scripting, and gameplay compatibility.

This repository is distributed under the GNU General Public License, version 3 or (at
your option) any later version. See `LICENSE.txt` for the complete license text.

Copyright in newly written files belongs to their respective contributors. Copyright
and attribution notices from OpenXcom and OpenXcom Extended must be retained when code
or other copyrightable material is ported or adapted from those projects.

OpenXcom and OpenXcom Extended are separate community projects. This port does not
include or grant rights to UFO: Enemy Unknown, X-COM: Terror from the Deep, or any
other copyrighted game assets. Users must supply legally obtained game data.

The start screen's terminal font (`src/Oxce.Mods/Rulesets/Runtime/DosFont.bmp`) is the
image embedded in the GPL source of OpenXcom (`src/Engine/DosFont.h`), copyright the
OpenXcom Developers, unchanged. It is not one of the original games' assets.

The managed YAML parsing layer uses YamlDotNet, copyright Antoine Aubry and
contributors, under the MIT License. YamlDotNet is used through its low-level event API;
OXCE-compatible data semantics are implemented by this project.

The optional desktop platform backend uses Simple DirectMedia Layer 3 (SDL3), copyright
Sam Lantinga and contributors, under the zlib License. SDL3 native binaries are not
stored in this repository.
