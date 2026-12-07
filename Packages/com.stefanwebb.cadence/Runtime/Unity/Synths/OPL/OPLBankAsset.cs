// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using StefanWebb.Cadence.Synths.OPL;
using UnityEngine;

namespace StefanWebb.Cadence
{
    /// <summary>
    /// An OPL instrument bank stored as an asset. Created by importing a <c>.op2</c>, <c>.wopl</c>,
    /// <c>.ibk</c> or <c>.sbi</c> file (read-only), or with
    /// <c>Assets/Create/Cadence/Synthesizers/OPL Bank</c> as an editable copy of the built-in
    /// "Cadence FM-AdLib GM" bank. An imported bank's Inspector has a <b>Make Editable Copy</b> button (also in its
    /// context menu) that saves an editable copy next to the file. Assign it to an <see cref="OPLSynthesizerAsset"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "Cadence/Synthesizers/OPL Bank (editable copy of built-in)", fileName = "OPL Bank", order = 121)]
    public sealed class OPLBankAsset : ScriptableObject
    {
        [Tooltip("The file format this bank was imported from (Unknown for a bank created in the editor).")]
        [SerializeField] private OPLBankFormat sourceFormat = OPLBankFormat.Unknown;

        [Tooltip("128 melodic programs and 128 percussion slots (by MIDI key).")]
        [SerializeField] private OPLBank bank = OPLBuiltInBank.Create();

        /// <summary>The bank data. Edits apply to synthesizers created afterwards.</summary>
        public OPLBank Bank => bank;

        /// <summary>The file format this bank was imported from.</summary>
        public OPLBankFormat SourceFormat => sourceFormat;

        /// <summary>Replaces the bank data (used by the importer).</summary>
        public void SetBank(OPLBank value, OPLBankFormat format)
        {
            bank = value ?? new OPLBank();
            sourceFormat = format;
        }

        /// <summary>A deep copy of the bank for a synthesizer instance (safe from later edits).</summary>
        public OPLBank CreateRuntimeBank() => (bank ?? OPLBuiltInBank.Instance).Clone();

        private void Reset()
        {
            bank = OPLBuiltInBank.Create();
            sourceFormat = OPLBankFormat.Unknown;
        }
    }
}
