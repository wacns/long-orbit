using System;
using System.Collections;
using System.Globalization;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.29.1 "Hands on", in the full run right after RunFeelRewards, on the fixed-seed late game:
    /// - the device tiering's chooser on made-up devices (pure), and no frame-time check in a scripted run;
    /// - a breakpoint reached in play (an Extractor bought to Lv 5 with a test grant and finished by
    ///   GameApp's own settlement): the breakpoint banner names it, its own sound plays, the line is
    ///   not also a toast, the flash and the ring pulse in the world are counted; then the same
    ///   report in Calm mode: the banner, the reward sound, no flash and no pulse;
    /// - the Upgrades view on the Colonies tab: one row per built facility and per hauler, and a
    ///   buy from a row that raises the level without moving the list;
    /// - the Fleet tab keeping its scroll offset and its button elements when a Max quote changes
    ///   under the thumb.
    /// Every change to the game (test grants, levels, haulers, the clock) is undone by putting back
    /// a snapshot of the state taken first (the save path: JsonUtility, then Game.FromState), checked
    /// field for field with StateFingerprint; the tab, the view, the buy amount, the Colonies segment,
    /// Calm mode and Reduced motion are put back too. So RunArtShots and RunStoryCards after it see
    /// the game they always did.
    ///
    /// The short tap on the hold-to-launch control (step 5) is checked in RunLaunch (SmokeRunner.Buy),
    /// where the starting hauler still waits for its first launch.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>The Fleet sheet is scrolled this far before a Max quote changes under it.</summary>
        private const float HandsOnScroll = 300f;

        private IEnumerator RunHandsOn()
        {
            var hud = _app.Hud;
            _app.SetTab(Tab.Map);
            yield return Frames(2);
            yield return HandsOnBannersGone(10f);   // the breakpoint banner must be the only one at first

            // --- the snapshot every later check is restored from
            int system0 = _app.ViewSystem;
            long offset0 = _app.DebugOffsetMs, wall0 = HandsOnWallMs();
            bool calm0 = Settings.CalmMode, motion0 = Settings.ReducedMotion;
            // The snapshot is the save (JsonUtility, as GameApp.Save writes it), so it is compared as
            // the save path reads it back; the live state is fingerprinted too, to say if they differ.
            string json = JsonUtility.ToJson(G.State);
            string printLive = StateFingerprint.Of(G.State);
            var saved = JsonUtility.FromJson<GameState>(json);
            string print0 = saved != null ? StateFingerprint.Of(saved) : "";
            bool segmentSwitched = false;
            TakeSettings();   // Reduced motion is put back by Finish too, should the run stop in here

            try
            {
                // The flash and the ring pulse are what is checked: neither shows in Calm mode or with Reduced motion.
                Settings.CalmMode = false;
                Settings.ReducedMotion = false;

                HandsOnQualityTiers();                                            // step 4
                yield return HandsOnBreakpoint();                                 // step 1
                var upgrades = new bool[1];
                yield return HandsOnUpgradesView(upgrades);                       // step 2
                segmentSwitched = upgrades[0];
                yield return HandsOnSheetScroll();                                // step 3
            }
            finally
            {
                WorldView.FeelInSmoke = false;
                Settings.CalmMode = calm0;
                RestoreSettings();
            }
            Check(Settings.CalmMode == calm0 && Settings.ReducedMotion == motion0, "Calm mode and Reduced motion are back as they were after the v0.29.1 checks");

            // --- put everything back: the Colonies segment, the view, then the game and its clock
            if (segmentSwitched)
            {
                _app.SetTab(Tab.Colonies);
                yield return Frames(2);
                Check(hud.Click("colonies-seg-list") && !hud.UpgradesViewShown, "the Colonies tab is back on its Colonies segment");
            }
            yield return HandsOnBannersGone(10f);
            if (_app.GalaxyOpen) _app.CloseGalaxy();
            if (_app.FocusedBody >= 0) _app.BackToSystem();
            if (_app.ViewSystem != system0) _app.SwitchSystem(system0);
            _app.SetTab(Tab.Map);
            yield return Frames(2);

            var state = JsonUtility.FromJson<GameState>(json);
            var game = state != null ? Game.FromState(GameConfig.CreateDefault(), state) : null;
            string print1 = game != null ? StateFingerprint.Of(game.State) : "";
            // The clock goes back to the moment of the snapshot: the checks above take no game time.
            bool restored = game != null && _app.RestoreGameForSmoke(game, offset0 - (HandsOnWallMs() - wall0));
            Check(restored, "the game from before the v0.29.1 checks is put back");
            Check(print1.Length > 0 && print1 == print0, "the game put back is field for field the saved snapshot (" + HandsOnFirstDifference(print0, print1)
                  + (printLive == print0 ? "; the saved snapshot is also field for field the live state it was taken from)"
                                         : "; the live state before the save round trip differs from it, " + HandsOnFirstDifference(printLive, print0) + ")"));
            // Toasts of the checks above have gone (3.2 s) before the next screenshots.
            yield return new WaitForSecondsRealtime(3.5f);
            CheckNoMissingKeys("after the v0.29.1 checks");
        }

        // ------------------------------------------------------------------ step 4: device tiering

        private void HandsOnQualityTiers()
        {
            Check(Settings.ChooseQuality(3072, 2048, "Mali-G52") == GraphicsQuality.Low, "a 3 GB phone with a Mali-G52 starts on Low graphics");
            Check(Settings.ChooseQuality(8192, 4096, "Adreno (TM) 740") == GraphicsQuality.High, "an 8 GB phone with an Adreno 740 starts on High graphics");
            Check(Settings.ChooseQuality(8192, 512, "Adreno (TM) 740") == GraphicsQuality.Low
                  && Settings.ChooseQuality(8192, 4096, "ARM Mali-G51 MP4") == GraphicsQuality.Low
                  && Settings.ChooseQuality(8192, 4096, "powervr ge8320") == GraphicsQuality.Low,
                  "little graphics memory or a GPU on the list (any case) starts on Low");
            Check(Settings.ChooseQuality(0, 0, "Apple A15 GPU") == GraphicsQuality.High, "sizes a platform does not report do not count as small");
            Check(Settings.ChooseQuality(3790, 0, "Apple A14 GPU") == GraphicsQuality.High && Settings.ChooseQuality(3650, 2048, "Adreno (TM) 650") == GraphicsQuality.High
                  && Settings.ChooseQuality(2850, 2048, "Adreno (TM) 650") == GraphicsQuality.Low,
                  "a 4 GB phone (reporting about 3650-3790 MB) starts on High, a 3 GB one (about 2850 MB) on Low");
            var frames = new float[] { 0.05f, 0.03f, 0.06f, 0.045f, 0.2f };
            Check(Mathf.Abs(Settings.Median(frames, frames.Length) - 0.05f) < 1e-6f, "the frame check takes the median, so a single hitch does not decide it");
            Check(Settings.ShouldAutoLow(0.05f, GraphicsQuality.High, false) && !Settings.ShouldAutoLow(0.035f, GraphicsQuality.High, false)
                  && !Settings.ShouldAutoLow(0.05f, GraphicsQuality.Low, false) && !Settings.ShouldAutoLow(0.05f, GraphicsQuality.High, true),
                  "slow frames switch High to Low only above 40 ms, and only once");
            Check(_app.QualityWatchMedian == 0f, "the frame-time check never runs in a scripted run (the quality stays explicit)");
        }

        // ------------------------------------------------------------------ step 1: a breakpoint lands as a moment

        private IEnumerator HandsOnBreakpoint()
        {
            var hud = _app.Hud;
            var world = _app.World;
            Colony colony;
            Facility f;
            string found = HandsOnExtractor(out colony, out f);
            Check(f != null, "an Extractor below its first breakpoint for the breakpoint moment (" + found + ")");
            if (f == null) yield break;
            int colonyId = colony.Id, slot = f.Slot, body = colony.BodyId;
            int from = G.FacilityLevelPaid(colonyId, slot), bp = G.NextFacilityBreakpoint(FacilityType.Extractor, from);
            Check(bp == 5, "the Extractor's next breakpoint is Lv 5 (" + bp + ")");
            if (bp <= from) yield break;

            // TEST GRANT (in memory, restored afterwards): twice the price of the levels to Lv 5.
            var quote = G.QuoteFacilityUpgrade(colonyId, slot, bp - from);
            G.State.Credits += 2 * quote.Credits * Units.Credits;
            G.State.Station.Alloy += 2 * quote.Alloy * Units.Alloy;
            Check(G.UpgradeFacilityTo(colonyId, slot, bp, _app.NowMs) == Err.Ok, "the Extractor on " + G.BodyName(body) + " is bought from Lv " + from + " to Lv " + bp);
            for (int guard = 0; guard < 12 && f.Level < bp - 1 && f.UpgradeEndMs > 0; guard++) Advance(f.UpgradeEndMs - _app.NowMs + 1000);
            Check(f.Level == bp - 1 && f.UpgradeEndMs > _app.NowMs, "its last level before the breakpoint is under way (Lv " + f.Level + ")");
            if (f.Level != bp - 1 || f.UpgradeEndMs <= _app.NowMs) yield break;

            // Its close-up, where the ring pulse goes out from the site.
            yield return UiViewSystemOf(body);
            _app.FocusBody(body);
            yield return new WaitForSecondsRealtime(1.3f);
            long left = f.UpgradeEndMs - _app.NowMs;
            if (left > 1500) Advance(left - 1200);   // to just before it (settled here, nothing announced)

            int flash0 = hud.BreakpointFlashCount, pulse0 = world.BreakpointPulseCount, sound0 = AudioDirector.RequestCount(Sfx.Breakpoint);
            int announced0 = _app.AnnounceCount;
            long income0 = hud.StripIncomePerSecond;
            WorldView.FeelInSmoke = true;   // the pulse is drawn for the screenshot
            // Over the end of the build without settling: GameApp's own settlement finishes it and announces it.
            _app.DebugOffsetMs += f.UpgradeEndMs - _app.NowMs + 1500;
            // The sound, flash and income roll come with the banner (review fix): the sound is read in the
            // frame the banner shows, where it was asked for. The banner may queue behind a milestone
            // banner (about 4.5 s), so the wait is 8 s.
            Sfx? sound = null;
            for (float until = Time.realtimeSinceStartup + 8f; Time.realtimeSinceStartup < until; )
            {
                if (hud.BreakpointBannerShown)
                {
                    sound = AudioDirector.LastFx;
                    break;
                }
                yield return null;
            }
            string name = Strings.BreakpointName(FacilityType.Extractor, bp).ToUpperInvariant();
            string text = hud.BreakpointBannerText;
            string line = Strings.BreakpointReached(FacilityType.Extractor, bp, G.BodyName(body));
            Check(f.Level == bp && _app.AnnounceCount > announced0, "the Extractor reached Lv " + bp + " in GameApp's own settlement (Lv " + f.Level + ")");
            Check(hud.BreakpointBannerShown && hud.Has("breakpoint-banner"), "a breakpoint reached in play shows the breakpoint banner");
            Check(text != null && text.Contains(name), "the banner names the breakpoint in capitals (\"" + (text ?? "none") + "\" has " + name + ")");
            Check(sound == Sfx.Breakpoint && AudioDirector.RequestCount(Sfx.Breakpoint) > sound0, "the breakpoint plays its own sound (last sound " + (sound.HasValue ? sound.Value.ToString() : "none") + ")");
            Check(hud.BreakpointFlashCount > flash0, "the breakpoint flashes the screen (" + (hud.BreakpointFlashCount - flash0) + ")");
            Check(world.BreakpointPulseCount > pulse0, "a ring pulse goes out from the Extractor's site (" + (world.BreakpointPulseCount - pulse0) + ")");
            // The income roll starts with the banner when the readout's figure rises (the roll is
            // skipped when old and new read the same, "+1.2K" and "+1.2K").
            long income1 = hud.StripIncomePerSecond;
            if (income0 >= 0 && income1 > income0
                && !string.Equals(Format.Compact(income0, Units.Credits), Format.Compact(income1, Units.Credits), StringComparison.Ordinal))
                Check(hud.IncomeRollShown, "the income under Credits rolls from the old rate to the new one (" + Format.Compact(income0, Units.Credits) + " -> " + Format.Compact(income1, Units.Credits) + ")");
            else Check(true, "the income roll is not checked here: the readout's figure does not rise (" + income0 + " -> " + income1 + ")");
            // Minor 21: the site label takes the breakpoint's name.
            Check(WorldView.SiteFacilityName(G, f) == Strings.BreakpointName(FacilityType.Extractor, bp),
                  "the Extractor's site label is named after its breakpoint (\"" + WorldView.SiteFacilityName(G, f) + "\")");
            yield return Frames(2);
            Check(!hud.ToastShows(line), "the breakpoint is not also a toast line");
            Check(hud.LayoutFits(), "the HUD fits with the breakpoint banner up (" + hud.LayoutSummary() + ")");
            CheckNoMissingKeys("with the breakpoint banner");
            yield return CheckSceneBudget("colony close-up with the breakpoint banner and pulse");
            yield return Shot("35a_breakpoint_banner");
            WorldView.FeelInSmoke = false;

            // --- the same breakpoint in Calm mode: still the banner, but the reward sound (softer), no flash and no pulse
            for (float until = Time.realtimeSinceStartup + 8f; hud.BreakpointBannerShown && Time.realtimeSinceStartup < until; ) yield return null;
            Check(!hud.BreakpointBannerShown, "the breakpoint banner goes by itself");
            // A milestone the same settlement reached waits in the queue behind it: let it go first.
            yield return HandsOnBannersGone(10f);
            Settings.CalmMode = true;
            int flash1 = hud.BreakpointFlashCount, pulse1 = world.BreakpointPulseCount, reward1 = AudioDirector.RequestCount(Sfx.Reward);
            int haptics1 = Haptics.Requests;
            var report = new SettleReport();
            report.Completed.Add(line);
            report.Breakpoints.Add(line);
            _app.Announce(report);
            // The sound comes with the banner: read in the frame it shows.
            Sfx? calmSound = null;
            for (float until = Time.realtimeSinceStartup + 6f; Time.realtimeSinceStartup < until; )
            {
                if (hud.BreakpointBannerShown)
                {
                    calmSound = AudioDirector.LastFx;
                    break;
                }
                yield return null;
            }
            string calmText = hud.BreakpointBannerText;
            Check(hud.BreakpointBannerShown && calmText != null && calmText.Contains(name), "in Calm mode a breakpoint still gets its banner");
            Check(hud.BreakpointFlashCount == flash1, "in Calm mode the breakpoint does not flash the screen");
            Check(world.BreakpointPulseCount == pulse1, "in Calm mode no ring pulse goes out in the world");
            Check(calmSound == Sfx.Reward && AudioDirector.RequestCount(Sfx.Reward) > reward1,
                  "in Calm mode the breakpoint plays the reward sound (at half volume) instead of its own (last sound " + (calmSound.HasValue ? calmSound.Value.ToString() : "none") + ")");
            // v0.30.0 review: the breakpoint's firm vibration comes with its banner and sound (counted;
            // Calm mode and the scripted run keep the phone still).
            Check(Haptics.Requests > haptics1, "the breakpoint banner asks for a firm vibration as it shows (" + (Haptics.Requests - haptics1) + ")");
            yield return Frames(2);
            Check(!hud.ToastShows(line), "in Calm mode the breakpoint is not a toast line either");
            Settings.CalmMode = false;
            yield return HandsOnBannersGone(10f);
            _app.BackToSystem();
            yield return Frames(2);
        }

        /// <summary>
        /// A built Extractor below Lv 5 with nothing under way or queued, in the home system first. If
        /// there is none, one is built on a free surface site (test grant). Says which, for the check.
        /// </summary>
        private string HandsOnExtractor(out Colony colony, out Facility facility)
        {
            colony = null;
            facility = null;
            for (int pass = 0; pass < 2 && facility == null; pass++)
                foreach (var c in G.State.Colonies)
                {
                    if (facility != null) break;
                    if ((WorldGenerator.SystemOf(c.BodyId) == 0) != (pass == 0)) continue;
                    foreach (var f in c.Facilities)
                        if (f.Type == FacilityType.Extractor && f.Level >= 1 && f.Level < 5 && f.UpgradeEndMs == 0 && f.QueuedLevels == 0)
                        {
                            colony = c;
                            facility = f;
                            break;
                        }
                }
            if (facility != null) return "Lv " + facility.Level + " on " + G.BodyName(colony.BodyId);

            // None: build one (TEST GRANT, in memory) on a free surface site, home system first.
            for (int pass = 0; pass < 2 && facility == null; pass++)
                foreach (var c in G.State.Colonies)
                {
                    if (facility != null) break;
                    if ((WorldGenerator.SystemOf(c.BodyId) == 0) != (pass == 0) || G.IsOrbitalColony(c)) continue;
                    int open = G.UnlockedSlots(c);
                    for (int s = 0; s < open; s++)
                    {
                        if (G.FindFacility(c, s) != null) continue;
                        G.State.Credits += 1_000_000L * Units.Credits;
                        G.State.Station.Alloy += 1000L * Units.Alloy;
                        if (G.Build(c.Id, s, FacilityType.Extractor, _app.NowMs) != Err.Ok) break;
                        var built = G.FindFacility(c, s);
                        if (built != null && built.UpgradeEndMs > 0) Advance(built.UpgradeEndMs - _app.NowMs + 1000);
                        if (built != null && built.Level >= 1)
                        {
                            colony = c;
                            facility = built;
                        }
                        break;
                    }
                }
            return facility != null ? "built on " + G.BodyName(colony.BodyId) + " for this check" : "none found, and none could be built";
        }

        // ------------------------------------------------------------------ step 2: the Upgrades view

        /// <summary>Opens the Upgrades view and buys from a row. <paramref name="switched"/>[0] says whether the segment was switched here.</summary>
        private IEnumerator HandsOnUpgradesView(bool[] switched)
        {
            var hud = _app.Hud;
            // Before the tab opens: the badge shows exactly the HUD's count, or is absent at 0. It is
            // counted twice a second while income runs, so the two are compared over a short while.
            if (_app.Tab != Tab.Colonies)
            {
                int badge = -1;
                string badgeText = null;
                bool same = false;
                for (float until = Time.realtimeSinceStartup + 2f; !same && Time.realtimeSinceStartup < until; )
                {
                    yield return null;
                    badge = hud.UpgradeBadgeCount;
                    badgeText = hud.TextIn("tab-badge-colonies", null);
                    same = badge > 0 ? badgeText == Math.Min(99, badge).ToString(CultureInfo.InvariantCulture) : !hud.Has("tab-badge-colonies");
                }
                Check(same, "the Colonies badge shows the upgrades that add income now (" + badge + ", badge \"" + badgeText + "\")");
            }
            Check(hud.Click("tab-colonies"), "the Colonies tab opens for the Upgrades view");
            yield return Frames(2);
            Check(hud.Has("colonies-seg-list") && hud.Has("colonies-seg-upgrades"), "the Colonies tab has its Colonies and Upgrades segments");
            if (!hud.UpgradesViewShown)
            {
                switched[0] = hud.Click("colonies-seg-upgrades");
                yield return Frames(2);
            }
            Check(hud.UpgradesViewShown, "the Upgrades view is open on the Colonies tab");
            // The tab's badge is a nudge: seen once the tab is open (it is counted twice a second).
            yield return new WaitForSecondsRealtime(0.6f);
            Check(hud.UpgradeBadgeCount == 0 && !hud.Has("tab-badge-colonies"), "the Colonies badge clears while its tab is open (" + hud.UpgradeBadgeCount + ")");
            int facilities = 0, haulers = 0;
            foreach (var c in G.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Level >= 1) facilities++;
            foreach (var s in G.State.Ships) if (s.Role == ShipRole.Hauler) haulers++;
            Check(hud.UpgradeRowCount == facilities + haulers, "the Upgrades view lists every built facility and hauler (" + hud.UpgradeRowCount + " rows for "
                  + facilities + " facilities and " + haulers + " haulers)");
            Check(hud.Click("buy-amount-1"), "x1 can be chosen in the Upgrades view");
            yield return Frames(2);

            // The top row that can still be bought (rows at the top level sort last).
            int row = -1, colonyId = -1, slot = -1, shipId = -1;
            string key = null;
            Game.BuyQuote quote = default(Game.BuyQuote);
            for (int i = 0; i < hud.UpgradeRowCount && row < 0; i++)
            {
                string k = hud.UpgradeRowKey(i);
                int c, s, h;
                if (!HandsOnParseRow(k, out c, out s, out h)) continue;
                var q = h >= 0 ? G.QuoteHaulerUpgrade(h, 1) : G.QuoteFacilityUpgrade(c, s, 1);
                if (q.Levels <= 0) continue;
                row = i; key = k; colonyId = c; slot = s; shipId = h; quote = q;
            }
            Check(row == 0, "the top row of the Upgrades view can be bought (" + (key ?? "no row") + ", row " + row + ")");
            if (row < 0) yield break;
            int level0 = HandsOnRowLevel(colonyId, slot, shipId);
            // TEST GRANT (in memory, restored afterwards): twice the row's x1 price.
            G.State.Credits += 2 * quote.Credits * Units.Credits;
            G.State.Station.Alloy += 2 * quote.Alloy * Units.Alloy;
            yield return Frames(2);
            hud.SheetScrollOffset = new Vector2(0f, 120f);
            yield return Frames(2);
            Vector2 offset = hud.SheetScrollOffset;
            Check(hud.Click("upgrade-buy-" + row), "the row's Buy button buys (" + key + ")");
            yield return Frames(2);
            int level1 = HandsOnRowLevel(colonyId, slot, shipId);
            Check(level1 == level0 + 1, "one tap in the Upgrades view raises the level (" + key + ": Lv " + level0 + " -> " + level1 + ")");
            Vector2 after = hud.SheetScrollOffset;
            Check(Mathf.Abs(after.y - offset.y) <= 2f, "the Upgrades list keeps its scroll after the buy (" + HandsOnPx(offset.y) + " -> " + HandsOnPx(after.y) + " px"
                  + (offset.y < 1f ? "; the list does not scroll here" : "") + ")");

            // Audit 11: with no ore in stock and a colony mining, the Ore slot shows how fast it is mined
            // (the HUD's rule: any colony's planned ExtractRate above 0; "+N/min" when "+N/s" would read 0).
            bool mining = false;
            if (G.Plan != null)
                foreach (var c in G.State.Colonies)
                {
                    var p = G.Plan.FindColony(c.Id);
                    if (p != null && p.ExtractRate > 0) mining = true;
                }
            if (G.State.Station.Ore == 0 && mining)
            {
                string ore = hud.TextIn("res-val-ore", null);
                Check(ore.StartsWith("+", StringComparison.Ordinal) && (ore.EndsWith("/s", StringComparison.Ordinal) || ore.EndsWith("/min", StringComparison.Ordinal)),
                      "with no ore in stock the Ore slot shows the mined rate (\"" + ore + "\")");
            }
            else Check(true, "the Ore slot's mined rate is not checked here: the station holds ore or nothing mines");
            CheckNoMissingKeys("in the Upgrades view");
            yield return CheckSceneBudget("system view with the Upgrades view");
            yield return Shot("35b_upgrades_view");

            // A facility level bought here is built now, so no job finishes during the next step.
            if (shipId < 0)
            {
                var col = G.FindColony(colonyId);
                var f = col != null ? G.FindFacility(col, slot) : null;
                for (int guard = 0; guard < 12 && f != null && f.UpgradeEndMs > 0; guard++) Advance(f.UpgradeEndMs - _app.NowMs + 1000);
            }
        }

        /// <summary>"f:{colonyId}:{slot}" or "h:{shipId}"; the unused ids are -1.</summary>
        private static bool HandsOnParseRow(string key, out int colonyId, out int slot, out int shipId)
        {
            colonyId = slot = shipId = -1;
            if (string.IsNullOrEmpty(key)) return false;
            string[] parts = key.Split(':');
            var inv = CultureInfo.InvariantCulture;
            if (parts.Length == 3 && parts[0] == "f")
                return int.TryParse(parts[1], NumberStyles.Integer, inv, out colonyId) && int.TryParse(parts[2], NumberStyles.Integer, inv, out slot);
            if (parts.Length == 2 && parts[0] == "h")
                return int.TryParse(parts[1], NumberStyles.Integer, inv, out shipId);
            return false;
        }

        /// <summary>A row's level: the facility's level paid for (queued levels included), or the hauler's level.</summary>
        private int HandsOnRowLevel(int colonyId, int slot, int shipId)
        {
            if (shipId >= 0)
            {
                var ship = G.FindShip(shipId);
                return ship != null ? ship.Level : -1;
            }
            return G.FacilityLevelPaid(colonyId, slot);
        }

        // ------------------------------------------------------------------ step 3: the sheet keeps its scroll

        private IEnumerator HandsOnSheetScroll()
        {
            var hud = _app.Hud;
            Check(hud.Click("tab-fleet"), "the Fleet tab opens for the scroll check");
            yield return Frames(2);
            // TEST GRANT (in memory, restored afterwards): haulers up to four.
            for (int guard = 0; guard < 6 && G.CountHaulers() < 4 && G.CountHaulers() < G.MaxHaulers(); guard++)
            {
                int owned = G.CountHaulers();
                G.State.Credits += 2 * G.Config.HaulerBuyCredits(owned) * Units.Credits;
                G.State.Station.Alloy += 2 * G.Config.HaulerBuyAlloy(owned) * Units.Alloy;
                if (G.BuyHauler(_app.NowMs) != Err.Ok) break;
            }
            _app.StructureVersion++;
            yield return Frames(2);
            Check(G.CountHaulers() >= 4, "the Fleet tab has at least four haulers (" + G.CountHaulers() + ")");

            // The lowest hauler on the sheet that is at least two levels below its breakpoint.
            Ship pick = null;
            int number = 0, n = 0, bp = 0;
            var waiting = G.LaunchableHauler();
            foreach (var s in G.State.Ships)
            {
                if (s.Role != ShipRole.Hauler) continue;
                n++;
                if (waiting != null && waiting.Id == s.Id) continue;
                int next = G.NextHaulerBreakpoint(s.Level);
                if (next > 0 && next - s.Level >= 2) { pick = s; number = n; bp = next; }
            }
            Check(pick != null, "a hauler two or more levels below its breakpoint for the scroll check");
            if (pick == null) yield break;
            string haulerLadder = hud.HaulerLadderText(pick.Id);
            Check(haulerLadder != null && hud.ShowsText(haulerLadder), "hauler " + number + "'s card shows its ladder (\"" + (haulerLadder ?? "none") + "\")");
            string name = "hauler-upgrade-" + number.ToString(CultureInfo.InvariantCulture);
            Check(hud.Click("buy-amount-max"), "Max can be chosen on the Fleet tab");
            yield return Frames(2);

            // The game clock is held from here, so no job finishes (GameApp rebuilds the HUD for a
            // finished job) and no income moves the quote but the grant below.
            Advance(0);
            long at = G.State.LastSettledMs + 50;
            HandsOnHoldClock(at);
            var one = G.QuoteHaulerUpgrade(pick.Id, 1);
            var all = G.QuoteHaulerUpgrade(pick.Id, bp - pick.Level);
            // TEST GRANT (in memory): just enough credits for one level, alloy for all of them.
            G.State.Credits = one.Credits * Units.Credits;
            G.State.Station.Alloy = Math.Max(G.State.Station.Alloy, 2 * (all.Alloy + 1) * Units.Alloy);
            for (int i = 0; i < 3; i++) { yield return null; HandsOnHoldClock(at); }
            hud.SheetScrollOffset = new Vector2(0f, HandsOnScroll);
            for (int i = 0; i < 2; i++) { yield return null; HandsOnHoldClock(at); }

            var before = G.QuoteHaulerBuy(pick.Id, BuyAmount.Max);
            string titleBefore = hud.HaulerBuyTitle(pick.Level, before);
            VisualElement e = hud.Element(name);
            Vector2 offset0 = hud.SheetScrollOffset;
            int announced0 = _app.AnnounceCount, structure0 = _app.StructureVersion;
            Check(e != null && hud.TextIn(name, null).Contains(titleBefore), "hauler " + number + "'s Max buys one level before the grant (" + titleBefore + ")");

            // The grant: Max now reaches the breakpoint, so the quote changes under the thumb.
            G.State.Credits = all.Credits * Units.Credits;
            for (int i = 0; i < 2; i++) { yield return null; HandsOnHoldClock(at); }
            var after = G.QuoteHaulerBuy(pick.Id, BuyAmount.Max);
            string titleAfter = hud.HaulerBuyTitle(pick.Level, after);
            Vector2 offset1 = hud.SheetScrollOffset;
            VisualElement e1 = hud.Element(name);
            Check(before.Levels == 1 && after.Levels == bp - pick.Level, "the grant changes hauler " + number + "'s Max quote (" + before.Levels + " -> " + after.Levels + " levels)");
            Check(_app.AnnounceCount == announced0, "no job finished while the quote changed (the clock was held)");
            Check(e1 != null && hud.TextIn(name, null).Contains(titleAfter), "the button now says " + titleAfter);
            Check(Mathf.Abs(offset1.y - HandsOnScroll) <= 2f, "the Fleet sheet keeps its scroll when a quote changes (" + HandsOnPx(offset0.y) + " -> " + HandsOnPx(offset1.y)
                  + " px, wanted " + HandsOnPx(HandsOnScroll) + ")");
            Check(e != null && ReferenceEquals(e1, e) && e.panel != null, "the upgrade button is updated in place, not rebuilt (structure version " + structure0 + " -> " + _app.StructureVersion + ")");

            // Let the clock run again, from where it was held, and put x1 back.
            HandsOnHoldClock(at);
            Check(hud.Click("buy-amount-1"), "x1 is chosen again on the Fleet tab");
            yield return Frames(2);
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Waits until neither a breakpoint nor a milestone banner is up (the banners queue one at a time), at most <paramref name="seconds"/>.</summary>
        private IEnumerator HandsOnBannersGone(float seconds)
        {
            var hud = _app.Hud;
            for (float until = Time.realtimeSinceStartup + seconds; (hud.BreakpointBannerShown || hud.BannerShown) && Time.realtimeSinceStartup < until; ) yield return null;
        }

        /// <summary>The device clock in Unix milliseconds (GameApp.NowMs without the scripted offset).</summary>
        private static long HandsOnWallMs() { return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); }

        /// <summary>Sets the scripted clock offset so the game clock reads <paramref name="atMs"/> now; called every frame, it holds the clock there.</summary>
        private void HandsOnHoldClock(long atMs) { _app.DebugOffsetMs = atMs - HandsOnWallMs(); }

        private static string HandsOnPx(float v) { return v.ToString("0", CultureInfo.InvariantCulture); }

        /// <summary>Where two fingerprints first differ, with a little of each around it; "same" when they match.</summary>
        private static string HandsOnFirstDifference(string a, string b)
        {
            if (a == b) return "same, " + a.Length + " characters";
            a = a ?? "";
            b = b ?? "";
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
            int from = Math.Max(0, i - 60);
            return "first difference at " + i + ": before \"" + a.Substring(from, Math.Min(a.Length - from, 120)) + "\", after \"" + b.Substring(from, Math.Min(b.Length - from, 120)) + "\"";
        }
    }
}
