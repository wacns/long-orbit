using System;
using System.IO;
using Frontier.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Frontier.Client
{
    public enum Tab { Map, Colonies, Fleet, Research, Command }

    /// <summary>Which scripted check, if any, this launch is running.</summary>
    public enum SmokePhase { None, Full, Save, Load }

    /// <summary>
    /// Application shell: owns the rules engine, the clock, saving, and the small amount of UI
    /// state (which system, which world, which site) that the 3D view and the HUD both read.
    ///
    /// PROTOTYPE STUBS in this local slice, all to be replaced by the M5 backend:
    ///  - the clock is the device clock (untrusted);
    ///  - the save is a plain local JSON file (editable);
    ///  - commands run on the device instead of being sent to a server.
    /// </summary>
    public sealed class GameApp : MonoBehaviour
    {
        public static GameApp I { get; private set; }

        [Header("Assigned by the Frontier > Setup Project menu")]
        public Camera Cam;
        public Material ToonMaterial;
        public Material PlanetMaterial;
        public Material AtmosphereMaterial;
        public Material SolidMaterial;
        public Material AdditiveMaterial;
        public Material AlphaMaterial;
        public UIDocument Document;
        public StyleSheet Style;
        public Volume PostVolume;

        public Game Game { get; private set; }
        public WorldView World { get; private set; }
        public Hud Hud { get; private set; }
        public CameraRig Rig { get; private set; }

        // ---- shared UI state
        public Tab Tab = Tab.Map;
        public int ViewSystem;
        public int SelectedBody = -1;
        public bool StationSelected;
        public int FocusedBody = -1;
        public int SelectedSlot = -1;
        /// <summary>Bumped whenever the HUD has to rebuild its panels.</summary>
        public int StructureVersion;

        public SmokePhase Smoke { get; private set; }
        public bool SmokeMode { get { return Smoke != SmokePhase.None; } }
        /// <summary>Test hook: called with the state right after it has been written to disk.</summary>
        public Action<GameState> AfterSave;
        public bool LoadedFromSave { get; private set; }
        /// <summary>Fingerprint of the loaded state before any settlement (smoke load phase only).</summary>
        public string LoadedFingerprint { get; private set; }
        public bool DebugTools { get; private set; }
        public long DebugOffsetMs;
        public SettleReport OfflineReport;

        private const string SaveFile = "frontier_save_v1.json";
        private float _settleTimer, _saveTimer;
        private long _savedRevision = -1;
        private bool _started;
        private string _saveDir;

        public long NowMs { get { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + DebugOffsetMs; } }

        private string SavePath { get { return Path.Combine(_saveDir ?? Application.persistentDataPath, SaveFile); } }

        private void Awake() { I = this; }

        // Start rather than Awake: the UIDocument on another object must have created its root first.
        private void Start()
        {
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
                if (args[i] == "-clockoffset" && hasValue) long.TryParse(args[i + 1], out clockOffset);
                if (args[i] == "-debugtools") DebugTools = true;
            }
            if (Application.isEditor) DebugTools = true;
            // The clock offset and the save folder override exist only for the scripted checks.
            if (SmokeMode) DebugOffsetMs = clockOffset;
            if (Smoke == SmokePhase.Save || Smoke == SmokePhase.Load)
            {
                _saveDir = smokeDir;
                Directory.CreateDirectory(_saveDir);
            }

            ConfigureRendering();

            if (Smoke == SmokePhase.Full) Game = Game.NewGame(GameConfig.CreateDefault(), 12345, NowMs);
            else if (Smoke == SmokePhase.Save)
            {
                if (File.Exists(SavePath)) File.Delete(SavePath);
                Game = Game.NewGame(GameConfig.CreateDefault(), 12345, NowMs);
            }
            else LoadOrCreate();

            Rig = gameObject.AddComponent<CameraRig>();
            Rig.Cam = Cam;
            World = gameObject.AddComponent<WorldView>();
            World.Init(this);
            Hud = gameObject.AddComponent<Hud>();
            Hud.Init(this);
            _started = true;

            if (SmokeMode)
            {
                var smoke = gameObject.AddComponent<SmokeRunner>();
                smoke.OutputDir = smokeDir;
            }
        }

        private void ConfigureRendering()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null && !Application.isMobilePlatform)
            {
                // The mobile pipeline asset renders at 0.8 scale without MSAA. Desktop can afford better.
                urp.renderScale = 1f;
                urp.msaaSampleCount = 4;
            }
            if (PostVolume != null)
            {
                var profile = PostVolume.profile;   // instance copy, the asset stays untouched
                Bloom bloom;
                if (profile.TryGet(out bloom))
                {
                    bloom.active = true;
                    bloom.threshold.Override(0.95f);
                    bloom.intensity.Override(0.9f);
                    bloom.scatter.Override(0.72f);
                }
                MotionBlur blur;
                if (profile.TryGet(out blur)) blur.active = false;
                Vignette vignette;
                if (profile.TryGet(out vignette))
                {
                    vignette.active = true;
                    vignette.intensity.Override(0.28f);
                }
            }
        }

        // ------------------------------------------------------------------ save / load

        private void LoadOrCreate()
        {
            Game loaded = null;
            try
            {
                if (File.Exists(SavePath))
                {
                    var state = JsonUtility.FromJson<GameState>(File.ReadAllText(SavePath));
                    loaded = Game.FromState(GameConfig.CreateDefault(), state);
                    if (loaded == null) Debug.LogWarning("Save file could not be used; starting a new game.");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Could not read the save file: " + e.Message);
            }

            if (loaded != null)
            {
                Game = loaded;
                LoadedFromSave = true;
                if (Smoke == SmokePhase.Load) LoadedFingerprint = StateFingerprint.Of(loaded.State);
                SettleAfterAbsence();
            }
            else
            {
                StartNewGame();
            }
        }

        public void StartNewGame()
        {
            long seed = DateTime.UtcNow.Ticks ^ (long)UnityEngine.Random.Range(1, int.MaxValue);
            Game = Game.NewGame(GameConfig.CreateDefault(), seed, NowMs);
            ViewSystem = 0; SelectedBody = -1; FocusedBody = -1; SelectedSlot = -1; StationSelected = false; Tab = Tab.Map;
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

        public void Save()
        {
            // The full scripted run plays in memory and must never touch a save file.
            if (Smoke == SmokePhase.Full || Game == null) return;
            try
            {
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(Game.State));
                if (File.Exists(SavePath)) File.Delete(SavePath);
                File.Move(tmp, SavePath);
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
            if (!_started) return;
            if (paused) Save();
            else SettleAfterAbsence();
        }

        private void OnApplicationQuit() { Save(); }

        // ------------------------------------------------------------------ loop

        private void Update()
        {
            if (!_started) return;
            _settleTimer += Time.unscaledDeltaTime;
            if (_settleTimer >= 0.25f)
            {
                _settleTimer = 0f;
                var report = Game.Settle(NowMs, true);
                if (report.Completed.Count > 0)
                {
                    StructureVersion++;
                    foreach (string line in report.Completed) Hud.Toast(line);
                }
            }

            _saveTimer += Time.unscaledDeltaTime;
            if (_saveTimer >= 10f)
            {
                _saveTimer = 0f;
                Save();
            }
        }

        // ------------------------------------------------------------------ commands and selection

        /// <summary>Runs a command result through the common feedback path.</summary>
        public bool Run(Err result)
        {
            if (result == Err.Ok)
            {
                StructureVersion++;
                return true;
            }
            Hud.Toast(Format.ErrorText(result));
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
            StationSelected = false;
            SelectedSlot = -1;
            Tab = Tab.Map;
            StructureVersion++;
        }

        public void SelectStation()
        {
            StationSelected = true;
            SelectedBody = -1;
            Tab = Tab.Command;
            StructureVersion++;
        }

        public void ClearSelection()
        {
            if (FocusedBody >= 0) { SelectedSlot = -1; }
            else { SelectedBody = -1; StationSelected = false; }
            StructureVersion++;
        }

        public void FocusBody(int bodyId)
        {
            ViewSystem = WorldGenerator.SystemOf(bodyId);
            FocusedBody = bodyId;
            SelectedBody = bodyId;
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

        public void SwitchSystem(int index)
        {
            if (!Game.IsSystemUnlocked(index)) return;
            ViewSystem = index;
            FocusedBody = -1; SelectedBody = -1; SelectedSlot = -1; StationSelected = false;
            StructureVersion++;
            World.Rebuild();
        }

        /// <summary>PROTOTYPE DEBUG ONLY: pretend the app was closed for a while. Not available in release runs.</summary>
        public void DebugSkipAway(long ms)
        {
            if (!DebugTools && !SmokeMode) return;
            DebugOffsetMs += ms;
            SettleAfterAbsence();
        }
    }
}
