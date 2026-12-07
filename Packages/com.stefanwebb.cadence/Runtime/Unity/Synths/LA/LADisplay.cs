// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Synthesis;
using StefanWebb.Cadence.Synths.LA;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// Main-thread view of a running LA synthesizer's LCD, for game UI. Poll it from
    /// <c>Update</c>: <see cref="Poll"/> returns true only when the text or part activity changed,
    /// so UI updates (and string allocations) happen only when needed.
    /// <code>
    /// var display = LADisplay.For(source.Synthesizer);   // null if it is not an LA synth
    /// if (display != null &amp;&amp; display.Poll()) label.text = display.Text;
    /// </code>
    /// </summary>
    public sealed class LADisplay
    {
        private int _lastChange = -1;
        private int _lastActivityMask = -1;
        private readonly char[] _scratch = new char[LALcd.Width];

        /// <summary>Wraps a synthesizer.</summary>
        public LADisplay(LASynthesizer synthesizer) { Synthesizer = synthesizer; }

        /// <summary>A display for <paramref name="synthesizer"/> if it is an <see cref="LASynthesizer"/>, otherwise null.</summary>
        public static LADisplay For(ISynthesizer synthesizer) =>
            synthesizer is LASynthesizer m ? new LADisplay(m) : null;

        /// <summary>The LCD text of any synthesizer that is an LA synth, or null.</summary>
        public static string GetText(ISynthesizer synthesizer) => (synthesizer as LASynthesizer)?.DisplayText;

        /// <summary>The synthesizer being displayed.</summary>
        public LASynthesizer Synthesizer { get; }

        /// <summary>The 20-character LCD text.</summary>
        public string Text => Synthesizer != null ? Synthesizer.DisplayText : LALcd.DefaultPowerUpMessage.PadRight(LALcd.Width);

        /// <summary>Changes every time the text changes.</summary>
        public int ChangeCount => Synthesizer != null ? Synthesizer.DisplayChangeCount : 0;

        /// <summary>What the LCD is showing (power-up, status, message, error).</summary>
        public LALcdMode Mode => Synthesizer != null ? Synthesizer.Lcd.Mode : LALcdMode.PowerUp;

        /// <summary>Activity 0..1 of part 0–8 (8 = rhythm).</summary>
        public float GetPartActivity(int part) => Synthesizer != null ? Synthesizer.GetPartActivity(part) : 0f;

        /// <summary>Bit n set while part n's activity is above 0.25.</summary>
        public int ActivityMask
        {
            get
            {
                var m = 0;
                for (var p = 0; p < LASynthesizer.PartCount; p++) if (GetPartActivity(p) > 0.25f) m |= 1 << p;
                return m;
            }
        }

        /// <summary>True if the text or the activity mask changed since the last call.</summary>
        public bool Poll()
        {
            var c = ChangeCount;
            var a = ActivityMask;
            if (c == _lastChange && a == _lastActivityMask) return false;
            _lastChange = c;
            _lastActivityMask = a;
            return true;
        }

        /// <summary>
        /// The LCD text with active parts marked like the unit's display does on the status line:
        /// while the status line is shown, the digit of each part playing a note is replaced by
        /// <paramref name="activeGlyph"/>. Allocates a string.
        /// </summary>
        public string GetTextWithActivity(char activeGlyph = '#')
        {
            var text = Text;
            if (Mode != LALcdMode.Status) return text;
            for (var i = 0; i < LALcd.Width; i++) _scratch[i] = i < text.Length ? text[i] : ' ';
            for (var p = 0; p < LASynthesizer.PartCount; p++)
                if (GetPartActivity(p) > 0.25f) _scratch[p] = activeGlyph;
            return new string(_scratch);
        }

        /// <summary>Shows a message on the LCD (thread-safe; applied at the next audio block).</summary>
        public void ShowMessage(string text) => Synthesizer?.EnqueueSysEx(LASysEx.DisplayMessage(text, Synthesizer.DeviceId));
    }
}
