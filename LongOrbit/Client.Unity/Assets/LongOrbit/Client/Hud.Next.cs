using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Next strip and the income readouts (v0.28.0 "Feel it").
    ///
    /// The strip shows three goals from NextGoals: Now (under two minutes), Soon (5 to 30 minutes,
    /// the commission once the authored contracts are done) and Horizon (hours to days), each
    /// with its ETA line (also the place, or a contract's progress). Tapping a slot takes the
    /// player to where the goal is done; tapping a contract or commission that is ready claims it
    /// (the commission has no other Claim: the quest pill steps aside in the commissions). A
    /// reached goal celebrates for about 1.2 s and the slot refills. The readouts show credits per
    /// second (IncomeView) in the top bar and in the peek bar, and alloy per minute under the
    /// alloy balance, rolling to each new value; a readout at 0 is hidden but keeps its place, so
    /// nothing around it moves when income starts or stops. After a breakpoint (v0.29.1) the
    /// credits readout shows the income roll for 2.5 s: the old rate struck through and the new
    /// one (see StartIncomeRoll).
    ///
    /// The host elements belong to the HUD layout (Hud.cs, Hud.Peek.cs): Labels "income-rate",
    /// "alloy-rate" and "peek-income", and VisualElement "next-host". They are found by name, cached, and
    /// found again whenever a cached one is detached; the slots inside next-host are built here
    /// whenever the host is new or empty. With no host on screen this does nothing.
    /// Called every frame from UpdateGuide.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Goals are picked again at most this often (and at once on a rebuild or a new contract).</summary>
        private const float StripRefreshSeconds = 1f;
        /// <summary>
        /// The rates (IncomeView.Measure, a side run of the economy that allocates a plan copy) are
        /// measured again at most this often, or at once on a rebuild or a new contract: between
        /// commands the flows do not change, only the balances the ETAs are worked out from.
        /// </summary>
        private const float StripRatesSeconds = 5f;
        /// <summary>How long a reached goal shows "Done" before its slot refills.</summary>
        private const float StripCelebrateSeconds = 1.2f;
        /// <summary>Time constant of the income smoothing: a jump settles in a few seconds.</summary>
        private const double StripIncomeSmoothSeconds = 1.2;
        /// <summary>A missing host is looked for again at most this often.</summary>
        private const float StripLookupSeconds = 0.5f;
        /// <summary>A goal reached within this long after a command played its own sound (GameApp.Run) plays no second sound.</summary>
        private const float StripClaimQuietSeconds = 1.5f;

        private static readonly string[] StripSlotIds = { "now", "soon", "horizon" };

        private sealed class StripSlot
        {
            public int Index;
            public string Id;
            public Button Root;
            public Label Cap, Title, Eta;
            /// <summary>The goal on show (during a celebration: the goal that was reached).</summary>
            public NextGoal Goal;
            /// <summary>The goal to show once the celebration ends.</summary>
            public NextGoal Pending;
            /// <summary>Unscaled time the celebration ends; 0 when none.</summary>
            public float CelebrateUntil;
        }

        private Label _stripIncomeRate, _stripPeekIncome, _stripAlloyRate;
        private VisualElement _stripHost;
        private readonly StripSlot[] _stripSlots = new StripSlot[3];
        private Action _stripIncomeRateRoll, _stripPeekIncomeRoll, _stripAlloyRateRoll;
        private float _stripLookupAt, _stripRefreshAt, _stripRatesAt, _actionSoundAt = -100f;
        private int _stripVersion = int.MinValue, _stripContract = -1;
        private NextGoalSet _stripGoals;
        private IncomeRates _stripRates;
        private long _stripAlloyShown;
        /// <summary>The alloy readout shows what the refineries make (no alloy reaching the station yet) rather than what is kept.</summary>
        private bool _stripAlloyMade;

        // Income: the measured target, the smoothed value and what the rollers show.
        private long _stripIncomeTarget = -1;
        private double _stripIncomeSmooth;
        private long _stripIncomeShown;
        private float _stripIncomeAt;
        private bool _stripIncomeStarted;

        /// <summary>How long the income roll after a breakpoint lasts, and how long its new number counts up.</summary>
        private const float IncomeRollSeconds = 2.5f, IncomeRollCountSeconds = 0.8f;
        /// <summary>The roll's text is never drawn smaller than this share of the readout's own size to fit its slot.</summary>
        private const float IncomeRollMinScale = 0.7f;
        /// <summary>The credits per second the "income-rate" readout showed on the last frame (0 before it showed any).</summary>
        private long _incomeShownLastFrame;
        // The roll: old value, when it began and ends (0 when none), the new value last written.
        private long _incomeRollOld, _incomeRollWritten = -1;
        private float _incomeRollStart, _incomeRollUntil, _incomeRollBaseSize;

        /// <summary>True during the income roll after a breakpoint (the readout under Credits shows the old rate struck through and the new one).</summary>
        public bool IncomeRollShown { get { return _incomeRollUntil > 0f; } }

        /// <summary>The goals the strip was last filled from (null before the first fill). For checks and tools.</summary>
        public NextGoalSet StripGoals { get { return _stripGoals; } }

        /// <summary>Internal credits per second the readouts are rolling to, or -1 before the first measurement.</summary>
        public long StripIncomePerSecond { get { return _stripIncomeTarget; } }

        /// <summary>
        /// Called by GameApp.Run when a command succeeded and played its own sound: a goal the strip
        /// then sees reached is celebrated without a second sound.
        /// </summary>
        public void NoteActionSound() { _actionSoundAt = Time.unscaledTime; }

        /// <summary>Per frame, from UpdateGuide.</summary>
        private void UpdateNextStrip()
        {
            if (_app == null || _root == null || G == null) return;
            float t = Time.unscaledTime;
            FindStripHosts(t);
            if (_stripIncomeRate == null && _stripPeekIncome == null && _stripAlloyRate == null && _stripHost == null) return;

            int contract = G.State.ContractIndex;
            // The scripted checks read the strip a few frames after a change: no throttle there.
            bool changed = _stripGoals == null || Still || _stripVersion != _builtVersion || _stripContract != contract;
            if (changed || t >= _stripRefreshAt)
            {
                _stripRefreshAt = t + StripRefreshSeconds;
                _stripVersion = _builtVersion;
                _stripContract = contract;
                if (changed || _stripRates == null || t >= _stripRatesAt)
                {
                    _stripRatesAt = t + StripRatesSeconds;
                    _stripRates = IncomeView.Measure(G);
                    _stripIncomeTarget = _stripRates.CreditsPerSecond;
                }
                _stripGoals = NextGoals.Pick(G, _stripRates, GuideTabShown);
                if (_stripHost != null) FillStrip(_stripGoals, t);
            }

            UpdateStripIncome(t);
            // At Large and Larger text only Now and Soon are shown, so their titles keep room to be read.
            // v0.30.0: the catch pill (Hud.Verbs) takes the Horizon slot's place while it is wanted.
            var horizon = _stripSlots[2];
            if (horizon != null && horizon.Root != null)
            {
                var display = TextSizeApplied == TextSize.Normal && !_peekCatchWanted ? DisplayStyle.Flex : DisplayStyle.None;
                if (horizon.Root.style.display != display) horizon.Root.style.display = display;
            }
            for (int i = 0; i < _stripSlots.Length; i++)
            {
                var slot = _stripSlots[i];
                if (slot == null || slot.CelebrateUntil <= 0f || t < slot.CelebrateUntil) continue;
                // The celebration is over: back to plain, with the newest goal.
                slot.CelebrateUntil = 0f;
                slot.Root.RemoveFromClassList("next-slot-done");
                ShowStripGoal(slot, slot.Pending ?? StripGoalFor(_stripGoals, i));
                slot.Pending = null;
            }
        }

        // ------------------------------------------------------------------ hosts

        private static bool StripDetached(VisualElement e) { return e != null && (e.panel == null || e.parent == null); }

        /// <summary>Finds the three hosts by name; again at once when a cached one is detached, else at most every StripLookupSeconds while one is missing.</summary>
        private void FindStripHosts(float t)
        {
            bool detached = StripDetached(_stripIncomeRate) || StripDetached(_stripPeekIncome) || StripDetached(_stripAlloyRate) || StripDetached(_stripHost);
            bool missing = _stripIncomeRate == null || _stripPeekIncome == null || _stripAlloyRate == null || _stripHost == null;
            bool emptyHost = _stripHost != null && _stripHost.childCount == 0;
            if (!detached && !emptyHost && (!missing || t < _stripLookupAt)) return;
            _stripLookupAt = t + StripLookupSeconds;

            var rate = _root.Q<Label>("income-rate");
            if (rate != _stripIncomeRate)
            {
                // A new readout (a rebuilt bar) during a roll: the roll ends on the old one.
                if (_incomeRollUntil > 0f) EndIncomeRoll();
                _stripIncomeRate = rate;
                // The income roll strikes the old rate through (rich text).
                if (rate != null) rate.enableRichText = true;
                _stripBoostShown = -1;   // the new label gets the boost look on the next frame
                _stripIncomeRateRoll = rate != null ? HudMotion.Roll(rate, () => _stripIncomeShown, StripIncomeText) : null;
            }
            var alloy = _root.Q<Label>("alloy-rate");
            if (alloy != _stripAlloyRate)
            {
                _stripAlloyRate = alloy;
                _stripAlloyRateRoll = alloy != null ? HudMotion.Roll(alloy, () => _stripAlloyShown, v => StripAlloyText(v, _stripAlloyMade)) : null;
            }
            var peek = _root.Q<Label>("peek-income");
            if (peek != _stripPeekIncome)
            {
                _stripPeekIncome = peek;
                _stripBoostShown = -1;
                _stripPeekIncomeRoll = peek != null ? HudMotion.Roll(peek, () => _stripIncomeShown, StripIncomeText) : null;
            }
            var host = _root.Q("next-host");
            if (host != _stripHost || (host != null && host.childCount == 0))
            {
                _stripHost = host;
                BuildStripSlots();
            }
        }

        /// <summary>
        /// The credits readout: "+12.5K/s", and while Overdrive or a Trade Window boosts sales
        /// (v0.30.0) the boosted rate with the multiplier after it, "+62.5K/s x5". The measured rate
        /// and every ETA stay at the base economy; only this display is boosted.
        /// </summary>
        private string StripIncomeText(long perSecondInternal)
        {
            string rate = Strings.F("income.rate", Format.Compact(perSecondInternal, Units.Credits));
            if (_stripBoostShown <= 1000) return rate;
            return rate + " " + Strings.F("verb.boost.suffix", Multiple(_stripBoostShown));
        }

        /// <summary>The sale boost (permille) the credits readouts show now; 1000 for none.</summary>
        private int _stripBoostShown = 1000;

        /// <summary>
        /// Internal alloy per second, shown per minute: "+12/min" for alloy kept at the station, or
        /// "12/min made" for what the refineries make while none reaches the station yet.
        /// </summary>
        private static string StripAlloyText(long perSecondInternal, bool made)
        {
            long perMinute = perSecondInternal > long.MaxValue / 60 ? long.MaxValue : perSecondInternal * 60;
            return Strings.F(made ? "income.made_min" : "income.rate_min", Format.Compact(perMinute, Units.Alloy));
        }

        /// <summary>The three slot buttons inside next-host, each with its caption, title and ETA lines.</summary>
        private void BuildStripSlots()
        {
            for (int i = 0; i < _stripSlots.Length; i++) _stripSlots[i] = null;
            if (_stripHost == null) return;
            if (_stripHost.childCount > 0) _stripHost.Clear();
            for (int i = 0; i < StripSlotIds.Length; i++)
            {
                string id = StripSlotIds[i];
                var slot = new StripSlot { Index = i, Id = id };
                // A plain Button, not Btn: exactly the strip's classes and one tap sound (OnStripTap).
                var b = new Button(() => OnStripTap(slot)) { name = "next-" + id, text = "" };
                b.AddToClassList("next-slot");
                b.AddToClassList("next-slot-" + id);
                HudMotion.Pressable(b);
                _stripHost.Add(b);
                slot.Root = b;
                slot.Cap = Text(b, Strings.T("next.cap." + id), "next-slot-cap");
                slot.Title = Text(b, "", "next-slot-title");
                slot.Eta = Text(b, "", "next-slot-eta");
                _stripSlots[i] = slot;
            }
            // Fill at once from the last goals (or on this frame's refresh), with no celebration.
            if (_stripGoals != null)
                for (int i = 0; i < _stripSlots.Length; i++) ShowStripGoal(_stripSlots[i], StripGoalFor(_stripGoals, i));
            else _stripRefreshAt = 0f;
        }

        private static NextGoal StripGoalFor(NextGoalSet set, int index)
        {
            if (set == null) return null;
            return index == 0 ? set.Now : index == 1 ? set.Soon : set.Horizon;
        }

        // ------------------------------------------------------------------ goals

        private void FillStrip(NextGoalSet set, float t)
        {
            for (int i = 0; i < _stripSlots.Length; i++)
            {
                var slot = _stripSlots[i];
                var next = StripGoalFor(set, i);
                if (slot == null || slot.Root == null || next == null) continue;
                if (slot.CelebrateUntil > 0f) { slot.Pending = next; continue; }
                var old = slot.Goal;
                if (!Still && old != null && old.Key != next.Key && NextGoals.IsDone(G, old))
                {
                    CelebrateStripGoal(slot, old, next, t);
                    continue;
                }
                ShowStripGoal(slot, next);
            }
        }

        /// <summary>
        /// A reached goal: "Done: ..." (a contract by its bare title, "Done: First Light") with the done
        /// style and a flare, then the slot refills. The completion chime plays only for a goal reached
        /// without a tap just before (a contract finishing by itself): a command that reached it already
        /// played its own sound (GameApp.Run, NoteActionSound).
        /// </summary>
        private void CelebrateStripGoal(StripSlot slot, NextGoal reached, NextGoal next, float t)
        {
            slot.Goal = reached;
            slot.Pending = next;
            slot.CelebrateUntil = t + StripCelebrateSeconds;
            StripSetLabel(slot.Title, Strings.F("next.celebrate", reached.Name ?? reached.Title));
            StripSetLabel(slot.Eta, "");
            slot.Root.RemoveFromClassList("next-slot-claim");
            slot.Root.AddToClassList("next-slot-done");
            if (!Settings.ReducedMotion) HudMotion.Flare(slot.Root, HudSkin.Gold);
            if (t - _actionSoundAt > StripClaimQuietSeconds) AudioDirector.Fx(Sfx.Complete);
        }

        private void ShowStripGoal(StripSlot slot, NextGoal goal)
        {
            if (slot == null || slot.Root == null) return;
            slot.Goal = goal;
            bool claim = goal != null && StripClaimable(goal);
            // A claimable contract or commission: the whole slot is its Claim, marked gold and in words.
            slot.Root.EnableInClassList("next-slot-claim", claim);
            if (goal == null) { StripSetLabel(slot.Title, ""); StripSetLabel(slot.Eta, ""); return; }
            string title = StripTitle(goal);
            StripSetLabel(slot.Title, title);
            // A commission's request is longer than the other titles: a smaller size keeps its amount in view.
            bool ask = goal.Kind == NextGoalKind.Commission;
            slot.Title.EnableInClassList("next-slot-title-long", ask && title.Length > StripTitleShort);
            slot.Title.EnableInClassList("next-slot-title-longer", ask && title.Length > StripTitleLong);
            StripSetLabel(slot.Eta, StripEtaText(goal));
        }

        /// <summary>
        /// A goal's title in its slot. A commission (v0.32.0, audit 30) reads as who asks for what
        /// and where ("Ellun foundry wants 150 alloy") instead of its title; its "Done:" line keeps the title.
        /// </summary>
        private string StripTitle(NextGoal goal)
        {
            if (goal.Kind == NextGoalKind.Commission)
            {
                var c = G.CurrentContract();
                if (c != null && c.IsCommission && G.State.ContractIndex == goal.Level) return Strings.CommissionAsk(c, CommissionPlace(c));
            }
            return goal.Title ?? "";
        }

        /// <summary>Where a commission comes from: one of the colony worlds by its number, or the station before there is one.</summary>
        private string CommissionPlace(ContractDef c)
        {
            var colonies = G.State.Colonies;
            if (colonies.Count == 0) return G.LocName(0);
            return G.BodyName(colonies[(c.Index % colonies.Count + colonies.Count) % colonies.Count].BodyId);
        }

        /// <summary>Characters of a slot title at its full size, and at the first smaller size (a commission request).</summary>
        private const int StripTitleShort = 22, StripTitleLong = 28;

        /// <summary>A contract or commission that can be claimed now, by a tap on its slot.</summary>
        private static bool StripClaimable(NextGoal goal)
        {
            return goal.Ready && (goal.Kind == NextGoalKind.Commission || goal.Kind == NextGoalKind.Contract);
        }

        /// <summary>
        /// The ETA line, with the state always in words (never colour alone):
        ///   - a contract or commission: its progress ("12.5K of 30K, in 4m 10s"), or once it is ready
        ///     what a tap claims ("Ready: tap for +500 credits");
        ///   - any other goal: "Ready", "in 4m 10s", or for a price nothing is earning towards what is
        ///     missing ("Waiting on income", "Needs a working Laboratory", "Needs alloy deliveries");
        ///   - a preview of the step after the current contract: "After First Light";
        /// after the place the goal is about, when it has one ("Ellun, Ready").
        /// </summary>
        private static string StripEtaText(NextGoal goal)
        {
            string eta;
            if (goal.After != null) eta = Strings.F("next.eta.after", goal.After);
            else if (goal.Kind == NextGoalKind.Contract || goal.Kind == NextGoalKind.Commission)
            {
                if (goal.Ready) eta = StripRewardText(goal);
                else
                {
                    string done = Format.Compact(goal.Done, 1), of = Format.Compact(goal.Goal, 1);
                    if (goal.Goal <= 0) eta = "";
                    else if (goal.EtaSeconds > 0) eta = Strings.F("next.eta.progress_in", done, of, Format.Duration(goal.EtaSeconds * 1000L));
                    else if (goal.EtaSeconds < 0 && goal.Short != null) eta = Strings.F("next.eta.join", Strings.F("next.eta.progress", done, of), StripShortText(goal.Short));
                    else eta = Strings.F("next.eta.progress", done, of);
                }
            }
            else if (goal.Ready) eta = Strings.T("next.eta.ready");
            else if (goal.EtaSeconds > 0) eta = Strings.F("next.eta", Format.Duration(goal.EtaSeconds * 1000L));
            else if (goal.EtaSeconds < 0 && goal.HasCost) eta = StripShortText(goal.Short);
            else eta = "";
            if (string.IsNullOrEmpty(goal.Place)) return eta;
            return eta.Length == 0 ? goal.Place : Strings.F("next.eta.join", goal.Place, eta);
        }

        /// <summary>What is missing for a price or a counter nothing is earning towards.</summary>
        private static string StripShortText(Res? res)
        {
            switch (res)
            {
                case Res.Data: return Strings.T("next.eta.needs_data");
                case Res.Alloy: return Strings.T("next.eta.needs_alloy");
                case Res.Ore: return Strings.T("next.eta.needs_ore");
                default: return Strings.T("next.eta.waiting");
            }
        }

        /// <summary>"Ready: tap for +500 credits, +20 data"; plain "Ready" with no reward.</summary>
        private static string StripRewardText(NextGoal goal)
        {
            string reward = "";
            if (goal.RewardCredits > 0) reward = Strings.F("hud.collect.credits", Format.Compact(goal.RewardCredits, 1));
            if (goal.RewardData > 0)
            {
                string data = Strings.F("hud.collect.data", Format.Compact(goal.RewardData, 1));
                reward = reward.Length == 0 ? data : reward + Strings.T("hud.collect.join") + data;
            }
            return reward.Length == 0 ? Strings.T("next.eta.ready") : Strings.F("next.eta.claim", reward);
        }

        private static void StripSetLabel(Label label, string text)
        {
            if (label == null) return;
            text = text ?? "";
            if (label.text != text) label.text = text;
            var display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (label.style.display != display) label.style.display = display;
        }

        // ------------------------------------------------------------------ taps

        private void OnStripTap(StripSlot slot)
        {
            var goal = slot.CelebrateUntil > 0f ? slot.Pending : slot.Goal;
            // A contract or commission that is ready: the tap claims it, with the quest pill's sound and flare.
            if (goal != null && StripClaimable(goal) && G.ContractReady() && G.State.ContractIndex == goal.Level)
            {
                if (_app.Run(G.ClaimContract(Now), Sfx.Reward) && !Still) HudMotion.Flare(_resbar, HudSkin.Gold);
                return;
            }
            AudioDirector.Fx(Sfx.Tap);
            StripGoTo(goal);
        }

        /// <summary>Takes the player to where a goal is done, with GameApp's selection calls only.</summary>
        private void StripGoTo(NextGoal goal)
        {
            if (goal == null) return;
            switch (goal.Kind)
            {
                case NextGoalKind.Contract:
                    // The guided contracts: the same place the guide points at, worked out here so
                    // the slot still leads somewhere with the Guidance setting off.
                    if (G.State.ContractIndex < Guide.GuidedContracts) StripGoToGuide(Guide.Next(G, GuideState()));
                    return;
                case NextGoalKind.Commission:
                case NextGoalKind.None:
                    return;
                case NextGoalKind.Survey:
                case NextGoalKind.Outpost:
                    StripGoToBody(goal.BodyId, -1, false);
                    return;
                case NextGoalKind.Build:
                case NextGoalKind.Upgrade:
                    // v0.29.0: a breakpoint goal several levels away opens with Next selected, the amount it priced.
                    if (goal.Kind == NextGoalKind.Upgrade && G.FacilityLevelPaid(goal.ColonyId, goal.Slot) + 1 < goal.Level) _buyAmount = BuyAmount.Next;
                    StripGoToBody(goal.BodyId, goal.Slot, true);
                    return;
                case NextGoalKind.Tier:
                    StripGoToBody(goal.BodyId, -1, true);
                    return;
                case NextGoalKind.Jump:
                    if (!_app.GalaxyOpen) _app.OpenGalaxy();
                    _app.SelectStar(goal.StarIndex);
                    return;
                case NextGoalKind.Station:
                    _app.SelectStation();
                    ShowCommandView(CommandView.Station);   // v0.32.0: the station card is in the Station view
                    return;
                default:
                    StripGoToTab(goal.Tab);
                    if (goal.Tab == NextGoals.TabCommand) ShowCommandView(CommandViewOf(goal));
                    return;
            }
        }

        /// <summary>
        /// The Command view a goal on that tab is done in (v0.32.0): the station, megaprojects and the
        /// build queue are in Station; milestones, the weekly event and commissions in Goals.
        /// </summary>
        private static CommandView CommandViewOf(NextGoal goal)
        {
            // Any other goal on the Command tab is something to claim (a milestone, an event tier, a commission).
            return goal.Kind == NextGoalKind.Station || goal.Kind == NextGoalKind.Megaproject ? CommandView.Station : CommandView.Goals;
        }

        private void StripGoToTab(string id)
        {
            switch (id)
            {
                case NextGoals.TabMap: _app.SetTab(Tab.Map); break;
                case NextGoals.TabColonies: _app.SetTab(Tab.Colonies); break;
                case NextGoals.TabFleet: _app.SetTab(Tab.Fleet); break;
                case NextGoals.TabResearch: _app.SetTab(Tab.Research); break;
                case NextGoals.TabCommand: _app.SetTab(Tab.Command); break;
            }
        }

        /// <summary>A world in its system view (selected), or its colony close-up (focused), optionally with a site picked.</summary>
        private void StripGoToBody(int bodyId, int slot, bool focus)
        {
            if (bodyId < 0 || G.FindBody(bodyId) == null) return;
            int system = WorldGenerator.SystemOf(bodyId);
            if (!G.IsSystemUnlocked(system)) return;
            if (_app.GalaxyOpen || system != _app.ViewSystem) _app.OpenSystem(system);
            if (focus && G.FindColonyOnBody(bodyId) != null)
            {
                if (_app.FocusedBody != bodyId) _app.FocusBody(bodyId);
                // A site of its own, or the colony panel (closing a site that was open).
                if (slot >= 0 || _app.SelectedSlot >= 0) _app.SelectSlot(slot);
                else _app.SetTab(Tab.Map);
                return;
            }
            if (_app.FocusedBody >= 0 && _app.FocusedBody != bodyId) _app.BackToSystem();
            _app.SelectBody(bodyId);
        }

        /// <summary>Where the guide points: its world target, or the tab of its button (a button on screen is already ringed).</summary>
        private void StripGoToGuide(GuideTarget target)
        {
            if (target == null) return;
            switch (target.Kind)
            {
                case GuideKind.Body: StripGoToBody(target.Id, -1, false); break;
                case GuideKind.Site: StripGoToBody(target.Id, target.Slot, true); break;
                case GuideKind.Star:
                    if (!_app.GalaxyOpen) _app.OpenGalaxy();
                    _app.SelectStar(target.Id);
                    break;
                case GuideKind.Button:
                {
                    GuideTab tab;
                    if (Guide.TabOfButton(target.Button, out tab)) StripGoToTab(GuideTabIds[(int)tab]);
                    else if (_guideButton != null) ScrollIntoView(_guideButton);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ income

        /// <summary>
        /// Smooths the measured income over a few seconds and rolls the credits readouts to it; the
        /// alloy readout shows the alloy kept per second. A readout at 0 is hidden with visibility, so
        /// it keeps its line and the resource bar never changes height (nothing under it moves).
        /// </summary>
        private void UpdateStripIncome(float t)
        {
            if (_stripIncomeTarget < 0) return;
            if (!_stripIncomeStarted || Still)
            {
                _stripIncomeStarted = true;
                _stripIncomeSmooth = _stripIncomeTarget;
            }
            else
            {
                double dt = Math.Min(0.25, Math.Max(0.0, t - _stripIncomeAt));
                _stripIncomeSmooth += (_stripIncomeTarget - _stripIncomeSmooth) * (1.0 - Math.Exp(-dt / StripIncomeSmoothSeconds));
                if (Math.Abs(_stripIncomeTarget - _stripIncomeSmooth) <= Math.Max(1.0, Math.Abs((double)_stripIncomeTarget) * 0.002)) _stripIncomeSmooth = _stripIncomeTarget;
            }
            _stripIncomeAt = t;
            // v0.30.0: the readouts show the boosted rate (display only) and say so; the measured
            // rates the ETAs use stay at base. A change of boost snaps both readouts to the new line.
            int boost = G.SaleBoostPermille();
            _stripIncomeShown = IncomeView.Boosted((long)Math.Round(_stripIncomeSmooth), G);
            if (boost != _stripBoostShown)
            {
                _stripBoostShown = boost;
                bool boosted = boost > 1000;
                foreach (var label in new[] { _stripIncomeRate, _stripPeekIncome })
                {
                    if (label == null) continue;
                    label.EnableInClassList("peek-income--boost", boosted);
                    label.text = StripIncomeText(_stripIncomeShown);
                }
                if (_stripPeekIncome != null && _stripPeekIncome.parent != null) _stripPeekIncome.parent.EnableInClassList("peek-income-col--boost", boosted);
            }

            // During the income roll the credits readout is the roll's (UpdateIncomeRoll), not the roller's.
            if (!UpdateIncomeRoll(t))
            {
                ShowStripIncome(_stripIncomeRate, _stripIncomeRateRoll, _stripIncomeTarget > 0);
                // What the readout shows this frame: the "old" value of a roll that starts before the next one.
                // At base (v0.30.0): the roll compares it with the measured rate, which a boost never touches.
                _incomeShownLastFrame = _stripIncomeRate != null && _stripIncomeTarget > 0 ? (long)Math.Round(_stripIncomeSmooth) : 0;
            }
            ShowStripIncome(_stripPeekIncome, _stripPeekIncomeRoll, _stripIncomeTarget > 0);
            // Alloy kept at the station; before any reaches it, what the refineries make, so a new
            // refinery reads as a trade (credits for alloy) from the moment it works.
            long kept = _stripRates != null ? _stripRates.AlloyPerSecond : 0, made = _stripRates != null ? _stripRates.AlloyProducedPerSecond : 0;
            bool showMade = kept <= 0 && made > 0;
            if (showMade != _stripAlloyMade && _stripAlloyRate != null)
            {
                // A different line: snap to it rather than roll from the other number.
                _stripAlloyMade = showMade;
                _stripAlloyRate.text = StripAlloyText(showMade ? made : kept, showMade);
            }
            _stripAlloyMade = showMade;
            _stripAlloyShown = showMade ? made : kept;
            // Hidden (keeping its line) while the alloy slot itself shows the refined rate (Hud.cs FlowSlot).
            ShowStripIncome(_stripAlloyRate, _stripAlloyRateRoll, _stripAlloyShown > 0 && !_alloySlotFlow);
        }

        private static void ShowStripIncome(Label label, Action roll, bool shown)
        {
            if (label == null) return;
            var visibility = shown ? Visibility.Visible : Visibility.Hidden;
            if (label.style.visibility != visibility) label.style.visibility = visibility;
            if (shown && roll != null) roll();
        }

        // ------------------------------------------------------------------ income roll (v0.29.1)

        /// <summary>
        /// A breakpoint banner call (Hud.Banner): for 2.5 s the readout under Credits shows the rate
        /// it showed on the frame before, struck through, and the new rate ("<s>+1.2K</s>  +2.4K/s"),
        /// the new number counting up from the old (static with Reduced motion, in Calm mode and in
        /// the scripted run). The new rate is measured here, at once, so the roll is decided now:
        /// none when the new rate is not higher (a breakpoint that adds no credits, or a game with
        /// no income). A second call during a roll keeps its old value and starts the time again.
        /// </summary>
        private void StartIncomeRoll(long before)
        {
            if (G == null) return;
            float t = Time.unscaledTime;
            _stripRates = IncomeView.Measure(G);
            _stripIncomeTarget = _stripRates.CreditsPerSecond;
            _stripRatesAt = t + StripRatesSeconds;
            _stripRefreshAt = 0f;   // the Next goals are picked again with the new rates
            long old = _incomeRollUntil > 0f ? _incomeRollOld : before;
            // No rise, or one too small to show (both read the same, "+1.2K"): no roll.
            if (_stripIncomeTarget <= old
                || string.Equals(Format.Compact(old, Units.Credits), Format.Compact(_stripIncomeTarget, Units.Credits), StringComparison.Ordinal)) return;
            // The readouts jump to the new rate (the old one is kept in _incomeRollOld): the plain
            // readout after the roll then starts at the new rate instead of easing up from below it,
            // which would read as the income falling back at the moment of the payoff.
            _stripIncomeSmooth = _stripIncomeTarget;
            _stripIncomeShown = _stripIncomeTarget;
            if (_incomeRollUntil <= 0f)
            {
                _incomeRollOld = old;
                _incomeRollStart = t;
                _incomeRollWritten = -1;
                _incomeRollBaseSize = 0f;
                // The line keeps its height while the roll runs, so the resource bar never moves.
                if (_stripIncomeRate != null)
                {
                    float h = _stripIncomeRate.layout.height;
                    if (!float.IsNaN(h) && h >= 1f) _stripIncomeRate.style.height = h;
                }
            }
            _incomeRollUntil = t + IncomeRollSeconds;
        }

        /// <summary>Per frame while a roll runs: writes the roll's text. False when no roll runs (then the roller shows the readout).</summary>
        private bool UpdateIncomeRoll(float t)
        {
            if (_incomeRollUntil <= 0f) return false;
            var label = _stripIncomeRate;
            // Over, or the rate fell back meanwhile: the plain readout again.
            if (t >= _incomeRollUntil || label == null || _stripIncomeTarget <= _incomeRollOld)
            {
                EndIncomeRoll();
                return false;
            }
            long target = _stripIncomeTarget, shown = target;
            if (!Still && !Settings.ReducedMotion && !Settings.CalmMode)
            {
                float u = Mathf.Clamp01((t - _incomeRollStart) / IncomeRollCountSeconds);
                u = 1f - (1f - u) * (1f - u) * (1f - u);   // ease out
                shown = _incomeRollOld + (long)Math.Round((target - _incomeRollOld) * (double)u);
            }
            if (label.style.visibility != Visibility.Visible) label.style.visibility = Visibility.Visible;
            if (shown == _incomeRollWritten && label.text != null && label.text.Length > 0) return true;
            _incomeRollWritten = shown;
            string text = Strings.F("hud.income.roll", Format.Compact(_incomeRollOld, Units.Credits), Format.Compact(shown, Units.Credits));
            if (label.text != text) label.text = text;
            FitIncomeRoll(label, text);
            return true;
        }

        /// <summary>
        /// The roll's text is about twice the plain readout's width: in a narrow slot (Larger text)
        /// it is drawn smaller, down to 70% of the readout's size, so it never runs into the ore slot.
        /// </summary>
        private void FitIncomeRoll(Label label, string text)
        {
            var slot = label.parent != null ? label.parent.parent : null;
            if (slot == null || label.panel == null) return;
            float room = slot.worldBound.xMax - label.worldBound.xMin - 4f;
            float size = label.resolvedStyle.fontSize;
            if (float.IsNaN(room) || room <= 0f || float.IsNaN(size) || size <= 0f) return;
            // The readout's own size (the USS one), taken before the roll draws anything smaller.
            if (_incomeRollBaseSize <= 0f) _incomeRollBaseSize = size;
            Vector2 measured = label.MeasureTextSize(text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
            if (float.IsNaN(measured.x) || measured.x <= room) return;
            float fitted = Mathf.Max(_incomeRollBaseSize * IncomeRollMinScale, Mathf.Floor(size * room / measured.x));
            if (fitted < size) label.style.fontSize = fitted;
        }

        /// <summary>The roll is over: the plain readout again, at once, with a fresh roller (its first update shows the true value).</summary>
        private void EndIncomeRoll()
        {
            _incomeRollUntil = 0f;
            _incomeRollWritten = -1;
            var label = _stripIncomeRate;
            if (label == null) return;
            label.style.fontSize = StyleKeyword.Null;
            label.style.height = StyleKeyword.Null;
            label.text = StripIncomeText(_stripIncomeShown);
            _stripIncomeRateRoll = HudMotion.Roll(label, () => _stripIncomeShown, StripIncomeText);
        }
    }
}
