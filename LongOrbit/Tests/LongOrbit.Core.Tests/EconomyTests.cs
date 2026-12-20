using System;
using System.Collections.Generic;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The fast-forward in Economy.Simulate must be indistinguishable from stepping one tick at a
    /// time. These tests compare the two on randomly built plans, including cramped storage,
    /// starved refineries, sold cargo and circular routes.
    /// </summary>
    public class EconomyTests
    {
        private const long Ratio = Units.Alloy / (2 * Units.Ore);

        /// <summary>A random plan and start vector. Also used by OrbitalTests, which adds harvest income on top.</summary>
        internal static EconomyPlan RandomPlan(ref Rng rng, out long[] v, bool sellOreOnly)
        {
            int colonies = rng.Range(1, 5);
            var plan = new EconomyPlan
            {
                RefineRatio = Ratio,
                StationOreCap = rng.Range(0, 6000) * Units.Ore,
                StationAlloyCap = rng.Range(0, 3000) * Units.Alloy,
                Colonies = new ColonyPlan[colonies],
                VectorSize = EconomyPlan.VColonyBase + 2 * colonies,
            };
            v = new long[plan.VectorSize];
            if (!sellOreOnly && rng.Chance(500))
            {
                // Relief grant: a clamp on the credit balance that the fast-forward must respect.
                plan.ReliefRate = rng.Range(1, 900000);
                plan.ReliefFloor = rng.Range(0, 400) * Units.Credits + rng.Range(0, 1000000);
                v[EconomyPlan.VCredits] = rng.Range(0, 500) * Units.Credits;
            }
            v[EconomyPlan.VStationOre] = rng.Range(0, 4000) * Units.Ore + rng.Range(0, 1000);
            v[EconomyPlan.VStationAlloy] = rng.Range(0, 2000) * Units.Alloy + rng.Range(0, 1000000);

            for (int i = 0; i < colonies; i++)
            {
                long refineOre = rng.Chance(700) ? rng.Range(1, 4000) : 0;
                var c = new ColonyPlan
                {
                    ColonyId = i + 1,
                    OreIdx = EconomyPlan.VColonyBase + 2 * i,
                    AlloyIdx = EconomyPlan.VColonyBase + 2 * i + 1,
                    ExtractRate = rng.Chance(800) ? rng.Range(1, 5000) : 0,
                    RefineOreRate = refineOre,
                    RefineOutRate = refineOre * Ratio,
                    LabRate = rng.Chance(500) ? rng.Range(1, 400000) : 0,
                    OreCap = rng.Range(0, 4000) * Units.Ore + rng.Range(0, 1000),
                    // Deliberately not a multiple of the recipe ratio, to exercise the rounding path.
                    AlloyCap = rng.Range(0, 2000) * Units.Alloy + rng.Range(0, 1000000),
                };
                plan.Colonies[i] = c;
                v[c.OreIdx] = rng.Range(0, 5000) * Units.Ore + rng.Range(0, 1000);
                v[c.AlloyIdx] = rng.Range(0, 2500) * Units.Alloy + rng.Range(0, 1000000);
            }

            int routeCount = rng.Range(0, 7);
            var routes = new List<RoutePlan>();
            for (int i = 0; i < routeCount; i++)
            {
                bool ore = rng.Chance(600);
                int from = rng.Range(0, colonies + 1);
                int to = rng.Range(0, colonies + 1);
                if (from == to) continue;
                var r = new RoutePlan { RouteId = i + 1, ShipId = i + 1, Resource = ore ? Res.Ore : Res.Alloy };
                r.Rate = ore ? rng.Range(1, 6000) : rng.Range(1, 3000) * 1000L + rng.Range(0, 1000);
                r.SrcIdx = from == 0 ? (ore ? EconomyPlan.VStationOre : EconomyPlan.VStationAlloy)
                                     : (ore ? plan.Colonies[from - 1].OreIdx : plan.Colonies[from - 1].AlloyIdx);
                if (to == 0)
                {
                    r.DstIdx = ore ? EconomyPlan.VStationOre : EconomyPlan.VStationAlloy;
                    r.DstCap = ore ? plan.StationOreCap : plan.StationAlloyCap;
                    r.DeliveredStatIdx = ore ? EconomyPlan.VStatOreDelivered : EconomyPlan.VStatAlloyDelivered;
                    r.Sold = sellOreOnly ? ore && rng.Chance(600) : rng.Chance(500);
                    r.Price = ore ? 2 * Units.Credits / Units.Ore : 10 * Units.Credits / Units.Alloy;
                }
                else
                {
                    r.DstIdx = ore ? plan.Colonies[to - 1].OreIdx : plan.Colonies[to - 1].AlloyIdx;
                    r.DstCap = ore ? plan.Colonies[to - 1].OreCap : plan.Colonies[to - 1].AlloyCap;
                }
                routes.Add(r);
            }
            plan.Routes = routes.ToArray();
            return plan;
        }

        [Fact]
        public void FastForwardMatchesTickByTickOnRandomPlans()
        {
            var rng = new Rng(20261219);
            int jumpedCases = 0;
            for (int n = 0; n < 1500; n++)
            {
                long[] start;
                var plan = RandomPlan(ref rng, out start, false);
                long ticks = rng.Chance(300) ? rng.Range(1, 40) : rng.Range(40, 50000);

                var reference = (long[])start.Clone();
                var fast = (long[])start.Clone();
                Economy.SimulateReference(reference, plan, ticks);
                Economy.Simulate(fast, plan, ticks);

                Assert.True(AreEqual(reference, fast), "case " + n + " diverged after " + ticks + " ticks");
                if (ticks > 1000) jumpedCases++;
            }
            Assert.True(jumpedCases > 100);
        }

        [Fact]
        public void SplittingAnIntervalNeverChangesTheResult()
        {
            var rng = new Rng(77);
            for (int n = 0; n < 400; n++)
            {
                long[] start;
                var plan = RandomPlan(ref rng, out start, false);
                long ticks = rng.Range(100, 43200);

                var whole = (long[])start.Clone();
                Economy.Simulate(whole, plan, ticks);

                var pieces = (long[])start.Clone();
                long left = ticks;
                while (left > 0)
                {
                    long part = Math.Min(left, rng.Range(1, 5000));
                    Economy.Simulate(pieces, plan, part);
                    left -= part;
                }
                Assert.True(AreEqual(whole, pieces), "case " + n);
            }
        }

        [Fact]
        public void FastForwardIsBoundedByEventsNotByElapsedTime()
        {
            // A steady chain run for a simulated year must finish in a handful of real ticks.
            var plan = new EconomyPlan
            {
                RefineRatio = Ratio, StationOreCap = 3000 * Units.Ore, StationAlloyCap = 1500 * Units.Alloy,
                VectorSize = EconomyPlan.VColonyBase + 2,
                Colonies = new[]
                {
                    new ColonyPlan { ColonyId = 1, OreIdx = 10, AlloyIdx = 11, ExtractRate = 1500, RefineOreRate = 800, RefineOutRate = 800 * Ratio, LabRate = 100000, OreCap = 600 * Units.Ore, AlloyCap = 300 * Units.Alloy },
                },
                Routes = new[]
                {
                    new RoutePlan { RouteId = 1, ShipId = 1, Resource = Res.Alloy, SrcIdx = 11, DstIdx = EconomyPlan.VStationAlloy, DstCap = 1500 * Units.Alloy, Sold = true, Price = 10, Rate = 300000, DeliveredStatIdx = EconomyPlan.VStatAlloyDelivered },
                },
            };
            var v = new long[plan.VectorSize];
            long year = 365L * 24 * 3600;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Economy.Simulate(v, plan, year);
            sw.Stop();
            Assert.True(sw.ElapsedMilliseconds < 500, "took " + sw.ElapsedMilliseconds + " ms");
            Assert.Equal(year * 100000, v[EconomyPlan.VData]);
            Assert.True(v[EconomyPlan.VCredits] > 0);
        }

        [Fact]
        public void OreIsConservedAndBuffersStayWithinBounds()
        {
            var rng = new Rng(4242);
            for (int n = 0; n < 600; n++)
            {
                long[] start;
                var plan = RandomPlan(ref rng, out start, true);
                long ticks = rng.Range(1, 30000);
                var v = (long[])start.Clone();
                Economy.Simulate(v, plan, ticks);

                long oreBefore = start[EconomyPlan.VStationOre], oreAfter = v[EconomyPlan.VStationOre];
                long alloyBefore = start[EconomyPlan.VStationAlloy], alloyAfter = v[EconomyPlan.VStationAlloy];
                foreach (var c in plan.Colonies)
                {
                    oreBefore += start[c.OreIdx]; oreAfter += v[c.OreIdx];
                    alloyBefore += start[c.AlloyIdx]; alloyAfter += v[c.AlloyIdx];
                    Assert.True(v[c.OreIdx] >= 0 && v[c.AlloyIdx] >= 0, "negative stock, case " + n);
                    Assert.True(v[c.OreIdx] <= Math.Max(c.OreCap, start[c.OreIdx]), "ore above cap, case " + n);
                    Assert.True(v[c.AlloyIdx] <= Math.Max(c.AlloyCap, start[c.AlloyIdx]), "alloy above cap, case " + n);
                }
                Assert.True(v[EconomyPlan.VStationOre] >= 0 && v[EconomyPlan.VStationAlloy] >= 0);
                Assert.True(v[EconomyPlan.VStationOre] <= Math.Max(plan.StationOreCap, start[EconomyPlan.VStationOre]));
                Assert.True(v[EconomyPlan.VStationAlloy] <= Math.Max(plan.StationAlloyCap, start[EconomyPlan.VStationAlloy]));

                long extracted = v[EconomyPlan.VStatOreExtracted];
                long produced = v[EconomyPlan.VStatAlloyProduced];
                long oreSold = v[EconomyPlan.VCredits] / (2 * Units.Credits / Units.Ore);

                // Ore only leaves the world by being refined (2:1) or sold. Routes create nothing.
                Assert.Equal(oreBefore + extracted, oreAfter + produced / Ratio + oreSold);
                Assert.Equal(0, produced % Ratio);
                Assert.Equal(alloyBefore + produced, alloyAfter);
                Assert.Equal(v[EconomyPlan.VCredits], v[EconomyPlan.VStatCreditsIncome]);
            }
        }

        [Fact]
        public void CircularRouteCreatesNothing()
        {
            var plan = new EconomyPlan
            {
                RefineRatio = Ratio, StationOreCap = 1000 * Units.Ore, StationAlloyCap = 0, VectorSize = EconomyPlan.VColonyBase + 2,
                Colonies = new[] { new ColonyPlan { ColonyId = 1, OreIdx = 10, AlloyIdx = 11, OreCap = 1000 * Units.Ore } },
                Routes = new[]
                {
                    new RoutePlan { RouteId = 1, ShipId = 1, SrcIdx = 10, DstIdx = EconomyPlan.VStationOre, DstCap = 1000 * Units.Ore, Rate = 700, DeliveredStatIdx = EconomyPlan.VStatOreDelivered },
                    new RoutePlan { RouteId = 2, ShipId = 2, SrcIdx = EconomyPlan.VStationOre, DstIdx = 10, DstCap = 1000 * Units.Ore, Rate = 900 },
                },
            };
            var v = new long[plan.VectorSize];
            v[10] = 500 * Units.Ore;
            Economy.Simulate(v, plan, 100000);
            Assert.Equal(500 * Units.Ore, v[10] + v[EconomyPlan.VStationOre]);
            Assert.Equal(0, v[EconomyPlan.VCredits]);
        }

        [Fact]
        public void SpecExampleChainSettlesAtTheBottleneck()
        {
            // Spec section 8: extractor 60/min, hauler 40/min, refinery 50/min at 2 ore -> 1 alloy
            // gives min(60, 40, 50) / 2 = 20 alloy/min. Raising the hauler to 60 gives 25 alloy/min.
            // Per-second rates are whole internal units, so 40/min and 50/min round down by under 0.1%.
            Assert.InRange(SteadyAlloyPerMinute(60, 40, 50), 19_980_000, 20 * Units.Alloy);
            Assert.InRange(SteadyAlloyPerMinute(80, 40, 50), 19_980_000, 20 * Units.Alloy);
            Assert.InRange(SteadyAlloyPerMinute(60, 60, 50), 24_975_000, 25 * Units.Alloy);
        }

        private static long SteadyAlloyPerMinute(long extractPerMin, long haulPerMin, long refinePerMin)
        {
            long refineOre = refinePerMin * Units.Ore / 60;
            var plan = new EconomyPlan
            {
                RefineRatio = Ratio, VectorSize = EconomyPlan.VColonyBase + 4,
                Colonies = new[]
                {
                    new ColonyPlan { ColonyId = 1, OreIdx = 10, AlloyIdx = 11, ExtractRate = extractPerMin * Units.Ore / 60, OreCap = 600 * Units.Ore },
                    new ColonyPlan { ColonyId = 2, OreIdx = 12, AlloyIdx = 13, RefineOreRate = refineOre, RefineOutRate = refineOre * Ratio, OreCap = 600 * Units.Ore, AlloyCap = long.MaxValue / 4 },
                },
                Routes = new[] { new RoutePlan { RouteId = 1, ShipId = 1, SrcIdx = 10, DstIdx = 12, DstCap = 600 * Units.Ore, Rate = haulPerMin * Units.Ore / 60 } },
            };
            var v = new long[plan.VectorSize];
            Economy.Simulate(v, plan, 36000);           // let buffers reach their steady state
            long before = v[EconomyPlan.VStatAlloyProduced];
            Economy.Simulate(v, plan, 6000);            // then measure 100 minutes
            return (v[EconomyPlan.VStatAlloyProduced] - before) / 100;
        }

        private static bool AreEqual(long[] a, long[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
