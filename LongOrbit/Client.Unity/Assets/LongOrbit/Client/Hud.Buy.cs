using System;
using System.Collections.Generic;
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
    /// - the gain of a level in percent and the breakpoint a buy reaches named on its button;
    /// - the first hauler's launch: hold "hauler-launch-N" for 0.6 s, or press "hauler-launch-tap-N"
    ///   once, or use keyboard/switch access (NavigationSubmit launches at once). The autopilot
    ///   launches it by itself when its countdown runs out. While it waits, its card shows only the
    ///   launch. The hold survives a rebuild of the panel (a finished job, a toast) for as long as
    ///   the finger stays down. A press let go too soon wobbles the control and says "Keep holding,
    ///   or tap Launch now" for 2.5 s (v0.29.1).
    /// Every price shown comes from the rules' quote, worked out again every frame (one quote per
    /// button per frame, with no allocation), so the button is only enabled while the amount it
    /// names can be paid. v0.29.1: a quote that moves (Max follows the credits) updates the button's
    /// title, price chips and reason line in place; the panel is rebuilt only when the button's
    /// kind changes (an upgrade appears or there is none left), so the sheet keeps its scroll.
    /// v0.29.1 also: the ladder at the top of the facility and hauler cards (Hud.Upgrades), the Next
    /// chip named after the breakpoint it reaches ("To Twin Drills"), the default amount of a
    /// facility sheet, a wobble and "Keep holding, or tap Launch now" after a press on the hold
    /// control too short to launch, and a hauler breakpoint bought announced by its banner, with
    /// the same sound as a facility's.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The selected buy amount, as last set by the player or a default.</summary>
        private BuyAmount _buyAmountValue = BuyAmount.One;
        /// <summary>True once the player chose an amount in this session (never saved): no default replaces it after that.</summary>
        private bool _buyAmountChosen;

        /// <summary>
        /// The selected buy amount. Assigning it is an explicit choice (an amount chip, a breakpoint
        /// goal of the Next strip, Hud.Next): it wins over the default for the rest of the session.
        /// The default (DefaultBuyAmount) writes the backing field instead.
        /// </summary>
        private BuyAmount _buyAmount
        {
            get { return _buyAmountValue; }
            set { _buyAmountValue = value; _buyAmountChosen = true; }
        }

        /// <summary>A breakpoint at most this many levels above the level paid for makes Next the default of a facility sheet.</summary>
        private const int DefaultNextWithin = 4;

        /// <summary>How long the launch control has to be held.</summary>
        private const float LaunchHoldSeconds = 0.6f;
        /// <summary>How long "Keep holding to launch" shows after a press too short to launch.</summary>
        private const float KeepHoldingSeconds = 2.5f;

        // ------------------------------------------------------------------ buy amount

        /// <summary>The row of the three buy amounts, with a plain "Next". Changing it rebuilds the panel.</summary>
        private void BuildBuyAmount(VisualElement parent) { BuildBuyAmount(parent, null); }

        /// <summary>
        /// The row of the three buy amounts. <paramref name="nextLabel"/> names the Next chip (a
        /// facility sheet with a breakpoint ahead: "To Twin Drills"); null for a plain "Next" (the
        /// Fleet tab and the Upgrades view). Changing the amount rebuilds the panel (the sheet keeps
        /// its scroll).
        /// </summary>
        private void BuildBuyAmount(VisualElement parent, string nextLabel)
        {
            var row = Add(parent, "row");
            BuyAmountButton(row, "buy-amount-1", Strings.T("hud.buy.x1"), BuyAmount.One);
            BuyAmountButton(row, "buy-amount-next", nextLabel ?? Strings.T("hud.buy.next"), BuyAmount.Next);
            BuyAmountButton(row, "buy-amount-max", Strings.T("hud.buy.max"), BuyAmount.Max);
        }

        private void BuyAmountButton(VisualElement row, string name, string text, BuyAmount amount)
        {
            bool selected = _buyAmount == amount;
            string label = text;
            // The choice is never told by colour alone: with status markers the selected one is marked in words too.
            if (selected && Settings.StatusMarkers) label = Strings.F("hud.buy.selected", label);
            Btn(row, name, label, (selected ? "btn-primary" : "btn-ghost") + " btn-small btn-flex", () =>
            {
                // A tap on the amount a default picked is a choice too.
                _buyAmountChosen = true;
                if (_buyAmount == amount) return;
                _buyAmount = amount;
                _app.StructureVersion++;
            });
        }

        /// <summary>
        /// The amount a new sheet opens with while the player has not chosen one in this session:
        /// on a facility sheet Next, when its breakpoint is at most four levels above the level paid
        /// for and the whole Next quote can be paid now (Next is all or nothing, so an unaffordable
        /// default would stall the first upgrade); x1 everywhere else. Never Next while a guide step
        /// is up (its instructions assume x1) or in the scripted checks (they set the amount
        /// themselves). Called by BuildSheet with <paramref name="newSheet"/> for a new sheet key;
        /// on a rebuild of the same sheet it only takes a default Next back to x1 once Next no longer
        /// qualifies (its breakpoint bought, or no longer affordable), never the other way. Writes
        /// the backing field, so it is not taken for the player's choice. Not saved.
        /// </summary>
        private void DefaultBuyAmount(bool newSheet)
        {
            if (_buyAmountChosen) return;
            if (!newSheet && _buyAmountValue != BuyAmount.Next) return;
            var pick = BuyAmount.One;
            var guide = GuideNow;
            bool guided = guide != null && (guide.Kind != GuideKind.None || !string.IsNullOrEmpty(guide.Hint));
            if (!_app.SmokeMode && !guided && _app.Tab == Tab.Map && !_app.GalaxyOpen && _app.FocusedBody >= 0 && _app.SelectedSlot >= 0)
            {
                var colony = G.FindColonyOnBody(_app.FocusedBody);
                var f = colony != null ? G.FindFacility(colony, _app.SelectedSlot) : null;
                if (f != null)
                {
                    int paid = G.FacilityLevelPaid(colony.Id, f.Slot);
                    int bp = paid > 0 ? G.NextFacilityBreakpoint(f.Type, paid) : 0;
                    if (bp > 0 && bp - paid <= DefaultNextWithin && G.QuoteFacilityBuy(colony.Id, f.Slot, BuyAmount.Next).Affordable) pick = BuyAmount.Next;
                }
            }
            if (newSheet || pick == BuyAmount.One) _buyAmountValue = pick;
        }

        /// <summary>True when two quotes would draw the same button (title, price and time).</summary>
        private static bool SameQuote(Game.BuyQuote a, Game.BuyQuote b)
        {
            return a.Levels == b.Levels && a.TargetLevel == b.TargetLevel && a.Credits == b.Credits && a.Alloy == b.Alloy && a.Ms == b.Ms;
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

        // ------------------------------------------------------------------ facility upgrade

        /// <summary>
        /// The facility sheet's upgrade for the selected amount: the amount row (its Next chip named
        /// after the breakpoint it reaches), the "act-upgrade" button for the levels the quote covers
        /// (also while an upgrade runs: buying queues behind it) and the queued levels. The next
        /// breakpoint is the ladder bar at the top of the card (BuildSlot, Hud.Ladder). v0.31.0: under
        /// the button, the power warning while the quote would slow the colony (PowerShortLine).
        /// </summary>
        private void BuildFacilityBuy(VisualElement sheet, int colonyId, int slot, Facility f, FacilityDef fdef)
        {
            var type = f.Type;
            int from = G.FacilityLevelPaid(colonyId, slot);
            int bp = from > 0 ? G.NextFacilityBreakpoint(type, from) : 0;
            BuildBuyAmount(sheet, bp > 0 ? Strings.F("hud.buy.to_breakpoint", Strings.BreakpointName(type, bp)) : null);
            var amount = _buyAmount;
            var q = G.QuoteFacilityBuy(colonyId, slot, amount);
            if (q.Levels > 0)
            {
                var shown = q;
                // The button buys exactly the level it names now, whatever arrived since (Game.UpgradeFacilityTo).
                var up = QuoteButton(sheet, "act-upgrade", "btn-amber", true, () => _app.Run(G.UpgradeFacilityTo(colonyId, slot, shown.TargetLevel, Now), Sfx.Buy));
                ShowQuote(up, FacilityBuyTitle(type, from, q), q);
                up.Button.SetEnabled(q.Affordable);
                bool kindChanged = false;
                // One quote per frame: it enables the button, and a quote that moved (Max follows the
                // credits; research moves every price) is drawn on the same button. Only a button
                // with nothing left to buy rebuilds the panel.
                _live.Add(() =>
                {
                    var now = G.QuoteFacilityBuy(colonyId, slot, amount);
                    if (now.Levels <= 0)
                    {
                        if (!kindChanged) { kindChanged = true; _app.StructureVersion++; }
                        return;
                    }
                    if (!SameQuote(now, shown))
                    {
                        shown = now;
                        ShowQuote(up, FacilityBuyTitle(type, G.FacilityLevelPaid(colonyId, slot), now), now);
                    }
                    SetEnabledLive(up.Button, now.Affordable);
                    UpdateQuoteShort(up);
                });
                // The whole price of the amount shown, so Next greyed out by its total still says why.
                ReasonLine(sheet, () => NeedText(shown.Credits, shown.Alloy, 0));
                // v0.31.0: past 10 a producer draws more power; say so before the buy slows the colony.
                PowerShortLine(sheet, colonyId, slot, () => shown.TargetLevel);   // Hud.Ladder
            }
            else
            {
                // Nothing to buy now (every level paid for): an upgrade that becomes possible again brings the button back.
                bool kindChanged = false;
                _live.Add(() =>
                {
                    if (kindChanged || G.QuoteFacilityBuy(colonyId, slot, amount).Levels <= 0) return;
                    kindChanged = true;
                    _app.StructureVersion++;
                });
            }
            int queued = Queued(f);
            if (queued > 0) Text(sheet, Strings.F("hud.buy.queued", queued), "sub");
        }

        /// <summary>
        /// A facility's next-breakpoint line: since v0.31.0 the ladder bar's text row ("next at Lv 20:
        /// Mantle Drill", counted from the last level paid for, or "Top of the ladder"); null when
        /// there is no facility (or no breakpoint below its ceiling). Read by the scripted smoke run.
        /// </summary>
        public string FacilityBreakpointText(int colonyId, int slot)
        {
            return FacilityLadderText(colonyId, slot);   // Hud.Upgrades
        }

        // ------------------------------------------------------------------ hauler upgrade

        /// <summary>
        /// A hauler card's upgrade for the selected amount ("hauler-upgrade-N" in the card's button
        /// row), drawn in place as its quote moves. The next breakpoint is the ladder at the top of
        /// the card (BuildFleet). Buying a breakpoint level is a reward moment: the breakpoint banner
        /// with its sound (Hud.Banner, BuyHaulerLevels).
        /// </summary>
        private void BuildHaulerBuy(VisualElement buttons, VisualElement card, Ship ship, int haulerNumber)
        {
            int shipId = ship.Id;
            var amount = _buyAmount;
            var q = G.QuoteHaulerBuy(shipId, amount);
            if (q.Levels > 0)
            {
                var shown = q;
                var up = QuoteButton(buttons, "hauler-upgrade-" + haulerNumber, "btn-amber btn-small btn-flex", false,
                                     () => BuyHaulerLevels(shipId, shown.TargetLevel, haulerNumber));
                ShowQuote(up, HaulerBuyTitle(ship.Level, q), q);
                up.Button.SetEnabled(HasColony() && q.Affordable);
                bool kindChanged = false;
                _live.Add(() =>
                {
                    var now = G.QuoteHaulerBuy(shipId, amount);
                    if (now.Levels <= 0)
                    {
                        if (!kindChanged) { kindChanged = true; _app.StructureVersion++; }
                        return;
                    }
                    if (!SameQuote(now, shown))
                    {
                        shown = now;
                        var s = G.FindShip(shipId);
                        ShowQuote(up, HaulerBuyTitle(s != null ? s.Level : 0, now), now);
                    }
                    SetEnabledLive(up.Button, HasColony() && now.Affordable);
                    UpdateQuoteShort(up);
                });
                ReasonLine(card, () => NeedText(shown.Credits, shown.Alloy, 0));
            }
        }

        /// <summary>
        /// Buys a hauler's levels up to <paramref name="target"/> (the Fleet card and the Upgrades
        /// view). Reaching its breakpoint is the same moment as a facility's: the breakpoint banner,
        /// which brings the breakpoint sound (the reward sound at half volume in Calm mode), the
        /// flash and the income roll as it shows (Hud.Banner), instead of a toast. If the banner has
        /// to wait behind another, the tap gets the plain confirm now. v0.31.0: the hauler's Lv 12
        /// (Titan Hull) is a ladder breakpoint instead (Hud.Ladder, LadderAnnounce: the ladder banner
        /// the first time in this save, else one toast line with Sfx.Ladder).
        /// </summary>
        private void BuyHaulerLevels(int shipId, int target, int haulerNumber)
        {
            var ship = G.FindShip(shipId);
            int bp = ship != null ? G.NextHaulerBreakpoint(ship.Level) : 0;
            bool reaches = bp > 0 && target >= bp;
            bool atOnce = BannerSlotEmpty();
            var result = G.UpgradeHaulerTo(shipId, target, Now);
            if (!reaches || result != Err.Ok)
            {
                _app.Run(result, Sfx.Buy);
                return;
            }
            _app.StructureVersion++;
            // v0.30.0: a breakpoint is felt as well as heard, when its banner shows (Hud.Banner BreakpointMoment).
            // The Next strip must not add its own sound for a goal this reached: the banner's (or the buy sound) is it.
            NoteActionSound();
            if (bp == HaulerLadderLevel)
            {
                var notice = new BreakpointNotice { ColonyId = -1, Slot = shipId, Type = FacilityType.None, Level = HaulerLadderLevel };
                bool banner = LadderAnnounce(new List<BreakpointNotice> { notice }, true);
                if (banner && !atOnce) AudioDirector.Fx(Sfx.Buy);
                return;
            }
            if (!HaulerBreakpointBanner(bp, haulerNumber)) AudioDirector.Fx(Sfx.Buy);
        }

        /// <summary>The hauler level that is a ladder breakpoint (v0.31.0, Titan Hull), as the interface fixes it.</summary>
        private const int HaulerLadderLevel = 12;

        /// <summary>True when nothing is in or waiting for the banner slot and no overlay covers it: a banner queued now shows at once.</summary>
        private bool BannerSlotEmpty()
        {
            return !BannerShown && !BreakpointBannerShown && _bannerQueue.Count == 0 && _bannerPending.Count == 0
                   && !OverlayOpen && (_bannerHost == null || _bannerHost.childCount == 0);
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
        /// scene launch ring (v0.30.0) as long; the Overdrive ring for 0.8 s.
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
        /// <summary>Time.unscaledTime until which "Keep holding, or tap Launch now" shows.</summary>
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

        /// <summary>
        /// The wobble of a hold control released too early (HudMotion.Shake): 8 units, 0.28 s, two
        /// half swings, so it is seen on a phone (the design's 2 units over 0.15 s moved about two
        /// device pixels). None under Reduced motion.
        /// </summary>
        private const float ShortTapShakePixels = 8f, ShortTapShakeSeconds = 0.28f, ShortTapShakeSwings = 2f;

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
        /// A launch hold released too early: the "keep holding" hint, and the control answers the
        /// short tap with a small wobble (none with Reduced motion, none in the scripted run).
        /// </summary>
        private void LaunchShortPress()
        {
            _keepHoldingUntil = Time.unscaledTime + KeepHoldingSeconds;
            var hold = _launchHoldButton;
            if (!Still && hold != null && hold.panel != null) HudMotion.Shake(hold, ShortTapShakePixels, ShortTapShakeSeconds, ShortTapShakeSwings);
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
                _launchHold = new HoldState { ShortPress = LaunchShortPress };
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
            var keep = Text(card, Strings.T("hud.launch.keep_holding_tap"), "sub warn");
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
        /// control and "launch-ring", 0.8 s on "od-ring"). False when there is no such control or it is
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

        /// <summary>True while "Keep holding, or tap Launch now" shows. Used by the scripted smoke run.</summary>
        public bool KeepHoldingShown { get { return Time.unscaledTime < _keepHoldingUntil; } }

        /// <summary>True when a button with this name is in the HUD and can be pressed. Used by the scripted smoke run.</summary>
        public bool ButtonReady(string name)
        {
            var b = _root.Q<Button>(name);
            return b != null && b.enabledInHierarchy;
        }
    }
}
