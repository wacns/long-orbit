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
        /// <summary>Alloy per second that stays at the station (delivered and not sold).</summary>
        public long AlloyPerSecond;
        /// <summary>Alloy per second delivered to the station, sold or kept (what an alloy commission counts).</summary>
        public long AlloyDeliveredPerSecond;
        /// <summary>Ore per second extracted on every colony in the last tick (what an ore commission counts).</summary>
        public long OrePerSecond;
        /// <summary>Research data per second from every laboratory.</summary>
        public long DataPerSecond;

        public static readonly IncomeRates Zero = new IncomeRates();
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
    /// income). Ore per second is the last tick's extraction. Nothing in the game changes.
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
                rates.AlloyDeliveredPerSecond = 0;
                rates.OrePerSecond = 0;
            }
            return rates;
        }

        /// <summary>Internal credits per second (see the class summary).</summary>
        public static long CreditsPerSecond(Game g) { return Measure(g).CreditsPerSecond; }

        /// <summary>Internal research data per second: every laboratory's LabRate, per tick.</summary>
        public static long DataPerSecond(Game g) { return g == null || g.Plan == null ? 0 : LabPerSecond(g); }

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
            if (!Accumulate(ref worst, SecondsToReach(g.State.Station.Alloy, Mul(alloy, Units.Alloy), rates.AlloyPerSecond))) return -1;
            if (!Accumulate(ref worst, SecondsToReach(g.State.ResearchData, Mul(data, Units.Data), rates.DataPerSecond))) return -1;
            return worst;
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
            foreach (var r in g.Plan.Routes)
                if (r.Sold && r.DeliveredStatIdx >= 0) perTick = Add(perTick, Mul(r.LastMoved, r.Price));
            foreach (var c in g.Plan.Colonies) perTick = Add(perTick, Math.Max(0, c.HarvestRate));
            return PerSecond(perTick);
        }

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
            for (int i = 0; i < plan.Colonies.Length; i++) plan.Colonies[i] = src.Colonies[i].Copy();
            for (int i = 0; i < plan.Routes.Length; i++) plan.Routes[i] = src.Routes[i].Copy();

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
            long alloyKept = v[EconomyPlan.VStationAlloy];
            long alloyDelivered = v[EconomyPlan.VStatAlloyDelivered];
            Economy.Simulate(v, plan, MeasureSeconds * ticksPerSecond);
            checked
            {
                rates.CreditsPerSecond = Math.Max(0, (v[EconomyPlan.VStatCreditsIncome] - credits) / MeasureSeconds);
                rates.AlloyPerSecond = Math.Max(0, (v[EconomyPlan.VStationAlloy] - alloyKept) / MeasureSeconds);
                rates.AlloyDeliveredPerSecond = Math.Max(0, (v[EconomyPlan.VStatAlloyDelivered] - alloyDelivered) / MeasureSeconds);
            }
            // Extraction as it really runs now (a full store holds it back), from the last tick.
            long extracted = 0;
            foreach (var cp in src.Colonies) extracted = Add(extracted, Math.Max(0, cp.LastExtract));
            rates.OrePerSecond = PerSecond(extracted);
        }
    }
}
