// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Threading;

namespace StefanWebb.Sound.Synths.MT32
{
    /// <summary>What the LCD is currently showing.</summary>
    public enum MT32LcdMode
    {
        /// <summary>The power-up message shown briefly after a reset.</summary>
        PowerUp,
        /// <summary>The idle status line: part numbers and master volume.</summary>
        Status,
        /// <summary>A message written to the display area by SysEx (e.g. "Insert disk 2").</summary>
        Message,
        /// <summary>A short error notice (e.g. a SysEx checksum error).</summary>
        Error,
    }

    /// <summary>
    /// The 20-character LCD of the MT-32-style module. Written by the synthesizer on the audio
    /// thread without allocating; <see cref="Text"/>, <see cref="CopyTo"/> and <see cref="ChangeCount"/>
    /// are safe to call from any thread (a sequence lock guarantees a consistent snapshot).
    /// </summary>
    public sealed class MT32Lcd
    {
        /// <summary>Number of characters.</summary>
        public const int Width = 20;

        /// <summary>The default power-up message.</summary>
        public const string DefaultPowerUpMessage = "Sonority LA Synth";

        private readonly char[] _chars = new char[Width];
        private readonly char[] _message = new char[Width];
        private readonly char[] _powerUp = new char[Width];
        private readonly char[] _error = new char[Width];
        private readonly char[] _scratch = new char[Width];
        private int _seq;
        private int _changes;
        private MT32LcdMode _mode;
        private bool _hasMessage;
        private long _timer; // samples remaining for the power-up or error state
        private long _messageTimer;
        private int _masterVolume = 100;
        private int _sampleRate = 48000;

        private string _cachedText;
        private int _cachedSeq = -1;

        /// <summary>Creates an LCD showing the default power-up message.</summary>
        public MT32Lcd() { SetPowerUpMessage(DefaultPowerUpMessage); Fill(_chars, DefaultPowerUpMessage); }

        /// <summary>Seconds the power-up message stays before the status line appears. Default 1.5.</summary>
        public double PowerUpSeconds { get; set; } = 1.5;

        /// <summary>Seconds a SysEx message stays before returning to the status line; 0 (default) = until replaced.</summary>
        public double MessageTimeoutSeconds { get; set; }

        /// <summary>The current mode (approximate when read from another thread).</summary>
        public MT32LcdMode Mode => _mode;

        /// <summary>Incremented every time the visible text changes. Poll this to avoid rebuilding strings.</summary>
        public int ChangeCount => Volatile.Read(ref _changes);

        /// <summary>
        /// A snapshot of the 20 visible characters. Allocates a new string only when the text changed
        /// since the last call. Call from the main thread (any thread is safe).
        /// </summary>
        public string Text
        {
            get
            {
                var seq = Volatile.Read(ref _seq);
                var cached = _cachedText;
                if (cached != null && seq == _cachedSeq) return cached;
                var buf = new char[Width];
                var s = Snapshot(buf);
                var text = new string(buf);
                _cachedText = text;
                _cachedSeq = s;
                return text;
            }
        }

        /// <summary>Copies the 20 visible characters into <paramref name="dest"/> (at least 20 long) and returns the snapshot's sequence number.</summary>
        public int CopyTo(Span<char> dest)
        {
            var tmp = new char[Width];
            var s = Snapshot(tmp);
            tmp.AsSpan().CopyTo(dest);
            return s;
        }

        private int Snapshot(char[] dest)
        {
            for (var attempt = 0; ; attempt++)
            {
                var s1 = Volatile.Read(ref _seq);
                if ((s1 & 1) != 0 && attempt < 1000) { Thread.SpinWait(4); continue; }
                Array.Copy(_chars, dest, Width);
                Thread.MemoryBarrier();
                var s2 = Volatile.Read(ref _seq);
                if (s1 == s2 || attempt >= 1000) return s2;
            }
        }

        // ---- Audio-thread API -------------------------------------------------------------------

        internal void SetSampleRate(int sampleRate) => _sampleRate = Math.Max(1, sampleRate);

