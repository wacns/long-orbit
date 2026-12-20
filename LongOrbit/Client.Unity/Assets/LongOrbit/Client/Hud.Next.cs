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
    /// with its ETA. Tapping a slot takes the player to where the goal is done; a reached goal
    /// celebrates for about 1.2 s and the slot refills. The readouts show credits per second
    /// (IncomeView) in the top bar and in the peek bar, rolling to each new value.
    ///
    /// The host elements belong to the HUD layout (Hud.cs, Hud.Peek.cs): Label "income-rate",
    /// Label "peek-income" and VisualElement "next-host". They are found by name, cached, and
    /// found again whenever a cached one is detached; the slots inside next-host are built here
    /// whenever the host is new or empty. With no host on screen this does nothing.
    /// Called every frame from UpdateGuide.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Goals and rates are worked out again at most this often (and at once on a rebuild or a new contract).</summary>
        private const float StripRefreshSeconds = 0.5f;
        /// <summary>How long a reached goal shows "Done" before its slot refills.</summary>
        private const float StripCelebrateSeconds = 1.2f;
        /// <summary>Time constant of the income smoothing: a jump settles in a few seconds.</summary>
        private const double StripIncomeSmoothSeconds = 1.2;
        /// <summary>A missing host is looked for again at most this often.</summary>
        private const float StripLookupSeconds = 0.5f;
        /// <summary>A completion within this long after a claim from the strip plays no second sound.</summary>
        private const float StripClaimQuietSeconds = 1.5f;

        private static readonly string[] StripSlotIds = { "now", "soon", "horizon" };

        private sealed class StripSlot
        {
            public int Index;
            public string Id;
            public Button Root;
            public Label Cap, Title, Eta;
            public Button Claim;
            /// <summary>The goal on show (during a celebration: the goal that was reached).</summary>
            public NextGoal Goal;
            /// <summary>The goal to show once the celebration ends.</summary>
            public NextGoal Pending;
            /// <summary>Unscaled time the celebration ends; 0 when none.</summary>
            public float CelebrateUntil;
        }

        private Label _stripIncomeRate, _stripPeekIncome;
        private VisualElement _stripHost;
        private readonly StripSlot[] _stripSlots = new StripSlot[3];
        private Action _stripIncomeRateRoll, _stripPeekIncomeRoll;
        private float _stripLookupAt, _stripRefreshAt, _stripClaimAt = -100f;
        private int _stripVersion = int.MinValue, _stripContract = -1, _stripClaimFrame = -1;
        private NextGoalSet _stripGoals;

        // Income: the measured target, the smoothed value and what the rollers show.
        private long _stripIncomeTarget = -1;
        private double _stripIncomeSmooth;
        private long _stripIncomeShown;
        private float _stripIncomeAt;
        private bool _stripIncomeStarted;

        /// <summary>The goals the strip was last filled from (null before the first fill). For checks and tools.</summary>
        public NextGoalSet StripGoals { get { return _stripGoals; } }

        /// <summary>Internal credits per second the readouts are rolling to, or -1 before the first measurement.</summary>
        public long StripIncomePerSecond { get { return _stripIncomeTarget; } }

        /// <summary>Per frame, from UpdateGuide.</summary>
        private void UpdateNextStrip()
        {
            if (_app == null || _root == null || G == null) return;
            float t = Time.unscaledTime;
            FindStripHosts(t);
            if (_stripIncomeRate == null && _stripPeekIncome == null && _stripHost == null) return;

            int contract = G.State.ContractIndex;
            // The scripted checks read the strip a few frames after a change: no throttle there.
            if (_stripGoals == null || Still || t >= _stripRefreshAt || _stripVersion != _builtVersion || _stripContract != contract)
            {
                _stripRefreshAt = t + StripRefreshSeconds;
                _stripVersion = _builtVersion;
                _stripContract = contract;
                var rates = IncomeView.Measure(G);
                _stripIncomeTarget = rates.CreditsPerSecond;
                _stripGoals = NextGoals.Pick(G, rates, GuideTabShown);
                if (_stripHost != null) FillStrip(_stripGoals, t);
            }

            UpdateStripIncome(t);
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
            bool detached = StripDetached(_stripIncomeRate) || StripDetached(_stripPeekIncome) || StripDetached(_stripHost);
            bool missing = _stripIncomeRate == null || _stripPeekIncome == null || _stripHost == null;
            bool emptyHost = _stripHost != null && _stripHost.childCount == 0;
            if (!detached && !emptyHost && (!missing || t < _stripLookupAt)) return;
            _stripLookupAt = t + StripLookupSeconds;

            var rate = _root.Q<Label>("income-rate");
            if (rate != _stripIncomeRate)
            {
                _stripIncomeRate = rate;
                _stripIncomeRateRoll = rate != null ? HudMotion.Roll(rate, () => _stripIncomeShown, StripIncomeText) : null;
            }
            var peek = _root.Q<Label>("peek-income");
            if (peek != _stripPeekIncome)
            {
                _stripPeekIncome = peek;
                _stripPeekIncomeRoll = peek != null ? HudMotion.Roll(peek, () => _stripIncomeShown, StripIncomeText) : null;
            }
            var host = _root.Q("next-host");
            if (host != _stripHost || (host != null && host.childCount == 0))
            {
                _stripHost = host;
                BuildStripSlots();
            }
        }

        private static string StripIncomeText(long perSecondInternal)
        {
            return Strings.F("income.rate", Format.Compact(perSecondInternal, Units.Credits));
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

        /// <summary>A reached goal: "Done: ..." with the done style, a flare and the completion chime, then the slot refills.</summary>
        private void CelebrateStripGoal(StripSlot slot, NextGoal reached, NextGoal next, float t)
        {
            slot.Goal = reached;
            slot.Pending = next;
            slot.CelebrateUntil = t + StripCelebrateSeconds;
            RemoveStripClaim(slot);
            StripSetLabel(slot.Title, Strings.F("next.celebrate", reached.Title));
            StripSetLabel(slot.Eta, "");
            slot.Root.AddToClassList("next-slot-done");
            if (!Settings.ReducedMotion) HudMotion.Flare(slot.Root, HudSkin.Gold);
            // A claim from the strip already played the reward sound.
            if (t - _stripClaimAt > StripClaimQuietSeconds) AudioDirector.Fx(Sfx.Complete);
        }

        private void ShowStripGoal(StripSlot slot, NextGoal goal)
        {
            if (slot == null || slot.Root == null) return;
            slot.Goal = goal;
            if (goal == null) { StripSetLabel(slot.Title, ""); StripSetLabel(slot.Eta, ""); RemoveStripClaim(slot); return; }
            StripSetLabel(slot.Title, goal.Title ?? "");
            StripSetLabel(slot.Eta, StripEtaText(goal));

            // The commission's Claim lives in the Soon slot (the quest pill is hidden in the commissions).
            bool claim = slot.Index == 1 && goal.Kind == NextGoalKind.Commission && goal.Ready;
            if (claim && slot.Claim == null)
            {
                slot.Claim = Btn(slot.Root, "next-claim", Strings.T("next.claim"), "btn-gold btn-small", () =>
                {
                    _stripClaimFrame = Time.frameCount;
                    _stripClaimAt = Time.unscaledTime;
                    if (_app.Run(G.ClaimContract(Now), Sfx.Reward) && !Still) HudMotion.Flare(_resbar, HudSkin.Gold);
                });
            }
            else if (!claim) RemoveStripClaim(slot);
        }

        private static void RemoveStripClaim(StripSlot slot)
        {
            if (slot.Claim == null) return;
            slot.Claim.RemoveFromHierarchy();
            slot.Claim = null;
        }

        /// <summary>
        /// The ETA line: "Ready", "in 4m 10s", "Waiting on income" for a price nothing is earning
        /// towards, or nothing for a goal with no estimate. "Ready" is written out, so the state
        /// never rests on colour alone.
        /// </summary>
        private static string StripEtaText(NextGoal goal)
        {
            if (goal.Ready) return Strings.T("next.eta.ready");
            if (goal.EtaSeconds > 0) return Strings.F("next.eta", Format.Duration(goal.EtaSeconds * 1000L));
            if (goal.EtaSeconds < 0 && (goal.HasCost || goal.Kind == NextGoalKind.Commission)) return Strings.T("next.eta.waiting");
            return "";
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
            // The Claim button inside the Soon slot already handled this tap.
            if (_stripClaimFrame == Time.frameCount) return;
            AudioDirector.Fx(Sfx.Tap);
            var goal = slot.CelebrateUntil > 0f ? slot.Pending : slot.Goal;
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
                    return;
                default:
                    StripGoToTab(goal.Tab);
                    return;
            }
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

        /// <summary>Smooths the measured income over a few seconds, rolls both readouts to it, and hides them while it is 0.</summary>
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
            _stripIncomeShown = (long)Math.Round(_stripIncomeSmooth);

            var display = _stripIncomeTarget > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            ShowStripIncome(_stripIncomeRate, _stripIncomeRateRoll, display);
            ShowStripIncome(_stripPeekIncome, _stripPeekIncomeRoll, display);
        }

        private static void ShowStripIncome(Label label, Action roll, DisplayStyle display)
        {
            if (label == null) return;
            if (label.style.display != display) label.style.display = display;
            if (display == DisplayStyle.Flex && roll != null) roll();
        }
    }
}
