// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Sound.Synthesis;
using StefanWebb.Sound.Synths.MT32;

namespace StefanWebb.Sound
{
    /// <summary>
    /// Main-thread view of a running MT-32 synthesizer's LCD, for game UI. Poll it from
    /// <c>Update</c>: <see cref="Poll"/> returns true only when the text or part activity changed,
    /// so UI updates (and string allocations) happen only when needed.
    /// <code>
    /// var display = MT32Display.For(source.Synthesizer);   // null if it is not an MT-32
    /// if (display != null &amp;&amp; display.Poll()) label.text = display.Text;
    /// </code>
    /// </summary>
    public sealed class MT32Display
    {
        private int _lastChange = -1;
        private int _lastActivityMask = -1;
        private readonly char[] _scratch = new char[MT32Lcd.Width];

        /// <summary>Wraps a synthesizer.</summary>
        public MT32Display(MT32Synthesizer synthesizer) { Synthesizer = synthesizer; }

        /// <summary>A display for <paramref name="synthesizer"/> if it is an <see cref="MT32Synthesizer"/>, otherwise null.</summary>
        public static MT32Display For(ISynthesizer synthesizer) =>
            synthesizer is MT32Synthesizer m ? new MT32Display(m) : null;

        /// <summary>The LCD text of any synthesizer that is an MT-32, or null.</summary>
        public static string GetText(ISynthesizer synthesizer) => (synthesizer as MT32Synthesizer)?.DisplayText;

        /// <summary>The synthesizer being displayed.</summary>
        public MT32Synthesizer Synthesizer { get; }

        /// <summary>The 20-character LCD text.</summary>
        public string Text => Synthesizer != null ? Synthesizer.DisplayText : MT32Lcd.DefaultPowerUpMessage.PadRight(MT32Lcd.Width);

        /// <summary>Changes every time the text changes.</summary>
        public int ChangeCount => Synthesizer != null ? Synthesizer.DisplayChangeCount : 0;

        /// <summary>What the LCD is showing (power-up, status, message, error).</summary>
        public MT32LcdMode Mode => Synthesizer != null ? Synthesizer.Lcd.Mode : MT32LcdMode.PowerUp;

        /// <summary>Activity 0..1 of part 0–8 (8 = rhythm).</summary>
        public float GetPartActivity(int part) => Synthesizer != null ? Synthesizer.GetPartActivity(part) : 0f;

        /// <summary>Bit n set while part n's activity is above 0.25.</summary>
        public int ActivityMask
        {
            get
            {
                var m = 0;
                for (var p = 0; p < MT32Synthesizer.PartCount; p++) if (GetPartActivity(p) > 0.25f) m |= 1 << p;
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
            if (Mode != MT32LcdMode.Status) return text;
            for (var i = 0; i < MT32Lcd.Width; i++) _scratch[i] = i < text.Length ? text[i] : ' ';
            for (var p = 0; p < MT32Synthesizer.PartCount; p++)
                if (GetPartActivity(p) > 0.25f) _scratch[p] = activeGlyph;
            return new string(_scratch);
        }

        /// <summary>Shows a message on the LCD (thread-safe; applied at the next audio block).</summary>
        public void ShowMessage(string text) => Synthesizer?.EnqueueSysEx(MT32SysEx.DisplayMessage(text, Synthesizer.DeviceId));
    }
}
