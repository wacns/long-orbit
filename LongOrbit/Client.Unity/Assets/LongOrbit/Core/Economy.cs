using System;

namespace LongOrbit.Core
{
    public enum LimitReason
    {
        None = 0,
        StorageFull,
        NoInput,
        OutputFull,
        HaulerCapacity,
        SourceEmpty,
        DestinationFull,
    }

    public sealed class ColonyPlan
    {
        public int ColonyId;
        public int OreIdx;
        public int AlloyIdx;

        // Full-speed rates in internal units per tick, after every modifier and the power throttle.
        public long ExtractRate;
        public long RefineOreRate;
        public long RefineOutRate;
        public long LabRate;
        /// <summary>Credits per tick from Gas Harvesters, sold on the spot (v0.12.0). A constant, like LabRate, so the fast-forward stays exact.</summary>
        public long HarvestRate;
        /// <summary>
        /// The unboosted harvest income per tick (v0.30.0): HarvestRate is what the tick pays, with any
        /// Overdrive or Trade Window boost; measurements read this. 0 in plans built by hand.
        /// </summary>
        public long HarvestBase;
        public long OreCap;
        public long AlloyCap;

        public long PowerSupply;
        public long PowerDemand;
        public int PowerPermille = 1000;

        // What actually happened in the most recent tick (for the bottleneck display).
        public long LastExtract;
        public long LastRefineOut;
        public LimitReason ExtractLimit;
        public LimitReason RefineLimit;

        /// <summary>A field-for-field copy, for running the economy on the side (Game.MeasureRates).</summary>
        public ColonyPlan Copy() { return (ColonyPlan)MemberwiseClone(); }
    }

    public sealed class RoutePlan
    {
        public int RouteId;
        public int ShipId;
        public Res Resource;
        public int SrcIdx;
        public int DstIdx;
        public bool Sold;
        /// <summary>
        /// For a sold route: deliveries are kept at the destination until it holds this much
        /// (internal units, at most DstCap) and sold beyond it. 0 sells everything.
        /// </summary>
        public long Reserve;
        public long Price;
        /// <summary>
        /// The unboosted market price (v0.30.0): Price is what the tick multiplies, with any Overdrive
        /// or Trade Window boost; measurements read this. 0 in plans built by hand.
        /// </summary>
        public long BasePrice;
        public long Rate;
        public long DstCap;
        public int DeliveredStatIdx = -1;
        public int RoundTripSeconds;

        public long LastMoved;
        public LimitReason Limit;

        /// <summary>A field-for-field copy, for running the economy on the side (Game.MeasureRates).</summary>
        public RoutePlan Copy() { return (RoutePlan)MemberwiseClone(); }
    }

    /// <summary>
    /// A compiled snapshot of everything that determines flows: rates, caps and route wiring.
    /// It depends only on configuration-like state (levels, research, routes), never on balances,
    /// so it stays valid between commands and job completions.
    /// </summary>
    public sealed class EconomyPlan
    {
        public const int VCredits = 0;
        public const int VData = 1;
        public const int VStationOre = 2;
        public const int VStationAlloy = 3;
        public const int VStatOreExtracted = 4;
        public const int VStatAlloyProduced = 5;
        public const int VStatOreDelivered = 6;
        public const int VStatAlloyDelivered = 7;
        public const int VStatCreditsIncome = 8;
        public const int VStatDataProduced = 9;
        /// <summary>
        /// The extra sales from an Overdrive or a Trade Window (v0.30.0): what the boosted prices paid
        /// above the base, also counted in VStatCreditsIncome (Stats.CreditsBoostExtra).
        /// </summary>
        public const int VStatCreditsBoost = 10;
        public const int VColonyBase = 11;

        public ColonyPlan[] Colonies = new ColonyPlan[0];
        public RoutePlan[] Routes = new RoutePlan[0];
        public long StationOreCap;
        public long StationAlloyCap;
        public long RefineRatio;
        public long ReliefRate;
        public long ReliefFloor;
        public int VectorSize = VColonyBase;

        public ColonyPlan FindColony(int colonyId)
        {
            for (int i = 0; i < Colonies.Length; i++) if (Colonies[i].ColonyId == colonyId) return Colonies[i];
            return null;
        }

        public RoutePlan FindRouteByShip(int shipId)
        {
            for (int i = 0; i < Routes.Length; i++) if (Routes[i].ShipId == shipId) return Routes[i];
            return null;
        }
    }

    /// <summary>
    /// Records every min() decision made during one tick so two consecutive ticks can be compared.
    /// </summary>
    internal sealed class ClampLog
    {
        private const int Width = 3;
        public long[] Args = new long[64 * Width];
        public int[] Chosen = new int[64];
        public long[] Invariants = new long[32];
        public int Count;
        public int InvariantCount;

        public void Reset() { Count = 0; InvariantCount = 0; }

