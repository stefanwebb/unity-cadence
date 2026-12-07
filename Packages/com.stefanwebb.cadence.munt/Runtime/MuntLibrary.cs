// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using System.Runtime.InteropServices;

namespace StefanWebb.Cadence.Munt
{
    /// <summary>
    /// Safe, exception-free access to the native libmt32emu library: whether it can be loaded, its version, ROM
    /// identification and a test open. Every method catches the load errors (<see cref="DllNotFoundException"/>,
    /// <see cref="EntryPointNotFoundException"/>, <see cref="BadImageFormatException"/>) and reports them as text.
    /// Call from the main thread.
    /// </summary>
    public static unsafe class MuntLibrary
    {
        /// <summary>Oldest libmt32emu version the add-on supports (ROM identification and the 2.5 C API).</summary>
        public const uint MinimumVersionInt = 0x020500;

        /// <summary><see cref="MinimumVersionInt"/> as text.</summary>
        public const string MinimumVersion = "2.5.0";

        /// <summary>The file name the runtime looks for on this platform, e.g. "libmt32emu.dylib".</summary>
        public static string ExpectedFileName
        {
            get
            {
                if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) return "mt32emu.dll";
                if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) return "libmt32emu.dylib";
                return "libmt32emu.so";
            }
        }

        /// <summary>
        /// Tries to load the library and read its version. Not cached, so it picks up a library built while the
        /// Editor is running (although an Editor that already failed to load it may need a restart).
        /// </summary>
        /// <param name="version">"MAJOR.MINOR.PATCH" on success, otherwise null.</param>
        /// <param name="error">Why the library is unusable, or null on success.</param>
        /// <returns>True if the library loaded and is at least <see cref="MinimumVersion"/>.</returns>
        public static bool TryGetVersion(out string version, out string error)
        {
            version = null;
            try
            {
                version = MuntNative.ToManaged(MuntNative.mt32emu_get_library_version_string()) ?? "unknown";
                var v = MuntNative.mt32emu_get_library_version_int();
                if (v < MinimumVersionInt)
                {
                    error = $"libmt32emu {version} is too old; version {MinimumVersion} or later is required.";
                    return false;
                }
                error = null;
                return true;
            }
            catch (Exception ex) when (IsLoadError(ex))
            {
                error = DescribeLoadError(ex);
                return false;
            }
        }

        /// <summary>True if the library loads and is recent enough.</summary>
        public static bool IsAvailable => TryGetVersion(out _, out _);

        /// <summary>
        /// Identifies an MT-32-family ROM image file by its SHA-1 digest.
        /// </summary>
        /// <param name="path">Absolute path of the file.</param>
        /// <param name="info">The identified ROM; fields are null when not identified.</param>
        /// <param name="error">A readable error, or null on success.</param>
        /// <param name="machineId">Optional machine ID (e.g. "mt32_1_07", "cm32l_1_02") to restrict the match; null for any.</param>
        /// <returns><see cref="MuntReturnCode.Ok"/> if identified, otherwise the error code.</returns>
        public static MuntReturnCode IdentifyRomFile(string path, out MuntRomInfo info, out string error, string machineId = null)
        {
            info = default;
            if (!TryReadRom(path, out var data, out _, out error))
                return string.IsNullOrEmpty(path) || !File.Exists(path) ? MuntReturnCode.FileNotFound : MuntReturnCode.FileNotLoaded;
            return IdentifyRomData(data, out info, out error, machineId);
        }

        /// <summary>Identifies an MT-32-family ROM image in memory by its SHA-1 digest.</summary>
        /// <param name="data">The ROM image bytes.</param>
        /// <param name="info">The identified ROM; fields are null when not identified.</param>
        /// <param name="error">A readable error, or null on success.</param>
        /// <param name="machineId">Optional machine ID to restrict the match; null for any.</param>
        /// <returns><see cref="MuntReturnCode.Ok"/> if identified, otherwise the error code.</returns>
        public static MuntReturnCode IdentifyRomData(byte[] data, out MuntRomInfo info, out string error, string machineId = null)
        {
            info = default;
            if (data == null || data.Length == 0)
            {
                error = "The ROM image is empty.";
                return MuntReturnCode.FileNotLoaded;
            }
            try
            {
                var native = default(MuntNative.RomInfo);
                var machine = ToCString(machineId);
                MuntReturnCode rc;
                fixed (byte* p = data)
                fixed (byte* m = machine)
                    rc = MuntNative.mt32emu_identify_rom_data(&native, p, (UIntPtr)data.Length, m);
                info = MuntRomInfo.FromNative(native);
                error = rc == MuntReturnCode.Ok ? null : Describe(rc);
                return rc;
            }
            catch (Exception ex) when (IsLoadError(ex))
            {
                error = DescribeLoadError(ex);
                return MuntReturnCode.Failed;
            }
        }

        /// <summary>
        /// Tries to open an emulator with the given ROMs (at 48 kHz, default settings), then closes it again.
        /// </summary>
        /// <param name="controlRomPath">Absolute path of the control ROM.</param>
        /// <param name="pcmRomPath">Absolute path of the PCM ROM.</param>
        /// <param name="message">A readable summary of the outcome.</param>
        /// <returns>The return code of the step that failed, or <see cref="MuntReturnCode.Ok"/>.</returns>
        public static MuntReturnCode TestOpen(string controlRomPath, string pcmRomPath, out string message)
        {
            using (var synth = new MuntSynthesizer(new MuntSettings { ControlRomPath = controlRomPath, PcmRomPath = pcmRomPath }))
            {
                synth.Initialize(48000);
                if (synth.Status == MuntStatus.Ready)
                {
                    message = $"Opened OK (libmt32emu {synth.LibraryVersion}). {synth.RomInfo}. " +
                              $"{synth.PartialCount} partials, output {synth.NativeOutputSampleRate} Hz.";
                    return MuntReturnCode.Ok;
                }
                message = $"{synth.Status}: {synth.LastError}";
                return synth.LastReturnCode == MuntReturnCode.Ok ? MuntReturnCode.Failed : synth.LastReturnCode;
            }
        }

        /// <summary>A short English explanation of a return code.</summary>
        public static string Describe(MuntReturnCode code)
        {
            switch (code)
            {
                case MuntReturnCode.Ok: return "OK.";
                case MuntReturnCode.AddedControlRom: return "Added the control ROM.";
                case MuntReturnCode.AddedPcmRom: return "Added the PCM ROM.";
                case MuntReturnCode.AddedPartialControlRom: return "This is one half of a split control ROM; merge both halves into one file.";
                case MuntReturnCode.AddedPartialPcmRom: return "This is one half of a split PCM ROM; merge both halves into one file.";
                case MuntReturnCode.RomNotIdentified: return "Not a ROM image libmt32emu recognises (unknown SHA-1). Check it is an unmodified MT-32/CM-32L dump.";
                case MuntReturnCode.FileNotFound: return "File not found.";
                case MuntReturnCode.FileNotLoaded: return "The file could not be read.";
                case MuntReturnCode.MissingRoms: return "A control ROM and a PCM ROM are both required.";
                case MuntReturnCode.NotOpened: return "The emulator is not open.";
                case MuntReturnCode.QueueFull: return "The MIDI event queue is full.";
                case MuntReturnCode.RomsNotPairable: return "The two ROM halves do not belong together.";
                case MuntReturnCode.MachineNotIdentified: return "Unknown machine ID.";
                default: return $"libmt32emu error {(int)code}.";
            }
        }

        // ---- Internals --------------------------------------------------------------------------------------

        internal static bool IsLoadError(Exception ex) =>
            ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is BadImageFormatException;

        internal static string DescribeLoadError(Exception ex)
        {
            if (ex is DllNotFoundException)
                return $"The native libmt32emu library ({ExpectedFileName}) was not found. Build it with " +
                       "Packages/com.stefanwebb.cadence.munt/Native~/build-libmt32emu.sh (or .ps1 on Windows); the Editor may need a restart afterwards.";
            if (ex is EntryPointNotFoundException)
                return $"The installed libmt32emu is missing a function the add-on needs ({ex.Message}); version {MinimumVersion} or later is required.";
            return $"libmt32emu could not be loaded: it was built for another CPU architecture ({ex.Message}).";
        }

        internal static bool TryReadRom(string path, out byte[] data, out MuntStatus status, out string error)
        {
            data = null;
            if (string.IsNullOrEmpty(path))
            {
                status = MuntStatus.RomMissing;
                error = "No ROM path is set.";
                return false;
            }
            try
            {
                if (!File.Exists(path))
                {
                    status = MuntStatus.RomMissing;
                    error = $"ROM file not found: {path}";
                    return false;
                }
                data = File.ReadAllBytes(path);
                status = MuntStatus.NotInitialized;
                error = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                status = MuntStatus.RomMissing;
                error = $"Could not read ROM file {path}: {ex.Message}";
                return false;
            }
        }

        /// <summary>A NUL-terminated UTF-8 copy of <paramref name="s"/>, or null for null.</summary>
        internal static byte[] ToCString(string s)
        {
            if (s == null) return null;
            var bytes = new byte[System.Text.Encoding.UTF8.GetByteCount(s) + 1];
            System.Text.Encoding.UTF8.GetBytes(s, 0, s.Length, bytes, 0);
            return bytes;
        }
    }
}
