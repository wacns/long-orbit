using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>One startup step and the time it took.</summary>
    public struct StartupTiming
    {
        /// <summary>The step's name: one of Strings.LoadingSteps.</summary>
        public string Step;
        public float Ms;
    }

    /// <summary>
    /// Staged startup. Start() used to do everything before the first frame, which on a phone left
    /// the last splash frame on screen for seconds. Now Start only builds the loading screen, and
    /// the work runs here in named steps, a slice at a time, so the screen keeps repainting:
    ///
    ///   settings   the graphics quality setting (the rendering set-up itself is done in Start, before the first frame)
    ///   save       reading the save (or starting a new game)
    ///   catch_up   settling the time spent away, in one call exactly as before
    ///   sounds     synthesising the sound clips, one per slice, then the camera rig and the audio director
    ///   art        loading the detail texture layers (ArtCatalog), a slice per texture; without
    ///              them the game keeps its procedural look
    ///   world      generating the first view's procedural meshes, a batch per slice
    ///   shaders    putting the sky, then the star system, then one of everything that only appears
    ///              later on stage, and drawing each for a frame or more under the loading screen
    ///              (WorldView.Warmup)
    ///   interface  building the HUD and letting it lay out and draw its text
    ///   reveal     back to the game's frame rate
    ///
    /// Then the bar reaches 100, <see cref="OnStartupFinished"/> runs, the screen fades and
    /// <see cref="Ready"/> turns true. The order of side effects is the old Start's: rendering
    /// set-up, quality and its Settings.Changed subscription, the game, the time away, camera rig,
    /// audio, world, HUD, started, recovery toasts. Until then _started is false, so Update, pause
    /// and quit do not touch the game, the view or the HUD (and nothing is saved).
    ///
    /// A step that throws is logged and the screen shows a line and a Retry button; Retry takes down
    /// whatever was built and runs the sequence again.
    /// </summary>
    public sealed partial class GameApp
    {
        private sealed class StartupStep
        {
            public string Name;
            /// <summary>Share of the progress bar, in proportion to the step's usual cost on a phone.</summary>
            public float Weight;
            /// <summary>Draw a frame with the step's line before its work starts (steps that can block for long).</summary>
            public bool PaintFirst;
            public Func<IEnumerator> Run;
        }

        /// <summary>A slice of step work longer than this ends at the next chance, so a frame is drawn.</summary>
        private const long SliceBudgetMs = 12;
        /// <summary>Frames are only waits while loading: run them at the display's rate, not the game's 30.</summary>
        private const int LoadingFrameRate = 60;
        /// <summary>Frames the new HUD gets under the loading screen: panels are built on its first Update, text is laid out and drawn after.</summary>
        private const int HudSettleFrames = 3;
        /// <summary>The scripted runs hold the loading screen after this step until they have captured it.</summary>
        private const string HoldAfterStep = "world";
        /// <summary>Safety limits in seconds, so neither a scripted hold nor the minimum display time can ever keep the game shut.</summary>
        private const float HoldLimitSeconds = 20f, RevealLimitSeconds = 4f;

        /// <summary>The loading screen. Stays readable (Removed, PeakPercent, MissingKeys) after it has gone; null only if it could not be built.</summary>
        public LoadingScreen Loading { get; private set; }

        /// <summary>
        /// True once startup has finished and the loading screen has gone: the HUD is on screen and
        /// the player has control. The scripted runs wait for this.
        /// </summary>
        public bool Ready { get; private set; }

        /// <summary>
        /// Raised once by <see cref="OnStartupFinished"/>, when the game is loaded, built and running
        /// and the loading screen is about to fade.
        /// </summary>
        public event Action StartupFinished;

        /// <summary>How long each startup step took, in the order they ran. Complete once Ready.</summary>
        public IList<StartupTiming> StartupTimings { get { return _timings; } }

        /// <summary>Time the startup steps took together, in milliseconds (waits for the minimum display time and the fade are not counted).</summary>
        public float StartupTotalMs { get; private set; }

        /// <summary>From Start to Ready in milliseconds, everything included. 0 until Ready.</summary>
        public float StartupWallMs { get; private set; }

        /// <summary>The step that failed and why, while the Retry button is showing; otherwise null.</summary>
        public string StartupError { get; private set; }

        /// <summary>
        /// Scripted runs only (ignored otherwise): while true the startup waits after the "world" step,
        /// with the loading screen part-way, so the run can capture it. The runner clears it.
        /// </summary>
        [NonSerialized] public bool HoldLoadingScreen;

        /// <summary>True while the startup is waiting at that hold: the bar is at rest and nothing is loading.</summary>
        public bool HoldingLoadingScreen { get; private set; }

        private StartupStep[] _steps;
        private readonly List<StartupTiming> _timings = new List<StartupTiming>();
        private readonly System.Diagnostics.Stopwatch _slice = new System.Diagnostics.Stopwatch();
        private System.Diagnostics.Stopwatch _sinceStart;
        private float _preludeMs, _stepFrom, _stepSpan;
        private bool _renderingConfigured, _retryPressed, _pausedWhileLoading, _resumedWhileLoading;

        /// <summary>"settings 3 ms, save 12 ms, ..., total 840 ms": the timings on one line.</summary>
        public string StartupSummary()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            foreach (var t in _timings) sb.Append(t.Step).Append(' ').Append(t.Ms.ToString("0", inv)).Append(" ms, ");
            sb.Append("total ").Append(StartupTotalMs.ToString("0", inv)).Append(" ms");
            return sb.ToString();
        }

        // ------------------------------------------------------------------ the sequence

        /// <summary>Called at the end of Start: shows the loading screen and starts the steps. Nothing slow happens before the first frame.</summary>
        private void BeginStartup(float preludeMs)
        {
            _preludeMs = preludeMs;
            _sinceStart = System.Diagnostics.Stopwatch.StartNew();
            _steps = new[]
            {
                Step("settings", 2f, false, StepSettings),
                Step("save", 6f, true, StepSave),
                Step("catch_up", 10f, true, StepCatchUp),
                Step("sounds", 12f, true, StepSounds),
                Step("art", 8f, true, StepArt),
                Step("world", 22f, true, StepWorld),
                Step("shaders", 30f, true, StepShaders),
                Step("interface", 16f, true, StepInterface),
                Step("reveal", 2f, false, StepReveal),
            };
            try
            {
                Loading = new LoadingScreen(Document, Logo);
                Loading.SetStep(StepLine(_steps[0]));
            }
            catch (Exception e)
            {
                // Without a loading screen the game still starts; it just starts behind a still frame, as it used to.
                Debug.LogError("[LongOrbit] startup: the loading screen could not be built: " + e);
                Loading = null;
            }
            StartCoroutine(StartupRoutine());
        }

        private static StartupStep Step(string name, float weight, bool paintFirst, Func<IEnumerator> run)
        {
            return new StartupStep { Name = name, Weight = weight, PaintFirst = paintFirst, Run = run };
        }

        private static string StepLine(StartupStep step) { return Strings.T(Strings.LoadingStepKey(step.Name)); }

        /// <summary>Progress inside the running step, 0 to 1.</summary>
        private void StepProgress(float share)
        {
            if (Loading != null) Loading.SetProgress(_stepFrom + _stepSpan * Mathf.Clamp01(share));
        }

        /// <summary>True when the running step has worked long enough that a frame should be drawn before it goes on.</summary>
        private bool SliceSpent() { return _slice.ElapsedMilliseconds >= SliceBudgetMs; }

        private IEnumerator StartupRoutine()
        {
            // The loading screen is drawn before any work starts. Two frames: a phone shows a
            // finished frame one swap late.
            yield return null;
            yield return null;

            float totalWeight = 0f;
            foreach (var s in _steps) totalWeight += s.Weight;

            while (true)
            {
                Exception failure = null;
                string failedStep = null;
                float weightDone = 0f, totalMs = 0f;
                _timings.Clear();

                foreach (var step in _steps)
                {
                    _stepFrom = weightDone / totalWeight;
                    _stepSpan = step.Weight / totalWeight;
                    if (Loading != null) Loading.SetStep(StepLine(step));
                    StepProgress(0f);
                    if (step.PaintFirst) yield return null;

                    // Steps yield null to have a frame drawn and nothing else. They are stepped by
                    // hand, so that an exception anywhere in one lands here and not in Unity's
                    // coroutine runner, which would leave the loading screen up for ever.
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    IEnumerator run = null;
                    while (true)
                    {
                        bool more;
                        _slice.Restart();
                        try
                        {
                            if (run == null) run = step.Run();
                            more = run.MoveNext();
                        }
                        catch (Exception e)
                        {
                            failure = e;
                            failedStep = step.Name;
                            break;
                        }
                        if (!more) break;
                        yield return null;
                    }
                    if (failure != null) break;

                    float ms = (float)watch.Elapsed.TotalMilliseconds;
                    if (_timings.Count == 0) ms += _preludeMs;   // Start's own part: settings and the command line
                    _timings.Add(new StartupTiming { Step = step.Name, Ms = ms });
                    totalMs += ms;
                    Debug.Log("[LongOrbit] startup: " + step.Name + " " + ms.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
                    weightDone += step.Weight;
                    StepProgress(1f);

                    if (step.Name == HoldAfterStep && SmokeMode)
                    {
                        float held = 0f;
                        while (HoldLoadingScreen && held < HoldLimitSeconds)
                        {
                            HoldingLoadingScreen = true;
                            held += Time.unscaledDeltaTime;
                            yield return null;
                        }
                        HoldingLoadingScreen = false;
                        HoldLoadingScreen = false;
                    }
                }

                if (failure == null)
                {
                    StartupTotalMs = totalMs;
                    Debug.Log("[LongOrbit] startup: total " + totalMs.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms");
                    break;
                }

                Debug.LogError("[LongOrbit] startup: " + failedStep + " failed: " + failure);
                StartupError = failedStep + ": " + failure.Message;
                // What was built so far must not run on while the button waits: a view or a HUD whose
                // Init threw half-way has its _app set and would throw again in every frame. Disabled,
                // they get no Update or LateUpdate, also not in the frame of the Retry press, where
                // TearDownStartup clears the game under them before their Destroy has taken effect.
                if (Hud != null) Hud.enabled = false;
                if (World != null) World.enabled = false;
                if (Loading == null) yield break;   // nothing to show the button on
                // Hud.Init empties the document root; if it threw after that, the screen has to go back in.
                Loading.BringToFront();
                _retryPressed = false;
                Loading.ShowError(() => _retryPressed = true);
                while (!_retryPressed) yield return null;
                _retryPressed = false;

                StartupError = null;
                Loading.HideError();
                TearDownStartup();
                yield return null;   // destroyed components and objects are gone at the end of the frame
                Loading.Restart();
                yield return null;
            }

            // Every step is done. The bar runs to 100 and the screen stays for its minimum time
            // (counted from when it could first be seen), so it never just flashes by.
            if (Loading != null)
            {
                Loading.SetProgress(1f);
                float waited = 0f;
                while (!Loading.Removed && waited < RevealLimitSeconds
                       && (!Loading.CaughtUp || Loading.Percent < 100 || Loading.SecondsInView < LoadingScreen.MinimumSeconds))
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
                Loading.ShowFull();   // already there, unless the limit above cut the wait short
                // The fade's first frame shows the full bar. With reduced motion there is no fade and
                // the screen goes at once, possibly in the slice that set 100: draw it once first.
                if (Settings.ReducedMotion && !Loading.Removed) yield return null;
            }

            FinishStartup();

            if (Loading != null)
            {
                Loading.BringToFront();   // above anything OnStartupFinished added
                Loading.BeginFade();
                float waited = 0f;
                while (!Loading.Removed && waited < RevealLimitSeconds)
                {
                    waited += Time.unscaledDeltaTime;
                    yield return null;
                }
                Loading.Remove();
            }
            Ready = true;
            // The introduction (or the welcome-back summary) begins once the loading screen is gone,
            // never underneath it.
            if (Hud != null)
            {
                try { Hud.BeginOpening(); }
                catch (Exception e) { Debug.LogError("[LongOrbit] startup: the opening failed to begin: " + e); }
            }
            StartupWallMs = _preludeMs + (float)_sinceStart.Elapsed.TotalMilliseconds;
            Debug.Log("[LongOrbit] startup: ready " + StartupWallMs.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " ms after launch");
        }

        /// <summary>The game goes live: the same last lines as the old Start, then the seam for an intro.</summary>
        private void FinishStartup()
        {
            // The app was sent to the background and brought back while loading: settle that
            // absence the way OnApplicationPause does once the game is running.
            if (_resumedWhileLoading && Game != null)
            {
                var earlier = OfflineReport;
                SettleAfterAbsence();
                // Keep the longer absence for the welcome-back summary (the one from before launch, normally).
                if (earlier != null && OfflineReport != null && earlier.ElapsedMs > OfflineReport.ElapsedMs) OfflineReport = earlier;
            }
            _pausedWhileLoading = false;
            _resumedWhileLoading = false;

            _started = true;
            if (RecoveredFromBackup) Hud.Toast(Strings.T("app.save_restored"));
            else if (UnreadableSaveCopy != null && !LoadedFromSave) Hud.Toast(Strings.T("app.save_unreadable"));

            try { OnStartupFinished(); }
            catch (Exception e)
            {
                // Whatever hooks in here must not be able to leave the loading screen up.
                Debug.LogError("[LongOrbit] startup: a StartupFinished handler failed: " + e);
            }
        }

        /// <summary>
        /// THE SEAM FOR AN INTRO, TUTORIAL OR STORY. Called exactly once, when loading has finished:
        /// the game is loaded and settled, the star system and the HUD exist and are running
        /// (Game, World, Hud, Audio are all set), and the loading screen still covers everything at
        /// 100%. It starts to fade as soon as this returns, and it takes every pointer event until
        /// it has gone, so the player has no control yet.
        ///
        /// Put an opening here, or subscribe to <see cref="StartupFinished"/>: whatever is added to
        /// the HUD's document root now is what the fade reveals (the loading screen is moved back on
        /// top of it). <see cref="Ready"/> turns true when the loading screen has gone.
        /// </summary>
        private void OnStartupFinished()
        {
            if (StartupFinished != null) StartupFinished();
        }

        // ------------------------------------------------------------------ the steps

        private IEnumerator StepSettings()
        {
            // Start has normally done this already, before the first frame. Here only if it failed
            // there. Never twice: that would take the lowered render scale for the pipeline asset's own.
            if (!_renderingConfigured)
            {
                ConfigureRendering();
                _renderingConfigured = true;
            }
            ApplyQuality();
            Settings.Changed -= ApplyQuality;
            Settings.Changed += ApplyQuality;
            // ApplyQuality has just set the game's frame rate (30 on a phone). While loading, a frame
            // is only a wait between slices of work; StepReveal applies the quality again.
            if (Application.targetFrameRate < LoadingFrameRate) Application.targetFrameRate = LoadingFrameRate;
            yield break;
        }

        private IEnumerator StepSave()
        {
            if (Smoke == SmokePhase.Full) Game = Game.NewGame(GameConfig.CreateDefault(), 12345, NowMs);
            else if (Smoke == SmokePhase.Save)
            {
                if (File.Exists(SavePath)) File.Delete(SavePath);
                Game = Game.NewGame(GameConfig.CreateDefault(), 12345, NowMs);
            }
            else LoadOrCreate();
            yield break;
        }

        private IEnumerator StepCatchUp()
        {
            // One call, as before: the rules settle an absence as a whole, and splitting it over
            // frames could change the result. After hours away this is the one long slice.
            if (LoadedFromSave) SettleAfterAbsence();
            yield break;
        }

        private IEnumerator StepSounds()
        {
            // A clip per slice. AudioDirector.Awake calls SoundBank.Build, which then finds them all made.
            while (!SoundBank.BuildStep())
            {
                StepProgress(SoundBank.BuildProgress);
                if (SliceSpent()) yield return null;
            }
            Rig = gameObject.AddComponent<CameraRig>();
            Rig.Cam = Cam;
            Audio = gameObject.AddComponent<AudioDirector>();
        }

        private IEnumerator StepArt()
        {
            // ArtCatalog never throws and never logs an error: anything missing leaves the
            // procedural look in place (_LO_ArtReady 0) and the startup goes on.
            var load = ArtCatalog.LoadAsync();
            while (load.MoveNext())
            {
                StepProgress(ArtCatalog.Progress);
                yield return null;
            }
        }

        private IEnumerator StepWorld()
        {
            // Only the meshes: MeshFactory caches them, so WorldView.Init (next step) finds them ready.
            var meshes = WorldView.PrepareMeshes(this);
            while (meshes.MoveNext())
            {
                StepProgress(meshes.Current);
                if (SliceSpent()) yield return null;
            }
        }

        private IEnumerator StepShaders()
        {
            // The star system goes on stage here, so that the frames in which its shaders are
            // compiled are drawn (and timed) in this step. Init is atomic, as it always was.
            World = gameObject.AddComponent<WorldView>();
            World.Init(this);

            // A shader is compiled in the frame that first draws something with it. So the stage
            // fills in three parts, each drawn by the real camera under the loading screen, and the
            // bar moves after each: one frame does not pay for everything while the bar stands still.
            const float frames = WorldView.WarmupFrames + 2;
            int drawn = 0;
            World.HoldSystem(true);
            yield return null;   // the sky and the star field
            StepProgress(++drawn / frames);
            World.HoldSystem(false);
            yield return null;   // the star system: star, corona, planets, atmospheres, station, orbit lines
            StepProgress(++drawn / frames);
            World.BeginWarmup();
            for (int frame = 0; frame < WorldView.WarmupFrames; frame++)
            {
                yield return null;   // one of everything that only appears later
                World.TickWarmup();
                StepProgress(++drawn / frames);
            }
            World.EndWarmup();
        }

        private IEnumerator StepInterface()
        {
            // The HUD takes the document root over: it records the panel scale as its base, empties
            // the root and applies the text size itself. All in this one slice, so no frame is
            // drawn without the loading screen or at another scale.
            if (Loading != null) Loading.HandOverToHud();
            Hud = gameObject.AddComponent<Hud>();
            Hud.Init(this);
            if (Loading != null) Loading.BringToFront();
            for (int frame = 0; frame < HudSettleFrames; frame++)
            {
                yield return null;
                StepProgress((frame + 1f) / HudSettleFrames);
            }
        }

        private IEnumerator StepReveal()
        {
            ApplyQuality();   // the game's own frame rate again
            yield break;
        }

        // ------------------------------------------------------------------ retry

        /// <summary>
        /// Takes down whatever a failed startup built, so the sequence can run again from the top:
        /// the HUD, the view and its objects, audio, the camera rig and the game itself. What was
        /// learned about the save on disk (an unreadable file set aside) is kept.
        /// </summary>
        private void TearDownStartup()
        {
            Settings.Changed -= ApplyQuality;
            if (Hud != null) Destroy(Hud);          // its OnDestroy hands the panel scale back
            if (World != null) Destroy(World);
            if (Audio != null) Destroy(Audio);
            foreach (var source in GetComponents<AudioSource>()) Destroy(source);
            if (Rig != null) Destroy(Rig);
            Hud = null; World = null; Audio = null; Rig = null;
            // Everything the view made (stars, sky, the system, warm-up objects) is a child of this object.
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);

            var root = Document != null ? Document.rootVisualElement : null;
            if (root != null)
            {
                root.Clear();
                if (Style != null) root.styleSheets.Remove(Style);
                root.RemoveFromClassList("root");
                root.RemoveFromClassList("hc");
                root.style.paddingLeft = StyleKeyword.Null; root.style.paddingRight = StyleKeyword.Null;
                root.style.paddingTop = StyleKeyword.Null; root.style.paddingBottom = StyleKeyword.Null;
            }
            if (Loading != null) Loading.BringToFront();

            Game = null;
            LoadedFromSave = false;
            RecoveredFromBackup = false;
            LoadedFingerprint = null;
            OfflineReport = null;
            PendingRefit = null;
            ViewSystem = 0; SelectedBody = -1; FocusedBody = -1; SelectedSlot = -1; StationSelected = false; SelectedAnomaly = -1; Tab = Tab.Map;
            GalaxyOpen = false; SelectedStar = -1;
            _savedRevision = -1;
            StructureVersion++;
        }
    }
}
