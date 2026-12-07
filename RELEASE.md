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
  Editor; LA-like synth (original sounds, MT-32-format SysEx, not ROM-accurate) with LCD display
  and Timbre Editor; OPL2/OPL3-style FM with the *Cadence FM-AdLib GM* bank and SBI/IBK/OP2/WOPL
  import; chiptune PSG with macros.
- Adaptive music: `InteractiveMusicPlayer` (iMUSE-style), `LayeredMusicPlayer` (state layering),
  `StemMusicPlayer`, `StingerPlayer`, `MusicClock`, `MusicDirector`, Music Debugger window.
- Optional separate package `com.stefanwebb.cadence.munt`: hardware-accurate MT-32 playback through
  Munt's libmt32emu (LGPL, built locally) with your own ROMs. See its CHANGELOG.

### MT-32 (Munt) add-on

- `MuntSynthesizer`: an `ISynthesizer` backed by Munt's libmt32emu (2.5+) through its C interface.
  Forwards raw MIDI and SysEx (queued by default, with immediate delivery available), renders
  interleaved float output into Cadence's stereo buffers without allocating, applies
  `MasterVolume`, and exposes a thread-safe LCD text, MIDI MESSAGE LED, part activity and active
  partial count. Missing libraries or ROMs give a `Status`/`LastError` and silence, never an
  exception.
- `MuntSynthesizerAsset` (**Create > Cadence > Synthesizers > MT-32 (Munt)**) with ROM paths
  (absolute or relative to StreamingAssets), analogue output mode, renderer type, partial count,
  resampler quality, reverb switch and gains, and startup SysEx re-sent after every reset.
- `MuntLibrary`: safe library probing, version, ROM identification and test open.
- Custom Inspector with library and ROM status, a test-open button, build help, licensing notes and
  live status in Play mode.
- `Native~/build-libmt32emu.sh` and `.ps1`: build only the shared libmt32emu at the pinned tag
  `libmt32emu_2_8_6` and copy it into `Plugins/`.
- `THIRD-PARTY-NOTICES.md` covering the LGPL obligations for shipping libmt32emu, and the ROM
  copyright.
