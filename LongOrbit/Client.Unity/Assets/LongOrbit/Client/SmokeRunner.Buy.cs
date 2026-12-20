using System.Collections;
using LongOrbit.Core;
using UnityEngine;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.29.0, the opening's controls, in the full run right after the Extractor is built:
    /// - RunLaunch: the starting hauler waits for its first launch with the autopilot counting down;
    ///   the guide points at the hold control, a full hold launches it (ore, colony to station), the
    ///   route editor still opens and closes, and the first deliveries are sold;
    /// - RunBuyAmounts: x1 / x10 / Max switch what the facility and hauler upgrade buttons buy; x10
    ///   never buys part of its levels; Max buys several levels at once and the ones after the first
    ///   wait in the queue.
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
            Check(hud.ButtonReady("hauler-launch-tap-1") && hud.ShowsText(Strings.T("hud.launch.tap")), "the one-tap launch is a real button beside it");
            bool countdown = false;
            for (long d = -2000; d <= 2000 && !countdown; d += 1000)
                countdown = hud.ShowsText(Strings.F("hud.launch.autopilot_in", Format.Duration(G.AutopilotAtMs - _app.NowMs + d)));
            Check(countdown, "the card shows the autopilot countdown");
            var guide = hud.GuideNow;
            Check(guide.Kind == GuideKind.Button && guide.Button == "hauler-launch-1" && hud.GuideHighlights("hauler-launch-1"),
                  "the guide highlights the launch control (" + guide + ")");
            var missing = hud.FindMissingKeys();
            Check(missing.Count == 0, "no missing string keys on the waiting hauler's card" + (missing.Count > 0 ? " (" + string.Join(", ", missing) + ")" : ""));
            yield return Shot("08a_launch_ready");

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
        /// selected and no site selected, as RunLaunch left it.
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
            Check(hud.ButtonReady("buy-amount-1") && hud.ButtonReady("buy-amount-10") && hud.ButtonReady("buy-amount-max"),
                  "the facility panel offers x1, x10 and Max");
            var q1 = G.QuoteFacilityUpgrade(colonyId, slot, 1);
            Check(q1.Levels == 1 && hud.ShowsText(BuyTitle(q1)), "x1 is selected at first: the upgrade button buys one level (" + BuyTitle(q1) + ")");
            if (Settings.StatusMarkers)
                Check(hud.ShowsText(Strings.F("hud.buy.selected", Strings.T("hud.buy.x1"))), "the selected amount is marked in words, not by colour alone");
            int bp = G.NextFacilityBreakpoint(f.Type, f.Level);
            if (bp > 0)
                Check(hud.ShowsText(Strings.F("hud.breakpoint.next", f.Level, bp, Strings.BreakpointName(f.Type, bp))),
                      "the panel names the next breakpoint (" + Strings.BreakpointName(f.Type, bp) + " at level " + bp + ")");

            // --- x10: the whole ten levels or nothing
            Check(hud.Click("buy-amount-10"), "x10 can be chosen");
            yield return Frames(2);
            var q10 = G.QuoteFacilityUpgrade(colonyId, slot, 10);
            Check(q10.Levels > 1 && hud.ShowsText(BuyTitle(q10)) && !hud.ShowsText(BuyTitle(q1)), "x10 switches the upgrade button to " + BuyTitle(q10));
            if (!q10.Affordable)
            {
                int owned0 = Owned(f);
                Check(!hud.Click("act-upgrade") && Owned(f) == owned0, "x10 stays greyed out while its whole price cannot be paid: no partial buy");
            }

            // --- Max: several levels at once. TEST GRANT (in-memory run): the alloy of the next three
            // levels, since no refinery runs this early; the credits come from the colony's own work.
            int from = Owned(f), top = Mathf.Min(from + 3, def.MaxLevel), wanted = Mathf.Min(3, def.MaxLevel - from);
            long alloy = 0;
            for (int level = from + 1; level <= top; level++) alloy += G.Config.CostAlloy(def, level);
            G.State.Station.Alloy += alloy * Units.Alloy;
            int minutes = 0;
            while (minutes < 30 && G.QuoteFacilityUpgrade(colonyId, slot, Game.BuyMax).Levels < wanted)
            {
                Advance(60_000);
                minutes++;
                if (minutes % 5 == 0) yield return null;
            }
            string seeded = minutes + " min of income and " + alloy + " alloy granted";
            if (G.QuoteFacilityUpgrade(colonyId, slot, Game.BuyMax).Levels < 2 && from + 2 <= def.MaxLevel)
            {
                // TEST GRANT: the income fell short of two levels in half an hour; say so, and top it up.
                long need = (G.FacilityCostCredits(def, from + 1) + G.FacilityCostCredits(def, from + 2)) * Units.Credits;
                if (G.State.Credits < need) G.State.Credits = need;
                seeded += ", credits topped up";
            }
            Check(hud.Click("buy-amount-max"), "Max can be chosen");
            yield return Frames(2);
            var qm = G.QuoteFacilityUpgrade(colonyId, slot, Game.BuyMax);
            Check(qm.Affordable && qm.Levels >= 2, "Max covers several levels once they can be paid (" + qm.Levels + " levels after " + seeded + ")");
            Check(hud.ShowsText(BuyTitle(qm)), "Max switches the upgrade button to " + BuyTitle(qm));

            int before = Owned(f), queuedBefore = QueuedOf(f);
            bool running = f.UpgradeEndMs > 0;
            Check(hud.Click("act-upgrade"), "the upgrade button buys " + qm.Levels + " levels at once");
            // The click settles first, so a few more credits may arrive: at least the quoted levels.
            int bought = Owned(f) - before;
            Check(bought >= qm.Levels && f.UpgradeEndMs > 0, "every level bought is running or queued (level " + f.Level + ", "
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
            var qBack = G.QuoteFacilityUpgrade(colonyId, slot, 1);
            Check(qBack.Levels == 1 && hud.ShowsText(BuyTitle(qBack)), "x1 brings back the single level after the queue (" + BuyTitle(qBack) + ")");

            // --- the same amounts on the hauler's upgrade
            _app.SelectSlot(-1);
            _app.SetTab(Tab.Fleet);
            yield return Frames(2);
            Ship hauler = null;
            foreach (var s in G.State.Ships) if (hauler == null && s.Role == ShipRole.Hauler) hauler = s;
            if (hauler != null && hauler.Level < G.Config.HaulerMaxLevel)
            {
                Check(hud.Click("buy-amount-10"), "x10 can be chosen on the Fleet tab");
                yield return Frames(2);
                var qh = G.QuoteHaulerUpgrade(hauler.Id, 10);
                Check(qh.Levels > 1 && hud.Has("hauler-upgrade-1") && hud.ShowsText(BuyTitle(qh)), "the hauler upgrade follows the amount (" + BuyTitle(qh) + ")");
                yield return Shot("08d_buy_fleet");
                Check(hud.Click("buy-amount-1"), "x1 is chosen again on the Fleet tab");
                yield return Frames(2);
                var qh1 = G.QuoteHaulerUpgrade(hauler.Id, 1);
                Check(qh1.Levels == 1 && hud.ShowsText(BuyTitle(qh1)), "the hauler upgrade is back to one level (" + BuyTitle(qh1) + ")");
            }
        }

        private static string BuyTitle(Game.BuyQuote q) { return Strings.F("hud.buy.upgrade_levels", q.TargetLevel, q.Levels); }

        /// <summary>Levels a facility has, is building or has paid for: where its next bought level starts.</summary>
        private static int Owned(Facility f) { return f.Level + (f.UpgradeEndMs > 0 ? 1 : 0) + QueuedOf(f); }

        private static int QueuedOf(Facility f) { return f.QueuedLevels; }
    }
}