        /// <summary>Sets the power-up text (call before reset; allocation-free afterwards).</summary>
        public void SetPowerUpMessage(string text) => Fill(_powerUp, string.IsNullOrEmpty(text) ? DefaultPowerUpMessage : text);

        /// <summary>Shows the power-up message (as after a reset), then the status line.</summary>
        internal void ShowPowerUp()
        {
            _hasMessage = false;
            _mode = MT32LcdMode.PowerUp;
            _timer = (long)(PowerUpSeconds * _sampleRate);
            Publish(_powerUp);
        }

        /// <summary>Shows a message from the display area bytes.</summary>
        internal void ShowMessage(ReadOnlySpan<byte> ascii)
        {
            for (var i = 0; i < Width; i++)
            {
                var c = i < ascii.Length ? ascii[i] : (byte)' ';
                _message[i] = c >= 32 && c < 127 ? (char)c : ' ';
            }
            _hasMessage = true;
            _messageTimer = MessageTimeoutSeconds > 0 ? (long)(MessageTimeoutSeconds * _sampleRate) : 0;
            _mode = MT32LcdMode.Message;
            Publish(_message);
        }

        /// <summary>Shows an error notice for about a second.</summary>
        internal void ShowError(string text)
        {
            Fill(_error, text);
            _mode = MT32LcdMode.Error;
            _timer = _sampleRate;
            Publish(_error);
        }

        /// <summary>Clears a SysEx message and returns to the status line.</summary>
        internal void ClearMessage()
        {
            _hasMessage = false;
            if (_mode == MT32LcdMode.Message) { _mode = MT32LcdMode.Status; PublishStatus(); }
        }

        /// <summary>Updates the master volume shown on the status line.</summary>
        internal void SetMasterVolume(int volume)
        {
            if (volume == _masterVolume) return;
            _masterVolume = volume;
            if (_mode == MT32LcdMode.Status) PublishStatus();
        }

        /// <summary>Advances timers by <paramref name="frames"/> samples.</summary>
        internal void Tick(int frames)
        {
            switch (_mode)
            {
                case MT32LcdMode.PowerUp:
                case MT32LcdMode.Error:
                    _timer -= frames;
                    if (_timer > 0) return;
                    if (_hasMessage) { _mode = MT32LcdMode.Message; Publish(_message); }
                    else { _mode = MT32LcdMode.Status; PublishStatus(); }
                    break;
                case MT32LcdMode.Message:
                    if (_messageTimer <= 0) return;
                    _messageTimer -= frames;
                    if (_messageTimer <= 0) ClearMessage();
                    break;
            }
        }

        private void PublishStatus()
        {
            // "12345678R   |Vol:100"
            var s = _scratch;
            for (var i = 0; i < 8; i++) s[i] = (char)('1' + i);
            s[8] = 'R';
            s[9] = ' '; s[10] = ' '; s[11] = ' ';
            s[12] = '|'; s[13] = 'V'; s[14] = 'o'; s[15] = 'l'; s[16] = ':';
            var v = Math.Max(0, Math.Min(100, _masterVolume));
            s[17] = v >= 100 ? '1' : ' ';
            s[18] = v >= 10 ? (char)('0' + (v / 10) % 10) : ' ';
            s[19] = (char)('0' + v % 10);
            Publish(s);
        }

        private void Publish(char[] src)
        {
            var same = true;
            for (var i = 0; i < Width; i++) if (_chars[i] != src[i]) { same = false; break; }
            if (same) return;
            Interlocked.Increment(ref _seq); // odd: writing
            Array.Copy(src, _chars, Width);
            Interlocked.Increment(ref _seq); // even: stable
            Interlocked.Increment(ref _changes);
        }

        private static void Fill(char[] dest, string text)
        {
            for (var i = 0; i < Width; i++)
            {
                var c = text != null && i < text.Length ? text[i] : ' ';
                dest[i] = c >= 32 && c < 127 ? c : '?';
            }
        }
    }
}
