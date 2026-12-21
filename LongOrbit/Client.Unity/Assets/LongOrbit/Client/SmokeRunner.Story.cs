using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.26.0: the story section of the full run, played last so every pinned check before it sees
    /// the screens it always did. Story cards, notes and the introduction never appear by themselves
    /// in a scripted run (Hud.StoryAuto is false); each part switches them on, plays them, and
    /// switches them off again. It comes in two parts around the run's closing checks, so those
    /// still look at the fixed-seed late game, not at the new game Start over makes.
    /// RunStoryCards, on the late game:
    ///   1. the late game's story cards, one at a time (their waiting times zeroed by a test hook);
    ///   2. the Handbook and its expedition log;
    ///   then RunFeel (v0.28.0 "Feel it"): text marks off by default with the status icons still on
    ///   the labels, a docking that pops in fx-layer and chimes, the chime's ladder and calm mode,
    ///   the Fleet tab's camera, and the close-up after a skip of time.
    /// RunStoryOpening, after the closing checks:
    ///   3. Start over: the introduction opens by itself (one card since v0.28.0, three before) over
    ///      the star shot, fits at Larger text with high contrast; Begin pulls back to the system
    ///      view and hands over to the guide;
    ///   4. the introduction comes before a welcome-back summary, and Skip clears it;
    ///   5. the first survey brings the data briefing note;
    ///   6. ships cannot be bought before the first outpost, even with the money for them;
    ///   7. the first welcome-back summary carries the away line, once;
    ///   8. Settings replays the introduction (the same card, Close instead of Begin) without
    ///      changing the save;
    ///   9. (v0.28.0) a survey that comes in while the game runs: the world fades in, its name
    ///      plate stands over it in fx-layer, and the reveal sound plays.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        private void CheckNoMissingKeys(string where)
        {
            var missing = _app.Hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys " + where + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
        }

        /// <summary>Switches the story on for a part of this section, on the plain map.</summary>
        private IEnumerator StoryOn()
        {
            TakeSettings();
            Settings.Guidance = true;
            Hud.StoryAuto = true;
            Hud.StoryNoWait = true;
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            yield return Frames(2);
        }

        /// <summary>Hand back: nothing appears by itself again, settings as they were, the plain map.</summary>
        private IEnumerator StoryOff()
        {
            Hud.StoryAuto = false;
            Hud.StoryNoWait = false;
            RestoreSettings();
            Settings.Guidance = true;
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.StructureVersion++;
            yield return new WaitForSecondsRealtime(0.6f);
        }

        /// <summary>Sections 1 and 2, on the late game, before the run's closing checks.</summary>
        private IEnumerator RunStoryCards()
        {
            var hud = _app.Hud;
            yield return StoryOn();

            // --- 1. story cards on the late game: each due beat once, lowest first
            var shown = new List<int>();
            for (int guard = 0; guard < 12; guard++)
            {
                for (float until = Time.realtimeSinceStartup + 1.5f; !hud.Has("story-ok") && Time.realtimeSinceStartup < until; ) yield return null;
                if (!hud.Has("story-ok")) break;
                int id = hud.StoryCardShown;
                Check(id >= Story.FirstCard && !shown.Contains(id), "story card " + id + " (" + Strings.T(Story.BeatKey(id) + ".title") + ") is shown once");
                Check(hud.ModalPicking == PickingMode.Position && !hud.GuideShown(), "story card " + id + " covers the HUD and the guide steps aside");
                CheckNoMissingKeys("on story card " + id);
                if (shown.Count == 0 || id == Story.Jump) yield return Shot("31d_story_" + id);
                shown.Add(id);
                Check(hud.Click("story-ok"), "Continue closes story card " + id);
                Check(G.IsStoryShown(id), "story card " + id + " is recorded");
                yield return Frames(2);
            }
            foreach (int beat in new[] { Story.Outpost, Story.Supply, Story.Jump, Story.Charter, Story.Gate })
                Check(shown.Contains(beat), "the late game showed story card " + beat + " (" + string.Join(", ", shown) + ")");
            Check(Story.NextBeat(G) < 0, "no story card is left pending");
            Check(!hud.OverlayOpen && hud.ModalPicking == PickingMode.Ignore, "nothing covers the HUD after the last story card");

            // --- 2. the Handbook and its expedition log (v0.32.0: opened from the Settings overlay, no longer from the Command tab)
            _app.SetTab(Tab.Command);
            yield return OpenSettings();
            Check(hud.Click("help-open"), "the Handbook opens from the Settings overlay");
            yield return Frames(3);
            int logged = 0;
            for (int id = Story.FirstCard; id <= Story.LastCard; id++) if (G.IsStoryShown(id)) logged++;
            Check(hud.HandbookOpen && hud.Has("handbook"), "the Handbook is showing");
            Check(hud.HandbookLogEntries() == logged, "the expedition log lists every recorded beat (" + hud.HandbookLogEntries() + " of " + logged + ")");
            CheckNoMissingKeys("in the Handbook");
            yield return Shot("31c_handbook");
            Check(hud.Click("help-close"), "Close leaves the Handbook");
            yield return Frames(2);
            Check(!hud.HandbookOpen && hud.SettingsOpen, "closing the Handbook goes back to the Settings overlay it was opened from");
            hud.CloseSettings();
            yield return Frames(2);
            Check(!hud.OverlayOpen && hud.ModalPicking == PickingMode.Ignore, "the overlay slot lets taps through again after the Handbook and Settings close");
            yield return StoryOff();

            yield return RunFeel();
        }

        /// <summary>Sections 3 to 8, after the run's closing checks: Start over replaces the late game.</summary>
        private IEnumerator RunStoryOpening()
        {
            var hud = _app.Hud;
            yield return StoryOn();

            // --- 3. Start over: the introduction opens by itself (the full run never saves).
            // v0.28.0: one card instead of three. It used to be checked page by page ("intro-next",
            // IntroPage 1 and 2, the station shot and the pull-back on the last card, screenshots
            // 31e_intro_card_2 and 31a_intro_card_3); now the one card carries the arrival and the
            // charter over the star shot, and the pull-back follows Begin.
            _app.StartNewGame();
            yield return Frames(3);
            Check(hud.IntroOpen && hud.IntroPage == 0 && hud.Has("intro-begin") && hud.Has("intro-skip") && !hud.Has("intro-next"),
                  "a new game opens the introduction: one card with Begin and Skip, no Next");
            Check(hud.ModalPicking == PickingMode.Position, "the introduction catches taps, so the camera cannot be dragged");
            Check(!hud.GuideShown(), "the guide waits while the introduction is open");
            int world = Story.IntroWorld(G);
            Check(hud.OverlayText().Contains(G.SystemName(0)), "the card names the home star (" + G.SystemName(0) + ")");
            Check(world >= 0 && hud.OverlayText().Contains(G.BodyName(world)), "the card names the first world to survey");
            CheckNoMissingKeys("on the introduction card");
            yield return new WaitForSecondsRealtime(1.2f);
            // Where the rendered camera is: the arrival shot looks in on the star from 48 to 60 units out.
            float eye = _app.Cam.transform.position.magnitude;
            Check(eye > 40f && eye < 68f, "the card sits over the arrival shot of the home star (camera " + eye.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " units out)");
            yield return Shot("31_intro_card_1");

            Settings.TextSize = TextSize.Larger;
            Settings.HighContrast = true;
            yield return Frames(4);
            Check(hud.IntroFits(), "the introduction card fits at Larger text with high contrast");
            yield return Shot("31f_intro_larger");
            RestoreSettings();
            Settings.Guidance = true;
            yield return Frames(4);

            Check(hud.Click("intro-begin"), "Begin closes the introduction");
            yield return Frames(3);
            int rocky = BodyOfType(BodyType.Rocky);
            var guide = hud.GuideNow;
            Check(!hud.OverlayOpen && hud.ModalPicking == PickingMode.Ignore, "nothing covers the HUD after Begin");
            Check(G.IsStoryShown(Story.Arrival), "Begin records the introduction as seen");
            Check(((guide.Kind == GuideKind.Body && guide.Id == rocky) || (guide.Kind == GuideKind.Button && guide.Button == "act-survey"))
                  && guide.Hint != null && guide.Hint.IndexOf("scout", System.StringComparison.OrdinalIgnoreCase) >= 0,
                  "after Begin the guide sends the scout to the rocky world (" + guide + ")");
            // Begin pulls back from the star shot (no cut), with the HUD already in place.
            if (!Settings.ReducedMotion)
                Check(_app.Rig.Distance > 38f, "Begin starts a pull back from the star shot rather than a cut (" + _app.Rig.Distance.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");
            yield return new WaitForSecondsRealtime(2.8f);
            Check(Mathf.Abs(_app.Rig.Distance - 37f) < 0.01f, "after Begin the camera returns to the system view (" + _app.Rig.Distance.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");

            // --- 4. the introduction comes before a welcome-back summary; Skip clears both
            _app.StartNewGame();
            _app.OfflineReport = new SettleReport { ElapsedMs = 120_000 };
            _app.StructureVersion++;
            yield return Frames(3);
            Check(hud.IntroOpen && !hud.Has("offline-ok"), "the introduction is shown before a welcome-back summary");
            Check(hud.Click("intro-skip"), "Skip closes the introduction from its first card");
            yield return Frames(2);
            Check(_app.OfflineReport == null && G.IsStoryShown(Story.Arrival) && !hud.OverlayOpen,
                  "Skip records the introduction and drops the empty welcome-back summary");

            // --- 5. the first survey brings the data briefing note
            rocky = BodyOfType(BodyType.Rocky);
            _app.SelectBody(rocky);
            yield return Frames(2);
            Check(hud.TipShown == 0, "no briefing note before the first survey");
            Check(hud.Click("act-survey"), "the scout is sent from the world drawer");
            Advance(G.SurveySeconds(rocky) * 1000L + 2000);
            yield return Frames(3);
            Check(hud.Click("act-claim-survey"), "the survey is collected");
            yield return Frames(3);
            Check(hud.TipShown == Story.TipData && hud.Has("tip-ok"), "the data briefing note is in the world drawer after the first survey");
            Check(hud.LayoutFits(), "the HUD fits with a briefing note (" + hud.LayoutSummary() + ")");
            CheckNoMissingKeys("with a briefing note");
            yield return Shot("31b_briefing");
            Check(hud.Click("tip-ok"), "Got it closes the note");
            Check((G.State.TipsSeen & (1 << Story.TipData)) != 0, "Got it records the note as read");
            yield return Frames(2);
            Check(!hud.Has("tip-ok"), "the note does not come back");

            // --- 6. no ships for sale before the first outpost, even with the money for both (in memory only)
            G.State.Credits += 10_000L * Units.Credits;
            G.State.Station.Alloy += 200 * Units.Alloy;
            _app.StructureVersion++;
            _app.SetTab(Tab.Fleet);
            yield return Frames(3);
            bool offered = hud.Has("hauler-buy") && hud.Has("scout-buy");
            Check(offered && !hud.Click("hauler-buy") && !hud.Click("scout-buy"), "ships cannot be bought before the first outpost");
            Check(hud.ShowsText(Strings.T("hud.fleet.too_early")), "the Fleet tab says why");

            // --- 7. the first welcome-back summary carries the away line, and only the first
            _app.SetTab(Tab.Map);
            _app.OfflineReport = new SettleReport { ElapsedMs = 120_000 };
            _app.StructureVersion++;
            yield return Frames(3);
            Check(hud.Has("offline-ok") && hud.OverlayText().Contains(Strings.T("story.away")), "the first welcome-back summary carries the away line");
            CheckNoMissingKeys("on the welcome-back summary");
            Check(hud.Click("offline-ok"), "Continue closes the welcome-back summary");
            yield return Frames(2);
            Check(G.IsStoryShown(Story.Away), "Continue records the away line");
            _app.OfflineReport = new SettleReport { ElapsedMs = 120_000 };
            _app.StructureVersion++;
            yield return Frames(3);
            Check(hud.Has("offline-ok") && !hud.OverlayText().Contains(Strings.T("story.away")), "the next welcome-back summary has no away line");
            Check(hud.Click("offline-ok"), "Continue closes the second welcome-back summary");
            yield return Frames(2);

            // --- 8. Settings replays the introduction and changes nothing saved (v0.32.0: from the Settings overlay)
            _app.SetTab(Tab.Command);
            yield return OpenSettings();
            hud.ScrollTo("intro-replay");
            int tips = G.State.TipsSeen;
            string story = string.Join(",", G.State.StoryShown);
            Check(hud.Click("intro-replay"), "Replay the introduction is on the Settings card in the Settings overlay");
            yield return Frames(3);
            Check(hud.IntroOpen && _app.Tab == Tab.Map && _app.ViewSystem == 0, "the replay opens on the home system's map");
            Check(hud.OverlayText().Contains(Strings.T("intro.replay.note")), "the replay is marked as the expedition record");
            Check(hud.Has("intro-close") && !hud.Has("intro-begin"), "the replay is the same one card, with Close instead of Begin");
            Check(hud.Click("intro-skip"), "Skip closes the replay");
            yield return Frames(2);
            Check(!hud.IntroOpen, "the replay is closed");
            hud.CloseSettings();   // the overlay the replay was started from, if it is still open under it
            yield return Frames(2);
            Check(!hud.OverlayOpen && G.State.TipsSeen == tips && string.Join(",", G.State.StoryShown) == story, "the replay changed nothing in the save");

            // --- 9. a survey that comes in while the game runs: the reveal ceremony
            yield return RunFeelSurveyReveal();
            yield return StoryOff();
        }

        // ------------------------------------------------------------------ v0.28.0 "Feel it"

        private static string FeelInv(float v, string format) { return v.ToString(format, System.Globalization.CultureInfo.InvariantCulture); }

        /// <summary>
        /// The feedback of v0.28.0 on the late game, after the story cards: text marks, a docking with
        /// its pop and chime, the chime's ladder and calm mode, the Fleet tab's camera, and the
        /// close-up after a skip of time. Game time moves on (dockings, a skip) but no command is
        /// issued; the view, the tab and every setting touched are put back, also if the run stops.
        /// </summary>
        private IEnumerator RunFeel()
        {
            var hud = _app.Hud;
            var world = _app.World;
            int system0 = _app.ViewSystem;
            bool calm0 = Settings.CalmMode;
            TakeSettings();
            try
            {
                Settings.ReducedMotion = false;   // the pops rise and the shell fades: what is checked here
                Settings.CalmMode = false;
                if (_app.GalaxyOpen) _app.CloseGalaxy();
                if (_app.FocusedBody >= 0) _app.BackToSystem();
                if (_app.ViewSystem != 0) _app.SwitchSystem(0);
                _app.SetTab(Tab.Map);
                _app.ClearSelection();
                _app.World.OnFocusChanged();
                yield return new WaitForSecondsRealtime(0.8f);

                // --- text marks are an opt-in setting; the icons carry the status without them
                Check(!Settings.DefaultStatusMarkers, "text marks are off by default since v0.28.0 (an accessibility setting)");
                Settings.StatusMarkers = false;
                yield return Frames(3);
                Vector2Int icons = hud.StatusIconLabels();
                Check(icons.x > 0 && icons.y == icons.x && hud.MarkedLabelCount() == 0,
                      "with text marks off, every world label that needs you or shows good news carries its icon (" + icons.y + " of " + icons.x + ") and no mark");
                int rated = FeelRatedBody();
                if (rated >= 0)
                {
                    _app.SelectBody(rated);
                    yield return Frames(2);
                    Check(hud.Has("rated-high") || hud.Has("rated-low"), "a rich or poor value carries an up or down arrow, not colour alone (" + G.BodyName(rated) + ")");
                    _app.ClearSelection();
                    yield return Frames(2);
                }
                else Check(false, "a surveyed world with a rich or poor value exists in the home system for the arrow check");

                // --- a docking: the pop rises from the station in fx-layer, and the chime plays
                Ship hauler = null;
                RoutePlan plan = null;
                foreach (var route in G.State.Routes)
                {
                    if (route.ToLoc != 0) continue;
                    var from = G.FindColony(route.FromLoc);
                    var rp = G.Plan != null ? G.Plan.FindRouteByShip(route.ShipId) : null;
                    if (from == null || WorldGenerator.SystemOf(from.BodyId) != 0 || rp == null || rp.LastMoved <= 0) continue;
                    hauler = G.FindShip(route.ShipId);
                    plan = rp;
                    if (rp.Sold) break;   // a selling route if there is one: its pop is in credits
                }
                Check(hauler != null, "a hauler delivers to the station from a world of the home system");
                if (hauler != null)
                {
                    WorldView.FeelInSmoke = true;
                    long until = world.FeelMsToNextDock(hauler.Id);
                    // To just before the docking (a skip: re-read, nothing announced), then over it in one short step.
                    if (until > 500) Advance(until - 400);
                    int docks0 = world.FeelDockCount, chimes0 = AudioDirector.RequestCount(Sfx.Dock), haptics0 = Haptics.Requests;
                    yield return Frames(3);
                    Advance(900);
                    yield return Frames(3);
                    Check(world.FeelDockCount > docks0, "a hauler docking at the station is noticed (" + (world.FeelDockCount - docks0) + ")");
                    Check(AudioDirector.RequestCount(Sfx.Dock) > chimes0, "the docking plays the dock chime");
                    // v0.30.0 review: and asks for a light vibration (counted; nothing vibrates in a scripted run).
                    Check(Haptics.Requests > haptics0, "the docking pop asks for a light vibration (" + (Haptics.Requests - haptics0) + ")");
                    var layer = hud.FeelLayer;
                    Check(layer != null && layer.parent != null && layer.pickingMode == PickingMode.Ignore && layer.name == "fx-layer",
                          "the effects layer is in the HUD and never catches a tap");
                    Check(hud.FeelPopCount > 0 && layer != null && layer.Q("feel-pop") != null && hud.FeelNewestPopText.StartsWith("+"),
                          "a pop rises from the station in fx-layer (\"" + hud.FeelNewestPopText + "\")");
                    // A pop is one round trip of the route: over a minute the pops add up to the minute's sales.
                    WorldView.FeelDock trip;
                    if (plan.Sold && plan.Reserve == 0 && WorldView.FeelTripValue(plan, 0, out trip))
                    {
                        long perMinute = plan.LastMoved * plan.Price * (60000 / Units.TickMs);
                        long popsPerMinute = trip.Amount * 60 / System.Math.Max(1, plan.RoundTripSeconds);
                        Check(System.Math.Abs(popsPerMinute - perMinute) <= plan.LastMoved * plan.Price,
                              "a pop is one trip of the route's sales: " + Format.Amount(trip.Amount, Res.Credits) + " a trip, " + Format.Amount(popsPerMinute, Res.Credits)
                              + " a minute against " + Format.Amount(perMinute, Res.Credits) + " a minute sold");
                    }
                    CheckNoMissingKeys("with a docking pop");
                    yield return Shot("33_dock_pop");
                    WorldView.FeelInSmoke = false;
                }

                // --- the chime climbs for dockings close together; calm mode keeps it flat
                yield return new WaitForSecondsRealtime(0.25f);
                AudioDirector.Dock();
                int step1 = AudioDirector.LastDockStep;
                yield return new WaitForSecondsRealtime(0.25f);
                AudioDirector.Dock();
                int step2 = AudioDirector.LastDockStep;
                // v0.28.0 review: the ladder now wraps to the bottom after its top step (and an earlier
                // docking within AudioDirector.DockLadderSeconds may already have climbed it).
                Check(step1 >= 0 && step2 == (step1 + 1) % SoundBank.DockSteps, "dockings close together climb the chime's ladder, starting again after the top (step " + step1 + " then " + step2 + ")");
                // v0.32.0: Calm mode is pressed in the Settings overlay.
                yield return OpenSettings();
                hud.ScrollTo("set-calm");
                Check(hud.Has("set-calm"), "the Settings card in the Settings overlay has the Calm mode button");
                Check(hud.Click("set-calm") && Settings.CalmMode, "Calm mode button turns calm mode on");
                yield return new WaitForSecondsRealtime(0.25f);
                AudioDirector.Dock();
                int calm1 = AudioDirector.LastDockStep;
                yield return new WaitForSecondsRealtime(0.25f);
                AudioDirector.Dock();
                int calm2 = AudioDirector.LastDockStep;
                Check(calm1 == 0 && calm2 == 0, "in calm mode the chime stays at its base pitch (step " + calm1 + " then " + calm2 + ")");
                Check(hud.Click("set-calm") && !Settings.CalmMode, "a second press turns calm mode off");
                CheckNoMissingKeys("on the Settings card with the calm mode button");
                hud.CloseSettings();
                _app.SetTab(Tab.Map);
                yield return Frames(2);

                // --- the Fleet tab frames the station and the routes in the band the sheet leaves free
                _app.World.OnFocusChanged();
                yield return new WaitForSecondsRealtime(1.0f);
                float distance0 = _app.Rig.Distance;
                Check(hud.Click("tab-fleet"), "Fleet tab opens over the system view");
                yield return new WaitForSecondsRealtime(1.6f);
                Vector2 band = hud.FreeBandPixels();
                float star = world.FeelStarScreenShare();
                Check(world.FeelFleetFramed, "the Fleet tab frames the fleet");
                Check(star < 0.2f, "the star stays small behind the Fleet sheet (" + FeelInv(star * 100f, "0") + "% of the screen height)");
                int inside = 0, ends = 0;
                string outside = "";
                if (FeelInBand(world.StationWorld(), band)) inside++; else outside += " station";
                ends++;
                foreach (var route in G.State.Routes)
                    foreach (int loc in new[] { route.FromLoc, route.ToLoc })
                    {
                        var c = loc != 0 ? G.FindColony(loc) : null;
                        if (c == null || WorldGenerator.SystemOf(c.BodyId) != 0) continue;
                        ends++;
                        if (FeelInBand(world.BodyPosition(c.BodyId), band)) inside++; else outside += " " + G.BodyName(c.BodyId);
                    }
                Check(inside == ends, "the station and every route end in this system are inside the band the Fleet sheet leaves free (" + inside + " of " + ends
                      + (outside.Length > 0 ? ", outside:" + outside : "") + ", band " + FeelInv(band.x, "0") + "-" + FeelInv(band.y, "0") + " px)");
                yield return Shot("33a_fleet_camera");
                Check(hud.Click("tab-map"), "Map tab opens again");
                yield return Frames(2);
                Check(!world.FeelFleetFramed && Mathf.Abs(_app.Rig.Distance - distance0) < 0.01f,
                      "leaving the Fleet tab puts the system framing back (distance " + FeelInv(_app.Rig.Distance, "0.0") + ", was " + FeelInv(distance0, "0.0") + ")");

                // --- a world's close-up with the Fleet tab over it, after a skip of time (v0.27's 09_fleet_running)
                int colonyBody = -1;
                foreach (var c in G.State.Colonies)
                    if (colonyBody < 0 && WorldGenerator.SystemOf(c.BodyId) == 0 && !Game.IsOrbital(G.FindBody(c.BodyId))) colonyBody = c.BodyId;
                if (colonyBody >= 0)
                {
                    // FocusBody opens the Map tab; the Fleet tab goes over the close-up while its fit
                    // still follows the band (2 s), as at 08/09 in the main run.
                    _app.FocusBody(colonyBody);
                    yield return new WaitForSecondsRealtime(0.6f);
                    _app.SetTab(Tab.Fleet);
                    yield return new WaitForSecondsRealtime(0.6f);
                    // Half an orbit or so: eased, the view used to swing across the star (v0.27's 09_fleet_running).
                    Advance(150_000);
                    yield return Frames(3);
                    Vector3 colonyAt = _app.Cam.WorldToViewportPoint(world.SitePosition(colonyBody, 0));
                    float share = world.FeelStarScreenShare();
                    Check(colonyAt.z > 0f && colonyAt.x > 0f && colonyAt.x < 1f && colonyAt.y > 0f && colonyAt.y < 1f,
                          "after a skip of time in a close-up the view is still on the colony, not swept off it (colony at "
                          + FeelInv(colonyAt.x, "0.00") + ", " + FeelInv(colonyAt.y, "0.00") + " of the screen; the star spans " + FeelInv(share * 100f, "0") + "% of its height)");
                    yield return Shot("33b_closeup_after_skip");
                    _app.BackToSystem();
                }
            }
            finally
            {
                WorldView.FeelInSmoke = false;
                Settings.CalmMode = calm0;
                RestoreSettings();
            }
            Check(Settings.CalmMode == calm0, "calm mode is back as it was");
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != system0) _app.SwitchSystem(system0);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();
            _app.StructureVersion++;
            yield return new WaitForSecondsRealtime(0.6f);
        }

        /// <summary>A surveyed world of the home system whose ore richness or sunlight is rich or poor, or -1.</summary>
        private int FeelRatedBody()
        {
            foreach (var layout in G.GetSystem(0).Layout.Bodies)
            {
                var b = G.FindBody(layout.Id);
                if (b == null || !b.Surveyed || Game.IsOrbital(b)) continue;
                if (b.OreRichness >= 1200 || b.OreRichness < 800 || b.Solar >= 1200 || b.Solar < 800) return layout.Id;
            }
            return -1;
        }

        /// <summary>True when a world point is drawn in front of the camera inside the free band (pixels from the top).</summary>
        private bool FeelInBand(Vector3 point, Vector2 band)
        {
            Vector3 sp = _app.Cam.WorldToScreenPoint(point);
            float fromTop = Screen.height - sp.y;
            return sp.z > 0f && sp.x >= 0f && sp.x <= Screen.width && fromTop >= band.x - 4f && fromTop <= band.y + 4f;
        }

        /// <summary>
        /// Section 9: a survey collected while the game runs. The world fades in from dark, its name
        /// plate stands over it in fx-layer for a couple of seconds, and the reveal sound plays.
        /// The data briefing note of section 5 has been read, so nothing else opens.
        /// </summary>
        private IEnumerator RunFeelSurveyReveal()
        {
            var hud = _app.Hud;
            var world = _app.World;
            int target = -1;
            foreach (var layout in G.GetSystem(0).Layout.Bodies)
            {
                var b = G.FindBody(layout.Id);
                if (target < 0 && b != null && !b.Surveyed && G.FindMissionForBody(layout.Id) == null) target = layout.Id;
            }
            Check(target >= 0, "an unsurveyed world is left in the home system for the reveal");
            if (target < 0) yield break;
            bool motion0 = Settings.ReducedMotion;
            Settings.ReducedMotion = false;
            try
            {
                _app.SetTab(Tab.Map);
                _app.SelectBody(target);
                yield return Frames(2);
                Check(hud.Click("act-survey"), "the scout is sent to " + G.BodyName(target));
                Advance(G.SurveySeconds(target) * 1000L + 2000);
                yield return Frames(3);
                WorldView.FeelInSmoke = true;
                int reveals0 = world.FeelRevealCount, sounds0 = AudioDirector.RequestCount(Sfx.Reveal);
                Check(hud.Click("act-claim-survey"), "the survey of " + G.BodyName(target) + " is collected");
                yield return Frames(2);
                Check(G.FindBody(target).Surveyed && world.FeelRevealCount == reveals0 + 1 && world.FeelRevealActive(target),
                      "the surveyed world fades in from dark (" + G.BodyName(target) + ")");
                Check(hud.FeelPlateBody == target && hud.FeelLayer != null && hud.FeelLayer.Q("feel-plate") != null,
                      "its name plate stands over it in fx-layer");
                Check(AudioDirector.RequestCount(Sfx.Reveal) > sounds0, "the reveal sound plays");
                CheckNoMissingKeys("with the survey name plate");
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("33c_survey_reveal");
                yield return new WaitForSecondsRealtime(2.2f);
                Check(hud.FeelPlateBody < 0 && !world.FeelRevealActive(target), "the plate and the fade are gone a couple of seconds later");
            }
            finally
            {
                WorldView.FeelInSmoke = false;
                Settings.ReducedMotion = motion0;
            }
            _app.ClearSelection();
            yield return Frames(2);
        }
    }
}
