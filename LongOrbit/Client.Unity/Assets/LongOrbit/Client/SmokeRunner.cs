using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;

namespace LongOrbit.Client
{
    /// <summary>
    /// Scripted end-to-end checks of the built player. Three launches are supported:
    ///   -smoke &lt;folder&gt;        plays the whole loop in memory (fixed seed, never touches a save);
    ///   -smoke-save &lt;folder&gt;   plays the opening, then quits through the normal quit path so the
    ///                          real save code writes a file into that folder;
    ///   -smoke-load &lt;folder&gt;   starts from that file with "-clockoffset &lt;ms&gt;" to stand in for
    ///                          time spent away, and checks the loaded state and the return summary.
    /// Each writes screenshots and a result JSON and exits with 0 only if every check passed.
    ///
    /// GameApp adds the runner in Start, before anything is loaded. Every launch first watches the
    /// staged startup (CheckStartup): the loading screen is captured as 00_loading and checked, and
    /// the script itself starts only once the app reports Ready.
    ///
    /// The runs work with the screen off or the session locked: when Windows reports no display
    /// the HUD is drawn through a texture. See EnableHeadlessHud.
    /// </summary>
    public sealed partial class SmokeRunner : MonoBehaviour
    {
        public string OutputDir;

        private GameApp _app;
        private readonly List<string> _checks = new List<string>();
        private readonly List<string> _errors = new List<string>();
        private int _failed;
        private int _frames;
        private float _frameTime, _worstFrame;
        private string _summary = "run did not finish";
        private string _hudStart = "", _hudEnd = "";
        private bool _headless;
        /// <summary>True once the app is Ready: frame statistics cover the game, not the loading steps.</summary>
        private bool _playing;
        private string _startupSteps = "", _loadingScreen = "";

        private Game G { get { return _app.Game; } }
        private string FingerprintPath { get { return Path.Combine(OutputDir, "fingerprint.txt"); } }

        private IEnumerator Start()
        {
            _app = GameApp.I;
            Directory.CreateDirectory(OutputDir);
            Application.logMessageReceived += OnLog;
            yield return RunSafely(StartupThenScript());
        }

        /// <summary>
        /// Watches the startup, then plays the launch's script. The scripts read the HUD and the
        /// game in their first lines, so none of them is started before the app is Ready; if the
        /// startup fails or never finishes, the run ends there with the reason in the result.
        /// </summary>
        private IEnumerator StartupThenScript()
        {
            var startup = CheckStartup();
            while (startup.MoveNext()) yield return startup.Current;
            if (!_app.Ready) yield break;

            _playing = true;
            IEnumerator script = _app.Smoke == SmokePhase.Save ? RunSave()
                : _app.Smoke == SmokePhase.Load ? RunLoad()
                : _app.Smoke == SmokePhase.Recover ? RunRecover()
                : Run();
            while (script.MoveNext()) yield return script.Current;
        }

        private IEnumerator RunSafely(IEnumerator run)
        {
            while (true)
            {
                bool more;
                try { more = run.MoveNext(); }
                catch (Exception e)
                {
                    _errors.Add("Smoke script threw: " + e);
                    break;
                }
                if (!more) break;
                yield return run.Current;
            }
            Finish();
        }

        private void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                _errors.Add(type + ": " + condition);
        }

        private void Update()
        {
            if (!_playing) return;   // the loading steps are slow frames by design; StartupTimings reports them
            _frames++;
            _frameTime += Time.unscaledDeltaTime;
            if (_frames > 30 && Time.unscaledDeltaTime > _worstFrame) _worstFrame = Time.unscaledDeltaTime;
        }

        // ------------------------------------------------------------------ helpers

        private void Check(bool ok, string what)
        {
            _checks.Add((ok ? "PASS " : "FAIL ") + what);
            if (!ok) _failed++;
        }

        private void Advance(long ms)
        {
            _app.DebugOffsetMs += ms;
            G.Settle(_app.NowMs, true);
            _app.StructureVersion++;
        }

        private IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        /// <summary>
        /// v0.32.0: opens the Settings overlay the way the gear in the top bar does. The overlay is
        /// built on a later frame, so this waits two frames before a check presses anything inside.
        /// Every check that presses a Settings control or opens the Handbook comes through here, and
        /// closes the overlay with hud.CloseSettings() when it is done.
        /// </summary>
        private IEnumerator OpenSettings()
        {
            _app.Hud.OpenSettingsForCheck();
            yield return Frames(2);
        }

        /// <summary>
        /// v0.32.0: the Command tab has two views, Station and Goals, and opens on Goals when anything
        /// can be claimed, else on Station. A check that looks for a card on the Command tab lets the
        /// tab be entered first (two frames: the view is chosen as the tab is built), then shows the
        /// view that holds the card and waits two more frames for it to be built.
        /// </summary>
        private IEnumerator OnCommandView(CommandView view)
        {
            yield return Frames(2);
            _app.Hud.ShowCommandView(view);
            yield return Frames(2);
        }

        private IEnumerator Shot(string name)
        {
            yield return Frames(3);
            ScreenCapture.CaptureScreenshot(Path.Combine(OutputDir, name + ".png"));
            yield return Frames(3);
        }

        /// <summary>Waits for the splash screen to finish.</summary>
        private IEnumerator Prepare()
        {
            while (!UnityEngine.Rendering.SplashScreen.isFinished) yield return null;
            _headless = HeadlessTexture != null;
            yield return new WaitForSecondsRealtime(1.5f);
        }

        /// <summary>
        /// TEST HARNESS ONLY. When Windows reports no display (screen off, locked or disconnected
        /// session) the screen-space HUD panel gets a zero size and draws nothing. So that an
        /// unattended run can still check the HUD, it is rendered into a texture of the window
        /// size and drawn over the frame. Translucent panels come out slightly darker than on a
        /// real display.
        /// Called by GameApp before any UI is created (the loading screen is the first, then the HUD),
        /// so the panel never changes target (and its text is never regenerated) after the first frame.
        /// The texture is put on the frame by OnGUI below, which is why GameApp adds the runner in
        /// Start, before the loading screen, and not when the game is ready. Only when there really is no display:
        /// forcing this path while a display is present draws text at the wrong scale.
        /// </summary>
        public static void EnableHeadlessHudIfNoDisplay(PanelSettings panel)
        {
            if (HeadlessTexture != null || Display.displays[0].renderingWidth > 0) return;
            HeadlessTexture = new RenderTexture(Mathf.Max(64, Screen.width), Mathf.Max(64, Screen.height), 24, RenderTextureFormat.ARGB32);
            HeadlessTexture.Create();
            panel.targetTexture = HeadlessTexture;
            panel.clearColor = true;
            panel.colorClearValue = new Color(0, 0, 0, 0);
        }

        public static RenderTexture HeadlessTexture { get; private set; }

