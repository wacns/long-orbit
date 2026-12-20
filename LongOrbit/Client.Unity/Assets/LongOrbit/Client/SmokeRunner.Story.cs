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
    ///   2. the Handbook and its expedition log.
    /// RunStoryOpening, after the closing checks:
    ///   3. Start over: the introduction opens by itself, card by card, with its camera shots, and
    ///      fits at Larger text with high contrast; Begin hands over to the guide;
    ///   4. the introduction comes before a welcome-back summary, and Skip clears it;
    ///   5. the first survey brings the data briefing note;
    ///   6. ships cannot be bought before the first outpost, even with the money for them;
    ///   7. the first welcome-back summary carries the away line, once;
    ///   8. Settings replays the introduction without changing the save.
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

            // --- 2. the Handbook and its expedition log
            _app.SetTab(Tab.Command);
            yield return Frames(2);
            Check(hud.Click("help-open"), "the Handbook opens from the Command tab");
            yield return Frames(3);
            int logged = 0;
            for (int id = Story.FirstCard; id <= Story.LastCard; id++) if (G.IsStoryShown(id)) logged++;
            Check(hud.HandbookOpen && hud.Has("handbook"), "the Handbook is showing");
            Check(hud.HandbookLogEntries() == logged, "the expedition log lists every recorded beat (" + hud.HandbookLogEntries() + " of " + logged + ")");
            CheckNoMissingKeys("in the Handbook");
            yield return Shot("31c_handbook");
            Check(hud.Click("help-close"), "Close leaves the Handbook");
            yield return Frames(2);
            Check(!hud.OverlayOpen && hud.ModalPicking == PickingMode.Ignore, "the overlay slot lets taps through again after the Handbook");
            yield return StoryOff();
        }

        /// <summary>Sections 3 to 8, after the run's closing checks: Start over replaces the late game.</summary>
        private IEnumerator RunStoryOpening()
        {
            var hud = _app.Hud;
            yield return StoryOn();

            // --- 3. Start over: the introduction opens by itself (the full run never saves)
            _app.StartNewGame();
            yield return Frames(3);
            Check(hud.IntroOpen && hud.IntroPage == 0 && hud.Has("intro-next") && hud.Has("intro-skip"), "a new game opens the introduction at its first card");
            Check(hud.ModalPicking == PickingMode.Position, "the introduction catches taps, so the camera cannot be dragged");
            Check(!hud.GuideShown(), "the guide waits while the introduction is open");
            Check(hud.OverlayText().Contains(G.SystemName(0)), "the first card names the home star (" + G.SystemName(0) + ")");
            CheckNoMissingKeys("on the first introduction card");
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("31_intro_card_1");

            Check(hud.Click("intro-next"), "Next moves to the station card");
            yield return new WaitForSecondsRealtime(1.0f);
            // Where the rendered camera is, not what the rig was asked for: the shot sits 5.5 to 6.5 units from the station.
            Vector3 station = _app.World.StationWorld();
            float off = Vector3.Distance(_app.Cam.transform.position, new Vector3(station.x, 0f, station.z));
            Check(hud.IntroPage == 1 && off > 4.5f && off < 8f, "the second card frames the station (camera " + off.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " units from it)");
            yield return Shot("31e_intro_card_2");

            Check(hud.Click("intro-next"), "Next moves to the last card");
            yield return new WaitForSecondsRealtime(2.8f);
            int world = Story.IntroWorld(G);
            // Only the pull-back can have set this before Begin: the station shot is 5.5 to 6.5 units out.
            Check(Mathf.Abs(_app.Rig.Distance - 37f) < 0.01f, "the last card pulls back to the system view (" + _app.Rig.Distance.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")");
            Check(hud.IntroPage == 2 && hud.Has("intro-begin") && !hud.Has("intro-skip"), "the last card offers Begin and no Skip");
            Check(world >= 0 && hud.OverlayText().Contains(G.BodyName(world)), "the last card names the first world to survey");
            CheckNoMissingKeys("on the last introduction card");
            yield return Shot("31a_intro_card_3");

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
            Check(Mathf.Abs(_app.Rig.Distance - 37f) < 0.01f, "after Begin the camera returns to the system view");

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

            // --- 8. Settings replays the introduction and changes nothing saved
            _app.SetTab(Tab.Command);
            yield return Frames(2);
            hud.ScrollTo("settings-card");
            int tips = G.State.TipsSeen;
            string story = string.Join(",", G.State.StoryShown);
            Check(hud.Click("intro-replay"), "Replay the introduction is on the Settings card");
            yield return Frames(3);
            Check(hud.IntroOpen && _app.Tab == Tab.Map && _app.ViewSystem == 0, "the replay opens on the home system's map");
            Check(hud.OverlayText().Contains(Strings.T("intro.replay.note")), "the replay is marked as the expedition record");
            Check(hud.Click("intro-skip"), "Skip closes the replay");
            yield return Frames(2);
            Check(!hud.OverlayOpen && G.State.TipsSeen == tips && string.Join(",", G.State.StoryShown) == story, "the replay changed nothing in the save");
            yield return StoryOff();
        }
    }
}
