# Third-party notices: Sonority MT-32 (Munt) Add-on

The C# code in this package (everything under `Runtime/`, `Editor/` and `Native~/`) is original work by
Stefan Webb, released under the MIT License (see `LICENSE.md`). It contains **no code from Munt** and
**no ROM data**. It talks to two things you supply yourself:

1. **libmt32emu**, the emulation library from the Munt project.
2. **MT-32 / CM-32L ROM images**.

> This page explains how the pieces fit together and what is commonly understood to be required.
> It is **not legal advice**. If you're shipping a commercial product, check with a lawyer.

## libmt32emu (Munt)

- Project: <https://github.com/munt/munt>
- Copyright (C) 2003, 2004, 2005, 2006, 2008, 2009 Dean Beeler, Jerome Fisher
- Copyright (C) 2011-2026 Dean Beeler, Jerome Fisher, Sergey V. Mikayev
- License: **GNU Lesser General Public License, version 2.1 or (at your option) any later version**
  (LGPL-2.1-or-later). The full text is in `mt32emu/COPYING.LESSER.txt` in the Munt source tree, and at
  <https://www.gnu.org/licenses/old-licenses/lgpl-2.1.html>.

### Not included

This package does **not** include libmt32emu's source code or any compiled binary of it. The scripts
`Native~/build-libmt32emu.sh` (macOS, Linux) and `Native~/build-libmt32emu.ps1` (Windows) download Munt
at a pinned release tag into a temporary folder, build the shared library, and copy it into `Plugins/`.
The package's `.gitignore` stops those binaries from being committed by accident.

The add-on loads the library dynamically (`[DllImport("mt32emu")]`) through its public C interface.
It is a separate, replaceable component, which is how the LGPL expects a library to be used by a
program under a different license.

### If you ship a game that includes libmt32emu

The LGPL lets you ship libmt32emu with a closed-source or differently licensed game. These are the
usual obligations:

1. **Ship it as a separate dynamic library.** `mt32emu.dll`, `libmt32emu.dylib` or `libmt32emu.so`,
   exactly as the build scripts produce it. Don't link it statically into your executable. That is
   why this add-on supports desktop platforms only: iOS, WebGL and consoles link native code
   statically.
2. **Let users replace it.** A player must be able to swap in their own build of libmt32emu, for
   example a modified version, and have your game use it. Don't encrypt, sign-lock or embed the
   library in a way that blocks this, and don't forbid it in your EULA.
3. **Include the license text and copyright notice.** Ship a copy of the LGPL (COPYING.LESSER.txt)
   and Munt's copyright notice (above) with your game, and mention in your credits or documentation
   that the game uses libmt32emu under the LGPL.
4. **Provide the source.** Include libmt32emu's complete corresponding source code with the game, or
   a written offer to provide it. Pointing at the exact upstream release tag you built (by default
   `libmt32emu_2_8_6`) together with your build script is a common way to do this. If you modify
   libmt32emu, your modifications must be released under the LGPL too.
5. **Allow reverse engineering for debugging those modifications.** LGPL-2.1 section 6 requires that
   your license terms permit modification of the work for the customer's own use and reverse
   engineering for debugging such modifications.

## MT-32 / CM-32L ROM images

The control and PCM ROMs of Roland's MT-32, CM-32L, LAPC-I and related units are **Roland
Corporation's copyrighted data**. They are not included in this package and never will be. To use
the add-on you need ROM images dumped from hardware you own.

**Don't ship ROM images with your game** unless you have a license from the rights holder. A typical
design is to let players point the game at their own ROM files, for example through a settings
screen that writes the paths into a `MuntSynthesizerAsset`, and to fall back to Sonority's built-in
LA-like synthesizer, which uses no ROM data, when no ROMs are available.

## Trademarks

Roland, MT-32, CM-32L and LAPC-I are trademarks of Roland Corporation. They are used here only to
describe compatibility. This add-on is not affiliated with or endorsed by Roland or the Munt project.
