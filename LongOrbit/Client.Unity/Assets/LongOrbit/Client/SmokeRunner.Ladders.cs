using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.31.0 "Climb past 10", last in the full run (after RunAudioRouting, on its throwaway fresh
    /// game, so no pinned shot or economy check follows), and the refit phase:
    ///
    /// RunLadders, on that game moved into the commissions with every research done and seven hours
    /// of age (TEST STATE, in memory; each state edit is taken over again through GameApp's
    /// SmokeLoadState, so the rules rebuild their plan). Every grant includes alloy.
    ///   0. Era 2: the station finishes level 6; the era banner names the Harbour Era; a tap plays the
    ///      pull-back to the wider home distance (37 x 1.10), and the era is marked.
    ///   1. The ladder bar on an Extractor at Lv 14: 25 pips, 14 built, "next at Lv 15: Core Tap", the
    ///      next tier's gain; the upgrade can be bought. Shot 38a_ladder_card.
    ///   2. Its Lv 15 lands in GameApp's own settlement: the ladder banner (Sfx.Ladder once), no toast
    ///      line for it, the name marked; shot 38b_breakpoint_lv15; a tap opens the facility; the
    ///      Summit milestone banner follows with the reward a command then fixes.
    ///   3. The same name again: one toast line, no banner.
    ///   4. A hauler bought to Lv 12: the Titan Hull banner, and its bar at the top (12 of 12).
    ///   5. Era 3 from the Fleet tab: the era card (shot 38c_era_card); See it switches to the Map tab and
    ///      plays the pull-back; a tap on the skip layer ends it; the wider camera (37 x 1.25), the
    ///      station's tier 4 at 0.42 x 1.20, the era marked and saved (shot 38d_era_pullback); ore
    ///      sells at the doubled price.
    ///   7. Era 4 in Calm mode: a banner, no card, the era marked at once, no swell, the camera's
    ///      distance only at the next view change (shot 38e_era_calm); then with Reduced motion See it
    ///      snaps the camera in the same frame.
    ///   8. Summit's chip reads "30 min of income" and its claim pays exactly the fixed reward.
    ///   9. 3.5 commissions of progress: "+2 more ready" on the Next strip, Collect all claims 3.
    ///  10. Credits for exactly the two cheapest tiers: Climb all reads 2 tiers and buys both.
    ///  11. Every megaproject complete: Expansion 1 at its price and 6 h, started, finished, and ore
    ///      sells 4% higher.
    ///  12. No missing string keys after steps 1, 2, 5, 7, 8, 9, 10 and 11.
    /// The checks of the world's era look (the camera, the pull-back, the skip layer, the station's
    /// tier and scale, the era card) run only while WorldView.EraLookSupported; without it every era
    /// takes the Calm path (a banner, the era marked, no card and no flight), which is checked
    /// instead, and shots 38c and 38d show what is there. Step 6 (station tiers, facility tiers and
    /// the scene budgets) is in SmokeRunner.Hardware.
    ///
    /// RunRefit (in memory): the game's state made into a coherent older save and taken over through
    /// SmokeLoadState: a v0.29 one (rules 14, save version 2: the welcome-back note, the Refit card
    /// with the doubled sale and the income before and after, shot 38f_refit_card, Start climbing
    /// switches the rules and plays the Citadel pull-back with no era card), a v0.30 one (rules 15,
    /// save version 3), the same state at this build's rules (no Refit card), one at station 7 (no
    /// jump, the cheaper line, shot 38g_refit_no_jump) and a v0.28 one (save version 1: the rules note
    /// on the card, no reveal card after it, the note dismissed).
    ///
    /// RunRefitFile (-smoke-refit, verify.ps1): an older save file read through TryLoad and refitted:
    /// the welcome-back summary, the Refit card (shot 38i_refit_from_file for a rules 14 file,
    /// 38n_refit_from_v030 for a rules 15 file), Start climbing, then this build's rules and save
    /// version in the file written.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>The camera's home distance in era 1 (WorldView.OnFocusChanged, the system view).</summary>
        private const float LadderHomeDistance = 37f;
        /// <summary>The station's scale in era 1 (WorldView.UpdateStationLook).</summary>
        private const float LadderStationScale = 0.42f;

        private int _ladderColony = -1, _ladderBody = -1, _ladderSlot = -1;
        /// <summary>The credits the Summit banner showed (step 2), for step 8.</summary>
        private long _summitBannerCredits = -1;

        // ------------------------------------------------------------------ helpers

        /// <summary>The game's state, edited and taken over again (GameApp.SmokeLoadState: the rules rebuild their plan); no time passes.</summary>
        private void LaddersReload(Action<GameState> edit)
        {
            var s = JsonUtility.FromJson<GameState>(JsonUtility.ToJson(G.State));
            if (edit != null) edit(s);
            _app.SmokeLoadState(s);
        }

        private Colony LadderColony() { return G.FindColony(_ladderColony); }

        private Facility LadderExtractor()
        {
            var c = LadderColony();
            return c != null ? G.FindFacility(c, _ladderSlot) : null;
        }

        /// <summary>Waits until no banner is up or waiting (at most <paramref name="seconds"/>).</summary>
        private IEnumerator LaddersBannersGone(float seconds)
        {
            var hud = _app.Hud;
            for (float until = Time.realtimeSinceStartup + seconds; (hud.BannerShown || hud.BreakpointBannerShown) && Time.realtimeSinceStartup < until; ) yield return null;
        }

        /// <summary>Takes the station from <paramref name="from"/> to the next level through the rules (TEST GRANT of its price): the reload sets the level, the command starts the upgrade.</summary>
        private void LaddersStationUpgradeFrom(int from, int eraShown)
        {
            LaddersReload(s =>
            {
                s.StationLevel = from;
                s.StationUpgradeEndMs = 0;
                s.EraShown = eraShown;
            });
            int target = from + 1;
            G.State.Credits += G.Config.StationUpgradeCredits(target) * Units.Credits;
            G.State.Station.Alloy += G.Config.StationUpgradeAlloy(target) * Units.Alloy;
            Check(G.UpgradeStation(_app.NowMs) == Err.Ok, "ladders: the station upgrade to level " + target + " starts");
        }

        private static bool Near(float a, float b, float tolerance) { return Mathf.Abs(a - b) <= tolerance; }

        /// <summary>
        /// Settles now and holds the game clock just past the last tick (the economy's grid), so a
        /// command in the next frames settles no further production: a payment can be compared exactly.
        /// </summary>
        private void HoldClockAtGrid()
        {
            G.Settle(_app.NowMs, true);
            _ladderHeldAt = G.State.LastSettledMs + 1;
            _app.DebugOffsetMs -= _app.NowMs - _ladderHeldAt;
        }

        /// <summary>Puts the clock back to the held moment (the wall clock moved on meanwhile).</summary>
        private void KeepClockHeld() { _app.DebugOffsetMs -= _app.NowMs - _ladderHeldAt; }

        private long _ladderHeldAt;

        private static string F2(float v) { return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        // ------------------------------------------------------------------ RunLadders

        private IEnumerator RunLadders()
        {
            var hud = _app.Hud;
            bool calm0 = Settings.CalmMode, motion0 = Settings.ReducedMotion, markers0 = Settings.StatusMarkers;
            bool supported = WorldView.EraLookSupported;
            Check(true, "ladders: the world " + (supported ? "draws the eras (the era look checks run)" : "does not draw the eras yet (WorldView.EraLookSupported false): every era takes the Calm path, checked instead"));
            Check(Milestones.All.Count == 47 && Milestones.Find(Milestones.SummitId) != null && Milestones.Find(Milestones.ZenithId) != null && Milestones.Find(Milestones.ApexId) != null,
                  "the milestone catalogue has 47 milestones, Summit, Zenith and Apex among them (" + Milestones.All.Count + ")");
            try
            {
                Settings.CalmMode = false;
                Settings.ReducedMotion = false;
                Settings.StatusMarkers = false;
                hud.HoldEraCeremony = true;
                yield return LaddersSetup();
                if (_ladderColony < 0) yield break;
                yield return LaddersEra2(supported);        // step 0
                yield return LaddersBar();                  // step 1
                yield return LaddersBreakpoint();           // step 2
                yield return LaddersRepeat();               // step 3
                yield return LaddersHauler();               // step 4
                yield return LaddersEra3(supported);        // step 5
                yield return LaddersEra4Calm(supported);    // step 7
                yield return LaddersMilestone();            // step 8
                yield return LaddersCommissions();          // step 9
                yield return LaddersClimbAll();             // step 10
                yield return LaddersExpansion();            // step 11
            }
            finally
            {
                hud.HoldEraCeremony = true;
                Settings.CalmMode = calm0;
                Settings.ReducedMotion = motion0;
                Settings.StatusMarkers = markers0;
            }
            Check(Settings.CalmMode == calm0 && Settings.ReducedMotion == motion0, "Calm mode and Reduced motion are back as they were after the ladder checks");
            _app.SetTab(Tab.Map);
            yield return LaddersBannersGone(10f);
        }

        /// <summary>
        /// The game RunAudioRouting left (a fresh fixed-seed game with an outpost, its Generator and
        /// Extractor and a launched hauler), moved into the commissions, every research done and seven
        /// hours old, so scaled rewards and the commission carry apply (TEST STATE, in memory).
        /// </summary>
        private IEnumerator LaddersSetup()
        {
            var hud = _app.Hud;
            _app.SetTab(Tab.Map);
            yield return LaddersBannersGone(10f);
            Colony colony = null;
            Facility extractor = null;
            foreach (var c in G.State.Colonies)
                foreach (var f in c.Facilities)
                    if (extractor == null && f.Type == FacilityType.Extractor && f.Level >= 1) { colony = c; extractor = f; }
            Check(extractor != null, "ladders: a colony with an Extractor to climb (" + G.State.Colonies.Count + " colonies)");
            if (extractor == null) yield break;
            _ladderColony = colony.Id;
            _ladderBody = colony.BodyId;
            _ladderSlot = extractor.Slot;
            LaddersReload(s =>
            {
                s.ContractIndex = Math.Max(s.ContractIndex, G.Config.Contracts.Count);
                s.CreatedMs -= 7 * 3600_000L;
                foreach (var r in s.Research) r.Status = ResearchStatus.Done;
                s.EraShown = 1;
                foreach (int id in new[] { Milestones.SummitId, Milestones.ZenithId, Milestones.ApexId })
                {
                    s.MilestonesUnlocked.Remove(id);
                    s.MilestonesClaimed.Remove(id);
                }
                s.LadderSeenMask = 0;
            });
            yield return Frames(3);
            Check(G.InCommissions && G.FindColony(_ladderColony) != null && G.RewardRampPermille(_app.NowMs) >= 1000,
                  "ladders: the game is in the commissions, seven hours old (reward ramp " + G.RewardRampPermille(_app.NowMs) + ")");
            Check(hud.HoldEraCeremony, "the era ceremony is held while the ladder game is set up");
        }

        // ------------------------------------------------------------------ step 0: the Harbour Era banner

        private IEnumerator LaddersEra2(bool supported)
        {
            var hud = _app.Hud;
            var world = _app.World;
            LaddersStationUpgradeFrom(5, 1);
            _app.SetTab(Tab.Map);
            yield return Frames(2);
            Check(G.EraPending() == 0, "era 2: nothing pending while the station is at 5");
            hud.HoldEraCeremony = false;
            Advance(G.State.StationUpgradeEndMs - _app.NowMs + 1000);
            Check(G.StationLevel() == 6, "era 2: the station reached level 6 (" + G.StationLevel() + ")");
            string name = Strings.EraName(2);
            yield return PollSeconds(() => hud.EraBannerShown && hud.KindBannerText != null && hud.KindBannerText.Contains(name), 10f);
            Check(_polled, "era 2: the era banner names the " + name + " (\"" + (hud.KindBannerText ?? "none") + "\")");
            Check(!hud.Has("era-card"), "era 2 is a banner, never the era card");
            if (supported)
            {
                Check(hud.TapKindBanner(), "era 2: the banner can be tapped");
                yield return PollFrames(() => world.EraPullBackRunning, 4);
                Check(_polled, "era 2: the tap plays the pull-back");
                yield return PollSeconds(() => !world.EraPullBackRunning && !hud.EraFlying, 4f);
                Check(_polled, "era 2: the pull-back ends within 4 s");
                Check(G.State.EraShown == 2, "era 2 is marked shown (" + G.State.EraShown + ")");
                Check(Near(_app.Rig.Distance, LadderHomeDistance * WorldView.EraCameraScale(2), 0.5f),
                      "era 2: the camera's home distance widens to 37 x 1.10 (" + F2(_app.Rig.Distance) + ")");
            }
            else
            {
                Check(G.State.EraShown == 2 && world.EraDrawn == 2, "era 2 (no era look yet): the era is marked and drawn as its banner shows (" + G.State.EraShown + ", drawn " + world.EraDrawn + ")");
                hud.TapKindBanner();
            }
            hud.HoldEraCeremony = true;
            yield return LaddersBannersGone(10f);
        }

        // ------------------------------------------------------------------ step 1: the ladder bar

        private IEnumerator LaddersBar()
        {
            var hud = _app.Hud;
            LaddersReload(s =>
            {
                foreach (var c in s.Colonies)
                    if (c.Id == _ladderColony)
                        foreach (var f in c.Facilities)
                            if (f.Slot == _ladderSlot) { f.Level = 14; f.UpgradeEndMs = 0; f.QueuedLevels = 0; }
            });
            // v0.31.0 review: power for the Extractor's Lv 15 (its draw doubles there), so step 2's breakpoint
            // is the celebrated one (a breakpoint that leaves the world short gets the amber power line
            // instead, Hud.Ladder LadderBannerWords). The world's Generators are raised only as far as that
            // needs, never to 15 (that would reach Summit before step 2): TEST GRANT, in memory.
            for (int level = 10; level <= 14 && G.PowerAfterPermille(_ladderColony, _ladderSlot, 15) < 1000; level++)
            {
                int gl = level;
                LaddersReload(s =>
                {
                    foreach (var c in s.Colonies)
                        if (c.Id == _ladderColony)
                            foreach (var f in c.Facilities)
                                if (f.Type == FacilityType.Generator && f.Level < gl) { f.Level = gl; f.UpgradeEndMs = 0; f.QueuedLevels = 0; }
                });
            }
            yield return LaddersBannersGone(10f);
            var f14 = LadderExtractor();
            Check(f14 != null && f14.Level == 14, "ladder bar: the Extractor is at Lv 14 (" + (f14 != null ? f14.Level : 0) + ")");
            if (f14 == null) yield break;
            Check(G.PowerAfterPermille(_ladderColony, _ladderSlot, 15) >= 1000 && !G.PowerShortAfterPaid(_ladderColony),
                  "ladder bar: the world has power for the Extractor's Lv 15 (" + G.PowerAfterPermille(_ladderColony, _ladderSlot, 15) + " permille)");
            var def = G.Config.Facilities[FacilityType.Extractor];
            Check(def.MaxLevel == 25, "the Extractor's ceiling is Lv 25 (" + def.MaxLevel + ")");
            var one = G.QuoteFacilityUpgrade(_ladderColony, _ladderSlot, 1);
            G.State.Credits += 2 * one.Credits * Units.Credits;
            G.State.Station.Alloy += 2 * one.Alloy * Units.Alloy;
            _app.FocusBody(_ladderBody);
            _app.SelectSlot(_ladderSlot);
            yield return new WaitForSecondsRealtime(1.3f);
            Check(hud.Click("buy-amount-1"), "ladder bar: x1 is chosen");
            yield return Frames(3);

            int pips = hud.CountIn("ladder-bar", "ladder-pip"), done = hud.CountIn("ladder-bar", "ladder-pip--done");
            Check(pips == 25 && done == 14, "the ladder bar has 25 pips, 14 of them built (" + pips + ", " + done + ")");
            Check(hud.CountIn("ladder-bar", "ladder-pip--bp") == 5 && hud.CountIn("ladder-bar", "ladder-seg") == 5, "the bar's segments end at the five breakpoints (" + hud.CountIn("ladder-bar", "ladder-seg") + " segments)");
            string next = Strings.F("hud.ladder.next", 15, Strings.BreakpointName(FacilityType.Extractor, 15));
            Check(hud.FacilityBreakpointText(_ladderColony, _ladderSlot) == next && hud.ShowsText(next), "the bar's text row reads \"" + next + "\" (\"" + (hud.FacilityBreakpointText(_ladderColony, _ladderSlot) ?? "none") + "\")");
            Check(hud.ShowsText(Strings.F("hud.ladder.level_of", 14, 25)), "the bar reads Lv 14/25");
            var l = G.FacilityLadder(_ladderColony, _ladderSlot);
            int gain = l.SegmentGainPercent > 0 ? l.SegmentGainPercent : G.FacilityGainPercent(FacilityType.Extractor, l.Paid, 15);
            // Changed on purpose after the v0.31.0 review: "To Lv 15: +N% ore, x2 ore cargo, x2 power draw".
            string segment = Strings.LadderSegment(FacilityType.Extractor, 15, gain);
            Check(gain > 0 && hud.ShowsText(segment), "the bar says what the next tier gives (\"" + segment + "\")");
            Check(hud.ButtonReady("act-upgrade"), "the upgrade to Lv 15 can be bought");
            yield return CheckSceneBudget("colony close-up with the ladder bar");
            yield return Shot("38a_ladder_card");
            CheckNoMissingKeys("on the ladder bar");
        }

        // ------------------------------------------------------------------ step 2: a ladder breakpoint lands

        private IEnumerator LaddersBreakpoint()
        {
            var hud = _app.Hud;
            var f = LadderExtractor();
            if (f == null) yield break;
            int ladder0 = AudioDirector.RequestCount(Sfx.Ladder), banners0 = hud.LadderBannersQueued;
            string world = G.BodyName(_ladderBody);
            string line = Strings.BreakpointReached(FacilityType.Extractor, 15, world);
            Check(hud.Click("act-upgrade"), "the Extractor is bought to Lv 15");
            Check(G.FacilityLevelPaid(_ladderColony, _ladderSlot) == 15 && f.UpgradeEndMs > _app.NowMs, "Lv 15 is under way");
            yield return Frames(2);
            int clickIn0 = hud.ClickInCount;
            // Over the end of the build without settling: GameApp's own settlement finishes and announces it.
            _app.DebugOffsetMs += f.UpgradeEndMs - _app.NowMs + 1000;
            // Within 8 s: a milestone banner from an earlier step may still be up (a banner is never cut short).
            yield return PollSeconds(() => hud.LadderBannerShown, 8f);
            Check(f.Level == 15, "the Extractor reached Lv 15 in GameApp's own settlement (Lv " + f.Level + ")");
            Check(_polled && hud.Has("ladder-banner"), "a ladder breakpoint reached in play shows the ladder banner");
            string name = Strings.BreakpointName(FacilityType.Extractor, 15);
            Check(hud.KindBannerText != null && hud.KindBannerText.Contains(name), "the banner names " + name + " (\"" + (hud.KindBannerText ?? "none") + "\")");
            Check(AudioDirector.RequestCount(Sfx.Ladder) == ladder0 + 1, "the ladder stinger plays once (" + (AudioDirector.RequestCount(Sfx.Ladder) - ladder0) + ")");
            Check(hud.LadderBannersQueued == banners0 + 1 && G.LadderSeen(FacilityType.Extractor, 15), "the name is celebrated once and marked seen in the save");
            Check(!hud.ToastShows(line), "its report line is not also a toast (\"" + line + "\")");
            Check(!hud.BreakpointBannerShown, "Lv 15 gets the ladder banner, not v0.29's breakpoint banner");
            Check(hud.ClickInCount > clickIn0, "the level lands with its sheet open: the bar's level number clicks in (audit 8)");
            Check(hud.ShowsText(Strings.F("hud.ladder.level_of", 15, 25)) && hud.CountIn("ladder-bar", "ladder-pip--done") == 15, "the open sheet's bar reads Lv 15/25 with 15 pips built");
            Check(hud.LayoutFits(), "the HUD fits with the ladder banner up (" + hud.LayoutSummary() + ")");
            yield return CheckSceneBudget("colony close-up with the ladder banner");
            yield return Shot("38b_breakpoint_lv15");
            CheckNoMissingKeys("with the ladder banner");

            // A tap opens the facility; the Summit milestone reached in the same settlement follows.
            _app.BackToSystem();
            yield return Frames(2);
            Check(hud.TapKindBanner(), "the ladder banner can be tapped");
            yield return Frames(2);
            Check(_app.FocusedBody == _ladderBody && _app.SelectedSlot == _ladderSlot, "a tap on the ladder banner opens the Extractor's sheet");
            Check(G.IsMilestoneUnlocked(Milestones.SummitId), "Summit (a building at Lv 15) is reached");
            yield return PollSeconds(() => hud.MilestoneBannerCredits >= 0, 6f);
            Check(_polled, "the milestone banner follows the ladder banner within 6 s");
            long bannerCredits = hud.MilestoneBannerCredits;
            var bannerIds = hud.MilestoneBannerIds;
            // The first command after the unlock fixes the reward (a command that changes nothing).
            G.SetSellReserve(Res.Ore, G.SellReserve(Res.Ore), _app.NowMs);
            long frozen = 0;
            foreach (int id in bannerIds) frozen += G.MilestoneRewardCredits(id);
            _summitBannerCredits = G.MilestoneRewardCredits(Milestones.SummitId);
            Check(bannerIds.Contains(Milestones.SummitId) && bannerCredits >= 0 && bannerCredits == frozen,
                  "the milestone banner (Summit" + (bannerIds.Count > 1 ? " and " + (bannerIds.Count - 1) + " more" : "") + ") showed the reward a command then fixed ("
                  + Format.Compact(bannerCredits, 1) + ", fixed " + Format.Compact(frozen, 1) + ")");
            CheckNoMissingKeys("after the ladder breakpoint");
            yield return LaddersBannersGone(10f);
        }

        // ------------------------------------------------------------------ step 3: the same name again

        private IEnumerator LaddersRepeat()
        {
            var hud = _app.Hud;
            // The same breakpoint name once more (the rule is by name: Core Tap anywhere in this save).
            LaddersReload(s =>
            {
                foreach (var c in s.Colonies)
                    if (c.Id == _ladderColony)
                        foreach (var f in c.Facilities)
                            if (f.Slot == _ladderSlot) { f.Level = 14; f.UpgradeEndMs = 0; f.QueuedLevels = 0; }
            });
            var fx = LadderExtractor();
            var one = G.QuoteFacilityUpgrade(_ladderColony, _ladderSlot, 1);
            G.State.Credits += 2 * one.Credits * Units.Credits;
            G.State.Station.Alloy += 2 * one.Alloy * Units.Alloy;
            Check(G.UpgradeFacilityTo(_ladderColony, _ladderSlot, 15, _app.NowMs) == Err.Ok, "repeat: the Extractor is bought to Lv 15 again");
            int toasts0 = hud.LadderToasts, banners0 = hud.LadderBannersQueued, ladder0 = AudioDirector.RequestCount(Sfx.Ladder), level0 = AudioDirector.RequestCount(Sfx.LevelDone);
            _app.DebugOffsetMs += fx.UpgradeEndMs - _app.NowMs + 1000;
            yield return PollSeconds(() => hud.LadderToasts > toasts0, 3f);
            // Changed on purpose after the v0.31.0 review: a facility's repeat toast is its warm job line, which says what it did.
            string toast = Strings.BreakpointReached(FacilityType.Extractor, 15, G.BodyName(_ladderBody));
            yield return Frames(2);
            Check(_polled && hud.ToastShows(toast), "a name reached before is one toast line (\"" + toast + "\")");
            Check(hud.LadderBannersQueued == banners0 && !hud.LadderBannerShown, "and no ladder banner");
            Check(AudioDirector.RequestCount(Sfx.Ladder) == ladder0 + 1, "the toast brings the ladder stinger at once");
            Check(AudioDirector.RequestCount(Sfx.LevelDone) == level0, "one sound for the report: the ladder stinger outranks the level's own (GameApp.Announce priority)");
            yield return new WaitForSecondsRealtime(3.5f);   // the toast goes
        }

        // ------------------------------------------------------------------ step 4: Titan Hull

        private IEnumerator LaddersHauler()
        {
            var hud = _app.Hud;
            int shipId = -1;
            foreach (var s in G.State.Ships) if (shipId < 0 && s.Role == ShipRole.Hauler) shipId = s.Id;
            Check(shipId >= 0 && G.LaunchableHauler() == null, "Titan Hull: the first hauler flies");
            if (shipId < 0) yield break;
            LaddersReload(st => { foreach (var s in st.Ships) if (s.Id == shipId) s.Level = 11; });
            Check(G.Config.HaulerMaxLevel == 12 && G.NextHaulerBreakpoint(11) == 12, "the hauler ladder goes to Lv 12, a breakpoint");
            G.State.Credits += 2 * G.Config.HaulerUpgradeCredits(12) * Units.Credits;
            G.State.Station.Alloy += 2 * G.Config.HaulerUpgradeAlloy(12) * Units.Alloy;
            _app.SetTab(Tab.Fleet);
            yield return Frames(3);
            hud.Click("buy-amount-1");
            yield return Frames(2);
            int banners0 = hud.LadderBannersQueued;
            Check(hud.Click("hauler-upgrade-1"), "hauler 1 is bought to Lv 12");
            var ship = G.FindShip(shipId);
            Check(ship != null && ship.Level == 12, "hauler 1 is at Lv 12 (" + (ship != null ? ship.Level : 0) + ")");
            string name = Strings.HaulerBreakpointName(12);
            yield return PollSeconds(() => hud.LadderBannerShown && hud.KindBannerText != null && hud.KindBannerText.Contains(name), 8f);
            Check(_polled && hud.LadderBannersQueued == banners0 + 1 && G.LadderSeen(FacilityType.None, 12), "the hauler's Lv 12 brings the " + name + " banner (\"" + (hud.KindBannerText ?? "none") + "\")");
            yield return Frames(2);
            Check(hud.HaulerLadderText(shipId) == Strings.T("hud.ladder.top") && hud.ShowsText(Strings.T("hud.ladder.top")), "the hauler's bar reads Top of the ladder");
            Check(hud.CountIn("hauler-ladder-1", "ladder-pip") == 12 && hud.CountIn("hauler-ladder-1", "ladder-pip--done") == 12, "the hauler's bar has 12 pips, all built");
            yield return LaddersBannersGone(10f);
        }

        // ------------------------------------------------------------------ step 5: the Citadel Era card

        private IEnumerator LaddersEra3(bool supported)
        {
            var hud = _app.Hud;
            var world = _app.World;
            LaddersStationUpgradeFrom(9, 2);
            // From the Fleet tab: the flight must take the Map tab (the Fleet framing yields).
            _app.SetTab(Tab.Fleet);
            yield return Frames(2);
            hud.HoldEraCeremony = false;
            Advance(G.State.StationUpgradeEndMs - _app.NowMs + 1000);
            Check(G.StationLevel() == 10, "era 3: the station reached level 10 (" + G.StationLevel() + ")");
            string name = Strings.EraName(3);
            if (supported)
            {
                yield return PollSeconds(() => hud.EraCardOpen && hud.Has("era-card"), 6f);
                Check(_polled && hud.OverlayText().Contains(name), "era 3: the era card names the " + name);
                yield return CheckSceneBudget("the era card");
                yield return Shot("38c_era_card");
                CheckNoMissingKeys("on the era card");
                long revision0 = G.State.Revision;
                Check(hud.Click("era-see"), "See it is pressed");
                yield return PollFrames(() => world.EraPullBackRunning, 4);
                Check(_app.Tab == Tab.Map && _polled, "See it switches to the Map tab and plays the pull-back (tab " + _app.Tab + ")");
                Check(hud.Has("era-skip") && hud.Click("era-skip"), "a tap on the skip layer");
                yield return Frames(2);
                Check(!world.EraPullBackRunning, "the tap jumps the pull-back to its end");
                yield return PollFrames(() => !hud.EraFlying, 10);
                Check(Near(_app.Rig.Distance, LadderHomeDistance * WorldView.EraCameraScale(3), 0.5f), "era 3: the camera's home distance is 37 x 1.25 (" + F2(_app.Rig.Distance) + ")");
                Check(world.StationTierDrawn == 4 && Near(world.StationScaleDrawn, LadderStationScale * WorldView.EraStationScale(3), 0.01f),
                      "era 3: the station is drawn at tier 4, scale 0.42 x 1.20 (tier " + world.StationTierDrawn + ", " + F2(world.StationScaleDrawn) + ")");
                Check(G.State.EraShown == 3 && G.State.Revision > revision0, "era 3 is marked shown and the save revision bumped");
                yield return CheckSceneBudget("system view after the era pull-back");
                yield return Shot("38d_era_pullback");
            }
            else
            {
                yield return PollSeconds(() => hud.EraBannerShown && hud.KindBannerText != null && hud.KindBannerText.Contains(name), 10f);
                Check(_polled && !hud.Has("era-card") && !hud.EraCardOpen, "era 3 (no era look yet): a banner names the " + name + ", no era card");
                Check(G.State.EraShown == 3 && world.EraDrawn == 3, "era 3 is marked and drawn as the banner shows (" + G.State.EraShown + ")");
                yield return Shot("38c_era_card");
                CheckNoMissingKeys("with the era banner");
                _app.SetTab(Tab.Map);
                yield return new WaitForSecondsRealtime(0.6f);
                yield return Shot("38d_era_pullback");
            }
            hud.HoldEraCeremony = true;
            // The doubled sale at station 10: ore sells at its base price x (1000 + market bonus) x the sale.
            int bonus = G.MarketBonusPermille(10);
            long sale = G.SalePermilleNow(10);
            long want = G.Config.OrePrice * (1000 + bonus) * sale / 1000 / 1000;
            Check(G.StationSalePermille(10) == 2000 && G.MarketPrice(Res.Ore) == want,
                  "at station 10 ore sells for x2 (" + G.MarketPrice(Res.Ore) + ", wanted " + want + ", sale " + sale + ")");
            CheckNoMissingKeys("after the era 3 checks");
            yield return LaddersBannersGone(10f);
        }

        // ------------------------------------------------------------------ step 7: the Beacon Era in Calm mode, then Reduced motion

        private IEnumerator LaddersEra4Calm(bool supported)
        {
            var hud = _app.Hud;
            var world = _app.World;
            Settings.CalmMode = true;
            Settings.ReducedMotion = false;
            LaddersStationUpgradeFrom(14, 3);
            _app.SetTab(Tab.Map);
            yield return new WaitForSecondsRealtime(0.6f);
            float distance0 = _app.Rig.Distance;
            int era0 = AudioDirector.RequestCount(Sfx.Era);
            hud.HoldEraCeremony = false;
            Advance(G.State.StationUpgradeEndMs - _app.NowMs + 1000);
            Check(G.StationLevel() == 15, "era 4: the station reached level 15 (" + G.StationLevel() + ")");
            string name = Strings.EraName(4);
            yield return PollSeconds(() => hud.EraBannerShown && hud.KindBannerText != null && hud.KindBannerText.Contains(name), 10f);
            Check(_polled && !hud.Has("era-card"), "era 4 in Calm mode: a banner names the " + name + ", no era card");
            Check(G.State.EraShown == 4, "in Calm mode the era is marked as its banner shows (" + G.State.EraShown + ")");
            Check(AudioDirector.RequestCount(Sfx.Era) == era0, "in Calm mode there is no era swell");
            if (supported)
            {
                Check(Near(_app.Rig.Distance, distance0, 0.01f), "in Calm mode the camera keeps its distance until the view changes (" + F2(distance0) + " -> " + F2(_app.Rig.Distance) + ")");
                world.OnFocusChanged();
                yield return new WaitForSecondsRealtime(0.8f);
                Check(Near(_app.Rig.Distance, LadderHomeDistance * WorldView.EraCameraScale(4), 0.5f), "after the next view change the home distance is 37 x 1.40 (" + F2(_app.Rig.Distance) + ")");
            }
            yield return CheckSceneBudget("system view with the era banner in Calm mode");
            yield return Shot("38e_era_calm");
            hud.TapKindBanner();
            hud.HoldEraCeremony = true;
            yield return LaddersBannersGone(10f);

            // Reduced motion only: a fresh pending era 4, See it snaps the camera in the same frame.
            Settings.CalmMode = false;
            Settings.ReducedMotion = true;
            LaddersReload(s => { s.EraShown = 3; s.StationLevel = 15; s.StationUpgradeEndMs = 0; });
            _app.SetTab(Tab.Map);
            yield return Frames(3);
            hud.HoldEraCeremony = false;
            if (supported)
            {
                yield return PollSeconds(() => hud.EraCardOpen && hud.Has("era-card"), 6f);
                Check(_polled, "with Reduced motion the era card still opens");
                Check(hud.Click("era-see"), "See it is pressed with Reduced motion");
                yield return Frames(2);
                Check(!world.EraPullBackRunning && Near(_app.Rig.Distance, LadderHomeDistance * WorldView.EraCameraScale(4), 0.5f),
                      "with Reduced motion See it snaps the camera to 37 x 1.40 at once (" + F2(_app.Rig.Distance) + ")");
                Check(G.State.EraShown == 4, "era 4 is marked shown");
            }
            else
            {
                yield return PollSeconds(() => G.State.EraShown == 4, 10f);
                Check(_polled && !hud.Has("era-card"), "era 4 (no era look yet): the Calm path marks it with a banner, no card");
                hud.TapKindBanner();
            }
            hud.HoldEraCeremony = true;
            Settings.ReducedMotion = false;
            CheckNoMissingKeys("after the era 4 checks");
            yield return LaddersBannersGone(10f);
        }

        // ------------------------------------------------------------------ step 8: a milestone reward fixed at unlock

        private IEnumerator LaddersMilestone()
        {
            var hud = _app.Hud;
            int id = Milestones.SummitId;
            Check(G.MilestoneClaimable(id), "Summit waits to be claimed");
            // The others waiting are claimed first (directly), so Summit's row is among the ones the Empire card lists.
            foreach (var def in Milestones.All)
                if (def.Id != id && G.MilestoneClaimable(def.Id)) G.ClaimMilestone(def.Id, _app.NowMs);
            // Any command fixes it (it already was, at step 2): the value is the one the banner showed.
            G.SetSellReserve(Res.Ore, G.SellReserve(Res.Ore), _app.NowMs);
            long frozen = G.MilestoneRewardCredits(id);
            Check(frozen == _summitBannerCredits, "Summit's reward stays the one fixed when its banner showed (" + Format.Compact(frozen, 1) + ")");
            _app.SetTab(Tab.Command);
            yield return Frames(3);
            hud.ScrollTo("empire-card");
            yield return Frames(2);
            // Changed on purpose after the v0.31.0 review: the chip says the minutes the fixed reward really is
            // (its ramp, full here: 30), and is not drawn when the table value is what pays (this young empire's
            // 30 minutes of income may be under Summit's 50,000).
            int minutesNow = G.MilestoneRewardMinutesNow(id);
            string chip = hud.TextIn("milestone-minutes-" + id, null);
            string chipWanted = minutesNow > 0 ? Strings.F("hud.reward.minutes", minutesNow) : "";
            Check(G.MilestoneRewardMinutes(id) == 30 && (minutesNow == 30 || minutesNow == 0 && frozen <= Milestones.Find(id).RewardCredits) && chip == chipWanted,
                  "the Empire row's chip reads \"" + chipWanted + "\" (\"" + chip + "\", " + minutesNow + " min, fixed " + Format.Compact(frozen, 1) + ")");
            // The claim settles at the same instant: the clock is held, so the credits rise by exactly the fixed reward.
            HoldClockAtGrid();
            long credits0 = G.State.Credits;
            KeepClockHeld();
            Check(hud.Click("milestone-claim-" + id), "Summit is claimed from its Claim button");
            long paid = G.State.Credits - credits0;
            Check(paid == frozen * Units.Credits, "the claim pays exactly the fixed reward (" + Format.Compact(paid, Units.Credits) + ", fixed " + Format.Compact(frozen, 1) + ")");
            yield return Frames(2);
            CheckNoMissingKeys("after the scaled milestone");
        }

        // ------------------------------------------------------------------ step 9: the commission board

        /// <summary>Grants progress on the current commission's own counter (TEST GRANT, in memory), in display units.</summary>
        private bool LaddersGrantCommission(long units)
        {
            var c = G.CurrentContract();
            if (c == null || !c.IsCommission) return false;
            var st = G.State.Stats;
            switch (c.TextKey)
            {
                case "commission.credits": st.CreditsIncome += units * Units.Credits; return true;
                case "commission.ore": st.OreExtracted += units * Units.Ore; return true;
                case "commission.alloy": st.AlloyDelivered += units * Units.Alloy; return true;
                case "commission.data": st.DataProduced += units * Units.Data; return true;
                default: return false;
            }
        }

        private IEnumerator LaddersCommissions()
        {
            var hud = _app.Hud;
            var c = G.CurrentContract();
            Check(c != null && c.IsCommission, "a commission is under way");
            if (c == null) yield break;
            var p = c.Progress(G);
            long goal = Math.Max(1, p[1]), done = Math.Max(0, Math.Min(p[0], p[1]));
            Check(LaddersGrantCommission(goal * 7 / 2 - done), "3.5 commissions of progress are granted (" + c.TextKey + ")");
            Check(G.CommissionsReady() == 3, "three commissions are ready on the board (" + G.CommissionsReady() + ")");
            _app.SetTab(Tab.Map);
            _app.ClearSelection();
            yield return Frames(4);
            string more = Strings.F("hud.commission.ready_more", 2), soon = hud.TextIn("next-soon", null);
            Check(soon.Contains(more), "the Next strip's commission says \"" + more + "\" (\"" + soon + "\")");
            _app.SetTab(Tab.Command);
            yield return Frames(3);
            int index0 = G.State.ContractIndex;
            Check(hud.Shown("collect-all") && hud.Click("collect-all"), "Collect all is pressed with the commissions ready");
            Check(G.State.ContractIndex == index0 + 3 && hud.LastCollected >= 3, "Collect all claims the three ready commissions (" + (G.State.ContractIndex - index0) + ", " + hud.LastCollected + " in all)");
            yield return Frames(2);
            CheckNoMissingKeys("after the commission board");
            yield return new WaitForSecondsRealtime(3.5f);
        }

        // ------------------------------------------------------------------ step 10: Climb all

        private IEnumerator LaddersClimbAll()
        {
            var hud = _app.Hud;
            // Every next tier Climb all would consider, with its price (TEST: the rules' own quotes).
            var tiers = new List<KeyValuePair<long, Func<bool>>>();
            foreach (var c in G.State.Colonies)
            {
                bool shortPower = G.PowerShortAfterPaid(c.Id);
                foreach (var f in c.Facilities)
                {
                    bool producer = f.Type == FacilityType.Extractor || f.Type == FacilityType.Refinery || f.Type == FacilityType.Harvester;
                    if (f.Level < 1 || !(producer || (f.Type == FacilityType.Generator && shortPower))) continue;
                    var q = G.QuoteFacilityBuy(c.Id, f.Slot, BuyAmount.Next);
                    if (q.Levels <= 0) continue;
                    int colonyId = c.Id, slot = f.Slot, target = q.TargetLevel;
                    tiers.Add(new KeyValuePair<long, Func<bool>>(q.Credits, () => G.FacilityLevelPaid(colonyId, slot) >= target));
                }
            }
            var waiting = G.LaunchableHauler();
            foreach (var s in G.State.Ships)
            {
                if (s.Role != ShipRole.Hauler || (waiting != null && waiting.Id == s.Id)) continue;
                var q = G.QuoteHaulerBuy(s.Id, BuyAmount.Next);
                if (q.Levels <= 0) continue;
                int shipId = s.Id, target = q.TargetLevel;
                tiers.Add(new KeyValuePair<long, Func<bool>>(q.Credits, () => { var x = G.FindShip(shipId); return x != null && x.Level >= target; }));
            }
            tiers.Sort((a, b) => a.Key.CompareTo(b.Key));
            Check(tiers.Count >= 3, "Climb all has at least three tiers to choose from (" + tiers.Count + ")");
            if (tiers.Count < 2) yield break;
            long two = tiers[0].Key + tiers[1].Key;
            bool third = tiers.Count > 2 && tiers[2].Key + tiers[0].Key > two;
            // Credits for exactly the two cheapest (alloy to spare), the clock held so nothing else comes in.
            HoldClockAtGrid();
            G.State.Credits = two * Units.Credits;
            G.State.Station.Alloy = Math.Max(G.State.Station.Alloy, 50_000L * Units.Alloy);
            _app.SetTab(Tab.Colonies);
            yield return Frames(2);
            KeepClockHeld();
            hud.Click("colonies-seg-upgrades");
            yield return Frames(3);
            KeepClockHeld();
            var quote = G.QuoteClimbAll();
            // Changed on purpose after the v0.31.0 review: the price names the alloy too (Hud.Cost).
            string title = Strings.F("hud.climb.button", 2, hud.CostText(two, quote.Alloy));
            Check(quote.Tiers == 2 && quote.Credits == two, "Climb all quotes the two cheapest tiers (" + quote.Tiers + " tiers, " + Format.Compact(quote.Credits, 1) + ")" + (third ? "" : " (a third tier costs the same)"));
            Check(hud.ShowsText(title), "the climb-all button reads \"" + title + "\"");
            yield return Frames(1);
            KeepClockHeld();
            Check(hud.Click("climb-all"), "Climb all is pressed");
            Check(tiers[0].Value() && tiers[1].Value(), "both tiers are paid for, each to its next breakpoint");
            Check(hud.LastClimbTiers == 2, "Climb all says it bought 2 tiers (" + hud.LastClimbTiers + ")");
            yield return Frames(2);
            CheckNoMissingKeys("after Climb all");
            yield return new WaitForSecondsRealtime(3.5f);
        }

        // ------------------------------------------------------------------ step 11: Expansions

        private IEnumerator LaddersExpansion()
        {
            var hud = _app.Hud;
            LaddersReload(s =>
            {
                foreach (var def in G.Config.Megaprojects)
                {
                    MegaprojectState ms = null;
                    foreach (var m in s.Megaprojects) if (m.Id == def.Id) ms = m;
                    if (ms == null)
                    {
                        ms = new MegaprojectState { Id = def.Id };
                        s.Megaprojects.Add(ms);
                    }
                    ms.Stages = def.StageCount;
                    ms.EndMs = 0;
                }
                s.ExpansionsDone = 0;
                s.ExpansionEndMs = 0;
            });
            Check(G.ExpansionsOpen(), "every megaproject complete opens Expansions");
            long credits = G.ExpansionCredits();
            Check(credits == 2_000_000_000L, "Expansion 1 costs 2.0B (" + Format.Compact(credits, 1) + ")");
            _app.SetTab(Tab.Command);
            yield return Frames(3);
            hud.ScrollTo("expansion-row");
            yield return Frames(2);
            string label = hud.TextIn("expansion-start", null);
            Check(label.Contains(Format.Compact(credits, 1)) && label.Contains(Format.Duration(G.Config.ExpansionSeconds * 1000L)),
                  "the Expansion button shows its price and 6 h (\"" + label + "\")");
            G.State.Credits += 2 * credits * Units.Credits;
            yield return Frames(2);
            int level = G.StationLevel();
            long price0 = G.MarketPrice(Res.Ore);
            Check(hud.Click("expansion-start"), "Expansion 1 is started");
            Check(G.State.ExpansionEndMs > _app.NowMs, "Expansion 1 is under way");
            Advance(G.Config.ExpansionSeconds * 1000L + 1000);
            yield return Frames(3);
            long price1 = G.MarketPrice(Res.Ore);
            long want = G.Config.OrePrice * (1000 + G.MarketBonusPermille(level)) * G.SalePermilleNow(level) / 1000 / 1000;
            Check(G.State.ExpansionsDone == 1 && G.ExpansionPermilleNow() == 1000 + G.Config.ExpansionPermille, "Expansion 1 is finished (" + G.State.ExpansionsDone + ", " + G.ExpansionPermilleNow() + " permille)");
            Check(price1 > price0 && price1 == want, "ore sells 4% higher after it (" + price0 + " -> " + price1 + ", wanted " + want + ")");
            yield return Frames(2);
            CheckNoMissingKeys("after the first Expansion");
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ RunRefit (in memory)

        /// <summary>
        /// The game's state as an older save would have it, coherent with the v0.29 ceilings: station
        /// 10 (or <paramref name="station"/>), facilities at most Lv 10 with nothing under way at 10,
        /// haulers at most Lv 8 and no more than the bays at that station, no v0.31.0 field set, and
        /// two hours since it was last played.
        /// </summary>
        private GameState RefitState(string json, int rules, int saveVersion, int station)
        {
            var s = saveVersion <= 2 ? MigratedCopy(json) : JsonUtility.FromJson<GameState>(json);   // SmokeRunner.Verbs: no v0.30 field in a v0.29 save
            s.RulesVersion = rules;
            s.SaveVersion = saveVersion;
            s.StationLevel = station;
            s.StationUpgradeEndMs = 0;
            foreach (var c in s.Colonies)
                foreach (var f in c.Facilities)
                {
                    f.Level = Math.Min(f.Level, 10);
                    f.QueuedLevels = 0;
                    if (f.Level >= 10) f.UpgradeEndMs = 0;
                }
            int bays = G.Config.MaxHaulers + station / 3, haulers = 0;
            var removed = new List<int>();
            for (int i = 0; i < s.Ships.Count; i++)
            {
                var ship = s.Ships[i];
                if (ship.Role != ShipRole.Hauler) continue;
                ship.Level = Math.Min(ship.Level, 8);
                if (++haulers > bays) removed.Add(ship.Id);
            }
            s.Ships.RemoveAll(x => removed.Contains(x.Id));
            s.Routes.RemoveAll(r => removed.Contains(r.ShipId));
            s.ExpansionsDone = 0;
            s.ExpansionEndMs = 0;
            s.CommissionBoard = new List<CommissionTerms>();
            s.CommissionKindRate = new long[4];
            s.MilestoneTerms = new List<MilestoneTerm>();
            s.LadderSeenMask = 0;
            s.EraShown = 2;
            foreach (int id in new[] { Milestones.SummitId, Milestones.ZenithId, Milestones.ApexId })
            {
                s.MilestonesUnlocked.Remove(id);
                s.MilestonesClaimed.Remove(id);
            }
            s.LastSettledMs = _app.NowMs - 2 * 3600_000L;
            return s;
        }

        private IEnumerator RunRefit()
        {
            var hud = _app.Hud;
            var world = _app.World;
            bool supported = WorldView.EraLookSupported;
            hud.HoldEraCeremony = true;
            yield return LaddersBannersGone(10f);
            string json = JsonUtility.ToJson(G.State);

            // --- a v0.29 save (rules 14, save version 2) at station 10
            _app.SmokeLoadState(RefitState(json, 14, 2, 10));
            yield return Frames(3);
            var refit = _app.PendingRefit;
            Check(refit != null && _app.OfflineReport != null, "a v0.29 save is refitted after its time away is settled");
            Check(hud.OverlayText().Contains(Strings.T("hud.refit.away_note")), "the welcome-back summary says the time away was counted before the refit");
            Check(hud.Click("offline-ok"), "the welcome-back summary is closed");
            yield return Frames(3);
            Check(hud.Has("refit-card") && hud.RefitOpen, "the Refit card follows it");
            if (refit != null)
            {
                Check(refit.FromRules == 14 && refit.ToRules == G.Config.RulesVersion, "the card goes from rules 14 to " + refit.ToRules);
                Check(refit.SalePermilleAfter == 2000 && refit.SalePermilleBefore == 1000, "the station 10 save now sells for x2 (" + refit.SalePermilleBefore + " -> " + refit.SalePermilleAfter + ")");
                Check(refit.ShowBefore && refit.IncomeAfterPerSecond > refit.IncomeBeforePerSecond,
                      "its income rises (" + Format.Compact(refit.IncomeBeforePerSecond, Units.Credits) + " -> " + Format.Compact(refit.IncomeAfterPerSecond, Units.Credits) + "/s)");
                string row = Strings.F("hud.refit.income_value", Format.Compact(refit.IncomeBeforePerSecond, Units.Credits), Format.Compact(refit.IncomeAfterPerSecond, Units.Credits));
                Check(hud.TextIn("refit-income", null) == row, "the income row shows both figures (\"" + row + "\")");
                Check(hud.ShowsText(Strings.F("hud.refit.facility", refit.FacilityCapAfter, refit.FacilityCapBefore)), "the card lists the new ceilings");
            }
            CheckNoMissingKeys("on the Refit card");
            yield return CheckSceneBudget("the Refit card");
            yield return Shot("38f_refit_card");
            int flights0 = hud.EraFlights;
            Check(hud.Click("refit-continue"), "Start climbing is pressed");
            yield return Frames(3);
            Check(G.State.RulesVersion == G.Config.RulesVersion && !G.RefitDue && _app.PendingRefit == null, "the rules are this build's (" + G.State.RulesVersion + ")");
            Check(G.State.EraShown == 3 && !hud.Has("era-card"), "the Citadel Era is marked, with no era card (" + G.State.EraShown + ")");
            if (supported) Check(hud.EraFlights == flights0 + 1, "Start climbing plays the Citadel pull-back");
            else Check(world.EraDrawn == 3, "Start climbing draws the Citadel Era (no era look yet: no flight)");
            yield return PollSeconds(() => !hud.EraFlying, 6f);

            // --- a v0.30 save (rules 15, save version 3): refitted too
            _app.SmokeLoadState(RefitState(json, 15, 3, 10));
            yield return Frames(3);
            Check(_app.PendingRefit != null && _app.PendingRefit.FromRules == 15, "a v0.30 save (rules 15) is refitted too");
            if (_app.OfflineReport != null) hud.Click("offline-ok");
            yield return Frames(3);
            Check(hud.Has("refit-card") && hud.Click("refit-continue"), "its Refit card shows and continues");
            yield return Frames(2);
            Check(G.State.RulesVersion == G.Config.RulesVersion, "the v0.30 save now has this build's rules");
            yield return PollSeconds(() => !hud.EraFlying, 6f);

            // --- the same save at this build's rules: no Refit
            _app.SmokeLoadState(RefitState(json, G.Config.RulesVersion, SaveMigration.CurrentVersion, 10));
            yield return Frames(3);
            if (_app.OfflineReport != null) hud.Click("offline-ok");
            yield return Frames(3);
            Check(_app.PendingRefit == null && !hud.Has("refit-card"), "a save at this build's rules gets no Refit card");

            // --- a v0.29 save at station 7: no jump, the cheaper line
            _app.SmokeLoadState(RefitState(json, 14, 2, 7));
            yield return Frames(3);
            if (_app.OfflineReport != null) hud.Click("offline-ok");
            yield return Frames(3);
            Check(hud.Has("refit-card"), "a station 7 save gets the Refit card");
            Check(hud.ShowsText(Strings.T("hud.refit.no_jump")) && hud.Has("refit-cheaper"), "it says the income is unchanged and what is cheaper now (\"" + hud.TextIn("refit-cheaper", null) + "\")");
            Check(_app.PendingRefit != null && _app.PendingRefit.SalePermilleAfter == _app.PendingRefit.SalePermilleBefore && !_app.PendingRefit.SinksTripled,
                  "below station 10 nothing is a price hike: the sale and sink prices stay");
            yield return CheckSceneBudget("the Refit card with no jump");
            yield return Shot("38g_refit_no_jump");
            Check(hud.Click("refit-continue"), "Start climbing on the station 7 save");
            yield return PollSeconds(() => !hud.EraFlying, 6f);

            // --- a v0.28 save (save version 1, the rules note due): one card with the note, no reveal card after it
            var v1 = RefitState(json, 14, 2, 10);
            v1.SaveVersion = 1;
            v1.RulesNoteDue = true;
            bool reveals0 = hud.RevealsInSmoke;
            hud.RevealsInSmoke = true;
            try
            {
                _app.SmokeLoadState(v1);
                yield return Frames(3);
                Check(G.RulesNoteDue && _app.PendingRefit != null && _app.PendingRefit.RulesNoteMerged && !_app.PendingRefit.ShowBefore,
                      "a v0.28 save is refitted with the rules note merged, and no before figure");
                if (_app.OfflineReport != null) hud.Click("offline-ok");
                yield return Frames(3);
                Check(hud.Has("refit-card") && hud.Has("refit-rules-note") && hud.OverlayText().Contains(Strings.T("hud.rules_note.title").ToUpperInvariant()),
                      "the Refit card carries the v0.29 rules note");
                Check(!hud.Has("reveal-card"), "no rules note card of its own waits under it");
                Check(hud.Click("refit-continue"), "Start climbing on the v0.28 save");
                yield return new WaitForSecondsRealtime(1.0f);
                Check(!G.RulesNoteDue && !hud.Has("reveal-card") && !hud.RevealOpen, "the rules note is dismissed with it, and no reveal card follows");
            }
            finally
            {
                hud.RevealsInSmoke = reveals0;
            }
            yield return PollSeconds(() => !hud.EraFlying, 6f);
            CheckNoMissingKeys("after the Refit checks");
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ RunRefitFile (-smoke-refit)

        private IEnumerator RunRefitFile()
        {
            var hud = _app.Hud;
            yield return Prepare();
            _hudStart = hud.Diagnostics();
            Check(_app.LoadedFromSave, "the older save file was read (TryLoad)");
            var refit = _app.PendingRefit;
            Check(refit != null, "the save is refitted after its time away is settled");
            int from = refit != null ? refit.FromRules : 0;
            var report = _app.OfflineReport;
            Check(report != null, "the welcome-back summary is raised (" + (report != null ? Format.Duration(report.ElapsedMs) : "none") + ")");
            if (report != null)
            {
                Check(refit == null || !refit.AwayCountedBefore || hud.OverlayText().Contains(Strings.T("hud.refit.away_note")), "the summary says the time away was counted before the refit");
                Check(hud.Click("offline-ok"), "the welcome-back summary is closed");
            }
            yield return Frames(3);
            Check(hud.Has("refit-card"), "the Refit card shows for the file's save");
            CheckNoMissingKeys("on the Refit card from a file");
            yield return CheckSceneBudget("the Refit card from a file");
            yield return Shot(from >= 15 ? "38n_refit_from_v030" : "38i_refit_from_file");
            Check(hud.Click("refit-continue"), "Start climbing is pressed");
            yield return PollSeconds(() => !hud.EraFlying, 6f);
            Check(G.State.RulesVersion == G.Config.RulesVersion && !G.RefitDue, "the save has this build's rules (" + G.State.RulesVersion + ")");
            _app.Save();
            string path = Path.Combine(OutputDir, "longorbit_save_v1.json");
            var written = File.Exists(path) ? JsonUtility.FromJson<GameState>(File.ReadAllText(path)) : null;
            Check(written != null && written.RulesVersion == G.Config.RulesVersion && written.SaveVersion == SaveMigration.CurrentVersion,
                  "the save written has rules " + G.Config.RulesVersion + " and save version " + SaveMigration.CurrentVersion
                  + " (" + (written != null ? written.RulesVersion + ", " + written.SaveVersion : "no file") + ")");
            CheckNoMissingKeys("after the refit from a file");
            _hudEnd = hud.Diagnostics();
            _summary = "refitted a rules " + from + " save after " + (report != null ? Format.Duration(report.ElapsedMs) : "?") + " away";
        }
    }
}
