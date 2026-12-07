# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed
- Renamed the product from Sonority to Cadence: package IDs, namespaces, assemblies, menus, define
  and built-in bank names (`com.stefanwebb.sound` is now `com.stefanwebb.cadence`, `StefanWebb.Sound.*`
  is now `StefanWebb.Cadence.*`, `SONORITY_EVENTS` is now `CADENCE_EVENTS`, menus moved to `Cadence/...`,
  and the built-in banks are now Cadence GM, Cadence FM 1/2, Cadence FM-AdLib GM and Cadence Chip).
  Asset GUIDs are kept; behaviour and sound are unchanged.
- Renamed the built-in "MT-32" synthesizer to the **LA-like synth**. It is an original Linear
  Arithmetic style synth (original PCM waves and presets, no ROM data), MT-32-compatible at the
  MIDI/SysEx level but not sound-accurate. Namespace `StefanWebb.Cadence.Synths.MT32` is now
  `StefanWebb.Cadence.Synths.LA`; `MT32*` types are now `LA*` (`LASynthesizer`,
  `LASynthesizerAsset`, `LATimbre`, `LASysEx`, `LADisplay`, `LADisplayReadout`, ...). Menus:
  `Assets/Create/Cadence/Synthesizers/LA-like`, `Window/Cadence/LA Timbre Editor`, component
  `Cadence/LA Display Readout`. Shipped files: `SoundBanks/LA/LA-like Synth.asset`,
  `LA Example Setup.syx`, `LA Display Hello.syx`, `LA All Parameters Reset.syx`. Behaviour,
  sound and MT-32-format SysEx support (Roland model ID 0x16) are unchanged; asset GUIDs are kept.

## [0.1.0] - 2026-12-06

### Added
- Engine-free core (`StefanWebb.Cadence.Core`): `ISynthesizer`/`SynthesizerBase` contract, MIDI
  types, DSP primitives (biquad, reverb, chorus), WAV I/O and SysEx helpers.
- Sound effects: `SoundEvent`, `SoundManager` voice pool, `SoundHandle`, `SoundBus` hierarchy with
  ducking and saved volumes, `SoundEmitter`, `AmbientZone`, `FootstepPlayer` + `SurfaceSoundMap`,
  `AudioOcclusion`, `SfxrClipAsset`, SFX Generator and Voice Monitor windows.
- Zero-Alloc Events integration: sound, MIDI and music request/notification events,
  `SoundOnEvent<T>`, `SoundEventTrigger`, `EventSoundMap`, `MidiPlayerEventBridge`,
  `MusicEventBridge`, `MusicEventMap`.
- MIDI: SMF reader/writer, `TempoMap`, `MidiBuilder`, `MidiSequencer`, `MidiPlaybackEngine`,
  `MidiRouter`, `MidiOfflineRenderer`, `SpscQueue<T>`, `MidiFileAsset` importer, `MidiPlayer`,
  `SynthesizerSource`.
- Synthesizers: SoundFont 2/DLS sampler with the procedural *Cadence GM* bank and
  `WaveSoundBankAsset`; DX7-compatible FM with the *Cadence FM 1* and *FM 2* banks and Patch
  Editor; LA-like synth with SysEx, LCD display and Timbre Editor; OPL2/OPL3-style FM with
  the *Cadence FM-AdLib GM* bank and SBI/IBK/OP2/WOPL import; chiptune PSG with macros.
- Adaptive music: `InteractiveMusicPlayer` (iMUSE-style), `LayeredMusicPlayer` (state layering),
  `StemMusicPlayer`, `StingerPlayer`, `MusicClock`, `MusicDirector`, Music Debugger window.
