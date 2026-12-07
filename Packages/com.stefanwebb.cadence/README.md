# Cadence Sound System (`com.stefanwebb.cadence`)

A complete game sound subsystem for Unity 6: event-driven sound effects, a sample-accurate MIDI
player, five software synthesizers, and adaptive music in the style of iMUSE and classic console
sequencers. Every synth ships with original sounds, so everything works with zero audio assets.

## Features

- **Sound effects**: `SoundEvent` assets (random, no-repeat, sequential and shuffle containers;
  pitch/volume randomization; cooldowns; instance limits; priorities; 2D/3D), a pooled
  `SoundManager` with priority-based voice stealing, a `SoundBus` hierarchy with ducking and
  saved volumes, emitters, ambient zones, footsteps by surface, raycast occlusion, an sfxr-style
  procedural generator (**Window > Cadence > SFX Generator**), and a live **Voice Monitor**.
- **Event bus integration** with [Zero-Alloc Events](https://github.com/stefanwebb/unity-events):
  request events (`PlaySoundRequest`, `PlayMidiRequest`, `SetMusicStateRequest`, ...), typed
  zero-allocation `SoundOnEvent<TEvent>` components, designer-driven `SoundEventTrigger` /
  `EventSoundMap` / `MusicEventMap` (pick any `IEvent` from a dropdown, with field filters), and
  notifications for MIDI markers, beats, bars and music state changes. This assembly compiles
  only when the events package is installed.
- **MIDI**: Standard MIDI File reader/writer, a sample-accurate sequencer (loop points, controller
  chase, scheduled jumps, song queueing, per-channel fades/mute/solo), multi-synth channel
  routing, the `MidiPlayer` and `SynthesizerSource` components (3D-positionable, routable to
  buses and mixer groups), a fluent `MidiBuilder` for composing in code, and a `.mid` importer
  with offline preview.
- **Synthesizers** (each a `SynthesizerAsset` you can assign to any player):
  - **SoundFont 2 / DLS sampler** with a procedurally generated General MIDI bank,
    *Cadence GM* (128 programs, 8 drum kits), plus wave soundbanks built from your AudioClips.
  - **DX7-compatible 6-operator FM**: 32 algorithms, loads DX7 `.syx` banks, two original
    32-voice banks, and a **DX7 Patch Editor** window.
  - **LA-like synthesizer**: an original Linear Arithmetic style synth with partials and
    structures, custom timbre uploads, LCD display messages, partial limits, four reverb modes,
    and an **LA Timbre Editor** window. It accepts MT-32-format SysEx (same address map), but
    its sounds are original (no ROM data), so it is not sound-accurate to the hardware.
  - **OPL2/OPL3-style (AdLib) FM**: all eight waveforms, 2- and 4-operator voices, an original
    GM bank, and SBI/IBK/OP2/WOPL bank import.
  - **Chiptune PSG**: pulse, triangle, noise and wavetable channels with tracker-style macros.
- **Adaptive music**:
  - iMUSE-style interactive MIDI (decision points, hooks, transitions, composed bridges, part
    control) via `InteractiveMusicPlayer`.
  - Zelda-64-style layered MIDI (states, overlays, parameters, curves) via `LayeredMusicPlayer`.
  - AudioClip stem music scheduled on the DSP clock via `StemMusicPlayer`.
  - Stingers, a `MusicClock` for beat-synced gameplay, a `MusicDirector` front door, and a
    **Music Debugger** window.

## Requirements

Unity 6000.0 or newer. Optional: `com.stefanwebb.events` for the event-bus integration. WebGL is
not supported for synthesized audio, because WebGL does not support `OnAudioFilterRead`.

## Installing

Add to `Packages/manifest.json`:

```json
"com.stefanwebb.events": "https://github.com/stefanwebb/unity-events.git#v1.0.2",
"com.stefanwebb.cadence": "https://github.com/stefanwebb/sound-subsystem.git?path=/Packages/com.stefanwebb.cadence"
```

## Quick start

```csharp
using StefanWebb.Cadence;
using UnityEngine;

public class Example : MonoBehaviour
{
    [SerializeField] SoundEvent jump;      // Assets > Create > Cadence > Sound Event
    [SerializeField] MidiFileAsset song;   // any imported .mid file

    void Start()
    {
        // With no synthesizer asset assigned, MidiPlayer uses the built-in Cadence GM SoundFont.
        var player = gameObject.AddComponent<MidiPlayer>();
        player.Play(song);
    }

    void OnJump() => jump.Play(transform.position);
}
```

See the full documentation in the repository's `docs/` folder (a Mintlify site) for guides,
cookbook recipes and the API reference.

## License

MIT; see [LICENSE.md](LICENSE.md). All patches, samples and compositions are original. Product
names such as DX7, MT-32, AdLib, General MIDI and iMUSE are used only to describe compatibility
or style.
