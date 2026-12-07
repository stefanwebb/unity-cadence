// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence;
using StefanWebb.Cadence.Midi;
using StefanWebb.Cadence.Synths.LA;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Cadence.Demos
{
    /// <summary>
    /// The MIDI Jukebox: song list, live synth switching, transport with seek / tempo / transpose / loop,
    /// a 16-channel mixer driven by the activity snapshot, a piano roll, scope and spectrum, and an LA-like
    /// LCD that shows the song title via SysEx like an old adventure game.
    /// </summary>
    public sealed class JukeboxController : DemoAutoPilot
    {
        [SerializeField] private DemoShell shell;
        [SerializeField] private MidiPlayer player;

        private sealed class Strip
        {
            public VisualElement Root;
            public Label Name;
            public VisualElement Led;
            public Button Mute, Solo;
            public Slider Volume;
        }

        private DemoAssets _assets;
        private int _song = -1;
        private int _synth = -1;
        private readonly List<VisualElement> _songItems = new List<VisualElement>();
        private readonly List<Button> _synthButtons = new List<Button>();
        private readonly Strip[] _strips = new Strip[16];
        private readonly int[] _initialPrograms = new int[16];
        private readonly MidiActivitySnapshot _snap = new MidiActivitySnapshot();
        private PianoRollView _roll;
        private SeekBar _seek;
        private Label _time, _pos, _title, _style, _synthInfo, _voices, _loopInfo;
        private Button _playButton, _loopButton;
        private Slider _tempo, _transpose, _zoom;
        private VisualElement _lcdPanel;
        private LcdView _lcd;
        private double _displayTick;
        private int _channelMask;

        private void Start()
        {
            _assets = shell.Assets;
            shell.EnsureBuilt();
            BuildUi();
            var first = _assets.songs.FindIndex(s => s.title == "Velvet Circuit");
            SelectSong(first >= 0 ? first : 0, true);
        }

        // ---- UI ---------------------------------------------------------------------------------

        private void BuildUi()
        {
            shell.Right.style.width = 330;
            // Songs
            var songs = DemoUI.Panel("songs", "Original pieces composed in C# with MidiBuilder. Each was written with one synth in mind (★), but all are General MIDI.");
            for (var i = 0; i < _assets.songs.Count; i++)
            {
                var s = _assets.songs[i];
                var idx = i;
                var item = DemoUI.Box("sd-item");
                item.style.flexDirection = FlexDirection.Column;
                item.style.alignItems = Align.Stretch;
                item.style.paddingTop = item.style.paddingBottom = 6;
                var top = DemoUI.Row();
                top.Add(DemoUI.NoPick(DemoUI.Text((i + 1).ToString("00"), "sd-item__index")));
                top.Add(DemoUI.NoPick(DemoUI.Text(s.title, "sd-item__name")));
                var rec = s.recommendedSynth >= 0 && s.recommendedSynth < _assets.synths.Count ? _assets.synths[s.recommendedSynth].label : "";
                var badge = DemoUI.NoPick(DemoUI.Text("★ " + rec, "hub-tag"));
                top.Add(badge);
                item.Add(top);
                var st = DemoUI.NoPick(DemoUI.Text(s.style, "sd-tiny", "sd-muted"));
                st.style.marginLeft = 30;
                item.Add(st);
                item.RegisterCallback<ClickEvent>(_ => { DemoShell.PlayClick(); SelectSong(idx, true); });
                item.RegisterCallback<PointerEnterEvent>(_ => DemoShell.PlayHover());
                _songItems.Add(item);
                songs.Add(item);
            }
            shell.Left.Add(songs);

            // Synths
            var synths = DemoUI.Panel("synthesizer", "Switch live: the MidiPlayer rebuilds its synth and keeps playing from the same position.");
            var wrap = DemoUI.Box("sd-wrap");
            for (var i = 0; i < _assets.synths.Count; i++)
            {
                var idx = i;
                var b = DemoUI.Button(_assets.synths[i].label, () => SelectSynth(idx));
                b.tooltip = _assets.synths[i].description;
                _synthButtons.Add(b);
                wrap.Add(b);
            }
            synths.Add(wrap);
            _synthInfo = DemoUI.Text("", "sd-small", "sd-muted", "sd-text");
            _synthInfo.style.marginTop = 6;
            synths.Add(_synthInfo);
            var rb = DemoUI.Button("Play on its own synth (★)", () =>
            {
                var s = _assets.songs[_song];
                if (s.recommendedSynth >= 0) SelectSynth(s.recommendedSynth);
            }, "sd-btn--small");
            rb.style.marginTop = 6;
            synths.Add(rb);
            shell.Left.Add(synths);

            // Centre: header, transport, roll, mixer.
            var center = shell.Center;
            center.style.paddingLeft = 12;
            center.style.paddingRight = 12;
            var now = DemoUI.Panel(null);
            var titleRow = DemoUI.Row();
            var tcol = DemoUI.Box("sd-grow");
            _title = DemoUI.Text("", "sd-huge");
            _style = DemoUI.Text("", "sd-small", "sd-amber");
            tcol.Add(_title);
            tcol.Add(_style);
            titleRow.Add(tcol);
            var posCol = DemoUI.Box();
            posCol.style.alignItems = Align.FlexEnd;
            _time = DemoUI.Text("0:00 / 0:00", "sd-big");
            _pos = DemoUI.Text("bar 1 · beat 1", "sd-small", "sd-violet");
            posCol.Add(_time);
            posCol.Add(_pos);
            titleRow.Add(posCol);
            now.Add(titleRow);

            var transport = DemoUI.Row();
            transport.style.marginTop = 8;
            _playButton = DemoUI.Button("❚❚ Pause", TogglePlay, "sd-btn--amber");
            _playButton.style.width = 96;
            transport.Add(_playButton);
            transport.Add(DemoUI.Button("■ Stop", () => player.Stop()));
            _loopButton = DemoUI.Button("Loop", () => { player.Loop = !player.Loop; });
            transport.Add(_loopButton);
            _seek = new SeekBar();
            _seek.style.marginLeft = 10;
            _seek.Seek += v => { player.SeekTicks((long)(v * player.LengthTicks)); _displayTick = v * player.LengthTicks; };
            transport.Add(_seek);
            now.Add(transport);
            _loopInfo = DemoUI.Text("", "sd-tiny", "sd-muted");
            _loopInfo.style.marginLeft = 4;
            now.Add(_loopInfo);

            var knobs = DemoUI.Row();
            knobs.style.marginTop = 4;
            var k1 = DemoUI.Box("sd-grow");
            _tempo = DemoUI.SliderRow(k1, "Tempo", 0.5f, 2f, 1f, v => player.TempoScale = v, v => v.ToString("0.00") + "x");
            var k2 = DemoUI.Box("sd-grow");
            k2.style.marginLeft = 16;
            _transpose = DemoUI.SliderRow(k2, "Transpose", -12f, 12f, 0f, v =>
            {
                var st = Mathf.RoundToInt(v);
                player.Transpose = st;
            }, v => (Mathf.RoundToInt(v) > 0 ? "+" : "") + Mathf.RoundToInt(v) + " st");
            var k3 = DemoUI.Box("sd-grow");
            k3.style.marginLeft = 16;
            _zoom = DemoUI.SliderRow(k3, "Zoom", 4f, 32f, 12f, v => _roll.BeatsVisible = v, v => v.ToString("0") + " beats");
            knobs.Add(k1);
            knobs.Add(k2);
            knobs.Add(k3);
            now.Add(knobs);
            center.Add(now);

            var rollPanel = DemoUI.Panel(null);
            rollPanel.style.flexGrow = 1;
            rollPanel.style.paddingTop = rollPanel.style.paddingBottom = 6;
            _roll = new PianoRollView { Activity = _snap, BeatsVisible = 12f };
            rollPanel.Add(_roll);
            center.Add(rollPanel);

            var mixer = DemoUI.Panel("16-channel mixer", null);
            var strips = DemoUI.Row();
            strips.style.justifyContent = Justify.SpaceBetween;
            for (var c = 0; c < 16; c++) strips.Add(BuildStrip(c));
            mixer.Add(strips);
            center.Add(mixer);

            // Right: visuals + stats + LCD.
            var vis = DemoUI.Panel("output");
            var scope = new ScopeView();
            scope.style.height = 110;
            scope.style.flexGrow = 0;
            vis.Add(scope);
            var spec = new SpectrumView();
            spec.style.height = 90;
            spec.style.flexGrow = 0;
            spec.style.marginTop = 6;
            vis.Add(spec);
            _voices = DemoUI.Text("", "sd-small", "sd-amber");
            _voices.style.marginTop = 6;
            vis.Add(_voices);
            shell.Right.Add(vis);

            _lcdPanel = DemoUI.Panel("la-like display", "The song title is sent to the LCD as an MT-32-format SysEx display message.");
            _lcd = new LcdView();
            _lcd.style.height = 64;
            _lcdPanel.Add(_lcd);
            shell.Right.Add(_lcdPanel);

            var how = DemoUI.Panel("how it works");
            how.Add(DemoUI.Text("MidiPlayer renders on the audio thread, sample-accurately. Channel mute, solo and volume are engine commands; the lights come from a lock-free activity snapshot. Tempo and transpose apply live without re-rendering anything.", "sd-small", "sd-muted", "sd-text"));
            shell.Right.Add(how);

            var f = shell.Footer;
            f.Add(DemoUI.Key("Space", "Play / pause"));
            f.Add(DemoUI.Key("← →", "Seek 1 bar"));
            f.Add(DemoUI.Key("↑ ↓", "Song"));
            f.Add(DemoUI.Key("1-7", "Synth"));
            f.Add(DemoUI.Key("+ / -", "Transpose"));
            f.Add(DemoUI.Key("Click strip #", "Solo"));
        }

        private VisualElement BuildStrip(int ch)
        {
            var s = new Strip();
            var root = DemoUI.Box("ch-strip");
            var num = DemoUI.Text(ch == 9 ? "10 ●" : (ch + 1).ToString(), "ch-strip__num");
            num.tooltip = "Channel " + (ch + 1) + " (zero-based " + ch + " in code). Click to solo.";
            num.RegisterCallback<ClickEvent>(_ => { player.SetChannelSolo(ch, !player.IsChannelSoloed(ch)); DemoShell.PlayClick(); });
            root.Add(num);
            s.Name = DemoUI.Text("", "ch-strip__name");
            root.Add(s.Name);
            s.Led = DemoUI.Box("sd-led");
            s.Led.style.width = 34;
            s.Led.style.height = 6;
            s.Led.style.borderTopLeftRadius = s.Led.style.borderTopRightRadius = s.Led.style.borderBottomLeftRadius = s.Led.style.borderBottomRightRadius = 3;
            s.Led.style.marginBottom = 4;
            root.Add(s.Led);
            s.Volume = new Slider(0f, 1f, SliderDirection.Vertical) { value = 1f, focusable = false };
            s.Volume.AddToClassList("sd-vslider");
            s.Volume.style.height = 70;
            s.Volume.RegisterValueChangedCallback(e => player.SetChannelVolume(ch, e.newValue));
            root.Add(s.Volume);
            var btns = DemoUI.Row();
            s.Mute = DemoUI.Button("M", () => player.SetChannelMute(ch, !player.IsChannelMuted(ch)), "sd-btn--small");
            s.Solo = DemoUI.Button("S", () => player.SetChannelSolo(ch, !player.IsChannelSoloed(ch)), "sd-btn--small");
            s.Mute.style.width = s.Solo.style.width = 22;
            btns.Add(s.Mute);
            btns.Add(s.Solo);
            root.Add(btns);
            s.Root = root;
            _strips[ch] = s;
            return root;
        }

        // ---- actions ----------------------------------------------------------------------------

        private void SelectSong(int index, bool useRecommended)
        {
            if (index < 0 || index >= _assets.songs.Count) return;
            _song = index;
            var s = _assets.songs[index];
            for (var i = 0; i < _songItems.Count; i++) DemoUI.SetSelected(_songItems[i], i == index, "sd-item--selected");
            if (useRecommended && s.recommendedSynth >= 0) SelectSynth(s.recommendedSynth, false);
            player.Play(s.midi);
            var seq = s.midi.Sequence;
            _roll.SetSequence(seq);
            _displayTick = 0;
            AnalyseChannels(seq);
            _title.text = s.title;
            _style.text = s.style;
            _seek.Markers.Clear();
            if (seq != null && seq.LengthTicks > 0)
            {
                foreach (var m in seq.Markers)
                    if (m.Kind == MidiMarkerKind.Marker && !m.Name.StartsWith("loop")) _seek.Markers.Add(m.Tick / (float)seq.LengthTicks);
                _seek.LoopStart = seq.HasLoopPoints ? seq.LoopStartTick / (float)seq.LengthTicks : -1f;
                _seek.LoopEnd = seq.HasLoopPoints ? (seq.LoopEndTick > 0 ? seq.LoopEndTick : seq.LengthTicks) / (float)seq.LengthTicks : -1f;
                var map = seq.TempoMap;
                _loopInfo.text = seq.HasLoopPoints
                    ? "Loop points from loopStart/loopEnd markers: bar " + (map.TicksToMusicalPosition(seq.LoopStartTick).Bar + 1) + " → bar " + (map.TicksToMusicalPosition(seq.LoopEndTick > 0 ? seq.LoopEndTick : seq.LengthTicks).Bar + 1) +
                      "   ·   " + seq.NoteCount + " notes   ·   " + map.InitialBpm.ToString("0") + " bpm   ·   " + map.TimeSignatureAt(0)
                    : "No loop points: the whole song loops.";
            }
            SendLcdTitle();
        }

        private void AnalyseChannels(MidiSequence seq)
        {
            for (var c = 0; c < 16; c++) _initialPrograms[c] = -1;
            _channelMask = seq != null ? seq.ChannelMask : 0;
            if (seq == null) return;
            for (var i = 0; i < seq.EventCount; i++)
            {
                var e = seq.GetEvent(i);
                if (e.Kind != MidiEventKind.Channel || e.Message.Command != MidiCommand.ProgramChange) continue;
                var ch = e.Message.Channel;
                if (_initialPrograms[ch] < 0) _initialPrograms[ch] = e.Message.Data1;
            }
        }

        private void SelectSynth(int index, bool toast = true)
        {
            if (index < 0 || index >= _assets.synths.Count) return;
            _synth = index;
            var s = _assets.synths[index];
            player.Synthesizer = s.gmAsset;
            for (var i = 0; i < _synthButtons.Count; i++) DemoUI.SetSelected(_synthButtons[i], i == index);
            _synthInfo.text = s.description;
            _lcdPanel.style.display = s.gmAsset is LASynthesizerAsset ? DisplayStyle.Flex : DisplayStyle.None;
            if (toast) shell.Toast("Now playing on " + s.label, s.accent);
            SendLcdTitle();
        }

        private void SendLcdTitle()
        {
            if (_song < 0 || !(player.Synthesizer is LASynthesizerAsset)) return;
            var title = _assets.songs[_song].title;
            if (title.StartsWith("The ")) title = title.Substring(4);
            player.SendSysEx(LASysEx.DisplayMessage(title.Length > 20 ? title.Substring(0, 20) : title));
        }

        private void TogglePlay()
        {
            if (player.IsPlaying) player.Pause(); else player.Play();
        }

        // ---- per frame --------------------------------------------------------------------------

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.spaceKey.wasPressedThisFrame) TogglePlay();
                if (kb.rightArrowKey.wasPressedThisFrame) player.SeekBar(player.MusicalPosition.Bar + 1);
                if (kb.leftArrowKey.wasPressedThisFrame) player.SeekBar(Mathf.Max(0, player.MusicalPosition.Bar - 1));
                if (kb.downArrowKey.wasPressedThisFrame) SelectSong((_song + 1) % _assets.songs.Count, true);
                if (kb.upArrowKey.wasPressedThisFrame) SelectSong((_song + _assets.songs.Count - 1) % _assets.songs.Count, true);
                if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame) _transpose.value = Mathf.Min(12, _transpose.value + 1);
                if (kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame) _transpose.value = Mathf.Max(-12, _transpose.value - 1);
                for (var i = 0; i < _assets.synths.Count && i < 9; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame) SelectSynth(i);
            }

            player.GetActivity(_snap);
            var seq = player.CurrentSequence;
            if (seq != null)
            {
                // Smooth the block-quantised engine position for a fluid piano roll.
                var actual = (double)player.PositionTicks;
                if (player.IsPlaying)
                {
                    var tps = seq.TicksPerQuarterNote * seq.TempoMap.BpmAt((long)actual) / 60.0 * player.TempoScale;
                    _displayTick += Time.deltaTime * tps;
                    if (System.Math.Abs(_displayTick - actual) > seq.TicksPerQuarterNote) _displayTick = actual;
                    else _displayTick += (actual - _displayTick) * 0.12;
                }
                else _displayTick = actual;
                _roll.Tick = _displayTick;
                _seek.Value = seq.LengthTicks > 0 ? Mathf.Clamp01((float)(_displayTick / seq.LengthTicks)) : 0f;
                var secs = seq.TempoMap.TicksToSeconds(_displayTick);
                _time.text = Clock(secs) + " / " + Clock(seq.DurationSeconds);
                var mp = player.MusicalPosition;
                _pos.text = "bar " + (mp.Bar + 1) + " · beat " + (mp.Beat + 1) + "   ·   loops " + player.LoopsCompleted;
            }
            _playButton.text = player.IsPlaying ? "❚❚ Pause" : "▶ Play";
            DemoUI.SetSelected(_loopButton, player.Loop, "sd-btn--on");

            var anySolo = false;
            for (var c = 0; c < 16; c++) if (player.IsChannelSoloed(c)) anySolo = true;
            for (var c = 0; c < 16; c++)
            {
                var s = _strips[c];
                var used = (_channelMask & (1 << c)) != 0;
                var program = _snap.NoteOnTotals[c] > 0 ? _snap.Programs[c] : _initialPrograms[c];
                s.Name.text = !used ? "-" : c == GeneralMidi.PercussionChannel ? "Drums" : GeneralMidi.GetProgramName(Mathf.Max(0, program));
                DemoUI.SetSelected(s.Root, !used, "ch-strip--silent");
                var level = Mathf.Clamp01(_snap.Levels[c] * 1.4f);
                s.Led.style.backgroundColor = Color.Lerp(new Color(0.16f, 0.12f, 0.31f), DemoUI.ChannelColors[c], level);
                DemoUI.SetSelected(s.Mute, player.IsChannelMuted(c), "sd-btn--danger");
                DemoUI.SetSelected(s.Solo, player.IsChannelSoloed(c), "sd-btn--on");
                _roll.Audible[c] = !player.IsChannelMuted(c) && (!anySolo || player.IsChannelSoloed(c));
            }
            _voices.text = "Synth voices " + _snap.VoiceCount + "   ·   peak " + DemoUI.Db(Mathf.Max(_snap.PeakLeft, _snap.PeakRight));

            if (_lcdPanel.resolvedStyle.display == DisplayStyle.Flex && player.Synthesizer is LASynthesizerAsset mt && mt.TryGetRunningInstance(out var synth))
                _lcd.Text = synth.DisplayText;
        }

        private static string Clock(double seconds)
        {
            if (seconds < 0) seconds = 0;
            var m = (int)(seconds / 60);
            var s = (int)(seconds % 60);
            return m + ":" + s.ToString("00");
        }

        /// <inheritdoc />
        public override void Step(int step)
        {
            if (step == 1) _zoom.value = 16f;
            if (step == 3) player.SetChannelSolo(1, false);
            if (step == 6) player.SetChannelMute(3, true);
        }
    }
}
