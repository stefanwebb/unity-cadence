// Copyright (c) 2026 Stefan Webb. MIT License; see LICENSE.md in the package root.

using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace StefanWebb.Cadence.Munt.Editor
{
    /// <summary>
    /// Inspector for <see cref="MuntSynthesizerAsset"/>: the settings, whether the native library loads, what each ROM
    /// file is, a test-open button, build and licensing help, and the live status of the synth in Play mode.
    /// </summary>
    [CustomEditor(typeof(MuntSynthesizerAsset))]
    public sealed class MuntSynthesizerAssetEditor : UnityEditor.Editor
    {
        private struct RomCheck
        {
            public string Path;
            public DateTime WriteTime;
            public long Size;
            public bool Exists;
            public MuntReturnCode Code;
            public MuntRomInfo Info;
            public string Error;
        }

        private bool _libraryChecked, _libraryOk;
        private string _libraryVersion, _libraryError;
        private RomCheck _control, _pcm;
        private string _testMessage;
        private MessageType _testMessageType;
        private bool _showHelp;

        private const string BuildHelp =
            "libmt32emu is not included. Build it once per platform from a terminal in the package folder:\n" +
            "  macOS / Linux:  Native~/build-libmt32emu.sh   (add --universal on macOS for arm64 + x86_64)\n" +
            "  Windows:        powershell -File Native~\\build-libmt32emu.ps1\n" +
            "Needs git, CMake and a C++ compiler. The library lands in Plugins/<platform>/. Restart the Editor if it had already tried to load the library.";

        private const string LicenseHelp =
            "libmt32emu is LGPL-2.1-or-later. When you ship a game with it: keep it a separate dynamic library, include the LGPL text and " +
            "Munt's copyright notice, provide (or offer) its source, and let players replace it. MT-32 ROMs are Roland's copyrighted data: " +
            "don't ship them; players supply dumps of hardware they own. See THIRD-PARTY-NOTICES.md (not legal advice).";

        /// <inheritdoc />
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        /// <inheritdoc />
        public override void OnInspectorGUI()
        {
            var asset = (MuntSynthesizerAsset)target;
            DrawLibraryStatus();
            EditorGUILayout.Space();

            serializedObject.Update();
            DrawRomField(serializedObject.FindProperty(nameof(MuntSynthesizerAsset.controlRomPath)), "Control ROM", ref _control, wantControl: true);
            DrawRomField(serializedObject.FindProperty(nameof(MuntSynthesizerAsset.pcmRomPath)), "PCM ROM", ref _pcm, wantControl: false);
            DrawPropertiesExcluding(serializedObject, "m_Script", nameof(MuntSynthesizerAsset.controlRomPath), nameof(MuntSynthesizerAsset.pcmRomPath));
            serializedObject.ApplyModifiedProperties();

            EditorGUILayout.Space();
            using (new EditorGUI.DisabledScope(!_libraryOk))
            {
                if (GUILayout.Button("Test: open synth"))
                {
                    var rc = MuntLibrary.TestOpen(asset.ResolvedControlRomPath, asset.ResolvedPcmRomPath, out var message);
                    _testMessage = $"[{rc} ({(int)rc})] {message}";
                    _testMessageType = rc == MuntReturnCode.Ok ? MessageType.Info : MessageType.Error;
                }
            }
            if (!string.IsNullOrEmpty(_testMessage)) EditorGUILayout.HelpBox(_testMessage, _testMessageType);

            if (Application.isPlaying) DrawLiveStatus(asset);

            EditorGUILayout.Space();
            _showHelp = EditorGUILayout.Foldout(_showHelp, "Building libmt32emu and licensing", true);
            if (_showHelp)
            {
                EditorGUILayout.HelpBox(BuildHelp, MessageType.None);
                EditorGUILayout.HelpBox(LicenseHelp, MessageType.Warning);
            }
            else if (!_libraryOk)
            {
                EditorGUILayout.HelpBox(LicenseHelp, MessageType.None);
            }
        }

        private void DrawLibraryStatus()
        {
            if (!_libraryChecked) CheckLibrary();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("libmt32emu", _libraryOk ? $"Found, version {_libraryVersion}" : "Not available");
                if (GUILayout.Button("Re-check", GUILayout.Width(80)))
                {
                    CheckLibrary();
                    _control.Path = _pcm.Path = null;
                }
            }
            if (!_libraryOk)
            {
                EditorGUILayout.HelpBox(_libraryError, MessageType.Warning);
                EditorGUILayout.HelpBox(BuildHelp, MessageType.Info);
            }
        }

        private void CheckLibrary()
        {
            _libraryChecked = true;
            _libraryOk = MuntLibrary.TryGetVersion(out _libraryVersion, out _libraryError);
        }

        private void DrawRomField(SerializedProperty property, string label, ref RomCheck check, bool wantControl)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(property, new GUIContent(label, property.tooltip));
                if (GUILayout.Button("Browse…", GUILayout.Width(70)))
                {
                    var current = MuntSynthesizerAsset.ResolveRomPath(property.stringValue);
                    var dir = string.IsNullOrEmpty(current) ? Application.streamingAssetsPath : Path.GetDirectoryName(current);
                    var picked = EditorUtility.OpenFilePanel($"Choose the {label} image", dir, "");
                    if (!string.IsNullOrEmpty(picked))
                    {
                        property.stringValue = MakeRelativeToStreamingAssets(picked);
                        property.serializedObject.ApplyModifiedProperties();
                        GUI.FocusControl(null); // a focused text field would keep showing the old path
                    }
                    // The modal dialog invalidated this event's layout, and drawing on would throw before the change is
                    // applied (losing it). Stop here; the next repaint draws the new value.
                    GUIUtility.ExitGUI();
                }
            }

            var resolved = MuntSynthesizerAsset.ResolveRomPath(property.stringValue);
            Refresh(ref check, resolved);
            using (new EditorGUI.IndentLevelScope())
            {
                if (string.IsNullOrEmpty(resolved))
                    EditorGUILayout.HelpBox("No path set.", MessageType.Warning);
                else if (!check.Exists)
                    EditorGUILayout.HelpBox($"Not found: {resolved}", MessageType.Warning);
                else if (!_libraryOk)
                    EditorGUILayout.LabelField(" ", $"Found ({check.Size / 1024} KB); build libmt32emu to identify it.", EditorStyles.miniLabel);
                else if (check.Code != MuntReturnCode.Ok)
                    EditorGUILayout.HelpBox($"{check.Code}: {check.Error}", MessageType.Error);
                else
                {
                    var isControl = check.Info.HasControlRom;
                    var id = isControl ? check.Info.ControlRomId : check.Info.PcmRomId;
                    var desc = isControl ? check.Info.ControlRomDescription : check.Info.PcmRomDescription;
                    EditorGUILayout.LabelField(" ", $"{desc} ({id})", EditorStyles.miniLabel);
                    if (isControl != wantControl)
                        EditorGUILayout.HelpBox($"This is a {(isControl ? "control" : "PCM")} ROM, not a {(wantControl ? "control" : "PCM")} ROM. " +
                                                "It will still load, but check the other field.", MessageType.Warning);
                }
            }
        }

        private void Refresh(ref RomCheck check, string path)
        {
            var exists = !string.IsNullOrEmpty(path) && File.Exists(path);
            var time = exists ? File.GetLastWriteTimeUtc(path) : default;
            if (check.Path == path && check.Exists == exists && check.WriteTime == time) return;

            check = new RomCheck { Path = path, Exists = exists, WriteTime = time, Code = MuntReturnCode.FileNotFound };
            if (!exists) return;
            check.Size = new FileInfo(path).Length;
            if (!_libraryOk) return;
            check.Code = MuntLibrary.IdentifyRomFile(path, out check.Info, out check.Error);
        }

        private static string MakeRelativeToStreamingAssets(string path)
        {
            var root = Path.GetFullPath(Application.streamingAssetsPath).Replace('\\', '/').TrimEnd('/') + "/";
            var full = Path.GetFullPath(path).Replace('\\', '/');
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : path;
        }

        private static void DrawLiveStatus(MuntSynthesizerAsset asset)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Live synthesizer", EditorStyles.boldLabel);
            var synth = asset.LastCreatedSynthesizer;
            if (synth == null)
            {
                EditorGUILayout.LabelField("No synthesizer has been created from this asset yet.", EditorStyles.miniLabel);
                return;
            }
            EditorGUILayout.LabelField("Status", synth.Status.ToString());
            if (!string.IsNullOrEmpty(synth.LastError))
                EditorGUILayout.HelpBox(synth.LastError, synth.IsReady ? MessageType.Warning : MessageType.Error);
            if (!synth.IsReady) return;

            if (synth.IsDisplaySupported)
            {
                var style = new GUIStyle(EditorStyles.textField) { font = EditorStyles.standardFont, fontSize = 14 };
                EditorGUILayout.LabelField("LCD", (synth.MidiMessageLed ? "● " : "○ ") + synth.DisplayText, style);
            }
            var mask = synth.ActivePartMask;
            var parts = new char[9];
            for (var i = 0; i < 9; i++) parts[i] = (mask & (1 << i)) != 0 ? (i < 8 ? (char)('1' + i) : 'R') : '·';
            EditorGUILayout.LabelField("Parts", new string(parts));
            EditorGUILayout.LabelField("Partials", $"{synth.ActiveVoiceCount} / {synth.PartialCount}");
            EditorGUILayout.LabelField("ROMs", synth.RomInfo.ToString(), EditorStyles.wordWrappedMiniLabel);
        }
    }
}
