// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;

namespace StefanWebb.Cadence.Midi
{
    /// <summary>System Exclusive helpers.</summary>
    public static class SysEx
    {
        /// <summary>
        /// Splits a raw byte stream (e.g. the contents of a .syx file) into complete F0…F7 messages.
        /// Bytes outside a message are ignored; an unterminated final message is dropped.
        /// </summary>
        public static List<byte[]> Split(byte[] data)
        {
            var result = new List<byte[]>();
            var start = -1;
            for (var i = 0; i < data.Length; i++)
            {
                if (data[i] == 0xF0) start = i;
                else if (data[i] == 0xF7 && start >= 0)
                {
                    var msg = new byte[i - start + 1];
                    Array.Copy(data, start, msg, 0, msg.Length);
                    result.Add(msg);
                    start = -1;
                }
            }
            return result;
        }

        /// <summary>The Roland checksum: low 7 bits of (128 − sum of address+data bytes mod 128).</summary>
        public static byte RolandChecksum(ReadOnlySpan<byte> addressAndData)
        {
            var sum = 0;
            foreach (var b in addressAndData) sum += b;
            return (byte)((128 - (sum & 0x7F)) & 0x7F);
        }

        /// <summary>
        /// Builds a Roland DT1 (data set 1) message: F0 41 dev model 12 addr[3] data… checksum F7.
        /// </summary>
        public static byte[] RolandDataSet(byte deviceId, byte modelId, int address, ReadOnlySpan<byte> data)
        {
            var msg = new byte[5 + 3 + data.Length + 2];
            msg[0] = 0xF0; msg[1] = 0x41; msg[2] = deviceId; msg[3] = modelId; msg[4] = 0x12;
            msg[5] = (byte)((address >> 14) & 0x7F);
            msg[6] = (byte)((address >> 7) & 0x7F);
            msg[7] = (byte)(address & 0x7F);
            data.CopyTo(msg.AsSpan(8));
            msg[msg.Length - 2] = RolandChecksum(msg.AsSpan(5, 3 + data.Length));
            msg[msg.Length - 1] = 0xF7;
            return msg;
        }

        /// <summary>Formats bytes as spaced hex, e.g. "F0 41 10 16 12 … F7".</summary>
        public static string ToHex(ReadOnlySpan<byte> data)
        {
            var c = new char[Math.Max(0, data.Length * 3 - 1)];
            const string hex = "0123456789ABCDEF";
            for (var i = 0; i < data.Length; i++)
            {
                c[i * 3] = hex[data[i] >> 4];
                c[i * 3 + 1] = hex[data[i] & 15];
                if (i * 3 + 2 < c.Length) c[i * 3 + 2] = ' ';
            }
            return new string(c);
        }
    }
}
