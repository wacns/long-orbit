using System.Collections;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.29.0, the opening's controls, in the full run right after the Extractor is built:
    /// - RunLaunch: the starting hauler waits for its first launch with the autopilot counting down;
    ///   its card shows only the launch; the guide points at the hold control; a short press does
    ///   not launch and says to keep holding; a full hold launches it (ore, colony to station) with
    ///   a toast; the route editor still opens and closes, and the first deliveries are sold;
    /// - RunBuyAmounts: x1 / Next / Max switch what the facility and hauler upgrade buttons buy;
    ///   Next aims at the next breakpoint and never buys part of its levels; Max buys several
    ///   levels at once, never past the next breakpoint, and the ones after the first wait in the
    ///   queue; the hauler's Next aims at its breakpoint; the Fleet tab fits at Larger text;
    /// - RunTapLaunch: on the fresh game RunStoryOpening leaves, the one-tap "Launch now", then
    ///   Max on that hauler buying it to its breakpoint, which says so.
    /// </summary>
    public sealed partial class SmokeRunner
    {
        /// <summary>The Fleet tab is open (the caller pressed it). Ends on the Fleet tab.</summary>
        private IEnumerator RunLaunch()
        {
            var hud = _app.Hud;
            yield return Frames(2);

            // --- the hauler waits on the pad, the autopilot counts down
            var waiting = G.LaunchableHauler();
            long left = G.AutopilotAtMs - _app.NowMs;
            Check(waiting != null && G.FindRouteByShip(waiting.Id) == null && G.State.Routes.Count == 0,
                  "the starting hauler waits for its first launch (" + (waiting != null ? "ship " + waiting.Id : "none") + ")");
            Check(G.AutopilotAtMs > 0 && left > 0, "the autopilot countdown is running (" + Format.Duration(left) + " left)");
            Check(hud.Has("hauler-launch-1") && hud.ShowsText(Strings.T("hud.launch.hold")) && hud.ShowsText(Strings.T("hud.launch.waiting")),
                  "the hauler card has the hold-to-launch control");
            Check(hud.ButtonReady("hauler-launch-tap-1") && hud.ShowsText(Strings.T("hud.launch.tap")), "the one-tap launch is a real button under it");
            // v0.29.0 review: one thing to do while it waits, so no route editor, upgrade, buy amounts or warning beside it.
            Check(!hud.Has("route-edit-1") && !hud.Has("hauler-upgrade-1") && !hud.Has("buy-amount-1") && !hud.ShowsText(Strings.T("hud.fleet.no_route")),
                  "the waiting hauler's card shows only the launch");
            bool countdown = false;
            for (long d = -2000; d <= 2000 && !countdown; d += 1000)
                countdown = hud.ShowsText(Strings.F("hud.launch.autopilot_in", Format.Duration(G.AutopilotAtMs - _app.NowMs + d)));
            Check(countdown, "the card shows the autopilot countdown");
            var guide = hud.GuideNow;
            Check(guide.Kind == GuideKind.Button && guide.Button == "hauler-launch-1" && hud.GuideHighlights("hauler-launch-1"),
                  "the guide highlights the launch control (" + guide + ")");
            Check(guide.Hint == Strings.T("guide.launch.hold"), "the guide's hint names the hold (\"" + guide.Hint + "\")");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys on the waiting hauler's card" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return Shot("08a_launch_ready");

            // --- a quick tap on the hold control does not launch, and says why (v0.29.1: a 0.1 s tap, and the hint names the tap alternative)
            int routes0 = G.State.Routes.Count;
            Check(!hud.PressHoldFor("hauler-launch-1", 0.1f) && G.LaunchableHauler() != null && G.State.Routes.Count == routes0,
                  "a 0.1 s tap on the hold control does not launch: no route is added");
            yield return Frames(2);
            Check(hud.KeepHoldingShown && hud.ShowsText(Strings.T("hud.launch.keep_holding_tap")), "a press too short says to keep holding, or to tap Launch now");

            // --- hold to launch (the autopilot must not have done it meanwhile, or the hold proves nothing)
            Check(G.LaunchableHauler() != null && G.State.Routes.Count == 0, "the hauler still waits for the player after the shot");
            Check(hud.HoldButton("hauler-launch-1"), "holding the launch control launches the hauler");
            var route = G.State.Routes.Count == 1 ? G.State.Routes[0] : null;
            var colony = G.State.Colonies.Count > 0 ? G.State.Colonies[0] : null;
            Check(route != null && colony != null && route.FromLoc == colony.Id && route.ToLoc == 0 && route.Resource == Res.Ore,
                  "the launch flies ore from the outpost to the station (" + G.State.Routes.Count + " route)");
            Check(G.LaunchableHauler() == null && G.AutopilotAtMs == 0, "the launch clears the waiting hauler and the autopilot countdown");
            yield return Frames(2);
            Check(!hud.Has("hauler-launch-1") && !hud.Has("hauler-launch-tap-1"), "the launch control is gone once the hauler flies");
            Check(!hud.HoldButton("hauler-launch-1"), "there is nothing left to hold");
            Check(hud.ShowsText(Strings.T("hud.launch.done")), "the player's launch is celebrated with a toast");
            yield return Shot("08b_launch");

            // --- the route editor is still there to change the route
            Check(hud.Click("route-edit-1"), "route editor opens");
            yield return Shot("08_route_editor");
            Check(hud.Click("route-cancel"), "Cancel closes the route editor");
            Check(G.State.Routes.Count == 1, "route exists");
            Advance(150_000);
            yield return Shot("09_fleet_running");
            Check(G.State.Stats.OreDelivered > 0, "ore reached the station");
            Check(G.State.Credits > 0, "delivered ore was sold");
        }

        /// <summary>
        /// The buy amounts on the Extractor of <paramref name="body"/>'s colony (slot 1: the scripted
        /// loop later upgrades slot 0 by itself) and on the first hauler. Ends on the Fleet tab with x1
        /// selected and no site selected.
        /// </summary>
        private IEnumerator RunBuyAmounts(int body)
        {
            var hud = _app.Hud;
            var colony = G.FindColonyOnBody(body);
            const int slot = 1;
            var f = colony != null ? G.FindFacility(colony, slot) : null;
            Check(f != null && f.Level > 0, "the outpost's Extractor is built for the buy amounts");
            if (f == null) yield break;
            int colonyId = colony.Id;
            var def = G.Config.Facilities[f.Type];

            _app.FocusBody(body);
            _app.SelectSlot(slot);
            yield return Frames(2);
            Check(hud.ButtonReady("buy-amount-1") && hud.ButtonReady("buy-amount-next") && hud.ButtonReady("buy-amount-max"),
                  "the facility panel offers x1, Next and Max");
            int from = G.FacilityLevelPaid(colonyId, slot);
            var q1 = G.QuoteFacilityBuy(colonyId, slot, BuyAmount.One);
            string t1 = hud.FacilityBuyTitle(f.Type, from, q1);
            Check(q1.Levels == 1 && hud.ShowsText(t1), "x1 is selected at first: the upgrade button buys one level (" + t1 + ")");
            if (Settings.StatusMarkers)
                Check(hud.ShowsText(Strings.F("hud.buy.selected", Strings.T("hud.buy.x1"))), "the selected amount is marked in words, not by colour alone");
            int bp = G.NextFacilityBreakpoint(f.Type, from);
            // v0.31.0 (changed on purpose): the ladder bar replaced v0.29.1's ladder line at the top of the
            // card. Its text row names the next breakpoint above the level paid for ("next at Lv 5: Twin
            // Drills"), the bar's segment line says what that tier does, and a breakpoint paid for shows as
            // queued pips. FacilityBreakpointText returns the same text row. Changed on purpose after the
            // v0.31.0 review: while a breakpoint is paid for and still building, the row names it again
            // ("Building Twin Drills"), as v0.29.1 did, instead of the breakpoint after it.
            string ladder = hud.FacilityLadderText(colonyId, slot);
            int bpBuilt = G.NextFacilityBreakpoint(f.Type, f.Level);
            string ladderWanted = bpBuilt > 0 && bpBuilt <= from ? Strings.F("hud.ladder.building", Strings.BreakpointName(f.Type, bpBuilt))
                                : bp <= 0 ? Strings.T("hud.ladder.top") : Strings.F("hud.ladder.next", bp, Strings.BreakpointName(f.Type, bp));
            Check(ladder == ladderWanted && hud.ShowsText(ladder) && hud.FacilityBreakpointText(colonyId, slot) == ladder,
                  "the card's ladder bar names the next breakpoint (\"" + (ladder ?? "none") + "\", wanted \"" + ladderWanted + "\")");
            if (bp > 0)
            {
                // Changed on purpose after the v0.31.0 review: "To Lv 5: +46% ore, x2 ore cargo" (the output said once).
                string segment = Strings.LadderSegment(f.Type, bp, G.FacilityGainPercent(f.Type, from, bp));
                Check(hud.ShowsText(segment), "the ladder bar says what the next tier gives (\"" + segment + "\")");
            }
            Check(hud.CountIn("ladder-bar", "ladder-pip") == def.MaxLevel && hud.CountIn("ladder-bar", "ladder-pip--done") == f.Level,
                  "the ladder bar has a pip per level to Lv " + def.MaxLevel + ", " + f.Level + " of them built (" + hud.CountIn("ladder-bar", "ladder-pip") + ", " + hud.CountIn("ladder-bar", "ladder-pip--done") + ")");
            // With x1 selected the card also says what every level to it costs (when more than the one level x1 buys).
            if (bp > 0 && !(bpBuilt > 0 && bpBuilt <= from) && bp - from > 1)
            {
                var toBp = G.QuoteFacilityUpgrade(colonyId, slot, bp - from);
                string cost = hud.TextIn("ladder-cost", null);
                Check(toBp.Levels == bp - from && cost == Strings.F("hud.ladder.cost", hud.CostText(toBp.Credits, toBp.Alloy)),
                      "the ladder says what the levels to " + Strings.BreakpointName(f.Type, bp) + " cost (\"" + (cost ?? "none") + "\")");
            }
            if (bp > 0)
            {
                string chip = hud.TextIn("buy-amount-next", null), chipWanted = Strings.F("hud.buy.to_breakpoint", Strings.BreakpointName(f.Type, bp));
                Check(chip.Contains(chipWanted), "the Next chip names the breakpoint it reaches (\"" + chip + "\", wanted \"" + chipWanted + "\")");
            }
            int gain = G.FacilityGainPercent(f.Type, f.Level, f.Level + 1);
            if (gain > 0 && f.Level < def.MaxLevel)
                Check(hud.ShowsText(Strings.F("hud.slot.level_gain", f.Level + 1, gain)), "the next level's row says what it adds (+" + gain + "%)");

            // --- Next: every level to the breakpoint, or nothing
            Check(hud.Click("buy-amount-next"), "Next can be chosen");
            yield return Frames(2);
            var qn = G.QuoteFacilityBuy(colonyId, slot, BuyAmount.Next);
            string tn = hud.FacilityBuyTitle(f.Type, from, qn);
            Check(qn.TargetLevel == (bp > 0 ? bp : from + 1) && hud.ShowsText(tn) && !hud.ShowsText(t1), "Next switches the upgrade button to " + tn);
            if (bp > 0)
                Check(tn == Strings.F("hud.buy.upgrade_breakpoint", bp, Strings.BreakpointName(f.Type, bp)), "the Next button names the breakpoint it reaches");
            if (!qn.Affordable)
            {
                int owned0 = Owned(f);
                Check(!hud.Click("act-upgrade") && Owned(f) == owned0, "Next stays greyed out while its whole price cannot be paid: no partial buy");
            }

            // --- Max: several levels at once, never past the breakpoint. TEST GRANT (in-memory run):
            // the alloy of the levels wanted, since no refinery runs this early; the credits come from
            // the colony's own work.
            int cap = bp > 0 ? bp : def.MaxLevel;
            int wanted = Mathf.Min(3, cap - from);
            long alloy = 0;
            for (int level = from + 1; level <= from + wanted; level++) alloy += G.Config.CostAlloy(def, level);
            G.State.Station.Alloy += alloy * Units.Alloy;
            int minutes = 0;
            while (minutes < 30 && G.QuoteFacilityBuy(colonyId, slot, BuyAmount.Max).Levels < wanted)
            {
                Advance(60_000);
                minutes++;
                if (minutes % 5 == 0) yield return null;
            }
            string seeded = minutes + " min of income and " + alloy + " alloy granted";
            int several = Mathf.Min(2, cap - from);
            if (G.QuoteFacilityBuy(colonyId, slot, BuyAmount.Max).Levels < several)
            {
                // TEST GRANT: the income fell short in half an hour; say so, and top it up.
                long need = G.QuoteFacilityUpgrade(colonyId, slot, several).Credits * Units.Credits;
                if (G.State.Credits < need) G.State.Credits = need;
                seeded += ", credits topped up";
            }
            Check(hud.Click("buy-amount-max"), "Max can be chosen");
            yield return Frames(2);
            var qm = G.QuoteFacilityBuy(colonyId, slot, BuyAmount.Max);
            string tm = hud.FacilityBuyTitle(f.Type, from, qm);
            Check(qm.Affordable && qm.Levels >= several && qm.TargetLevel <= cap,
                  "Max covers several levels once they can be paid, never past the breakpoint (" + qm.Levels + " levels to " + qm.TargetLevel + " after " + seeded + ")");
            Check(hud.ShowsText(tm), "Max switches the upgrade button to " + tm);

            int before = Owned(f), queuedBefore = QueuedOf(f);
            bool running = f.UpgradeEndMs > 0;
            Check(hud.Click("act-upgrade"), "the upgrade button buys " + qm.Levels + " levels at once");
            // v0.29.0 review: the button buys the level it named and no more, so never past the breakpoint.
            int bought = Owned(f) - before;
            Check(bought >= several && Owned(f) <= cap && f.UpgradeEndMs > 0, "every level bought is running or queued, none past the breakpoint (level " + f.Level + ", "
                  + QueuedOf(f) + " queued, " + bought + " bought, " + qm.Levels + " quoted)");
            Check(QueuedOf(f) == queuedBefore + bought - (running ? 0 : 1) && QueuedOf(f) >= 1, "the levels after the first wait in the queue (" + QueuedOf(f) + ")");
            yield return Frames(2);
            Check(hud.ShowsText(Strings.F("hud.buy.queued", QueuedOf(f))), "the panel shows the queued levels");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys with the buy amounts" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return Shot("08c_buy_amounts");

            // --- back to x1
            Check(hud.Click("buy-amount-1"), "x1 can be chosen again");
            yield return Frames(2);
            int fromBack = G.FacilityLevelPaid(colonyId, slot);
            var qBack = G.QuoteFacilityBuy(colonyId, slot, BuyAmount.One);
            if (qBack.Levels > 0)
                Check(qBack.Levels == 1 && hud.ShowsText(hud.FacilityBuyTitle(f.Type, fromBack, qBack)), "x1 brings back the single level after the queue (" + hud.FacilityBuyTitle(f.Type, fromBack, qBack) + ")");

            // --- the same amounts on the hauler's upgrade
            _app.SelectSlot(-1);
            _app.SetTab(Tab.Fleet);
            yield return Frames(2);
            Ship hauler = null;
            foreach (var s in G.State.Ships) if (hauler == null && s.Role == ShipRole.Hauler) hauler = s;
            int hbp = hauler != null ? G.NextHaulerBreakpoint(hauler.Level) : 0;
            if (hauler != null && hauler.Level < G.Config.HaulerMaxLevel && hbp > 0)
            {
                int level0 = hauler.Level;
                Check(hud.Click("buy-amount-next"), "Next can be chosen on the Fleet tab");
                yield return Frames(2);
                var qh = G.QuoteHaulerBuy(hauler.Id, BuyAmount.Next);
                string th = hud.HaulerBuyTitle(level0, qh);
                Check(qh.TargetLevel == hbp && hud.Has("hauler-upgrade-1") && hud.ShowsText(th), "the hauler upgrade aims at its breakpoint (" + th + ")");

                // At Larger text the Fleet tab, with the amount row and the hauler card, still fits.
                var size = Settings.TextSize;
                Settings.TextSize = TextSize.Larger;
                yield return Frames(4);
                Check(hud.LayoutFits(), "the Fleet tab with the buy amounts fits at Larger text (" + hud.LayoutSummary() + ")");
                Settings.TextSize = size;
                yield return Frames(4);

                yield return Shot("08d_buy_fleet");
                // The hauler is bought with Max on RunTapLaunch's throwaway game, so this run's fleet is left as it was.
                Check(hud.Click("buy-amount-1"), "x1 is chosen again on the Fleet tab");
                yield return Frames(2);
                if (hauler.Level < G.Config.HaulerMaxLevel)
                {
                    var qh1 = G.QuoteHaulerBuy(hauler.Id, BuyAmount.One);
                    Check(qh1.Levels == 1 && hud.ShowsText(hud.HaulerBuyTitle(hauler.Level, qh1)), "the hauler upgrade is back to one level (" + hud.HaulerBuyTitle(hauler.Level, qh1) + ")");
                }
            }
        }

        /// <summary>
        /// v0.29.0 review: the one-tap "Launch now" on the fresh game RunStoryOpening leaves (in
        /// memory). The outpost, its Generator and its Extractor are set up through the rules, with a
        /// test grant of credits; then the Fleet tab offers the launch and one tap launches.
        /// </summary>
        private IEnumerator RunTapLaunch()
        {
            var hud = _app.Hud;
            int rocky = BodyOfType(BodyType.Rocky);
            long now = _app.NowMs;
            G.MarkStory(Story.Outpost);   // no story card over the HUD for this check
            G.State.Credits += 10_000L * Units.Credits;   // TEST GRANT (in memory)
            if (G.ContractReady()) G.ClaimContract(now);
            if (G.FindColonyOnBody(rocky) == null && G.FindBody(rocky).Surveyed) G.EstablishOutpost(rocky, now);
            if (G.ContractReady()) G.ClaimContract(now);
            var colony = G.FindColonyOnBody(rocky);
            Check(colony != null, "tap launch: an outpost on the new game");
            if (colony == null) yield break;
            if (G.FindFacility(colony, 0) == null) G.Build(colony.Id, 0, FacilityType.Generator, now);
            if (G.FindFacility(colony, 1) == null) G.Build(colony.Id, 1, FacilityType.Extractor, now);
            var extractor = G.FindFacility(colony, 1);
            Check(extractor != null && extractor.Type == FacilityType.Extractor, "tap launch: an Extractor ordered");
            if (extractor == null) yield break;
            if (extractor.UpgradeEndMs > _app.NowMs) Advance(extractor.UpgradeEndMs - _app.NowMs + 1000);
            _app.SetTab(Tab.Fleet);
            yield return Frames(3);
            Check(G.LaunchableHauler() != null && G.AutopilotAtMs > _app.NowMs && hud.ButtonReady("hauler-launch-tap-1"),
                  "tap launch: the new game's hauler waits, with Launch now offered");
            Check(hud.Click("hauler-launch-tap-1"), "Launch now can be pressed");
            yield return Frames(2);
            Check(G.State.Routes.Count == 1 && G.State.Routes[0].Resource == Res.Ore && G.LaunchableHauler() == null && G.AutopilotAtMs == 0,
                  "one tap on Launch now launches the hauler: one ore route, no countdown left");
            Check(hud.ShowsText(Strings.T("hud.launch.done")), "the tap launch is celebrated with the same toast");

            // Max on the launched hauler, bought: up to its breakpoint and no further, with a toast
            // that names it. TEST GRANT (in memory): ten times the price of those levels.
            Ship hauler = null;
            foreach (var s in G.State.Ships) if (hauler == null && s.Role == ShipRole.Hauler) hauler = s;
            int level0 = hauler != null ? hauler.Level : 0, hbp = hauler != null ? G.NextHaulerBreakpoint(level0) : 0;
            if (hauler != null && hbp > 0)
            {
                var all = G.QuoteHaulerUpgrade(hauler.Id, hbp - level0);
                G.State.Credits += 10 * all.Credits * Units.Credits;
                G.State.Station.Alloy += 10 * all.Alloy * Units.Alloy;
                Check(hud.Click("buy-amount-max"), "Max can be chosen on the Fleet tab");
                yield return Frames(2);
                var qhm = G.QuoteHaulerBuy(hauler.Id, BuyAmount.Max);
                Check(qhm.Affordable && qhm.TargetLevel == hbp && hud.ShowsText(hud.HaulerBuyTitle(level0, qhm)),
                      "Max on the hauler stops at its breakpoint, with credits for more (" + hud.HaulerBuyTitle(level0, qhm) + ")");
                Check(hud.Click("hauler-upgrade-1"), "the hauler upgrade buys its levels with Max");
                yield return Frames(2);
                Check(hauler.Level == hbp, "the hauler is at its breakpoint at once (level " + level0 + " -> " + hauler.Level + ")");
                // v0.29.1: a hauler breakpoint gets the breakpoint banner (it was a toast).
                // Banners queue one at a time: a milestone banner up now would come first (about 4.5 s).
                for (float until = Time.realtimeSinceStartup + 8f; !hud.BreakpointBannerShown && Time.realtimeSinceStartup < until; ) yield return null;
                string banner = hud.BreakpointBannerText;
                string haulerName = Strings.HaulerBreakpointName(hbp).ToUpperInvariant();
                Check(hud.BreakpointBannerShown && banner != null && banner.Contains(haulerName), "reaching a hauler breakpoint shows its banner (\"" + (banner ?? "none") + "\" has " + haulerName + ")");
                Check(hud.Click("buy-amount-1"), "x1 is chosen again");
                yield return Frames(2);
            }
            _app.SetTab(Tab.Map);
            yield return Frames(2);
        }

        /// <summary>Levels a facility has, is building or has paid for: where its next bought level starts.</summary>
        private static int Owned(Facility f) { return f.Level + (f.UpgradeEndMs > 0 ? 1 : 0) + QueuedOf(f); }

        private static int QueuedOf(Facility f) { return f.QueuedLevels; }
    }
}
