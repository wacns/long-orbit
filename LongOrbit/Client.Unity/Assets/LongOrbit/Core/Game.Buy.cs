using System;

namespace LongOrbit.Core
{
    /// <summary>What the HUD's buy-amount buttons buy (v0.29.0): x1, Next (to the next breakpoint) or Max.</summary>
    public enum BuyAmount
    {
        /// <summary>One level.</summary>
        One = 0,
        /// <summary>Every level up to and including the next breakpoint, all or nothing (one level when no breakpoint is left).</summary>
        Next = 1,
        /// <summary>As many levels as can be paid for now, never past the next breakpoint.</summary>
        Max = 2,
    }

    /// <summary>
    /// Buying several levels at once (v0.29.0): the x1, Next and Max buttons (BuyAmount). The
    /// level-count commands (UpgradeLevels, UpgradeHaulerLevels, with BuyMax for as many as can be
    /// paid) are what the pacing simulator uses; the HUD quotes by BuyAmount and buys exactly the
    /// level it showed (UpgradeFacilityTo, UpgradeHaulerTo). A facility still builds
    /// one level at a time, each for its own build time; levels paid ahead wait in
    /// Facility.QueuedLevels and each starts at the exact end of the one before (ApplyDueJobs), so
    /// Level and UpgradeEndMs keep their meaning: the level being built is Level + 1. Hauler
    /// upgrades are instant, so all the levels apply at once. The legacy Upgrade and UpgradeHauler
    /// commands are unchanged.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>The "levels" argument for as many levels as can be paid for now.</summary>
        public const int BuyMax = 0;

        /// <summary>What a buy of several levels covers and costs. Whole units.</summary>
        public struct BuyQuote
        {
            /// <summary>Levels this buy covers; 0 only when nothing is left to buy.</summary>
            public int Levels;
            /// <summary>The level reached after them.</summary>
            public int TargetLevel;
            /// <summary>Credits, after research, summed over the levels.</summary>
            public long Credits;
            /// <summary>Station alloy, summed over the levels.</summary>
            public long Alloy;
            /// <summary>Total build time of the new levels in ms (0 for haulers).</summary>
            public long Ms;
            /// <summary>All of it can be paid now.</summary>
            public bool Affordable;
        }

        // ------------------------------------------------------------------ facilities

        /// <summary>
        /// Prices <paramref name="levels"/> more levels of a facility (BuyMax: as many as can be paid
        /// for now). Levels count from the last one already paid for: Level, plus the one being
        /// built, plus those queued behind it. Changes nothing.
        /// </summary>
        public BuyQuote QuoteFacilityUpgrade(int colonyId, int slot, int levels)
        {
            var c = FindColony(colonyId);
            var f = c != null ? FindFacility(c, slot) : null;
            if (f == null || levels < 0) return new BuyQuote();
            var def = Config.Facilities[f.Type];
            return Quote(FacilityLevelPaid(f), def.MaxLevel, levels, def);
        }

        /// <summary>
        /// Prices a buy-amount button of a facility (BuyAmount), counting from the last level paid
        /// for. Next and Max stop at the next breakpoint above that level. Changes nothing.
        /// </summary>
        public BuyQuote QuoteFacilityBuy(int colonyId, int slot, BuyAmount amount)
        {
            var c = FindColony(colonyId);
            var f = c != null ? FindFacility(c, slot) : null;
            if (f == null) return new BuyQuote();
            var def = Config.Facilities[f.Type];
            int from = FacilityLevelPaid(f);
            return QuoteAmount(from, def.MaxLevel, NextFacilityBreakpoint(f.Type, from), amount, def);
        }

        /// <summary>The highest level of a facility paid for (built, being built or queued); -1 when there is none.</summary>
        public int FacilityLevelPaid(int colonyId, int slot)
        {
            var c = FindColony(colonyId);
            var f = c != null ? FindFacility(c, slot) : null;
            return f == null ? -1 : FacilityLevelPaid(f);
        }

        /// <summary>
        /// Buys a facility's levels up to <paramref name="targetLevel"/>, counted from the last level
        /// paid for, all or nothing: the exact levels a buy button showed, whatever arrived meanwhile.
        /// NothingToDo when that level is already paid for.
        /// </summary>
        public Err UpgradeFacilityTo(int colonyId, int slot, int targetLevel, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            var f = FindFacility(c, slot);
            if (f == null) return Err.UnknownTarget;
            var def = Config.Facilities[f.Type];
            int from = FacilityLevelPaid(f);
            if (targetLevel <= from) return Err.NothingToDo;
            if (targetLevel > def.MaxLevel) return Err.MaxLevel;
            return BuyFacility(f, def, Quote(from, def.MaxLevel, targetLevel - from, def), nowMs);
        }

