using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// Buying several levels at once (v0.29.0): the x1, x10 and Max buttons. A facility still builds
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
            int from = FacilityLevelPaid(f);
            return Quote(from, def.MaxLevel, levels, t => FacilityCostCredits(def, t), t => Config.CostAlloy(def, t), t => BuildMs(def, t));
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
            var q = QuoteFacilityUpgrade(colonyId, slot, levels);
            if (q.Levels <= 0) return Err.MaxLevel;
            var funds = CheckFunds(q.Credits, q.Alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(q.Credits, q.Alloy, 0);
            NoteInvested(q.Credits);
            var def = Config.Facilities[f.Type];
            int queued = Math.Max(0, f.QueuedLevels) + q.Levels;
            if (f.UpgradeEndMs <= 0)
            {
                f.UpgradeEndMs = nowMs + BuildMs(def, f.Level + 1);
                queued--;
            }
            f.QueuedLevels = queued;
            return Done();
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
            return Quote(ship.Level, Config.HaulerMaxLevel, levels, t => Config.HaulerUpgradeCredits(t), t => Config.HaulerUpgradeAlloy(t), t => 0L);
        }

        /// <summary>Buys <paramref name="levels"/> more hauler levels (BuyMax: as many as can be paid for now). Hauler upgrades are instant.</summary>
        public Err UpgradeHaulerLevels(int shipId, int levels, long nowMs)
        {
            Begin(nowMs);
            var ship = FindShip(shipId);
            if (ship == null) return Err.UnknownTarget;
            if (ship.Role != ShipRole.Hauler) return Err.NotAllowed;
            if (levels < 0) return Err.InvalidArgument;
            var q = QuoteHaulerUpgrade(shipId, levels);
            if (q.Levels <= 0) return Err.MaxLevel;
            var funds = CheckFunds(q.Credits, q.Alloy, 0);
            if (funds != Err.Ok) return funds;

            Spend(q.Credits, q.Alloy, 0);
            NoteInvested(q.Credits);
            ship.Level = q.TargetLevel;
            return Done();
        }

        // ------------------------------------------------------------------ pricing

        /// <summary>
        /// The shared quote: levels 1 or 10 (or any count) buy min(levels, left) or nothing, never
        /// part; BuyMax buys the largest number payable now, or quotes one level (not affordable)
        /// when none is, so a button can show the next price.
        /// </summary>
        private BuyQuote Quote(int from, int max, int levels, Func<int, long> credits, Func<int, long> alloy, Func<int, long> ms)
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
                    sumC += credits(target);
                    sumA += alloy(target);
                    sumMs += ms(target);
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
            q.Levels = 1; q.TargetLevel = from + 1; q.Credits = credits(from + 1); q.Alloy = alloy(from + 1); q.Ms = ms(from + 1); q.Affordable = false;
            return q;
        }
    }
}
