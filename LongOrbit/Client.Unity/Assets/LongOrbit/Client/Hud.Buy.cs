using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The opening's player controls (v0.29.0):
    /// - the x1 / Next / Max buy amount ("buy-amount-1", "buy-amount-next", "buy-amount-max") for
    ///   the facility upgrade ("act-upgrade") and the hauler upgrades ("hauler-upgrade-N"). Next buys
    ///   every level up to the next breakpoint, all or nothing; Max as many as can be paid, never
    ///   past the next breakpoint. The amount is a HUD choice only, never saved; buying more levels
    ///   than one queues them behind the running job. A button buys exactly the level it names
    ///   (Game.UpgradeFacilityTo / UpgradeHaulerTo), whatever arrived since it was drawn;
    /// - the gain of a level in percent, the breakpoint a buy reaches named on its button, and the
    ///   next breakpoint of a facility or hauler in one line, with what it costs to get there;
    /// - the first hauler's launch: hold "hauler-launch-N" for 0.6 s, or press "hauler-launch-tap-N"
    ///   once, or use keyboard/switch access (NavigationSubmit launches at once). The autopilot
    ///   launches it by itself when its countdown runs out. While it waits, its card shows only the
    ///   launch. The hold survives a rebuild of the panel (a finished job, a toast) for as long as
    ///   the finger stays down.
    /// Every price shown comes from the rules' quote, worked out again every frame (one quote per
    /// button per frame, with no allocation), so the button is only enabled while the amount it
    /// names can be paid, and the panel is rebuilt when that amount or its price changes.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The selected buy amount.</summary>
        private BuyAmount _buyAmount = BuyAmount.One;

        /// <summary>How long the launch control has to be held.</summary>
        private const float LaunchHoldSeconds = 0.6f;
        /// <summary>How long "Keep holding to launch" shows after a press too short to launch.</summary>
        private const float KeepHoldingSeconds = 2.5f;

        // ------------------------------------------------------------------ buy amount

        /// <summary>The row of the three buy amounts. Changing it rebuilds the panel.</summary>
        private void BuildBuyAmount(VisualElement parent)
        {
            var row = Add(parent, "row");
            BuyAmountButton(row, "buy-amount-1", "hud.buy.x1", BuyAmount.One);
            BuyAmountButton(row, "buy-amount-next", "hud.buy.next", BuyAmount.Next);
            BuyAmountButton(row, "buy-amount-max", "hud.buy.max", BuyAmount.Max);
        }

        private void BuyAmountButton(VisualElement row, string name, string key, BuyAmount amount)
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

        /// <summary>True when two quotes would draw the same button.</summary>
        private static bool SameQuote(Game.BuyQuote a, Game.BuyQuote b)
        {
            return a.Levels == b.Levels && a.TargetLevel == b.TargetLevel && a.Credits == b.Credits && a.Alloy == b.Alloy;
        }

        /// <summary>Paid levels waiting behind the running upgrade.</summary>
        private static int Queued(Facility f) { return f.QueuedLevels; }

        // ------------------------------------------------------------------ titles (also read by the scripted smoke run)

        /// <summary>
        /// The facility upgrade button's title for a quote from level <paramref name="from"/>: the
        /// breakpoint it reaches by name, else the levels and the output gain in percent.
        /// </summary>
        public string FacilityBuyTitle(FacilityType type, int from, Game.BuyQuote q)
        {
            int bp = G.NextFacilityBreakpoint(type, from);
            if (bp > 0 && q.TargetLevel >= bp) return Strings.F("hud.buy.upgrade_breakpoint", q.TargetLevel, Strings.BreakpointName(type, bp));
            return WithGain(LevelsTitle(q), G.FacilityGainPercent(type, from, q.TargetLevel));
        }

        /// <summary>The hauler upgrade button's title: the breakpoint it reaches by name, else the levels and the cargo gain.</summary>
        public string HaulerBuyTitle(int from, Game.BuyQuote q)
        {
            int bp = G.NextHaulerBreakpoint(from);
            if (bp > 0 && q.TargetLevel >= bp) return Strings.F("hud.buy.upgrade_breakpoint", q.TargetLevel, Strings.HaulerBreakpointName(bp));
            return WithGain(LevelsTitle(q), G.HaulerGainPercent(from, q.TargetLevel));
        }

        private static string LevelsTitle(Game.BuyQuote q)
        {
            return q.Levels > 1 ? Strings.F("hud.buy.upgrade_levels", q.TargetLevel, q.Levels) : Strings.F("hud.buy.upgrade_one", q.TargetLevel);
        }

        private static string WithGain(string title, int percent) { return percent > 0 ? Strings.F("hud.buy.gain", title, percent) : title; }

        /// <summary>
        /// The next breakpoint in one line: its name, level and effect, and, when it is more than one
        /// level away, how many levels and what they cost in total. Null when none is left.
        /// </summary>
        private string BreakpointLine(string name, int level, string effect, int levelsLeft, long credits, long alloy)
        {
            if (levelsLeft <= 1) return Strings.F("hud.breakpoint.next", name, level, effect);
            return Strings.F("hud.breakpoint.next_cost", name, level, effect, levelsLeft, Cost(credits, alloy, 0));
        }

        // ------------------------------------------------------------------ facility upgrade

        /// <summary>
        /// The facility sheet's upgrade for the selected amount: the amount row, the "act-upgrade"
        /// button for the levels the quote covers (also while an upgrade runs: buying queues behind
        /// it), the queued levels and the next breakpoint.
        /// </summary>
        private void BuildFacilityBuy(VisualElement sheet, int colonyId, int slot, Facility f, FacilityDef fdef)
        {
            BuildBuyAmount(sheet);
            var amount = _buyAmount;
            int from = G.FacilityLevelPaid(colonyId, slot);
            var q = G.QuoteFacilityBuy(colonyId, slot, amount);
            if (q.Levels > 0)
            {
                int target = q.TargetLevel;
                var up = CostButton(sheet, "act-upgrade", FacilityBuyTitle(f.Type, from, q), q.Credits, q.Alloy, 0, q.Ms, "btn-amber",
                                    () => _app.Run(G.UpgradeFacilityTo(colonyId, slot, target, Now), Sfx.Buy));
                up.SetEnabled(q.Affordable);
                var shown = q;
                // One quote per frame: it enables the button, and a quote that moved (Max follows the
                // credits; a finished level or research moves every price) rebuilds the panel.
                _live.Add(() =>
                {
                    var now = G.QuoteFacilityBuy(colonyId, slot, amount);
                    SetEnabledLive(up, now.Affordable);
                    if (!SameQuote(now, shown)) _app.StructureVersion++;
                });
                // The whole price of the amount shown, so Next greyed out by its total still says why.
                PayReason(sheet, q.Credits, q.Alloy, 0);
            }
            int queued = Queued(f);
            if (queued > 0) Text(sheet, Strings.F("hud.buy.queued", queued), "sub");
            string line = FacilityBreakpointText(colonyId, slot);
            if (line != null) Text(sheet, line, "sub");
        }

        /// <summary>
        /// A facility's next-breakpoint line, counted from the last level paid for; null when it has
        /// none left (or is not built). Also read by the scripted smoke run.
        /// </summary>
        public string FacilityBreakpointText(int colonyId, int slot)
        {
            var c = G.FindColony(colonyId);
            var f = c != null ? G.FindFacility(c, slot) : null;
            int from = G.FacilityLevelPaid(colonyId, slot);
            int bp = f != null && from > 0 ? G.NextFacilityBreakpoint(f.Type, from) : 0;
            if (bp <= 0) return null;
            var toBp = bp - from > 1 ? G.QuoteFacilityUpgrade(colonyId, slot, bp - from) : default(Game.BuyQuote);
            return BreakpointLine(Strings.BreakpointName(f.Type, bp), bp, Strings.BreakpointEffect(f.Type), bp - from, toBp.Credits, toBp.Alloy);
        }

        // ------------------------------------------------------------------ hauler upgrade

        /// <summary>
        /// A hauler card's upgrade for the selected amount ("hauler-upgrade-N" in the card's button
        /// row) and its next breakpoint. Buying a breakpoint level is a reward moment: a toast that
        /// names it, the reward sound and a flare (none in Calm mode or the scripted run).
        /// </summary>
        private void BuildHaulerBuy(VisualElement buttons, VisualElement card, Ship ship, int haulerNumber)
        {
            int shipId = ship.Id, from = ship.Level;
            var amount = _buyAmount;
            var q = G.QuoteHaulerBuy(shipId, amount);
            int bp = G.NextHaulerBreakpoint(from);
            if (q.Levels > 0)
            {
                int target = q.TargetLevel;
                bool reaches = bp > 0 && target >= bp;
                var up = CostButton(buttons, "hauler-upgrade-" + haulerNumber, HaulerBuyTitle(from, q), q.Credits, q.Alloy, 0, 0,
                                    "btn-amber btn-small btn-flex", () =>
                                    {
                                        if (!_app.Run(G.UpgradeHaulerTo(shipId, target, Now), reaches ? Sfx.Reward : Sfx.Buy) || !reaches) return;
                                        Haptics.Strong();   // v0.30.0: a breakpoint is felt as well as heard
                                        Toast(Strings.F("hud.breakpoint.hauler_reached", Strings.HaulerBreakpointName(bp), haulerNumber));
                                        if (!Still && !Settings.CalmMode) HudMotion.Flare(_resbar, HudSkin.Gold);
                                    });
                up.SetEnabled(HasColony() && q.Affordable);
                var shown = q;
                _live.Add(() =>
                {
                    var now = G.QuoteHaulerBuy(shipId, amount);
                    SetEnabledLive(up, HasColony() && now.Affordable);
                    if (!SameQuote(now, shown)) _app.StructureVersion++;
                });
                PayReason(card, q.Credits, q.Alloy, 0);
            }
            if (bp > 0)
            {
                var toBp = bp - from > 1 ? G.QuoteHaulerUpgrade(shipId, bp - from) : default(Game.BuyQuote);
                Text(card, BreakpointLine(Strings.HaulerBreakpointName(bp), bp, Strings.HaulerBreakpointEffect(), bp - from, toBp.Credits, toBp.Alloy), "sub");
            }
        }

        /// <summary>The cargo bonus a hauler's route gets from the breakpoints at its pick-up, at any hauler level; nothing without a bonus.</summary>
        private void BuildRouteBonus(VisualElement card, int shipId)
        {
            var route = G.FindRouteByShip(shipId);
            if (route == null) return;
            int permille = G.RouteCargoPermille(route.FromLoc, route.Resource);
            if (permille > 1000) Text(card, Strings.F("hud.breakpoint.route_bonus", permille / 1000, G.LocName(route.FromLoc)), "sub good");
        }

        /// <summary>A facility reached a breakpoint (GameApp.Announce): a gold flare on the resource bar, as for a claim. None in Calm mode or the scripted run.</summary>
        public void CelebrateBreakpoint()
        {
            if (!Still && !Settings.CalmMode) HudMotion.Flare(_resbar, HudSkin.Gold);
        }

        // ------------------------------------------------------------------ the first launch

        /// <summary>
        /// The state of one hold control: when the press began, how long it has to be held, and
        /// whether it has fired. The launch control holds for <see cref="LaunchHoldSeconds"/>; the
        /// Overdrive ring and the scene launch ring (v0.30.0) for 0.8 s.
        /// </summary>
        private sealed class HoldState
        {
            /// <summary>Time.unscaledTime when the press began; below 0 while not pressed.</summary>
            public float StartedAt = -1f;
            public bool Done;
            public Action Complete;
            /// <summary>Seconds the control has to be held (v0.30.0; the launch control keeps 0.6 s).</summary>
            public float Seconds = LaunchHoldSeconds;
            /// <summary>Called when a press is released before <see cref="Seconds"/> (the "keep holding" hint), or null.</summary>
            public Action ShortPress;

            /// <summary>How far the hold is, 0 to 1.</summary>
            public float Fill()
            {
                if (Done) return 1f;
                if (StartedAt < 0f) return 0f;
                return Mathf.Clamp01((Time.unscaledTime - StartedAt) / Mathf.Max(0.01f, Seconds));
            }

            /// <summary>True while pressed and held long enough to fire.</summary>
            public bool HeldLongEnough { get { return !Done && StartedAt >= 0f && Time.unscaledTime - StartedAt >= Seconds; } }
        }

        /// <summary>
        /// The launch hold in progress, kept across rebuilds of the Fleet panel: a finished job or a
        /// quote that moved rebuilds it every few seconds in the opening, and the new button never
        /// gets the press of a finger already down. Keyed by the game and the waiting ship.
        /// </summary>
        private HoldState _launchHold;
        private int _launchHoldShip = -1;
        private Game _launchHoldGame;
        /// <summary>The hold button now on screen: only its own Leave cancels the hold.</summary>
        private Button _launchHoldButton;
        /// <summary>Time.unscaledTime until which "Keep holding to launch" shows.</summary>
        private float _keepHoldingUntil = -1f;

        /// <summary>
        /// A finger lifted or cancelled anywhere in the HUD ends every hold in progress (the launch
        /// control, and since v0.30.0 the Overdrive ring and the scene launch ring): the button pressed
        /// may have been replaced by a rebuild meanwhile, so its own events cannot be relied on. A
        /// press released too early runs the hold's ShortPress (the launch says to keep holding).
        /// Registered once on the root, trickle-down.
        /// </summary>
        private void HookLaunchHold(VisualElement root)
        {
            root.RegisterCallback<PointerUpEvent>(e => EndHolds(true), TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(e => EndHolds(false), TrickleDown.TrickleDown);
        }

        private void EndHolds(bool released)
        {
            EndHold(_launchHold, released);
            EndHold(_odHold, released);
            EndHold(_ringHold, released);
        }

        private void EndLaunchHold(bool released) { EndHold(_launchHold, released); }

        /// <summary>Ends one hold; a release before its time runs its ShortPress.</summary>
        private static void EndHold(HoldState state, bool released)
        {
            if (state == null || state.Done || state.StartedAt < 0f) return;
            bool early = released && Time.unscaledTime - state.StartedAt < state.Seconds;
            state.StartedAt = -1f;
            if (early && state.ShortPress != null) state.ShortPress();
        }

        /// <summary>
        /// The launch of the first hauler, on its card while it waits for it (G.LaunchableHauler):
        /// the waiting line, the hold control with its fill bar, a hint after a press too short, the
        /// autopilot countdown, and the one-tap alternative as a small button under them. The fill is
        /// a plain bar: no particles at any graphics quality, and with Reduced motion it fills
        /// linearly with no easing. A launch by the player is a reward moment: a toast and a flare.
        /// </summary>
        private void BuildLaunchControl(VisualElement card, Ship ship, int haulerNumber)
        {
            var waiting = G.LaunchableHauler();
            if (waiting == null || waiting.Id != ship.Id) return;
            Text(card, Strings.T("hud.launch.waiting"), "sub");

            if (_launchHold == null || _launchHold.Done || _launchHoldShip != ship.Id || !ReferenceEquals(_launchHoldGame, G))
            {
                _launchHold = new HoldState { ShortPress = () => _keepHoldingUntil = Time.unscaledTime + KeepHoldingSeconds };
                _launchHoldShip = ship.Id;
                _launchHoldGame = G;
                _keepHoldingUntil = -1f;
            }
            var state = _launchHold;
            state.Complete = () =>
            {
                if (state.Done) return;
                state.Done = true;
                state.StartedAt = -1f;
                _keepHoldingUntil = -1f;
                if (!_app.Run(G.LaunchFirstHauler(Now), Sfx.Launch)) return;
                Haptics.Strong();
                Toast(Strings.T("hud.launch.done"));
                if (!Still && !Settings.CalmMode) HudMotion.Flare(_resbar, HudSkin.Teal);
            };

            // A tap on the hold control does nothing by itself: only a full hold (or NavigationSubmit) launches.
            var hold = Btn(card, "hauler-launch-" + haulerNumber, Strings.T("hud.launch.hold"), "btn-primary", () => { });
            hold.userData = state;
            _launchHoldButton = hold;
            // Trickle-down on the button itself, as HudMotion.Pressable does, so the Clickable's capture does not hide it.
            hold.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || state.Done) return;
                state.StartedAt = Time.unscaledTime;
                _keepHoldingUntil = -1f;
            }, TrickleDown.TrickleDown);
            // Sliding off the button cancels; a button already replaced by a rebuild does not.
            hold.RegisterCallback<PointerLeaveEvent>(e => { if (ReferenceEquals(_launchHoldButton, hold) && hold.panel != null) EndLaunchHold(false); });
            // Keyboard and switch access (and Hud.Click) submit: that launches at once.
            hold.RegisterCallback<NavigationSubmitEvent>(e => state.Complete(), TrickleDown.TrickleDown);

            _live.Add(() =>
            {
                if (state.HeldLongEnough) state.Complete();
            });
            Bar(card, "bar-amber", () =>
            {
                float t = state.Fill();
                return Settings.ReducedMotion ? t : 1f - (1f - t) * (1f - t);
            });
            var keep = Text(card, Strings.T("hud.launch.keep_holding"), "sub warn");
            keep.name = "hauler-launch-hint-" + haulerNumber;
            keep.style.display = DisplayStyle.None;
            _live.Add(() =>
            {
                var show = Time.unscaledTime < _keepHoldingUntil ? DisplayStyle.Flex : DisplayStyle.None;
                if (keep.style.display != show) keep.style.display = show;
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
            // The accessible one-tap alternative, small and plain under the hold.
            Btn(card, "hauler-launch-tap-" + haulerNumber, Strings.T("hud.launch.tap"), "btn-ghost btn-small", () => state.Complete());
        }

        // ------------------------------------------------------------------ test hooks

        /// <summary>
        /// Completes the hold on a named hold control, as a full press would (0.6 s on the launch
        /// control, 0.8 s on "od-ring" and "launch-ring"). False when there is no such control or it is
        /// disabled. Used by the scripted smoke run.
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

        /// <summary>
        /// Starts a press on a named hold control and ends it after <paramref name="seconds"/> of
        /// unscaled time as a lift would, without waiting: true when that press was long enough to
        /// fire (the control's own Seconds). Used by the scripted smoke run to check that a short
        /// press does not launch and says to keep holding (the launch control and "launch-ring"), and
        /// that a short press on "od-ring" fires nothing.
        /// </summary>
        public bool PressHoldFor(string name, float seconds)
        {
            var b = _root.Q<Button>(name);
            var state = b != null ? b.userData as HoldState : null;
            if (state == null || state.Done || !b.enabledInHierarchy) return false;
            state.StartedAt = Time.unscaledTime - seconds;
            if (seconds >= state.Seconds)
            {
                state.Complete();
                return true;
            }
            EndHold(state, true);
            return false;
        }

        /// <summary>True while "Keep holding to launch" shows. Used by the scripted smoke run.</summary>
        public bool KeepHoldingShown { get { return Time.unscaledTime < _keepHoldingUntil; } }

        /// <summary>True when a button with this name is in the HUD and can be pressed. Used by the scripted smoke run.</summary>
        public bool ButtonReady(string name)
        {
            var b = _root.Q<Button>(name);
            return b != null && b.enabledInHierarchy;
        }
    }
}
