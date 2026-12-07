# Changelog

All notable changes to this package are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the package uses
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed
- Renamed the product from Sonority to Cadence: the package ID is now `com.stefanwebb.cadence.munt`
  (depending on `com.stefanwebb.cadence`), the namespaces and assemblies are now
  `StefanWebb.Cadence.Munt` and `StefanWebb.Cadence.Munt.Editor`, and the menu is now
  **Create > Cadence > Synthesizers > MT-32 (Munt)**. Asset GUIDs are kept; behaviour is unchanged.

## [0.1.0] - 2026-12-06

### Added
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
