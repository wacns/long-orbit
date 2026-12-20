using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LongOrbit.EditorTools
{
    /// <summary>
    /// "LongOrbit/Pack Art": rebuilds the shipped detail layers, credits.json and
    /// THIRD_PARTY_NOTICES.md from the downloaded sources. The packing itself is
    /// LongOrbit/tools/pack_art.py (Python 3 with Pillow), which made the committed files, so the
    /// menu and the command line give byte-identical output. Run LongOrbit/tools/fetch_art.py first
    /// if Art/Source~ is empty. Never part of Setup or a release build: run it by hand when the art
    /// changes, then commit the PNGs (their .meta files stay as they are).
    ///
    /// Batch: Unity.exe -batchmode -quit -projectPath ... -executeMethod LongOrbit.EditorTools.ArtPack.PackAll
    /// </summary>
    public static class ArtPack
    {
        [MenuItem("LongOrbit/Pack Art")]
        public static void PackMenu()
        {
            if (Pack()) EditorUtility.DisplayDialog("Pack Art", "The detail layers, credits.json and THIRD_PARTY_NOTICES.md are up to date.", "OK");
            else EditorUtility.DisplayDialog("Pack Art", "Packing failed; see the Console.", "OK");
        }

        /// <summary>Batch entry point: exits with 1 if packing failed.</summary>
        public static void PackAll()
        {
            bool ok = Pack();
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        private static bool Pack()
        {
            // Application.dataPath is .../LongOrbit/Client.Unity/Assets; the tools are in .../LongOrbit/tools.
            string longOrbit = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string script = Path.Combine(longOrbit, "tools", "pack_art.py");
            if (!File.Exists(script))
            {
                Debug.LogError("[LongOrbit] Pack Art: " + script + " not found");
                return false;
            }
            var info = new ProcessStartInfo
            {
                FileName = Application.platform == RuntimePlatform.WindowsEditor ? "python" : "python3",
                Arguments = "-I \"" + script + "\"",
                WorkingDirectory = longOrbit,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            try
            {
                using (var process = Process.Start(info))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    string errors = process.StandardError.ReadToEnd();
                    process.WaitForExit();
                    if (output.Length > 0) Debug.Log("[LongOrbit] Pack Art:\n" + output);
                    if (process.ExitCode != 0)
                    {
                        Debug.LogError("[LongOrbit] Pack Art failed (exit " + process.ExitCode + "):\n" + errors);
                        return false;
                    }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogError("[LongOrbit] Pack Art: could not run Python 3 with Pillow: " + e.Message);
                return false;
            }
            AssetDatabase.Refresh();
            return true;
        }
    }
}
