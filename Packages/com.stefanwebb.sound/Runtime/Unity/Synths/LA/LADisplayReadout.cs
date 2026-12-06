// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using StefanWebb.Sound.Synths.LA;
using UnityEngine;
using UnityEngine.Events;

namespace StefanWebb.Sound
{
    /// <summary>
    /// Mirrors the LCD of a running MT-32 synthesizer into a <see cref="UnityEvent{T}"/>, so a UI
    /// label can show it without code (wire <see cref="onTextChanged"/> to a Text/TMP "text" setter).
    /// The synthesizer is found through its <see cref="LASynthesizerAsset"/> (the most recently
    /// started instance), or set explicitly with <see cref="SetSynthesizer"/>.
    /// </summary>
    [AddComponentMenu("Sonority/MT-32 Display Readout")]
    public sealed class LADisplayReadout : MonoBehaviour
    {
        /// <summary>Event carrying the new LCD text.</summary>
        [Serializable]
        public sealed class TextEvent : UnityEvent<string> { }

        /// <summary>The asset whose running instance is displayed.</summary>
        [Tooltip("The MT-32 synthesizer asset whose running instance is displayed (most recently started).")]
        public LASynthesizerAsset synthesizerAsset;

        /// <summary>Mark playing parts on the status line (like the unit's part indicators).</summary>
        [Tooltip("Replace the part digits on the status line with a block while the part plays.")]
        public bool showPartActivity = true;

        /// <summary>The character used to mark playing parts.</summary>
        public char activeGlyph = '#';

        /// <summary>Raised on the main thread whenever the displayed text changes.</summary>
        public TextEvent onTextChanged = new TextEvent();

        private LADisplay _display;
        private LASynthesizer _explicit;
        private string _text = "";

        /// <summary>The text currently shown.</summary>
        public string Text => _text;

        /// <summary>The display being mirrored (null until a synthesizer is running).</summary>
        public LADisplay Display => _display;

        /// <summary>Displays a specific synthesizer instead of looking it up through the asset.</summary>
        public void SetSynthesizer(LASynthesizer synthesizer)
        {
            _explicit = synthesizer;
            _display = synthesizer != null ? new LADisplay(synthesizer) : null;
        }

        private void Update()
        {
            if (_explicit == null && synthesizerAsset != null &&
                synthesizerAsset.TryGetRunningInstance(out var s) && (_display == null || _display.Synthesizer != s))
                _display = new LADisplay(s);
            if (_display == null || !_display.Poll()) return;
            var t = showPartActivity ? _display.GetTextWithActivity(activeGlyph) : _display.Text;
            if (t == _text) return;
            _text = t;
            onTextChanged.Invoke(t);
        }
    }
}