        /// <summary>
        /// Buys <paramref name="levels"/> more levels of a facility (BuyMax: as many as can be paid
        /// for now), paid at once. With nothing being built the first starts now and the rest are
        /// queued; with a level being built they are all queued behind it.
        /// </summary>
        public Err UpgradeLevels(int colonyId, int slot, int levels, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            var f = FindFacility(c, slot);
            if (f == null) return Err.UnknownTarget;
            if (levels < 0) return Err.InvalidArgument;
            // Priced after the settlement: it may just have finished the level being built.
            return BuyFacility(f, Config.Facilities[f.Type], QuoteFacilityUpgrade(colonyId, slot, levels), nowMs);
        }

        /// <summary>Pays for the quoted levels of a facility and starts or queues them (inside a command).</summary>
        private Err BuyFacility(Facility f, FacilityDef def, BuyQuote q, long nowMs)
        {
            if (q.Levels <= 0) return Err.MaxLevel;
            var funds = CheckFunds(q.Credits, q.Alloy, 0);
            if (funds != Err.Ok) return funds;
            PayFacility(f, def, q, nowMs);
            return Done();
        }

        /// <summary>
        /// Spends the quote and starts or queues its levels, with no checks and no Done: the caller
        /// checked the funds (BuyFacility, and Climb all for each of its segments in one command).
        /// </summary>
        private void PayFacility(Facility f, FacilityDef def, BuyQuote q, long nowMs)
        {
            Spend(q.Credits, q.Alloy, 0);
            NoteInvested(q.Credits);
            int queued = Math.Max(0, f.QueuedLevels) + q.Levels;
            if (f.UpgradeEndMs <= 0)
            {
                f.UpgradeEndMs = nowMs + BuildMs(def, f.Level + 1);
                queued--;
            }
            f.QueuedLevels = queued;
        }

        /// <summary>The highest level paid for: Level, the level being built and the levels queued behind it.</summary>
        private static int FacilityLevelPaid(Facility f)
        {
            return f.Level + (f.UpgradeEndMs > 0 ? 1 : 0) + Math.Max(0, f.QueuedLevels);
        }

        /// <summary>
        /// Starts the next queued level of a facility whose level just finished at <paramref name="endMs"/>,
        /// at that exact moment. Queued levels past the maximum (never bought that way) are dropped.
        /// </summary>
        private void StartQueuedLevel(Facility f, long endMs)
        {
            if (f.QueuedLevels <= 0) { f.QueuedLevels = 0; return; }
            var def = Config.Facilities[f.Type];
            if (f.Level >= def.MaxLevel) { f.QueuedLevels = 0; return; }
            f.QueuedLevels--;
            f.UpgradeEndMs = checked(endMs + BuildMs(def, f.Level + 1));
        }

        // ------------------------------------------------------------------ haulers

        /// <summary>Prices <paramref name="levels"/> more hauler levels (BuyMax: as many as can be paid for now). Changes nothing.</summary>
        public BuyQuote QuoteHaulerUpgrade(int shipId, int levels)
        {
            var ship = FindShip(shipId);
            if (ship == null || ship.Role != ShipRole.Hauler || levels < 0) return new BuyQuote();
            return Quote(ship.Level, Config.HaulerMaxLevel, levels, null);
        }

        /// <summary>Prices a buy-amount button of a hauler (BuyAmount); Next and Max stop at its next breakpoint. Changes nothing.</summary>
        public BuyQuote QuoteHaulerBuy(int shipId, BuyAmount amount)
        {
            var ship = FindShip(shipId);
            if (ship == null || ship.Role != ShipRole.Hauler) return new BuyQuote();
            return QuoteAmount(ship.Level, Config.HaulerMaxLevel, NextHaulerBreakpoint(ship.Level), amount, null);
        }

        /// <summary>
        /// Buys a hauler's levels up to <paramref name="targetLevel"/>, all or nothing: the exact
        /// levels a buy button showed. NothingToDo when the hauler is already there.
        /// </summary>
        public Err UpgradeHaulerTo(int shipId, int targetLevel, long nowMs)
        {
            Begin(nowMs);
            var ship = FindShip(shipId);
            if (ship == null) return Err.UnknownTarget;
            if (ship.Role != ShipRole.Hauler) return Err.NotAllowed;
            if (targetLevel <= ship.Level) return Err.NothingToDo;
            if (targetLevel > Config.HaulerMaxLevel) return Err.MaxLevel;
            return BuyHauler(ship, Quote(ship.Level, Config.HaulerMaxLevel, targetLevel - ship.Level, null));
        }

