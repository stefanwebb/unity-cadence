# Sonority demos

Eight playable scenes that show off the Sonority Sound System. Open
`Scenes/Sonority Demo Hub.unity` and press **Play**. Every scene explains itself on screen, and
**Esc** always takes you back to the hub. **Tab** hides the side panels so you can see the 3D view.

You can also open any scene on its own and press Play. A configured SoundManager, the buses and an
EventSystem are created automatically by `DemoShell`.

| # | Scene | What it shows |
|---|---|---|
| — | **Sonority Demo Hub** | Title screen with a card for each demo. An ambient MIDI loop ("Nebula Drift") plays behind a spectrum-reactive 3D ring; switch its synth live from the footer. |
| 1 | **Sound Effects Playground** | SoundEvents: random containers, pitch variation, instance limits, cooldowns, priorities and voice stealing. Also orbiting 3D drones with doppler, an occluded MIDI radio behind a wall, ambient zones, footsteps per surface, physics collision sounds, a bus mixer with dialogue ducking, a voice-pool monitor and a live sfxr generator. |
| 2 | **Event Bus Integration** | An auto-playing mini game raises Zero-Alloc Events. Sounds are bound in three ways: typed `SoundOnEvent<T>` components, a designer `SoundEventTrigger` with field filters (damage ≥ 50 plays a heavy hit), and `PlaySoundRequest`/`StopSoundRequest`. A shared `EventSoundMap` handles MIDI markers. A `MidiPlayerEventBridge` puts beats, bars and markers on the bus, and these drive the floor lights and gameplay. The screen shows a live event log and the bus's own debug table. |
| 3 | **MIDI Jukebox** | Original songs composed in C# with `MidiBuilder`, plus the adaptive-music pieces. Play them on SoundFont, DX7, LA-like, OPL3, OPL2, Chip or Sine and switch synths live. Includes transport, seek bar, loop points, tempo, transpose, a 16-channel mixer (mute, solo, volume, instrument names, activity lights) and a piano roll. With the LA-like synth, the song title appears on its LCD. |
| 4 | **Synth Playground** | Play every engine from the mouse or the computer keyboard, with scope and spectrum. **DX7:** 64 Sonority FM patches, algorithm diagram, operator envelopes, live parameter tweaks. **LA-like:** big LCD, SysEx display messages, the example setup `.syx` with custom timbres and sound effects, 32-partial meter. **OPL:** bank browser, OPL2/OPL3 and authentic/clean modes, operator ADSR. **Chip:** instrument macros, authentic/clean modes, hardware voice limits, output filters. **SoundFont:** 128 GM programs and 8 drum kits. **Sine:** the reference synth. |
| 5 | **Adaptive Overworld** | A `LayeredMusicPlayer` in the style of a 64-bit era adventure. Running raises the speed parameter, which brings in the riding layer. Nearby enemies raise the danger parameter. Touching an enemy raises `EnemyEngaged`, and a `MusicEventMap` turns that into the Battle state plus a stinger. Victory plays a fanfare. Night (N) adds an additive overlay state. Lamps pulse on the `MusicClock` beat. |
| 6 | **Harbour Town** | An `InteractiveMusicPlayer` in the style of iMUSE. Walk between four locations. Each move queues a cue that waits for the next decision point in the MIDI, then plays a composed bridge. The HUD and timeline show exactly where it will land. The guard and the bard arm hooks, and fog (F), lift (L) and the lighthouse beam (E) set more. You can switch to the LA-like synth, whose LCD shows the location names. |
| 7 | **Stems & Stingers** | `StemMusicPlayer` with AudioClip stems. Mix the layers with states and parameters, switch segments on the next beat, bar or decision point (scheduled on the DSP clock), and fire quantized stingers on a live timeline. |

## Controls (common)

* **Esc**: back to the hub
* **Tab**: hide or show the side panels
* **Mouse**: every panel button and slider; click 3D props in the SFX playground
* **WASD / Shift / Space**: move, run and jump in the 3D scenes

Each scene's footer lists its own keys.

## How the scenes are made

The scenes are generated. Don't edit them by hand: change the code and run
**Tools > Sonority > Rebuild Demo Scenes**. In batch mode, use
`-executeMethod Sonority.Demos.Editor.DemoSceneBuilder.BuildAllBatch`. The builder:

* creates the shared assets in `Generated/`: buses (Master, Music, SFX, UI, Ambience, Voice, where Voice
  ducks Music and Ambience), the SoundManager prefab, sfxr clips, procedurally synthesized ambience WAVs,
  sound events, synth assets, songs, materials, the post-processing profile and UI panel settings;
* builds each scene from code (`Editor/DemoScene*.cs`) and adds them to the Build Settings with the hub first.

Most of the logic lives in runtime MonoBehaviours under `Scripts/`. The UI is built with UI Toolkit in code
and styled by `UI/SonorityDemo.uss`. Custom visuals (scope, spectrum, piano roll, LCD, algorithm diagram,
timelines) are `VisualElement`s that draw with batched meshes.

`Tests/DemoSmokeTests.cs` is a play-mode test. It loads every scene, drives it through a short
auto-pilot, fails on any logged error, and saves screenshots to `Logs/DemoScreenshots/`. To run it:

```
Unity -batchmode -projectPath . -runTests -testPlatform PlayMode -testFilter Sonority.Demos.Tests
```

Leave out `-nographics` if you want the screenshots.

The music assets in `Music/` (compositions, state profiles, stems, stingers and prefabs) come from the
adaptive-music module and are used as-is.

All music, patches and samples in these demos are original.
