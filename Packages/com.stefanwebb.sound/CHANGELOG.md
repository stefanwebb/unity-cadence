# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed
- Renamed the built-in "MT-32" synthesizer to the **LA-like synth**. It is an original Linear
  Arithmetic style synth (original PCM waves and presets, no ROM data), MT-32-compatible at the
  MIDI/SysEx level but not sound-accurate. Namespace `StefanWebb.Sound.Synths.MT32` is now
  `StefanWebb.Sound.Synths.LA`; `MT32*` types are now `LA*` (`LASynthesizer`,
  `LASynthesizerAsset`, `LATimbre`, `LASysEx`, `LADisplay`, `LADisplayReadout`, ...). Menus:
  `Assets/Create/Sonority/Synthesizers/LA-like`, `Window/Sonority/LA Timbre Editor`, component
  `Sonority/LA Display Readout`. Shipped files: `SoundBanks/LA/LA-like Synth.asset`,
  `LA Example Setup.syx`, `LA Display Hello.syx`, `LA All Parameters Reset.syx`. Behaviour,
  sound and MT-32-format SysEx support (Roland model ID 0x16) are unchanged; asset GUIDs are kept.

## [0.1.0] - 2026-12-06

### Added
- Engine-free core (`StefanWebb.Sound.Core`): `ISynthesizer`/`SynthesizerBase` contract, MIDI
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
- Synthesizers: SoundFont 2/DLS sampler with the procedural *Sonority GM* bank and
  `WaveSoundBankAsset`; DX7-compatible FM with the *Sonority FM 1* and *FM 2* banks and Patch
  Editor; LA-like synth with SysEx, LCD display and Timbre Editor; OPL2/OPL3-style FM with
  the *Sonority FM-AdLib GM* bank and SBI/IBK/OP2/WOPL import; chiptune PSG with macros.
- Adaptive music: `InteractiveMusicPlayer` (iMUSE-style), `LayeredMusicPlayer` (state layering),
  `StemMusicPlayer`, `StingerPlayer`, `MusicClock`, `MusicDirector`, Music Debugger window.
