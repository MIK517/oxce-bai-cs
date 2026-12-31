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

The AdLib synthesis (`src/Oxce.Formats/Audio/OplTables.cs`, `OplOperator.cs`, `OplChip.cs`) is a
port to C# of `fmopl.c`, a software implementation of an FM sound generator, copyright (C) 1999,
2000 Tatsuyuki Satoh, MultiArcadeMachineEmurator development, modified for X-COM by Volutar, in the
version that OpenXcom Extended has under the GNU Lesser General Public License, version 2.1 or
(at your option) any later version. The three files keep its notice and that license.
See `LICENSE-LGPL-2.1.txt` for its complete text.

The player of the AdLib tracks (`src/Oxce.Formats/Audio/AdlibPlayer.cs`) is a port to C# of
`adlplayer.cpp` of OpenXcom Extended, the X-COM Adlib Player by Volutar, copyright 2010-2016 the
OpenXcom Developers, under the GNU General Public License, version 3 or (at your option) any
later version. The file keeps its notice.

The managed YAML parsing layer uses YamlDotNet, copyright Antoine Aubry and
contributors, under the MIT License. YamlDotNet is used through its low-level event API;
OXCE-compatible data semantics are implemented by this project.

MP3 frames are decoded by NLayer, copyright Mark Heath, Andrew Ward and contributors, under
the MIT License:

> Copyright (c) 2018 Mark Heath, Andrew Ward & Contributors
>
> Permission is hereby granted, free of charge, to any person obtaining a copy
> of this software and associated documentation files (the "Software"), to deal
> in the Software without restriction, including without limitation the rights
> to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
> copies of the Software, and to permit persons to whom the Software is
> furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.

MIDI music is synthesized by MeltySynth, under the MIT License with this notice:

> MIT License
>
> C# Synth (http://csharpsynthproject.codeplex.com):
> Copyright (C) 2014 Alex Veltsistas
>
> TinySoundFont (https://github.com/schellingb/TinySoundFont):
> Copyright (C) 2017, 2018 Bernhard Schelling
> Based on SFZero, Copyright (C) 2012 Steve Folta (https://github.com/stevefolta/SFZero)
>
> MeltySynth:
> Copyright (C) 2021 Nobuaki Tanaka
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of
> this software and associated documentation files (the "Software"), to deal in
> the Software without restriction, including without limitation the rights to
> use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies
> of the Software, and to permit persons to whom the Software is furnished to do
> so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all
> copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
> IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
> FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
> AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
> LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
> OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
> SOFTWARE.

The optional desktop platform backend uses Simple DirectMedia Layer 3 (SDL3), copyright
Sam Lantinga and contributors, under the zlib License. SDL3 native binaries are not
stored in this repository.
