// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System.Collections.Generic;
using StefanWebb.Cadence.Synths.SoundFont;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Editor
{
    /// <summary>
    /// Shared Inspector UI for SoundFont banks: INFO fields, statistics and a searchable preset list with
    /// auditioning. Used by the .sf2 importer inspector and the <see cref="SoundFontAsset"/> inspector.
    /// </summary>
    public sealed class SoundFontInspectorGUI
    {
        private string _search = "";
        private Vector2 _scroll;
        private int _selected = -1;
        private bool _showInfo = true;
        private SoundFontFile _cachedFor;
        private List<Row> _rows;
        private int _instrumentZones;
        private int _stereoSamples;

        private struct Row
        {
            public Preset Preset;
            public int Regions;
            public string Label;
        }

        /// <summary>Draws the UI for an asset.</summary>
        public void Draw(SoundFontAsset asset)
        {
            if (asset == null) return;
            if (!asset.TryGetSoundFont(out var sf, out var error))
            {
                EditorGUILayout.HelpBox($"This file could not be parsed as a SoundFont 2 bank:\n{error}", MessageType.Error);
                return;
            }
            Draw(sf, asset.ByteCount);
        }

        /// <summary>Draws the UI for a parsed bank.</summary>
        public void Draw(SoundFontFile sf, long fileBytes)
        {
            if (!ReferenceEquals(sf, _cachedFor)) Rebuild(sf);

            _showInfo = EditorGUILayout.Foldout(_showInfo, "Bank Info", true);
            if (_showInfo)
            {
                using (new EditorGUI.IndentLevelScope())
                {
                    foreach (var kv in sf.Info.GetFields())
                        EditorGUILayout.LabelField(kv.Key, kv.Value, EditorStyles.wordWrappedLabel);
                }
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Statistics", EditorStyles.boldLabel);
            using (new EditorGUI.IndentLevelScope())
            {
                var melodic = 0;
                var kits = 0;
                foreach (var p in sf.Presets) if (p.Bank == 128) kits++; else melodic++;
                EditorGUILayout.LabelField("Presets", $"{sf.Presets.Count} ({melodic} melodic, {kits} drum kits)");
                EditorGUILayout.LabelField("Instruments", $"{sf.Instruments.Count} ({_instrumentZones} zones)");
                EditorGUILayout.LabelField("Samples", $"{sf.Samples.Count} ({_stereoSamples} in stereo pairs)");
                EditorGUILayout.LabelField("Sample data", $"{sf.SampleData.Length:N0} points, {(sf.Is24Bit ? "24" : "16")}-bit");
                EditorGUILayout.LabelField("Playback memory", EditorUtility.FormatBytes(sf.SampleMemoryBytes));
                if (fileBytes > 0) EditorGUILayout.LabelField("File size", EditorUtility.FormatBytes(fileBytes));
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Presets", EditorStyles.boldLabel);
            _search = EditorGUILayout.TextField("Search", _search);
            var header = EditorGUILayout.GetControlRect();
            EditorGUI.LabelField(new Rect(header.x, header.y, 70, header.height), "Bank:Prog", EditorStyles.miniBoldLabel);
            EditorGUI.LabelField(new Rect(header.x + 72, header.y, header.width - 150, header.height), "Name", EditorStyles.miniBoldLabel);
            EditorGUI.LabelField(new Rect(header.xMax - 70, header.y, 70, header.height), "Zones", EditorStyles.miniBoldLabel);

            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.Height(Mathf.Min(320, 20 + _rows.Count * 18)));
            for (var i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                if (!string.IsNullOrEmpty(_search) && row.Label.IndexOf(_search, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var rect = EditorGUILayout.GetControlRect(false, 16);
                if (i == _selected) EditorGUI.DrawRect(rect, new Color(0.24f, 0.48f, 0.9f, 0.35f));
                else if (i % 2 == 0) EditorGUI.DrawRect(rect, new Color(0f, 0f, 0f, 0.06f));
                EditorGUI.LabelField(new Rect(rect.x + 2, rect.y, 70, rect.height), $"{row.Preset.Bank:D3}:{row.Preset.Program:D3}");
                EditorGUI.LabelField(new Rect(rect.x + 72, rect.y, rect.width - 150, rect.height), row.Preset.Name);
                EditorGUI.LabelField(new Rect(rect.xMax - 70, rect.y, 70, rect.height), row.Regions.ToString());
                if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition))
                {
                    _selected = i;
                    if (Event.current.clickCount == 2) Preview(sf, row.Preset);
                    Event.current.Use();
                    GUI.changed = true;
                }
            }
            EditorGUILayout.EndScrollView();

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(_selected < 0 || _selected >= _rows.Count))
                {
                    var label = _selected >= 0 && _selected < _rows.Count ? $"▶ Preview '{_rows[_selected].Preset.Name}'" : "▶ Preview (select a preset)";
                    if (GUILayout.Button(label)) Preview(sf, _rows[_selected].Preset);
                }
                if (GUILayout.Button("■ Stop", GUILayout.Width(70))) SoundFontPreviewPlayer.Stop();
            }
            EditorGUILayout.HelpBox("Double-click a preset to audition it. Presets on bank 128 are drum kits (MIDI channel 10).", MessageType.None);
        }

        private static void Preview(SoundFontFile sf, Preset preset)
        {
            var synth = new SoundFontSynthesizer(sf, 64);
            SoundFontPreviewPlayer.Play(synth, preset.Bank, preset.Program, preset.Bank == 128);
        }

        private void Rebuild(SoundFontFile sf)
        {
            _cachedFor = sf;
            _rows = new List<Row>(sf.Presets.Count);
            foreach (var p in sf.Presets)
                _rows.Add(new Row { Preset = p, Regions = SoundFontFile.CountRegions(p), Label = $"{p.Bank:D3}:{p.Program:D3} {p.Name}" });
            _rows.Sort((a, b) => a.Preset.Bank != b.Preset.Bank ? a.Preset.Bank.CompareTo(b.Preset.Bank) : a.Preset.Program.CompareTo(b.Preset.Program));
            _instrumentZones = 0;
            foreach (var i in sf.Instruments) _instrumentZones += i.Zones.Count;
            _stereoSamples = 0;
            foreach (var s in sf.Samples) if ((s.Type & (SampleType.Left | SampleType.Right)) != 0) _stereoSamples++;
            _selected = -1;
        }
    }
}
