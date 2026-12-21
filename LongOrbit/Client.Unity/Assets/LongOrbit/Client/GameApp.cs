using System;
using System.Collections.Generic;
using System.IO;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    public enum Tab { Map, Colonies, Fleet, Research, Command }

    /// <summary>Which scripted check, if any, this launch is running.</summary>
    public enum SmokePhase { None, Full, Save, Load, Recover }

    /// <summary>
    /// Application shell: owns the rules engine, the clock, saving, and the small amount of UI
    /// state (which system, which world, which site) that the 3D view and the HUD both read.
    ///
    /// PROTOTYPE STUBS in this local slice, all to be replaced by the M5 backend:
    ///  - the clock is the device clock (untrusted);
    ///  - the save is a plain local JSON file (editable);
    ///  - commands run on the device instead of being sent to a server.
    /// </summary>
    public sealed partial class GameApp : MonoBehaviour
    {
        public static GameApp I { get; private set; }

        [Header("Assigned by the LongOrbit > Setup Project menu")]
        public Camera Cam;
        public Material ToonMaterial;
        public Material PlanetMaterial;
        public Material AtmosphereMaterial;
        public Material SolidMaterial;
        public Material AdditiveMaterial;
        public Material AlphaMaterial;
        /// <summary>Procedural nebula backdrop (LongOrbit/Sky). Null in a scene made before v0.10: the old nebula quads are drawn instead.</summary>
        public Material SkyMaterial;
        /// <summary>Animated star corona (LongOrbit/Corona). Null in a scene made before v0.10: no corona.</summary>
        public Material CoronaMaterial;
        public UIDocument Document;
        public StyleSheet Style;
        public Volume PostVolume;
        /// <summary>The planet of the splash screen (Icons/Splash_Logo_512.png), shown on the loading screen. Null in a scene made before the loading screen existed: a plain ringed planet is drawn instead.</summary>
        public Texture2D Logo;

        public Game Game { get; private set; }
        public WorldView World { get; private set; }
        public Hud Hud { get; private set; }
        public CameraRig Rig { get; private set; }
        public AudioDirector Audio { get; private set; }

        // ---- shared UI state
        public Tab Tab = Tab.Map;
        public int ViewSystem;
        public int SelectedBody = -1;
        public bool StationSelected;
        public int FocusedBody = -1;
        public int SelectedSlot = -1;
        /// <summary>The anomaly whose drawer is open in the system view (v0.19.0), or -1.</summary>
        public int SelectedAnomaly = -1;
        /// <summary>True while the galaxy map is shown instead of a star system.</summary>
        public bool GalaxyOpen;
        public int SelectedStar = -1;
        /// <summary>Bumped whenever the HUD has to rebuild its panels.</summary>
        public int StructureVersion;

        public SmokePhase Smoke { get; private set; }
        public bool SmokeMode { get { return Smoke != SmokePhase.None; } }
        /// <summary>Test hook: called with the state right after it has been written to disk.</summary>
        public Action<GameState> AfterSave;
        public bool LoadedFromSave { get; private set; }
        /// <summary>True when the main save could not be read and the previous one was used instead.</summary>
        public bool RecoveredFromBackup { get; private set; }
        /// <summary>Where an unreadable save was set aside, or null.</summary>
        public string UnreadableSaveCopy { get; private set; }
        /// <summary>Fingerprint of the loaded state before any settlement (smoke load phase only).</summary>
        public string LoadedFingerprint { get; private set; }
        public bool DebugTools { get; private set; }
        public long DebugOffsetMs;
        public SettleReport OfflineReport;

        private const string SaveFile = "longorbit_save_v1.json";
        /// <summary>The save file's name before v0.23.0, when the game was still called by its working title.</summary>
        private const string LegacySaveFile = "frontier_save_v1.json";
        private float _settleTimer, _saveTimer;
        /// <summary>The weekly event the HUD was last built for (WeekPlus1), so a new week rebuilds it.</summary>
        private int _eventWeek;
        private long _savedRevision = -1;
        private bool _started;
        private string _saveDir;
        private Bloom _bloom;
        private Vignette _vignette;
        private ColorAdjustments _colorAdjust;
        private FilmGrain _grain;
        private bool _postGalaxyShown;
        private float _assetRenderScale = -1f, _highRenderScale = 1f;
        // The pipeline asset's own values, handed back in the editor (where the asset is the real file).
        private bool _assetSaved, _assetFsrOverride;
        private int _assetMsaa;
        private float _assetFsrSharpness;
        private UpscalingFilterSelection _assetUpscaling;

        /// <summary>
        /// The luminance budget every space look is tuned against (linear HDR after decoding; v0.27.0
        /// art). Only true emitters pass the bloom threshold, so bloom picks out what matters.
        /// The other files copy these numbers as literals; this is the reference.
        /// </summary>
        public static class LuminanceBudget
        {
            public const float SkyAverageMax = 0.6f;
            public const float NebulaPeakMin = 0.5f, NebulaPeakMax = 0.8f;
            public const float EmissionCoreMin = 1.1f, EmissionCoreMax = 1.4f;   // nebula cores: bloom touches them a little
            public const float PlanetMin = 0.1f, PlanetMax = 1f;
            public const float HotMin = 1.5f, HotMax = 4f;                       // city lights, engines, hero stars
            public const float StarCoreMin = 4f, StarCoreMax = 8f;
            // The system's star: just above the bloom threshold, so the disc keeps its colour under
            // ACES and bloom adds a modest glow (3..6 tone-mapped to a white blob that bloomed over
            // the megaprojects round it).
            public const float SunCoreMin = 1.8f, SunCoreMax = 2.4f;
            // The star's disc seen close up (LongOrbit/Star scales itself to 0.45 x its core once it
            // is big on screen), on ACES's mid-slope so the granulation shows.
            public const float SunResolvedMin = 0.8f, SunResolvedMax = 1.1f;
            public const float CoronaMax = 0.7f;                                 // the corona at the limb: below the threshold
            public const float StarGlowMax = 0.3f;                               // the soft glow halo round a star
            public const float GalaxyDiscMin = 0.35f, GalaxyDiscMax = 0.6f;
        }

        // ---- the post-processing look (v0.27.0 art): ACES with a light grade, bloom on HDR emitters only
        // Bloom is a modest, tight glow round the few HDR emitters, not a haze: 3 mip levels from a
        // quarter-size start reach about 6% of the screen width, and each level costs 3 passes
        // (3N - 2 SetPass calls in all: 7 instead of 13 at 5 levels, which also spread the sun
        // over the megaprojects round it). Low quality uses the same.
        private const float PostBloomThreshold = 1.1f, PostBloomIntensity = 0.6f, PostBloomScatter = 0.65f;
        private const int PostBloomIterations = 3, PostBloomIterationsLow = 3;
        private const float PostContrast = 14f, PostSaturation = 8f;
        /// <summary>
        /// Exposure that brings the mean scene luminance back to v0.26.0's under ACES (whose toe
        /// darkens the dark sky). A first estimate: the scripted run measures the system view and the
        /// galaxy map against v0.26.0 (SmokeRunner.Space) and says how far off it is.
        /// </summary>
        private const float PostExposure = 0.25f;
        private const float PostGalaxyExposure = -0.3f;   // the galaxy map: star cores pop
        private static readonly Vector4 PostShadows = new Vector4(0.95f, 0.98f, 1.06f, 0f);     // deep blue-black shadows
        private static readonly Vector4 PostHighlights = new Vector4(1.04f, 1.0f, 0.95f, 0f);   // slightly warm highlights
        private const float PostGrain = 0.12f, PostVignette = 0.25f;
        private const float PostFsrSharpness = 0.8f;
        private const float LowRenderScale = 0.75f;

        public long NowMs { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + DebugOffsetMs; } }

        private string SavePath { get { return Path.Combine(_saveDir ?? Application.persistentDataPath, SaveFile); } }

        private void Awake() { I = this; }

        // Start rather than Awake: the UIDocument on another object must have created its root first.
        //
        // Only what the first frame needs happens here: the device settings, the command line, the
        // rendering set-up (cheap), and for the scripted checks the off-screen UI and the runner.
        // Everything that takes time (the save, the time away, sounds, the star system, shaders, the
        // HUD) runs in steps behind the loading screen: see GameApp.Startup.cs.
        private void Start()
        {
            var prelude = System.Diagnostics.Stopwatch.StartNew();
            Settings.Load();
            // Spec section 10: a stable 30 fps is the phone baseline; desktop can run at 60.
            Application.targetFrameRate = Application.isMobilePlatform ? 30 : 60;
            if (Application.isMobilePlatform) Screen.sleepTimeout = SleepTimeout.SystemSetting;
            Application.runInBackground = true;

            string[] args = Environment.GetCommandLineArgs();
            string smokeDir = null;
            long clockOffset = 0;
            for (int i = 0; i < args.Length; i++)
            {
                bool hasValue = i + 1 < args.Length;
                if (args[i] == "-smoke" && hasValue) { smokeDir = args[i + 1]; Smoke = SmokePhase.Full; }
                if (args[i] == "-smoke-save" && hasValue) { smokeDir = args[i + 1]; Smoke = SmokePhase.Save; }
                if (args[i] == "-smoke-load" && hasValue) { smokeDir = args[i + 1]; Smoke = SmokePhase.Load; }
                if (args[i] == "-smoke-recover" && hasValue) { smokeDir = args[i + 1]; Smoke = SmokePhase.Recover; }
                if (args[i] == "-clockoffset" && hasValue) long.TryParse(args[i + 1], out clockOffset);
            }
            // Tester tools (pretend-away buttons) exist only inside the Unity editor, never in a build.
            DebugTools = Application.isEditor;
            // The clock offset and the save folder override exist only for the scripted checks.
            if (SmokeMode) DebugOffsetMs = clockOffset;
            if (Smoke == SmokePhase.Save || Smoke == SmokePhase.Load || Smoke == SmokePhase.Recover)
            {
                _saveDir = smokeDir;
                Directory.CreateDirectory(_saveDir);
            }

            if (SmokeMode)
            {
                // v0.30.0: every scripted run starts with no coach mark seen (the flags live in memory
                // there, never in PlayerPrefs) and never vibrates.
                Settings.MemoryOnly = true;
                Haptics.Muted = true;
                // Scripted checks with no display draw the UI off-screen; set that up before any UI
                // exists. The loading screen is the first UI now, so this comes before it.
                SmokeRunner.EnableHeadlessHudIfNoDisplay(Document.panelSettings);
                // The runner starts with the app: it puts the off-screen UI on the frame, captures the
                // loading screen, and waits for Ready before it plays. Until it has its capture the
                // loading screen is held part-way (HoldLoadingScreen), whatever the machine's speed.
                var smoke = gameObject.AddComponent<SmokeRunner>();
                smoke.OutputDir = smokeDir;
                HoldLoadingScreen = true;
            }

            // The look is set before the first frame is drawn, as it always was. Otherwise that frame
            // renders with the scene's own post-processing and render scale and compiles shaders for
            // them, only for both to change two frames later. This sets properties and copies a small
            // volume profile, nothing more. Should it fail, the "settings" step tries again behind
            // the loading screen, where a failure can be shown.
            try
            {
                ConfigureRendering();
                _renderingConfigured = true;
                ApplyQuality();
            }
            catch (Exception e)
            {
                Debug.LogError("[LongOrbit] startup: the rendering set-up failed before the first frame: " + e);
            }

            BeginStartup((float)prelude.Elapsed.TotalMilliseconds);
        }

        private void ConfigureRendering()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            // Read once: a second attempt (after a failure in Start) must not take a changed scale for the asset's.
            if (urp != null && _assetRenderScale < 0f) _assetRenderScale = urp.renderScale;
            if (urp != null && !_assetSaved)
            {
                _assetSaved = true;
                _assetMsaa = urp.msaaSampleCount;
                _assetUpscaling = urp.upscalingFilter;
                _assetFsrOverride = urp.fsrOverrideSharpness;
                _assetFsrSharpness = urp.fsrSharpness;
            }
            if (urp != null && !Application.isMobilePlatform)
            {
                // The mobile pipeline asset renders at 0.8 scale. Desktop can afford full scale.
                urp.renderScale = 1f;
            }
            // MSAA everywhere now: 4x (2x on Low phones, see ApplyQuality). On the tile-based phone
            // GPUs it resolves on chip, and the thin orbit and lane lines need it.
            if (urp != null) urp.msaaSampleCount = 4;
            if (PostVolume != null)
            {
                // The instance copy: the asset stays untouched. Components the asset lacks are added
                // to the copy. Their shader variants are kept in builds by Settings/LongOrbitPostVariants
                // (URP strips post-processing variants no profile asset uses).
                var profile = PostVolume.profile;
                var tonemapping = PostComponent<Tonemapping>(profile);
                tonemapping.mode.Override(TonemappingMode.ACES);

                var bloom = PostComponent<Bloom>(profile);
                bloom.threshold.Override(PostBloomThreshold);
                bloom.intensity.Override(PostBloomIntensity);
                bloom.scatter.Override(PostBloomScatter);
                bloom.highQualityFiltering.Override(!Application.isMobilePlatform);
                bloom.downscale.Override(BloomDownscaleMode.Quarter);
                bloom.maxIterations.Override(PostBloomIterations);
                _bloom = bloom;

                MotionBlur blur;
                if (profile.TryGet(out blur)) blur.active = false;

                var vignette = PostComponent<Vignette>(profile);
                vignette.intensity.Override(PostVignette);
                _vignette = vignette;

                var adjust = PostComponent<ColorAdjustments>(profile);
                adjust.contrast.Override(PostContrast);
                adjust.saturation.Override(PostSaturation);
                adjust.postExposure.Override(PostExposure);
                _colorAdjust = adjust;
                _postGalaxyShown = false;

                var grade = PostComponent<ShadowsMidtonesHighlights>(profile);
                grade.shadows.Override(PostShadows);
                grade.highlights.Override(PostHighlights);

                var grain = PostComponent<FilmGrain>(profile);
                grain.type.Override(FilmGrainLookup.Thin1);
                grain.intensity.Override(PostGrain);
                _grain = grain;
            }
            if (urp != null) _highRenderScale = urp.renderScale;
            // Dither the final image: the dark sky gradients would otherwise band at 8 bits.
            if (Cam != null) Cam.GetUniversalAdditionalCameraData().dithering = true;
        }

        /// <summary>A component of the volume profile copy, added when the profile has none, and switched on.</summary>
        private static T PostComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            T component;
            if (!profile.TryGet(out component)) component = profile.Add<T>(false);
            component.active = true;
            return component;
        }

        /// <summary>
        /// Applies the Graphics quality setting. High is the look set up above. Low renders at 0.75
        /// scale, keeps bloom (PostBloomIterationsLow passes), turns off the vignette and the film
        /// grain, uses 2x MSAA on phones and caps the frame rate at 30. Below full scale the image is
        /// upscaled with FSR. Reduced motion also turns the grain off (it changes every frame).
        /// </summary>
        private void ApplyQuality()
        {
            bool low = Settings.Quality == GraphicsQuality.Low;
            // Spec section 10: a stable 30 fps is the phone baseline; desktop can run at 60.
            Application.targetFrameRate = low || Application.isMobilePlatform ? 30 : 60;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = low ? LowRenderScale : _highRenderScale;
                urp.msaaSampleCount = Application.isMobilePlatform && low ? 2 : 4;
                bool upscale = urp.renderScale < 0.999f;
                urp.upscalingFilter = upscale ? UpscalingFilterSelection.FSR : _assetUpscaling;
                urp.fsrOverrideSharpness = upscale || _assetFsrOverride;
                urp.fsrSharpness = upscale ? PostFsrSharpness : _assetFsrSharpness;
            }
            if (_bloom != null)
            {
                _bloom.active = true;
                _bloom.maxIterations.Override(low ? PostBloomIterationsLow : PostBloomIterations);
            }
            if (_vignette != null) _vignette.active = !low;
            if (_grain != null) _grain.active = !low && !Settings.ReducedMotion;
        }

        /// <summary>The galaxy map is graded 0.3 stops darker, so its star cores stand out. Per frame, no allocation.</summary>
        private void UpdatePostExposure()
        {
            if (_colorAdjust == null || GalaxyOpen == _postGalaxyShown) return;
            _postGalaxyShown = GalaxyOpen;
            _colorAdjust.postExposure.Override(PostExposure + (GalaxyOpen ? PostGalaxyExposure : 0f));
        }

        private void OnDestroy()
        {
            Settings.Changed -= ApplyQuality;
            // A loading screen still up gives the panel scale back (the panel asset is shared in the Editor).
            if (Loading != null) Loading.Remove();
            // In the editor the pipeline asset is the real asset: hand back every value changed here.
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (Application.isEditor && urp != null)
            {
                if (_assetRenderScale > 0f) urp.renderScale = _assetRenderScale;
                if (_assetSaved)
                {
                    urp.msaaSampleCount = _assetMsaa;
                    urp.upscalingFilter = _assetUpscaling;
                    urp.fsrOverrideSharpness = _assetFsrOverride;
                    urp.fsrSharpness = _assetFsrSharpness;
                }
            }
        }

        // ------------------------------------------------------------------ save / load

        /// <summary>
        /// Before v0.22.0 the game was "Project Frontier" by "Frontier Prototype". On desktop the save
        /// folder is named after both (…/Frontier Prototype/Project Frontier), so the rename to Long
        /// Orbit moved it. Returns that old folder next to the current one, or null on platforms
        /// where it cannot exist (on phones the app id changed too, so the old app keeps its data).
        /// </summary>
        public static string LegacySaveDir(string currentDir)
        {
            try
            {
                var company = Directory.GetParent(currentDir);
                var root = company != null ? company.Parent : null;
                return root != null ? Path.Combine(root.FullName, "Frontier Prototype", "Project Frontier") : null;
            }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Carries a save written under the old name over to the current one, when the current folder
        /// has no save yet. Looks in each of <paramref name="oldDirs"/> in turn for the old file name
        /// (v0.22.0 wrote it in the current folder; earlier versions in the old folder) and copies the
        /// save and its backup from the first that has them. Copies, never moves: the old files stay as
        /// they were, so nothing can be lost if this goes wrong. Returns true when a save was copied.
        /// </summary>
        public static bool MigrateLegacySave(string newDir, params string[] oldDirs)
        {
            try
            {
                string target = Path.Combine(newDir, SaveFile);
                if (File.Exists(target) || File.Exists(target + ".bak")) return false;
                foreach (string dir in oldDirs)
                {
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                    bool copied = false;
                    foreach (string suffix in new[] { "", ".bak" })
                    {
                        string source = Path.Combine(dir, LegacySaveFile + suffix);
                        if (!File.Exists(source)) continue;
                        Directory.CreateDirectory(newDir);
                        File.Copy(source, target + suffix, false);
                        copied = true;
                    }
                    if (!copied) continue;
                    Debug.Log("[LongOrbit] Carried the save over from " + dir);
                    return true;
                }
                return false;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[LongOrbit] Could not carry the old save over: " + e.Message);
                return false;
            }
        }

        /// <summary>
        /// Loads the save, falling back to the previous save if the newest one cannot be read.
        /// A save that cannot be read is never overwritten: it is renamed and kept, so a player's
        /// progress is not silently replaced by a new game.
        /// The time away is not settled here: that is the next startup step (StepCatchUp), which
        /// calls SettleAfterAbsence for a loaded game.
        /// </summary>
        private void LoadOrCreate()
        {
            if (_saveDir == null && !SmokeMode) MigrateLegacySave(Application.persistentDataPath, Application.persistentDataPath, LegacySaveDir(Application.persistentDataPath));
            string main = SavePath, backup = SavePath + ".bak", pending = SavePath + ".tmp";
            Game loaded = TryLoad(main);

            if (loaded == null && File.Exists(main))
            {
                // Keep the unreadable file for recovery or support instead of overwriting it.
                try
                {
                    UnreadableSaveCopy = main + ".unreadable-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                    File.Move(main, UnreadableSaveCopy);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Could not set the unreadable save aside: " + e.Message);
                    UnreadableSaveCopy = null;
                }
            }
            else if (loaded == null)
            {
                // No main save: a finished write may be waiting to be swapped in after a crash.
                loaded = TryLoad(pending);
            }

            if (loaded == null)
            {
                loaded = TryLoad(backup);
                if (loaded != null) RecoveredFromBackup = true;
            }

            if (loaded != null)
            {
                Game = loaded;
                LoadedFromSave = true;
                if (Smoke == SmokePhase.Load) LoadedFingerprint = StateFingerprint.Of(loaded.State);
            }
            else
            {
                StartNewGame();
            }
        }

        private static Game TryLoad(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var state = JsonUtility.FromJson<GameState>(File.ReadAllText(path));
                return Game.FromState(GameConfig.CreateDefault(), state);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not read " + Path.GetFileName(path) + ": " + e.Message);
                return null;
            }
        }

        public void StartNewGame()
        {
            long seed = DateTime.UtcNow.Ticks ^ (long)UnityEngine.Random.Range(1, int.MaxValue);
            Game = Game.NewGame(GameConfig.CreateDefault(), seed, NowMs);
            ViewSystem = 0; SelectedBody = -1; FocusedBody = -1; SelectedSlot = -1; StationSelected = false; SelectedAnomaly = -1; Tab = Tab.Map;
            GalaxyOpen = false; SelectedStar = -1;
            OfflineReport = null;
            _savedRevision = -1;
            StructureVersion++;
            if (_started) { World.Rebuild(); Save(); }
        }

        /// <summary>Settles the time spent away without refilling the accrual budget first.</summary>
        public void SettleAfterAbsence()
        {
            var report = Game.Settle(NowMs, false);
            Game.Settle(NowMs, true);
            if (report.ElapsedMs >= 60_000) OfflineReport = report;
            StructureVersion++;
        }

        /// <summary>
        /// Test hook (v0.30.0, the scripted run's migrated-save step): takes over a game read from a
        /// save the way a launch from that save does: sets Game, goes back to the home system's
        /// overview on the Map tab, rebuilds the world, settles the time away (the welcome-back
        /// summary when it was a minute or more) and bumps StructureVersion. Touches no file.
        /// </summary>
        public void AdoptForCheck(Game loaded)
        {
            if (loaded == null) return;
            Game = loaded;
            ViewSystem = 0; SelectedBody = -1; FocusedBody = -1; SelectedSlot = -1; StationSelected = false; SelectedAnomaly = -1; Tab = Tab.Map;
            GalaxyOpen = false; SelectedStar = -1;
            OfflineReport = null;
            if (World != null) World.Rebuild();
            SettleAfterAbsence();
            StructureVersion++;
        }

        public void Save()
        {
            // The full scripted run plays in memory and must never touch a save file.
            if (Smoke == SmokePhase.Full || Game == null) return;
            try
            {
                // Write beside the save, then swap. The old save becomes the backup, so there is
                // never a moment without a complete file on disk.
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(Game.State));
                if (File.Exists(SavePath))
                {
                    try { File.Replace(tmp, SavePath, SavePath + ".bak"); }
                    catch (Exception)
                    {
                        // Some file systems lack an atomic replace. Keep a backup, then copy over.
                        File.Copy(SavePath, SavePath + ".bak", true);
                        File.Copy(tmp, SavePath, true);
                        File.Delete(tmp);
                    }
                }
                else File.Move(tmp, SavePath);
                _savedRevision = Game.State.Revision;
                if (AfterSave != null) AfterSave(Game.State);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not save: " + e.Message);
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (!_started)
            {
                // Still loading: nothing the player did can be lost, and a game that is only half
                // read or half settled must not reach the disk. A real pause and resume is
                // remembered, and that absence is settled when loading finishes (FinishStartup).
                if (paused) _pausedWhileLoading = true;
                else if (_pausedWhileLoading) _resumedWhileLoading = true;
                return;
            }
            if (paused) Save();
            else SettleAfterAbsence();
        }

        // Quitting while loading writes nothing: the save on disk is still exactly what was read.
        private void OnApplicationQuit() { if (_started) Save(); }

        // ------------------------------------------------------------------ loop

        private void Update()
        {
            // The loading screen is driven from here, so it keeps moving between the startup steps.
            if (Loading != null && !Loading.Removed) Loading.Tick(Time.unscaledDeltaTime);
            if (!_started) return;
            UpdatePostExposure();
            _settleTimer += Time.unscaledDeltaTime;
            if (_settleTimer >= 0.25f)
            {
                _settleTimer = 0f;
                var report = Game.Settle(NowMs, true);
                // A new week brings a new weekly event: the Command tab's card shows it at once.
                var weekly = Game.CurrentEvent();
                int week = weekly != null ? weekly.WeekPlus1 : 0;
                if (week != _eventWeek)
                {
                    _eventWeek = week;
                    StructureVersion++;
                }
                Announce(report);
            }

            // v0.30.0: catch payouts are pulled every frame, outside the settle timer, so one paid
            // inside a command's own settle, a scripted Advance or a short resume still reaches the
            // HUD. They wait while the welcome-back summary is up and land once it is dismissed.
            if (Game.HasCatchReports && OfflineReport == null) Announce(null, Game.TakeCatchReports());
            UpdateMusic();

            _saveTimer += Time.unscaledDeltaTime;
            if (_saveTimer >= 10f)
            {
                _saveTimer = 0f;
                Save();
            }
        }

        /// <summary>
        /// What a settlement finished, told to the player: reached milestones become one full-width
        /// banner under the resource bar (Hud.MilestoneBanner), every other finished job a toast. One
        /// sound however many finished together (see the overload).
        /// Also used by the scripted smoke run to check the routing.
        /// </summary>
        public void Announce(SettleReport report)
        {
            Announce(report, null);
        }

        /// <summary>
        /// A settlement's report and the catches that paid out with it (v0.30.0; either may be null or
        /// empty). Finished jobs go to toasts and milestones to the banner as before; catches pop at
        /// the station (Hud.ShowCatches, a golden one also gets a banner). Then exactly ONE sound for
        /// everything that landed together, by priority: Golden, then a breakpoint (the reward sound,
        /// as in v0.29.0), then Reward (a milestone or a catch), TierUp (a station level or a colony
        /// tier), Research, Jump, LevelDone (a facility or hauler level), and Complete for the rest.
        /// A breakpoint or a catch payout is also a firm vibration (Haptics).
        /// </summary>
        public void Announce(SettleReport report, List<CatchReport> catches)
        {
            bool jobs = report != null && report.Completed.Count > 0;
            bool caught = catches != null && catches.Count > 0;
            if (!jobs && !caught) return;
            StructureVersion++;
            bool milestone = false, breakpoint = false;
            if (jobs)
            {
                // The report announces each milestone as a line too ("Milestone reached: ..."): those lines go to the banner.
                var bannerLines = new List<string>(report.Milestones.Count);
                foreach (int id in report.Milestones) bannerLines.Add(Strings.F("job.milestone_reached", Strings.MilestoneName(id)));
                foreach (string line in report.Completed)
                    if (!bannerLines.Contains(line)) Hud.Toast(line);
                if (report.Milestones.Count > 0) Hud.MilestoneBanner(report.Milestones);
                // v0.29.0: a breakpoint reached is a reward too: the reward sound and a flare, not the routine chime.
                if (report.Breakpoints.Count > 0) Hud.CelebrateBreakpoint();
                milestone = report.Milestones.Count > 0;
                breakpoint = report.Breakpoints.Count > 0;
            }
            bool golden = false;
            if (caught)
            {
                Hud.ShowCatches(catches);
                foreach (var c in catches) if (c != null && c.Kind == TransientKind.GoldenDerelict) golden = true;
            }
            AudioDirector.Fx(AnnounceSound(report, jobs, golden, breakpoint, milestone || caught));
            if (breakpoint || caught) Haptics.Strong();
        }

        /// <summary>The one sound of an announcement, by the priority given at Announce.</summary>
        private static Sfx AnnounceSound(SettleReport report, bool jobs, bool golden, bool breakpoint, bool reward)
        {
            if (golden) return Sfx.Golden;
            // The breakpoint slot: v0.29.0's reward sound (a sound of its own arrives with v0.29.1).
            if (breakpoint) return Sfx.Reward;
            if (reward) return Sfx.Reward;
            bool tier = false, research = false, jump = false, level = false;
            if (jobs)
            {
                for (int i = 0; i < report.Completed.Count; i++)
                {
                    switch (report.KindAt(i))
                    {
                        case CompletionKind.Station:
                        case CompletionKind.Tier: tier = true; break;
                        case CompletionKind.Research: research = true; break;
                        case CompletionKind.Jump: jump = true; break;
                        case CompletionKind.Facility:
                        case CompletionKind.Hauler: level = true; break;
                    }
                }
            }
            if (tier) return Sfx.TierUp;
            if (research) return Sfx.Research;
            if (jump) return Sfx.Jump;
            if (level) return Sfx.LevelDone;
            return Sfx.Complete;
        }

        /// <summary>
        /// The music (v0.30.0): built the first time either verb is unlocked where the verbs show,
        /// and the generative bed playing while that holds. Per frame.
        /// </summary>
        private void UpdateMusic()
        {
            bool wanted = Hud != null && Hud.VerbsShown && Game != null && (Game.TransientsUnlocked || Game.OverdriveUnlocked);
            if (wanted && !_musicPrepared)
            {
                _musicPrepared = true;
                AudioDirector.PrepareMusic();
            }
            AudioDirector.SetBed(wanted);
        }

        private bool _musicPrepared;

        // ------------------------------------------------------------------ commands and selection

        /// <summary>Runs a command result through the common feedback path, with <paramref name="okSound"/> on success.</summary>
        public bool Run(Err result, Sfx okSound = Sfx.Confirm)
        {
            if (result == Err.Ok)
            {
                StructureVersion++;
                AudioDirector.Fx(okSound);
                // The Next strip then celebrates a goal this reached without a second sound.
                if (Hud != null) Hud.NoteActionSound();
                return true;
            }
            Hud.Toast(Format.ErrorText(result));
            AudioDirector.Fx(Sfx.Deny);
            return false;
        }

        public void SetTab(Tab tab)
        {
            Tab = tab;
            StructureVersion++;
        }

        public void SelectBody(int bodyId)
        {
            SelectedBody = bodyId;
            SelectedAnomaly = -1;
            StationSelected = false;
            SelectedSlot = -1;
            Tab = Tab.Map;
            StructureVersion++;
        }

        public void SelectStation()
        {
            StationSelected = true;
            SelectedBody = -1;
            SelectedAnomaly = -1;
            Tab = Tab.Command;
            StructureVersion++;
        }

        public void ClearSelection()
        {
            if (GalaxyOpen) { SelectedStar = -1; StructureVersion++; return; }
            if (FocusedBody >= 0) { SelectedSlot = -1; }
            else { SelectedBody = -1; StationSelected = false; SelectedAnomaly = -1; }
            StructureVersion++;
        }

        public void FocusBody(int bodyId)
        {
            ViewSystem = WorldGenerator.SystemOf(bodyId);
            FocusedBody = bodyId;
            SelectedBody = bodyId;
            SelectedAnomaly = -1;
            SelectedSlot = -1;
            StationSelected = false;
            Tab = Tab.Map;
            StructureVersion++;
            World.OnFocusChanged();
        }

        public void BackToSystem()
        {
            FocusedBody = -1;
            SelectedSlot = -1;
            StructureVersion++;
            World.OnFocusChanged();
        }

        public void SelectSlot(int slot)
        {
            SelectedSlot = slot;
            Tab = Tab.Map;
            StructureVersion++;
        }

        public void OpenGalaxy()
        {
            GalaxyOpen = true;
            SelectedStar = ViewSystem;
            FocusedBody = -1; SelectedBody = -1; SelectedSlot = -1; StationSelected = false; SelectedAnomaly = -1;
            Tab = Tab.Map;
            StructureVersion++;
            World.OnFocusChanged();
        }

        public void CloseGalaxy()
        {
            GalaxyOpen = false;
            SelectedStar = -1;
            StructureVersion++;
            World.OnFocusChanged();
        }

        public void SelectStar(int index)
        {
            SelectedStar = index;
            Tab = Tab.Map;
            StructureVersion++;
        }

        /// <summary>Leaves the galaxy map for an open star system.</summary>
        public void OpenSystem(int index)
        {
            if (!Game.IsSystemUnlocked(index)) return;
            GalaxyOpen = false;
            SelectedStar = -1;
            if (index != ViewSystem) SwitchSystem(index);
            else
            {
                StructureVersion++;
                World.OnFocusChanged();
            }
        }

        public void SwitchSystem(int index)
        {
            if (!Game.IsSystemUnlocked(index)) return;
            GalaxyOpen = false;
            SelectedStar = -1;
            ViewSystem = index;
            FocusedBody = -1; SelectedBody = -1; SelectedSlot = -1; StationSelected = false; SelectedAnomaly = -1;
            StructureVersion++;
            World.Rebuild();
        }

        /// <summary>Selects an anomaly in the system view and opens its drawer.</summary>
        public void SelectAnomaly(int id)
        {
            SelectedAnomaly = id;
            SelectedBody = -1;
            StationSelected = false;
            SelectedSlot = -1;
            Tab = Tab.Map;
            StructureVersion++;
        }

        /// <summary>Shows an anomaly from anywhere (the Fleet tab): its star system, then its drawer.</summary>
        public void OpenAnomaly(int id)
        {
            int system = AnomalyGenerator.SystemOf(id);
            if (!Game.IsSystemUnlocked(system)) return;
            if (GalaxyOpen) CloseGalaxy();
            if (FocusedBody >= 0) BackToSystem();
            if (system != ViewSystem) SwitchSystem(system);
            SelectAnomaly(id);
        }

        /// <summary>Editor and scripted-check tool: pretend the app was closed for a while. Not reachable in a build.</summary>
        public void DebugSkipAway(long ms)
        {
            if (!DebugTools && !SmokeMode) return;
            DebugOffsetMs += ms;
            SettleAfterAbsence();
        }
    }
}
