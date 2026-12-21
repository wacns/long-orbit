using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using LongOrbit.Client;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace LongOrbit.EditorTools
{
    /// <summary>
    /// Creates every asset the game needs (materials, UI panel, the one scene) from code, and
    /// builds the player. Nothing is hand-authored in the editor, so the project can be rebuilt
    /// from source:
    ///   Unity -batchmode -quit -projectPath . -executeMethod LongOrbit.EditorTools.LongOrbitBuild.SetupAndBuildWindows
    /// </summary>
    public static class LongOrbitBuild
    {
        private const string Root = "Assets/LongOrbit";
        private const string ScenePath = Root + "/Scenes/Main.unity";

        /// <summary>
        /// Reads the version from LongOrbit/VERSION (for example "0.2.0") and applies it to every
        /// platform. The Android version code and iOS build number are derived from it
        /// (major*10000 + minor*100 + patch), so every release is a higher number than the last.
        /// </summary>
        public static string ApplyVersion()
        {
            string file = Path.GetFullPath(Path.Combine(Application.dataPath, "../../VERSION"));
            if (!File.Exists(file)) throw new Exception("VERSION file not found at " + file);
            string version = File.ReadAllText(file).Trim();
            string[] parts = version.Split('.');
            int major, minor, patch;
            if (parts.Length != 3 || !int.TryParse(parts[0], out major) || !int.TryParse(parts[1], out minor) || !int.TryParse(parts[2], out patch)
                || minor > 99 || patch > 99)
                throw new Exception("VERSION must look like 1.2.3 with minor and patch below 100, got '" + version + "'.");
            int code = major * 10000 + minor * 100 + patch;
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = code;
            PlayerSettings.iOS.buildNumber = code.ToString();
            return version;
        }

        [MenuItem("LongOrbit/Setup Project")]
        public static void Setup()
        {
            Directory.CreateDirectory(Root + "/Materials");
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.Refresh();

            var toonShader = Shader.Find("LongOrbit/Toon");
            var unlitShader = Shader.Find("LongOrbit/Unlit");
            if (toonShader == null || unlitShader == null) throw new Exception("LongOrbit shaders were not found or failed to compile.");

            var planetShader = Shader.Find("LongOrbit/Planet");
            var atmosphereShader = Shader.Find("LongOrbit/Atmosphere");
            if (planetShader == null || atmosphereShader == null) throw new Exception("Planet shaders were not found or failed to compile.");
            var planet = MaterialAsset("Planet", planetShader);
            var atmosphere = MaterialAsset("Atmosphere", atmosphereShader);
            atmosphere.renderQueue = (int)RenderQueue.Transparent;

            var skyShader = Shader.Find("LongOrbit/Sky");
            var coronaShader = Shader.Find("LongOrbit/Corona");
            if (skyShader == null || coronaShader == null) throw new Exception("Sky or corona shader was not found or failed to compile.");
            // The sky draws first (Background queue) without depth, so everything else covers it.
            var sky = MaterialAsset("Sky", skyShader);
            sky.renderQueue = (int)RenderQueue.Background;
            var corona = MaterialAsset("Corona", coronaShader);
            corona.renderQueue = (int)RenderQueue.Transparent;

            var toon = MaterialAsset("Toon", toonShader);
            var solid = MaterialAsset("Solid", unlitShader);
            Blend(solid, BlendMode.One, BlendMode.Zero, true, CullMode.Back, (int)RenderQueue.Geometry);
            var additive = MaterialAsset("Additive", unlitShader);
            Blend(additive, BlendMode.One, BlendMode.One, false, CullMode.Off, (int)RenderQueue.Transparent);
            var alpha = MaterialAsset("Alpha", unlitShader);
            Blend(alpha, BlendMode.One, BlendMode.OneMinusSrcAlpha, false, CullMode.Off, (int)RenderQueue.Transparent);

            const string panelPath = Root + "/UI/LongOrbitPanel.asset";
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, panelPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "/UI/LongOrbitTheme.tss");
            if (panel.themeStyleSheet == null) throw new Exception("LongOrbitTheme.tss did not import as a theme.");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1080, 1920);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0f;   // portrait: scale with width
            // The Text size setting multiplies this at run time (Hud.Accessibility) and puts it back on exit.
            panel.scale = 1f;
            // Text settings stay at Unity's default (no PanelTextSettings asset). The HUD and the
            // loading screen draw text with the Standard text generator (TextGeneratorType.Standard,
            // set on their roots; the Advanced one scrambled text now and then), in the game's own
            // faces: HudFonts turns the shipped TTFs into runtime dynamic SDF font assets and
            // applies them inline (style.unityFontDefinition), so Release builds that skip Setup get
            // them too. Arabic shaping (M7) will need the Advanced generator: revisit then.
            panel.textSettings = null;
            // The generated panel textures (HudSkin: the 64 x 256 shimmer, the 256 x 32 bar fill)
            // join the dynamic atlas, so they batch with the rest of the HUD. The committed
            // LongOrbitPanel.asset carries the same value for builds that skip Setup.
            var atlas = panel.dynamicAtlasSettings;
            atlas.maxSubTextureSize = 256;
            panel.dynamicAtlasSettings = atlas;
            AssetDatabase.DeleteAsset(Root + "/UI/LongOrbitFont.asset");
            AssetDatabase.DeleteAsset(Root + "/UI/LongOrbitText.asset");
            EditorUtility.SetDirty(panel);

            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(Root + "/UI/LongOrbit.uss");
            if (style == null) throw new Exception("LongOrbit.uss did not import.");
            var postProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");

            // ---- the single scene
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.027f, 0.035f, 0.115f);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 1200f;
            cam.allowHDR = true;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;

            var volumeGo = new GameObject("Post Processing");
            var volume = volumeGo.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = postProfile;

            var uiGo = new GameObject("HUD");
            var document = uiGo.AddComponent<UIDocument>();
            document.panelSettings = panel;

            var eventGo = new GameObject("EventSystem");
            eventGo.AddComponent<EventSystem>();
            var module = eventGo.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();

            var appGo = new GameObject("Game");
            var app = appGo.AddComponent<GameApp>();
            app.Cam = cam;
            app.ToonMaterial = toon;
            app.PlanetMaterial = planet;
            app.AtmosphereMaterial = atmosphere;
            app.SolidMaterial = solid;
            app.AdditiveMaterial = additive;
            app.AlphaMaterial = alpha;
            app.SkyMaterial = sky;
            app.CoronaMaterial = corona;
            app.Document = document;
            app.Style = style;
            app.PostVolume = volume;
            // A copy of the splash logo is the loading screen's planet (see IconRenderer.LoadingLogoPath). It is a committed PNG; if it is
            // missing here (a first Setup on a machine that cannot render it) the loading screen
            // draws a plain ringed planet instead, and the next Setup picks the texture up.
            app.Logo = IconRenderer.SyncLoadingLogo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            // One render pipeline everywhere. The template also ships a "PC" pipeline with ambient
            // occlusion; the game never uses it, and leaving it referenced makes desktop builds log
            // a missing-resource error after the project has been built for a phone.
            var pipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            if (pipeline == null) throw new Exception("Mobile_RPAsset.asset not found.");
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int currentLevel = QualitySettings.GetQualityLevel();
            for (int level = 0; level < QualitySettings.names.Length; level++)
            {
                QualitySettings.SetQualityLevel(level, false);
                QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(currentLevel, false);

            PlayerSettings.companyName = "Long Orbit";
            PlayerSettings.productName = "Long Orbit";
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 960;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SplashScreen.showUnityLogo = true;
            IconRenderer.ApplyIcons();   // renders the icons only if a PNG is missing or -regenerate-icons is passed

            AssetDatabase.SaveAssets();
            Debug.Log("[LongOrbit] Setup complete: " + ScenePath);
        }

        private static Material MaterialAsset(string name, Shader shader)
        {
            string path = Root + "/Materials/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else mat.shader = shader;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void Blend(Material m, BlendMode src, BlendMode dst, bool zWrite, CullMode cull, int queue)
        {
            m.SetFloat("_SrcBlend", (float)src);
            m.SetFloat("_DstBlend", (float)dst);
            m.SetFloat("_ZWrite", zWrite ? 1f : 0f);
            m.SetFloat("_Cull", (float)cull);
            m.renderQueue = queue;
        }

        [MenuItem("LongOrbit/Build Windows")]
        public static void BuildWindows()
        {
            ApplyVersion();
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/Windows/LongOrbit.exe"));
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("Build failed: " + report.summary.result + ", errors: " + report.summary.totalErrors);
            Debug.Log("[LongOrbit] Build succeeded: " + output + " (" + (report.summary.totalSize / (1024 * 1024)) + " MB)");
        }

        // ------------------------------------------------------------------ Android

        private const string AndroidId = "com.wacns.longorbit";

        /// <summary>
        /// Builds an APK. Needs Unity's Android Build Support module. The SDK and JDK come from the
        /// Unity install when present; otherwise set LONGORBIT_ANDROID_SDK (and optionally
        /// LONGORBIT_ANDROID_NDK, LONGORBIT_JDK) to existing installs. Those paths are applied for
        /// this build only and the editor's previous settings are restored afterwards.
        ///
        /// Without an NDK only the Mono scripting backend can be used, which Android supports for
        /// 32-bit ARM only. That APK runs on most phones but not on 64-bit-only devices and is not
        /// accepted by Google Play. With an NDK the build uses IL2CPP for ARM64.
        /// </summary>
        [MenuItem("LongOrbit/Build Android (APK)")]
        public static void BuildAndroid()
        {
            BuildAndroidPlayer("LongOrbit.apk", false, null);
        }

        // ------------------------------------------------------------------ Android App Bundle, release-signed (v0.29.1)

        // The only places the signing secrets come from. They are never logged, never written to a
        // file and never kept: no keystore and no password enters the repository.
        private const string KeystorePathVar = "LONGORBIT_KEYSTORE_PATH";
        private const string KeystorePassVar = "LONGORBIT_KEYSTORE_PASS";
        private const string KeyAliasVar = "LONGORBIT_KEY_ALIAS";
        private const string KeyPassVar = "LONGORBIT_KEY_PASS";

        /// <summary>
        /// Builds a release-signed Android App Bundle (Build/Android/LongOrbit.aab) for the Play
        /// Console's internal testing track. The keystore and its passwords are read only from the
        /// environment variables LONGORBIT_KEYSTORE_PATH, LONGORBIT_KEYSTORE_PASS, LONGORBIT_KEY_ALIAS
        /// and LONGORBIT_KEY_PASS; it refuses to start (naming the missing variables, never their
        /// values) when any is unset or the keystore file does not exist. The tool paths, the
        /// version and the backend are set up exactly as for the APK (BuildAndroid), and like the APK
        /// it needs Unity launched with TEMP and TMP outside AppData\Local\Temp (the Gradle loopback
        /// issue). A bundle for Google Play must be 64-bit, so it also refuses to build without an NDK
        /// (IL2CPP ARM64).
        ///
        /// The signing settings and the bundle switch are set for this build only and every previous
        /// value is put back afterwards, the passwords blanked, whatever happens. Nothing is saved to
        /// disk while they are set (no AssetDatabase.SaveAssets here).
        /// </summary>
        [MenuItem("LongOrbit/Build Android AAB (signed)")]
        public static void BuildAndroidAab()
        {
            var missing = new System.Collections.Generic.List<string>();
            string keystore = SigningVariable(KeystorePathVar, missing);
            string keystorePass = SigningVariable(KeystorePassVar, missing);
            string alias = SigningVariable(KeyAliasVar, missing);
            string keyPass = SigningVariable(KeyPassVar, missing);
            if (missing.Count > 0)
                throw new Exception("The signed Android bundle needs these environment variables, which are not set: " + string.Join(", ", missing.ToArray())
                                    + ". Set all four (" + KeystorePathVar + ", " + KeystorePassVar + ", " + KeyAliasVar + ", " + KeyPassVar + ") and run it again.");
            if (!File.Exists(keystore))
                throw new Exception("The keystore file named by " + KeystorePathVar + " does not exist.");

            BuildAndroidPlayer("LongOrbit.aab", true, restore =>
            {
                bool customBefore = PlayerSettings.Android.useCustomKeystore;
                string keystoreBefore = PlayerSettings.Android.keystoreName;
                string aliasBefore = PlayerSettings.Android.keyaliasName;
                restore.Add(() =>
                {
                    PlayerSettings.Android.keystorePass = "";
                    PlayerSettings.Android.keyaliasPass = "";
                    PlayerSettings.Android.keystoreName = keystoreBefore;
                    PlayerSettings.Android.keyaliasName = aliasBefore;
                    PlayerSettings.Android.useCustomKeystore = customBefore;
                });
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystore;
                PlayerSettings.Android.keystorePass = keystorePass;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keyaliasPass = keyPass;
            });
        }

        /// <summary>An environment variable for the signed build, or null (and its name added to <paramref name="missing"/>) when it is unset or empty.</summary>
        private static string SigningVariable(string name, System.Collections.Generic.List<string> missing)
        {
            string value = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(value)) return value;
            missing.Add(name);
            return null;
        }

        /// <summary>
        /// Builds an APK. Needs Unity's Android Build Support module. The SDK and JDK come from the
        /// Unity install when present; otherwise set LONGORBIT_ANDROID_SDK (and optionally
        /// LONGORBIT_ANDROID_NDK, LONGORBIT_JDK) to existing installs. Those paths are applied for
        /// this build only and the editor's previous settings are restored afterwards.
        ///
        /// Without an NDK only the Mono scripting backend can be used, which Android supports for
        /// 32-bit ARM only. That APK runs on most phones but not on 64-bit-only devices and is not
        /// accepted by Google Play. With an NDK the build uses IL2CPP for ARM64.
        ///
        /// <paramref name="appBundle"/> builds an Android App Bundle instead (IL2CPP ARM64 only), with
        /// the bundle switch put back afterwards; <paramref name="signing"/>, when given, sets the
        /// signing for the build and adds the actions that undo it to the list it is handed.
        /// </summary>
        private static void BuildAndroidPlayer(string fileName, bool appBundle, Action<System.Collections.Generic.List<Action>> signing)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new Exception("Android Build Support is not installed for this editor.");
            // v0.32.0: the save must stay in Android's Auto Backup (before anything is changed for the build).
            CheckAndroidBackupAllowed();

            string sdk = Environment.GetEnvironmentVariable("LONGORBIT_ANDROID_SDK");
            string ndk = Environment.GetEnvironmentVariable("LONGORBIT_ANDROID_NDK");
            string jdk = Environment.GetEnvironmentVariable("LONGORBIT_JDK");
            var restore = new System.Collections.Generic.List<Action>();
            try
            {
                OverrideExternalTool("sdkRootPath", sdk, restore);
                OverrideExternalTool("ndkRootPath", ndk, restore);
                OverrideExternalTool("jdkRootPath", jdk, restore);

                bool haveNdk = !string.IsNullOrEmpty(ReadExternalTool("ndkRootPath")) && Directory.Exists(ReadExternalTool("ndkRootPath"));
                if (appBundle && !haveNdk)
                    throw new Exception("An Android App Bundle for Google Play must be 64-bit (IL2CPP ARM64), which needs the NDK: install Unity's NDK module or set LONGORBIT_ANDROID_NDK.");
                // Gradle's JDK cannot open its loopback socket in the virtualised AppData temp folder
                // when Unity is started from some shells: start Unity with TEMP and TMP set elsewhere.
                string temp = Path.GetTempPath();
                if (temp.IndexOf("AppData" + Path.DirectorySeparatorChar + "Local" + Path.DirectorySeparatorChar + "Temp", StringComparison.OrdinalIgnoreCase) >= 0)
                    Debug.LogWarning("[LongOrbit] Android build: TEMP is under AppData\\Local\\Temp. If Gradle fails with \"Unable to establish loopback connection\", start Unity with TEMP and TMP set to a folder outside AppData.");

                var android = UnityEditor.Build.NamedBuildTarget.Android;
                PlayerSettings.SetApplicationIdentifier(android, AndroidId);
                ApplyVersion();
                PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
                if (haveNdk)
                {
                    PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                }
                else
                {
                    PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.Mono2x);
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7;
                }
                if (appBundle)
                {
                    bool bundleBefore = EditorUserBuildSettings.buildAppBundle;
                    restore.Add(() => EditorUserBuildSettings.buildAppBundle = bundleBefore);
                    EditorUserBuildSettings.buildAppBundle = true;
                }
                else EditorUserBuildSettings.buildAppBundle = false;
                if (signing != null) signing(restore);
                Debug.Log("[LongOrbit] Android build" + (appBundle ? " (App Bundle" + (signing != null ? ", release-signed" : "") + ")" : "") + ": backend="
                          + (haveNdk ? "IL2CPP arm64" : "Mono armv7 (no NDK found)") + ", sdk=" + ReadExternalTool("sdkRootPath") + ", jdk=" + ReadExternalTool("jdkRootPath"));

                string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/Android/" + fileName));
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var options = new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = output,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None,
                };
                var report = BuildPipeline.BuildPlayer(options);
                if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    throw new Exception("Android build failed: " + report.summary.result + ", errors: " + report.summary.totalErrors);
                Debug.Log("[LongOrbit] Android build succeeded: " + output + " (" + (report.summary.totalSize / (1024 * 1024)) + " MB)");
            }
            finally
            {
                // Last in, first out: the signing goes before the bundle switch and the tool paths.
                for (int i = restore.Count - 1; i >= 0; i--) restore[i]();
            }
        }

        // ------------------------------------------------------------------ Android backups (v0.32.0)

        /// <summary>
        /// The save (longorbit_save_v1.json, with its .bak and .tmp, in Application.persistentDataPath,
        /// which is the app's files/ folder on Android) is covered by Android's Auto Backup only while
        /// the app allows backups: android:allowBackup is true by default, and neither Unity's
        /// generated manifests nor this project set it. Every Android build (the APK and the signed
        /// bundle) first scans the project's own manifests (every AndroidManifest.xml under a
        /// Plugins/Android folder or inside a *.androidlib folder in Assets) and fails with a
        /// BuildFailedException naming each one that sets allowBackup (under any namespace prefix) to
        /// "false". AndroidBackupGradleCheck (below) checks the generated launcher and
        /// unityLibrary manifests the same way. iOS keeps the save in Documents/, which the device
        /// backup covers; nothing there turns it off.
        /// </summary>
        public static void CheckAndroidBackupAllowed()
        {
            var blocking = new List<string>();
            foreach (string manifest in ProjectAndroidManifests(Application.dataPath))
                if (DisablesBackup(manifest)) blocking.Add(manifest);
            if (blocking.Count > 0) throw new BuildFailedException(BackupMessage(blocking));
        }

        /// <summary>Every AndroidManifest.xml under <paramref name="assetsDir"/> that Unity merges into an Android build: under a Plugins/Android folder or inside a *.androidlib folder.</summary>
        public static List<string> ProjectAndroidManifests(string assetsDir)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(assetsDir) || !Directory.Exists(assetsDir)) return found;
            foreach (string file in Directory.GetFiles(assetsDir, "AndroidManifest.xml", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\', '/');
                if (path.IndexOf("/Plugins/Android/", StringComparison.OrdinalIgnoreCase) >= 0 || path.IndexOf(".androidlib/", StringComparison.OrdinalIgnoreCase) >= 0)
                    found.Add(file);
            }
            return found;
        }

        /// <summary>
        /// True when the manifest at <paramref name="path"/> sets allowBackup to "false" on any element,
        /// whatever its namespace prefix (android:allowBackup, a:allowBackup). Read as XML, so a
        /// commented-out attribute does not count; a file that is not well-formed XML is searched as
        /// text instead (comments removed first). A missing file sets nothing.
        /// </summary>
        public static bool DisablesBackup(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            string text = File.ReadAllText(path);
            try
            {
                var doc = new XmlDocument { XmlResolver = null };
                doc.LoadXml(text);
                foreach (XmlNode node in doc.SelectNodes("//*"))
                {
                    if (node.Attributes == null) continue;
                    foreach (XmlAttribute attribute in node.Attributes)
                        if (attribute.LocalName == "allowBackup" && string.Equals(attribute.Value.Trim(), "false", StringComparison.OrdinalIgnoreCase)) return true;
                }
                return false;
            }
            catch (XmlException)
            {
                string bare = Regex.Replace(text, "<!--.*?-->", "", RegexOptions.Singleline);
                return Regex.IsMatch(bare, "(^|[\\s:])allowBackup\\s*=\\s*[\"']\\s*false\\s*[\"']", RegexOptions.IgnoreCase);
            }
        }

        internal static string BackupMessage(List<string> manifests)
        {
            return "Android build stopped: " + string.Join(", ", manifests.ToArray()) + (manifests.Count == 1 ? " sets" : " set")
                   + " allowBackup=\"false\". That takes the save (Application.persistentDataPath) out of Android's Auto Backup, so a player"
                   + " who changes or resets a phone would lose the game. Remove the attribute (the default is true) and build again.";
        }

        /// <summary>The generated unityLibrary and launcher manifests of the Gradle project whose unityLibrary module is <paramref name="unityLibraryDir"/>.</summary>
        public static string[] GeneratedManifests(string unityLibraryDir)
        {
            if (string.IsNullOrEmpty(unityLibraryDir)) return new string[0];
            string root = Path.GetDirectoryName(Path.GetFullPath(unityLibraryDir).TrimEnd('\\', '/'));
            return new[]
            {
                Path.Combine(unityLibraryDir, "src", "main", "AndroidManifest.xml"),
                Path.Combine(root ?? unityLibraryDir, "launcher", "src", "main", "AndroidManifest.xml"),
            };
        }

        // UnityEditor.Android.AndroidExternalToolsSettings only exists when the Android module is
        // installed, so it is reached by reflection to keep this file compiling without it.
        private static Type ExternalTools()
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var type = assembly.GetType("UnityEditor.Android.AndroidExternalToolsSettings");
                if (type != null) return type;
            }
            return null;
        }

        private static string ReadExternalTool(string property)
        {
            var type = ExternalTools();
            var info = type != null ? type.GetProperty(property) : null;
            return info != null ? info.GetValue(null) as string : null;
        }

        private static void OverrideExternalTool(string property, string value, System.Collections.Generic.List<Action> restore)
        {
            if (string.IsNullOrEmpty(value)) return;
            var type = ExternalTools();
            var info = type != null ? type.GetProperty(property) : null;
            if (info == null) throw new Exception("Cannot set Android tool path '" + property + "' on this Unity version.");
            string previous = info.GetValue(null) as string;
            info.SetValue(null, value);
            restore.Add(() => info.SetValue(null, previous));
        }

        /// <summary>Batch entry point for Android. Exits with a non-zero code on any failure.</summary>
        public static void SetupAndBuildAndroid()
        {
            try
            {
                Setup();
                BuildAndroid();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[LongOrbit] " + e);
                EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------ iOS

        /// <summary>
        /// Exports an Xcode project. Unity can do this on Windows; compiling it needs macOS, which
        /// the "iOS unsigned IPA" GitHub workflow provides. Signing is switched off: the result is
        /// an unsigned .ipa that has to be signed by whatever tool installs it on a device.
        /// </summary>
        [MenuItem("LongOrbit/Export iOS Xcode Project")]
        public static void BuildIOS()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
                throw new Exception("iOS Build Support is not installed for this editor.");

            var ios = UnityEditor.Build.NamedBuildTarget.iOS;
            PlayerSettings.SetApplicationIdentifier(ios, AndroidId);
            ApplyVersion();
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.appleEnableAutomaticSigning = false;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;

            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/iOS/Xcode"));
            if (Directory.Exists(output)) Directory.Delete(output, true);
            Directory.CreateDirectory(output);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                throw new Exception("iOS export failed: " + report.summary.result + ", errors: " + report.summary.totalErrors);
            Debug.Log("[LongOrbit] iOS Xcode project exported: " + output);
        }

        /// <summary>Batch entry point for the iOS export. Exits with a non-zero code on any failure.</summary>
        public static void SetupAndBuildIOS()
        {
            try
            {
                Setup();
                BuildIOS();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[LongOrbit] " + e);
                EditorApplication.Exit(1);
            }
        }

        // Release entry points build from the committed scene and assets without regenerating them,
        // so a release build leaves the working tree as it found it.
        public static void ReleaseWindows() { Batch(BuildWindows); }
        public static void ReleaseAndroid() { Batch(BuildAndroid); }
        /// <summary>The signed App Bundle in batch mode (the four signing variables must be set in Unity's environment).</summary>
        public static void ReleaseAndroidAab() { Batch(BuildAndroidAab); }
        public static void ReleaseIOS() { Batch(BuildIOS); }

        private static void Batch(Action build)
        {
            try
            {
                IconRenderer.AssignIcons();   // never renders; a no-op once ProjectSettings has the icons
                build();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[LongOrbit] " + e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Entry point for batch mode. Exits with a non-zero code on any failure.</summary>
        public static void SetupAndBuildWindows()
        {
            try
            {
                Setup();
                BuildWindows();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogError("[LongOrbit] " + e);
                EditorApplication.Exit(1);
            }
        }
    }

    /// <summary>
    /// The same check on the Gradle project Unity generates for every Android build: the
    /// unityLibrary manifest and the launcher manifest beside it (LongOrbitBuild.CheckAndroidBackupAllowed
    /// checks the project's own manifests before the build starts). A manifest that sets
    /// allowBackup to "false" fails the build (BuildFailedException).
    /// </summary>
    public sealed class AndroidBackupGradleCheck : UnityEditor.Android.IPostGenerateGradleAndroidProject
    {
        public int callbackOrder { get { return 0; } }

        /// <param name="path">The unityLibrary module of the generated Gradle project.</param>
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var blocking = new List<string>();
            foreach (string manifest in LongOrbitBuild.GeneratedManifests(path))
                if (LongOrbitBuild.DisablesBackup(manifest)) blocking.Add(manifest);
            if (blocking.Count > 0) throw new BuildFailedException(LongOrbitBuild.BackupMessage(blocking));
        }
    }
}
