using System;
using System.Collections.Generic;
using System.IO;
using LongOrbit.Client;
using LongOrbit.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LongOrbit.EditorTools
{
    /// <summary>
    /// Renders the app icon, the Android adaptive icon layers and the splash logo from the game's own
    /// procedural assets (LongOrbit/Planet, LongOrbit/Atmosphere, LongOrbit/Sky, LongOrbit/Toon and the
    /// MeshFactory meshes), so no image comes from outside the project. The scene is a ringed gas
    /// giant lit from the upper left, its atmosphere halo, a scout ship in orbit, on the indigo nebula.
    /// It is built in a preview scene, rendered off-screen through URP and saved as PNGs under
    /// Assets/LongOrbit/Icons. The PNGs are committed, so release builds (which skip Setup) have them.
    ///
    ///   Setup:   LongOrbitBuild.Setup -> ApplyIcons: renders only when a PNG is missing or Unity was
    ///            started with -regenerate-icons, then assigns them in PlayerSettings.
    ///   Release: LongOrbitBuild.Release* -> AssignIcons: never renders; writes PlayerSettings only
    ///            where they differ from the committed PNGs.
    ///   Batch:   Unity -batchmode -quit -projectPath . -executeMethod LongOrbit.EditorTools.IconRenderer.RenderAll
    ///
    /// Nothing here fails a build: without a GPU (-nographics), or if a render looks wrong, it logs a
    /// warning and keeps whatever icons are already there.
    /// </summary>
    public static class IconRenderer
    {
        public const string Folder = "Assets/LongOrbit/Icons";
        public const string IconPath = Folder + "/AppIcon_1024.png";
        public const string ForegroundPath = Folder + "/AppIcon_Foreground_432.png";
        public const string BackgroundPath = Folder + "/AppIcon_Background_432.png";
        public const string SplashLogoPath = Folder + "/Splash_Logo_512.png";
        /// <summary>
        /// A copy of the splash logo for the loading screen. Not the splash file itself: a player
        /// releases the splash screen's textures once the splash ends, which left the loading screen
        /// holding a destroyed texture (it then drew its plain fallback planet).
        /// </summary>
        public const string LoadingLogoPath = Folder + "/Loading_Logo_512.png";

        /// <summary>Copies the splash logo to <see cref="LoadingLogoPath"/> when it is missing or differs. Returns the copy, or null.</summary>
        public static Texture2D SyncLoadingLogo()
        {
            try
            {
                if (!File.Exists(SplashLogoPath)) return AssetDatabase.LoadAssetAtPath<Texture2D>(LoadingLogoPath);
                byte[] splash = File.ReadAllBytes(SplashLogoPath);
                if (!File.Exists(LoadingLogoPath) || !System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(LoadingLogoPath), splash))
                {
                    File.WriteAllBytes(LoadingLogoPath, splash);
                    AssetDatabase.ImportAsset(LoadingLogoPath, ImportAssetOptions.ForceUpdate);
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[LongOrbit] Could not copy the splash logo for the loading screen: " + e.Message); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(LoadingLogoPath);
        }
        public const string RegenerateFlag = "-regenerate-icons";

        /// <summary>
        /// The game camera's clear colour (LongOrbitBuild.Setup), so the splash runs straight into the
        /// loading screen and the game. One value: the loading screen's background is the same field.
        /// </summary>
        public static readonly Color DeepIndigo = LoadingScreen.DeepIndigo;

        private const string Materials = "Assets/LongOrbit/Materials/";
        private const float SplashLogoSeconds = 2.5f;

        // ------------------------------------------------------------------ entry points

        [MenuItem("LongOrbit/Render App Icon")]
        private static void RenderFromMenu()
        {
            if (TryRenderAll()) AssignIcons();
        }

        /// <summary>Batch entry point: renders the four PNGs (no PlayerSettings changes). Never throws.</summary>
        public static void RenderAll()
        {
            TryRenderAll();
        }

        /// <summary>
        /// Called from LongOrbitBuild.Setup. Renders the icons if any PNG is missing or -regenerate-icons
        /// was passed (so ordinary builds stay fast and reproducible), then assigns them.
        /// </summary>
        public static void ApplyIcons()
        {
            if (Regenerate() || !File.Exists(IconPath) || !File.Exists(ForegroundPath) || !File.Exists(BackgroundPath) || !File.Exists(SplashLogoPath))
                TryRenderAll();
            AssignIcons();
        }

        private static bool Regenerate()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, RegenerateFlag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ------------------------------------------------------------------ rendering

        /// <summary>A view of the icon scene: how far the camera stands back and what is shown.</summary>
        private struct Shot
        {
            public float Distance;
            public bool Sky, Planet, Ship;
        }

        // Full icon: the ring ends sit at about 40% of the width from the centre, along the middle,
        // clear of the rounded corners iOS and launchers cut off.
        private static readonly Shot IconShot = new Shot { Distance = 10f, Sky = true, Planet = true, Ship = true };
        private static readonly Shot BackdropShot = new Shot { Distance = 10f, Sky = true };
        // Adaptive foreground: launchers may mask everything outside the central 66 of 108 dp
        // (a circle of 30.5% of the width around the centre). Standing back to 13.5 brings the ring
        // ends to about 29%.
        private static readonly Shot ForegroundShot = new Shot { Distance = 13.5f, Planet = true, Ship = true };
        private static readonly Shot SplashShot = new Shot { Distance = 8.8f, Planet = true };

        /// <summary>Renders all four images, checks them, and only then writes them. Never throws.</summary>
        private static bool TryRenderAll()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                Debug.LogWarning("[LongOrbit] Icon render skipped: no graphics device (-nographics?). Existing icons are kept.");
                return false;
            }
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null)
            {
                Debug.LogWarning("[LongOrbit] Icon render skipped: the active render pipeline is not URP. Existing icons are kept.");
                return false;
            }

            // Render scale (0.8 on the mobile asset) would soften the render; MSAA comes from the
            // render texture. Shaders compile synchronously so no placeholder is captured.
            float renderScale = urp.renderScale;
            bool asyncShaders = ShaderUtil.allowAsyncCompilation;
            Vector4 sunPos = Shader.GetGlobalVector("_LongOrbitSunPos");
            Color sunColor = Shader.GetGlobalColor("_LongOrbitSunColor");
            IconStage stage = null;
            try
            {
                urp.renderScale = 1f;
                ShaderUtil.allowAsyncCompilation = false;
                stage = new IconStage();
                stage.Render(IconShot, 64, Color.black);   // warm-up: every shader of the scene compiles once

                // Rendered at 2x or 4x and box-filtered down, on top of 4x MSAA.
                byte[] icon = EncodeOpaque(Downsample(stage.Render(IconShot, 2048, Color.black), 2048, 2), 1024, out string iconProblem);
                byte[] backdrop = EncodeOpaque(Downsample(stage.Render(BackdropShot, 1728, Color.black), 1728, 4), 432, out string backdropProblem);
                byte[] foreground = EncodeMatte(stage, ForegroundShot, 1728, 4, out string foregroundProblem);
                byte[] splash = EncodeMatte(stage, SplashShot, 2048, 4, out string splashProblem);

                string problem = iconProblem ?? backdropProblem ?? foregroundProblem ?? splashProblem;
                if (problem != null)
                {
                    Debug.LogWarning("[LongOrbit] Icon render rejected (" + problem + "). Existing icons are kept.");
                    return false;
                }

                Directory.CreateDirectory(Folder);
                Write(IconPath, icon, false, false);
                Write(BackgroundPath, backdrop, false, false);
                Write(ForegroundPath, foreground, true, false);
                Write(SplashLogoPath, splash, true, true);
                Debug.Log("[LongOrbit] App icon rendered: " + Folder);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LongOrbit] Icon render failed, existing icons are kept: " + e);
                return false;
            }
            finally
            {
                if (stage != null) stage.Dispose();
                urp.renderScale = renderScale;
                ShaderUtil.allowAsyncCompilation = asyncShaders;
                Shader.SetGlobalVector("_LongOrbitSunPos", sunPos);
                Shader.SetGlobalColor("_LongOrbitSunColor", sunColor);
            }
        }

        /// <summary>
        /// Renders a shot over black and over white and pulls the alpha out of the difference, so
        /// additive glows and the halo (which write alpha 1) still come out soft and transparent.
        /// </summary>
        private static byte[] EncodeMatte(IconStage stage, Shot shot, int size, int factor, out string problem)
        {
            Color[] black = stage.Render(shot, size, Color.black);
            Color[] white = stage.Render(shot, size, Color.white);
            var premultiplied = new Color[black.Length];
            for (int i = 0; i < black.Length; i++)
            {
                Color b = Clamp01(black[i]), w = Clamp01(white[i]);
                // Over black a pixel is c*a; over white it is c*a + (1 - a).
                float a = 1f - Mathf.Min(w.r - b.r, Mathf.Min(w.g - b.g, w.b - b.b));
                a = Mathf.Clamp01(a);
                premultiplied[i] = new Color(Mathf.Min(b.r, a), Mathf.Min(b.g, a), Mathf.Min(b.b, a), a);
            }
            Color[] small = Downsample(premultiplied, size, factor);
            int outSize = size / factor;
            var pixels = new Color32[small.Length];
            int covered = 0;
            for (int i = 0; i < small.Length; i++)
            {
                Color p = small[i];
                if (p.a < 0.5f / 255f) { pixels[i] = new Color32(0, 0, 0, 0); continue; }
                if (p.a > 0.5f) covered++;
                pixels[i] = ToColor32(new Color(p.r / p.a, p.g / p.a, p.b / p.a), p.a);
            }
            float share = covered / (float)small.Length;
            problem = share < 0.03f || share > 0.9f ? "transparent layer covers " + (share * 100f).ToString("F1") + "% of the image" : null;
            return Encode(pixels, outSize, true);
        }

        private static byte[] EncodeOpaque(Color[] linear, int size, out string problem)
        {
            var pixels = new Color32[linear.Length];
            float min = float.MaxValue, max = float.MinValue;
            int placeholder = 0;
            for (int i = 0; i < linear.Length; i++)
            {
                pixels[i] = ToColor32(linear[i], 1f);
                Color32 p = pixels[i];
                float luma = (0.299f * p.r + 0.587f * p.g + 0.114f * p.b) / 255f;
                min = Mathf.Min(min, luma);
                max = Mathf.Max(max, luma);
                if (p.r < 30 && p.g > 225 && p.b > 225) placeholder++;   // Unity's cyan "still compiling" shader
            }
            problem = max - min < 0.02f ? "the image is flat"
                : placeholder > linear.Length / 100 ? "placeholder shader colour in the image"
                : null;
            return Encode(pixels, size, false);
        }

        private static Color Clamp01(Color c)
        {
            return new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(c.a));
        }

        /// <summary>Linear (or gamma, in a gamma-space project) colour to 8-bit sRGB.</summary>
        private static Color32 ToColor32(Color c, float alpha)
        {
            bool linear = PlayerSettings.colorSpace == ColorSpace.Linear;
            float r = Mathf.Clamp01(c.r), g = Mathf.Clamp01(c.g), b = Mathf.Clamp01(c.b);
            if (linear)
            {
                r = Mathf.LinearToGammaSpace(r);
                g = Mathf.LinearToGammaSpace(g);
                b = Mathf.LinearToGammaSpace(b);
            }
            return new Color32((byte)Mathf.RoundToInt(r * 255f), (byte)Mathf.RoundToInt(g * 255f), (byte)Mathf.RoundToInt(b * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
        }

        /// <summary>Box filter by a whole factor (the renders are 2x or 4x the output size).</summary>
        private static Color[] Downsample(Color[] src, int size, int factor)
        {
            int outSize = size / factor;
            var dst = new Color[outSize * outSize];
            float weight = 1f / (factor * factor);
            for (int y = 0; y < outSize; y++)
            {
                for (int x = 0; x < outSize; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int sy = 0; sy < factor; sy++)
                    {
                        int row = (y * factor + sy) * size + x * factor;
                        for (int sx = 0; sx < factor; sx++)
                        {
                            Color c = src[row + sx];
                            r += c.r; g += c.g; b += c.b; a += c.a;
                        }
                    }
                    dst[y * outSize + x] = new Color(r * weight, g * weight, b * weight, a * weight);
                }
            }
            return dst;
        }

        private static byte[] Encode(Color32[] pixels, int size, bool alpha)
        {
            // RGB24 for the opaque images: the App Store rejects icons with an alpha channel.
            var tex = new Texture2D(size, size, alpha ? TextureFormat.RGBA32 : TextureFormat.RGB24, false, false);
            try
            {
                tex.SetPixels32(pixels);
                return tex.EncodeToPNG();
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        private static void Write(string path, byte[] png, bool alpha, bool sprite)
        {
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new Exception(path + " did not import as a texture.");
            importer.textureType = sprite ? TextureImporterType.Sprite : TextureImporterType.Default;
            if (sprite)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
            }
            importer.sRGBTexture = true;
            importer.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = alpha;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;   // 432 must stay 432
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = 2048;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------ the icon scene

        /// <summary>
        /// The icon scene in a preview scene of its own, so the open scene is never touched. Owns its
        /// material instances; MeshFactory meshes are shared and cached, so they are left alone.
        /// </summary>
        private sealed class IconStage : IDisposable
        {
            private const float Radius = 1.15f;
            private const long PlanetSeed = 4242;
            private const float HaloScale = 1.14f;
            // Lit from the upper left and a little in front: a crisp terminator down the right side.
            private static readonly Vector3 SunPosition = new Vector3(-60f, 40f, -45f);
            private static readonly Color SunColor = new Color(1f, 0.96f, 0.9f, 1f);
            // Ring plane seen from 20 degrees above, rolled 14 degrees clockwise: upper left to lower right.
            private static readonly Quaternion Tilt = Quaternion.AngleAxis(-14f, Vector3.forward) * Quaternion.AngleAxis(-20f, Vector3.right);

            private Scene _scene;
            private readonly List<Object> _materials = new List<Object>();
            private readonly List<GameObject> _roots = new List<GameObject>();
            private readonly Camera _cam;
            private readonly GameObject _sky, _planet, _ship;

            public IconStage()
            {
                _scene = EditorSceneManager.NewPreviewScene();
                try
                {
                    _cam = BuildCamera();
                    _sky = BuildSky();
                    _planet = BuildPlanet();
                    _ship = BuildShip();
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            private Camera BuildCamera()
            {
                var camGo = NewObject("Icon Camera", null, null, null);
                var cam = camGo.AddComponent<Camera>();
                cam.enabled = false;
                cam.scene = _scene;
                cam.cameraType = CameraType.Game;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.fieldOfView = 30f;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 300f;
                cam.allowHDR = false;   // no bloom or tonemapping: the shaders' own colours, clamped
                cam.allowMSAA = true;
                cam.allowDynamicResolution = false;
                var camData = cam.GetUniversalAdditionalCameraData();
                camData.renderPostProcessing = false;
                camData.antialiasing = AntialiasingMode.None;
                camData.renderShadows = false;
                camData.requiresDepthTexture = false;
                camData.requiresColorTexture = false;
                camData.dithering = false;
                camData.stopNaN = false;
                return cam;
            }

            /// <summary>Renders one shot and returns its pixels (linear, bottom row first).</summary>
            public Color[] Render(Shot shot, int size, Color clear)
            {
                _cam.transform.SetPositionAndRotation(new Vector3(0f, 0f, -shot.Distance), Quaternion.identity);
                _cam.backgroundColor = clear;
                _sky.transform.position = _cam.transform.position;
                _sky.SetActive(shot.Sky);
                _planet.SetActive(shot.Planet);
                _ship.SetActive(shot.Ship);
                Shader.SetGlobalVector("_LongOrbitSunPos", SunPosition);
                Shader.SetGlobalColor("_LongOrbitSunColor", SunColor);

                var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGBHalf, 24)
                {
                    msaaSamples = 4,
                    sRGB = false,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                var target = new RenderTexture(desc) { hideFlags = HideFlags.HideAndDontSave, name = "Icon Target" };
                desc.msaaSamples = 1;
                desc.depthBufferBits = 0;
                var resolved = new RenderTexture(desc) { hideFlags = HideFlags.HideAndDontSave, name = "Icon Resolve" };
                var readback = new Texture2D(size, size, TextureFormat.RGBAHalf, false, true) { hideFlags = HideFlags.HideAndDontSave };
                var previous = RenderTexture.active;
                try
                {
                    target.Create();
                    resolved.Create();
                    var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                    if (RenderPipeline.SupportsRenderRequest(_cam, request))
                    {
                        RenderPipeline.SubmitRenderRequest(_cam, request);
                    }
                    else
                    {
                        _cam.targetTexture = target;
                        _cam.Render();
                        _cam.targetTexture = null;
                    }
                    Graphics.Blit(target, resolved);   // resolves the MSAA samples
                    RenderTexture.active = resolved;
                    readback.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
                    return readback.GetPixels();
                }
                finally
                {
                    RenderTexture.active = previous;
                    _cam.targetTexture = null;
                    target.Release();
                    resolved.Release();
                    Object.DestroyImmediate(target);
                    Object.DestroyImmediate(resolved);
                    Object.DestroyImmediate(readback);
                }
            }

            public void Dispose()
            {
                // Hidden, unsaved objects are ours to destroy; closing the preview scene alone may not.
                foreach (var go in _roots) if (go != null) Object.DestroyImmediate(go);
                _roots.Clear();
                if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
                foreach (var m in _materials) if (m != null) Object.DestroyImmediate(m);
                _materials.Clear();
            }

            // ---- pieces

            private GameObject BuildSky()
            {
                var mat = MaterialFrom("Sky", "LongOrbit/Sky");
                mat.renderQueue = (int)RenderQueue.Background;
                // A fixed layout of the game's nebula, brighter than in play (where it sits behind
                // everything) so it reads as indigo, not black, on a phone's home screen.
                mat.SetVector("_Seed", new Vector4(12.3f, 4.7f, 31.9f, 0.55f));
                mat.SetVector("_Band", new Vector4(-0.7071f, 0.7071f, 0f, 4f));   // lower left to upper right, behind the planet
                mat.SetVector("_CoreA", Core(0.17f, 0.16f, 1.0f));
                mat.SetVector("_CoreB", Core(-0.22f, -0.20f, 0.75f));
                mat.SetVector("_CoreC", Core(0.05f, -0.28f, 0.45f));
                mat.SetColor("_BaseColor", new Color(0.035f, 0.040f, 0.140f, 1f));
                mat.SetColor("_BaseColor2", new Color(0.070f, 0.045f, 0.190f, 1f));
                mat.SetColor("_TealColor", new Color(0.050f, 0.220f, 0.270f, 1f));
                mat.SetColor("_VioletColor", new Color(0.260f, 0.070f, 0.330f, 1f));
                mat.SetColor("_DustColor", new Color(0.100f, 0.080f, 0.140f, 1f));
                mat.SetColor("_CoreColor", new Color(0.360f, 0.270f, 0.460f, 1f));
                mat.SetFloat("_Nebula", 1.6f);
                mat.SetFloat("_DustDark", 0.5f);
                mat.SetFloat("_Octaves", 4f);
                mat.SetFloat("_StarDensity", 110f);
                mat.SetFloat("_StarAmount", 0.06f);
                mat.SetFloat("_StarBright", 0.9f);
                var sky = NewObject("Sky", null, MeshFactory.SmoothSphere(2), mat);
                sky.transform.localScale = Vector3.one * 80f;   // centred on the camera, inside the far clip
                return sky;
            }

            private static Vector4 Core(float x, float y, float strength)
            {
                Vector3 d = new Vector3(x, y, 1f).normalized;   // near the view direction (+Z)
                return new Vector4(d.x, d.y, d.z, strength);
            }

            private GameObject BuildPlanet()
            {
                var root = NewObject("Planet", null, null, null);

                // A banded gas giant: warm cream and rust against the indigo, the strongest contrast
                // of the game's palettes, and the ring gives a silhouette that reads at 48 px.
                var surface = MaterialFrom("Planet", "LongOrbit/Planet");
                PlanetLook.Apply(surface, BodyType.GasGiant, PlanetSeed);
                surface.SetVector("_Cloud", new Vector4(0.6f, 0f, 2.2f, 0f));   // no drift: _Time must not change the icon
                surface.SetFloat("_Ambient", 0.1f);                              // darker night side, crisper terminator
                surface.SetFloat("_Terminator", 0.8f);
                surface.SetFloat("_RimStrength", 0.9f);
                var globe = NewObject("Globe", root.transform, MeshFactory.Planet(BodyType.GasGiant, PlanetSeed), surface);
                globe.transform.localRotation = Tilt;   // bands parallel to the ring
                globe.transform.localScale = Vector3.one * Radius;

                var halo = MaterialFrom("Atmosphere", "LongOrbit/Atmosphere");
                halo.renderQueue = (int)RenderQueue.Transparent;
                halo.SetColor("_BaseColor", PlanetLook.Atmosphere(BodyType.GasGiant));
                halo.SetFloat("_Intensity", 1.0f);
                halo.SetFloat("_Edge", Mathf.Sqrt(1f - 1f / (HaloScale * HaloScale)));
                var shell = NewObject("Halo", root.transform, MeshFactory.SmoothSphere(3), halo);
                shell.transform.localScale = Vector3.one * (Radius * HaloScale);

                // Two bands with a gap, a little more opaque than in play so they survive downscaling.
                var ringMat = MaterialFrom("Alpha", "LongOrbit/Unlit");
                SetBlend(ringMat, BlendMode.One, BlendMode.OneMinusSrcAlpha);
                var inner = NewObject("Ring Inner", root.transform,
                    MeshFactory.Ring(1.28f, 1.55f, new Color(0.98f, 0.88f, 0.70f, 0.80f), new Color(0.95f, 0.80f, 0.62f, 0.70f)), ringMat);
                var outer = NewObject("Ring Outer", root.transform,
                    MeshFactory.Ring(1.62f, 1.85f, new Color(0.90f, 0.72f, 0.56f, 0.60f), new Color(0.82f, 0.62f, 0.50f, 0.25f)), ringMat);
                foreach (var ring in new[] { inner, outer })
                {
                    ring.transform.localRotation = Tilt;
                    ring.transform.localScale = Vector3.one * Radius;
                }
                return root;
            }

            private GameObject BuildShip()
            {
                var root = NewObject("Ship", null, null, null);
                // The game's ship material settings (WorldView.Init).
                var hull = MaterialFrom("Toon", "LongOrbit/Toon");
                hull.SetFloat("_Ambient", 0.45f);
                hull.SetFloat("_RimStrength", 0.35f);
                hull.SetFloat("_Emission", 2.2f);
                var ship = NewObject("Scout", root.transform, MeshFactory.Ship(ShipRole.Scout), hull);
                // Upper right, outside the halo, heading anticlockwise round the planet; its top
                // (and so the wings) turned towards the camera.
                ship.transform.position = new Vector3(1.30f, 1.20f, -0.4f);
                ship.transform.rotation = Quaternion.LookRotation(new Vector3(-0.70f, 0.62f, 0.35f), new Vector3(0.25f, 0.30f, -1f));
                ship.transform.localScale = Vector3.one * 0.3f;

                var glowMat = MaterialFrom("Additive", "LongOrbit/Unlit");
                SetBlend(glowMat, BlendMode.One, BlendMode.One);
                glowMat.SetColor("_BaseColor", new Color(0.37f, 0.94f, 0.90f, 1f));
                glowMat.SetFloat("_Intensity", 1.6f);
                glowMat.SetFloat("_Soft", 2.4f);
                var glow = NewObject("Engine Glow", root.transform, MeshFactory.GlowQuad(), glowMat);
                glow.transform.position = ship.transform.TransformPoint(new Vector3(0f, 0f, -0.55f));
                glow.transform.rotation = Quaternion.identity;   // faces the camera, which looks along +Z
                glow.transform.localScale = Vector3.one * 0.28f;
                return root;
            }

            // ---- helpers

            private GameObject NewObject(string name, Transform parent, Mesh mesh, Material mat)
            {
                var go = EditorUtility.CreateGameObjectWithHideFlags(name, HideFlags.HideAndDontSave);
                if (parent != null) go.transform.SetParent(parent, false);
                else
                {
                    SceneManager.MoveGameObjectToScene(go, _scene);
                    _roots.Add(go);
                }
                if (mesh != null)
                {
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                }
                return go;
            }

            /// <summary>An instance of a project material (never the asset itself), or of the bare shader if it is missing.</summary>
            private Material MaterialFrom(string asset, string shaderName)
            {
                var source = AssetDatabase.LoadAssetAtPath<Material>(Materials + asset + ".mat");
                Material m;
                if (source != null) m = new Material(source);
                else
                {
                    var shader = Shader.Find(shaderName);
                    if (shader == null) throw new Exception("Shader " + shaderName + " was not found.");
                    m = new Material(shader);
                }
                m.hideFlags = HideFlags.HideAndDontSave;
                _materials.Add(m);
                return m;
            }

            private static void SetBlend(Material m, BlendMode src, BlendMode dst)
            {
                m.SetFloat("_SrcBlend", (float)src);
                m.SetFloat("_DstBlend", (float)dst);
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_Cull", (float)CullMode.Off);
                m.renderQueue = (int)RenderQueue.Transparent;
            }
        }

        // ------------------------------------------------------------------ PlayerSettings

        /// <summary>
        /// Assigns the committed PNGs as the default, Standalone, Android (adaptive) and iOS icons and
        /// sets the splash screen. Writes a setting only where it differs, so on a project that already
        /// has them (a release build) it changes nothing. Never throws.
        /// </summary>
        public static void AssignIcons()
        {
            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            var foreground = AssetDatabase.LoadAssetAtPath<Texture2D>(ForegroundPath);
            var background = AssetDatabase.LoadAssetAtPath<Texture2D>(BackgroundPath);
            var logo = AssetDatabase.LoadAssetAtPath<Sprite>(SplashLogoPath);
            if (icon == null)
            {
                Debug.LogWarning("[LongOrbit] No app icon at " + IconPath + " yet; run LongOrbit/Render App Icon or Setup with a GPU. Icons left as they are.");
                return;
            }

            var changed = new List<string>();
            Guard("default icon", () => { if (SetLegacyIcons(NamedBuildTarget.Unknown, icon)) changed.Add("default"); });
            Guard("Standalone icons", () => { if (SetLegacyIcons(NamedBuildTarget.Standalone, icon)) changed.Add("Standalone"); });
            Guard("Android icons", () =>
            {
                if (foreground == null || background == null) Debug.LogWarning("[LongOrbit] Adaptive icon layers missing; Android icons left as they are.");
                else if (SetPlatformIcons(NamedBuildTarget.Android, icon, background, foreground)) changed.Add("Android");
            });
            Guard("iOS icons", () => { if (SetPlatformIcons(NamedBuildTarget.iOS, icon, background, foreground)) changed.Add("iOS"); });
            Guard("splash screen", () => { if (SetSplash(logo)) changed.Add("splash"); });
            Guard("iOS launch screen", () => { if (logo != null && SetIOSLaunchScreen(logo.texture)) changed.Add("iOS launch screen"); });

            if (changed.Count > 0)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[LongOrbit] Icons applied: " + string.Join(", ", changed.ToArray()));
            }
            else Debug.Log("[LongOrbit] Icons already applied.");
        }

        private static void Guard(string what, Action action)
        {
            try { action(); }
            catch (Exception e) { Debug.LogWarning("[LongOrbit] Could not set the " + what + ": " + e.Message); }
        }

        /// <summary>The per-size icon list (default icon, Standalone): every slot gets the 1024 source.</summary>
        private static bool SetLegacyIcons(NamedBuildTarget target, Texture2D icon)
        {
            int count = Math.Max(1, PlayerSettings.GetIconSizes(target, IconKind.Any).Length);
            Texture2D[] current = PlayerSettings.GetIcons(target, IconKind.Any);
            bool same = current != null && current.Length == count;
            for (int i = 0; same && i < count; i++) same = current[i] == icon;
            if (same) return false;
            var icons = new Texture2D[count];
            for (int i = 0; i < count; i++) icons[i] = icon;
            PlayerSettings.SetIcons(target, icons, IconKind.Any);
            Texture2D[] after = PlayerSettings.GetIcons(target, IconKind.Any);
            if (after == null || after.Length == 0 || after[0] != icon)
                Debug.LogWarning("[LongOrbit] " + Name(target) + " icon did not read back after setting it.");
            return true;
        }

        /// <summary>
        /// Every icon kind the platform supports (iOS: Application, Spotlight, Settings, Notification,
        /// Marketing; Android: Adaptive, and Adaptive Banner for TV, which is skipped as it is not square).
        /// Single-layer slots get the 1024 icon and Unity scales it; layered slots (Android adaptive:
        /// 0 background, 1 foreground, 2 optional monochrome left empty) get the two layers.
        /// </summary>
        private static bool SetPlatformIcons(NamedBuildTarget target, Texture2D icon, Texture2D background, Texture2D foreground)
        {
            PlatformIconKind[] kinds = PlayerSettings.GetSupportedIconKinds(target);
            if (kinds.Length == 0)
            {
                Debug.LogWarning("[LongOrbit] " + Name(target) + " reports no icon kinds (build support not installed?); its icons are left as they are.");
                return false;
            }
            bool changed = false;
            foreach (var kind in kinds)
            {
                PlatformIcon[] slots = PlayerSettings.GetPlatformIcons(target, kind);
                bool kindChanged = false;
                foreach (var slot in slots)
                {
                    if (slot.width != slot.height) continue;
                    if (slot.maxLayerCount >= 2)
                    {
                        if (background == null || foreground == null) continue;
                        kindChanged |= Put(slot, 0, background);
                        kindChanged |= Put(slot, 1, foreground);
                    }
                    else kindChanged |= Put(slot, 0, icon);
                }
                if (!kindChanged) continue;
                PlayerSettings.SetPlatformIcons(target, kind, slots);
                changed = true;

                foreach (var slot in PlayerSettings.GetPlatformIcons(target, kind))
                {
                    if (slot.width != slot.height) continue;
                    Texture2D expected = slot.maxLayerCount >= 2 ? background : icon;
                    if (slot.GetTexture(0) != expected)
                    {
                        Debug.LogWarning("[LongOrbit] " + Name(target) + " " + kind + " icon " + slot.width + "px did not read back after setting it.");
                        break;
                    }
                }
            }
            return changed;
        }

        private static bool Put(PlatformIcon slot, int layer, Texture2D texture)
        {
            if (slot.GetTexture(layer) == texture) return false;
            slot.SetTexture(texture, layer);
            return true;
        }

        /// <summary>
        /// Unity splash: the planet on deep indigo, with the Unity logo below it. "Made with Unity"
        /// stays on as the licence requires; this only adds our logo and colour.
        /// </summary>
        private static bool SetSplash(Sprite logo)
        {
            bool changed = false;
            if (!PlayerSettings.SplashScreen.show) { PlayerSettings.SplashScreen.show = true; changed = true; }
            if (PlayerSettings.SplashScreen.backgroundColor != DeepIndigo) { PlayerSettings.SplashScreen.backgroundColor = DeepIndigo; changed = true; }
            if (PlayerSettings.SplashScreen.unityLogoStyle != PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark)
            {
                PlayerSettings.SplashScreen.unityLogoStyle = PlayerSettings.SplashScreen.UnityLogoStyle.LightOnDark;
                changed = true;
            }
            if (PlayerSettings.SplashScreen.drawMode != PlayerSettings.SplashScreen.DrawMode.UnityLogoBelow)
            {
                PlayerSettings.SplashScreen.drawMode = PlayerSettings.SplashScreen.DrawMode.UnityLogoBelow;
                changed = true;
            }
            if (PlayerSettings.SplashScreen.animationMode != PlayerSettings.SplashScreen.AnimationMode.Dolly)
            {
                PlayerSettings.SplashScreen.animationMode = PlayerSettings.SplashScreen.AnimationMode.Dolly;
                changed = true;
            }
            if (logo != null)
            {
                var logos = PlayerSettings.SplashScreen.logos;
                bool same = logos != null && logos.Length == 1 && logos[0].logo == logo && Mathf.Approximately(logos[0].duration, SplashLogoSeconds);
                if (!same)
                {
                    PlayerSettings.SplashScreen.logos = new[] { PlayerSettings.SplashScreenLogo.Create(SplashLogoSeconds, logo) };
                    changed = true;
                }
            }
            else Debug.LogWarning("[LongOrbit] No splash logo sprite at " + SplashLogoPath + "; the splash keeps its current logos.");
            return changed;
        }

        /// <summary>
        /// The iOS launch storyboard shown before Unity starts: the same logo on the same indigo, so
        /// the launch screen, the splash and the game follow on without a flash. The colour and fill
        /// have no public API, so they are set on the serialized PlayerSettings.
        /// </summary>
        private static bool SetIOSLaunchScreen(Texture2D logo)
        {
            Object[] settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (settings == null || settings.Length == 0 || settings[0] == null) return false;
            var so = new SerializedObject(settings[0]);
            var type = so.FindProperty("iOSLaunchScreenType");
            var image = so.FindProperty("iOSLaunchScreenPortrait");
            var padType = so.FindProperty("iOSLaunchScreeniPadType");
            var padImage = so.FindProperty("iOSLaunchScreeniPadImage");
            if (type == null || image == null || padType == null || padImage == null)
            {
                Debug.LogWarning("[LongOrbit] This Unity version names the iOS launch screen settings differently; launch screen left as it is.");
                return false;
            }
            int relative = (int)iOSLaunchScreenType.ImageAndBackgroundRelative;
            bool changed = false;
            if (type.intValue != relative || image.objectReferenceValue != logo)
            {
                PlayerSettings.iOS.SetiPhoneLaunchScreenType(iOSLaunchScreenType.ImageAndBackgroundRelative);
                PlayerSettings.iOS.SetLaunchScreenImage(logo, iOSLaunchScreenImageType.iPhonePortraitImage);
                changed = true;
            }
            if (padType.intValue != relative || padImage.objectReferenceValue != logo)
            {
                PlayerSettings.iOS.SetiPadLaunchScreenType(iOSLaunchScreenType.ImageAndBackgroundRelative);
                PlayerSettings.iOS.SetLaunchScreenImage(logo, iOSLaunchScreenImageType.iPadImage);
                changed = true;
            }
            so.Update();
            changed |= SetColor(so, "iOSLaunchScreenBackgroundColor", DeepIndigo);
            changed |= SetColor(so, "iOSLaunchScreeniPadBackgroundColor", DeepIndigo);
            changed |= SetFloat(so, "iOSLaunchScreenFillPct", 40f);
            changed |= SetFloat(so, "iOSLaunchScreeniPadFillPct", 30f);
            so.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        private static bool SetColor(SerializedObject so, string name, Color value)
        {
            var p = so.FindProperty(name);
            if (p == null) return false;
            if (p.propertyType == SerializedPropertyType.Color)
            {
                // The asset keeps 8 bits a channel: compare at that precision, or it never matches.
                Color32 have = p.colorValue, want = value;
                if (have.r == want.r && have.g == want.g && have.b == want.b && have.a == want.a) return false;
                p.colorValue = value;
                return true;
            }
            // Stored as a packed 32-bit colour ({serializedVersion: 2, rgba: ...}), red in the low byte.
            var rgba = p.FindPropertyRelative("rgba");
            if (rgba == null) return false;
            Color32 c = value;
            long packed = c.r | ((long)c.g << 8) | ((long)c.b << 16) | ((long)c.a << 24);
            if (rgba.longValue == packed) return false;
            rgba.longValue = packed;
            return true;
        }

        private static bool SetFloat(SerializedObject so, string name, float value)
        {
            var p = so.FindProperty(name);
            if (p == null || p.propertyType != SerializedPropertyType.Float || Mathf.Approximately(p.floatValue, value)) return false;
            p.floatValue = value;
            return true;
        }

        private static string Name(NamedBuildTarget target)
        {
            return string.IsNullOrEmpty(target.TargetName) ? "Default" : target.TargetName;
        }
    }
}
