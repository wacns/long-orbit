using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.32.0 "Clean deck": the store frames. Only with "-store-shots" on the command line of a full
    /// scripted run (-smoke); without it this returns at once and the run is exactly as before.
    ///
    /// Six portrait frames go to LongOrbit/Logs/store/ (the folder beside the run's own output):
    /// on the late game 06_late_system (the home system with its megaprojects) and 05_transient_catch
    /// (a hauler on its way to a Transient, with the verbs switched on for the pass as RunVerbs does);
    /// then on a new game with the run's seed, played through the opening: 01_opening_reveal (the first
    /// survey fading the world in), 02_docking_pops (the first hauler docking), 03_breakpoint_banner
    /// (Twin Drills) and 04_upgrades_view. Each is captured at 1080x1920: the window size times a
    /// whole factor (2 from the 540x960 window verify.ps1 uses). A player with a display and a window
    /// that is not 9:16 is resized to 1080x1920 first; with no display the HUD is drawn through a
    /// texture of the startup size, so the window is left alone. The real size is logged.
    /// About 8 seconds of the opening are also captured at 12 frames a second, at the window size,
    /// into LongOrbit/Logs/store/gif/ (frame_000.png ...), for tools/store-gif.ps1.
    /// Everything is put back afterwards: the late game (from its save JSON, with its clock), the
    /// verbs' switches and every setting.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        private const string StoreShotsFlag = "-store-shots";
        private const int StoreWidth = 1080, StoreHeight = 1920;
        private const float StoreGifFps = 12f;
        private const int StoreGifMaxFrames = 96;   // 8 s at 12 frames a second

        private string _storeDir, _storeGifDir;
        private int _storeGifFrames;
        private readonly List<string> _storeShots = new List<string>();

        /// <summary>True when the run was started with -store-shots.</summary>
        private static bool StoreShotsWanted()
        {
            foreach (string arg in Environment.GetCommandLineArgs())
                if (string.Equals(arg, StoreShotsFlag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>The whole factor from the window to 1080x1920, or 0 when the window is not a whole fraction of it.</summary>
        private static int StoreSuperSize()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return 0;
            int k = Mathf.Max(1, Mathf.RoundToInt((float)StoreWidth / Screen.width));
            return Screen.width * k == StoreWidth && Screen.height * k == StoreHeight ? k : 0;
        }

        private IEnumerator RunStoreShots()
        {
            if (!StoreShotsWanted() || _app.Smoke != SmokePhase.Full) yield break;
            var hud = _app.Hud;
            string output = Path.GetFullPath(OutputDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            _storeDir = Path.Combine(Path.GetDirectoryName(output) ?? output, "store");
            _storeGifDir = Path.Combine(_storeDir, "gif");
            Directory.CreateDirectory(_storeGifDir);
            foreach (string old in Directory.GetFiles(_storeGifDir, "frame_*.png")) File.Delete(old);   // this pass's own output from an earlier pass
            _storeGifFrames = 0;
            _storeShots.Clear();

            // --- the size: 1080x1920, by a whole factor of the window, or a resized window when there is a display
            int width0 = Screen.width, height0 = Screen.height;
            bool resized = false;
            if (StoreSuperSize() == 0 && HeadlessTexture == null && !Application.isEditor)
            {
                Screen.SetResolution(StoreWidth, StoreHeight, FullScreenMode.Windowed);
                resized = true;
                yield return new WaitForSecondsRealtime(1.5f);
            }
            int k = Mathf.Max(1, StoreSuperSize());
            string size = (Screen.width * k) + "x" + (Screen.height * k);
            Debug.Log("[LongOrbit] store frames at " + size + " (window " + Screen.width + "x" + Screen.height + ", x" + k + (resized ? ", resized from " + width0 + "x" + height0 : "") + ")");
            Check(true, "store frames are captured at " + size + (size == StoreWidth + "x" + StoreHeight ? "" : " (not " + StoreWidth + "x" + StoreHeight
                        + ": the window is " + Screen.width + "x" + Screen.height + ")") + " into " + _storeDir);

            // --- the late game, kept as its save to put back afterwards
            string lateJson = JsonUtility.ToJson(G.State);
            long offset0 = _app.DebugOffsetMs, wall0 = HandsOnWallMs();
            var sheet0 = hud.SheetNow;
            TakeSettings();
            try
            {
                Settings.TextSize = TextSize.Normal;
                Settings.HighContrast = false;
                Settings.ReducedMotion = false;
                Settings.CalmMode = false;
                yield return StoreLateSystem();   // 06
                yield return StoreCatch();        // 05
                yield return StoreOpening();      // 01-04 and the frame sequence
            }
            finally
            {
                Hud.VerbsInSmoke = false;
                WorldView.TransientsInSmoke = false;
                WorldView.FeelInSmoke = false;
                RestoreSettings();
                if (resized) Screen.SetResolution(width0, height0, FullScreenMode.Windowed);
            }

            // --- every frame there, and the late game put back for the rest of the run
            yield return Frames(3);
            var missing = new List<string>();
            foreach (string shot in _storeShots) if (!File.Exists(Path.Combine(_storeDir, shot + ".png"))) missing.Add(shot);
            Check(_storeShots.Count == 6 && missing.Count == 0, "the six store frames are written (" + string.Join(", ", _storeShots) + (missing.Count > 0 ? "; missing " + string.Join(", ", missing) : "") + ")");
            Check(_storeGifFrames >= StoreGifMaxFrames / 2, "the opening's frame sequence is captured for the GIF (" + _storeGifFrames + " frames at up to " + StoreGifFps + " a second)");
            CleanHome();
            hud.SetSheetState(sheet0);
            var state = JsonUtility.FromJson<GameState>(lateJson);
            var game = state != null ? Game.FromState(GameConfig.CreateDefault(), state) : null;
            Check(game != null && _app.RestoreGameForSmoke(game, offset0 - (HandsOnWallMs() - wall0)), "the late game is put back after the store frames");
            if (resized) yield return new WaitForSecondsRealtime(1.5f);
            yield return HandsOnBannersGone(10f);
            yield return new WaitForSecondsRealtime(3.5f);   // the toasts of the pass go before the story's shots
        }

        /// <summary>One store frame at 1080x1920 (window x a whole factor), after the SetPass and triangle budget check.</summary>
        private IEnumerator StoreShot(string name)
        {
            yield return CheckSceneBudget("store frame " + name);
            yield return Frames(3);
            ScreenCapture.CaptureScreenshot(Path.Combine(_storeDir, name + ".png"), Mathf.Max(1, StoreSuperSize()));
            _storeShots.Add(name);
            yield return Frames(3);
        }

        /// <summary>Captures the screen at 12 frames a second for <paramref name="seconds"/> of real time, up to 8 s in all.</summary>
        private IEnumerator StoreRecord(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds, next = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < until)
            {
                if (Time.realtimeSinceStartup >= next && _storeGifFrames < StoreGifMaxFrames)
                {
                    ScreenCapture.CaptureScreenshot(Path.Combine(_storeGifDir, "frame_" + _storeGifFrames.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + ".png"));
                    _storeGifFrames++;
                    next += 1f / StoreGifFps;
                }
                yield return null;
            }
        }

        // ------------------------------------------------------------------ the late game

        private IEnumerator StoreLateSystem()
        {
            CleanHome();
            _app.World.OnFocusChanged();
            yield return new WaitForSecondsRealtime(1.5f);
            yield return StoreShot("06_late_system");
        }

        private IEnumerator StoreCatch()
        {
            var world = _app.World;
            var game = G;
            bool overdrive0 = game.Config.OverdriveEnabled, transients0 = game.Config.TransientsEnabled;
            try
            {
                // As RunVerbs: the verbs switched on in this game's rules and shown, their coach marks seen.
                game.Config.OverdriveEnabled = true;
                game.Config.TransientsEnabled = true;
                Settings.MarkIntroSeen("transients");
                Settings.MarkIntroSeen("overdrive");
                Hud.VerbsInSmoke = true;
                WorldView.TransientsInSmoke = true;
                CleanHome();
                _app.World.OnFocusChanged();
                Advance(1000);   // the verbs unlock at the next settlement
                yield return Frames(3);
                if (G.CatchInFlight) { AdvanceTo(G.State.Catch.ReturnMs + 1000); yield return Land(); }
                bool live = G.TransientsUnlocked && ToLiveTransient(2000, true);
                yield return new WaitForSecondsRealtime(0.5f);
                Check(live && world.TransientDrawn, "store: a Transient is live on the late game");
                if (!live || !world.TransientDrawn) yield break;
                world.HandleTap(world.TransientScreenPoint);
                Check(G.CatchInFlight, "store: tapping the Transient sends a hauler");
                Advance(3000);
                yield return new WaitForSecondsRealtime(0.3f);
                yield return StoreShot("05_transient_catch");
                Advance(VerbLandMs - 3000);
                yield return Land();
            }
            finally
            {
                Hud.VerbsInSmoke = false;
                WorldView.TransientsInSmoke = false;
                game.Config.OverdriveEnabled = overdrive0;
                game.Config.TransientsEnabled = transients0;
            }
        }

        // ------------------------------------------------------------------ the opening, on a new game

        private IEnumerator StoreOpening()
        {
            var hud = _app.Hud;
            var world = _app.World;
            _app.AdoptForCheck(Game.NewGame(GameConfig.CreateDefault(), 12345, _app.NowMs));
            _app.OfflineReport = null;
            CleanHome();
            _app.World.OnFocusChanged();
            yield return new WaitForSecondsRealtime(1.0f);

            // --- the first survey: the world fades in with its name plate
            int rocky = BodyOfType(BodyType.Rocky);
            Check(rocky >= 0, "store: the new game has its rocky home world");
            if (rocky < 0) yield break;
            _app.SelectBody(rocky);
            yield return Frames(2);
            Check(hud.Click("act-survey"), "store: the scout is sent");
            Advance(G.SurveySeconds(rocky) * 1000L + 2000);
            yield return Frames(3);
            WorldView.FeelInSmoke = true;
            Check(hud.Click("act-claim-survey"), "store: the survey is collected");
            yield return StoreRecord(0.6f);
            yield return StoreShot("01_opening_reveal");
            yield return StoreRecord(1.4f);
            _app.ClearSelection();

            // --- the outpost and its first buildings through the rules (TEST GRANT of credits, in memory)
            long now = _app.NowMs;
            G.State.Credits += 10_000L * Units.Credits;
            if (G.ContractReady()) G.ClaimContract(now);
            if (G.FindColonyOnBody(rocky) == null) G.EstablishOutpost(rocky, now);
            if (G.ContractReady()) G.ClaimContract(now);
            var colony = G.FindColonyOnBody(rocky);
            Check(colony != null, "store: an outpost on the new game");
            if (colony == null) yield break;
            if (G.FindFacility(colony, 0) == null) G.Build(colony.Id, 0, FacilityType.Generator, now);
            if (G.FindFacility(colony, 1) == null) G.Build(colony.Id, 1, FacilityType.Extractor, now);
            long built = 0;
            foreach (var f in colony.Facilities) if (f.UpgradeEndMs > built) built = f.UpgradeEndMs;
            if (built > _app.NowMs) Advance(built - _app.NowMs + 1000);
            for (int i = 0; i < 4 && G.ContractReady(); i++) G.ClaimContract(_app.NowMs);
            _app.StructureVersion++;

            // --- hold to launch on the Fleet tab
            _app.SetTab(Tab.Fleet);
            yield return Frames(3);
            var hauler = G.LaunchableHauler();
            Check(hauler != null && hud.HoldButton("hauler-launch-1"), "store: the first hauler is launched by holding its launch control");
            yield return StoreRecord(1.0f);

            // --- the first docking: the pop rises from the station
            CleanHome();
            _app.World.OnFocusChanged();
            yield return new WaitForSecondsRealtime(1.0f);
            if (hauler != null)
            {
                long until = world.FeelMsToNextDock(hauler.Id);
                if (until > 500) Advance(until - 400);
                int docks0 = world.FeelDockCount;
                yield return Frames(3);
                Advance(900);
                yield return Frames(3);
                Check(world.FeelDockCount > docks0, "store: the first docking pops at the station");
                yield return StoreRecord(0.4f);
                yield return StoreShot("02_docking_pops");
                yield return StoreRecord(1.6f);
            }

            // --- Twin Drills: the Extractor bought to its first breakpoint, finished by GameApp's own settlement
            var extractor = G.FindFacility(colony, 1);
            int from = extractor != null ? G.FacilityLevelPaid(colony.Id, 1) : 0;
            int bp = extractor != null ? G.NextFacilityBreakpoint(FacilityType.Extractor, from) : 0;
            if (extractor != null && bp > from)
            {
                var quote = G.QuoteFacilityUpgrade(colony.Id, 1, bp - from);
                G.State.Credits += 2 * quote.Credits * Units.Credits;   // TEST GRANT (in memory)
                G.State.Station.Alloy += 2 * quote.Alloy * Units.Alloy;
                Check(G.UpgradeFacilityTo(colony.Id, 1, bp, _app.NowMs) == Err.Ok, "store: the Extractor is bought to Lv " + bp);
                for (int guard = 0; guard < 12 && extractor.Level < bp - 1 && extractor.UpgradeEndMs > 0; guard++) Advance(extractor.UpgradeEndMs - _app.NowMs + 1000);
                _app.FocusBody(rocky);
                yield return new WaitForSecondsRealtime(1.3f);
                if (extractor.UpgradeEndMs > _app.NowMs)
                {
                    long left = extractor.UpgradeEndMs - _app.NowMs;
                    if (left > 1500) Advance(left - 1200);
                    _app.DebugOffsetMs += extractor.UpgradeEndMs - _app.NowMs + 1500;   // GameApp's settlement announces it
                }
                yield return PollSeconds(() => hud.BreakpointBannerShown, 8f);
                Check(_polled, "store: the breakpoint banner shows");
                yield return StoreRecord(0.3f);
                yield return StoreShot("03_breakpoint_banner");
                yield return StoreRecord(1.7f);
            }
            else Check(false, "store: an Extractor below its first breakpoint on the new game (" + (extractor != null ? "Lv " + extractor.Level : "none") + ")");
            yield return HandsOnBannersGone(10f);
            CleanHome();
            yield return Frames(2);

            // --- the Upgrades view on the Colonies tab
            Check(hud.Click("tab-colonies"), "store: the Colonies tab opens");
            yield return Frames(2);
            bool switched = false;
            if (!hud.UpgradesViewShown)
            {
                switched = hud.Click("colonies-seg-upgrades");
                yield return Frames(2);
            }
            Check(hud.UpgradesViewShown, "store: the Upgrades view is open");
            yield return new WaitForSecondsRealtime(0.6f);
            yield return StoreShot("04_upgrades_view");
            yield return StoreRecord(1.0f);
            if (switched) hud.Click("colonies-seg-list");
            yield return Frames(2);
        }
    }
}
