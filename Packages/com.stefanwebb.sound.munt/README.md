# Sonority MT-32 (Munt) Add-on (`com.stefanwebb.sound.munt`)

An optional add-on for the [Sonority Sound System](../com.stefanwebb.sound/README.md) that plays MIDI
through **Munt's libmt32emu**, the ROM-based, hardware-accurate emulator of the MT-32 family (MT-32,
CM-32L, LAPC-I). Use it when you have ROM dumps and want the real sound. Sonority's built-in
**LA-like** synthesizer needs no ROMs and works everywhere, so it is the default; this add-on is the
"real MT-32" option.

- `MuntSynthesizerAsset` (**Create > Sonority > Synthesizers > MT-32 (Munt)**), which you can assign
  to any `MidiPlayer` or `SynthesizerSource`.
- `MuntSynthesizer`: an `ISynthesizer` that forwards raw MIDI and SysEx to the emulator, renders on
  the audio thread without allocating, and exposes the emulated LCD, part activity and partial
  count.
- An Inspector that shows whether the native library loads, identifies each ROM file, and has a
  **Test: open synth** button.

## Requirements

| | |
|---|---|
| Platforms | Unity Editor and standalone players on Windows (x86_64), macOS (Apple silicon and Intel) and Linux (x86_64). iOS, Android, WebGL and consoles aren't supported. |
| Native library | libmt32emu 2.5 or later, built with the scripts in `Native~/` (default tag `libmt32emu_2_8_6`). **Not included.** |
| ROMs | An MT-32 or CM-32L control ROM and PCM ROM, dumped from hardware you own. **Not included.** |

## Quick start

1. **Build libmt32emu.** You need git, CMake 3.5+ and a C++ compiler. From the package folder, run:
   ```bash
   Native~/build-libmt32emu.sh              # macOS (host architecture) or Linux x86_64
   Native~/build-libmt32emu.sh --universal  # macOS arm64 + x86_64
   ```
   ```powershell
   powershell -ExecutionPolicy Bypass -File Native~\build-libmt32emu.ps1   # Windows x86_64 (Visual Studio C++ tools)
   ```
   The library is copied into `Plugins/macOS/`, `Plugins/Linux/x86_64/` or `Plugins/Windows/x86_64/`.
   If the Editor already tried and failed to load it, restart the Editor.
2. **Supply ROMs.** Put your ROM files somewhere on disk and enter the paths in the asset. Paths can
   be absolute, or relative to `Assets/StreamingAssets`.
3. **Create the asset** with **Create > Sonority > Synthesizers > MT-32 (Munt)**. Check that the
   Inspector shows the library version and identifies both ROMs, then click **Test: open synth**.
4. **Assign it** to a `MidiPlayer` or `SynthesizerSource` and press Play.

If the library or a ROM is missing, the synth logs one warning, renders silence, and reports why in
`MuntSynthesizer.Status` and `LastError`. It never throws.

## Licensing

The C# wrapper is MIT-licensed (`LICENSE.md`). libmt32emu is **LGPL-2.1-or-later** and MT-32 ROMs are
**Roland's copyrighted data**. Before you ship a game with this add-on, read
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md): ship the library as a separate, replaceable DLL
with the LGPL text, Munt's copyright notice and its source (or an offer of it), and don't ship ROMs.

Full documentation: `docs/synthesizers/munt.mdx`.
