# Cadence Sound System

A complete game sound subsystem for Unity 6: event-driven sound effects, a sample-accurate MIDI
player, SoundFont, DX7-style FM, LA-like, OPL (AdLib) and chiptune synthesizers, and
adaptive music in the style of iMUSE and classic console sequencers. It integrates with
[Zero-Alloc Events](https://github.com/stefanwebb/unity-events) as the event bus.

![Demo hub](docs/images/demos/cadence-demo-hub.jpg)

## What's here

| Path | What it is |
|---|---|
| [`Packages/com.stefanwebb.cadence`](Packages/com.stefanwebb.cadence) | The UPM package ([README](Packages/com.stefanwebb.cadence/README.md), [CHANGELOG](Packages/com.stefanwebb.cadence/CHANGELOG.md)) |
| [`Packages/com.stefanwebb.cadence.munt`](Packages/com.stefanwebb.cadence.munt) | Optional add-on: hardware-accurate MT-32 via Munt's libmt32emu (LGPL, built by you) and your own ROMs |
| `Assets/Cadence Demos` | Eight demo scenes. Open `Scenes/Cadence Demo Hub.unity` and press Play |
| [`docs/`](docs) | Mintlify documentation site: guides, concept explainers, cookbook, API reference |
| `Tools/` | dotnet unit tests for the engine-free core, fast compile checks, and a Unity batch-compile script |

## Demos

| Scene | Shows |
|---|---|
| Cadence Demo Hub | Every demo as a card; a reactive visualizer over music you can switch between synths |
| Sound Effects Playground | Sound events, voice stealing, 3D and occlusion, ambient zones, footsteps, a bus mixer with ducking, a live sfxr generator |
| Event Bus Integration | Sounds bound to Zero-Alloc Events three ways, and MIDI beats/markers coming back over the bus |
| MIDI Jukebox | Original songs on seven synths, a 16-channel mixer, a piano roll |
| Synth Playground | A playable keyboard for DX7 (algorithms, envelopes), LA-like (LCD, SysEx), OPL, Chip and SoundFont |
| Adaptive Overworld | Zelda-64-style layered music: running, danger, battle with stingers, day/night, beat-pulsing lights |
| Harbour Town | iMUSE-style interactive MIDI: transitions on decision points, composed bridges, hooks |
| Stems & Stingers | AudioClip stems on the DSP clock, segment switching, quantized stingers |

## Working on it

Unity 6000.6.8f1. See [`CLAUDE.md`](CLAUDE.md) for the layout, code rules and verification:

```bash
dotnet test  Tools/dotnet/CoreTests          # core unit tests
dotnet build Tools/dotnet/UnityCheck.Editor   # fast compile check against Unity's DLLs
Tools/unity-compile.sh                        # real Unity batch compile
cd docs && npx mint@latest dev                # docs preview at http://localhost:3000
```

## License

MIT. All patches, samples and compositions are original; product names are used only to
describe compatibility or style.
