using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The opening's player controls (v0.29.0):
    /// - the x1 / x10 / Max buy amount ("buy-amount-1", "buy-amount-10", "buy-amount-max") for the
    ///   facility upgrade ("act-upgrade") and the hauler upgrades ("hauler-upgrade-N"). The amount is a
    ///   HUD choice only, never saved; buying more levels than one queues them behind the running job;
    /// - the next breakpoint of a facility or hauler (a doubled output, link or cargo) and the route
    ///   bonus a hauler gets from the breakpoints at its pick-up;
    /// - the first hauler's launch: hold "hauler-launch-N" for 0.6 s, or press "hauler-launch-tap-N"
    ///   once, or use keyboard/switch access (NavigationSubmit launches at once). The autopilot
    ///   launches it by itself when its countdown runs out.
    /// Every price shown comes from the rules' quote, worked out again every frame, so the button is
    /// only enabled while the amount it names can be paid, and the panel is rebuilt when that amount
    /// or its price changes (Max follows the credits).
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The selected buy amount: 1, 10 or <see cref="Game.BuyMax"/>.</summary>
        private int _buyAmount = 1;

        /// <summary>How long the launch control has to be held.</summary>
        private const float LaunchHoldSeconds = 0.6f;

        // ------------------------------------------------------------------ buy amount

        /// <summary>The row of the three buy amounts. Changing it rebuilds the panel.</summary>
        private void BuildBuyAmount(VisualElement parent)
        {
            var row = Add(parent, "row");
            BuyAmountButton(row, "buy-amount-1", "hud.buy.x1", 1);
            BuyAmountButton(row, "buy-amount-10", "hud.buy.x10", 10);
            BuyAmountButton(row, "buy-amount-max", "hud.buy.max", Game.BuyMax);
        }

        private void BuyAmountButton(VisualElement row, string name, string key, int amount)
        {
            bool selected = _buyAmount == amount;
            string label = Strings.T(key);
            // The choice is never told by colour alone: with status markers the selected one is marked in words too.
            if (selected && Settings.StatusMarkers) label = Strings.F("hud.buy.selected", label);
            Btn(row, name, label, (selected ? "btn-primary" : "btn-ghost") + " btn-small btn-flex", () =>
            {
                if (_buyAmount == amount) return;
                _buyAmount = amount;
                _app.StructureVersion++;
            });
        }

        /// <summary>
        /// Rebuilds the panel when the quote of a buy button no longer matches what it shows (Max
        /// follows the credits; a finished level or research moves every price).
        /// </summary>
        private void RebuildWhenQuoteChanges(Func<Game.BuyQuote> quote, Game.BuyQuote shown)
        {
            _live.Add(() =>
            {
                var q = quote();
                if (q.Levels != shown.Levels || q.TargetLevel != shown.TargetLevel || q.Credits != shown.Credits || q.Alloy != shown.Alloy)
                    _app.StructureVersion++;
            });
        }

        /// <summary>Paid levels waiting behind the running upgrade.</summary>
        private static int Queued(Facility f) { return f.QueuedLevels; }

        // ------------------------------------------------------------------ facility upgrade

        /// <summary>
        /// The facility sheet's upgrade for the selected amount: the amount row, the "act-upgrade"
        /// button for the levels the quote covers (also while an upgrade runs: buying queues behind
        /// it), the queued levels and the next breakpoint.
        /// </summary>
        private void BuildFacilityBuy(VisualElement sheet, int colonyId, int slot, Facility f, FacilityDef fdef)
        {
            BuildBuyAmount(sheet);
            int amount = _buyAmount;
            Func<Game.BuyQuote> quote = () => G.QuoteFacilityUpgrade(colonyId, slot, amount);
            var q = quote();
            if (q.Levels > 0)
            {
                var up = CostButton(sheet, "act-upgrade", Strings.F("hud.buy.upgrade_levels", q.TargetLevel, q.Levels), q.Credits, q.Alloy, 0, q.Ms, "btn-amber",
                                    () => _app.Run(G.UpgradeLevels(colonyId, slot, amount, Now)));
                EnableWhen(up, () => quote().Affordable);
                // The whole price of the amount shown, so x10 greyed out by its total still says why.
                PayReason(sheet, q.Credits, q.Alloy, 0);
                RebuildWhenQuoteChanges(quote, q);
            }
            int queued = Queued(f);
            if (queued > 0) Text(sheet, Strings.F("hud.buy.queued", queued), "sub");
            int bp = f.Level > 0 ? G.NextFacilityBreakpoint(f.Type, f.Level) : 0;
            if (bp > 0)
            {
                Text(sheet, Strings.F("hud.breakpoint.next", f.Level, bp, Strings.BreakpointName(f.Type, bp)), "sub");
                bool link = f.Type == FacilityType.Extractor || f.Type == FacilityType.Refinery;
                Text(sheet, Strings.T(link ? "hud.breakpoint.facility_link" : "hud.breakpoint.facility_output"), "sub");
            }
        }

        // ------------------------------------------------------------------ hauler upgrade

        /// <summary>
        /// A hauler card's upgrade for the selected amount ("hauler-upgrade-N" in the card's button
        /// row), its next breakpoint, and the cargo bonus its route gets from the pick-up's breakpoints.
        /// </summary>
        private void BuildHaulerBuy(VisualElement buttons, VisualElement card, Ship ship, int haulerNumber)
        {
            int shipId = ship.Id, amount = _buyAmount;
            Func<Game.BuyQuote> quote = () => G.QuoteHaulerUpgrade(shipId, amount);
            var q = quote();
            if (q.Levels > 0)
            {
                var up = CostButton(buttons, "hauler-upgrade-" + haulerNumber, Strings.F("hud.buy.upgrade_levels", q.TargetLevel, q.Levels), q.Credits, q.Alloy, 0, 0,
                                    "btn-amber btn-small btn-flex", () => _app.Run(G.UpgradeHaulerLevels(shipId, amount, Now)));
                EnableWhen(up, () => HasColony() && quote().Affordable);
                PayReason(card, q.Credits, q.Alloy, 0);
                RebuildWhenQuoteChanges(quote, q);
            }
            int bp = G.NextHaulerBreakpoint(ship.Level);
            if (bp > 0)
            {
                Text(card, Strings.F("hud.breakpoint.next", ship.Level, bp, Strings.HaulerBreakpointName(bp)), "sub");
                Text(card, Strings.T("hud.breakpoint.hauler"), "sub");
            }
            var route = G.FindRouteByShip(shipId);
            if (route != null)
            {
                int permille = G.RouteCargoPermille(route.FromLoc, route.Resource);
                if (permille > 1000) Text(card, Strings.F("hud.breakpoint.route_bonus", permille / 1000, G.LocName(route.FromLoc)), "sub good");
            }
        }

        // ------------------------------------------------------------------ the first launch

        /// <summary>The state of one hold control: when the press began, and whether it has fired.</summary>
        private sealed class HoldState
        {
            /// <summary>Time.unscaledTime when the press began; below 0 while not pressed.</summary>
            public float StartedAt = -1f;
            public bool Done;
            public Action Complete;

            /// <summary>How far the hold is, 0 to 1.</summary>
            public float Fill()
            {
                if (Done) return 1f;
                if (StartedAt < 0f) return 0f;
                return Mathf.Clamp01((Time.unscaledTime - StartedAt) / LaunchHoldSeconds);
            }
        }

        /// <summary>
        /// The launch of the first hauler, on its card while it waits for it (G.LaunchableHauler):
        /// the hold control with its fill bar, the one-tap alternative and the autopilot countdown.
        /// The fill is a plain bar: no particles at any graphics quality, and with Reduced motion it
        /// fills linearly with no easing.
        /// </summary>
        private void BuildLaunchControl(VisualElement card, Ship ship, int haulerNumber)
        {
            var waiting = G.LaunchableHauler();
            if (waiting == null || waiting.Id != ship.Id) return;
            Text(card, Strings.T("hud.launch.waiting"), "sub");

            var state = new HoldState();
            state.Complete = () =>
            {
                if (state.Done) return;
                state.Done = true;
                state.StartedAt = -1f;
                _app.Run(G.LaunchFirstHauler(Now), Sfx.Launch);
            };

            var row = Add(card, "row");
            // A tap on the hold control does nothing by itself: only a full hold (or NavigationSubmit) launches.
            var hold = Btn(row, "hauler-launch-" + haulerNumber, Strings.T("hud.launch.hold"), "btn-primary btn-flex", () => { });
            hold.userData = state;
            // Trickle-down on the button itself, as HudMotion.Pressable does, so the Clickable's capture does not hide them.
            hold.RegisterCallback<PointerDownEvent>(e => { if (e.button == 0 && !state.Done) state.StartedAt = Time.unscaledTime; }, TrickleDown.TrickleDown);
            hold.RegisterCallback<PointerUpEvent>(e => state.StartedAt = -1f, TrickleDown.TrickleDown);
            hold.RegisterCallback<PointerCancelEvent>(e => state.StartedAt = -1f, TrickleDown.TrickleDown);
            hold.RegisterCallback<PointerLeaveEvent>(e => state.StartedAt = -1f, TrickleDown.TrickleDown);
            hold.RegisterCallback<PointerCaptureOutEvent>(e => state.StartedAt = -1f, TrickleDown.TrickleDown);
            // Keyboard and switch access (and Hud.Click) submit: that launches at once.
            hold.RegisterCallback<NavigationSubmitEvent>(e => state.Complete(), TrickleDown.TrickleDown);
            Btn(row, "hauler-launch-tap-" + haulerNumber, Strings.T("hud.launch.tap"), "btn-ghost btn-small", () => state.Complete());

            _live.Add(() =>
            {
                if (!state.Done && state.StartedAt >= 0f && Time.unscaledTime - state.StartedAt >= LaunchHoldSeconds) state.Complete();
            });
            Bar(card, "bar-amber", () =>
            {
                float t = state.Fill();
                return Settings.ReducedMotion ? t : 1f - (1f - t) * (1f - t);
            });

            if (G.AutopilotAtMs > 0)
            {
                var autopilot = Text(card, "", "sub");
                Live(autopilot, () =>
                {
                    long at = G.AutopilotAtMs;
                    return at > 0 ? Strings.F("hud.launch.autopilot_in", Format.Duration(at - Now)) : "";
                });
            }
        }

        // ------------------------------------------------------------------ test hooks

        /// <summary>
        /// Completes the hold on a named hold control, as a full 0.6 s press would. False when there is
        /// no such control or it is disabled. Used by the scripted smoke run.
        /// </summary>
        public bool HoldButton(string name)
        {
            var b = _root.Q<Button>(name);
            if (b == null || !b.enabledInHierarchy) return false;
            var state = b.userData as HoldState;
            if (state == null || state.Done) return false;
            state.Complete();
            return true;
        }

        /// <summary>True when a button with this name is in the HUD and can be pressed. Used by the scripted smoke run.</summary>
        public bool ButtonReady(string name)
        {
            var b = _root.Q<Button>(name);
            return b != null && b.enabledInHierarchy;
        }
    }
}
