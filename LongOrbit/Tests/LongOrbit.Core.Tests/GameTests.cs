using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests
{
    public class GameTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };
        private readonly ITestOutputHelper _out;

        public GameTests(ITestOutputHelper output) { _out = output; }

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Clone(Game g)
        {
            var copy = JsonSerializer.Deserialize<GameState>(Dump(g.State), Json);
            return Game.FromState(g.Config, copy);
        }

        private static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        /// <summary>Surveys a home-system body and returns the time afterwards.</summary>
        private static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            var m = g.FindMissionForBody(bodyId);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            return now;
        }

        /// <summary>A small running economy: mining colony, refinery, two routes, and jobs in flight.</summary>
        private static Game BuildRunningGame(out long now)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            now = T0;
            g.State.Credits = 50_000 * Units.Credits;
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;   // past the opening, all facilities available
            g.State.ResearchData = 500 * Units.Data;
            g.State.Station.Alloy = 200 * Units.Alloy;

            int rocky = BodyOfType(g, BodyType.Rocky);
            int desert = BodyOfType(g, BodyType.Desert);
            now = Survey(g, rocky, now);
            now = Survey(g, desert, now);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(desert, now));
            int a = g.FindColonyOnBody(rocky).Id, b = g.FindColonyOnBody(desert).Id;

            Assert.Equal(Err.Ok, g.Build(a, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(a, 1, FacilityType.Extractor, now));
            Assert.Equal(Err.Ok, g.Build(a, 2, FacilityType.Extractor, now));
            Assert.Equal(Err.Ok, g.Build(b, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(b, 1, FacilityType.Refinery, now));
            Assert.Equal(Err.Ok, g.Build(b, 2, FacilityType.Laboratory, now));
            now += 60_000;
            g.Settle(now, true);

            Assert.Equal(Err.Ok, g.BuyHauler(now));
            var haulers = new List<Ship>();
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) haulers.Add(s);
            Assert.Equal(Err.Ok, g.AssignRoute(haulers[0].Id, a, b, Res.Ore, now));
            Assert.Equal(Err.Ok, g.AssignRoute(haulers[1].Id, b, 0, Res.Alloy, now));
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Alloy, true, now));

            // Jobs that finish in the middle of the interval under test.
            Assert.Equal(Err.Ok, g.Upgrade(a, 1, now));
            Assert.Equal(Err.Ok, g.Upgrade(b, 1, now));
            Assert.Equal(Err.Ok, g.StartResearch(2, now));
            return g;
        }

        [Fact]
        public void NewGameStartsWithOneScoutOneHaulerAndAnUnsurveyedHomeSystem()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 1, T0);
            Assert.Equal(400 * Units.Credits, g.State.Credits);
            Assert.Equal(2, g.State.Ships.Count);
            Assert.Single(g.State.Systems);
            Assert.All(g.State.Systems[0].Bodies, b => Assert.False(b.Surveyed));
            Assert.Equal(12 * 3600, g.State.AccrualBudgetTicks);
        }

        [Fact]
        public void OneLongSettlementEqualsManySmallOnes()
        {
            long now;
            var whole = BuildRunningGame(out now);
            var pieces = Clone(whole);
            Assert.Equal(Dump(whole.State), Dump(pieces.State));

            long end = now + 11 * 3600_000L + 37_123;
            whole.Settle(end, false);

            var rng = new Rng(99);
            long t = now;
            int settlements = 0;
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, 900_000));
                pieces.Settle(t, false);
                settlements++;
            }
            Assert.True(settlements > 40);
            Assert.Equal(Dump(whole.State), Dump(pieces.State));
            Assert.True(whole.State.Stats.AlloyProduced > 0);
            Assert.True(whole.IsResearched(2));
        }

        [Fact]
        public void SettlementMatchesTheTickByTickReferenceSimulation()
        {
            long now;
            var g = BuildRunningGame(out now);
            // Let the pending jobs finish so the plan is constant, then compare one hour.
            now += 600_000;
            g.Settle(now, true);
            var reference = Clone(g);

            g.Settle(now + 3600_000, false);

            var v = new long[reference.Plan.VectorSize];
            v[EconomyPlan.VCredits] = reference.State.Credits;
            v[EconomyPlan.VData] = reference.State.ResearchData;
            v[EconomyPlan.VStationOre] = reference.State.Station.Ore;
            v[EconomyPlan.VStationAlloy] = reference.State.Station.Alloy;
            foreach (var cp in reference.Plan.Colonies)
            {
                v[cp.OreIdx] = reference.FindColony(cp.ColonyId).Inv.Ore;
                v[cp.AlloyIdx] = reference.FindColony(cp.ColonyId).Inv.Alloy;
            }
            Economy.SimulateReference(v, reference.Plan, 3600);

            Assert.Equal(v[EconomyPlan.VCredits], g.State.Credits);
            Assert.Equal(v[EconomyPlan.VData], g.State.ResearchData);
            foreach (var cp in reference.Plan.Colonies)
            {
                Assert.Equal(v[cp.OreIdx], g.FindColony(cp.ColonyId).Inv.Ore);
                Assert.Equal(v[cp.AlloyIdx], g.FindColony(cp.ColonyId).Inv.Alloy);
            }
        }

        [Fact]
        public void RepeatedSettlementAtTheSameTimeCreditsNothing()
        {
            long now;
            var g = BuildRunningGame(out now);
            now += 3600_000;
            g.Settle(now, false);
            string once = Dump(g.State);
            for (int i = 0; i < 5; i++)
            {
                var r = g.Settle(now, false);
                Assert.Equal(0, r.ElapsedMs);
            }
            Assert.Equal(once, Dump(g.State));
        }

        [Fact]
        public void MovingTheClockBackwardsChangesNothing()
        {
            long now;
            var g = BuildRunningGame(out now);
            now += 3600_000;
            g.Settle(now, false);
            string before = Dump(g.State);

            var r = g.Settle(now - 7200_000, false);
            Assert.Equal(0, r.ElapsedMs);
            Assert.Equal(before, Dump(g.State));

            // Returning to the real time afterwards credits only the genuinely new interval.
            var later = Clone(g);
            g.Settle(now + 60_000, false);
            later.Settle(now + 60_000, false);
            Assert.Equal(Dump(later.State), Dump(g.State));
        }

        [Fact]
        public void ProductionStopsAtTheAccrualCapButJobTimersKeepRunning()
        {
            long now;
            var g = BuildRunningGame(out now);
            now += 600_000;
            g.Settle(now, true);
            Assert.Equal(12 * 3600, g.State.AccrualBudgetTicks);
            Assert.Equal(Err.Ok, g.StartResearch(3, now));
            g.FindResearch(3).EndMs = now + 20 * 3600_000L;   // a job that ends after the cap

            var capped = Clone(g);
            var report = g.Settle(now + 30 * 3600_000L, false);
            Assert.True(report.CapReached);
            Assert.Equal(12 * 3600, report.ProductionTicks);
            Assert.Equal(18 * 3600, report.IdleTicks);
            Assert.True(g.IsResearched(3), "research timer must finish even after income stops");
            Assert.Equal(0, g.State.AccrualBudgetTicks);

            // Exactly twelve hours of output, no more.
            capped.Settle(now + 12 * 3600_000L, false);
            Assert.Equal(capped.State.Credits, g.State.Credits);
            Assert.Equal(capped.State.Stats.AlloyProduced, g.State.Stats.AlloyProduced);

            // Reading again does not refill the budget; being present does.
            g.Settle(now + 31 * 3600_000L, false);
            Assert.Equal(capped.State.Credits, g.State.Credits);
            g.Settle(now + 31 * 3600_000L, true);
            Assert.Equal(12 * 3600, g.State.AccrualBudgetTicks);
        }

        [Fact]
        public void StorageFillsAndStopsWithoutDiscardingStock()
        {
            // No Autopilot (v0.29.0): this colony has no route, so nothing hauls its ore away.
            var config = GameConfig.CreateDefault();
            config.AutopilotDelaySeconds = 0;
            var g = Game.NewGame(config, 5, T0);
            g.State.Credits = 5000 * Units.Credits;
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            long now = Survey(g, BodyOfType(g, BodyType.Rocky), T0);
            Assert.Equal(Err.Ok, g.EstablishOutpost(BodyOfType(g, BodyType.Rocky), now));
            int a = g.State.Colonies[0].Id;
            g.Build(a, 0, FacilityType.Generator, now);
            g.Build(a, 1, FacilityType.Extractor, now);
            now += 6 * 3600_000L;
            g.Settle(now, true);

            var cp = g.Plan.FindColony(a);
            Assert.Equal(cp.OreCap, g.FindColony(a).Inv.Ore);
            Assert.Equal(LimitReason.StorageFull, cp.ExtractLimit);
            Assert.Equal(g.State.Stats.OreExtracted, g.FindColony(a).Inv.Ore);

            // Demolishing nothing here; shrinking the cap by removing a depot must keep the stock.
            Assert.Equal(Err.Ok, g.Build(a, 2, FacilityType.Depot, now));
            now += 3600_000L;
            g.Settle(now, true);
            long full = g.FindColony(a).Inv.Ore;
            Assert.True(full > cp.OreCap);
            Assert.Equal(Err.Ok, g.Demolish(a, 2, now));
            g.Settle(now + 600_000, true);
            Assert.Equal(full, g.FindColony(a).Inv.Ore);
        }

        [Fact]
        public void BottleneckIsReportedAndMovesWhenTheHaulerIsUpgraded()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            g.EstablishOutpost(rocky, now);
            int a = g.State.Colonies[0].Id;
            g.Build(a, 0, FacilityType.Generator, now);
            g.Build(a, 1, FacilityType.Extractor, now);
            int hauler = 0;
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) hauler = s.Id;
            Assert.Equal(Err.Ok, g.AssignRoute(hauler, a, 0, Res.Ore, now));
            now += 3600_000;
            g.Settle(now, true);

            var colony = g.Plan.FindColony(a);
            var route = g.Plan.FindRouteByShip(hauler);
            Assert.True(colony.ExtractRate > route.Rate, "the starting hauler should be the weak link");
            Assert.Equal(LimitReason.HaulerCapacity, route.Limit);
            Assert.Equal(LimitReason.StorageFull, colony.ExtractLimit);
            Assert.Equal(route.Rate, colony.LastExtract);   // extraction throttled to what is hauled away

            long rateBefore = route.Rate;
            for (int i = 0; i < 4; i++) Assert.Equal(Err.Ok, g.UpgradeHauler(hauler, now));
            now += 3600_000;
            g.Settle(now, true);
            colony = g.Plan.FindColony(a);
            route = g.Plan.FindRouteByShip(hauler);
            Assert.True(route.Rate > rateBefore);
            Assert.True(route.Rate > colony.ExtractRate);
            Assert.Equal(LimitReason.SourceEmpty, route.Limit);
            Assert.Equal(LimitReason.None, colony.ExtractLimit);
            Assert.Equal(colony.ExtractRate, colony.LastExtract);
        }

        [Fact]
        public void WorldTypeAndFocusChangeMeasuredOutput()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            g.State.Credits = 100_000 * Units.Credits;
            int rocky = BodyOfType(g, BodyType.Rocky), desert = BodyOfType(g, BodyType.Desert);
            long now = Survey(g, rocky, T0);
            now = Survey(g, desert, now);
            g.EstablishOutpost(rocky, now);
            g.EstablishOutpost(desert, now);
            int a = g.FindColonyOnBody(rocky).Id, b = g.FindColonyOnBody(desert).Id;
            foreach (int c in new[] { a, b })
            {
                g.Build(c, 0, FacilityType.Generator, now);
                g.Build(c, 1, FacilityType.Extractor, now);
            }
            now += 60_000;
            g.Settle(now, true);

            var pa = g.Plan.FindColony(a);
            var pb = g.Plan.FindColony(b);
            Assert.True(pa.ExtractRate > pb.ExtractRate, "the rocky world mines more");
            Assert.True(pb.PowerSupply > pa.PowerSupply, "the desert world generates more power");

            long before = pa.ExtractRate;
            Assert.Equal(Err.Ok, g.SetFocus(a, Focus.Mining, now));
            // Integer rates truncate at each multiplier, so allow one unit either way.
            Assert.InRange(g.Plan.FindColony(a).ExtractRate, before * 1300 / 1000 - 1, before * 1300 / 1000 + 1);
            Assert.Equal(Err.NothingToDo, g.SetFocus(a, Focus.Mining, now));

            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.SetFocus(a, Focus.Industry, now));
            Assert.Equal(credits - 100 * Units.Credits, g.State.Credits);
            // An industry focus costs this world some of its mining.
            Assert.InRange(g.Plan.FindColony(a).ExtractRate, before * 850 / 1000 - 1, before * 850 / 1000 + 1);
        }

        [Fact]
        public void PowerShortageSlowsEveryMachineBySameShare()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            g.State.Credits = 100_000 * Units.Credits;
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            g.EstablishOutpost(rocky, now);
            int a = g.State.Colonies[0].Id;
            g.Build(a, 0, FacilityType.Generator, now);
            g.Build(a, 1, FacilityType.Extractor, now);
            g.Build(a, 2, FacilityType.Refinery, now);
            now += 60_000;
            g.Settle(now, true);
            var p = g.Plan.FindColony(a);
            Assert.True(p.PowerDemand > p.PowerSupply);
            Assert.True(p.PowerPermille < 1000 && p.PowerPermille > 0);

            Assert.Equal(Err.Ok, g.Upgrade(a, 0, now));
            now += 60_000;
            g.Settle(now, true);
            Assert.True(g.Plan.FindColony(a).PowerPermille > p.PowerPermille);
        }

        [Fact]
        public void OpeningCreditsCannotBeSpentOnBuildingsThatEarnNothing()
        {
            // The trap: 500 credits and three open sites. A Refinery plus a Laboratory would use
            // every credit and leave no power, no ore and no income.
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            int a = g.State.Colonies[0].Id;
            Assert.Equal(500 * Units.Credits, g.State.Credits);

            string before = Dump(g.State);
            foreach (var type in new[] { FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Depot })
            {
                Assert.False(g.IsFacilityUnlocked(type));
                Assert.Equal(Err.PrerequisiteMissing, g.Build(a, 0, type, now));
            }
            Assert.Equal(before, Dump(g.State));

            Assert.Equal(Err.Ok, g.Build(a, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(a, 1, FacilityType.Extractor, now));
            now += 20_000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.True(g.IsFacilityUnlocked(FacilityType.Refinery));
            Assert.Equal(Err.Ok, g.Build(a, 2, FacilityType.Refinery, now));
        }

        [Fact]
        public void ABrokePlayerWithNoIncomeAlwaysRecovers()
        {
            // Worst case: an outpost, nothing built, nothing left to spend, nothing coming in.
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            int a = g.State.Colonies[0].Id;
            g.State.Credits = 0;
            Assert.Equal(Err.InsufficientCredits, g.Build(a, 0, FacilityType.Generator, now));

            now += 5 * 60_000;
            g.Settle(now, true);
            Assert.Equal(150 * Units.Credits, g.State.Credits);     // 0.5 credits a second
            Assert.Equal(Err.Ok, g.Build(a, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(a, 1, FacilityType.Extractor, now));
            Assert.Equal(0, g.State.Credits);

            // The grant stops at the floor however long the player is away: it is not idle income.
            var idle = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            idle.State.Credits = 0;
            idle.Settle(T0 + 11 * 3600_000L, false);
            Assert.Equal(250 * Units.Credits, idle.State.Credits);
            var rich = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            rich.Settle(T0 + 11 * 3600_000L, false);
            Assert.Equal(400 * Units.Credits, rich.State.Credits);
        }

        [Fact]
        public void FailedCommandsChangeNothing()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = T0 + 5000;
            g.Settle(now, true);
            string before = Dump(g.State);

            Assert.Equal(Err.PrerequisiteMissing, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.UnknownTarget, g.EstablishOutpost(9999, now));
            Assert.Equal(Err.UnknownTarget, g.StartSurvey(WorldGenerator.BodyId(1, 1), now));   // system still locked
            Assert.Equal(Err.UnknownTarget, g.Build(42, 0, FacilityType.Extractor, now));
            Assert.Equal(Err.UnknownTarget, g.ClaimMission(77, now));
            Assert.Equal(Err.PrerequisiteMissing, g.ClaimContract(now));
            Assert.Equal(Err.InsufficientData, g.StartResearch(1, now));
            Assert.Equal(Err.PrerequisiteMissing, g.StartResearch(GameConfig.ResearchJumpDrive, now));
            Assert.Equal(Err.NothingToDo, g.Sell(Res.Ore, -1, now));
            Assert.Equal(Err.InvalidArgument, g.Sell(Res.Credits, 5, now));
            Assert.Equal(before, Dump(g.State));

            now = Survey(g, rocky, now);
            g.State.Credits = 10 * Units.Credits;
            string poor = Dump(g.State);
            Assert.Equal(Err.InsufficientCredits, g.EstablishOutpost(rocky, now));
            Assert.Equal(poor, Dump(g.State));
        }

        [Fact]
        public void RewardsCannotBeClaimedTwice()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = T0;
            Assert.Equal(Err.Ok, g.StartSurvey(rocky, now));
            Assert.Equal(Err.Busy, g.StartSurvey(rocky, now));
            var mission = g.FindMissionForBody(rocky);
            Assert.Equal(Err.Busy, g.ClaimMission(mission.Id, now + 1000));   // not there yet

            now += 21_000;
            Assert.Equal(Err.Ok, g.ClaimMission(mission.Id, now));
            long data = g.State.ResearchData;
            Assert.Equal(15 * Units.Data, data);
            Assert.Equal(Err.UnknownTarget, g.ClaimMission(mission.Id, now));
            Assert.Equal(Err.AlreadyDone, g.StartSurvey(rocky, now));
            Assert.Equal(data, g.State.ResearchData);

            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(credits + 100 * Units.Credits, g.State.Credits);
            Assert.Equal(Err.PrerequisiteMissing, g.ClaimContract(now));
            Assert.Equal(credits + 100 * Units.Credits, g.State.Credits);
        }

        [Fact]
        public void MissionArrivesAndStaysClaimableWhileAway()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            g.StartSurvey(rocky, T0);
            var report = g.Settle(T0 + 40 * 24 * 3600_000L, false);    // forty days later
            Assert.Contains(report.Completed, s => s.StartsWith("Scout reached"));
            var m = g.FindMissionForBody(rocky);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, T0 + 40 * 24 * 3600_000L));
            Assert.True(g.FindBody(rocky).Surveyed);
        }

        [Fact]
        public void RevealedTraitsArePersistedAndMatchTheGenerator()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 31337, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            Assert.Equal(BodyType.Unknown, g.FindBody(rocky).Type);
            Survey(g, rocky, T0);
            var b = g.FindBody(rocky);
            var traits = g.GetSystem(0).Traits[WorldGenerator.SlotOf(rocky) - 1];
            Assert.Equal(traits.Type, b.Type);
            Assert.Equal(traits.OreRichness, b.OreRichness);
            Assert.Equal(g.Config.GenVersion, b.GenVersion);

            var reloaded = Clone(g);
            Assert.Equal(b.OreRichness, reloaded.FindBody(rocky).OreRichness);
            Assert.True(reloaded.FindBody(rocky).Surveyed);
        }

        [Fact]
        public void SaveRoundTripContinuesIdentically()
        {
            long now;
            var g = BuildRunningGame(out now);
            var loaded = Clone(g);
            g.Settle(now + 5 * 3600_000L, false);
            loaded.Settle(now + 5 * 3600_000L, false);
            Assert.Equal(Dump(g.State), Dump(loaded.State));
            Assert.Null(Game.FromState(g.Config, new GameState { SaveVersion = 999 }));
            Assert.Null(Game.FromState(g.Config, null));
        }

        [Fact]
        public void LongRunStaysWithinCheckedArithmetic()
        {
            long now;
            var g = BuildRunningGame(out now);
            for (int day = 0; day < 400; day++)
            {
                now += 24 * 3600_000L;
                g.Settle(now, true);
            }
            Assert.True(g.State.Credits > 0);
            Assert.True(g.State.ResearchData > 0);
        }

        [Fact]
        public void FormattingIsCompactAndStable()
        {
            Assert.Equal("0", Format.Amount(0, Res.Ore));
            Assert.Equal("12.5", Format.Amount(12_500, Res.Ore));
            Assert.Equal("480", Format.Amount(480 * Units.Credits, Res.Credits));
            Assert.Equal("9999", Format.Amount(9999 * Units.Credits, Res.Credits));
            Assert.Equal("12.5K", Format.Amount(12_500 * Units.Credits, Res.Credits));
            Assert.Equal("150K", Format.Amount(150_000 * Units.Credits, Res.Credits));
            Assert.Equal("3.2M", Format.Amount(3_200_000 * Units.Credits, Res.Credits));
            Assert.Equal("60/min", Format.PerMinute(1000, Res.Ore));
            Assert.Equal("45s", Format.Duration(45_000));
            Assert.Equal("2m 05s", Format.Duration(125_000));
            Assert.Equal("12h 00m", Format.Duration(12 * 3600_000L));
        }

        /// <summary>
        /// AC-02: the whole loop (scan, discover, colonize, produce, transport, upgrade, unlock, jump,
        /// expand) can be finished using only the public commands, with no payment and no hidden
        /// shortcut. The bot is deliberately simple; it stands in for a new player following the
        /// contracts.
        /// </summary>
        [Fact]
        public void ScriptedPlayerCompletesTheWholeLoop()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 2026, T0);
            long now = T0;
            int rocky = BodyOfType(g, BodyType.Rocky), desert = BodyOfType(g, BodyType.Desert);
            var milestones = new List<string>();
            int lastContract = 0;
            long limit = T0 + 6 * 3600_000L;

            while (!g.InCommissions && now < limit)
            {
                now += 5000;
                g.Settle(now, true);

                if (g.ClaimContract(now) == Err.Ok && g.State.ContractIndex != lastContract)
                {
                    lastContract = g.State.ContractIndex;
                    milestones.Add(Format.Duration(now - T0) + "  " + g.Config.Contracts[lastContract - 1].Title);
                }
                foreach (var m in new List<Mission>(g.State.Missions)) g.ClaimMission(m.Id, now);

                // Jumps first, so surveys do not keep every scout busy.
                if (g.HasJumpDrive() && g.State.Systems.Count < 4)
                {
                    int best = -1, bestSeconds = int.MaxValue;
                    Err why;
                    for (int i = 1; i < g.Galaxy.Stars.Count; i++)
                        if (g.CanJumpTo(i, out why) && g.JumpSeconds(i) < bestSeconds) { best = i; bestSeconds = g.JumpSeconds(i); }
                    if (best > 0) g.StartJump(best, now);
                }
                if (g.State.ContractIndex >= 10 && g.CountScouts() < 2) g.BuyScout(now);

                foreach (var sys in g.State.Systems)
                    foreach (var b in sys.Bodies)
                        if (!b.Surveyed && g.IdleScout() != null) g.StartSurvey(b.Id, now);

                g.EstablishOutpost(rocky, now);
                var a = g.FindColonyOnBody(rocky);
                if (a == null) continue;
                g.Build(a.Id, 0, FacilityType.Generator, now);
                g.Build(a.Id, 1, FacilityType.Extractor, now);

                var haulers = new List<Ship>();
                foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) haulers.Add(s);
                if (g.FindRouteByShip(haulers[0].Id) == null) g.AssignRoute(haulers[0].Id, a.Id, 0, Res.Ore, now);

                if (g.State.ContractIndex >= 4)
                {
                    g.Build(a.Id, 2, FacilityType.Refinery, now);
                    if (g.CountBuiltKinds(FacilityType.Refinery) > 0) g.Upgrade(a.Id, 0, now);     // feed the refinery enough power
                    if (haulers.Count < 2) g.BuyHauler(now);
                    else if (g.FindRouteByShip(haulers[1].Id) == null) g.AssignRoute(haulers[1].Id, a.Id, 0, Res.Alloy, now);
                }
                if (g.State.ContractIndex >= 6)
                {
                    g.EstablishOutpost(desert, now);
                    var b = g.FindColonyOnBody(desert);
                    if (b != null)
                    {
                        g.Build(b.Id, 0, FacilityType.Generator, now);
                        g.Build(b.Id, 1, FacilityType.Laboratory, now);
                        g.Build(b.Id, 2, FacilityType.Laboratory, now);
                        if (b.Focus == Focus.None) g.SetFocus(b.Id, Focus.Science, now);
                        if (a.Focus == Focus.None) g.SetFocus(a.Id, Focus.Mining, now);
                    }
                    foreach (int id in new[] { 1, 2, 3, GameConfig.ResearchJumpDrive }) g.StartResearch(id, now);
                }
                if (g.State.ContractIndex >= 10)
                {
                    // Expand: settle any surveyed world that can hold a colony, nearest systems first.
                    foreach (var sys in g.State.Systems)
                        foreach (var body in sys.Bodies)
                            if (body.Surveyed && body.Colonizable && g.FindColonyOnBody(body.Id) == null && g.State.Colonies.Count < 5)
                                g.EstablishOutpost(body.Id, now);
                    foreach (var c in g.State.Colonies)
                    {
                        if (c.Id == a.Id || c.BodyId == desert) continue;
                        g.Build(c.Id, 0, FacilityType.Generator, now);
                        g.Build(c.Id, 1, FacilityType.Extractor, now);
                    }
                }
                // Keep alloy for jumps, outposts and research; sell the rest.
                long spare = Format.Whole(g.State.Station.Alloy, Res.Alloy) - 200;
                if (spare > 0 && g.IsResearched(GameConfig.ResearchJumpDrive)) g.Sell(Res.Alloy, spare, now);
            }

            foreach (var line in milestones) _out.WriteLine(line);
            _out.WriteLine("contract " + g.State.ContractIndex + ", credits " + Format.Amount(g.State.Credits, Res.Credits) + ", data " + Format.Amount(g.State.ResearchData, Res.Data)
                + ", alloy " + Format.Amount(g.State.Station.Alloy, Res.Alloy) + ", systems " + g.State.Systems.Count + ", colonies " + g.State.Colonies.Count + ", scouts " + g.CountScouts());
            Assert.True(g.InCommissions);
            Assert.True(g.CurrentContract().IsCommission);
            Assert.Equal(16, g.State.ContractIndex);
            Assert.True(g.State.Systems.Count >= 4);
            Assert.True(g.State.Stats.Jumps >= 3);
            Assert.True(g.CountColoniesAbroad() >= 1);
            Assert.True(g.State.Stats.FarSurveys >= 1);
            Assert.True(now - T0 < 6 * 3600_000L, "loop took " + Format.Duration(now - T0));
        }
    }
}
