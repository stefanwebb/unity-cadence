// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using Microsoft.Win32.SafeHandles;

namespace StefanWebb.Cadence.Munt
{
    /// <summary>
    /// Owns an <c>mt32emu_context</c> and frees it exactly once, either on <see cref="IDisposable.Dispose"/> or, if a
    /// synthesizer is dropped without being disposed (Cadence's players simply release theirs), from the finalizer.
    /// </summary>
    internal sealed class MuntContextHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public MuntContextHandle(IntPtr context) : base(true) { SetHandle(context); }

        protected override bool ReleaseHandle()
        {
            try
            {
                MuntNative.mt32emu_free_context(handle);
            }
            catch (Exception ex) when (MuntLibrary.IsLoadError(ex))
            {
                // The context could only have been created if the library loaded, so this cannot really happen.
            }
            return true;
        }
    }
}
