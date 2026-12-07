# Cadence Sound System — contributor guide

A complete game sound subsystem for Unity 6 (6000.6.8f1), shipped as the embedded UPM package
`Packages/com.stefanwebb.cadence` (display name **Cadence Sound System**, namespace `StefanWebb.Cadence`).
This repo is the Unity project that hosts it, plus demos (`Assets/Cadence Demos`) and Mintlify docs (`docs/`).

## Layout

| Path | Assembly | Rules |
|---|---|---|
| `Runtime/Core/**` | `StefanWebb.Cadence.Core` | **No UnityEngine** (`noEngineReferences`). Pure C# DSP, MIDI, synths, music logic. Unit-tested with dotnet. |
| `Runtime/Unity/**` | `StefanWebb.Cadence` | MonoBehaviours, ScriptableObjects, audio hosting. |
| `Runtime/Events/**` | `StefanWebb.Cadence.Events` | Integration with Zero-Alloc Events (`com.stefanwebb.events`, namespace `StefanWebb.Events`). Compiled only when that package is installed (define `CADENCE_EVENTS`). The core package must work without it. |
| `Editor/**` | `StefanWebb.Cadence.Editor` | Importers, inspectors, windows. |
| `Packages/com.stefanwebb.cadence.munt/**` | `StefanWebb.Cadence.Munt` (+ `.Editor`) | Optional MT-32 add-on wrapping Munt's LGPL `libmt32emu` via P/Invoke (desktop only). The core must never depend on it. Never commit Munt source, native builds (`Plugins/**`) or ROMs; the package's `.gitignore` covers them. |
| `Tools/dotnet/CoreTests` | — | xUnit tests for Core. Put tests in a subfolder named after your area. |
| `Tools/dotnet/UnityCheck.*` | — | Fast compile checks of Runtime/Editor against Unity's DLLs (netstandard2.1, C# 9). |

Namespaces: `StefanWebb.Cadence` (Unity-facing types), `StefanWebb.Cadence.Midi`, `StefanWebb.Cadence.Synthesis`,
`StefanWebb.Cadence.Dsp`, `StefanWebb.Cadence.Synths.SoundFont|DX7|LA|OPL|Chip`, `StefanWebb.Cadence.Music`,
`StefanWebb.Cadence.Sfxr`, `StefanWebb.Cadence.Events` (event-bus integration), `StefanWebb.Cadence.Editor`.

## Contracts (read these first)

- `Runtime/Core/Midi/MidiMessage.cs` — `MidiMessage`, `MidiController`, `MidiNote`.
- `Runtime/Core/Synthesis/ISynthesizer.cs` — `IMidiReceiver`, `ISynthesizer` (Render **adds** stereo into spans).
- `Runtime/Core/Synthesis/SynthesizerBase.cs` + `MidiChannelState.cs` — derive synths from this. It handles
  sustain, RPNs, resets, master volume; you implement voices. `SineSynthesizer.cs` is the reference example.
- `Runtime/Core/Dsp/` — `Biquad`, `OnePole`, `DcBlocker`, `DspMath`, `Reverb` (Freeverb), `Chorus`, `WavFile`.
- `Runtime/Core/Midi/SysEx.cs` — splitting .syx data, Roland checksums.
- `Runtime/Unity/Synthesis/SynthesizerAsset.cs` — every synth gets a `SynthesizerAsset` subclass
  (`[CreateAssetMenu(menuName = "Cadence/Synthesizers/...")]`) so players can pick it in the Inspector.
- `Runtime/Unity/Midi/SysExAsset.cs` + `Editor/Midi/SysExImporter.cs` — `.syx` files import as `SysExAsset`.
  Do not register another ScriptedImporter for `.syx`; reference/parse a `SysExAsset` instead.

## Code rules

- **C# 9, .NET Standard 2.1.** No file-scoped namespaces, no `global using`, no record structs, no
  `required`, no raw string literals, no APIs missing from netstandard2.1 (e.g. `BitOperations`,
  `Math.Clamp` is fine, `MathF` is fine). The UnityCheck builds catch these.
- **Real-time audio code** (anything called from `Render`, `ProcessMidiMessage`, `OnAudioFilterRead`):
  no allocations, no LINQ, no locks, no exceptions in the hot path, no `Debug.Log`. Preallocate in
  `Initialize`. Use lock-free queues to talk between threads. Flush denormals in feedback paths.
- Audio runs on Unity's audio thread through `OnAudioFilterRead`; never touch Unity APIs there.
  Marshal events back to the main thread and dispatch them in `Update`.
- Every public type and member gets an XML doc comment. Files start with the copyright header
  `// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.`
- One MonoBehaviour / ScriptableObject per file, file named after the class.
- Menu paths: `Assets/Create/Cadence/...`, `Window/Cadence/...`, `Component` menu `Cadence/...`.
- Keep the package free of dependencies on uGUI, TextMesh Pro, Input System or URP (demos may use them).

## Legal / content rules

- **No copyrighted data.** Never include ROM dumps, factory patch banks (e.g. DX7 ROM1A cartridges,
  MT-32 ROM timbres), commercial SoundFonts/samples, or music from existing games. Write all patches,
  samples (generate them procedurally), and compositions yourself. Users may load their own files.
- Do not copy code from GPL/LGPL projects (Dexed, Munt, FluidSynth, Nuked-OPL, etc.). Implement from
  public specifications and your own knowledge of how the hardware works.
- Trademark names (Yamaha DX7, Roland MT-32, AdLib/OPL, General MIDI, iMUSE, Zelda) may be used only
  descriptively ("DX7-compatible", "MT-32-compatible SysEx", "in the style of iMUSE"). No logos or game assets.

## Verify before every commit

```bash
dotnet test  Tools/dotnet/CoreTests            # Core unit tests (writes WAVs to Tools/out/)
dotnet build Tools/dotnet/UnityCheck.Editor     # fast compile of Runtime + Editor against Unity DLLs
Tools/unity-compile.sh [projectPath]            # real Unity batch compile (serialised by a lock; ~30–90 s)
```

Run `Tools/unity-compile.sh <your worktree root>` at least before your final commit, so Unity
also generates `.meta` files for your new files; **commit the `.meta` files** for everything you add.
Never commit deletions or edits of `.meta` files you did not create. Never commit `Library/`, `Temp/`, `Logs/`.

You cannot listen to audio. Verify synthesis numerically: render WAVs in tests, check pitch
(`TestUtil.EstimatePitch`), RMS, peak < 1, no NaN/Inf, envelopes decaying, no clicks at note boundaries.

## Git

- Commit after every meaningful, working change (small commits, imperative subject lines, e.g.
  `Add SF2 preset zone parsing`). Each commit must build and pass the checks above.
- Only add/modify files in the areas your task owns. Shared files (`CLAUDE.md`, `package.json`,
  `Runtime/Core/Synthesis/*`, `Runtime/Core/Dsp/*`, `Runtime/Core/Midi/MidiMessage.cs`, asmdefs) belong to
  the orchestrator: if you need a change there, describe it in your final report instead.
- End commit messages with: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`

## Releases

Both packages share one version and one `vX.Y.Z` tag. Use the project skills `/patch` (bug fixes),
`/release` (minor: new features) or `/major-release` (breaking changes) in `.claude/skills/`. Pushing the
tag runs `.github/workflows/release.yml`, which checks the versions and publishes `RELEASE.md` as the
GitHub release notes.
