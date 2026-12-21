using System;
using System.Collections;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.27.0 art, the HUD's shots (SmokeRunner.Art runs them after the other tracks'): the map at
    /// rest, a colony world's drawer, a building site's build menu, the Command tab, Larger text
    /// with high contrast, and the loading screen drawn over the HUD. Each is a 1080x1920 HiShot,
    /// taken after the HUD's own entrance and counter motions have settled, and each leaves the
    /// Map tab with nothing selected, the star system that was in view when they began, the usual
    /// system camera and the settings as they were. A world in another system is shown by
    /// switching to that system first, as the orbital section does.
    /// Checks: the resource bar and every tab carry their icons, no text shows a missing key, the
    /// HUD fits at Larger text with high contrast, and the loading preview is whole and on top.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>Long enough for the HUD's entrance (0.18 s) and counter roll (0.4 s) to finish before a shot.</summary>
        private const float UiSettleSeconds = 0.6f;

        private static readonly string[] UiResIcons = { "res-icon-credits", "res-icon-ore", "res-icon-alloy", "res-icon-data" };
        private static readonly string[] UiTabs = { "map", "colonies", "fleet", "research", "command" };

        /// <summary>The star system in view when the HUD shots began; every shot goes back to it.</summary>
        private int _uiView = -1;

        partial void AddUiShots(List<Func<IEnumerator>> shots)
        {
            shots.Add(UiShotStart);
            shots.Add(UiShotColonySheet);
            shots.Add(UiShotBuildMenu);
            shots.Add(UiShotCommand);
            shots.Add(UiShotLargerTextContrast);
            shots.Add(UiShotPeek);
            shots.Add(UiShotLoading);
        }

        /// <summary>Back to the plain map: no galaxy, no close-up, the system the shots began in, nothing selected.</summary>
        private IEnumerator UiPlainMap()
        {
            if (_uiView < 0) _uiView = _app.ViewSystem;
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0)
            {
                _app.SelectSlot(-1);
                _app.BackToSystem();
            }
            _app.ClearSelection();
            if (_app.ViewSystem != _uiView) _app.SwitchSystem(_uiView);
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            _app.World.OnFocusChanged();   // the usual system camera
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
        }

        // ------------------------------------------------------------------ the shots

        /// <summary>The map at rest; the resource bar and the tab bar carry their icons.</summary>
        private IEnumerator UiShotStart()
        {
            var hud = _app.Hud;
            yield return UiPlainMap();
            var root = _app.Document.rootVisualElement;
            var resbar = root.Q(className: "resbar");
            var missingRes = new List<string>();
            foreach (string name in UiResIcons) if (!hud.Has(name) || resbar == null || resbar.Q(name) == null) missingRes.Add(name);
            Check(missingRes.Count == 0, "every resource in the resource bar has its icon" + (missingRes.Count > 0 ? " (missing " + string.Join(", ", missingRes) + ")" : ""));
            var missingTabs = new List<string>();
            foreach (string id in UiTabs)
            {
                var tab = root.Q("tab-" + id);
                if (tab == null || tab.Q("tab-icon-" + id) == null) missingTabs.Add("tab-icon-" + id);
            }
            Check(missingTabs.Count == 0, "every tab has its icon inside its button" + (missingTabs.Count > 0 ? " (missing " + string.Join(", ", missingTabs) + ")" : ""));
            yield return HiShot("hud_start");
            CheckNoMissingKeys("on the map for the HUD shot");
        }

        /// <summary>A colony world's drawer on the map (the rocky world settled in the opening).</summary>
        private IEnumerator UiShotColonySheet()
        {
            int world = UiColonyWorld();
            Check(world >= 0, "a colony world to show in the drawer (" + world + ")");
            if (world < 0) yield break;
            yield return UiViewSystemOf(world);
            _app.SelectBody(world);
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            Check(_app.SelectedBody == world && _app.Tab == Tab.Map, "the colony world's drawer is open for its HUD shot");
            yield return HiShot("hud_colony_sheet");
            CheckNoMissingKeys("in the colony drawer");
            yield return UiPlainMap();
        }

        /// <summary>An empty building site's build menu, on whichever colony still has one free.</summary>
        private IEnumerator UiShotBuildMenu()
        {
            var hud = _app.Hud;
            int body = -1, slot = -1;
            UiEmptySite(out body, out slot);
            if (body < 0)
            {
                Check(true, "build menu shot skipped: no colony of this run has a free building site");
                yield break;
            }
            yield return UiViewSystemOf(body);
            _app.FocusBody(body);
            _app.SelectSlot(slot);
            yield return new WaitForSecondsRealtime(1.3f);   // the close-up camera, as in the opening's build shots
            bool options = false;
            foreach (FacilityType type in Enum.GetValues(typeof(FacilityType)))
                if (type != FacilityType.None && hud.Has("build-" + type)) options = true;
            Check(_app.SelectedSlot == slot && hud.Has("act-slot-back") && options,
                  "a free site of " + G.BodyName(body) + " shows its build options (site " + (slot + 1) + ")");
            yield return HiShot("hud_build_menu");
            CheckNoMissingKeys("in the build menu");
            yield return UiPlainMap();
        }

        /// <summary>The Command tab at its top.</summary>
        private IEnumerator UiShotCommand()
        {
            var hud = _app.Hud;
            yield return UiPlainMap();
            Check(hud.Click("tab-command"), "the Command tab opens for its HUD shot");
            yield return OnCommandView(CommandView.Station);   // v0.32.0: the Station view, so the shot does not depend on what can be claimed
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            yield return HiShot("hud_command");
            CheckNoMissingKeys("on the Command tab");
            yield return UiPlainMap();
        }

        /// <summary>
        /// A colony drawer at Larger text with high contrast: the layout still fits. Text size, high
        /// contrast and status markers are put back exactly as they were (they are device preferences).
        /// </summary>
        private IEnumerator UiShotLargerTextContrast()
        {
            var hud = _app.Hud;
            TextSize size0 = Settings.TextSize;
            bool contrast0 = Settings.HighContrast, markers0 = Settings.StatusMarkers;
            yield return UiPlainMap();
            int world = UiColonyWorld();
            if (world >= 0)
            {
                yield return UiViewSystemOf(world);
                _app.SelectBody(world);
            }
            Settings.TextSize = TextSize.Larger;
            Settings.HighContrast = true;
            Settings.StatusMarkers = true;
            yield return Frames(4);
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            Check(hud.TextSizeApplied == TextSize.Larger && hud.HighContrastShown, "Larger text and high contrast are applied for the HUD shot");
            Check(hud.LayoutLooksValid() && hud.LayoutFits(), "the HUD fits at Larger text with high contrast, with a drawer open (" + hud.LayoutSummary() + ")");
            yield return HiShot("hud_larger_text_hc");
            CheckNoMissingKeys("at Larger text with high contrast");

            Settings.TextSize = size0;
            Settings.HighContrast = contrast0;
            Settings.StatusMarkers = markers0;
            yield return Frames(4);
            Check(Settings.TextSize == size0 && Settings.HighContrast == contrast0 && Settings.StatusMarkers == markers0
                  && hud.TextSizeApplied == size0 && hud.HighContrastShown == contrast0, "text size, high contrast and status markers are back as they were");
            yield return UiPlainMap();
        }

        /// <summary>The loading screen drawn complete over the HUD at 64%, on the world-building step.</summary>
        private IEnumerator UiShotLoading()
        {
            yield return UiPlainMap();
            string step = Strings.T(Strings.LoadingStepKey("world"));
            var preview = LoadingScreen.OpenPreview(_app.Document, _app.Logo, 0.64f, step);
            yield return Frames(3);
            Check(preview.Visible && preview.OnTop && preview.LayoutLooksValid() && preview.Percent == 64 && preview.StepText == step && preview.CaughtUp,
                  "the loading screen preview is drawn whole and on top (" + preview.Diagnostics() + ")");
            var missing = preview.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys on the loading screen preview" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return HiShot("loading");
            preview.ClosePreview();
            yield return Frames(2);
            Check(preview.Removed && _app.Document.rootVisualElement.Q(LoadingScreen.OverlayName) == null && _app.Hud.ModalPicking == PickingMode.Ignore,
                  "the loading screen preview is gone and the HUD takes taps again");
            yield return UiPlainMap();
        }

        /// <summary>
        /// v0.28.0: a colony world's drawer with the sheet put down to its peek strip, so the scene
        /// fills the screen: the free band grows, and goes back when the sheet returns to Half.
        /// </summary>
        private IEnumerator UiShotPeek()
        {
            var hud = _app.Hud;
            int world = UiColonyWorld();
            if (world < 0) yield break;
            yield return UiViewSystemOf(world);
            _app.SelectBody(world);
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            Vector2 half = hud.FreeBandPixels();
            hud.SetSheetState(Hud.SheetState.Peek);
            yield return new WaitForSecondsRealtime(UiSettleSeconds);
            Vector2 peek = hud.FreeBandPixels();
            Check(!hud.SheetBodyShown && peek.y > half.y + 20f && hud.PeekFits(), "with the drawer at peek the scene gets the screen down to the peek strip (band ends "
                  + Mathf.RoundToInt(half.y) + " -> " + Mathf.RoundToInt(peek.y) + " px)");
            yield return HiShot("hud_peek");
            CheckNoMissingKeys("with the sheet at peek");
            hud.SetSheetState(Hud.SheetState.Half);
            yield return UiPlainMap();
        }

        // ------------------------------------------------------------------ v0.28.0 checks in the main run

        /// <summary>A new game: the peek strip is in place and the sheet is at peek; the Research tab is held back, the four others shown.</summary>
        private void CheckFeelAtStart()
        {
            var hud = _app.Hud;
            Check(hud.Has("peek") && hud.Has("peek-income") && hud.Has("next-host") && hud.Has("sheet-toggle"),
                  "the peek strip has the income readout, the Next strip's host and the sheet toggle");
            Check(hud.Has("income-rate"), "the credits balance has its per-second readout");
            Check(hud.SheetNow == Hud.SheetState.Peek && !hud.SheetBodyShown, "a new game starts with the sheet at peek: the scene fills the screen");
            Check(hud.Has("tab-research") && !hud.Shown("tab-research"), "the Research tab is held back on a fresh game (its button kept, hidden)");
            Check(hud.Shown("tab-map") && hud.Shown("tab-colonies") && hud.Shown("tab-fleet") && hud.Shown("tab-command"), "Map, Colonies, Fleet and Command are always shown");
            Check(hud.PeekFits(), "the peek strip is drawn whole above the tab bar");
        }

        /// <summary>
        /// Supply Line's data reward opens the Research tab while the game runs (v0.28.0 review: the
        /// first survey's data alone buys no project, so the tab waits until a project can start): the
        /// contract is claimed from the HUD, the tab appears and the reveal card shows (allowed in this
        /// run by RevealsInSmoke), then closes with its one button.
        /// </summary>
        private IEnumerator CheckResearchReveal()
        {
            var hud = _app.Hud;
            Check(!hud.Shown("tab-research"), "the Research tab is still held back before Supply Line is claimed ("
                  + Format.Compact(G.State.ResearchData, Units.Data) + " data)");
            // Supply Line (index 3, deliver ore) is the contract to claim: any earlier one still open is
            // claimed first (they reward no data), then play on until it is ready and claim it from the pill.
            for (int i = 0; i < 3 && G.State.ContractIndex < 3 && G.ContractReady(); i++) G.ClaimContract(_app.NowMs);
            for (int i = 0; i < 20 && !G.ContractReady(); i++) Advance(30_000);
            yield return Frames(2);
            hud.RevealsInSmoke = true;
            Check(G.ContractReady() && hud.Click("contract-claim"), "Supply Line is claimed from the HUD");
            for (int i = 0; i < 20 && !hud.Has("reveal-card"); i++) yield return null;
            Check(NextGoals.ResearchShown(G) && hud.Shown("tab-research"), "Supply Line's data (" + Format.Compact(G.State.ResearchData, Units.Data)
                  + ") is enough for a first project and shows the Research tab");
            Check(hud.RevealOpen && hud.Has("reveal-ok") && hud.ModalPicking == PickingMode.Position, "the Research tab opens with its reveal card over the HUD");
            CheckNoMissingKeys("on the reveal card");
            yield return Shot("03b_reveal_research");
            Check(hud.Click("reveal-ok"), "the reveal card closes with its button");
            hud.RevealsInSmoke = false;
            yield return Frames(2);
            Check(!hud.Has("reveal-card") && hud.ModalPicking == PickingMode.Ignore, "nothing covers the HUD after the reveal card");
        }

        /// <summary>
        /// v0.28.0 review: during the commissions the quest pill steps aside and the Next strip's Soon
        /// slot is the only way to claim a commission, so it is pressed here. The current commission is
        /// made ready by playing on (up to an hour of game time, so the later steps see much the same
        /// game; only if that is not enough, a test grant of the one counter it counts), then: the slot
        /// says in words that a tap claims it, the peek
        /// strip and the whole HUD still fit, and a tap on the slot claims it.
        /// </summary>
        private IEnumerator CheckCommissionClaim(string when)
        {
            var hud = _app.Hud;
            if (!G.InCommissions) { Check(false, "a commission to claim " + when); yield break; }
            for (int i = 0; i < 6 && !G.ContractReady(); i++) Advance(10 * 60_000);
            bool granted = false;
            var c = G.CurrentContract();
            if (!G.ContractReady() && c != null)
            {
                // Test grant (in memory): the counter this commission counts, by what is left.
                var p = c.Progress(G);
                long left = System.Math.Max(0, p[1] - p[0]);
                switch (c.TextKey)
                {
                    case "commission.credits": G.State.Stats.CreditsIncome += left * Units.Credits; break;
                    case "commission.ore": G.State.Stats.OreExtracted += left * Units.Ore; break;
                    case "commission.alloy": G.State.Stats.AlloyDelivered += left * Units.Alloy; break;
                    case "commission.data": G.State.Stats.DataProduced += left * Units.Data; break;
                }
                granted = true;
                _app.StructureVersion++;
            }
            yield return Frames(3);
            int index = G.State.ContractIndex;
            var soon = hud.StripGoals != null ? hud.StripGoals.Soon : null;
            string eta = hud.TextIn("next-soon", "next-slot-eta"), words = Strings.F("next.eta.claim", "").Trim();
            Check(G.ContractReady() && soon != null && soon.Kind == NextGoalKind.Commission && soon.Ready && hud.Shown("next-soon") && eta.StartsWith(words),
                  "a ready commission " + when + " is in the Soon slot, which says a tap claims it (\"" + eta + "\"" + (granted ? ", test grant" : "") + ")");
            Check(hud.PeekFits() && hud.LayoutFits(), "the peek strip and the HUD fit with a commission ready to claim " + when + " (" + hud.LayoutSummary() + ")");
            CheckNoMissingKeys("with a commission ready to claim " + when);
            if (when.Contains("Normal")) yield return Shot("34_commission_ready");
            Check(hud.Click("next-soon"), "the Soon slot can be tapped " + when);
            yield return Frames(3);
            Check(G.State.ContractIndex == index + 1, "a tap on the Soon slot claims the commission " + when + " (commission " + index + " -> " + G.State.ContractIndex + ")");
        }

        /// <summary>The Next strip's three slots are in the peek strip, each with a title.</summary>
        private IEnumerator CheckNextStrip(string when)
        {
            var hud = _app.Hud;
            yield return Frames(3);
            var missing = new List<string>();
            foreach (string slot in new[] { "next-now", "next-soon", "next-horizon" })
                if (!hud.Has(slot) || hud.TextIn(slot, "next-slot-title").Trim().Length == 0) missing.Add(slot);
            Check(missing.Count == 0, "the Next strip shows Now, Soon and Horizon with titles " + when
                  + (missing.Count > 0 ? " (missing or empty: " + string.Join(", ", missing) + ")" : ""));
        }

        /// <summary>Once ore sells, the top bar and the peek strip show the income per second, and Now names a goal.</summary>
        private IEnumerator CheckIncomeShown()
        {
            var hud = _app.Hud;
            yield return Frames(3);
            string rate = hud.TextIn("income-rate", null), peek = hud.TextIn("peek-income", null), now = hud.TextIn("next-now", "next-slot-title");
            Check(rate.Trim().Length > 0 && hud.Shown("income-rate"), "the credits balance shows the income per second once ore sells (\"" + rate + "\")");
            // The readouts keep their line while income is 0 (hidden with visibility), so being drawn is what counts.
            Check(peek.Trim().Length > 0 && hud.Shown("peek-income"), "the peek strip shows the income per second (\"" + peek + "\")");
            Check(hud.Has("next-now") && now.Trim().Length > 0, "the Next strip's Now slot names a goal (\"" + now + "\")");
        }

        /// <summary>
        /// The first outpost's close-up: Colony focus and Grow are held back; then the sheet toggle
        /// cycles Half, Full and Peek, the free band grows at peek, and the sheet goes back to Half.
        /// </summary>
        private IEnumerator CheckSheetStates(Colony colony)
        {
            var hud = _app.Hud;
            Check(!hud.Has("focus-mining") && !hud.Has("focus-industry") && !hud.Has("focus-science"), "Colony focus is held back on the first outpost");
            Check(G.State.Stats.AlloyDelivered == 0 && !hud.Has("act-tier"), "Grow to Settlement is held back until alloy has been delivered");

            Check(hud.SheetNow == Hud.SheetState.Half && hud.SheetBodyShown, "the colony close-up opens its sheet at Half");
            Vector2 halfBand = hud.FreeBandPixels();
            float half = hud.SheetHeight;
            Check(hud.Click("sheet-toggle") && hud.SheetNow == Hud.SheetState.Full, "the sheet toggle moves Half to Full");
            yield return Frames(3);
            float full = hud.SheetHeight;
            Check(full >= half - 1f && hud.LayoutFits(), "at Full the sheet is at least as tall as at Half and the HUD fits (" + half.ToString("0") + " -> " + full.ToString("0") + ")");
            Check(hud.Click("sheet-toggle") && hud.SheetNow == Hud.SheetState.Peek, "the sheet toggle moves Full to Peek");
            yield return Frames(3);
            Vector2 peekBand = hud.FreeBandPixels();
            Check(!hud.SheetBodyShown && peekBand.y > halfBand.y + 20f, "at Peek the sheet body is gone and the free band reaches down to the peek strip ("
                  + Mathf.RoundToInt(halfBand.y) + " -> " + Mathf.RoundToInt(peekBand.y) + " px)");
            yield return new WaitForSecondsRealtime(1.0f);   // the camera follows the larger band
            yield return Shot("05a_colony_peek");
            Check(hud.Click("sheet-toggle") && hud.SheetNow == Hud.SheetState.Half, "the sheet toggle moves Peek back to Half");
            yield return Frames(3);
            Check(hud.SheetBodyShown && Mathf.Abs(hud.SheetHeight - half) < 2f, "back at Half the sheet has its Half height again");
            CheckNoMissingKeys("with the sheet toggled through its states");
            yield return new WaitForSecondsRealtime(1.0f);   // the camera settles on the Half band before the sites are tapped
        }

        /// <summary>
        /// The late game's rewards: a milestone reached during play arrives as the full-width banner
        /// (through GameApp's own settlement), a settlement's other lines stay toasts, and Collect all
        /// claims every milestone and event tier on the Command tab in one press.
        /// </summary>
        private IEnumerator RunFeelRewards()
        {
            var hud = _app.Hud;
            _app.SetTab(Tab.Map);
            yield return Frames(2);

            // --- a milestone reached while the game runs: GameApp's settlement shows the banner
            MilestoneDef pick = null;
            foreach (var def in Milestones.All)
                if (pick == null && !G.IsMilestoneUnlocked(def.Id) && def.Kind == MilestoneKind.OreMined) pick = def;
            if (pick != null)
            {
                // Test grant (in memory): the ore mined in total reaches the milestone's target.
                G.State.Stats.OreExtracted = System.Math.Max(G.State.Stats.OreExtracted, pick.Target * Units.Ore);
                // v0.29.1: banners queue one at a time, so a breakpoint banner from a job finishing
                // just now (3 s) may show first; the wait allows for it.
                for (float until = Time.realtimeSinceStartup + 6f; !hud.BannerShown && Time.realtimeSinceStartup < until; ) yield return null;
                yield return Frames(2);
                string line = Strings.F("job.milestone_reached", Strings.MilestoneName(pick.Id));
                Check(G.IsMilestoneUnlocked(pick.Id) && hud.BannerShown && hud.Has("milestone-banner"), "a milestone reached in play (" + Strings.MilestoneName(pick.Id) + ") shows the full-width banner");
                Check(!hud.ToastShows(line), "the milestone is not also a toast line");
                Check(hud.LayoutFits(), "the HUD fits with the banner up (" + hud.LayoutSummary() + ")");
                CheckNoMissingKeys("with the milestone banner");
                yield return Shot("33_milestone_banner");
            }
            else Check(true, "milestone banner from play skipped: every ore milestone of this run is already reached");

            // --- the routing, on a report built here: milestone lines to the banner, the rest to toasts
            var first = Milestones.All[0];
            var report = new SettleReport();
            string job = Strings.F("job.research_complete", Strings.ResearchName(GameConfig.ResearchJumpDrive));
            string milestoneLine = Strings.F("job.milestone_reached", Strings.MilestoneName(first.Id));
            report.Completed.Add(job);
            report.Completed.Add(milestoneLine);
            report.Milestones.Add(first.Id);
            _app.Announce(report);
            yield return Frames(3);
            Check(hud.BannerShown && hud.ToastShows(job) && !hud.ToastShows(milestoneLine), "a settlement's milestone goes to the banner and its other lines to toasts");
            for (float until = Time.realtimeSinceStartup + 6f; hud.BannerShown && Time.realtimeSinceStartup < until; ) yield return null;
            Check(!hud.BannerShown, "the banner goes by itself after a few seconds");

            // --- Collect all: at least two rewards waiting (test grant: this week's event to its top tier)
            var e = G.CurrentEvent();
            if (e != null)
            {
                long top = Game.EventGoal(e, WeeklyEvents.Tiers), progress = G.EventProgress(e);
                if (progress < top) GrantEventScore(e.Kind, top - progress);
                Advance(1000);
            }
            _app.SetTab(Tab.Command);
            yield return Frames(3);
            int waiting = hud.CommandWaiting;
            // v0.32.0: with rewards waiting the Command tab opens on its Goals view, where Collect all is.
            Check(waiting >= 2 && hud.CommandViewShown == CommandView.Goals, "with " + waiting + " rewards waiting the Command tab opens on its Goals view (" + hud.CommandViewShown + ")");
            yield return OnCommandView(CommandView.Goals);
            Check(waiting >= 2 && hud.Shown("collect-all"), "Collect all is at the top of the Command tab's Goals view with " + waiting + " rewards waiting");
            yield return Shot("33b_collect_all");
            G.Settle(_app.NowMs, true);
            long credits0 = G.State.Credits, rewardCredits = 0;
            foreach (var def in Milestones.All) if (G.MilestoneClaimable(def.Id)) rewardCredits += def.RewardCredits;
            Check(hud.Click("collect-all"), "Collect all can be pressed");
            int left = G.CountClaimableMilestones();
            foreach (var ev in new[] { G.CurrentEvent(), G.LastEvent() })
                if (ev != null)
                    for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++) if (Game.EventTierClaimable(ev, tier)) left++;
            Check(left == 0, "Collect all claimed every milestone and event tier (" + left + " left)");
            Check(G.State.Credits >= credits0 + rewardCredits * Units.Credits, "the milestone rewards arrived (" + Format.Compact(rewardCredits, 1) + " credits or more)");
            yield return Frames(3);
            string summary = Strings.F("hud.collect.summary", hud.LastCollected, "").TrimEnd();
            Check(hud.LastCollected >= waiting && hud.ToastShows(summary), "one line says what was collected (\"" + summary + " ...\", " + hud.LastCollected + " claimed)");
            Check(hud.CommandWaiting == 0 && !hud.Shown("collect-all"), "Collect all goes once nothing is waiting");
            CheckNoMissingKeys("after Collect all");
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        /// <summary>Shows the star system a world belongs to (built and framed) before it is selected or focused.</summary>
        private IEnumerator UiViewSystemOf(int bodyId)
        {
            int system = WorldGenerator.SystemOf(bodyId);
            if (_app.ViewSystem == system) yield break;
            _app.SwitchSystem(system);
            _app.SetTab(Tab.Map);
            yield return new WaitForSecondsRealtime(1.0f);
        }

        // ------------------------------------------------------------------ finding things to show

        /// <summary>The rocky world's colony (the first one of the run), else any colony in the system in view, else any colony; -1 if none.</summary>
        private int UiColonyWorld()
        {
            int rocky = BodyOfType(BodyType.Rocky);
            if (rocky >= 0 && G.FindColonyOnBody(rocky) != null) return rocky;
            int any = -1;
            foreach (var c in G.State.Colonies)
            {
                if (WorldGenerator.SystemOf(c.BodyId) == _app.ViewSystem) return c.BodyId;
                if (any < 0) any = c.BodyId;
            }
            return any;
        }

        /// <summary>
        /// An unlocked, empty building site, preferring the system in view and surface colonies:
        /// surface here, orbital here, surface elsewhere, orbital elsewhere.
        /// </summary>
        private void UiEmptySite(out int body, out int slot)
        {
            body = -1;
            slot = -1;
            for (int pass = 0; pass < 4 && body < 0; pass++)
                foreach (var c in G.State.Colonies)
                {
                    bool here = WorldGenerator.SystemOf(c.BodyId) == _app.ViewSystem;
                    if (here != (pass < 2) || G.IsOrbitalColony(c) != (pass % 2 == 1)) continue;
                    int open = G.UnlockedSlots(c);
                    for (int s = 0; s < open; s++)
                        if (G.FindFacility(c, s) == null)
                        {
                            body = c.BodyId;
                            slot = s;
                            return;
                        }
                }
        }
    }
}
