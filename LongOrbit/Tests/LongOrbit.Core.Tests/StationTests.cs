using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Command station upgrades (v0.8.0): levels 1 to 10 (15 since v0.31.0), paid at once and finished through the
    /// settlement job loop like a facility upgrade. Every effect is measured through the public
    /// commands and accessors, and level 1 (including old saves, which store 0) changes nothing.
    /// </summary>
    public class StationTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        // ------------------------------------------------------------------ helpers

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Clone(Game g)
        {
            return Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
        }

        private static Game NewGame(out long now)
        {
            now = T0;
            return Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
        }

        /// <summary>The first tick boundary of this game's settlement grid at or after a time.</summary>
        private static long OnGrid(Game g, long ms)
        {
            long from = g.State.LastSettledMs;
            if (ms <= from) return from;
            return from + (ms - from + Units.TickMs - 1) / Units.TickMs * Units.TickMs;
        }

        /// <summary>Upgrades the station to a level through UpgradeStation and Settle, granting exactly the price of each step.</summary>
        private static void UpgradeTo(Game g, int level, ref long now)
        {
            while (g.StationLevel() < level)
            {
                int target = g.StationLevel() + 1;
                g.State.Credits += g.Config.StationUpgradeCredits(target) * Units.Credits;
                g.State.Station.Alloy += g.Config.StationUpgradeAlloy(target) * Units.Alloy;
                Assert.Equal(Err.Ok, g.UpgradeStation(now));
                now = OnGrid(g, g.State.StationUpgradeEndMs);
                g.Settle(now, true);
                Assert.Equal(target, g.StationLevel());
                Assert.False(g.StationUpgrading());
            }
        }

        /// <summary>Researches a project and everything it needs through StartResearch and Settle.</summary>
        private static void Research(Game g, int id, ref long now)
        {
            if (g.IsResearched(id)) return;
            var def = g.Config.FindResearch(id);
            foreach (int p in def.Prereqs) Research(g, p, ref now);
            g.State.ResearchData += def.CostData * Units.Data;
            g.State.Station.Alloy += def.CostAlloy * Units.Alloy;
            Assert.Equal(Err.Ok, g.StartResearch(id, now));
            now += def.Seconds * 1000L;
            g.Settle(now, true);
            Assert.True(g.IsResearched(id), def.Name + " should be done");
        }

        private static int OnlyIdOf(Game g, EffectKind effect)
        {
            int found = -1;
            foreach (var def in g.Config.Research)
                if (def.Effect == effect) { Assert.Equal(-1, found); found = def.Id; }
            Assert.True(found > 0, "no project with " + effect);
            return found;
        }

        /// <summary>A colony on a home-system world with neutral traits and the given facilities at level 1.</summary>
        private static Colony AddColony(Game g, int slot, params FacilityType[] facilities)
        {
            int bodyId = WorldGenerator.BodyId(0, slot);
            var body = g.FindBody(bodyId);
            body.Surveyed = true;
            body.Colonizable = true;
            body.OreRichness = body.Solar = body.RefineBonus = body.LabBonus = body.PowerUpkeep = 1000;
            body.Slots = 5;
            var c = new Colony { Id = g.State.NextId++, BodyId = bodyId };
            for (int i = 0; i < facilities.Length; i++) c.Facilities.Add(new Facility { Slot = i, Type = facilities[i], Level = 1 });
            g.State.Colonies.Add(c);
            return c;
        }

        private static Ship Hauler(Game g) { return g.State.Ships.Find(s => s.Role == ShipRole.Hauler); }

        // ------------------------------------------------------------------ prices and times

        [Fact]
        public void UpgradeCostsAndTimesRiseToALongTermGoal()
        {
            var c = GameConfig.CreateDefault();
            // v0.31.0 (on purpose): the station climbs to 15 (it stopped at 10). Levels 2-10 keep their
            // prices and times; levels 11-15 double the credits of the level before
            // (StationLadderGrowthPermille) and take x1.3 the time (StationLadderTimeGrowthPermille),
            // alloy as before (design 2.4).
            Assert.Equal(15, c.StationMaxLevel);
            // Index = target level. Credits 1500 x 1.8 per level, and from level 7 x 3.4 more per level
            // (v0.14.0 balance pass, docs/BALANCE.md), alloy 40 x 1.6, time 60 s x 1.82 (rounded up each step).
            long[] credits = { 0, 0, 1500, 2700, 4860, 8748, 15747, 96373, 589805, 3609610, 22090861,
                               44_181_722, 88_363_444, 176_726_888, 353_453_776, 706_907_552 };
            long[] alloy = { 0, 0, 40, 64, 103, 165, 264, 423, 677, 1084, 1735, 2776, 4442, 7108, 11373, 18197 };
            long[] seconds = { 0, 0, 60, 110, 201, 366, 667, 1214, 2210, 4023, 7322, 9519, 12375, 16088, 20915, 27190 };
            for (int level = 2; level <= c.StationMaxLevel; level++)
            {
                Assert.Equal(credits[level], c.StationUpgradeCredits(level));
                Assert.Equal(alloy[level], c.StationUpgradeAlloy(level));
                Assert.Equal(seconds[level] * 1000, c.StationUpgradeMs(level));
            }
            // Level 2 is an early purchase (about a jump's price); level 10 takes about two hours, 15 under eight.
            Assert.InRange(c.StationUpgradeMs(10) / 1000, 6600, 7800);
            Assert.InRange(c.StationUpgradeMs(c.StationMaxLevel) / 1000, 7 * 3600, 8 * 3600);

            // Each level's alloy up to 13 fits in the station's storage at the level before it, so no
            // step needs storage that only the upgrade itself (or research) would provide; levels 14
            // and 15 (v0.31.0) need Deep Storage, which every player has by then.
            var g = Game.NewGame(c, 12345, T0);
            for (int level = 2; level <= 13; level++)
                Assert.True(c.StationUpgradeAlloy(level) * Units.Alloy <= g.StationCap(Res.Alloy, level - 1), "level " + level + " alloy does not fit");
            g.FindResearch(5).Status = ResearchStatus.Done;   // Deep Storage
            for (int level = 14; level <= c.StationMaxLevel; level++)
                Assert.True(c.StationUpgradeAlloy(level) * Units.Alloy <= g.StationCap(Res.Alloy, level - 1), "level " + level + " alloy does not fit with Deep Storage");
        }

        [Fact]
        public void ModularConstructionShortensStationUpgrades()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(60_000, g.StationUpgradeMs(2));
            Research(g, OnlyIdOf(g, EffectKind.BuildTimePermille), ref now);
            Assert.Equal(45_000, g.StationUpgradeMs(2));
            Assert.Equal(g.Config.StationUpgradeMs(10) * 750 / 1000, g.StationUpgradeMs(10));

            g.State.Credits += 1500 * Units.Credits;
            g.State.Station.Alloy += 40 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeStation(now));
            Assert.Equal(now + 45_000, g.State.StationUpgradeEndMs);
        }

        // ------------------------------------------------------------------ the job

        [Fact]
        public void UpgradeIsPaidAtOnceAndCompletesThroughSettlement()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(1, g.State.StationLevel);
            Assert.Equal(1, g.StationLevel());
            g.State.Credits = 2000 * Units.Credits;
            g.State.Station.Alloy = 50 * Units.Alloy;

            // Off the tick grid on purpose: the job takes effect at the first tick boundary after it ends.
            long start = now + 500;
            Assert.Equal(Err.Ok, g.UpgradeStation(start));
            Assert.Equal(500 * Units.Credits, g.State.Credits);
            Assert.Equal(10 * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(start + 60_000, g.State.StationUpgradeEndMs);
            Assert.True(g.StationUpgrading());
            Assert.Equal(1, g.StationLevel());

            g.Settle(start + 59_000, true);
            Assert.Equal(1, g.StationLevel());
            g.Settle(start + 60_000, true);   // the end time, but between ticks
            Assert.Equal(1, g.StationLevel());
            var report = g.Settle(OnGrid(g, start + 60_000), true);
            Assert.Equal(2, g.StationLevel());
            Assert.Equal(2, g.State.StationLevel);
            Assert.False(g.StationUpgrading());
            Assert.Equal(0, g.State.StationUpgradeEndMs);
            Assert.Contains(report.Completed, line => line.Contains("level 2"));
        }

        [Fact]
        public void FailedUpgradesChangeNothing()
        {
            long now;
            var g = NewGame(out now);
            now += 5000;
            g.Settle(now, true);

            g.State.Credits = 1499 * Units.Credits;
            g.State.Station.Alloy = 40 * Units.Alloy;
            string before = Dump(g.State);
            Assert.Equal(Err.InsufficientCredits, g.UpgradeStation(now));
            Assert.Equal(before, Dump(g.State));

            g.State.Credits = 1500 * Units.Credits;
            g.State.Station.Alloy = 39 * Units.Alloy;
            before = Dump(g.State);
            Assert.Equal(Err.InsufficientAlloy, g.UpgradeStation(now));
            Assert.Equal(before, Dump(g.State));

            // One upgrade at a time, even with plenty in the bank.
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeStation(now));
            before = Dump(g.State);
            Assert.Equal(Err.Busy, g.UpgradeStation(now));
            Assert.Equal(before, Dump(g.State));
            Assert.Equal(1, g.StationLevel());
        }

        [Fact]
        public void TheStationStopsAtTheMaximumLevel()
        {
            long now;
            var g = NewGame(out now);
            UpgradeTo(g, g.Config.StationMaxLevel, ref now);
            Assert.Equal(15, g.StationLevel());   // v0.31.0: the top is 15 (it was 10)

            g.State.Credits = 10_000_000_000 * Units.Credits;
            g.State.Station.Alloy = 50_000 * Units.Alloy;
            string before = Dump(g.State);
            Assert.Equal(Err.MaxLevel, g.UpgradeStation(now));
            Assert.Equal(before, Dump(g.State));
            Assert.False(g.StationUpgrading());
        }

        [Fact]
        public void OneLongSettlementEqualsManySmallOnesWithAStationUpgradeInFlight()
        {
            var whole = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long now = T0;
            whole.State.Credits = 50_000 * Units.Credits;
            whole.State.Station.Alloy = 400 * Units.Alloy;
            var a = AddColony(whole, 1, FacilityType.Generator, FacilityType.Extractor, FacilityType.Extractor);
            var b = AddColony(whole, 2, FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery);
            Assert.Equal(Err.Ok, whole.BuyHauler(now));
            Assert.Equal(Err.Ok, whole.BuyHauler(now));
            var haulers = whole.State.Ships.FindAll(s => s.Role == ShipRole.Hauler);
            Assert.Equal(3, haulers.Count);
            // Ore sold on arrival (price and round trip change), alloy kept in stock (the cap changes),
            // and a route between colonies that the station does not touch.
            Assert.Equal(Err.Ok, whole.AssignRoute(haulers[0].Id, a.Id, 0, Res.Ore, now));
            Assert.Equal(Err.Ok, whole.AssignRoute(haulers[1].Id, b.Id, 0, Res.Alloy, now));
            Assert.Equal(Err.Ok, whole.AssignRoute(haulers[2].Id, a.Id, b.Id, Res.Ore, now));
            Assert.Equal(Err.Ok, whole.SetAutoSell(Res.Alloy, false, now));
            whole.Settle(now + 30_000, true);
            now += 30_000;

            // Level 2 is reached quickly; then start the long climb to level 3 off the tick grid.
            UpgradeTo(whole, 2, ref now);
            whole.State.Credits += 2700 * Units.Credits;
            whole.State.Station.Alloy += 64 * Units.Alloy;
            long start = now + 333;
            Assert.Equal(Err.Ok, whole.UpgradeStation(start));
            long rateBefore = whole.Plan.FindRouteByShip(haulers[0].Id).Rate;
            long capBefore = whole.Plan.StationAlloyCap;

            var pieces = Clone(whole);
            Assert.Equal(Dump(whole.State), Dump(pieces.State));

            long end = start + 11 * 3600_000L + 37_123;
            whole.Settle(end, false);

            var rng = new Rng(7);
            long t = start;
            int settlements = 0;
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, 900_000));
                pieces.Settle(t, false);
                settlements++;
            }
            Assert.True(settlements > 40);
            Assert.Equal(Dump(whole.State), Dump(pieces.State));

            Assert.Equal(3, whole.StationLevel());
            Assert.True(whole.Plan.FindRouteByShip(haulers[0].Id).Rate > rateBefore);
            Assert.True(whole.Plan.StationAlloyCap > capBefore);
            Assert.True(whole.State.Stats.OreDelivered > 0);
        }

        // ------------------------------------------------------------------ effects

        [Fact]
        public void StorageGrowsByHalfThePerLevelBeforeResearch()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(3000 * Units.Ore, g.Plan.StationOreCap);
            Assert.Equal(1500 * Units.Alloy, g.Plan.StationAlloyCap);

            UpgradeTo(g, 2, ref now);
            Assert.Equal(4500 * Units.Ore, g.Plan.StationOreCap);
            Assert.Equal(2250 * Units.Alloy, g.Plan.StationAlloyCap);
            Assert.Equal(4500 * Units.Ore, g.LocCap(0, Res.Ore));

            UpgradeTo(g, 3, ref now);
            Assert.Equal(6000 * Units.Ore, g.Plan.StationOreCap);
            Assert.Equal(3000 * Units.Alloy, g.Plan.StationAlloyCap);

            // Deep Storage doubles the expanded station, not just the original holds.
            Research(g, OnlyIdOf(g, EffectKind.StoragePermille), ref now);
            Assert.Equal(12_000 * Units.Ore, g.Plan.StationOreCap);
            Assert.Equal(6000 * Units.Alloy, g.Plan.StationAlloyCap);

            UpgradeTo(g, 10, ref now);
            Assert.Equal(3000 * 55 / 10 * 2 * Units.Ore, g.Plan.StationOreCap);
            Assert.Equal(1500 * 55 / 10 * 2 * Units.Alloy, g.Plan.StationAlloyCap);

            // Deliveries really stop at the new cap.
            var colony = AddColony(g, 1, FacilityType.Generator, FacilityType.Extractor);
            colony.Inv.Ore = 1_000_000 * Units.Ore;
            g.State.AutoSellOre = false;
            Assert.Equal(Err.Ok, g.AssignRoute(Hauler(g).Id, colony.Id, 0, Res.Ore, now));
            g.Settle(now + 11 * 3600_000L, false);
            Assert.Equal(g.Plan.StationOreCap, g.State.Station.Ore);
        }

        [Fact]
        public void HaulerBaysOpenAtLevelsThreeSixAndNine()
        {
            long now;
            var g = NewGame(out now);
            int[] expected = { 0, 4, 4, 5, 5, 5, 6, 6, 6, 7, 7 };
            for (int level = 1; level <= 10; level++)
            {
                UpgradeTo(g, level, ref now);
                Assert.Equal(expected[level], g.MaxHaulers());
            }

            // The extra bays can really be filled, and no more.
            g.State.Credits += 1_000_000 * Units.Credits;
            g.State.Station.Alloy += 5000 * Units.Alloy;
            while (g.CountHaulers() < 7) Assert.Equal(Err.Ok, g.BuyHauler(now));
            Assert.Equal(Err.LimitReached, g.BuyHauler(now));
        }

        [Fact]
        public void DockingShortensRoundTripsToAndFromTheStationOnly()
        {
            long now;
            var g = NewGame(out now);
            var a = AddColony(g, 1, FacilityType.Generator, FacilityType.Extractor);
            var b = AddColony(g, 3, FacilityType.Generator, FacilityType.Extractor);
            var hauler = Hauler(g);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, a.Id, 0, Res.Ore, now));
            Assert.Equal(75, g.TravelSeconds(a.Id, 0));
            Assert.Equal(90, g.TravelSeconds(a.Id, b.Id));
            long rate1 = g.Plan.FindRouteByShip(hauler.Id).Rate;

            UpgradeTo(g, 2, ref now);
            Assert.Equal(75 * 970 / 1000, g.TravelSeconds(a.Id, 0));    // 72
            Assert.Equal(g.TravelSeconds(a.Id, 0), g.TravelSeconds(0, a.Id));
            Assert.Equal(90, g.TravelSeconds(a.Id, b.Id));               // no station at either end
            var rp = g.Plan.FindRouteByShip(hauler.Id);
            Assert.Equal(72, rp.RoundTripSeconds);
            Assert.Equal(rate1 * 75 / 72, rp.Rate);

            UpgradeTo(g, 10, ref now);
            Assert.Equal(75 * 730 / 1000, g.TravelSeconds(a.Id, 0));    // 27% shorter

            // Additive with Ion Thrusters (20%): 47% in all.
            Research(g, OnlyIdOf(g, EffectKind.RouteTimePermille), ref now);
            Assert.Equal(75 * 530 / 1000, g.TravelSeconds(a.Id, 0));
            Assert.Equal(90 * 800 / 1000, g.TravelSeconds(a.Id, b.Id));
            Assert.Equal(g.TravelSeconds(a.Id, 0), g.Plan.FindRouteByShip(hauler.Id).RoundTripSeconds);
        }

        [Fact]
        public void DockingRespectsTheReductionCeilingAndFloor()
        {
            var config = GameConfig.CreateDefault();
            config.ReductionCeilingPermille = 250;
            var g = Game.NewGame(config, 12345, T0);
            long now = T0;
            var a = AddColony(g, 1);
            Research(g, OnlyIdOf(g, EffectKind.RouteTimePermille), ref now);
            UpgradeTo(g, 3, ref now);   // 200 + 60 = 260, capped at 250
            Assert.Equal(75 * 750 / 1000, g.TravelSeconds(a.Id, 0));

            var floor = GameConfig.CreateDefault();
            floor.ReductionCeilingPermille = 1000;
            floor.StationRouteTimePermillePerLevel = 1000;
            var f = Game.NewGame(floor, 12345, T0);
            now = T0;
            var c = AddColony(f, 1);
            UpgradeTo(f, 2, ref now);
            Assert.Equal(1, f.TravelSeconds(c.Id, 0));   // never below one second
        }

        [Fact]
        public void MarketPaysTwoPercentMorePerLevelOnTopOfTradeExchange()
        {
            long now;
            var g = NewGame(out now);
            long ore = g.Config.OrePrice, alloy = g.Config.AlloyPrice;
            Assert.Equal(ore, g.MarketPrice(Res.Ore));

            UpgradeTo(g, 2, ref now);
            Assert.Equal(ore * 1020 / 1000, g.MarketPrice(Res.Ore));
            // Alloy is priced in whole internal units (10 per unit), so it moves in 10% steps.
            Assert.Equal(alloy * 1020 / 1000, g.MarketPrice(Res.Alloy));
            Assert.Equal(alloy, g.MarketPrice(Res.Alloy));

            g.State.Station.Ore = 100 * Units.Ore;
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.Sell(Res.Ore, -1, now));
            Assert.Equal(credits + 204 * Units.Credits, g.State.Credits);

            UpgradeTo(g, 6, ref now);
            Assert.Equal(ore * 1100 / 1000, g.MarketPrice(Res.Ore));
            Assert.Equal(alloy * 1100 / 1000, g.MarketPrice(Res.Alloy));
            Assert.Equal(11, g.MarketPrice(Res.Alloy));

            // Additive with Trade Exchange (+20%): +30% at level 6.
            Research(g, OnlyIdOf(g, EffectKind.MarketPermille), ref now);
            Assert.Equal(300, g.MarketBonusPermille(g.StationLevel()));
            Assert.Equal(ore * 1300 / 1000, g.MarketPrice(Res.Ore));
            Assert.Equal(13, g.MarketPrice(Res.Alloy));

            // Auto-sold deliveries use the same price.
            var colony = AddColony(g, 1);
            Assert.Equal(Err.Ok, g.AssignRoute(Hauler(g).Id, colony.Id, 0, Res.Ore, now));
            Assert.Equal(ore * 1300 / 1000, g.Plan.FindRouteByShip(Hauler(g).Id).Price);
        }

        [Fact]
        public void MarketBonusStopsAtTheBonusCeiling()
        {
            var config = GameConfig.CreateDefault();
            config.BonusCeilingPermille = 210;
            var g = Game.NewGame(config, 12345, T0);
            long now = T0;
            Research(g, OnlyIdOf(g, EffectKind.MarketPermille), ref now);
            Assert.Equal(config.OrePrice * 1200 / 1000, g.MarketPrice(Res.Ore));
            UpgradeTo(g, 2, ref now);   // 200 + 20 = 220, capped at 210
            Assert.Equal(210, g.MarketBonusPermille(2));
            Assert.Equal(config.OrePrice * 1210 / 1000, g.MarketPrice(Res.Ore));
        }

        [Fact]
        public void LevelOneChangesNothing()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(1, g.StationLevel());
            Assert.Equal(g.Config.MaxHaulers, g.MaxHaulers());
            Assert.Equal(g.Config.StationOreCap * Units.Ore, g.StationCap(Res.Ore, 1));
            Assert.Equal(g.Config.StationAlloyCap * Units.Alloy, g.StationCap(Res.Alloy, 1));
            Assert.Equal(g.Config.OrePrice, g.MarketPrice(Res.Ore));
            Assert.Equal(g.Config.AlloyPrice, g.MarketPrice(Res.Alloy));
            Assert.Equal(0, g.StationRouteCutPermille(1));
            Assert.Equal(0, g.StationMarketPermille(1));
            Assert.Equal(0, g.StationHaulerSlots(1));
        }

        // ------------------------------------------------------------------ saves

        [Fact]
        public void OldSavePlaysAsLevelOneAndCanUpgrade()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, Json));
            Assert.NotNull(g);
            Assert.Equal(0, g.State.StationLevel);
            Assert.Equal(0, g.State.StationUpgradeEndMs);
            Assert.Equal(1, g.StationLevel());
            Assert.False(g.StationUpgrading());
            Assert.Equal(3000 * Units.Ore * (1000 + g.Bonus(EffectKind.StoragePermille)) / 1000, g.Plan.StationOreCap);
            Assert.Equal(4, g.MaxHaulers());
            Assert.Equal(g.Config.OrePrice * (1000 + g.Bonus(EffectKind.MarketPermille)) / 1000, g.MarketPrice(Res.Ore));
            var route = g.State.Routes[0];
            int trip = g.TravelSeconds(route.FromLoc, route.ToLoc);
            Assert.Equal(trip, g.TravelSecondsAt(route.FromLoc, route.ToLoc, 1));

            long now = OnGrid(g, g.State.LastSettledMs + 1000);
            g.Settle(now, true);
            g.State.Credits += 1500 * Units.Credits;
            g.State.Station.Alloy += 40 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeStation(now));
            g.Settle(OnGrid(g, g.State.StationUpgradeEndMs), true);
            Assert.Equal(2, g.State.StationLevel);
            Assert.Equal(2, g.StationLevel());
            if (route.FromLoc == 0 || route.ToLoc == 0) Assert.True(g.TravelSeconds(route.FromLoc, route.ToLoc) < trip);

            // The level survives a save round trip.
            var copy = Clone(g);
            Assert.Equal(2, copy.StationLevel());
            Assert.Equal(g.Plan.StationOreCap, copy.Plan.StationOreCap);
        }

        [Fact]
        public void AnUpgradeInFlightSurvivesASaveAndFinishesAfterLoading()
        {
            long now;
            var g = NewGame(out now);
            g.State.Credits = 2000 * Units.Credits;
            g.State.Station.Alloy = 50 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeStation(now));
            var loaded = Clone(g);
            Assert.True(loaded.StationUpgrading());
            var report = loaded.Settle(now + 3600_000, false);
            Assert.Equal(2, loaded.StationLevel());
            Assert.Contains(report.Completed, line => line.Contains("Command station"));
        }
    }
}
