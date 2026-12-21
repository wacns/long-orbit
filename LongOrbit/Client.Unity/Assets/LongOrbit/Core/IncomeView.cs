using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// What the economy earns per second right now, in internal units (Units.Credits per whole
    /// credit and so on), for the HUD's income readout and the Next strip's ETAs (v0.28.0).
    /// Presentation only: read-only on the game, never used by rules.
    /// </summary>
    public sealed class IncomeRates
    {
        /// <summary>Credits per second from sold deliveries to the station and from Gas Harvesters.</summary>
        public long CreditsPerSecond;
        /// <summary>
        /// Alloy per second the station's stock grows by now: what the alloy routes deliver and the
        /// station keeps at its current level (an unsold route until the station is full, a sold
        /// route until its sell reserve). 0 once the station holds all it keeps.
        /// </summary>
        public long AlloyPerSecond;
        /// <summary>Alloy per second delivered to the station, sold or kept (what an alloy commission counts).</summary>
        public long AlloyDeliveredPerSecond;
        /// <summary>
        /// Alloy per second the refineries make, in the last tick (a refinery whose output store is
        /// full makes none), whether or not it is hauled home yet: with no alloy route the refinery's
        /// work is visible before any alloy reaches the station.
        /// </summary>
        public long AlloyProducedPerSecond;
        /// <summary>Ore per second extracted on every colony in the last tick (what an ore commission counts).</summary>
        public long OrePerSecond;
        /// <summary>Research data per second from every laboratory.</summary>
        public long DataPerSecond;

        public static readonly IncomeRates Zero = new IncomeRates();

        /// <summary>
        /// Every alloy route into the station's stock: what it brings per second while the station
        /// has room for it, and the level up to which the station keeps it. Null when not measured
        /// (rates built by hand, or the overflow fallback): then <see cref="AlloyPerSecond"/> stands for every level.
        /// </summary>
        internal long[] AlloyRoutePerSecond, AlloyRouteKeepsTo;

        /// <summary>
        /// Alloy per second the station's stock grows by while it is just below <paramref name="level"/>
        /// (internal units): the routes that keep alloy up to at least that level. Read before the
        /// station's limits are reached, so a station that will fill up on the way is not averaged down.
        /// </summary>
        public long AlloyFillPerSecond(long level)
        {
            if (AlloyRoutePerSecond == null || AlloyRouteKeepsTo == null) return AlloyPerSecond;
            long sum = 0;
            for (int i = 0; i < AlloyRoutePerSecond.Length && i < AlloyRouteKeepsTo.Length; i++)
                if (AlloyRouteKeepsTo[i] >= level)
                {
                    long add = AlloyRoutePerSecond[i];
                    sum = add > 0 && sum > long.MaxValue - add ? long.MaxValue : sum + add;
                }
            return sum;
        }
    }

    /// <summary>
    /// Per-second rates and "time until affordable" from the current state and economy plan.
    ///
    /// Credits per second is the sum, over the routes that deliver to the station and sell
    /// (RoutePlan.Sold), of what each moves per tick times its Price, plus every colony's
    /// HarvestRate, with one tick being Units.TickMs. "Moves per tick" is what the route really
    /// carries, not its capacity: a route whose extractor cannot keep up carries the extractor's
    /// output, and a route that is filling a sell reserve sells only the overflow. That is
    /// measured by running the economy on a copy of the plan (as Game.MeasureRates does for the
    /// weekly events), from the station's stock and empty colony stores (a stockpile being hauled
    /// away is not income): <see cref="WarmupSeconds"/> to settle the flows, then the average over
    /// <see cref="MeasureSeconds"/>. The station relief grant is left out (it is a safety net, not
    /// income). Alloy kept at the station is read per route once the flows have settled, with the
    /// level up to which the station keeps each route's alloy, so a station that fills to its
    /// reserve or its cap during the window does not average the rate down. Ore per second is the
    /// last tick's extraction. Nothing in the game changes.
    /// </summary>
    public static class IncomeView
    {
        /// <summary>Seconds run before measuring, so a buffer that starts empty does not read as no income.</summary>
        public const int WarmupSeconds = 60;
        /// <summary>Seconds averaged over.</summary>
        public const int MeasureSeconds = 600;

        /// <summary>Every rate at once (one side run of the economy). Never null.</summary>
        public static IncomeRates Measure(Game g)
        {
            if (g == null || g.Plan == null) return IncomeRates.Zero;
            var rates = new IncomeRates { DataPerSecond = LabPerSecond(g) };
            try
            {
                Simulated(g, rates);
            }
            catch (OverflowException)
            {
                // Balances near the limit of a long: fall back to the plan's last tick, clamped.
                rates.CreditsPerSecond = LastTickCredits(g);
                rates.AlloyPerSecond = 0;
                rates.AlloyRoutePerSecond = null;
                rates.AlloyRouteKeepsTo = null;
                rates.AlloyDeliveredPerSecond = 0;
                rates.AlloyProducedPerSecond = 0;
                rates.OrePerSecond = 0;
            }
            return rates;
        }

        /// <summary>Internal credits per second (see the class summary).</summary>
        public static long CreditsPerSecond(Game g) { return Measure(g).CreditsPerSecond; }

        /// <summary>Internal research data per second: every laboratory's LabRate, per tick.</summary>
        public static long DataPerSecond(Game g) { return g == null || g.Plan == null ? 0 : LabPerSecond(g); }

        /// <summary>
        /// A measured rate as the income readout shows it while sales are boosted (v0.30.0):
        /// perSecond x Game.SaleBoostPermille / 1000, rounded toward zero and saturating at the long
        /// range. Display only: every measurement and ETA stays at the base economy. Exactly
        /// perSecond when nothing boosts sales or there is no game.
        /// </summary>
        public static long Boosted(long perSecond, Game g)
        {
            int permille = g == null ? 1000 : g.SaleBoostPermille();
            if (permille == 1000 || perSecond == 0) return perSecond;
            if (permille <= 0) return 0;
            bool negative = perSecond < 0;
            long a = negative ? (perSecond == long.MinValue ? long.MaxValue : -perSecond) : perSecond;
            // a x p / 1000 split so no intermediate product overflows: whole x p + rest x p / 1000.
            long whole = a / 1000, rest = a % 1000, result;
            if (whole > long.MaxValue / permille) result = long.MaxValue;
            else
            {
                long high = whole * permille, low = rest * permille / 1000;
                result = high > long.MaxValue - low ? long.MaxValue : high + low;
            }
            return negative ? -result : result;
        }

        /// <summary>
        /// Seconds until the current balances reach a price at the current rates. The price is in
        /// display units, as Definitions and the Game's cost queries give it (150 credits, 20 alloy,
        /// 145 data). 0 when it is affordable now; -1 when a resource that is short has no income.
        /// </summary>
        public static long SecondsToAfford(Game g, long credits, long alloy, long data)
        {
            return SecondsToAfford(g, Measure(g), credits, alloy, data);
        }

        /// <summary>As <see cref="SecondsToAfford(Game,long,long,long)"/>, with rates measured once for many prices.</summary>
        public static long SecondsToAfford(Game g, IncomeRates rates, long credits, long alloy, long data)
        {
            if (g == null) return -1;
            if (rates == null) rates = IncomeRates.Zero;
            long worst = 0;
            if (!Accumulate(ref worst, SecondsToReach(g.State.Credits, Mul(credits, Units.Credits), rates.CreditsPerSecond))) return -1;
            long alloyNeed = Mul(alloy, Units.Alloy);
            if (!Accumulate(ref worst, SecondsToReach(g.State.Station.Alloy, alloyNeed, rates.AlloyFillPerSecond(alloyNeed)))) return -1;
            if (!Accumulate(ref worst, SecondsToReach(g.State.ResearchData, Mul(data, Units.Data), rates.DataPerSecond))) return -1;
            return worst;
        }

        /// <summary>
        /// The resource of a price that is short with nothing coming in, so the price is never met at
        /// the current rates (<see cref="SecondsToAfford(Game,IncomeRates,long,long,long)"/> is -1):
        /// credits first, then data, then alloy. Null when every short resource has a rate.
        /// </summary>
        public static Res? ShortWithNoIncome(Game g, IncomeRates rates, long credits, long alloy, long data)
        {
            if (g == null) return Res.Credits;
            if (rates == null) rates = IncomeRates.Zero;
            if (SecondsToReach(g.State.Credits, Mul(credits, Units.Credits), rates.CreditsPerSecond) < 0) return Res.Credits;
            if (SecondsToReach(g.State.ResearchData, Mul(data, Units.Data), rates.DataPerSecond) < 0) return Res.Data;
            long alloyNeed = Mul(alloy, Units.Alloy);
            if (SecondsToReach(g.State.Station.Alloy, alloyNeed, rates.AlloyFillPerSecond(alloyNeed)) < 0) return Res.Alloy;
            return null;
        }

        /// <summary>
        /// Seconds until <paramref name="have"/> reaches <paramref name="need"/> at
        /// <paramref name="perSecond"/> (all in the same units), rounded up. 0 when already there,
        /// -1 when short with no rate.
        /// </summary>
        public static long SecondsToReach(long have, long need, long perSecond)
        {
            if (need <= have) return 0;
            if (perSecond <= 0) return -1;
            long gap = need - have;
            if (gap < 0) gap = long.MaxValue;   // the subtraction overflowed: as far away as it gets
            return gap / perSecond + (gap % perSecond != 0 ? 1 : 0);
        }

        // ------------------------------------------------------------------ helpers

        private static bool Accumulate(ref long worst, long seconds)
        {
            if (seconds < 0) return false;
            if (seconds > worst) worst = seconds;
            return true;
        }

        /// <summary>a * b, saturating at long.MaxValue for the non-negative amounts used here.</summary>
        private static long Mul(long a, long b)
        {
            if (a <= 0 || b <= 0) return 0;
            return a > long.MaxValue / b ? long.MaxValue : a * b;
        }

        private static long LabPerSecond(Game g)
        {
            long perTick = 0;
            foreach (var c in g.Plan.Colonies) perTick = Add(perTick, c.LabRate);
            return PerSecond(perTick);
        }

        private static long PerSecond(long perTick)
        {
            long ticksPerSecond = Math.Max(1, 1000 / Units.TickMs);
            return Mul(perTick, ticksPerSecond);
        }

        private static long Add(long a, long b)
        {
            long s = a + b;
            return (b > 0 && s < a) ? long.MaxValue : s;
        }

        /// <summary>Overflow fallback: the last tick's sales and gas, clamped, ignoring any reserve.</summary>
        private static long LastTickCredits(Game g)
        {
            long perTick = 0;
            // At the base price and harvest (v0.30.0), like the measurement it stands in for.
            foreach (var r in g.Plan.Routes)
                if (r.Sold && r.DeliveredStatIdx >= 0) perTick = Add(perTick, Mul(r.LastMoved, BaseOf(r)));
            foreach (var c in g.Plan.Colonies) perTick = Add(perTick, Math.Max(0, c.HarvestBase));
            return PerSecond(perTick);
        }

        /// <summary>A route's unboosted price; a plan built by hand leaves BasePrice at 0, which reads as Price.</summary>
        private static long BaseOf(RoutePlan r) { return r.BasePrice != 0 ? r.BasePrice : r.Price; }

        /// <summary>The economy on a copy of the plan and of the balances: warm up, then average.</summary>
        private static void Simulated(Game g, IncomeRates rates)
        {
            var src = g.Plan;
            var plan = new EconomyPlan
            {
                Colonies = new ColonyPlan[src.Colonies.Length],
                Routes = new RoutePlan[src.Routes.Length],
                StationOreCap = src.StationOreCap,
                StationAlloyCap = src.StationAlloyCap,
                RefineRatio = src.RefineRatio,
                // Relief is a floor for a broke player, not income.
                ReliefRate = 0,
                ReliefFloor = 0,
                VectorSize = src.VectorSize,
            };
            // Every measurement is at the base economy (v0.30.0): an Overdrive or a Trade Window
            // running now shows only in the readout (Boosted), never in a rate or an ETA.
            for (int i = 0; i < plan.Colonies.Length; i++)
            {
                plan.Colonies[i] = src.Colonies[i].Copy();
                plan.Colonies[i].HarvestRate = plan.Colonies[i].HarvestBase;
            }
            for (int i = 0; i < plan.Routes.Length; i++)
            {
                plan.Routes[i] = src.Routes[i].Copy();
                plan.Routes[i].Price = BaseOf(plan.Routes[i]);
            }

            var s = g.State;
            var v = new long[Math.Max(plan.VectorSize, EconomyPlan.VColonyBase)];
            v[EconomyPlan.VCredits] = s.Credits;
            v[EconomyPlan.VData] = s.ResearchData;
            v[EconomyPlan.VStationOre] = s.Station.Ore;
            v[EconomyPlan.VStationAlloy] = s.Station.Alloy;
            // Lifetime counters start at 0 here: only their growth is read. The colonies' stocks
            // start empty too, so a stockpile being hauled away does not read as income: the
            // readout is the steady flow the buildings and haulers keep up.

            long ticksPerSecond = Math.Max(1, 1000 / Units.TickMs);
            Economy.Simulate(v, plan, WarmupSeconds * ticksPerSecond);
            long credits = v[EconomyPlan.VStatCreditsIncome];
            long alloyDelivered = v[EconomyPlan.VStatAlloyDelivered];
            // The alloy routes into the station, once their flows have settled: what each brings per
            // tick and up to what level the station keeps it. Read here rather than averaged over the
            // window, since the station reaching its reserve or its cap inside the window would
            // average the rate down (and to 0 for a station that is already full).
            ReadAlloyRoutes(plan, g.State.Station.Alloy, ticksPerSecond, rates);
            Economy.Simulate(v, plan, MeasureSeconds * ticksPerSecond);
            checked
            {
                rates.CreditsPerSecond = Math.Max(0, (v[EconomyPlan.VStatCreditsIncome] - credits) / MeasureSeconds);
                rates.AlloyDeliveredPerSecond = Math.Max(0, (v[EconomyPlan.VStatAlloyDelivered] - alloyDelivered) / MeasureSeconds);
            }
            // Extraction as it really runs now (a full store holds it back), from the last tick.
            long extracted = 0, refined = 0;
            foreach (var cp in src.Colonies)
            {
                extracted = Add(extracted, Math.Max(0, cp.LastExtract));
                refined = Add(refined, Math.Max(0, cp.LastRefineOut));
            }
            rates.OrePerSecond = PerSecond(extracted);
            rates.AlloyProducedPerSecond = PerSecond(refined);
        }

        /// <summary>
        /// Every route into the station's alloy stock, from the plan copy after the warm-up: its
        /// delivery per second (a route the station is full for moves nothing then, and the station
        /// is at that route's limit) and the level up to which the station keeps it (the station's
        /// cap for an unsold route, the sell reserve for a sold one; a sold route with no reserve
        /// keeps nothing). AlloyPerSecond is then the fill rate at the station's current level.
        /// </summary>
        private static void ReadAlloyRoutes(EconomyPlan plan, long stationAlloy, long ticksPerSecond, IncomeRates rates)
        {
            int n = 0;
            foreach (var r in plan.Routes) if (r.DstIdx == EconomyPlan.VStationAlloy) n++;
            rates.AlloyRoutePerSecond = new long[n];
            rates.AlloyRouteKeepsTo = new long[n];
            int i = 0;
            foreach (var r in plan.Routes)
            {
                if (r.DstIdx != EconomyPlan.VStationAlloy) continue;
                rates.AlloyRoutePerSecond[i] = Mul(Math.Max(0, r.LastMoved), ticksPerSecond);
                rates.AlloyRouteKeepsTo[i] = r.Sold ? Math.Max(0, r.Reserve) : r.DstCap;
                i++;
            }
            // Kept now: the routes that keep alloy above the current level.
            rates.AlloyPerSecond = rates.AlloyFillPerSecond(stationAlloy + 1);
        }
    }
}
