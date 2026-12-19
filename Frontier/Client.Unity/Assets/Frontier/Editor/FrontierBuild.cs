using System;
using System.IO;
using Frontier.Client;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Frontier.EditorTools
{
    /// <summary>
    /// Creates every asset the game needs (materials, UI panel, the one scene) from code, and
    /// builds the player. Nothing is hand-authored in the editor, so the project can be rebuilt
    /// from source:
    ///   Unity -batchmode -quit -projectPath . -executeMethod Frontier.EditorTools.FrontierBuild.SetupAndBuildWindows
    /// </summary>
    public static class FrontierBuild
    {
        private const string Root = "Assets/Frontier";
        private const string ScenePath = Root + "/Scenes/Main.unity";

        [MenuItem("Frontier/Setup Project")]
        public static void Setup()
        {
            Directory.CreateDirectory(Root + "/Materials");
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.Refresh();

            var toonShader = Shader.Find("Frontier/Toon");
            var unlitShader = Shader.Find("Frontier/Unlit");
            if (toonShader == null || unlitShader == null) throw new Exception("Frontier shaders were not found or failed to compile.");

            var planetShader = Shader.Find("Frontier/Planet");
            var atmosphereShader = Shader.Find("Frontier/Atmosphere");
            if (planetShader == null || atmosphereShader == null) throw new Exception("Planet shaders were not found or failed to compile.");
            var planet = MaterialAsset("Planet", planetShader);
            var atmosphere = MaterialAsset("Atmosphere", atmosphereShader);
            atmosphere.renderQueue = (int)RenderQueue.Transparent;

            var toon = MaterialAsset("Toon", toonShader);
            var solid = MaterialAsset("Solid", unlitShader);
            Blend(solid, BlendMode.One, BlendMode.Zero, true, CullMode.Back, (int)RenderQueue.Geometry);
            var additive = MaterialAsset("Additive", unlitShader);
            Blend(additive, BlendMode.One, BlendMode.One, false, CullMode.Off, (int)RenderQueue.Transparent);
            var alpha = MaterialAsset("Alpha", unlitShader);
            Blend(alpha, BlendMode.One, BlendMode.OneMinusSrcAlpha, false, CullMode.Off, (int)RenderQueue.Transparent);

            const string panelPath = Root + "/UI/FrontierPanel.asset";
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            if (panel == null)
            {
                panel = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(panel, panelPath);
            }
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "/UI/FrontierTheme.tss");
            if (panel.themeStyleSheet == null) throw new Exception("FrontierTheme.tss did not import as a theme.");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1080, 1920);
            panel.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panel.match = 0f;   // portrait: scale with width
            // Text settings stay at Unity's default. This version draws HUD text with the Advanced
            // Text Generator, which needs a dynamic font (a pre-baked static atlas is rejected) and
            // is also what Arabic shaping will need in M7.
            panel.textSettings = null;
            AssetDatabase.DeleteAsset(Root + "/UI/FrontierFont.asset");
            AssetDatabase.DeleteAsset(Root + "/UI/FrontierText.asset");
            EditorUtility.SetDirty(panel);

            var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(Root + "/UI/Frontier.uss");
            if (style == null) throw new Exception("Frontier.uss did not import.");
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
            app.Document = document;
            app.Style = style;
            app.PostVolume = volume;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.companyName = "Frontier Prototype";
            PlayerSettings.productName = "Project Frontier";
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 960;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.SplashScreen.showUnityLogo = true;

            AssetDatabase.SaveAssets();
            Debug.Log("[Frontier] Setup complete: " + ScenePath);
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

        [MenuItem("Frontier/Build Windows")]
        public static void BuildWindows()
        {
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Build/Windows/ProjectFrontier.exe"));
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
            Debug.Log("[Frontier] Build succeeded: " + output + " (" + (report.summary.totalSize / (1024 * 1024)) + " MB)");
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
                Debug.LogError("[Frontier] " + e);
                EditorApplication.Exit(1);
            }
        }
    }
}
