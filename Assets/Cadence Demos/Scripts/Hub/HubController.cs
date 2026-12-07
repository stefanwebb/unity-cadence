// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// The title screen: hero, one card per demo (click to load), and an ambient MIDI loop whose
    /// synthesizer can be switched live from the footer.
    /// </summary>
    public sealed class HubController : MonoBehaviour
    {
        [SerializeField] private DemoShell shell;
        [SerializeField] private MidiPlayer music;
        [SerializeField] private string[] musicSynths = { "SoundFont", "DX7", "OPL3", "Chip", "LA-like" };

        private Label _nowPlaying;
        private Label _position;
        private readonly System.Collections.Generic.List<Button> _synthButtons = new System.Collections.Generic.List<Button>();

        private void Start()
        {
            shell.EnsureBuilt();
            shell.Header.style.display = DisplayStyle.None;
            shell.Left.style.display = DisplayStyle.None;
            shell.Right.style.display = DisplayStyle.None;

            var scroll = DemoUI.Scroll();
            shell.Center.Add(scroll);
            shell.Center.pickingMode = PickingMode.Position;

            var hero = DemoUI.Box("hub-hero");
            hero.Add(DemoUI.Text("CADENCE", "hub-logo"));
            hero.Add(DemoUI.Text("SOUND SYSTEM  ·  INTERACTIVE DEMOS", "hub-tagline"));
            hero.Add(DemoUI.Text("A complete game sound subsystem for Unity 6: pooled sound events and buses, procedural sfxr effects, " +
                                 "a sample-accurate MIDI engine and five synthesizers from the SoundFont sampler to DX7 FM, LA-like, OPL and chip PSG. " +
                                 "Pick a demo below; every scene explains itself and Esc always brings you back here.", "hub-intro"));
            scroll.Add(hero);

            var grid = DemoUI.Box("hub-grid");
            for (var i = 0; i < DemoCatalog.All.Length; i++) grid.Add(Card(i, DemoCatalog.All[i]));
            scroll.Add(grid);

            var f = shell.Footer;
            _nowPlaying = DemoUI.Text("", "sd-small");
            f.Add(DemoUI.Text("NOW PLAYING  ", "sd-brand"));
            f.Add(_nowPlaying);
            _position = DemoUI.Text("", "sd-small", "sd-muted");
            _position.style.marginLeft = 10;
            f.Add(_position);
            f.Add(DemoUI.Spacer());
            f.Add(DemoUI.Text("Play it on  ", "sd-small", "sd-muted"));
            var assets = shell.Assets;
            foreach (var label in musicSynths)
            {
                var idx = assets.FindSynth(label);
                if (idx < 0) continue;
                var synth = assets.synths[idx];
                Button b = null;
                b = DemoUI.Button(label, () => SetSynth(synth), "sd-btn--small");
                b.tooltip = synth.description;
                b.userData = synth;
                _synthButtons.Add(b);
                f.Add(b);
            }
            f.Add(DemoUI.Key("M", "Mute music"));
            RefreshSynthButtons();
        }

        private VisualElement Card(int index, DemoInfo info)
        {
            var available = DemoCatalog.IsAvailable(info);
            var card = DemoUI.Box("hub-card");
            if (!available) card.AddToClassList("hub-card--locked");
            card.Add(DemoUI.NoPick(DemoUI.Box("hub-card__accent")));
            card.Add(DemoUI.NoPick(DemoUI.Text("DEMO " + (index + 1).ToString("00"), "hub-card__number")));
            card.Add(DemoUI.NoPick(DemoUI.Text(info.Title, "hub-card__title")));
            card.Add(DemoUI.NoPick(DemoUI.Text(available ? info.Description : info.Description + "\n\n" + info.LockedNote + ".", "hub-card__desc")));
            var tags = DemoUI.NoPick(DemoUI.Box("hub-card__tags"));
            foreach (var t in info.Tags) tags.Add(DemoUI.NoPick(DemoUI.Text(t, "hub-tag")));
            card.Add(tags);
            card.RegisterCallback<PointerEnterEvent>(_ => { if (available) DemoShell.PlayHover(); });
            card.RegisterCallback<ClickEvent>(_ =>
            {
                if (!available)
                {
                    shell.Toast(info.LockedNote ?? "Not in the build yet", DemoUI.VioletLight);
                    return;
                }
                DemoShell.PlayConfirm();
                DemoShell.LoadScene(info.Scene);
            });
            return card;
        }

        private void SetSynth(DemoSynth synth)
        {
            if (music == null || synth == null) return;
            music.Synthesizer = synth.gmAsset;
            RefreshSynthButtons();
            shell.Toast("Same notes, new synth: " + synth.label, synth.accent);
        }

        private void RefreshSynthButtons()
        {
            foreach (var b in _synthButtons)
                DemoUI.SetSelected(b, music != null && b.userData is DemoSynth s && s.gmAsset == music.Synthesizer);
        }

        private void Update()
        {
            if (music != null && _nowPlaying != null)
            {
                var song = music.Song != null ? music.Song.name : "-";
                _nowPlaying.text = song + "   (" + (music.Synthesizer != null ? music.Synthesizer.name : "Sine") + ")";
                _position.text = music.IsPlaying ? "bar " + (music.MusicalPosition.Bar + 1) + " / " + music.BarCount : "";
            }
            var kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && shell.Assets.music != null)
            {
                var bus = shell.Assets.music;
                bus.Mute = !bus.Mute;
                shell.Toast(bus.Mute ? "Music bus muted" : "Music bus unmuted");
            }
        }
    }
}
