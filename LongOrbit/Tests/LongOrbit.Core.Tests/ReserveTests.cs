using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Auto-sell above a reserve (v0.16.0): deliveries are kept until the station holds the reserve
    /// and sold beyond it. The keep/sell split is two more recorded clamps of affine terms, so the
    /// fast-forward must still match tick-by-tick exactly, and splitting an interval must not matter.
    /// </summary>
    public class ReserveTests
    {
        private const long T0 = 1_800_000_000_000;
        private const long Ratio = Units.Alloy / (2 * Units.Ore);
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        /// <summary>
        /// A random plan where most routes deliver to the station with a reserve: stock starting
        /// below, at and above the reserve, reserves above the cap, several routes into the station
        /// and some out of it. Separate from EconomyTests.RandomPlan, whose random sequence other tests share.
        /// </summary>
        private static EconomyPlan ReservePlan(ref Rng rng, out long[] v)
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
            if (rng.Chance(300))
            {
                plan.ReliefRate = rng.Range(1, 900000);
                plan.ReliefFloor = rng.Range(0, 400) * Units.Credits;
            }
            v[EconomyPlan.VStationOre] = rng.Range(0, 4000) * Units.Ore + rng.Range(0, 1000);
            v[EconomyPlan.VStationAlloy] = rng.Range(0, 2000) * Units.Alloy + rng.Range(0, 1000000);

            for (int i = 0; i < colonies; i++)
            {
                long refineOre = rng.Chance(800) ? rng.Range(1, 4000) : 0;
                var c = new ColonyPlan
                {
                    ColonyId = i + 1,
                    OreIdx = EconomyPlan.VColonyBase + 2 * i,
                    AlloyIdx = EconomyPlan.VColonyBase + 2 * i + 1,
                    ExtractRate = rng.Chance(850) ? rng.Range(1, 5000) : 0,
                    RefineOreRate = refineOre,
                    RefineOutRate = refineOre * Ratio,
                    LabRate = rng.Chance(300) ? rng.Range(1, 400000) : 0,
                    OreCap = rng.Range(0, 4000) * Units.Ore + rng.Range(0, 1000),
                    AlloyCap = rng.Range(0, 2000) * Units.Alloy + rng.Range(0, 1000000),
                };
                plan.Colonies[i] = c;
                v[c.OreIdx] = rng.Range(0, 5000) * Units.Ore + rng.Range(0, 1000);
                v[c.AlloyIdx] = rng.Range(0, 2500) * Units.Alloy + rng.Range(0, 1000000);
            }

            int routeCount = rng.Range(1, 7);
            var routes = new List<RoutePlan>();
            for (int i = 0; i < routeCount; i++)
            {
                bool ore = rng.Chance(400);
                int from = rng.Range(1, colonies + 1);
                bool toStation = rng.Chance(800);
                bool outOfStation = !toStation && rng.Chance(500);
                if (outOfStation) from = 0;
                int to = toStation ? 0 : rng.Range(1, colonies + 1);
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
                    r.Sold = rng.Chance(850);
                    r.Price = ore ? 2 * Units.Credits / Units.Ore : 12 * Units.Credits / Units.Alloy;
                    if (r.Sold && rng.Chance(800))
                    {
                        // Near the starting stock, well above it, or above the cap (as Game.RebuildPlan
                        // would never do, the Core clamps it there; here it exercises the clamp itself).
                        long start = v[r.DstIdx];
                        long scale = ore ? Units.Ore : Units.Alloy;
                        int pick = rng.Range(0, 4);
                        long reserve = pick == 0 ? start : pick == 1 ? start + rng.Range(1, 2000) * scale : pick == 2 ? Math.Max(1, start - rng.Range(1, 500) * scale) : rng.Range(1, 3000) * scale;
                        r.Reserve = Math.Max(1, Math.Min(reserve, r.DstCap));
                        if (r.DstCap == 0) r.Reserve = 0;
                    }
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

        private static bool AreEqual(long[] a, long[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        [Fact]
        public void FastForwardWithReservesMatchesTickByTick()
        {
            var rng = new Rng(16_000_1);
            int reserves = 0, jumped = 0;
            for (int n = 0; n < 1500; n++)
            {
                long[] start;
                var plan = ReservePlan(ref rng, out start);
                foreach (var r in plan.Routes) if (r.Reserve > 0) reserves++;
                long ticks = rng.Chance(300) ? rng.Range(1, 40) : rng.Range(40, 50000);

                var reference = (long[])start.Clone();
                var fast = (long[])start.Clone();
                Economy.SimulateReference(reference, plan, ticks);
                Economy.Simulate(fast, plan, ticks);
                Assert.True(AreEqual(reference, fast), "case " + n + " diverged after " + ticks + " ticks");
                if (ticks > 1000) jumped++;
            }
            Assert.True(reserves > 500, "only " + reserves + " reserve routes");
            Assert.True(jumped > 100);
        }

        [Fact]
        public void SplittingAnIntervalWithReservesNeverChangesTheResult()
        {
            var rng = new Rng(16_000_2);
            for (int n = 0; n < 400; n++)
            {
                long[] start;
                var plan = ReservePlan(ref rng, out start);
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
        public void DeliveriesFillTheReserveThenSellAndNothingIsLost()
        {
            // One alloy route of 2 alloy a tick into a station holding 10, reserve 50, cap 100.
            var plan = new EconomyPlan
            {
                RefineRatio = Ratio, StationAlloyCap = 100 * Units.Alloy, VectorSize = EconomyPlan.VColonyBase + 2,
                Colonies = new[] { new ColonyPlan { ColonyId = 1, OreIdx = 10, AlloyIdx = 11, AlloyCap = 10_000 * Units.Alloy } },
                Routes = new[]
                {
                    new RoutePlan { RouteId = 1, ShipId = 1, Resource = Res.Alloy, SrcIdx = 11, DstIdx = EconomyPlan.VStationAlloy, DstCap = 100 * Units.Alloy,
                                    Sold = true, Reserve = 50 * Units.Alloy, Price = 10, Rate = 2 * Units.Alloy, DeliveredStatIdx = EconomyPlan.VStatAlloyDelivered },
                },
            };
            var v = new long[plan.VectorSize];
            v[11] = 1000 * Units.Alloy;
            v[EconomyPlan.VStationAlloy] = 10 * Units.Alloy;
            Economy.Simulate(v, plan, 100);
            // 200 alloy moved: 40 kept (10 -> 50), 160 sold at 10 cr per internal unit.
            Assert.Equal(50 * Units.Alloy, v[EconomyPlan.VStationAlloy]);
            Assert.Equal(800 * Units.Alloy, v[11]);
            Assert.Equal(160 * Units.Alloy * 10, v[EconomyPlan.VCredits]);
            Assert.Equal(200 * Units.Alloy, v[EconomyPlan.VStatAlloyDelivered]);
            // The route is limited by its hauler, never by the full station.
            Assert.Equal(LimitReason.HaulerCapacity, plan.Routes[0].Limit);
        }

        // ------------------------------------------------------------------ the game

        private static Game GameWithAlloyRoute(out long now, out Colony colony)
        {
            now = T0;
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int bodyId = WorldGenerator.BodyId(0, 1);
            var body = g.FindBody(bodyId);
            body.Surveyed = true;
            body.Colonizable = true;
            body.OreRichness = body.Solar = body.RefineBonus = body.LabBonus = body.PowerUpkeep = 1000;
            body.Slots = 5;
            colony = new Colony { Id = g.State.NextId++, BodyId = bodyId };
            g.State.Colonies.Add(colony);
            colony.Inv.Alloy = 250 * Units.Alloy;
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony.Id, 0, Res.Alloy, now));
            return g;
        }

        [Fact]
        public void OldSavesKeepTheirAutoSellBehaviour()
        {
            // A save from before v0.16.0 has no reserve fields: on means sell everything, off keep everything.
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            string json = JsonSerializer.Serialize(g.State, Json)
                .Replace(",\"OreReserve\":0", "").Replace(",\"AlloyReserve\":0", "").Replace(",\"Megaprojects\":[]", "");
            Assert.DoesNotContain("Reserve", json);
            Assert.DoesNotContain("Megaprojects", json);
            var old = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(json, Json));
            Assert.Equal(0, old.SellReserve(Res.Ore));      // AutoSellOre = true: sell everything
            Assert.Equal(-1, old.SellReserve(Res.Alloy));   // AutoSellAlloy = false: keep everything
            Assert.NotNull(old.State.Megaprojects);
            Assert.Equal(0, old.MegaStagesTotal());
        }

        [Fact]
        public void TheReserveIsKeptAndTheRestSold()
        {
            long now;
            Colony colony;
            var g = GameWithAlloyRoute(out now, out colony);
            Assert.Equal(-1, g.SellReserve(Res.Alloy));
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Alloy, 100, now));
            Assert.True(g.State.AutoSellAlloy);
            Assert.Equal(100, g.SellReserve(Res.Alloy));
            long credits = g.State.Credits;
            now += 3600_000;
            g.Settle(now, true);
            // All 250 alloy came home: 100 kept, 150 sold at the market price.
            Assert.Equal(0, colony.Inv.Alloy);
            Assert.Equal(100 * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(credits + 150 * Units.Alloy * g.MarketPrice(Res.Alloy), g.State.Credits);
            Assert.Equal(250 * Units.Alloy, g.State.Stats.AlloyDelivered);
        }

        [Fact]
        public void AReserveAboveTheStorageFillsTheStationWithoutStalling()
        {
            long now;
            Colony colony;
            var g = GameWithAlloyRoute(out now, out colony);
            colony.Inv.Alloy = 5000 * Units.Alloy;
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Depot, Level = 10 });
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Alloy, 50000, now));
            long cap = g.Plan.StationAlloyCap;
            Assert.Equal(cap, g.Plan.FindRouteByShip(g.State.Routes[0].ShipId).Reserve);
            now += 24 * 3600_000L;
            g.Settle(now, true);
            Assert.Equal(cap, g.State.Station.Alloy);
            Assert.Equal(0, colony.Inv.Alloy);   // everything delivered: the rest was sold, nothing stalled
            Assert.True(g.State.Credits > 0);
        }

        [Fact]
        public void TheButtonCyclesThroughTheStepsThenKeepAll()
        {
            long now;
            Colony colony;
            var g = GameWithAlloyRoute(out now, out colony);
            var seen = new List<long>();
            long current = g.SellReserve(Res.Alloy);
            for (int i = 0; i <= g.Config.AlloyReserveSteps.Length; i++)
            {
                long next = g.NextSellReserve(Res.Alloy);
                Assert.Equal(Err.Ok, g.SetSellReserve(Res.Alloy, next, now));
                Assert.Equal(next, g.SellReserve(Res.Alloy));
                seen.Add(next);
            }
            Assert.Equal(current, g.SellReserve(Res.Alloy));   // back to keep-all after a full cycle
            var expected = new List<long>(g.Config.AlloyReserveSteps) { -1 };
            Assert.Equal(expected, seen);
            Assert.Equal(Err.InvalidArgument, g.SetSellReserve(Res.Credits, 5, now));
            Assert.Equal(Err.InvalidArgument, g.SetSellReserve(Res.Alloy, Game.MaxSellReserve + 1, now));
            // Labels come from the table.
            Assert.Equal("Alloy on arrival: keep all", Strings.SellReserveLabel(Res.Alloy, -1));
            Assert.Equal("Alloy on arrival: sell all", Strings.SellReserveLabel(Res.Alloy, 0));
            Assert.Equal("Alloy on arrival: keep 2000, sell the rest", Strings.SellReserveLabel(Res.Alloy, 2000));
            Assert.Equal("Ore on arrival: keep 20K, sell the rest", Strings.SellReserveLabel(Res.Ore, 20000));
        }

        [Fact]
        public void SettlingWithAReserveInOnePieceOrManyGivesTheSameState()
        {
            long now;
            Colony colony;
            var a = GameWithAlloyRoute(out now, out colony);
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 4 });
            colony.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 3 });
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 3 });
            Assert.Equal(Err.Ok, a.SetSellReserve(Res.Alloy, 500, now));
            Assert.Equal(Err.Ok, a.SetSellReserve(Res.Ore, 1000, now));
            var b = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(a.State, Json), Json));

            long end = now + 20 * 3600_000L;
            a.Settle(end, false);
            var rng = new Rng(99);
            long t = now;
            while (t < end) { t = Math.Min(end, t + rng.Range(1, 3 * 3600) * 1000L); b.Settle(t, false); }
            Assert.Equal(JsonSerializer.Serialize(a.State, Json), JsonSerializer.Serialize(b.State, Json));
            Assert.True(a.State.Stats.AlloyDelivered > 0 && a.State.Station.Alloy > 0);
        }
    }
}