        /// <summary>Buys <paramref name="levels"/> more hauler levels (BuyMax: as many as can be paid for now). Hauler upgrades are instant.</summary>
        public Err UpgradeHaulerLevels(int shipId, int levels, long nowMs)
        {
            Begin(nowMs);
            var ship = FindShip(shipId);
            if (ship == null) return Err.UnknownTarget;
            if (ship.Role != ShipRole.Hauler) return Err.NotAllowed;
            if (levels < 0) return Err.InvalidArgument;
            return BuyHauler(ship, QuoteHaulerUpgrade(shipId, levels));
        }

        /// <summary>Pays for the quoted hauler levels and applies them at once (inside a command).</summary>
        private Err BuyHauler(Ship ship, BuyQuote q)
        {
            if (q.Levels <= 0) return Err.MaxLevel;
            var funds = CheckFunds(q.Credits, q.Alloy, 0);
            if (funds != Err.Ok) return funds;
            PayHauler(ship, q);
            return Done();
        }

        /// <summary>Spends the quote and applies the hauler's levels at once, with no checks and no Done (BuyHauler, Climb all).</summary>
        private void PayHauler(Ship ship, BuyQuote q)
        {
            Spend(q.Credits, q.Alloy, 0);
            NoteInvested(q.Credits);
            ship.Level = q.TargetLevel;
        }

        // ------------------------------------------------------------------ pricing

        /// <summary>
        /// A buy-amount button's quote: One is one level; Next every level up to the next breakpoint
        /// (one level when none is left); Max as many as can be paid, up to the next breakpoint (or
        /// the maximum level when none is left).
        /// </summary>
        private BuyQuote QuoteAmount(int from, int max, int breakpoint, BuyAmount amount, FacilityDef def)
        {
            switch (amount)
            {
                case BuyAmount.Next: return Quote(from, max, breakpoint > from ? breakpoint - from : 1, def);
                case BuyAmount.Max: return Quote(from, breakpoint > from ? Math.Min(breakpoint, max) : max, BuyMax, def);
                default: return Quote(from, max, 1, def);
            }
        }

        // A level's price: a facility's when def is set, else a hauler's. No delegates, so the HUD
        // can quote every frame without allocating.
        private long LevelCredits(FacilityDef def, int level) { return def != null ? FacilityCostCredits(def, level) : Config.HaulerUpgradeCredits(level); }
        private long LevelAlloy(FacilityDef def, int level) { return def != null ? Config.CostAlloy(def, level) : Config.HaulerUpgradeAlloy(level); }
        private long LevelMs(FacilityDef def, int level) { return def != null ? BuildMs(def, level) : 0L; }

        /// <summary>
        /// The shared quote: levels 1 or 10 (or any count) buy min(levels, left) or nothing, never
        /// part; BuyMax buys the largest number payable now, or quotes one level (not affordable)
        /// when none is, so a button can show the next price. Facility prices when
        /// <paramref name="def"/> is set, hauler prices when it is null.
        /// </summary>
        private BuyQuote Quote(int from, int max, int levels, FacilityDef def)
        {
            var q = new BuyQuote { TargetLevel = from };
            int left = Math.Max(0, max - from);
            if (left == 0) return q;
            long haveCredits = State.Credits, haveAlloy = State.Station.Alloy;
            int want = levels == BuyMax ? left : Math.Min(levels, left);
            long sumC = 0, sumA = 0, sumMs = 0;
            int payable = 0;
            long payC = 0, payA = 0, payMs = 0;
            checked
            {
                for (int i = 1; i <= want; i++)
                {
                    int target = from + i;
                    sumC += LevelCredits(def, target);
                    sumA += LevelAlloy(def, target);
                    sumMs += LevelMs(def, target);
                    bool canPay = sumC * Units.Credits <= haveCredits && sumA * Units.Alloy <= haveAlloy;
                    if (levels == BuyMax)
                    {
                        // Costs only grow with the level, so the first level not payable ends the run.
                        if (!canPay) break;
                        payable = i; payC = sumC; payA = sumA; payMs = sumMs;
                    }
                    else if (i == want)
                    {
                        q.Levels = want; q.TargetLevel = target; q.Credits = sumC; q.Alloy = sumA; q.Ms = sumMs; q.Affordable = canPay;
                        return q;
                    }
                }
            }
            if (payable > 0)
            {
                q.Levels = payable; q.TargetLevel = from + payable; q.Credits = payC; q.Alloy = payA; q.Ms = payMs; q.Affordable = true;
                return q;
            }
            // Nothing payable: the next level's price, so the button can show it.
            q.Levels = 1; q.TargetLevel = from + 1; q.Credits = LevelCredits(def, from + 1); q.Alloy = LevelAlloy(def, from + 1); q.Ms = LevelMs(def, from + 1); q.Affordable = false;
            return q;
        }
    }
}
