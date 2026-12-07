// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.Collections.Generic;
using StefanWebb.Cadence.Midi;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// A .syx file imported into the project: the raw bytes plus the individual F0…F7 messages.
    /// Used for DX7 voice banks, MT-32 setup dumps (as Sierra and LucasArts games sent on start-up)
    /// and any other device configuration.
    /// </summary>
    public sealed class SysExAsset : ScriptableObject
    {
        [SerializeField, HideInInspector] private byte[] bytes = Array.Empty<byte>();

        /// <summary>The file's raw contents.</summary>
        public byte[] Bytes => bytes;

        /// <summary>The complete F0…F7 messages in the file, in order. Allocates; cache the result.</summary>
        public List<byte[]> GetMessages() => SysEx.Split(bytes);

        /// <summary>Replaces the contents (used by the importer and by code that builds dumps).</summary>
        public void SetBytes(byte[] data) => bytes = data ?? Array.Empty<byte>();
    }
}
