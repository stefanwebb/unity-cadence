# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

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
  Editor; MT-32-style LA synth with SysEx, LCD display and Timbre Editor; OPL2/OPL3-style FM with
  the *Sonority FM-AdLib GM* bank and SBI/IBK/OP2/WOPL import; chiptune PSG with macros.
- Adaptive music: `InteractiveMusicPlayer` (iMUSE-style), `LayeredMusicPlayer` (state layering),
  `StemMusicPlayer`, `StingerPlayer`, `MusicClock`, `MusicDirector`, Music Debugger window.
