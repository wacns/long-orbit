using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Overdrive and the Trade Window (v0.30.0). Overdrive charges while the haulers deliver (one
    /// notch per OverdriveNotchSeconds productive ticks, OverdriveNotches to a charge, up to
    /// OverdriveMaxCharges) from the first breakpoint on, and firing a charge multiplies every sale
    /// by OverdriveSalePermille for OverdriveSeconds. A Trade convoy catch opens a Trade Window,
    /// which multiplies sales by TradeWindowSalePermille and stacks with Overdrive. See
    /// docs/BALANCE.md and the v0.30.0 design, sections 2.3-2.4.
    ///
    /// Determinism. The charge only grows inside the settlement (AccrueOverdrive, by the productive
    /// ticks of a step whose plan has a route home), capped with min(), so settling once or in pieces
    /// charges the same. A burn and a window end like jobs (NextJobEndMs, ApplyDueJobs). Both verbs
    /// unlock in NoteVerbUnlocks, at a command, a finished job or a load: the only moments their
    /// conditions can change. The boost reaches the economy through RebuildPlan (route Price and
    /// colony HarvestRate); MarketPrice, Sell, rewards and every measurement stay at the base.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>Productive ticks in one charge: OverdriveNotches x OverdriveNotchSeconds (600).</summary>
        public int OverdriveChargePerCharge { get { return Config.OverdriveNotches * Config.OverdriveNotchSeconds; } }

        /// <summary>True from the first breakpoint on, when the rules allow Overdrive.</summary>
        public bool OverdriveUnlocked { get { return Config.OverdriveEnabled && State.OverdriveFromMs > 0; } }

        /// <summary>The gauge's cap in productive ticks: OverdriveMaxCharges charges (1800).</summary>
        private long OverdriveChargeCap { get { return Math.Max(0, (long)Config.OverdriveMaxCharges * OverdriveChargePerCharge); } }

        /// <summary>Whole charges banked, 0 to OverdriveMaxCharges.</summary>
        public int OverdriveCharges()
        {
            int per = OverdriveChargePerCharge;
            if (!OverdriveUnlocked || per <= 0) return 0;
            return (int)Math.Min(Config.OverdriveMaxCharges, Math.Max(0, State.OverdriveCharge) / per);
        }

        /// <summary>The gauge is at its cap and has stopped charging.</summary>
        public bool OverdriveFull() { return OverdriveUnlocked && State.OverdriveCharge >= OverdriveChargeCap; }

        /// <summary>Notches of the charge under way, 0 to OverdriveNotches (all of them when a charge is banked).</summary>
        public int OverdriveNotchesFilled()
        {
            if (!OverdriveUnlocked || Config.OverdriveNotchSeconds <= 0) return 0;
            if (OverdriveCharges() >= 1) return Config.OverdriveNotches;
            return (int)Math.Min(Config.OverdriveNotches, Math.Max(0, State.OverdriveCharge) / Config.OverdriveNotchSeconds);
        }

        /// <summary>Productive seconds until the next charge; 0 when full or locked.</summary>
        public long OverdriveSecondsToNextCharge()
        {
            int per = OverdriveChargePerCharge;
            if (!OverdriveUnlocked || per <= 0 || OverdriveFull()) return 0;
            return per - Math.Max(0, State.OverdriveCharge) % per;
        }

        /// <summary>Seconds one charge burns: OverdriveSeconds, plus OverdriveBonusSeconds with milestone 44 (Overdrive Ace).</summary>
        public int OverdriveBurnSeconds()
        {
            return Config.OverdriveSeconds + (IsMilestoneUnlocked(MilestoneOverdriveAce) ? Config.OverdriveBonusSeconds : 0);
        }

        /// <summary>
        /// Charges a FireOverdrive(count) would spend now (at State.LastSettledMs); 0 when none can
        /// be fired: locked, nothing banked, or the running burn already holds OverdriveMaxCharges burns.
        /// </summary>
        public int OverdriveCanFire(int count)
        {
            if (!OverdriveUnlocked || count < 1) return 0;
            long burn = OverdriveBurnSeconds() * 1000L;
            if (burn <= 0) return 0;
            long cap = Config.OverdriveMaxCharges * burn;
            long t = State.LastSettledMs;
            long left = State.OverdriveEndMs > t ? State.OverdriveEndMs - t : 0;
            long room = Math.Max(0, (cap - left) / burn);
            return (int)Math.Min(Math.Min(count, OverdriveCharges()), room);
        }

        /// <summary>An Overdrive burn is running.</summary>
        public bool OverdriveActive { get { return State.OverdriveEndMs > 0; } }

        /// <summary>When the running burn ends (tick grid); 0 when none runs.</summary>
        public long OverdriveEndsMs { get { return State.OverdriveEndMs; } }

        /// <summary>A Trade Window is open.</summary>
        public bool TradeWindowActive { get { return State.TradeEndMs > 0; } }

        /// <summary>When the open Trade Window ends (tick grid); 0 when none is open.</summary>
        public long TradeWindowEndsMs { get { return State.TradeEndMs; } }

        /// <summary>
        /// What sales are multiplied by now, in permille: Overdrive (x5) times the Trade Window (x2),
        /// so 1000, 2000, 5000 or 10000. Always a whole multiple of 1000 (GameConfig.ValidateVerbs),
        /// so a boosted price is an exact multiple of the base.
        /// </summary>
        public int SaleBoostPermille()
        {
            long od = State.OverdriveEndMs > 0 ? Config.OverdriveSalePermille : 1000;
            long tw = State.TradeEndMs > 0 ? Config.TradeWindowSalePermille : 1000;
            long boost = Config.TradeWindowStacksAdditive ? od + tw - 1000 : od * tw / 1000;
            return (int)Math.Min(int.MaxValue, boost);
        }

        /// <summary>
        /// Fires up to <paramref name="count"/> banked charges at once (a command). Each charge adds
        /// OverdriveBurnSeconds to the burn, which starts now or extends the one running, up to
        /// OverdriveMaxCharges burns of time left. Locked: NotAllowed; count below 1 or nothing
        /// banked: NothingToDo; the burn already at its longest: Busy. A refused fire changes nothing.
        /// </summary>
        public Err FireOverdrive(long nowMs, int count = 1)
        {
            Begin(nowMs);
            if (!OverdriveUnlocked) return Err.NotAllowed;
            if (count < 1 || OverdriveCharges() == 0) return Err.NothingToDo;
            int n = OverdriveCanFire(count);
            if (n <= 0) return Err.Busy;

            long t = State.LastSettledMs;
            long burn = OverdriveBurnSeconds() * 1000L;
            long left = State.OverdriveEndMs > t ? State.OverdriveEndMs - t : 0;
            State.OverdriveCharge -= (long)n * OverdriveChargePerCharge;
            State.OverdriveEndMs = checked(t + left + n * burn);
            State.Stats.OverdrivesFired += n;
            return Done();   // rebuilds the plan: the boosted prices apply from this tick on
        }

        // ------------------------------------------------------------------ rules (private)

        /// <summary>Milestone ids whose perks the rules read (Milestones.cs, v0.30.0).</summary>
        private const int MilestoneCometChaser = 42, MilestoneSalvager = 43, MilestoneOverdriveAce = 44;

        /// <summary>
        /// Called after every economy step of the settlement with its productive ticks: charges the
        /// gauge by them while Overdrive is unlocked and a route delivers to the station, up to the
        /// cap. The plan is constant within a step and min(cap, a + x + y) = min(cap, min(cap, a + x) + y)
        /// for x, y >= 0, so the charge does not depend on how the settlement is split.
        /// </summary>
        private void AccrueOverdrive(long productiveTicks)
        {
            if (!OverdriveUnlocked || productiveTicks <= 0) return;
            bool delivers = false;
            foreach (var rp in Plan.Routes) if (rp.DeliveredStatIdx >= 0) { delivers = true; break; }
            if (!delivers) return;
            long cap = OverdriveChargeCap;
            long charge = Math.Max(0, State.OverdriveCharge);
            if (charge >= cap) return;
            State.OverdriveCharge = Math.Min(cap, charge + Math.Min(productiveTicks, cap));
        }

        /// <summary>
        /// Unlocks what has been earned (idempotent): Overdrive at the first breakpoint (a facility at
        /// or above its first breakpoint level, or a hauler at or above its first), half charged;
        /// Transients at TransientHaulersToUnlock haulers, which anchors their schedule at
        /// <paramref name="atMs"/>. Called in Done(), at the end of ApplyDueJobs and in LoadVerbs:
        /// facility levels only finish in ApplyDueJobs, and haulers only change by command.
        /// </summary>
        private void NoteVerbUnlocks(long atMs)
        {
            if (atMs <= 0) return;
            if (Config.OverdriveEnabled && State.OverdriveFromMs == 0 && BreakpointReached())
            {
                State.OverdriveFromMs = atMs;
                State.OverdriveCharge = Math.Min(OverdriveChargeCap, (long)Config.OverdriveFirstFillNotches * Config.OverdriveNotchSeconds);
            }
            if (Config.TransientsEnabled && State.TransientsFromMs == 0 && CountHaulers() >= Math.Max(1, Config.TransientHaulersToUnlock))
            {
                State.TransientsFromMs = atMs;
                State.CatchesToGolden = Config.GoldenFirstCatch;
            }
        }

        /// <summary>True when any facility type with breakpoints, or any hauler, has reached its first breakpoint.</summary>
        private bool BreakpointReached()
        {
            int facility = GameConfig.FirstBreakpoint(Config.FacilityBreakpoints);
            if (facility > 0)
                foreach (var c in State.Colonies)
                    foreach (var f in c.Facilities)
                        if (f.Level >= facility && GameConfig.HasBreakpoints(f.Type)) return true;
            int hauler = GameConfig.FirstBreakpoint(Config.HaulerBreakpoints);
            if (hauler > 0)
                foreach (var s in State.Ships)
                    if (s.Role == ShipRole.Hauler && s.Level >= hauler) return true;
            return false;
        }

        /// <summary>
        /// Adds <paramref name="seconds"/> to the Trade Window at tick <paramref name="atMs"/>: it
        /// starts now or extends the one open, and never has more than TradeWindowMaxSeconds left.
        /// </summary>
        private void AddTradeWindow(long atMs, long seconds)
        {
            if (seconds <= 0) return;
            long start = Math.Max(State.TradeEndMs, atMs);
            State.TradeEndMs = Math.Min(checked(start + seconds * 1000L), checked(atMs + Config.TradeWindowMaxSeconds * 1000L));
            if (State.TradeEndMs <= atMs) State.TradeEndMs = 0;
        }

        /// <summary>
        /// On load (Game.FromState): a save without the v0.30.0 fields (or with damaged ones) gets
        /// empty ones, and the verbs unlock if the game has already earned them, at its last
        /// settlement. Loading twice gives the same state.
        /// </summary>
        private void LoadVerbs()
        {
            var s = State;
            if (s.Catch == null) s.Catch = new TransientCatchState();
            if (s.DriftCaches == null) s.DriftCaches = new List<DriftCacheState>();
            s.DriftCaches.RemoveAll(c => c == null);
            while (s.DriftCaches.Count > Math.Max(0, Config.DriftCacheMax)) s.DriftCaches.RemoveAt(s.DriftCaches.Count - 1);
            if (s.OverdriveFromMs < 0) s.OverdriveFromMs = 0;
            if (s.OverdriveCharge < 0) s.OverdriveCharge = 0;
            if (s.OverdriveCharge > OverdriveChargeCap) s.OverdriveCharge = OverdriveChargeCap;
            if (s.OverdriveEndMs < 0) s.OverdriveEndMs = 0;
            if (s.TradeEndMs < 0) s.TradeEndMs = 0;
            if (s.TransientsFromMs < 0) s.TransientsFromMs = 0;
            if (s.TransientsDecided < 0) s.TransientsDecided = 0;
            if (s.TransientCaughtPlus1 < 0) s.TransientCaughtPlus1 = 0;
            if (s.LastCatchMs < 0) s.LastCatchMs = 0;
            if (s.Catch.ReturnMs < 0) s.Catch = new TransientCatchState();
            if (s.CatchesToGolden < 0) s.CatchesToGolden = 0;
            // Unlocked with no countdown (a hand-edited save): the golden comes after the catches it still owes.
            if (s.TransientsFromMs > 0 && s.CatchesToGolden == 0)
                s.CatchesToGolden = (int)Math.Max(1, Config.GoldenFirstCatch - Math.Max(0, s.Stats.TransientsCaught));
            NoteVerbUnlocks(s.LastSettledMs);
        }
    }
}
