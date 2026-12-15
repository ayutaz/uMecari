using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UMecari.Backend;
using UnityEditor;
using UnityEngine;

namespace UMecari.Editor
{
    /// <summary>
    /// Native library diagnostics shared by the uMecari editor windows:
    /// whether the default backend can be obtained, and which native binaries exist
    /// under <c>Runtime/Plugins/&lt;platform&gt;/</c>. The result is cached until Refresh.
    /// </summary>
    internal static class MecariNativeStatus
    {
        internal const string PackageName = "com.ayutaz.umecari";

        /// <summary>Platform folders under Runtime/Plugins (see CONTRACT.md "Native").</summary>
        internal static readonly string[] PlatformDirs =
        {
            "Windows/x86_64",
            "Linux/x86_64",
            "macOS",
            "Android/arm64-v8a",
            "iOS",
            "WebGL",
        };

        internal sealed class PlatformBinaries
        {
            public string Platform;
            public string Directory;
            public bool DirectoryExists;
            public List<string> Files = new List<string>();
        }

        internal sealed class Snapshot
        {
            public bool Loaded;
            public string BackendName;
            public bool IsRealInference;
            public uint AbiVersion;
            public string BuildInfoJson;
            public string Error;
            public string PackagePath;
            public List<PlatformBinaries> Binaries = new List<PlatformBinaries>();
            public DateTime CheckedAt;
        }

        static Snapshot s_snapshot;
        static bool s_foldout = true;
        static bool s_buildInfoFoldout;
        static Vector2 s_buildInfoScroll;

        /// <summary>Cached snapshot; computed on first access.</summary>
        public static Snapshot Current => s_snapshot ??= Compute();

        /// <summary>
        /// Recomputes the snapshot. A failed library load (not found / wrong format / missing
        /// entry point) is retried, because <see cref="UMecari.Interop.NativeBackend"/> does not
        /// cache those failures: after installing the plugin, Refresh shows the loaded library.
        /// An ABI mismatch of an already loaded library stays until the editor restarts.
        /// </summary>
        public static Snapshot Refresh()
        {
            s_snapshot = Compute();
            return s_snapshot;
        }

        [MenuItem("Tools/uMecari/Native Status")]
        static void LogToConsole()
        {
            var s = Refresh();
            Debug.Log(FormatReport(s));
        }

        // ------------------------------------------------------------------ backend

        /// <summary>
        /// The only place that touches backend selection: the backend used when
        /// <c>MecariSettings.Backend</c> is null (<see cref="MecariBackends.Default"/>; it never
        /// selects MockBackend implicitly, only via an explicit test Override). For the native
        /// backend the library load + ABI check is forced here so failures surface as exceptions.
        /// </summary>
        static IMecariBackend GetDefaultBackend()
        {
            var backend = MecariBackends.Default;
            if (backend is UMecari.Interop.NativeBackend native)
            {
                native.EnsureLoaded();
            }
            return backend;
        }

        static Snapshot Compute()
        {
            var s = new Snapshot { CheckedAt = DateTime.Now };
            try
            {
                var backend = GetDefaultBackend();
                if (backend == null)
                {
                    s.Error = "No default backend is available.";
                }
                else
                {
                    s.BackendName = backend.Name;
                    s.IsRealInference = backend.IsRealInference;
                    s.AbiVersion = backend.AbiVersion;
                    s.BuildInfoJson = backend.BuildInfoJson;
                    s.Loaded = true;
                }
            }
            catch (Exception e)
            {
                var inner = MecariEditorModels.Unwrap(e);
                switch (inner)
                {
                    case MecariNativeException ne:
                        s.Error = $"Native library error ({ne.Status}): {ne.Message}";
                        break;
                    case DllNotFoundException _:
                        s.Error = $"Native library not found: {inner.Message}";
                        break;
                    case EntryPointNotFoundException _:
                        s.Error = $"Native entry point missing (wrong library version?): {inner.Message}";
                        break;
                    case BadImageFormatException _:
                        s.Error = $"Native library has the wrong architecture/format: {inner.Message}";
                        break;
                    default:
                        s.Error = MecariEditorModels.Describe(inner);
                        break;
                }
            }

            s.PackagePath = ResolvePackagePath();
            foreach (var platform in PlatformDirs)
            {
                var entry = new PlatformBinaries
                {
                    Platform = platform,
                    Directory = Path.Combine(s.PackagePath, "Runtime", "Plugins", platform.Replace('/', Path.DirectorySeparatorChar)),
                };
                try
                {
                    entry.DirectoryExists = Directory.Exists(entry.Directory);
                    if (entry.DirectoryExists)
                    {
                        foreach (var path in Directory.GetFileSystemEntries(entry.Directory))
                        {
                            var name = Path.GetFileName(path);
                            if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
                            if (name.StartsWith(".", StringComparison.Ordinal)) continue;
                            // Bundles/frameworks on macOS/iOS are directories.
                            entry.Files.Add(Directory.Exists(path) ? name + "/" : name);
                        }
                        entry.Files.Sort(StringComparer.Ordinal);
                    }
                }
                catch (Exception e)
                {
                    entry.Files.Add("<error: " + e.Message + ">");
                }
                s.Binaries.Add(entry);
            }
            return s;
        }