        public long Min(long a, long b, long c, out int chosen)
        {
            if (Count == Chosen.Length)
            {
                Array.Resize(ref Chosen, Count * 2);
                Array.Resize(ref Args, Count * 2 * Width);
            }
            int o = Count * Width;
            Args[o] = a; Args[o + 1] = b; Args[o + 2] = c;
            chosen = 0;
            long m = a;
            if (b < m) { m = b; chosen = 1; }
            if (c < m) { m = c; chosen = 2; }
            Chosen[Count++] = chosen;
            return m;
        }

        /// <summary>max(0, x), recorded as the min-clamp it is equivalent to.</summary>
        public long Max0(long x)
        {
            int ignored;
            return -Min(0, checked(-x), long.MaxValue, out ignored);
        }

        public void Invariant(long v)
        {
            if (InvariantCount == Invariants.Length) Array.Resize(ref Invariants, InvariantCount * 2);
            Invariants[InvariantCount++] = v;
        }

        /// <summary>
        /// Given the logs of two consecutive ticks that produced identical deltas, returns how many
        /// further ticks are guaranteed to repeat that delta exactly, or -1 if the pattern differs.
        /// Every clamp argument is an affine function of the state, so while the same branch stays
        /// selected each argument moves by a constant amount per tick and the gap to the selected
        /// branch shrinks linearly. The pattern holds until the first gap would go negative.
        /// </summary>
        public static long StableTicks(ClampLog first, ClampLog second, long limit)
        {
            if (first.Count != second.Count || first.InvariantCount != second.InvariantCount) return -1;
            for (int i = 0; i < first.InvariantCount; i++) if (first.Invariants[i] != second.Invariants[i]) return -1;

            long k = limit;
            for (int i = 0; i < first.Count; i++)
            {
                int ch = first.Chosen[i];
                if (ch != second.Chosen[i]) return -1;
                int o = i * Width;
                long c1 = first.Args[o + ch];
                long c2 = second.Args[o + ch];
                for (int j = 0; j < Width; j++)
                {
                    if (j == ch) continue;
                    long a1 = first.Args[o + j];
                    long a2 = second.Args[o + j];
                    if (a1 == long.MaxValue || a2 == long.MaxValue) continue; // unused argument slot
                    long gap1, gap2, shrink;
                    checked { gap1 = a1 - c1; gap2 = a2 - c2; shrink = gap1 - gap2; }
                    if (shrink > 0)
                    {
                        long ticks = gap2 / shrink;
                        if (ticks < k) k = ticks;
                    }
                }
            }
            return k;
        }
    }