        private void OnGUI()
        {
            if (HeadlessTexture == null || Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), HeadlessTexture, ScaleMode.StretchToFill, true);
        }

        // ------------------------------------------------------------------ startup and loading screen

        /// <summary>Seconds the startup may take before the run gives up (the steps take a second or two).</summary>
        private const float StartupLimitSeconds = 120f;

        /// <summary>
        /// The staged startup, seen from outside. GameApp holds the loading screen part-way for a
        /// scripted run (HoldLoadingScreen), so it is on screen however fast the machine is: it is
        /// checked and captured there, released, and then followed to 100%, the fade and Ready.
        /// </summary>
        private IEnumerator CheckStartup()
        {
            float began = Time.realtimeSinceStartup;
            var loading = _app.Loading;
            Check(loading != null && !_app.Ready, "a loading screen is up before the game is ready");
            if (loading == null) _app.HoldLoadingScreen = false;

            // Unity's own splash covers the first frames; the loading screen follows it.
            while (!UnityEngine.Rendering.SplashScreen.isFinished && !StartupOver(began)) yield return null;

            int lastPercent = loading != null ? loading.Percent : 0;
            bool backwards = false;
            if (loading != null)
            {
                // Wait for the hold: the bar at rest on the figure of the steps done so far, and in view.
                while (!StartupOver(began) && _app.HoldLoadingScreen
                       && (!_app.HoldingLoadingScreen || !loading.CaughtUp || loading.FramesInView < 3))
                {
                    if (loading.Percent < lastPercent) backwards = true;
                    lastPercent = loading.Percent;
                    yield return null;
                }
                _headless = HeadlessTexture != null;
                Check(loading.Visible && !loading.Fading && _app.HoldingLoadingScreen,
                      "the loading screen is showing after the splash (" + loading.Percent + "%, \"" + loading.StepText + "\")");
                Check(loading.Percent > 0 && loading.Percent < 100, "it shows progress part-way while the game loads (" + loading.Percent + "%)");
                Check(loading.StepText.Length > 0 && !StringTable.IsMissing(loading.StepText), "it names the current step (\"" + loading.StepText + "\")");
                Check(loading.LayoutLooksValid(), "the loading screen covers the screen and its bar and texts have a size (" + loading.Diagnostics() + ")");
                Check(_app.Hud == null, "the loading screen is up before the HUD exists");
                Check(loading.UsesLogo, "the loading screen shows the rendered planet logo, not the plain fallback planet");
                var missing = loading.FindMissingKeys();
                Check(missing.Count == 0, "no missing string keys on the loading screen" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
                yield return Shot("00_loading");
                yield return MeasureBright();
                Check(_brightPixels > 110, "the loading screen is drawn: name, planet and percentage (" + _brightPixels + " bright pixels in the frame)");
                _loadingScreen = loading.Diagnostics();
            }

            // Let the startup go on, and follow it to the end.
            _app.HoldLoadingScreen = false;
            bool sawFull = false;
            string uncovered = null;
            while (!_app.Ready)
            {
                if (loading != null)
                {
                    if (loading.Percent < lastPercent) backwards = true;
                    lastPercent = loading.Percent;
                    if (!loading.Removed)
                    {
                        // The bar only moves in Update and in the startup's own slices, so a 100 found here with the screen in the panel gets a frame.
                        if (loading.Visible && loading.Percent == 100) sawFull = true;
                        // Hud.Init empties the document root and the screen is put back in the same
                        // slice of work: from here it must never be found missing or under the HUD.
                        if (uncovered == null && !loading.OnTop)
                            uncovered = (loading.Visible ? "under another element" : "not in the panel") + " at " + loading.Percent + "%, \"" + loading.StepText + "\"";
                    }
                }
                if (_app.StartupError != null)
                {
                    // The player would see the Retry button here; an unattended run must not wait on it.
                    _errors.Add("Startup failed at " + _app.StartupError);
                    _summary = "startup failed";
                    yield break;
                }
                if (Time.realtimeSinceStartup - began > StartupLimitSeconds)
                {
                    _errors.Add("Startup did not finish within " + StartupLimitSeconds + " s" + (loading != null ? " (" + loading.Diagnostics() + ")" : ""));
                    _summary = "startup did not finish";
                    yield break;
                }
                yield return null;
            }

            if (loading != null)
            {
                Check(!backwards, "the loading percentage never went backwards");
                Check(loading.PeakPercent == 100 && sawFull, "the loading screen reached 100% before it went away (peak " + loading.PeakPercent + "%"
                      + (sawFull ? "" : ", never seen on screen at 100%") + ")");
                Check(uncovered == null, "the loading screen stayed on top until it had gone, also while the HUD was built"
                      + (uncovered != null ? " (" + uncovered + ")" : ""));
                Check(loading.MissingKeys.Count == 0, "no step of the loading screen showed a missing string key"
                      + (loading.MissingKeys.Count > 0 ? " (" + string.Join(", ", loading.MissingKeys) + ")" : ""));
                Check(loading.Removed && !loading.Visible && _app.Document.rootVisualElement.Q(LoadingScreen.OverlayName) == null,
                      "the loading screen is gone before the first HUD check");
            }
            Check(_app.Hud != null && _app.World != null && _app.Game != null && _app.Audio != null, "the game, the view, the HUD and audio exist once the app is ready");

            var timings = _app.StartupTimings;
            bool everyStep = timings.Count == Strings.LoadingSteps.Length;
            for (int i = 0; everyStep && i < timings.Count; i++) everyStep = timings[i].Step == Strings.LoadingSteps[i] && timings[i].Ms >= 0f;
            _startupSteps = _app.StartupSummary();
            Check(everyStep && _app.StartupTotalMs > 0f, "every startup step ran in order and was timed (" + _startupSteps + ")");
        }

        /// <summary>True when there is no point in waiting for the loading screen any longer.</summary>
        private bool StartupOver(float began)
        {
            return _app.Ready || _app.StartupError != null || Time.realtimeSinceStartup - began > StartupLimitSeconds;
        }

        private int _brightPixels;

        /// <summary>
        /// Counts near-white pixels in the whole rendered frame, at the 540-wide scale MeasureText uses.
        /// On the loading screen only its own name, percentage and planet are that bright (the background
        /// is opaque deep indigo), so a low count means it was not drawn.
        /// </summary>
        private IEnumerator MeasureBright()
        {
            yield return new WaitForEndOfFrame();
            Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
            float scale = frame.width / 540f;
            Color32[] pixels = frame.GetPixels32();
            int count = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color32 c = pixels[i];
                if (c.r > 190 && c.g > 190 && c.b > 190) count++;
            }
            Destroy(frame);
            _brightPixels = Mathf.RoundToInt(count / (scale * scale));
        }

        /// <summary>
        /// Checks that real pointer input is wired up: the UI input module exists and its pointer,
        /// click and scroll actions are enabled, with a touchscreen binding for phones. This
        /// proves the wiring only. Whether a real finger or mouse reaches the HUD still has to be
        /// tried by hand; the scripted runs press buttons through UI events instead.
        /// </summary>
        private void CheckInputWiring()
        {
            var system = EventSystem.current;
            var module = system != null ? system.GetComponent<InputSystemUIInputModule>() : null;
            Check(module != null, "UI input module is present and current");
            if (module == null) return;
            Check(module.actionsAsset != null, "UI input module has an actions asset");
            Check(module.point != null && module.point.action != null && module.point.action.enabled, "pointer position action is enabled");
            Check(module.leftClick != null && module.leftClick.action != null && module.leftClick.action.enabled, "click action is enabled");
            Check(module.scrollWheel != null && module.scrollWheel.action != null && module.scrollWheel.action.enabled, "scroll action is enabled");
            bool touch = false, mouse = false;
            if (module.point != null && module.point.action != null)
                foreach (var binding in module.point.action.bindings)
                {
                    string path = binding.effectivePath ?? "";
                    if (path.Contains("Touchscreen")) touch = true;
                    if (path.Contains("Mouse")) mouse = true;
                }
            Check(touch, "pointer action is bound to the touchscreen");
            Check(mouse, "pointer action is bound to the mouse");
        }

        private int _textPixels;

        /// <summary>
        /// Counts near-white pixels in the resource bar of the rendered frame. The four balances
        /// are always drawn there in white, so a low count means the HUD text is missing or
        /// scrambled, which no layout or button check can see.
        /// </summary>
        private IEnumerator MeasureText()
        {
            yield return new WaitForEndOfFrame();
            Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture();
            float scale = frame.width / 540f;
            int x0 = Mathf.RoundToInt(30 * scale), x1 = Mathf.RoundToInt(520 * scale);
            int yTop = frame.height - Mathf.RoundToInt(18 * scale), yBottom = frame.height - Mathf.RoundToInt(52 * scale);
            Color32[] pixels = frame.GetPixels32();
            int count = 0;
            for (int y = yBottom; y < yTop; y++)
                for (int x = x0; x < x1; x++)
                {
                    Color32 c = pixels[y * frame.width + x];
                    if (c.r > 190 && c.g > 190 && c.b > 190) count++;
                }
            Destroy(frame);
            _textPixels = Mathf.RoundToInt(count / (scale * scale));
        }

        private int BodyOfType(BodyType type)
        {
            var sys = G.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        /// <summary>Runs the same picking code a finger tap reaches, at the screen position of a world point.</summary>
        private void Tap(Vector3 world)
        {
            Vector3 screen = _app.Cam.WorldToScreenPoint(world);
            _app.World.HandleTap(new Vector2(screen.x, screen.y));
        }

        // ------------------------------------------------------------------ full loop

        private IEnumerator Run()
        {
            var hud = _app.Hud;
            int rocky = BodyOfType(BodyType.Rocky), desert = BodyOfType(BodyType.Desert);
            TakeGuidance();
            yield return Prepare();
            yield return Shot("01_start");
            CheckGuideAtStart(rocky);
            _hudStart = hud.Diagnostics();
            Check(hud.LayoutLooksValid(), "HUD has a valid layout at start");
            CheckInputWiring();
            CheckSounds();
            yield return MeasureText();
            Check(_textPixels > 110, "HUD text is legible at start (" + _textPixels + " bright pixels in the resource bar)");
            CheckFeelAtStart();   // v0.28.0: the peek strip, the held-back Research tab

            // --- the galaxy map at the start: only home is open, its neighbours are charted
            Check(hud.Click("act-galaxy"), "Galaxy map button opens the map");
            Check(_app.GalaxyOpen, "galaxy map is showing");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("01b_galaxy_start");
            int neighbour = G.Galaxy.Neighbours(0)[0];
            Tap(_app.World.GalaxyStarWorld(neighbour));
            Check(_app.SelectedStar == neighbour, "tapping a star on the galaxy map selects it");
            yield return Frames(2);
            Check(!hud.Click("act-jump"), "a jump is not offered before the Jump Drive");
            yield return Shot("01c_galaxy_star_locked");
            Check(hud.Click("act-galaxy-close"), "Back button leaves the galaxy map");
            Check(!_app.GalaxyOpen, "back in the system view");
            yield return new WaitForSecondsRealtime(1.0f);

            // --- scan and discover, through taps and the HUD
            Tap(_app.World.BodyPosition(rocky));
            Check(_app.SelectedBody == rocky, "tapping a world selects it");
            yield return Shot("02_unsurveyed_world");
            Check(hud.Click("act-survey"), "Send scout button starts a survey");
            Check(G.FindMissionForBody(rocky) != null, "survey mission exists");
            Advance(2500);   // v0.29.0: the first survey takes 5 s, so the scout is still on its way here
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Shot("03_scout_en_route");
            Advance(4000);
            yield return Frames(3);
            Check(hud.Click("act-claim-survey"), "Collect survey button works");
            Check(G.FindBody(rocky).Surveyed, "world is surveyed");
            yield return Frames(3);
            // v0.28.0 review: the first survey's data is less than any project costs, so the Research
            // tab waits (it opens, with its reveal card, once Supply Line's data makes a project possible).
            Check(G.State.ResearchData > 0 && !hud.Shown("tab-research") && !hud.Has("reveal-card"),
                  "the first survey's " + Format.Compact(G.State.ResearchData, Units.Data) + " data keeps the Research tab held back: no project costs that little");
            var claimGuide = hud.GuideNow;
            Check(claimGuide.Kind == GuideKind.Button && claimGuide.Button == "contract-claim" && hud.GuideHighlights("contract-claim"),
                  "guide highlights the claim button once the survey is in (" + claimGuide + ")");
            Check(hud.Click("contract-claim"), "contract 1 claimed from the HUD");
            yield return CheckNextStrip("after contract 1");
            yield return Shot("04_surveyed_world");

            // --- colonize
            Check(hud.Click("act-outpost"), "Establish outpost button works");
            var colony = G.FindColonyOnBody(rocky);
            Check(colony != null, "outpost exists");
            yield return Frames(2);
            hud.Click("contract-claim");
            yield return Frames(2);
            Tap(new Vector3(60f, 0f, 60f));
            Check(_app.SelectedBody < 0, "tapping empty space clears the selection");
            Tap(_app.World.BodyPosition(rocky));
            Tap(_app.World.BodyPosition(rocky));
            Check(_app.FocusedBody == rocky, "a second tap on a colony world opens its close-up");
            yield return new WaitForSecondsRealtime(1.3f);
            yield return Shot("05_colony_empty");
            var siteGuide = hud.GuideNow;
            Check(G.State.ContractIndex == 2 && ((siteGuide.Kind == GuideKind.Site && siteGuide.Id == rocky && siteGuide.Slot >= 0)
                  || (siteGuide.Kind == GuideKind.Button && siteGuide.Button.StartsWith("build-"))),
                  "during Power Up the guide points at a building site or a build button (" + siteGuide + ")");
            Check(siteGuide.Kind != GuideKind.Site || _app.World.GuideShown, "the guided site has a ring");
            yield return CheckGuidanceOff();
            yield return CheckSheetStates(colony);   // v0.28.0: held-back cards, then peek, half and full on the first outpost

            // --- build
            Tap(_app.World.SitePosition(rocky, 0));
            Check(_app.SelectedSlot == 0, "tapping a building site selects it");
            yield return Shot("06_build_menu");
            Check(hud.GuideNow.Kind == GuideKind.Button && hud.GuideNow.Button == "build-Generator" && hud.GuideHighlights("build-Generator"),
                  "with an empty site open the guide highlights the Generator (" + hud.GuideNow + ")");
            yield return CheckGuidanceOff();   // this time with a highlighted button
            Check(!hud.Click("build-Refinery"), "Refinery is locked during the opening");
            Check(hud.Click("build-Generator"), "Generator can be built from the menu");
            Tap(_app.World.SitePosition(rocky, 1));
            Check(_app.SelectedSlot == 1, "tapping another site moves the selection");
            yield return Frames(2);
            // Two free sites for the Extractor and the Refinery still to come: a second Generator is held back, and the menu says why.
            Check(hud.ShowsText(Strings.F("hud.build.reserved", Strings.FacilityWithArticle(FacilityType.Extractor))),
                  "the second site explains that it is kept for the Extractor");
            yield return Shot("06b_second_site");
            Check(hud.Click("build-Extractor"), "Extractor can be built from the menu");
            yield return Shot("07_under_construction");
            Advance(12000);
            yield return Frames(2);
            hud.Click("contract-claim");
            Check(G.CountBuiltKinds(FacilityType.Generator, FacilityType.Extractor) == 2, "both facilities finished building");
            _app.SelectSlot(-1);

            // --- transport
            Check(hud.Click("tab-fleet"), "Fleet tab opens");
            yield return Frames(2);
            yield return RunLaunch();             // SmokeRunner.Buy (v0.29.0): hold to launch, the route editor, the first deliveries
            yield return CheckIncomeShown();      // v0.28.0: the income readouts once ore sells
            yield return CheckResearchReveal();   // v0.28.0: Supply Line's data opens the Research tab, with its card
            yield return RunBuyAmounts(rocky);    // SmokeRunner.Buy (v0.29.0): x1 / Next / Max

            Check(hud.Click("tab-map"), "Map tab opens");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("10_colony_running");
            _app.SelectSlot(1);
            yield return Shot("11_facility_panel");
            Check(hud.Click("act-slot-back"), "back to colony overview");
            Check(hud.Click("act-back"), "System view button returns to the system");
            yield return new WaitForSecondsRealtime(1.3f);
            yield return Shot("12_system_with_route");
            Check(hud.Click("act-view-colony"), "View outpost button opens the close-up");
            Check(_app.FocusedBody == rocky, "close-up is open again");
            _app.BackToSystem();

            // --- the rest of the loop, through the same commands the HUD issues
            // (same strategy as GameTests.ScriptedPlayerCompletesTheWholeLoop)
            long limit = _app.NowMs + 6 * 3600_000L;
            int guard = 0;
            while (!G.InCommissions && _app.NowMs < limit)
            {
                Advance(5000);
                long now = _app.NowMs;
                G.ClaimContract(now);
                foreach (var m in new List<Mission>(G.State.Missions)) G.ClaimMission(m.Id, now);

                if (G.HasJumpDrive() && G.State.Systems.Count < 4)
                {
                    int best = -1, bestSeconds = int.MaxValue;
                    Err why;
                    for (int i = 1; i < G.Galaxy.Stars.Count; i++)
                        if (G.CanJumpTo(i, out why) && G.JumpSeconds(i) < bestSeconds) { best = i; bestSeconds = G.JumpSeconds(i); }
                    if (best > 0) G.StartJump(best, now);
                }
                if (G.State.ContractIndex >= 10 && G.CountScouts() < 2) G.BuyScout(now);

                foreach (var sys in G.State.Systems)
                    foreach (var b in sys.Bodies)
                        if (!b.Surveyed && G.IdleScout() != null) G.StartSurvey(b.Id, now);

                var a = G.FindColonyOnBody(rocky);
                var haulers = new List<Ship>();
                foreach (var s in G.State.Ships) if (s.Role == ShipRole.Hauler) haulers.Add(s);
                if (G.State.ContractIndex >= 4)
                {
                    G.Build(a.Id, 2, FacilityType.Refinery, now);
                    if (G.CountBuiltKinds(FacilityType.Refinery) > 0) G.Upgrade(a.Id, 0, now);
                    if (haulers.Count < 2) G.BuyHauler(now);
                    else if (G.FindRouteByShip(haulers[1].Id) == null) G.AssignRoute(haulers[1].Id, a.Id, 0, Res.Alloy, now);
                }
                if (G.State.ContractIndex >= 6)
                {
                    G.EstablishOutpost(desert, now);
                    var b = G.FindColonyOnBody(desert);
                    if (b != null)
                    {
                        G.Build(b.Id, 0, FacilityType.Generator, now);
                        G.Build(b.Id, 1, FacilityType.Laboratory, now);
                        G.Build(b.Id, 2, FacilityType.Laboratory, now);
                        if (b.Focus == Focus.None) G.SetFocus(b.Id, Focus.Science, now);
                        if (a.Focus == Focus.None) G.SetFocus(a.Id, Focus.Mining, now);
                    }
                    foreach (int id in new[] { 1, 2, 3, GameConfig.ResearchJumpDrive }) G.StartResearch(id, now);
                }
                if (G.State.ContractIndex >= 10)
                {
                    foreach (var sys in G.State.Systems)
                        foreach (var body in sys.Bodies)
                            if (body.Surveyed && body.Colonizable && G.FindColonyOnBody(body.Id) == null && G.State.Colonies.Count < 5)
                                G.EstablishOutpost(body.Id, now);
                    foreach (var c in G.State.Colonies)
                    {
                        if (c.Id == a.Id || c.BodyId == desert) continue;
                        G.Build(c.Id, 0, FacilityType.Generator, now);
                        G.Build(c.Id, 1, FacilityType.Extractor, now);
                    }
                }
                long spare = Format.Whole(G.State.Station.Alloy, Res.Alloy) - 200;
                if (spare > 0 && G.IsResearched(GameConfig.ResearchJumpDrive)) G.Sell(Res.Alloy, spare, now);
                if (++guard % 40 == 0) yield return null;
            }
            _app.StructureVersion++;
            Check(G.InCommissions, "all " + G.Config.Contracts.Count + " contracts completed");
            Check(G.CurrentContract() != null && G.CurrentContract().IsCommission, "an endless commission follows the last contract");
            yield return Frames(2);
            // v0.28.0: commissions are carried by the Next strip's Soon slot; the contract pill steps aside.
            Check(!hud.Has("quest-pill") && !hud.Has("contract-claim"), "during commissions the contract pill steps aside for the Next strip");
            Check(G.State.Systems.Count >= 4, "at least four star systems opened (" + G.State.Systems.Count + ")");
            Check(G.State.Stats.Jumps >= 3, "jump expeditions made (" + G.State.Stats.Jumps + ")");
            Check(G.CountColoniesAbroad() >= 1, "a colony outside the home system");
            Check(G.State.Stats.FarSurveys >= 1, "a world in another system was surveyed");
            long loopMs = _app.NowMs - G.State.CreatedMs;
            yield return CheckCommissionClaim("at Normal text");   // v0.28.0 review: the Soon slot claims a ready commission

            // --- the galaxy map with several systems open
            Check(hud.Click("tab-command"), "Command tab opens");
            yield return OnCommandView(CommandView.Station);   // v0.32.0: the systems list is in the Station view
            Check(hud.Click("cmd-galaxy"), "Galaxy map opens from the Command tab's Station view");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("12b_galaxy_late");
            int far = -1;
            foreach (var sys in G.State.Systems) if (sys.Index != 0 && (far < 0 || sys.Index > far)) far = sys.Index;
            Tap(_app.World.GalaxyStarWorld(far));
            Check(_app.SelectedStar == far, "an opened star can be selected");
            yield return Shot("12c_galaxy_open_star");   // Shot waits frames, so the star panel is built
            Check(hud.Click("act-open-system"), "Open system button leaves the map");
            Check(!_app.GalaxyOpen && _app.ViewSystem == far, "the chosen system is shown");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("12d_far_system");
            _app.SwitchSystem(0);

            // --- crossing into the next sector (test grant: research and resources, in-memory run only)
            foreach (var r in G.State.Research) r.Status = ResearchStatus.Done;
            G.State.Credits += 50_000_000L * Units.Credits;
            G.State.Station.Alloy += 1500 * Units.Alloy;
            while (G.CountScouts() < G.MaxScouts() && G.BuyScout(_app.NowMs) == Err.Ok) { }
            int exitStar = GalaxyGenerator.ExitStarOf(0);
            for (int round = 0; round < 60 && !G.IsSystemUnlocked(GalaxyGenerator.EntryStarOf(1)); round++)
            {
                G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, 1500 * Units.Alloy);
                Err why;
                // Head for the sector's exit star, then through the gate.
                for (int i = 0; i < G.Galaxy.Stars.Count; i++)
                    if (G.CanJumpTo(i, out why)) G.StartJump(i, _app.NowMs);
                Advance(15 * 60_000);
                foreach (var m in new List<Mission>(G.State.Missions)) G.ClaimMission(m.Id, _app.NowMs);
                if (round % 5 == 4) yield return null;
            }
            Check(G.IsSystemUnlocked(exitStar), "the home sector's far gate star was opened");
            Check(G.IsSystemUnlocked(GalaxyGenerator.EntryStarOf(1)), "a gate jump reached sector 2");
            Check(G.Galaxy.SectorCount >= 2, "the next sector was generated (" + G.Galaxy.SectorCount + " sectors)");
            _app.SetTab(Tab.Map);
            _app.OpenGalaxy();
            _app.SelectStar(GalaxyGenerator.EntryStarOf(1));
            _app.World.OnFocusChanged();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("12e_galaxy_two_sectors");
            _app.Rig.Zoom(1.6f);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("12f_galaxy_zoomed_out");
            _app.CloseGalaxy();
            _app.SwitchSystem(0);

            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("13_system_late");
            _app.FocusBody(desert);
            yield return new WaitForSecondsRealtime(1.3f);
            yield return Shot("14_second_colony");
            // v0.28.0: with two colonies and alloy delivered, Colony focus and Grow are offered again.
            var desertColony = G.FindColonyOnBody(desert);
            Check(G.State.Colonies.Count >= 2 && hud.Has("focus-mining") && hud.Has("focus-science"), "Colony focus is offered once there are two colonies");
            Check(G.State.Stats.AlloyDelivered > 0 && (hud.Has("act-tier") || (desertColony != null && desertColony.Tier >= G.Config.MaxTier)),
                  "Grow to the next tier is offered once alloy has been delivered");
            _app.BackToSystem();

            Check(hud.Click("tab-colonies"), "Colonies tab opens");
            yield return Shot("15_colonies");
            // v0.28.0: the Research tab is shown by now (labs and data exist), not only present.
            Check(hud.Shown("tab-research") && hud.Click("tab-research"), "Research tab is shown and opens");
            yield return Shot("16_research");
            Check(hud.Click("tab-command"), "Command tab opens");
            yield return Frames(2);   // the HUD builds the new tab's panel, and chooses its view, on the next frame
            // v0.32.0: the tab opens on Goals when anything can be claimed, else on Station; the shot shows the view it chose.
            int waitingAt17 = hud.CommandWaiting;
            Check(hud.CommandViewShown == (waitingAt17 > 0 ? CommandView.Goals : CommandView.Station) && hud.Has("cmd-seg"),
                  "the Command tab opens on its " + hud.CommandViewShown + " view with the Station and Goals control (" + waitingAt17 + " to claim)");
            yield return Shot("17_command");
            yield return CheckSettings();
            yield return CheckAccessibility();

            // --- idle: eight hours away, then the return summary
            long creditsBefore = G.State.Credits;
            _app.DebugSkipAway(8 * 3600_000L);
            yield return Frames(3);
            Check(_app.OfflineReport != null, "return summary is raised after time away");
            Check(G.State.Credits > creditsBefore, "credits accrued while away");
            yield return Shot("18_welcome_back");
            Check(hud.Click("offline-ok"), "return summary can be dismissed");

            // --- an opened system beyond home
            _app.SwitchSystem(far);
            _app.SetTab(Tab.Map);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("19_second_system");

            // --- visible upgrades: take the home colony's buildings to tiers 2 and 3
            _app.SwitchSystem(0);
            var home = G.FindColonyOnBody(rocky);
            G.State.Station.Alloy += 400 * Units.Alloy;   // test grant, scripted run only (in-memory game)
            foreach (var target in new[] { 4, 7 })
            {
                for (int guardUp = 0; guardUp < 40; guardUp++)
                {
                    bool any = false;
                    foreach (var f in home.Facilities)
                        if (f.Level < target && f.UpgradeEndMs == 0 && G.Upgrade(home.Id, f.Slot, _app.NowMs) == Err.Ok) any = true;
                    Advance(10 * 60_000);
                    if (!any) break;
                }
            }
            int topLevel = 0;
            foreach (var f in home.Facilities) topLevel = Mathf.Max(topLevel, f.Level);
            Check(topLevel >= 7, "home colony buildings reached tier 3 (highest level " + topLevel + ")");
            int upgradable = -1;
            foreach (var f in home.Facilities)
                if (upgradable < 0 && f.UpgradeEndMs == 0 && f.Level < G.Config.Facilities[f.Type].MaxLevel) upgradable = f.Slot;
            Check(upgradable >= 0 && G.Upgrade(home.Id, upgradable, _app.NowMs) == Err.Ok, "an upgrade can be started to show scaffolding");
            _app.FocusBody(rocky);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("20_upgraded_colony");
            _app.SelectSlot(1);
            yield return Shot("21_upgraded_facility");
            _app.SelectSlot(-1);
            _app.BackToSystem();
            yield return Frames(3);

            // --- command station upgrades, pressed on the Command tab's Station card
            // (test grant of each step's price: scripted run only, in-memory game)
            Check(hud.Click("tab-command"), "Command tab opens for the station card");
            yield return OnCommandView(CommandView.Station);   // v0.32.0: the station card is in the Station view
            Check(hud.Has("station-card") && hud.Has("act-station-upgrade"), "Station card with an Upgrade button is in the Command tab's Station view");
            int stationStart = G.StationLevel();
            const int stationGoal = 7;   // the top look (levels 7-10)
            for (int guardStation = 0; guardStation < 12 && G.StationLevel() < stationGoal; guardStation++)
            {
                int target = G.StationLevel() + 1;
                G.State.Credits += G.Config.StationUpgradeCredits(target) * Units.Credits;
                G.State.Station.Alloy += G.Config.StationUpgradeAlloy(target) * Units.Alloy;
                _app.StructureVersion++;
                yield return Frames(2);
                Check(hud.Click("act-station-upgrade"), "Upgrade button starts the station upgrade to level " + target);
                Check(G.StationUpgrading(), "station upgrade to level " + target + " is under way");
                yield return Frames(2);
                Check(!hud.Click("act-station-upgrade"), "Upgrade button is disabled while the station upgrades");
                if (target == stationStart + 1)
                {
                    hud.ScrollTo("station-card");   // below the This week card since v0.20.0
                    yield return Shot("22a_station_card_upgrading");
                }
                Advance(G.State.StationUpgradeEndMs - _app.NowMs + 2000);
                yield return Frames(2);
                Check(G.StationLevel() == target && !G.StationUpgrading(), "station reached level " + target);
            }
            Check(G.StationLevel() >= stationGoal, "station upgraded from level " + stationStart + " to " + G.StationLevel());
            Check(G.MaxHaulers() == G.Config.MaxHaulers + 2, "station hauler bays raise the hauler limit (" + G.MaxHaulers() + ")");

            // Frame the upgraded station in the system view: select it, then point the camera at it.
            _app.SetTab(Tab.Map);
            _app.SelectStation();
            Check(_app.StationSelected, "the station can be selected");
            yield return OnCommandView(CommandView.Station);   // v0.32.0: selecting the station opens the Command tab; its Station view is shown
            for (float until = Time.realtimeSinceStartup + 1.4f; Time.realtimeSinceStartup < until; )
            {
                Vector3 stationAt = _app.World.StationWorld();
                _app.Rig.Target = new Vector3(stationAt.x, 0f, stationAt.z);
                // Closer than the system view's zoom limit (Zoom() clamps, a direct value does not);
                // OnFocusChanged below puts the usual camera back.
                _app.Rig.Distance = 5f;
                _app.Rig.Lift = 0.3f;   // the Command tab's sheet covers the lower half
                yield return null;
            }
            yield return Shot("22_station_upgraded");
            // One more upgrade left running shows the scaffold.
            int scaffoldTarget = G.StationLevel() + 1;
            G.State.Credits += G.Config.StationUpgradeCredits(scaffoldTarget) * Units.Credits;
            G.State.Station.Alloy += G.Config.StationUpgradeAlloy(scaffoldTarget) * Units.Alloy;
            Check(G.UpgradeStation(_app.NowMs) == Err.Ok, "a further station upgrade can be started to show the scaffold");
            _app.StructureVersion++;
            for (float until = Time.realtimeSinceStartup + 0.5f; Time.realtimeSinceStartup < until; )
            {
                Vector3 stationAt = _app.World.StationWorld();
                _app.Rig.Target = new Vector3(stationAt.x, 0f, stationAt.z);
                yield return null;
            }
            yield return Shot("22b_station_scaffold");
            _app.ClearSelection();
            _app.SetTab(Tab.Map);
            _app.World.OnFocusChanged();   // back to the usual system camera
            yield return Frames(3);

            yield return RunOrbital();

            // --- empire overview and milestones on the Command tab
            Check(hud.Click("tab-command"), "Command tab opens for the Empire card");
            yield return OnCommandView(CommandView.Goals);   // v0.32.0: the Empire card and its milestones are in the Goals view
            Check(hud.Has("empire-card"), "Empire card is in the Command tab's Goals view");
            Check(G.State.MilestonesUnlocked.Count > 0, "milestones were reached during the run (" + G.State.MilestonesUnlocked.Count + " of " + Milestones.All.Count + ")");
            int milestone = -1;
            foreach (var def in Milestones.All) if (milestone < 0 && G.MilestoneClaimable(def.Id)) milestone = def.Id;
            Check(milestone >= 0, "at least one milestone is ready to claim (" + G.CountClaimableMilestones() + ")");
            if (milestone >= 0)
            {
                var reward = Milestones.Find(milestone);
                string claimButton = "milestone-claim-" + milestone;
                long credits0 = G.State.Credits, data0 = G.State.ResearchData;
                Check(hud.Has(claimButton), "the reached milestone has a Claim button (" + claimButton + ")");
                Check(hud.Click(claimButton), "Claim button claims milestone " + milestone + " (" + Strings.MilestoneName(milestone) + ")");
                Check(G.IsMilestoneClaimed(milestone), "milestone " + milestone + " is claimed");
                // Claiming settles first, so income may arrive too: at least the reward.
                Check(G.State.Credits >= credits0 + reward.RewardCredits * Units.Credits && G.State.ResearchData >= data0 + reward.RewardData * Units.Data,
                      "the milestone reward was granted");
                yield return Frames(2);
                Check(!hud.Has(claimButton), "the Claim button is gone after claiming");
                Check(G.ClaimMilestone(milestone, _app.NowMs) == Err.AlreadyDone, "a milestone cannot be claimed twice");
            }
            hud.ScrollTo("empire-card");
            yield return Shot("24_empire_milestones");
            var empireMissing = hud.FindMissingKeys();
            Check(empireMissing.Count == 0, "no missing string keys on the Empire card" + (empireMissing.Count > 0 ? " (" + string.Join(", ", empireMissing) + ")" : ""));
            _app.SetTab(Tab.Map);
            yield return Frames(3);

            yield return RunMegaprojects();
            yield return RunAnomalies();
            yield return RunWeeklyEvent();
            yield return RunTerraforming();
            yield return RunBuildQueue();
            yield return RunFeelRewards();  // SmokeRunner.Ui (v0.28.0): the milestone banner and Collect all
            yield return RunHandsOn();      // SmokeRunner.HandsOn (v0.29.1): breakpoint banner, Upgrades view, sheet scroll; restores the game
            yield return RunArtShots();     // SmokeRunner.Art: the art tracks' high-resolution shots and the Credits screen
            yield return RunStoryCards();  // SmokeRunner.Story: last, so every pinned check above sees the screens it always did

            // The closing checks look at the fixed-seed late game, before the story's Start over replaces it.
            _hudEnd = hud.Diagnostics();
            Check(hud.LayoutLooksValid(), "HUD has a valid layout at the end");
            yield return MeasureText();
            Check(_textPixels > 110, "HUD text is legible at the end (" + _textPixels + " bright pixels in the resource bar)");
            // Every text on the final screen came from the string table: none shows a missing key as "[key]".
            var missingKeys = hud.FindMissingKeys();
            Check(missingKeys.Count == 0, "no missing string keys on the final screen" + (missingKeys.Count > 0 ? " (" + string.Join(", ", missingKeys) + ")" : ""));

            yield return RunVerbs();          // SmokeRunner.Verbs (v0.30.0): Transients and Overdrive on the late game, after the closing checks
            yield return RunClean();          // SmokeRunner.Clean (v0.32.0): the gear and Settings overlay, Station and Goals, details, save code, Smooth
            yield return RunStoreShots();     // SmokeRunner.Store (v0.32.0): the store frames, only with -store-shots (otherwise nothing)
            yield return RunStoryOpening();  // SmokeRunner.Story: Start over and the introduction, on a new game
            yield return RunTapLaunch();      // SmokeRunner.Buy (v0.29.0 review): "Launch now" on that new game
            yield return RunSceneLaunch();    // SmokeRunner.Verbs (v0.30.0, Audit 17): hold to launch on the ship, on a fresh fixed-seed game
            yield return RunAudioRouting();   // SmokeRunner.Audio (v0.30.0 review): the sound priority, the buy sound and its pitch, Calm stingers
            _summary = "loop finished in " + Format.Duration(loopMs) + " of game time";
        }

        // ------------------------------------------------------------------ orbital platforms

        /// <summary>
        /// v0.12.0: settles a gas giant through the HUD, builds a Gas Harvester and a Generator on
        /// its orbital platforms by tapping them, and checks the gas sales. Test grants (research
        /// and resources) are fine: the run is in memory. Seeds with no gas giant in the open
        /// systems record a skip instead of failing.
        /// </summary>
        private IEnumerator RunOrbital()
        {
            var hud = _app.Hud;
            var research = G.FindResearch(GameConfig.ResearchOrbitalPlatforms);
            if (research != null) research.Status = ResearchStatus.Done;
            Check(G.HasOrbitalPlatforms(), "Orbital Platforms research is done");
            G.State.Credits += 1_000_000L * Units.Credits;
            G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, 1500 * Units.Alloy);

            // A gas giant in an open system, surveyed ones first. Generated traits are read only to find it.
            int gas = -1;
            bool surveyed = false;
            foreach (var sys in G.State.Systems)
            {
                var gen = G.GetSystem(sys.Index);
                foreach (var b in sys.Bodies)
                {
                    int slot = WorldGenerator.SlotOf(b.Id);
                    if (slot < 1 || slot > gen.Traits.Count || gen.Traits[slot - 1].Type != BodyType.GasGiant) continue;
                    if (G.FindColonyOnBody(b.Id) != null) continue;
                    if (gas < 0 || (b.Surveyed && !surveyed)) { gas = b.Id; surveyed = b.Surveyed; }
                }
            }
            if (gas < 0)
            {
                Check(true, "orbital platforms skipped: none of the " + G.State.Systems.Count + " open systems of this seed has a gas giant");
                yield break;
            }
            if (!surveyed)
            {
                for (int wait = 0; wait < 20 && G.IdleScout() == null; wait++)
                {
                    Advance(60_000);
                    foreach (var m in new List<Mission>(G.State.Missions)) if (m.State == MissionState.Arrived) G.ClaimMission(m.Id, _app.NowMs);
                }
                Check(G.StartSurvey(gas, _app.NowMs) == Err.Ok, "a scout surveys the gas giant " + G.BodyName(gas));
                Advance(G.SurveySeconds(gas) * 1000L + 2000);
                var mission = G.FindMissionForBody(gas);
                Check(mission != null && G.ClaimMission(mission.Id, _app.NowMs) == Err.Ok, "gas giant survey collected");
            }
            Check(G.CanSettle(G.FindBody(gas)), "the gas giant " + G.BodyName(gas) + " can be settled");
            Check(G.State.Colonies.Count < G.MaxColonies(), "a colony slot is free for the platforms (" + G.State.Colonies.Count + " of " + G.MaxColonies() + ")");

            _app.SwitchSystem(WorldGenerator.SystemOf(gas));
            _app.SetTab(Tab.Map);
            yield return new WaitForSecondsRealtime(1.0f);
            Tap(_app.World.BodyPosition(gas));
            Check(_app.SelectedBody == gas, "tapping the gas giant selects it");
            if (_app.SelectedBody != gas) _app.SelectBody(gas);
            yield return Frames(2);   // the HUD builds the drawer on the next frame
            Check(hud.Has("act-outpost"), "the gas giant's drawer offers orbital platforms");
            yield return Shot("23a_gas_giant_drawer");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys in the gas giant drawer" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            Check(hud.Click("act-outpost"), "Establish orbital platform button settles the gas giant");
            var colony = G.FindColonyOnBody(gas);
            Check(colony != null && G.IsOrbitalColony(colony), "an orbital colony exists on " + G.BodyName(gas));
            if (colony == null) { _app.SwitchSystem(0); yield break; }

            _app.FocusBody(gas);
            yield return new WaitForSecondsRealtime(1.3f);   // the camera eases in; the platforms exist by now

            // Tap the platforms nearest the camera: they are never hidden behind the planet.
            var near = new List<int>();
            for (int s = 0; s < G.UnlockedSlots(colony); s++) near.Add(s);
            Vector3 camAt = _app.Cam.transform.position;
            near.Sort((a, b) => Vector3.Distance(camAt, _app.World.SitePosition(gas, a)).CompareTo(Vector3.Distance(camAt, _app.World.SitePosition(gas, b))));
            int first = near[0], second = near[1];
            // Picking is driven directly, so also check a finger could reach the platforms: on screen and above the colony sheet.
            float sheetTop = hud.SheetTopScreenY();
            foreach (int s in new[] { first, second })
            {
                Vector3 sp = _app.Cam.WorldToScreenPoint(_app.World.SitePosition(gas, s));
                Check(sp.z > 0 && sp.x > 0 && sp.x < Screen.width && sp.y > sheetTop && sp.y < Screen.height,
                      "orbital platform " + (s + 1) + " is on screen above the colony sheet (at " + Mathf.RoundToInt(sp.x) + "," + Mathf.RoundToInt(sp.y)
                      + ", sheet top " + Mathf.RoundToInt(sheetTop) + " of " + Screen.width + "x" + Screen.height + ")");
            }

            Tap(_app.World.SitePosition(gas, first));
            Check(_app.SelectedSlot == first, "tapping an orbital platform selects its site");
            yield return Frames(2);
            Check(hud.Has("build-Harvester"), "the platform's build menu lists the Gas Harvester");
            Check(hud.Has("build-Extractor") && !hud.Click("build-Extractor"), "the Extractor is greyed out on a gas giant");
            missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys in the orbital build menu" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return Shot("23b_orbital_build_menu");
            Check(hud.Click("build-Harvester"), "a Gas Harvester can be built from the menu");

            Tap(_app.World.SitePosition(gas, second));
            Check(_app.SelectedSlot == second, "tapping another platform moves the selection");
            yield return Frames(2);
            Check(hud.Click("build-Generator"), "a Generator can be built on a platform");

            Advance(90_000);
            yield return Frames(2);
            Check(G.CountBuiltKinds(FacilityType.Harvester) > 0, "the Gas Harvester finished building");
            var plan = G.Plan.FindColony(colony.Id);
            long rate = plan != null ? plan.HarvestRate : 0;
            Check(rate > 0, "the harvester sells gas (" + Format.PerSecond(rate, Res.Credits) + " credits)");
            long income = G.State.Stats.CreditsIncome;
            // 97.5 s: a minute and a half of sales, and with the 150 s build wait the harvester's
            // platform is a quarter orbit on from where it was tapped, side on to the camera for the shot.
            Advance(97_500);
            Check(G.State.Stats.CreditsIncome - income >= rate * 97, "credit income rose by at least the gas sales over 97 seconds");

            _app.SelectSlot(-1);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("23_orbital_platforms");
            missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys in the orbital colony view" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            _app.SelectSlot(first);
            yield return Shot("23c_harvester_panel");
            _app.SelectSlot(-1);
            _app.BackToSystem();
            _app.SwitchSystem(0);
            yield return Frames(3);
        }

        // ------------------------------------------------------------------ megaprojects

        /// <summary>Stages each megaproject is taken to for the landmark screenshot, by id (1 to 6).</summary>
        private static readonly int[] MegaShowcaseStages = { 5, 3, 3, 3, 2, 4 };

        /// <summary>
        /// v0.16.0: presses the alloy auto-sell reserve button, then starts the first stage of the
        /// Orbital Ring from the Megaprojects card on the Command tab, finishes it by advancing the
        /// clock and checks its storage bonus and its landmark in the home system. Further stages
        /// of every project are then built through the rules so the system view shows all six
        /// landmarks at different sizes for the screenshot. Test grants (resources, station level)
        /// are fine: the run is in memory.
        /// </summary>
        private IEnumerator RunMegaprojects()
        {
            var hud = _app.Hud;
            Check(hud.Click("tab-command"), "Command tab opens for the Megaprojects card");
            yield return OnCommandView(CommandView.Station);   // v0.32.0: stock, reserves and megaprojects are in the Station view

            // --- auto-sell above a reserve: one press moves the alloy reserve to the next option
            long reserve0 = G.SellReserve(Res.Alloy), reserveNext = G.NextSellReserve(Res.Alloy);
            Check(hud.Has("auto-ore-reserve") && hud.Has("auto-alloy-reserve"), "the auto-sell reserve buttons are in the Command tab's Station view");
            Check(hud.Click("auto-alloy-reserve"), "the alloy reserve button can be pressed");
            Check(G.SellReserve(Res.Alloy) == reserveNext && reserveNext != reserve0,
                  "the alloy reserve moved to the next option (" + reserve0 + " -> " + G.SellReserve(Res.Alloy) + ", expected " + reserveNext + ")");
            Check(G.SetSellReserve(Res.Alloy, reserve0, _app.NowMs) == Err.Ok, "the alloy reserve can be put back");

            // --- the command station opens megaprojects (the run took it past level 7 above)
            for (int guard = 0; guard < 12 && !G.MegaprojectsUnlocked(); guard++)
            {
                if (!G.StationUpgrading())
                {
                    int target = G.StationLevel() + 1;
                    G.State.Credits += G.Config.StationUpgradeCredits(target) * Units.Credits;
                    G.State.Station.Alloy += G.Config.StationUpgradeAlloy(target) * Units.Alloy;
                    G.UpgradeStation(_app.NowMs);
                }
                Advance(System.Math.Max(1000L, G.State.StationUpgradeEndMs - _app.NowMs + 2000));
            }
            Check(G.MegaprojectsUnlocked(), "megaprojects are open at station level " + G.StationLevel() + " (from level " + G.Config.MegaMinStationLevel + ")");
            Check(G.ActiveMegaproject() == null && G.MegaStagesTotal() == 0, "no megaproject stage was started before");

            // Every landmark variant builds (a runtime error in an unseen one would otherwise go unnoticed).
            int meshes = 0, variants = 0, mostTris = 0;
            foreach (var def in G.Config.Megaprojects)
                for (int s = 1; s <= def.StageCount; s++)
                {
                    variants++;
                    var mesh = MeshFactory.Megaproject(def.Id, s);
                    if (mesh == null || mesh.vertexCount == 0) continue;
                    meshes++;
                    mostTris = Mathf.Max(mostTris, mesh.triangles.Length / 3);
                }
            Check(meshes == variants, "every megaproject landmark builds at every stage (" + meshes + " of " + variants + " meshes, at most " + mostTris + " triangles)");

            // --- the first stage of the Orbital Ring, started from the card (test grant of its price)
            int ring = MegaprojectCatalog.OrbitalRing;
            var ringDef = G.Config.FindMegaproject(ring);
            string start = "mega-start-" + ring;
            int stage = G.MegaNextStage(ring);
            G.State.Credits += G.MegaStageCredits(stage) * Units.Credits;
            G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, G.MegaStageAlloy(stage) * Units.Alloy);
            G.State.ResearchData += G.MegaStageData(stage) * Units.Data;
            int level = G.StationLevel();
            int storage0 = G.Bonus(EffectKind.StoragePermille), megaStorage0 = G.MegaBonus(EffectKind.StoragePermille);
            long cap0 = G.StationCap(Res.Ore, level);
            _app.StructureVersion++;
            yield return Frames(2);   // the rebuilt card enables the Start button on its first update
            Check(hud.Has("mega-card"), "Megaprojects card is in the Command tab's Station view");
            Check(hud.Has(start), "the Orbital Ring has a Start button (" + start + ")");
            Check(hud.Click(start), "Start button begins stage " + stage + " of the Orbital Ring");
            var active = G.ActiveMegaproject();
            Check(active != null && active.Id == ring && active.EndMs > _app.NowMs, "the Orbital Ring's stage " + stage + " is under way");
            Check(G.StartMegaproject(MegaprojectCatalog.TradeConcourse, _app.NowMs) == Err.Busy, "only one megaproject stage builds at a time");
            yield return Frames(2);
            // Since v0.24.0 the other projects offer Queue instead of Start while a stage builds.
            string other = "mega-start-" + MegaprojectCatalog.TradeConcourse;
            Check(!hud.Has(other) && hud.Has("mega-queue-" + MegaprojectCatalog.TradeConcourse),
                  "another project's Start button becomes a Queue button while a stage builds");
            hud.ScrollTo("mega-" + ring);
            yield return Shot("26a_megaproject_card");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys on the Megaprojects card" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));

            if (active != null) Advance(active.EndMs - _app.NowMs + 2000);
            yield return Frames(2);
            Check(G.MegaStagesDone(ring) == stage && G.ActiveMegaproject() == null,
                  "stage " + stage + " of the Orbital Ring completed (" + G.MegaStagesDone(ring) + " of " + ringDef.StageCount + ")");
            Check(G.MegaBonus(EffectKind.StoragePermille) == megaStorage0 + ringDef.Values[stage - 1] && G.Bonus(EffectKind.StoragePermille) > storage0,
                  "the stage adds its storage bonus (" + Format.Percent(storage0) + " -> " + Format.Percent(G.Bonus(EffectKind.StoragePermille)) + ")");
            // Measured at the level held before, since a station upgrade may finish meanwhile.
            long cap1 = G.StationCap(Res.Ore, level);
            Check(cap1 > cap0, "station ore storage grew with the Orbital Ring (" + Format.Amount(cap0, Res.Ore) + " -> " + Format.Amount(cap1, Res.Ore) + ")");

            // --- its landmark in the home system, live and after a rebuild of the view
            _app.SetTab(Tab.Map);
            yield return Frames(2);
            Check(_app.ViewSystem == 0 && _app.World.MegaLandmarkStages(ring) == stage, "the Orbital Ring's landmark appears in the home system (showing "
                  + _app.World.MegaLandmarkStages(ring) + " stages)");
            _app.SwitchSystem(0);
            yield return Frames(2);
            Check(_app.World.MegaLandmarkCount() == 1 && _app.World.MegaLandmarkStages(ring) == stage, "the landmark is rebuilt with the system view ("
                  + _app.World.MegaLandmarkCount() + " landmarks)");

            // --- more stages of every project through the rules, so the shot shows all six landmarks growing
            foreach (var def in G.Config.Megaprojects)
            {
                int goal = def.Id >= 1 && def.Id <= MegaShowcaseStages.Length ? Mathf.Min(MegaShowcaseStages[def.Id - 1], def.StageCount) : 1;
                for (int guard = 0; guard < def.StageCount && G.MegaStagesDone(def.Id) < goal; guard++)
                {
                    int next = G.MegaNextStage(def.Id);
                    G.State.Credits += G.MegaStageCredits(next) * Units.Credits;
                    G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, G.MegaStageAlloy(next) * Units.Alloy);
                    G.State.ResearchData += G.MegaStageData(next) * Units.Data;
                    var err = G.StartMegaproject(def.Id, _app.NowMs);
                    if (err != Err.Ok)
                    {
                        Check(false, "stage " + next + " of " + Strings.MegaprojectName(def.Id) + " could not start (" + err + ")");
                        break;
                    }
                    Advance(G.ActiveMegaproject().EndMs - _app.NowMs + 1000);
                }
                yield return null;
            }
            yield return Frames(2);
            bool match = true;
            var shown = new StringBuilder();
            foreach (var def in G.Config.Megaprojects)
            {
                int done = G.MegaStagesDone(def.Id), drawn = _app.World.MegaLandmarkStages(def.Id);
                if (done == 0 || drawn != done) match = false;
                shown.Append(shown.Length > 0 ? ", " : "").Append(def.Id).Append(':').Append(drawn).Append('/').Append(done);
            }
            Check(match && _app.World.MegaLandmarkCount() == G.Config.Megaprojects.Count,
                  "every megaproject's landmark shows its finished stages (id:shown/done " + shown + ")");
            Check(G.MegaprojectComplete(ring) && G.MegaprojectsCompleted() >= 1, "the Orbital Ring is complete (" + G.MegaprojectsCompleted() + " complete)");

            // --- the screenshot: the home star framed closely, then the usual system view
            _app.SetTab(Tab.Map);
            _app.World.OnFocusChanged();
            for (float until = Time.realtimeSinceStartup + 1.4f; Time.realtimeSinceStartup < until; )
            {
                // Framed on the home star, closer than the usual system camera (37); OnFocusChanged
                // below puts the usual camera back.
                _app.Rig.Target = Vector3.zero;
                _app.Rig.Distance = 21f;
                _app.Rig.Lift = 0.12f;
                yield return null;
            }
            yield return Shot("26_megaproject");
            missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys with the megaproject landmarks shown" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            _app.World.OnFocusChanged();   // back to the usual system camera
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("26b_megaproject_system");
        }

        // ------------------------------------------------------------------ anomalies (v0.19.0)

        /// <summary>Points the system camera at a spot for a moment (closer than the usual view), so a tap or a shot finds it.</summary>
        private IEnumerator FrameOn(Vector3 at, float distance, float lift, float seconds)
        {
            for (float until = Time.realtimeSinceStartup + seconds; Time.realtimeSinceStartup < until; )
            {
                _app.Rig.Target = new Vector3(at.x, 0f, at.z);
                _app.Rig.Distance = distance;
                _app.Rig.Lift = lift;
                yield return null;
            }
        }

        /// <summary>
        /// v0.19.0: an anomaly found by a scout survey is shown as a marker in its system; tapping
        /// it opens its drawer, the research vessel is bought on the Fleet tab and the Discoveries
        /// card leads back to it, the Analyse button sends the vessel, and after the clock is
        /// advanced the first result is chosen from the drawer and its effect checked. Test grants
        /// (research, resources, a survey) are fine: the run is in memory.
        /// </summary>
        private IEnumerator RunAnomalies()
        {
            var hud = _app.Hud;
            var research = G.FindResearch(GameConfig.ResearchAnomalyScience);
            if (research != null) research.Status = ResearchStatus.Done;
            Check(G.HasResearchVessels(), "Anomaly Science is done");

            // An anomaly not analysed yet: one already found, else one to find in an open system.
            AnomalySpec target = null;
            foreach (var a in G.RevealedAnomalies()) if (target == null && G.AnomalyStatusOf(a.Id) == AnomalyStatus.Found) target = a;
            if (target == null)
                foreach (var sys in G.State.Systems)
                    foreach (var a in G.AnomaliesOf(sys.Index))
                        if (target == null && G.AnomalyStatusOf(a.Id) == AnomalyStatus.Found) target = a;
            Check(target != null, "an open system has an anomaly (" + G.State.Systems.Count + " systems open, " + G.State.Stats.AnomaliesFound + " anomalies found)");
            if (target == null) yield break;
            int id = target.Id;
            if (!G.IsAnomalyRevealed(target))
            {
                for (int wait = 0; wait < 20 && G.IdleScout() == null; wait++)
                {
                    Advance(60_000);
                    foreach (var m in new List<Mission>(G.State.Missions)) if (m.State == MissionState.Arrived) G.ClaimMission(m.Id, _app.NowMs);
                }
                Check(G.StartSurvey(target.BodyId, _app.NowMs) == Err.Ok, "a scout surveys " + G.BodyName(target.BodyId) + ", where the anomaly is");
                Advance(G.SurveySeconds(target.BodyId) * 1000L + 2000);
                var mission = G.FindMissionForBody(target.BodyId);
                Check(mission != null && G.ClaimMission(mission.Id, _app.NowMs) == Err.Ok, "the survey is collected");
            }
            Check(G.IsAnomalyRevealed(target), "the survey revealed the " + G.AnomalyTitle(target));

            // --- its marker in the system view, picked by a tap
            _app.SwitchSystem(target.System);
            _app.SetTab(Tab.Map);
            yield return Frames(2);
            Vector3 marker = _app.World.AnomalyPosition(id);
            Check(_app.World.AnomalyMarkerCount() > 0 && marker != Vector3.zero, "the anomaly has a marker in the " + G.SystemName(target.System) + " system ("
                  + _app.World.AnomalyMarkerCount() + " markers)");
            yield return FrameOn(marker, 14f, 0.3f, 1.2f);
            Tap(_app.World.AnomalyPosition(id));
            Check(_app.SelectedAnomaly == id, "tapping the marker selects the anomaly");
            if (_app.SelectedAnomaly != id) _app.SelectAnomaly(id);
            yield return Frames(2);   // the HUD builds the drawer on the next frame

            // --- no vessel yet: the drawer points to the Fleet tab, where one is bought
            if (G.CountResearchVessels() == 0)
            {
                Check(hud.Click("anomaly-open-fleet"), "the drawer's Open Fleet button opens the Fleet tab");
                Check(_app.Tab == Tab.Fleet, "the Fleet tab is shown");
                G.State.Credits += G.ResearchVesselBuyCredits() * Units.Credits;
                G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, G.ResearchVesselBuyAlloy() * Units.Alloy);
                _app.StructureVersion++;
                yield return Frames(2);
                Check(hud.Click("vessel-buy"), "a research vessel is bought on the Fleet tab");
                Check(G.CountResearchVessels() == 1, "the research vessel exists");
                yield return Frames(2);
                Check(hud.Has("discoveries-card"), "the Discoveries card is on the Fleet tab");
                hud.ScrollTo("discoveries-card");
                var fleetMissing = hud.FindMissingKeys();
                Check(fleetMissing.Count == 0, "no missing string keys on the Fleet tab" + (fleetMissing.Count > 0 ? " (" + string.Join(", ", fleetMissing) + ")" : ""));
                Check(hud.Click("discovery-open-" + id), "the Discoveries card opens the anomaly");
                Check(_app.SelectedAnomaly == id && _app.ViewSystem == target.System && _app.Tab == Tab.Map, "the anomaly's drawer is open in its system");
                yield return Frames(2);
            }

            // --- the drawer with the price and the results on offer: the screenshot, then Analyse
            long cost = G.AnomalyDataCost(target);
            G.State.ResearchData += cost * Units.Data;
            _app.StructureVersion++;
            yield return Frames(2);
            Check(hud.Has("anomaly-analyse-" + id), "the drawer offers the Analyse button (anomaly-analyse-" + id + ")");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys in the anomaly drawer" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return FrameOn(_app.World.AnomalyPosition(id), 12f, 0.12f, 1.2f);
            yield return Shot("27_anomaly");
            // Settle first: the labs keep producing while the shot is taken, and the click settles
            // that output before it pays. A hundredth of the price allows for the few milliseconds
            // between this settle and the click's.
            G.Settle(_app.NowMs, true);
            long data0 = G.State.ResearchData;
            Check(hud.Click("anomaly-analyse-" + id), "the Analyse button sends the research vessel");
            var state = G.FindAnomalyState(id);
            Check(state != null && state.Status == AnomalyStatus.Analysing && G.State.ResearchData <= data0 - cost * Units.Data * 99 / 100,
                  "the analysis is under way and cost " + cost + " data");
            if (state == null) yield break;
            yield return Frames(2);
            Check(!hud.Has("anomaly-analyse-" + id), "the Analyse button is gone while the vessel works");
            Advance(20_000);
            yield return Frames(3);
            Check(_app.World.ResearchVesselsShown() > 0, "the research vessel is drawn on its way to the anomaly");

            // --- hours later the results are ready: the choice
            Advance(state.EndMs - _app.NowMs + 2000);
            yield return Frames(3);
            Check(G.AnomalyStatusOf(id) == AnomalyStatus.Ready, "the analysis finished through the settlement (" + Format.Duration(G.AnomalyMs(target)) + ")");
            Check(hud.Has("anomaly-choose-1") && hud.Has("anomaly-choose-" + G.AnomalyOutcomes(target).Length), "the drawer offers one button per result ("
                  + G.AnomalyOutcomes(target).Length + ")");
            yield return FrameOn(_app.World.AnomalyPosition(id), 12f, 0.12f, 0.6f);
            yield return Shot("27a_anomaly_choice");
            missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys in the anomaly choice" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));

            var outcome = G.AnomalyOutcomes(target)[0];
            long amount = G.AnomalyOutcomeAmount(target, 1);
            long credits0 = G.State.Credits, alloy0 = G.State.Station.Alloy;
            data0 = G.State.ResearchData;
            Check(hud.Click("anomaly-choose-1"), "the first result is chosen from the drawer (" + Strings.AnomalyResultName(target.Kind, 1) + ")");
            Check(G.AnomalyStatusOf(id) == AnomalyStatus.Resolved && G.AnomalyChoiceOf(id) == 1, "the anomaly is resolved with that result");
            bool applied;
            switch (outcome)
            {
                case AnomalyOutcome.Credits: applied = G.State.Credits >= credits0 + amount * Units.Credits; break;
                case AnomalyOutcome.Alloy: applied = G.State.Station.Alloy > alloy0 || G.State.Credits > credits0; break;
                case AnomalyOutcome.Data: applied = G.State.ResearchData >= data0 + amount * Units.Data; break;
                case AnomalyOutcome.Coordinates: applied = G.CoordinatesFor(target.System) != null; break;
                default: applied = G.WorldBonusPermille(target.BodyId, outcome) == amount; break;
            }
            Check(applied, "the result took effect (" + outcome + ", " + Strings.AnomalyEffect(outcome, amount, G.BodyName(target.BodyId), target.Sector + 1) + ")");
            Check(G.ChooseAnomalyOutcome(id, 2, _app.NowMs) == Err.AlreadyDone, "a second result cannot be chosen");
            yield return Frames(2);
            Check(_app.World.AnomalyPosition(id) != Vector3.zero, "the marker stays, now marked as analysed");
            missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys after the choice" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));

            _app.ClearSelection();
            _app.SwitchSystem(0);
            _app.SetTab(Tab.Map);
            _app.World.OnFocusChanged();   // back to the usual system camera
            yield return Frames(3);
        }

        // ------------------------------------------------------------------ weekly events

        /// <summary>
        /// v0.20.0: the "This week" card is at the top of the Command tab; an action the week's event
        /// counts moves its progress (a survey, an investment, or time for deliveries and
        /// laboratories, whichever event this week runs); the first tier is reached (a test grant
        /// fills the rest of its goal) and claimed through its button, and the reward checked. The
        /// clock is the real one plus the run's advances, so the week can be any of the four, and
        /// if an action happens to cross Monday 00:00 UTC it is repeated in the new week.
        /// </summary>
        private IEnumerator RunWeeklyEvent()
        {
            var hud = _app.Hud;
            _app.SetTab(Tab.Command);
            yield return OnCommandView(CommandView.Goals);   // v0.32.0: the This week card is in the Goals view
            var e = G.CurrentEvent();
            Check(e != null, "a weekly event is running (week " + WeeklyEvents.WeekOf(G.State.LastSettledMs) + ")");
            if (e == null) yield break;
            Check(hud.Has("event-card"), "the This week card is in the Command tab's Goals view");

            // --- an action the event counts: its progress moves
            long p0 = 0, p1 = 0;
            string action = "";
            for (int attempt = 0; attempt < 2; attempt++)
            {
                e = G.CurrentEvent();
                p0 = G.EventProgress(e);
                action = EventAction(e.Kind);
                p1 = G.EventProgress(e);
                if (G.CurrentEvent() == e) break;   // the week did not end during the action
            }
            e = G.CurrentEvent();
            int week = Game.WeekOfEvent(e);
            Check(p1 > p0, "progress of " + Strings.EventName(e.Kind) + " moved after an action (" + action + ": " + Strings.EventProgress(e.Kind, p0, Game.EventGoal(e, 3))
                  + " -> " + Strings.EventProgress(e.Kind, p1, Game.EventGoal(e, 3)) + ")");
            _app.SetTab(Tab.Command);
            yield return OnCommandView(CommandView.Goals);

            // --- the first tier reached and claimed through its button
            long goal = Game.EventGoal(e, 1), progress = G.EventProgress(e);
            if (progress < goal) GrantEventScore(e.Kind, goal - progress);
            Advance(1000);
            yield return Frames(3);
            Check(Game.EventTierClaimable(e, 1), "tier 1 of " + Strings.EventName(e.Kind) + " is reached (" + Strings.EventProgress(e.Kind, G.EventProgress(e), goal) + ")");
            Check(hud.Has("event-claim-1"), "the reached tier has a Claim button (event-claim-1)");
            hud.ScrollTo("event-card");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys on the This week card" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return Shot("28_weekly_event");

            var reward = Game.EventReward(e, 1);
            long credits0 = G.State.Credits, data0 = G.State.ResearchData;
            Check(hud.Click("event-claim-1"), "the Claim button claims tier 1 of " + Strings.EventName(e.Kind));
            Check(Game.EventTierClaimed(e, 1) && G.State.Credits >= credits0 + reward[0] * Units.Credits && G.State.ResearchData >= data0 + reward[2] * Units.Data,
                  "the tier 1 reward arrived (" + RewardText(reward) + ")");
            Check(G.ClaimEventReward(week, 1, _app.NowMs) == Err.AlreadyDone, "a tier cannot be claimed twice");
            yield return Frames(2);
            Check(!hud.Has("event-claim-1"), "the Claim button is gone after claiming");
            missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys after the claim" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ terraforming (v0.21.0)

        /// <summary>
        /// v0.21.0: terraforms a colony world through the Terraforming card of its colony sheet.
        /// Each stage is started with the card's Start button ("terraform-start") and finished by
        /// advancing the clock; then the environment bonus, the new building site (in the rules and
        /// on the planet, where a facility is built on it) and the world's changed look are checked.
        /// Test grants (the research, a colony tier and each stage's price) are fine: the run is in memory.
        /// </summary>
        private IEnumerator RunTerraforming()
        {
            var hud = _app.Hud;
            var research = G.FindResearch(GameConfig.ResearchTerraforming);
            if (research != null) research.Status = ResearchStatus.Done;
            Check(G.HasTerraforming(), "Planetary Engineering is done");

            // The home rocky world's colony if there is one, else any colony on a world with a surface.
            Colony colony = G.FindColonyOnBody(BodyOfType(BodyType.Rocky));
            if (colony == null || !Game.CanBeTerraformed(G.FindBody(colony.BodyId)))
                foreach (var c in G.State.Colonies) if (colony == null && Game.CanBeTerraformed(G.FindBody(c.BodyId))) colony = c;
            Check(colony != null, "a colony on a world with a surface can be terraformed");
            if (colony == null) yield break;
            int bodyId = colony.BodyId, colonyId = colony.Id;
            var body = G.FindBody(bodyId);
            while (colony.Tier < G.TerraformTierNeeded(body))
            {
                G.State.Credits += G.Config.TierCostCredits[colony.Tier + 1] * Units.Credits;
                G.State.Station.Alloy += G.Config.TierCostAlloy[colony.Tier + 1] * Units.Alloy;
                if (G.UpgradeTier(colonyId, _app.NowMs) != Err.Ok) break;
            }
            Check(G.ActiveTerraform() == null && G.TerraformStagesDone(bodyId) == 0, G.BodyName(bodyId) + " is untouched and nothing is being terraformed");
            int sites = G.SiteCount(body), unlocked0 = G.UnlockedSlots(colony);
            var plan0 = G.Plan.FindColony(colonyId);
            long extract0 = plan0 != null ? plan0.ExtractRate : 0, lab0 = plan0 != null ? plan0.LabRate : 0;
            Check(unlocked0 == sites, "every site of " + G.BodyName(bodyId) + " is open before terraforming (" + unlocked0 + " of " + sites + ")");

            _app.SwitchSystem(WorldGenerator.SystemOf(bodyId));
            _app.FocusBody(bodyId);
            yield return new WaitForSecondsRealtime(1.3f);   // the camera eases in
            Check(hud.Has("terraform-card"), "the colony sheet has a Terraforming card");

            for (int stage = 1; stage <= TerraformCatalog.StageCount; stage++)
            {
                // Test grant: this stage's price.
                G.State.Credits += G.TerraformStageCredits(stage) * Units.Credits;
                G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, G.TerraformStageAlloy(stage) * Units.Alloy);
                G.State.ResearchData += G.TerraformStageData(stage) * Units.Data;
                _app.StructureVersion++;
                yield return Frames(2);   // the rebuilt card enables the Start button on its first update
                hud.ScrollTo("terraform-card");
                Check(hud.Click("terraform-start"), "Start button begins terraforming stage " + stage + " of " + G.BodyName(bodyId));
                var active = G.ActiveTerraform();
                Check(active != null && active.BodyId == bodyId && active.EndMs > _app.NowMs, "stage " + stage + " is under way");
                if (active == null) yield break;
                yield return Frames(2);
                if (stage == 1)
                {
                    Check(hud.Has("terraform-status") && !hud.Has("terraform-start"), "the card shows the stage under way with its progress instead of a Start button");
                    // One world at a time: another colony that could start (grown far enough) is busy
                    // while this one works. A smaller colony would fail on its tier first, so it is not asked.
                    Colony other = null;
                    foreach (var c in G.State.Colonies)
                    {
                        var otherBody = G.FindBody(c.BodyId);
                        if (other == null && c.Id != colonyId && Game.CanBeTerraformed(otherBody) && c.Tier >= G.TerraformTierNeeded(otherBody)) other = c;
                    }
                    if (other != null) Check(G.StartTerraform(other.Id, _app.NowMs) == Err.Busy, "only one world is terraformed at a time (" + G.BodyName(other.BodyId) + " waits)");
                    else Check(true, "one-at-a-time check skipped: no other colony of this run is grown far enough to terraform");
                    Advance((active.EndMs - _app.NowMs) / 2);   // halfway, for the progress bar in the shot
                    yield return Frames(2);
                    hud.ScrollTo("terraform-card");
                    yield return Shot("29a_terraform_card");
                    var missing = hud.FindMissingKeys();
                    Check(missing.Count == 0, "no missing string keys on the Terraforming card" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
                }
                Advance(active.EndMs - _app.NowMs + 2000);
                yield return Frames(2);
                Check(G.TerraformStagesDone(bodyId) == stage, "terraforming stage " + stage + " finished (" + G.TerraformStagesDone(bodyId) + " of " + TerraformCatalog.StageCount + ")");
            }

            // --- the effects: a bounded environment bonus, the new site and the changed look
            Check(G.TerraformComplete(bodyId) && G.ActiveTerraform() == null, G.BodyName(bodyId) + " is fully terraformed");
            int bonus = G.TerraformBonusPermille(bodyId);
            var plan = G.Plan.FindColony(colonyId);
            Check(bonus == TerraformCatalog.StageCount * G.Config.TerraformStageBonusPermille && plan != null
                  && (plan.ExtractRate > extract0 || plan.LabRate > lab0 || extract0 + lab0 == 0),
                  "the environment bonus is " + Format.Percent(bonus) + " (extraction " + Format.PerSecond(extract0, Res.Ore) + " -> "
                  + Format.PerSecond(plan != null ? plan.ExtractRate : 0, Res.Ore) + ")");
            int extra = sites;   // the new site comes after the world's own
            Check(G.UnlockedSlots(colony) == sites + 1 && G.ColonySites(colony) == sites + 1, "one more building site is open (" + G.UnlockedSlots(colony) + " of " + G.ColonySites(colony) + ")");
            yield return Frames(3);
            Vector3 site = _app.World.SitePosition(bodyId, extra);
            Check(Vector3.Distance(site, _app.World.BodyPosition(bodyId)) > 0.05f, "the new site " + (extra + 1) + " is drawn on the planet");
            Check(_app.World.TerraformShown(bodyId) > 0.99f, "the planet shows its terraformed look (" + _app.World.TerraformShown(bodyId).ToString("0.00") + ")");

            // A facility on the new site, from its build menu.
            G.State.Credits += 1_000_000L * Units.Credits;
            _app.SelectSlot(extra);
            yield return Frames(2);
            Check(hud.Click("build-Generator"), "a Generator can be built on the terraformed site");
            Advance(30_000);
            var built = G.FindFacility(colony, extra);
            Check(built != null && built.Level >= 1, "the Generator on site " + (extra + 1) + " finished building");
            _app.SelectSlot(-1);
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("29_terraformed_world");
            var after = hud.FindMissingKeys();
            Check(after.Count == 0, "no missing string keys on the terraformed colony" + (after.Count > 0 ? " (" + string.Join(", ", after) + ")" : ""));

            _app.BackToSystem();
            _app.SwitchSystem(0);
            _app.SetTab(Tab.Command);
            yield return OnCommandView(CommandView.Station);
            Check(G.IsMilestoneUnlocked(39), "the First Breath milestone was reached");
            var command = hud.FindMissingKeys();
            // v0.32.0: the Command tab has two views; both are read.
            hud.ShowCommandView(CommandView.Goals);
            yield return Frames(2);
            foreach (string key in hud.FindMissingKeys()) if (!command.Contains(key)) command.Add(key);
            Check(command.Count == 0, "no missing string keys in either view of the Command tab with terraforming" + (command.Count > 0 ? " (" + string.Join(", ", command) + ")" : ""));
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ the build queue (v0.24.0)

        /// <summary>
        /// v0.24.0: with a megaproject stage under way, queues the next stage from the Megaprojects
        /// card ("mega-queue-ID"), checks it is listed on the Build queue card and paid, cancels it
        /// there ("queue-cancel-1") and checks the refund, queues two stages, advances the clock past
        /// the stage under way and checks the first queued one started by itself, then takes the
        /// shot of the Command tab with the queue. Test grants (each stage's price) are fine: the run
        /// is in memory.
        /// </summary>
        private IEnumerator RunBuildQueue()
        {
            var hud = _app.Hud;
            _app.SetTab(Tab.Command);
            yield return OnCommandView(CommandView.Station);   // v0.32.0: megaprojects and the build queue are in the Station view

            // A stage under way: the project with the most stages left (test grant of its price).
            if (G.ActiveMegaproject() == null)
            {
                int pick = 0, left = 0;
                foreach (var def in G.Config.Megaprojects)
                {
                    int l = def.StageCount - G.MegaStagesDone(def.Id);
                    if (l > left) { pick = def.Id; left = l; }
                }
                Check(pick != 0, "a megaproject has stages left to build");
                if (pick == 0) yield break;
                GrantMegaStage(G.MegaNextStage(pick), G.MegaStageCredits(G.MegaNextStage(pick)), G.MegaStageData(G.MegaNextStage(pick)));
                Check(G.StartMegaproject(pick, _app.NowMs) == Err.Ok, "a stage of " + Strings.MegaprojectName(pick) + " is under way for the queue");
            }
            var active = G.ActiveMegaproject();
            if (active == null) yield break;
            Check(G.State.BuildQueue.Count == 0, "nothing is queued yet");

            // --- queue the next stage from the Megaprojects card
            int target = NextQueueTarget(active.Id);
            Check(target != 0, "a megaproject stage can be queued");
            if (target == 0) yield break;
            var next = G.NextMegaToQueue(target);
            GrantMegaStage(next.Stage, next.Credits, next.Data);
            _app.StructureVersion++;
            yield return Frames(2);   // the rebuilt card enables the Queue button on its first update
            string queueButton = "mega-queue-" + target;
            hud.ScrollTo("mega-" + target);
            Check(hud.Has(queueButton) && !hud.Has("mega-start-" + target), "the Megaprojects card offers Queue (" + queueButton + ") instead of Start while a stage builds");
            long credits0 = G.State.Credits;
            Check(hud.Click(queueButton), "Queue button queues stage " + next.Stage + " of " + Strings.MegaprojectName(target));
            Check(G.State.BuildQueue.Count == 1 && G.ActiveMegaproject() == active, "the stage waits in the queue behind the one under way");
            if (G.State.BuildQueue.Count != 1) yield break;
            var item = G.State.BuildQueue[0];
            Check(item.Credits == next.Credits && item.Alloy == next.Alloy && item.Data == next.Data && G.State.Credits < credits0 - next.Credits * Units.Credits / 2,
                  "the queued stage was paid in full (" + item.Credits + " credits, " + item.Alloy + " alloy, " + item.Data + " data)");
            yield return Frames(2);
            hud.ScrollTo("build-queue-card");
            Check(hud.Has("build-queue-card") && hud.Has("queue-item-1") && hud.Has("queue-cancel-1"), "the Build queue card lists it with a Cancel button");

            // --- cancel it from the queue card: everything comes back
            long credits1 = G.State.Credits, data1 = G.State.ResearchData, alloy1 = G.State.Station.Alloy;
            Check(hud.Click("queue-cancel-1"), "Cancel button cancels the queued stage");
            var refund = G.LastQueueRefund;
            Check(G.State.BuildQueue.Count == 0, "the queue is empty after the cancel");
            Check(refund != null && refund.Credits == item.Credits * Units.Credits && refund.Data == item.Data * Units.Data
                  && refund.AlloyKept + refund.AlloySold == item.Alloy * Units.Alloy
                  && G.State.Credits >= credits1 + refund.Credits && G.State.ResearchData >= data1 + refund.Data && G.State.Station.Alloy >= alloy1 + (refund != null ? refund.AlloyKept : 0),
                  "the cancel gave back everything it cost" + (refund != null && refund.AlloySold > 0 ? " (" + Format.Amount(refund.AlloySold, Res.Alloy) + " alloy sold: the station was full)" : ""));
            yield return Frames(2);

            // --- queue two stages, then let the one under way finish: the first starts by itself
            for (int n = 0; n < 2; n++)
            {
                int t = NextQueueTarget(active.Id);
                if (t == 0) break;
                var p = G.NextMegaToQueue(t);
                GrantMegaStage(p.Stage, p.Credits, p.Data);
                _app.StructureVersion++;
                yield return Frames(2);
                hud.ScrollTo("mega-" + t);
                Check(hud.Click("mega-queue-" + t), "Queue button queues stage " + p.Stage + " of " + Strings.MegaprojectName(t) + " (" + (n + 1) + " waiting)");
            }
            Check(G.State.BuildQueue.Count == 2, "two stages wait in the queue (" + G.State.BuildQueue.Count + ")");
            if (G.State.BuildQueue.Count == 0) yield break;
            var plan = G.PlanBuildQueue();
            int firstTarget = plan[0].Target, firstStage = plan[0].Stage;
            long end = active.EndMs;
            Check(plan[0].StartMs == end && plan[0].EndMs == end + G.MegaStageMs(firstStage), "the first queued stage is due to start when the one under way finishes");
            Advance(end - _app.NowMs + 2000);
            yield return Frames(2);
            var started = G.ActiveMegaproject();
            Check(started != null && started.Id == firstTarget && G.MegaNextStage(firstTarget) == firstStage && started.EndMs == end + G.MegaStageMs(firstStage),
                  "the queued stage started by itself the moment the one ahead finished (" + Strings.MegaprojectName(firstTarget) + " stage " + firstStage + ")");
            Check(G.State.BuildQueue.Count == plan.Count - 1, "the rest still waits (" + G.State.BuildQueue.Count + ")");

            // --- the shot: the Command tab with the queue
            hud.ScrollTo("build-queue-card");
            yield return Shot("30_build_queue");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys with the build queue" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        /// <summary>The project whose next stage can be queued: the one under way first, then any other; 0 when none.</summary>
        private int NextQueueTarget(int preferred)
        {
            if (G.NextMegaToQueue(preferred) != null) return preferred;
            foreach (var def in G.Config.Megaprojects) if (G.NextMegaToQueue(def.Id) != null) return def.Id;
            return 0;
        }

        /// <summary>Test grant: a megaproject stage's credits and data, and its alloy at the station.</summary>
        private void GrantMegaStage(int stage, long credits, long data)
        {
            G.State.Credits += credits * Units.Credits;
            G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, G.MegaStageAlloy(stage) * Units.Alloy);
            G.State.ResearchData += data * Units.Data;
        }

        private static string RewardText(long[] reward)
        {
            return reward[0] + " cr, " + reward[1] + " alloy, " + reward[2] + " data";
        }

        /// <summary>Does something the event of this kind counts, through the rules' commands, and says what.</summary>
        private string EventAction(WeeklyEventKind kind)
        {
            long now = _app.NowMs;
            switch (kind)
            {
                case WeeklyEventKind.StarSurvey:
                {
                    for (int wait = 0; wait < 20 && G.IdleScout() == null; wait++)
                    {
                        Advance(60_000);
                        foreach (var m in new List<Mission>(G.State.Missions)) if (m.State == MissionState.Arrived) G.ClaimMission(m.Id, _app.NowMs);
                    }
                    int body = -1;
                    foreach (var sys in G.State.Systems)
                        foreach (var b in sys.Bodies)
                            if (body < 0 && !b.Surveyed && G.FindMissionForBody(b.Id) == null) body = b.Id;
                    if (body >= 0 && G.StartSurvey(body, _app.NowMs) == Err.Ok)
                    {
                        Advance(G.SurveySeconds(body) * 1000L + 2000);
                        var mission = G.FindMissionForBody(body);
                        if (mission != null) G.ClaimMission(mission.Id, _app.NowMs);
                        return "surveyed " + G.BodyName(body);
                    }
                    // Nothing left to survey nearby: open a star system instead.
                    for (int i = 0; i < G.Galaxy.Stars.Count; i++)
                    {
                        Err why;
                        if (!G.CanJumpTo(i, out why)) continue;
                        G.State.Credits += G.JumpCostCredits(i) * Units.Credits;
                        G.State.Station.Alloy = System.Math.Max(G.State.Station.Alloy, G.JumpCostAlloy(i) * Units.Alloy);
                        if (G.StartJump(i, _app.NowMs) != Err.Ok) continue;
                        Advance(G.FindMissionForSystem(i).EndMs - _app.NowMs + 2000);
                        G.ClaimMission(G.FindMissionForSystem(i).Id, _app.NowMs);
                        return "opened " + G.SystemName(i);
                    }
                    return "nothing to explore";
                }
                case WeeklyEventKind.ColonyDevelopment:
                    foreach (var c in G.State.Colonies)
                        foreach (var f in c.Facilities)
                        {
                            var def = G.Config.Facilities[f.Type];
                            if (f.UpgradeEndMs > 0 || f.Level >= def.MaxLevel) continue;
                            G.State.Credits += G.FacilityCostCredits(def, f.Level + 1) * Units.Credits;
                            G.State.Station.Alloy += G.Config.CostAlloy(def, f.Level + 1) * Units.Alloy;
                            if (G.Upgrade(c.Id, f.Slot, now) == Err.Ok) return "upgraded " + Strings.FacilityName(f.Type) + " on " + G.BodyName(c.BodyId);
                        }
                    return "nothing to build";
                case WeeklyEventKind.IndustrialInitiative:
                {
                    // Room at the station (alloy is kept by default, and a full station takes no
                    // deliveries), and a hauler bringing alloy from a refinery colony.
                    if (G.State.Station.Alloy > 0) G.Sell(Res.Alloy, -1, now);
                    bool route = false;
                    foreach (var r in G.State.Routes) if (r.Resource == Res.Alloy && r.ToLoc == 0) route = true;
                    if (!route)
                    {
                        Colony refinery = null;
                        foreach (var c in G.State.Colonies)
                            foreach (var f in c.Facilities)
                                if (refinery == null && f.Type == FacilityType.Refinery && f.Level > 0) refinery = c;
                        Ship hauler = null;
                        foreach (var s in G.State.Ships) if (s.Role == ShipRole.Hauler && (hauler == null || G.FindRouteByShip(s.Id) == null)) hauler = s;
                        if (refinery != null && hauler != null) G.AssignRoute(hauler.Id, refinery.Id, 0, Res.Alloy, now);
                    }
                    Advance(10 * 60_000);
                    return "ten minutes of alloy deliveries";
                }
                default:
                    // Scientific Breakthrough: the laboratories at work.
                    Advance(10 * 60_000);
                    return "ten minutes of laboratory work";
            }
        }

        /// <summary>TEST GRANT: moves the counter an event of this kind scores (the run is in memory).</summary>
        private void GrantEventScore(WeeklyEventKind kind, long amount)
        {
            var st = G.State.Stats;
            switch (kind)
            {
                case WeeklyEventKind.StarSurvey: st.Surveys += amount; break;
                case WeeklyEventKind.IndustrialInitiative: st.AlloyDelivered += amount; break;
                case WeeklyEventKind.ScientificBreakthrough: st.DataProduced += amount; break;
                default: st.CreditsInvested += amount; break;
            }
        }

        // ------------------------------------------------------------------ sound and settings

        private bool _settingsTaken;
        private bool _sound0, _motion0;
        private int _effects0, _ambience0;
        private GraphicsQuality _quality0;
        private TextSize _textSize0;
        private bool _contrast0, _markers0;
        private bool _calm0, _autoFire0;   // v0.30.0
        private int _music0;
        private bool _smooth0;   // v0.32.0

        /// <summary>The ambience loops the director layers (v0.30.0): three, of 7, 11 and 13 seconds.</summary>
        private const int AmbienceLoopCount = 3;

        /// <summary>Every synthesised clip exists and has samples, and something can hear them.</summary>
        private void CheckSounds()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            bool ok = SoundBank.Built && SoundBank.Ambience != null && SoundBank.Ambience.samples > 0;
            for (int i = 0; i < SoundBank.SfxCount; i++)
            {
                var clip = SoundBank.Get((Sfx)i);
                if (clip == null || clip.samples <= 0) ok = false;
            }
            // v0.30.0 (Audit 10): the ambience is three loops of different lengths, so it never repeats audibly.
            var loops = SoundBank.AmbienceLoops;
            string lengths = "";
            if (loops == null || loops.Length != AmbienceLoopCount) ok = false;
            else
                foreach (var loop in loops)
                {
                    if (loop == null || loop.samples <= 0) { ok = false; continue; }
                    lengths += (lengths.Length > 0 ? ", " : "") + loop.length.ToString("0.0", inv) + " s";
                }
            Check(ok, "all " + SoundBank.SfxCount + " sounds and the ambience loops were synthesised ("
                      + SoundBank.BuildMs.ToString("0.0", inv) + " ms; " + (loops != null ? loops.Length : 0) + " loops: " + lengths + ")");
            Check(AudioDirector.GainCount == SoundBank.SfxCount, "every sound has its place in the mix (" + AudioDirector.GainCount + " gains for " + SoundBank.SfxCount + " sounds)");
            Check(AudioDirector.I != null, "audio director is running");
            Check(FindAnyObjectByType<AudioListener>() != null, "an audio listener exists");
        }

        /// <summary>
        /// Presses the settings buttons on the Settings card, in the Settings overlay behind the gear
        /// since v0.32.0 (it was at the bottom of the Command tab). Device preferences live in
        /// PlayerPrefs, so every value is put back afterwards, and again in Finish if the run stops early.
        /// </summary>
        private IEnumerator CheckSettings()
        {
            var hud = _app.Hud;
            yield return OpenSettings();
            Check(hud.SettingsOpen && hud.Has("settings-card"), "Settings card is in the Settings overlay");
            TakeSettings();

            Check(hud.Click("set-sound") && Settings.Sound != _sound0, "Sound button toggles sound");
            Check(hud.Click("set-sound") && Settings.Sound == _sound0, "a second press on Sound restores it");

            Check(hud.Click("set-quality") && Settings.Quality != _quality0, "Graphics quality button toggles quality");
            yield return Frames(3);   // render a few frames at the other quality
            Check(hud.Click("set-quality") && Settings.Quality == _quality0, "a second press on Graphics quality restores it");

            Check(hud.Click("set-motion") && Settings.ReducedMotion != _motion0, "Reduced motion button toggles");
            yield return Frames(3);
            Check(hud.Click("set-motion") && Settings.ReducedMotion == _motion0, "a second press on Reduced motion restores it");

            bool guidance0 = Settings.Guidance;
            Check(hud.Click("set-guidance") && Settings.Guidance != guidance0, "Guidance button toggles guidance");
            Check(hud.Click("set-guidance") && Settings.Guidance == guidance0, "a second press on Guidance restores it");

            Check(_effects0 < 100 ? hud.Click("set-fx-up") && Settings.EffectsVolume > _effects0
                                  : hud.Click("set-fx-down") && Settings.EffectsVolume < _effects0, "effects volume buttons change the volume");
            Check(_ambience0 < 100 ? hud.Click("set-amb-up") && Settings.AmbienceVolume > _ambience0
                                   : hud.Click("set-amb-down") && Settings.AmbienceVolume < _ambience0, "ambience volume buttons change the volume");

            RestoreSettings();
            Check(Settings.Sound == _sound0 && Settings.EffectsVolume == _effects0 && Settings.AmbienceVolume == _ambience0
                  && Settings.ReducedMotion == _motion0 && Settings.Quality == _quality0, "device settings are back as they were");
            _app.StructureVersion++;   // the card shows the restored values
            hud.CloseSettings();
            yield return Frames(2);
        }

        /// <summary>
        /// v0.15.0 accessibility settings, pressed on the Settings card (in the Settings overlay since
        /// v0.32.0): status markers on and off (checked on the world labels behind the sheet, with the
        /// overlay closed), then the largest text with high contrast, where the layout must still fit a
        /// 9:16 screen and the text must stay legible (measured on the Command tab with the overlay
        /// closed: an open overlay holds the toasts back and dims the resource bar).
        /// Everything is put back afterwards, and again in Finish if the run stops early.
        /// </summary>
        private IEnumerator CheckAccessibility()
        {
            var hud = _app.Hud;
            yield return OpenSettings();
            Check(hud.Has("set-text-size") && hud.Has("set-contrast") && hud.Has("set-markers"), "text size, contrast and status marker buttons are on the Settings card in the Settings overlay");
            TakeSettings();

            // Status markers: the home system's colony labels (good) carry a mark only while the setting
            // is on. Each press is made in the overlay; the labels are read with it closed.
            if (!Settings.StatusMarkers) hud.Click("set-markers");
            hud.CloseSettings();
            yield return Frames(2);
            Check(Settings.StatusMarkers && hud.MarkedLabelCount() > 0, "with status markers on, world labels carry a status mark (" + hud.MarkedLabelCount() + ")");
            yield return OpenSettings();
            Check(hud.Click("set-markers") && !Settings.StatusMarkers, "Status markers button turns the marks off");
            hud.CloseSettings();
            yield return Frames(2);
            Check(hud.MarkedLabelCount() == 0, "with status markers off, no world label carries a mark");
            yield return OpenSettings();
            Check(hud.Click("set-markers") && Settings.StatusMarkers, "a second press on Status markers turns them back on");

            // Text size cycles Normal, Large, Larger: press until Larger, whatever the device had.
            float width0 = hud.PanelWidth;
            Vector2 bars0 = hud.FixedBarHeights();
            for (int press = 0; press < 3 && Settings.TextSize != TextSize.Larger; press++) hud.Click("set-text-size");
            Check(Settings.TextSize == TextSize.Larger, "Text size button reaches Larger");
            if (!Settings.HighContrast) hud.Click("set-contrast");
            Check(Settings.HighContrast, "High contrast button turns high contrast on");
            // v0.32.0: the fit is measured on the Command tab's Station view (the Settings card is no
            // longer in the sheet), with the overlay closed so the toasts below are drawn.
            hud.CloseSettings();
            yield return OnCommandView(CommandView.Station);
            hud.ScrollTo("station-card");
            // Three long messages at once: the toast stack is the tallest the top area gets.
            hud.Toast(Strings.T("app.save_restored"));
            hud.Toast(Strings.T("app.save_unreadable"));
            hud.Toast(Strings.T("app.save_restored"));
            yield return Frames(4);
            Check(hud.TextSizeApplied == TextSize.Larger && hud.TextScaleApplied > 1.25f && hud.HighContrastShown, "larger text and high contrast are applied without a restart (scale "
                  + hud.TextScaleApplied.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");
            // Measured, not just what the HUD asked for: the panel really is narrower in panel units.
            float expected = Settings.TextScale(TextSize.Larger) / Settings.TextScale(_textSize0), width1 = hud.PanelWidth;
            Check(width1 > 0f && Mathf.Abs(width0 / width1 - expected) < 0.03f, "the panel scale took effect (root width " + width0.ToString("0") + " -> " + width1.ToString("0")
                  + ", expected ratio " + expected.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");
            Vector2 bars1 = hud.FixedBarHeights();
            Check(bars1.x >= bars0.x * 0.97f - 1f && bars1.y >= bars0.y * 0.97f - 1f, "the resource bar and tab bar are not squashed at Larger text (heights "
                  + bars0.x.ToString("0") + "/" + bars0.y.ToString("0") + " -> " + bars1.x.ToString("0") + "/" + bars1.y.ToString("0") + ")");
            Check(hud.LayoutLooksValid(), "HUD has a valid layout at Larger text with high contrast");
            Check(hud.LayoutFits(), "at Larger text the top area, sheet and tab bar fit the screen without overlapping (" + hud.LayoutSummary() + ")");
            yield return MeasureText();
            Check(_textPixels > 110, "HUD text is legible at Larger text with high contrast (" + _textPixels + " bright pixels in the resource bar)");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys at Larger text" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return Shot("25_accessibility_larger_text");
            // v0.28.0: tabs open their sheet at Half, so the tallest case is checked on purpose: the
            // sheet at Full with the peek strip, at Larger text.
            hud.SetSheetState(Hud.SheetState.Full);
            yield return Frames(4);
            Check(hud.SheetNow == Hud.SheetState.Full && hud.LayoutLooksValid() && hud.LayoutFits(),
                  "at Larger text the sheet at Full, the peek strip and the tab bar fit without overlapping (" + hud.LayoutSummary() + ")");
            Check(hud.PeekFits(), "at Larger text the peek strip keeps its income, Next slots and toggle inside it");
            yield return Shot("25c_accessibility_full_sheet");
            if (G.InCommissions) yield return CheckCommissionClaim("at Larger text");
            hud.SetSheetState(Hud.SheetState.Half);
            yield return Frames(2);

            // The map with its world labels at the same settings.
            _app.SetTab(Tab.Map);
            yield return Frames(3);
            Check(hud.LayoutLooksValid() && hud.LayoutFits(), "the map view fits at Larger text (" + hud.LayoutSummary() + ")");
            yield return Shot("25b_accessibility_map");
            _app.SetTab(Tab.Command);
            yield return Frames(2);

            RestoreSettings();
            yield return Frames(4);
            Check(Settings.TextSize == _textSize0 && Settings.HighContrast == _contrast0 && Settings.StatusMarkers == _markers0,
                  "accessibility settings are back as they were");
            Check(hud.HighContrastShown == _contrast0 && hud.TextSizeApplied == _textSize0, "the HUD follows the restored settings");
            Check(hud.LayoutLooksValid(), "HUD has a valid layout after the accessibility settings are restored");
            _app.StructureVersion++;   // the card shows the restored values
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ guidance

        private bool _guidanceTaken, _guidance0;

        /// <summary>Guidance is a device preference: remember it, switch it on for the run, and put it back in Finish.</summary>
        private void TakeGuidance()
        {
            _guidance0 = Settings.Guidance;
            _guidanceTaken = true;
            Settings.Guidance = true;
        }

        private void RestoreGuidance()
        {
            if (_guidanceTaken) Settings.Guidance = _guidance0;
        }

        /// <summary>At the very start the guide sends the scout to the guaranteed rocky world.</summary>
        private void CheckGuideAtStart(int rocky)
        {
            var hud = _app.Hud;
            var t = hud.GuideNow;
            bool onRocky = (t.Kind == GuideKind.Body && t.Id == rocky) || (t.Kind == GuideKind.Button && t.Button == "act-survey");
            Check(onRocky, "at the start the guide points at the rocky world or the survey button (" + t + ")");
            Check(t.Hint != null && t.Hint.IndexOf("scout", StringComparison.OrdinalIgnoreCase) >= 0, "the first hint mentions the scout");
            Check(hud.GuideHintShown(), "the hint line is shown under the contract card");
            Check(t.Kind != GuideKind.Body || _app.World.GuideShown, "the guided world has a ring");
        }

        /// <summary>With Guidance off nothing is highlighted; switching it back on restores the guide.</summary>
        private IEnumerator CheckGuidanceOff()
        {
            var hud = _app.Hud;
            Settings.Guidance = false;
            yield return Frames(3);
            Check(hud.GuideNow.Kind == GuideKind.None && !hud.GuideShown(), "with Guidance off no highlight, ring or hint is shown");
            Settings.Guidance = true;
            yield return Frames(3);
            Check(hud.GuideShown(), "switching Guidance back on brings the guide back");
        }

        private void TakeSettings()
        {
            _sound0 = Settings.Sound;
            _effects0 = Settings.EffectsVolume;
            _ambience0 = Settings.AmbienceVolume;
            _motion0 = Settings.ReducedMotion;
            _quality0 = Settings.Quality;
            _textSize0 = Settings.TextSize;
            _contrast0 = Settings.HighContrast;
            _markers0 = Settings.StatusMarkers;
            _calm0 = Settings.CalmMode;
            _autoFire0 = Settings.OverdriveAutoFire;
            _music0 = Settings.MusicVolume;
            _smooth0 = Settings.Smooth;
            _settingsTaken = true;
        }

        private void RestoreSettings()
        {
            if (!_settingsTaken) return;
            // The setters write only values that differ, so untouched preferences stay untouched.
            Settings.Sound = _sound0;
            Settings.EffectsVolume = _effects0;
            Settings.AmbienceVolume = _ambience0;
            Settings.ReducedMotion = _motion0;
            Settings.Quality = _quality0;
            Settings.TextSize = _textSize0;
            Settings.HighContrast = _contrast0;
            Settings.StatusMarkers = _markers0;
            Settings.CalmMode = _calm0;
            Settings.OverdriveAutoFire = _autoFire0;
            Settings.MusicVolume = _music0;
            // v0.32.0: Smooth follows the graphics quality until it is set, so it is set only when it differs.
            if (Settings.Smooth != _smooth0) Settings.Smooth = _smooth0;
        }

        // ------------------------------------------------------------------ save, quit, relaunch

        private IEnumerator RunSave()
        {
            var hud = _app.Hud;
            int rocky = BodyOfType(BodyType.Rocky), desert = BodyOfType(BodyType.Desert);
            if (File.Exists(FingerprintPath)) File.Delete(FingerprintPath);
            // Every real save also records what was written, by a route independent of JsonUtility.
            _app.AfterSave = state => File.WriteAllText(FingerprintPath, StateFingerprint.Of(state));
            yield return Prepare();
            _hudStart = hud.Diagnostics();

            Check(!_app.LoadedFromSave, "save phase starts from a new game");
            _app.SelectBody(rocky);
            yield return Frames(2);
            Check(hud.Click("act-survey"), "survey started");
            Advance(22000);
            yield return Frames(3);
            Check(hud.Click("act-claim-survey"), "survey collected");
            yield return Frames(2);
            hud.Click("contract-claim");
            Check(hud.Click("act-outpost"), "outpost established");
            yield return Frames(2);
            hud.Click("contract-claim");
            var colony = G.FindColonyOnBody(rocky);
            long now = _app.NowMs;
            Check(G.Build(colony.Id, 0, FacilityType.Generator, now) == Err.Ok, "generator ordered");
            Check(G.Build(colony.Id, 1, FacilityType.Extractor, now) == Err.Ok, "extractor ordered");
            Advance(12000);
            // v0.29.0 review: the hauler is left waiting for its first launch, so the Autopilot launches
            // it while the game is closed (checked after the relaunch). Nothing has sold yet, so the
            // extractor upgrade below may need a TEST GRANT of credits.
            var extractorNow = G.FindFacility(colony, 1);
            if (extractorNow != null && extractorNow.UpgradeEndMs > _app.NowMs) Advance(extractorNow.UpgradeEndMs - _app.NowMs + 1000);
            Check(G.LaunchableHauler() != null && G.AutopilotAtMs > _app.NowMs, "the hauler is left waiting, with the Autopilot due ("
                  + Format.Duration(G.AutopilotAtMs - _app.NowMs) + ")");
            bool granted = false;
            long upgradeCost = G.QuoteFacilityUpgrade(colony.Id, 1, 1).Credits * Units.Credits;
            if (G.State.Credits < upgradeCost) { G.State.Credits = upgradeCost; granted = true; }

            // Story state away from its defaults, so the save and load fingerprints cover it through JsonUtility.
            G.MarkStory(Story.Outpost);
            G.MarkTip(Story.TipData);
            // Leave work in flight so the relaunch has timers to finish.
            Check(G.Upgrade(colony.Id, 1, _app.NowMs) == Err.Ok, "extractor upgrade left running");
            Check(G.StartSurvey(desert, _app.NowMs) == Err.Ok, "second survey left in flight");
            _app.StructureVersion++;
            yield return Shot("save_before_quit");

            _hudEnd = hud.Diagnostics();
            yield return MeasureText();
            Check(_textPixels > 110, "HUD text is legible (" + _textPixels + " bright pixels in the resource bar)");
            // Last: the Autopilot must not have fired before the quit, or the load phase checks nothing.
            Check(G.LaunchableHauler() != null && G.AutopilotAtMs > _app.NowMs, "the hauler still waits at the quit ("
                  + Format.Duration(G.AutopilotAtMs - _app.NowMs) + " before the Autopilot)");
            _summary = "quitting with " + Format.Amount(G.State.Credits, Res.Credits) + " credits, 1 outpost, a hauler waiting for the Autopilot, 2 jobs in flight"
                       + (granted ? " (credits granted for the upgrade)" : "");
            // Finish() quits through Application.Quit, so OnApplicationQuit performs the real save.
        }

        private IEnumerator RunLoad()
        {
            var hud = _app.Hud;
            int rocky = BodyOfType(BodyType.Rocky), desert = BodyOfType(BodyType.Desert);
            yield return Prepare();
            _hudStart = hud.Diagnostics();

            Check(_app.LoadedFromSave, "game started from the save file");
            Check(G.State.UniverseSeed == 12345, "universe seed survived the save");
            string expected = File.Exists(FingerprintPath) ? File.ReadAllText(FingerprintPath) : null;
            Check(expected != null, "fingerprint of the saved state exists");
            Check(expected != null && expected == _app.LoadedFingerprint, "loaded state equals the saved state, field for field");
            Check(expected != null && expected.Length > 400, "fingerprint covers a real game state");

            var report = _app.OfflineReport;
            Check(report != null, "return summary raised on launch");
            if (report != null)
            {
                Check(report.ElapsedMs >= 2 * 3600_000L - 300_000, "summary covers the time away (" + Format.Duration(report.ElapsedMs) + ")");
                Check(report.OreExtracted > 0, "ore was mined while away");
                Check(report.CreditsEarned > 0, "credits were earned while away");
                Check(report.Completed.Count >= 2, "timers finished while away (" + report.Completed.Count + ")");
            }
            var colony = G.FindColonyOnBody(rocky);
            Check(colony != null, "outpost survived the save");
            if (colony != null)
            {
                var extractor = G.FindFacility(colony, 1);
                Check(extractor != null && extractor.Level == 2 && extractor.UpgradeEndMs == 0, "extractor upgrade completed while away");
            }
            var mission = G.FindMissionForBody(desert);
            Check(mission != null && mission.State == MissionState.Arrived, "survey arrived while away and is still claimable");
            // v0.29.0 review: the hauler left waiting was launched by the Autopilot while away: one ore route, and the line says so.
            Check(G.State.Routes.Count == 1 && G.State.Routes[0].Resource == Res.Ore && G.LaunchableHauler() == null && G.AutopilotAtMs == 0,
                  "the Autopilot launched the waiting hauler while away (" + G.State.Routes.Count + " route)");
            if (report != null && colony != null)
                Check(report.Completed.Contains(Strings.F("job.autopilot_launched", G.BodyName(colony.BodyId))), "the welcome-back summary says the Autopilot launched it");

            yield return Shot("load_welcome_back");
            Check(hud.Click("offline-ok"), "return summary dismissed");
            if (mission != null) Check(G.ClaimMission(mission.Id, _app.NowMs) == Err.Ok, "survey claimed after relaunch");
            _app.StructureVersion++;
            yield return Shot("load_after");

            _hudEnd = hud.Diagnostics();
            yield return MeasureText();
            Check(_textPixels > 110, "HUD text is legible (" + _textPixels + " bright pixels in the resource bar)");
            _summary = "relaunched after " + (report != null ? Format.Duration(report.ElapsedMs) : "?") + " away";
        }

        /// <summary>
        /// Launched after the newest save has been deliberately corrupted. The game must fall back
        /// to the previous save and keep the unreadable file instead of overwriting it.
        /// </summary>
        /// <summary>
        /// v0.22.0 renamed the game, which moves the desktop save folder: the save from the old
        /// "Frontier Prototype/Project Frontier" folder is copied once, never over an existing save.
        /// Checked on throwaway folders, never the player's.
        /// </summary>
        private void CheckLegacySaveCopy()
        {
            string root = Path.Combine(Path.GetTempPath(), "longorbit-rename-check-" + System.Guid.NewGuid().ToString("N"));
            const string oldName = "frontier_save_v1.json", newName = "longorbit_save_v1.json";
            try
            {
                string current = Path.Combine(root, "Long Orbit", "Long Orbit");
                string legacy = GameApp.LegacySaveDir(current);
                Check(legacy == Path.Combine(root, "Frontier Prototype", "Project Frontier"), "the old save folder is found next to the new one");
                Directory.CreateDirectory(legacy);
                File.WriteAllText(Path.Combine(legacy, oldName), "old");
                File.WriteAllText(Path.Combine(legacy, oldName + ".bak"), "old backup");
                Check(GameApp.MigrateLegacySave(current, current, legacy), "a save in the old folder is carried over");
                Check(File.ReadAllText(Path.Combine(current, newName)) == "old" && File.ReadAllText(Path.Combine(current, newName + ".bak")) == "old backup",
                      "the save and its backup arrive unchanged under the new name");
                Check(File.Exists(Path.Combine(legacy, oldName)), "the old save is left in place");
                File.WriteAllText(Path.Combine(current, newName), "new");
                Check(!GameApp.MigrateLegacySave(current, current, legacy) && File.ReadAllText(Path.Combine(current, newName)) == "new",
                      "an existing save is never overwritten");

                // v0.22.0 wrote the old file name in the new folder: that one is preferred.
                string v22 = Path.Combine(root, "v22");
                Directory.CreateDirectory(v22);
                File.WriteAllText(Path.Combine(v22, oldName), "v0.22");
                Check(GameApp.MigrateLegacySave(v22, v22, legacy) && File.ReadAllText(Path.Combine(v22, newName)) == "v0.22",
                      "a save written by v0.22.0 under the old file name is carried over first");
            }
            catch (System.Exception e) { Check(false, "the old save could be carried over (" + e.Message + ")"); }
            finally { try { Directory.Delete(root, true); } catch (System.Exception) { } }
        }

        private IEnumerator RunRecover()
        {
            var hud = _app.Hud;
            yield return Prepare();
            _hudStart = hud.Diagnostics();
            Check(_app.LoadedFromSave, "game started from a save despite the corrupted file");
            Check(_app.RecoveredFromBackup, "the previous save was used");
            Check(G.State.UniverseSeed == 12345, "the recovered game is the player's game");
            Check(G.State.Colonies.Count == 1, "the outpost is still there");
            Check(_app.UnreadableSaveCopy != null && File.Exists(_app.UnreadableSaveCopy), "the unreadable save was kept, not overwritten");
            CheckLegacySaveCopy();
            yield return Shot("recover");
            // The welcome-back overlay dims the resource bar; close it before measuring the text.
            if (_app.OfflineReport != null) Check(hud.Click("offline-ok"), "return summary dismissed");
            yield return Frames(3);
            _hudEnd = hud.Diagnostics();
            yield return MeasureText();
            Check(_textPixels > 110, "HUD text is legible (" + _textPixels + " bright pixels in the resource bar)");
            _summary = "recovered from the previous save";
        }

        // ------------------------------------------------------------------ result

        private void Finish()
        {
            Application.logMessageReceived -= OnLog;
            RestoreSettings();
            RestoreGuidance();
            float avgMs = _frames > 0 ? _frameTime / _frames * 1000f : 0f;
            bool passed = _failed == 0 && _errors.Count == 0;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"phase\": \"").Append(_app.Smoke).Append("\",\n");
            sb.Append("  \"passed\": ").Append(passed ? "true" : "false").Append(",\n");
            sb.Append("  \"summary\": \"").Append(Escape(_summary)).Append("\",\n");
            sb.Append("  \"failedChecks\": ").Append(_failed).Append(",\n");
            sb.Append("  \"loggedErrors\": ").Append(_errors.Count).Append(",\n");
            sb.Append("  \"frames\": ").Append(_frames).Append(",\n");
            sb.Append("  \"averageFrameMs\": ").Append(avgMs.ToString("0.00", inv)).Append(",\n");
            sb.Append("  \"worstFrameMs\": ").Append((_worstFrame * 1000f).ToString("0.00", inv)).Append(",\n");
            sb.Append("  \"screen\": \"").Append(Screen.width).Append("x").Append(Screen.height).Append("\",\n");
            sb.Append("  \"display\": \"").Append(Display.displays[0].renderingWidth).Append("x").Append(Display.displays[0].renderingHeight).Append("\",\n");
            sb.Append("  \"graphicsDevice\": \"").Append(Escape(SystemInfo.graphicsDeviceName)).Append("\",\n");
            sb.Append("  \"noDisplayFallback\": ").Append(_headless ? "true" : "false").Append(",\n");
            sb.Append("  \"startupMs\": ").Append(_app.StartupTotalMs.ToString("0", inv)).Append(",\n");
            sb.Append("  \"startupWallMs\": ").Append(_app.StartupWallMs.ToString("0", inv)).Append(",\n");
            sb.Append("  \"startupSteps\": \"").Append(Escape(_startupSteps)).Append("\",\n");
            sb.Append("  \"loadingScreen\": \"").Append(Escape(_loadingScreen)).Append("\",\n");
            sb.Append("  \"art\": \"").Append(Escape(ArtSummary())).Append("\",\n");
            sb.Append("  \"hudAtStart\": \"").Append(Escape(_hudStart)).Append("\",\n");
            sb.Append("  \"hudAtEnd\": \"").Append(Escape(_hudEnd)).Append("\",\n");
            sb.Append("  \"checks\": [\n");
            for (int i = 0; i < _checks.Count; i++) sb.Append("    \"").Append(Escape(_checks[i])).Append(i < _checks.Count - 1 ? "\",\n" : "\"\n");
            sb.Append("  ],\n  \"errors\": [\n");
            for (int i = 0; i < _errors.Count; i++) sb.Append("    \"").Append(Escape(_errors[i])).Append(i < _errors.Count - 1 ? "\",\n" : "\"\n");
            sb.Append("  ]\n}\n");
            string file = _app.Smoke == SmokePhase.Save ? "result_save.json"
                : _app.Smoke == SmokePhase.Load ? "result_load.json"
                : _app.Smoke == SmokePhase.Recover ? "result_recover.json"
                : "smoke_result.json";
            File.WriteAllText(Path.Combine(OutputDir, file), sb.ToString());
            Application.Quit(passed ? 0 : 1);
        }

        private static string Escape(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
        }
    }
}