        internal static string ResolvePackagePath()
        {
            try
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(MecariNativeStatus).Assembly);
                if (info != null && !string.IsNullOrEmpty(info.resolvedPath))
                {
                    return info.resolvedPath;
                }
            }
            catch (Exception)
            {
                // Fall through to the conventional path.
            }
            return Path.GetFullPath(Path.Combine("Packages", PackageName));
        }

        internal static string FormatReport(Snapshot s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("[uMecari] Native status");
            if (s.Loaded)
            {
                sb.AppendLine($"  Backend: {s.BackendName} (real inference: {s.IsRealInference}, ABI v{s.AbiVersion})");
                sb.AppendLine($"  Build info: {s.BuildInfoJson}");
            }
            else
            {
                sb.AppendLine($"  Backend: NOT LOADED - {s.Error}");
            }
            sb.AppendLine($"  Package: {s.PackagePath}");
            foreach (var b in s.Binaries)
            {
                sb.Append("  Plugins/").Append(b.Platform).Append(": ");
                if (!b.DirectoryExists) sb.AppendLine("(missing folder)");
                else if (b.Files.Count == 0) sb.AppendLine("(empty)");
                else sb.AppendLine(string.Join(", ", b.Files));
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ GUI

        /// <summary>Draws the collapsible native status section (IMGUI).</summary>
        public static void DrawSection()
        {
            s_foldout = EditorGUILayout.Foldout(s_foldout, "Native library", true, EditorStyles.foldoutHeader);
            if (!s_foldout) return;

            var s = Current;
            using (new EditorGUI.IndentLevelScope())
            {
                if (s.Loaded)
                {
                    EditorGUILayout.LabelField("Backend", s.BackendName ?? "(null)");
                    EditorGUILayout.LabelField("Real inference", s.IsRealInference ? "Yes" : "No");
                    EditorGUILayout.LabelField("ABI version", s.AbiVersion.ToString());
                    if (!s.IsRealInference)
                    {
                        EditorGUILayout.HelpBox("The default backend does not perform real Mecari inference (test backend). Results are not real readings.", MessageType.Warning);
                    }
                    s_buildInfoFoldout = EditorGUILayout.Foldout(s_buildInfoFoldout, "Build info", true);
                    if (s_buildInfoFoldout)
                    {
                        s_buildInfoScroll = EditorGUILayout.BeginScrollView(s_buildInfoScroll, GUILayout.MaxHeight(80));
                        EditorGUILayout.SelectableLabel(s.BuildInfoJson ?? string.Empty, EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandHeight(true));
                        EditorGUILayout.EndScrollView();
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox("Native library not loaded: " + s.Error, MessageType.Error);
                }

                EditorGUILayout.LabelField("Plugins", EditorStyles.boldLabel);
                foreach (var b in s.Binaries)
                {
                    string files = !b.DirectoryExists ? "(missing folder)"
                        : b.Files.Count == 0 ? "(empty)"
                        : string.Join(", ", b.Files);
                    EditorGUILayout.LabelField(b.Platform, files);
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"Checked at {s.CheckedAt:HH:mm:ss}", EditorStyles.miniLabel);
                    if (GUILayout.Button("Refresh", GUILayout.Width(80)))
                    {
                        Refresh();
                    }
                    if (GUILayout.Button("Log", GUILayout.Width(50)))
                    {
                        Debug.Log(FormatReport(s));
                    }
                }
            }
        }
    }
}