    /// <summary>
    /// The economy step. One tick is one second. Processing order inside a tick is fixed:
    ///   0. station relief: top credits up towards the relief floor, never above it;
    ///   1. routes, in plan order (ascending route id): move min(rate, source stock, destination space);
    ///      a sold route moves min(rate, source stock), keeps min(moved, reserve - stock) at the
    ///      station and sells the rest;
    ///   2. each colony, in ascending id: extract, then refine, then research, then harvest gas.
    /// Resources are only moved or converted by the recipe; nothing is created by a route, so a
    /// circular route cannot produce goods.
    /// </summary>
    public static class Economy
    {
        /// <summary>Reference semantics: exactly one tick. Everything else must match this.</summary>
        internal static void Tick(long[] v, EconomyPlan plan, ClampLog log)
        {
            checked
            {
                log.Reset();
                int chosen;

                if (plan.ReliefRate > 0)
                {
                    long shortfall = log.Max0(plan.ReliefFloor - v[EconomyPlan.VCredits]);
                    long grant = log.Min(plan.ReliefRate, shortfall, long.MaxValue, out chosen);
                    v[EconomyPlan.VCredits] += grant;
                    v[EconomyPlan.VStatCreditsIncome] += grant;
                }

                var routes = plan.Routes;
                for (int i = 0; i < routes.Length; i++)
                {
                    var r = routes[i];
                    long moved;
                    if (r.Sold)
                    {
                        moved = log.Min(r.Rate, v[r.SrcIdx], long.MaxValue, out chosen);
                        long sold = moved;
                        if (r.Reserve > 0)
                        {
                            // Sell above a reserve: keep what fits below it, sell the rest. Both
                            // amounts are recorded clamps of affine terms, so the tick stays piecewise
                            // affine and the fast-forward exact. Its own out variable: the route's
                            // limit below must still come from the haul clamp.
                            int keptBy;
                            long room = log.Max0(r.Reserve - v[r.DstIdx]);
                            long kept = log.Min(moved, room, long.MaxValue, out keptBy);
                            v[r.DstIdx] += kept;
                            sold = moved - kept;
                        }
                        long income = sold * r.Price;
                        v[EconomyPlan.VCredits] += income;
                        v[EconomyPlan.VStatCreditsIncome] += income;
                        // The boost's share (v0.30.0). A plan built by hand (tests) leaves BasePrice at
                        // 0, which reads as unboosted: the term is then 0. Affine in the recorded
                        // clamp, so the fast-forward stays exact.
                        v[EconomyPlan.VStatCreditsBoost] += sold * (r.Price - (r.BasePrice == 0 ? r.Price : r.BasePrice));
                    }
                    else
                    {
                        long space = log.Max0(r.DstCap - v[r.DstIdx]);
                        moved = log.Min(r.Rate, v[r.SrcIdx], space, out chosen);
                        v[r.DstIdx] += moved;
                    }
                    v[r.SrcIdx] -= moved;
                    if (r.DeliveredStatIdx >= 0) v[r.DeliveredStatIdx] += moved;
                    r.LastMoved = moved;
                    r.Limit = chosen == 0 ? LimitReason.HaulerCapacity : chosen == 1 ? LimitReason.SourceEmpty : LimitReason.DestinationFull;
                }

                long ratio = plan.RefineRatio;
                var colonies = plan.Colonies;
                for (int i = 0; i < colonies.Length; i++)
                {
                    var c = colonies[i];

                    long oreSpace = log.Max0(c.OreCap - v[c.OreIdx]);
                    long extracted = log.Min(c.ExtractRate, oreSpace, long.MaxValue, out chosen);
                    v[c.OreIdx] += extracted;
                    v[EconomyPlan.VStatOreExtracted] += extracted;
                    c.LastExtract = extracted;
                    c.ExtractLimit = chosen == 1 ? LimitReason.StorageFull : LimitReason.None;

                    long alloySpace = log.Max0(c.AlloyCap - v[c.AlloyIdx]);
                    long outWanted = log.Min(c.RefineOutRate, v[c.OreIdx] * ratio, alloySpace, out chosen);
                    long oreUsed = outWanted / ratio;
                    long produced = oreUsed * ratio;
                    // The division only rounds when output space is the binding limit. Recording the
                    // remainder keeps the fast-forward from treating that case as affine.
                    log.Invariant(outWanted - produced);
                    v[c.OreIdx] -= oreUsed;
                    v[c.AlloyIdx] += produced;
                    v[EconomyPlan.VStatAlloyProduced] += produced;
                    c.LastRefineOut = produced;
                    c.RefineLimit = c.RefineOutRate == 0 ? LimitReason.None
                        : chosen == 1 ? LimitReason.NoInput
                        : chosen == 2 ? LimitReason.OutputFull
                        : LimitReason.None;

                    v[EconomyPlan.VData] += c.LabRate;
                    v[EconomyPlan.VStatDataProduced] += c.LabRate;

                    // Harvested gas is sold at once: a fixed income every tick, with no clamp.
                    v[EconomyPlan.VCredits] += c.HarvestRate;
                    v[EconomyPlan.VStatCreditsIncome] += c.HarvestRate;
                    // The boost's share (v0.30.0); HarvestBase 0 (a plan built by hand) reads as unboosted.
                    v[EconomyPlan.VStatCreditsBoost] += c.HarvestRate - (c.HarvestBase == 0 ? c.HarvestRate : c.HarvestBase);
                }
            }
        }

        /// <summary>Advances tick by tick. Slow but obviously correct; used as the test oracle.</summary>
        public static void SimulateReference(long[] v, EconomyPlan plan, long ticks)
        {
            var log = new ClampLog();
            for (long t = 0; t < ticks; t++) Tick(v, plan, log);
        }

        /// <summary>
        /// Advances the same number of ticks as <see cref="SimulateReference"/> with an identical
        /// result, but skips ahead whenever two consecutive ticks prove the flows are steady. The
        /// cost depends on how many times a buffer fills or empties, not on the elapsed time.
        /// </summary>
        public static void Simulate(long[] v, EconomyPlan plan, long ticks)
        {
            if (ticks <= 0) return;
            int n = v.Length;
            var logA = new ClampLog();
            var logB = new ClampLog();
            var before = new long[n];
            var mid = new long[n];

            while (ticks > 0)
            {
                if (ticks < 3)
                {
                    Tick(v, plan, logA);
                    ticks--;
                    continue;
                }

                Array.Copy(v, before, n);
                Tick(v, plan, logA);
                Array.Copy(v, mid, n);
                Tick(v, plan, logB);
                ticks -= 2;

                bool steady = true;
                for (int i = 0; i < n; i++)
                {
                    if (mid[i] - before[i] != v[i] - mid[i]) { steady = false; break; }
                }
                if (!steady) continue;

                long k = ClampLog.StableTicks(logA, logB, ticks);
                if (k <= 0) continue;

                checked
                {
                    for (int i = 0; i < n; i++) v[i] += (v[i] - mid[i]) * k;
                }
                ticks -= k;
            }
        }
    }
}
