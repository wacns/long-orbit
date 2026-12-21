using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Orbital platforms (v0.12.0): the Orbital Platforms research lets surveyed gas giants be
    /// settled, a gas-giant colony gets orbital sites, Gas Harvesters sell gas for credits there,
    /// generators run stronger, and Extractors are refused. The generated traits of a gas giant
    /// never change; everything comes from rules applied on top of them.
    /// </summary>
    public class OrbitalTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        // ------------------------------------------------------------------ helpers

        /// <summary>The first seed from 1 up whose home system has a gas giant, and that world's id.</summary>
        private static long SeedWithHomeGasGiant(out int gasGiant)
        {
            for (long seed = 1; seed < 10_000; seed++)
            {
                var sys = WorldGenerator.Generate(seed, 0, WorldGenerator.CurrentVersion);
                for (int i = 0; i < sys.Traits.Count; i++)
                    if (sys.Traits[i].Type == BodyType.GasGiant) { gasGiant = sys.Layout.Bodies[i].Id; return seed; }
            }
            throw new InvalidOperationException("no seed with a home gas giant");
        }

        private static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        /// <summary>Surveys a home-system body through the commands, as a player would.</summary>
        private static void Survey(Game g, int bodyId, ref long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            var m = g.FindMissionForBody(bodyId);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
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

        /// <summary>A new game whose home gas giant has been surveyed for real (its stored traits are the generated ones).</summary>
        private static Game SurveyedGasGiant(out long now, out int gasGiant)
        {
            long seed = SeedWithHomeGasGiant(out gasGiant);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            now = T0;
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Survey(g, gasGiant, ref now);
            return g;
        }

        /// <summary>A gas-giant colony past the opening contracts, with the research done.</summary>
        private static Colony OrbitalColony(out Game g, out long now)
        {
            int gasGiant;
            g = SurveyedGasGiant(out now, out gasGiant);
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;   // past the opening, every facility available
            Research(g, GameConfig.ResearchOrbitalPlatforms, ref now);
            Assert.Equal(Err.Ok, g.EstablishOutpost(gasGiant, now));
            return g.FindColonyOnBody(gasGiant);
        }

        /// <summary>Lets every job finish.</summary>
        private static void FinishJobs(Game g, ref long now)
        {
            now += 10 * 60_000;
            g.Settle(now, true);
        }

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        // ------------------------------------------------------------------ research and settling

        [Fact]
        public void OrbitalPlatformsIsADevelopmentProjectNeedingDeepStorageAndModularConstruction()
        {
            var c = GameConfig.CreateDefault();
            var def = c.FindResearch(GameConfig.ResearchOrbitalPlatforms);
            Assert.NotNull(def);
            Assert.Equal(22, def.Id);
            Assert.Equal(ResearchBranch.Development, def.Branch);
            Assert.Equal(EffectKind.OrbitalPlatforms, def.Effect);
            Assert.Equal(300, def.CostData);
            Assert.Equal(120, def.CostAlloy);
            Assert.Equal(340, def.Seconds);   // 30 minutes until v0.29.0, then 15; under 6 since v0.30.1 (docs/BALANCE.md)
            Assert.Equal(new[] { 5, 14 }, def.Prereqs);
            Assert.Null(c.ValidateResearch());
            Assert.Contains(def, c.ResearchInBranch(ResearchBranch.Development));

            var g = Game.NewGame(c, 12345, T0);
            g.State.ResearchData = 10_000 * Units.Data;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.PrerequisiteMissing, g.StartResearch(22, T0));
        }

        [Fact]
        public void ResearchGatesSettlingAGasGiant()
        {
            long now;
            int gasGiant;
            var g = SurveyedGasGiant(out now, out gasGiant);
            var body = g.FindBody(gasGiant);

            // The survey stored the generated traits unchanged.
            Assert.Equal(BodyType.GasGiant, body.Type);
            Assert.False(body.Colonizable);
            Assert.Equal(0, body.Slots);
            Assert.Equal(0, body.Solar);
            Assert.True(Game.IsOrbital(body));
            Assert.False(g.HasOrbitalPlatforms());
            Assert.False(g.CanSettle(body));

            long credits = g.State.Credits;
            Assert.Equal(Err.PrerequisiteMissing, g.EstablishOutpost(gasGiant, now));
            Assert.Null(g.FindColonyOnBody(gasGiant));
            Assert.Equal(credits, g.State.Credits);

            Research(g, GameConfig.ResearchOrbitalPlatforms, ref now);
            Assert.True(g.HasOrbitalPlatforms());
            Assert.True(g.CanSettle(body));
            Assert.Equal(Err.Ok, g.EstablishOutpost(gasGiant, now));
            var colony = g.FindColonyOnBody(gasGiant);
            Assert.NotNull(colony);
            Assert.True(g.IsOrbitalColony(colony));
            Assert.Equal(Err.AlreadyDone, g.EstablishOutpost(gasGiant, now));

            // Settling changed nothing stored about the world.
            Assert.False(body.Colonizable);
            Assert.Equal(0, body.Slots);
            Assert.Equal(0, body.Solar);
        }

        [Fact]
        public void AnUnsurveyedGasGiantCannotBeSettledEvenWithTheResearch()
        {
            long seed;
            int gasGiant;
            seed = SeedWithHomeGasGiant(out gasGiant);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            long now = T0;
            g.State.Credits = 100_000 * Units.Credits;
            Research(g, GameConfig.ResearchOrbitalPlatforms, ref now);
            var body = g.FindBody(gasGiant);
            Assert.False(Game.IsOrbital(body));
            Assert.False(g.CanSettle(body));
            Assert.Equal(Err.PrerequisiteMissing, g.EstablishOutpost(gasGiant, now));
        }

        [Fact]
        public void AGasGiantColonyHasFourOrbitalSitesOpenedByTiers()
        {
            Game g;
            long now;
            var colony = OrbitalColony(out g, out now);
            var body = g.FindBody(colony.BodyId);
            Assert.Equal(4, g.Config.GasGiantSlots);
            Assert.Equal(4, g.SiteCount(body));
            Assert.Equal(3, g.UnlockedSlots(colony));   // an outpost opens three, like any world
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 3, FacilityType.Generator, now));

            Assert.Equal(Err.Ok, g.UpgradeTier(colony.Id, now));
            Assert.Equal(4, g.UnlockedSlots(colony));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 3, FacilityType.Generator, now));

            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeTier(colony.Id, now));
            Assert.Equal(4, g.UnlockedSlots(colony));   // the body's four sites are the ceiling
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 4, FacilityType.Generator, now));
        }

        // ------------------------------------------------------------------ what can be built where

        [Fact]
        public void ExtractorIsRefusedOnAGasGiant()
        {
            Game g;
            long now;
            var colony = OrbitalColony(out g, out now);
            long credits = g.State.Credits;
            Assert.Equal(Err.NotAllowed, g.FacilityAllowed(colony, FacilityType.Extractor));
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 0, FacilityType.Extractor, now));
            Assert.Empty(colony.Facilities);
            Assert.Equal(credits, g.State.Credits);

            // Refused for the world, not for the opening guard: the same answer before contract 3.
            g.State.ContractIndex = 0;
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 0, FacilityType.Extractor, now));

            // Everything else may be built in orbit.
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Depot, FacilityType.Harvester })
                Assert.Equal(Err.Ok, g.FacilityAllowed(colony, type));
        }

        [Fact]
        public void HarvesterIsRefusedEverywhereButAGasGiant()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long now = T0;
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            int rocky = BodyOfType(g, BodyType.Rocky);
            Survey(g, rocky, ref now);
            Research(g, GameConfig.ResearchOrbitalPlatforms, ref now);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            var colony = g.FindColonyOnBody(rocky);
            Assert.False(g.IsOrbitalColony(colony));

            long credits = g.State.Credits;
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 0, FacilityType.Harvester, now));
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 0, FacilityType.Harvester, now));
            Assert.Empty(colony.Facilities);
            Assert.Equal(credits, g.State.Credits);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Extractor, now));
        }

        [Fact]
        public void HarvesterCostsAlloyFromTheFirstLevelAndFollowsTheOpeningGuard()
        {
            Game g;
            long now;
            var colony = OrbitalColony(out g, out now);
            var def = g.Config.Facilities[FacilityType.Harvester];
            Assert.Equal(20, g.Config.CostAlloy(def, 1));

            g.State.ContractIndex = 0;
            Assert.Equal(Err.PrerequisiteMissing, g.Build(colony.Id, 0, FacilityType.Harvester, now));
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;

            long alloy = g.State.Station.Alloy, credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Harvester, now));
            Assert.Equal(alloy - 20 * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(credits - g.FacilityCostCredits(def, 1) * Units.Credits, g.State.Credits);

            g.State.Station.Alloy = 0;
            Assert.Equal(Err.InsufficientAlloy, g.Build(colony.Id, 1, FacilityType.Harvester, now));
        }

        // ------------------------------------------------------------------ production

        [Fact]
        public void GeneratorsRunFiftyPercentStrongerAroundAGasGiant()
        {
            Game g;
            long now;
            var colony = OrbitalColony(out g, out now);
            var body = g.FindBody(colony.BodyId);
            Assert.Equal(1500, g.GeneratorPermille(body));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            FinishJobs(g, ref now);

            var gen = g.Config.Facilities[FacilityType.Generator];
            int fusion = 1000 + g.Bonus(EffectKind.PowerPermille);   // Fusion Cells is on the research path
            long expected = g.Config.Output(gen, 1) * 1500 / 1000 * fusion / 1000;
            Assert.Equal(expected, g.Plan.FindColony(colony.Id).PowerSupply);
            Assert.True(expected > 0);

            // On a surface world the same generator follows sunlight as before.
            int rocky = BodyOfType(g, BodyType.Rocky);
            Survey(g, rocky, ref now);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            var surface = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(surface.Id, 0, FacilityType.Generator, now));
            FinishJobs(g, ref now);
            var rockyBody = g.FindBody(rocky);
            Assert.Equal(rockyBody.Solar, g.GeneratorPermille(rockyBody));
            Assert.Equal(g.Config.Output(gen, 1) * rockyBody.Solar / 1000 * fusion / 1000, g.Plan.FindColony(surface.Id).PowerSupply);
        }

        [Fact]
        public void HarvesterIncomeIsMeasuredAndScalesWithLevelPowerAndMarket()
        {
            Game g;
            long now;
            var colony = OrbitalColony(out g, out now);
            var def = g.Config.Facilities[FacilityType.Harvester];

            // Without power a harvester earns nothing.
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Harvester, now));
            FinishJobs(g, ref now);
            Assert.Equal(0, g.Plan.FindColony(colony.Id).HarvestRate);

            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Generator, now));
            FinishJobs(g, ref now);
            var cp = g.Plan.FindColony(colony.Id);
            Assert.Equal(1000, cp.PowerPermille);
            Assert.Equal(3 * Units.Credits, g.Config.Output(def, 1));
            Assert.Equal(3 * Units.Credits, cp.HarvestRate);   // 3 credits a second at level 1, no market bonus yet
            Assert.Equal(g.HarvestRate(def, 1), cp.HarvestRate);

            // Measured: ten minutes with no routes earn exactly the harvest (credits are far above the relief floor).
            long credits = g.State.Credits, income = g.State.Stats.CreditsIncome;
            var report = g.Settle(now + 600_000, true);
            now += 600_000;
            Assert.Equal(600 * 3 * Units.Credits, g.State.Credits - credits);
            Assert.Equal(600 * 3 * Units.Credits, g.State.Stats.CreditsIncome - income);
            Assert.Equal(600 * 3 * Units.Credits, report.CreditsEarned);

            // Level 2: +22.5% since v0.29.0 (+45% before: the breakpoints at levels 5 and 10 carry the rest).
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 0, now));
            FinishJobs(g, ref now);
            Assert.Equal(3_675_000, g.Plan.FindColony(colony.Id).HarvestRate);

            // The market bonus (Trade Exchange, +20%) applies: the gas is sold on the spot.
            Research(g, 18, ref now);
            Assert.Equal(3_675_000L * 1200 / 1000, g.Plan.FindColony(colony.Id).HarvestRate);

            // Short of power, the harvester slows with every other machine.
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeTier(colony.Id, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Laboratory, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 3, FacilityType.Refinery, now));
            FinishJobs(g, ref now);
            cp = g.Plan.FindColony(colony.Id);
            Assert.True(cp.PowerPermille < 1000);
            Assert.Equal(3_675_000L * 1200 / 1000 * cp.PowerPermille / 1000, cp.HarvestRate);
        }

        [Fact]
        public void HarvestIncomeStopsAtTheAccrualCapLikeAllProduction()
        {
            Game g;
            long now;
            var colony = OrbitalColony(out g, out now);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Harvester, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Generator, now));
            FinishJobs(g, ref now);
            long rate = g.Plan.FindColony(colony.Id).HarvestRate;
            Assert.True(rate > 0);

            // Away for two days with no research extending the cap: production stops after twelve hours.
            long credits = g.State.Credits;
            var report = g.Settle(now + 48 * 3600_000L, false);
            Assert.True(report.CapReached);
            Assert.Equal(g.AccrualCapTicks(), report.ProductionTicks);
            Assert.Equal(report.ProductionTicks * rate, g.State.Credits - credits);
        }

        // ------------------------------------------------------------------ exactness

        [Fact]
        public void FastForwardMatchesTickByTickWithHarvesters()
        {
            var rng = new Rng(20261220);
            var extra = new Rng(9001);
            int jumped = 0, harvesting = 0, relief = 0;
            for (int n = 0; n < 1200; n++)
            {
                long[] start;
                var plan = EconomyTests.RandomPlan(ref rng, out start, false);
                AddHarvest(plan, ref extra);
                foreach (var c in plan.Colonies) if (c.HarvestRate > 0) { harvesting++; break; }
                if (plan.ReliefRate > 0) relief++;
                long ticks = extra.Chance(300) ? extra.Range(1, 40) : extra.Range(40, 50000);

                var reference = (long[])start.Clone();
                var fast = (long[])start.Clone();
                Economy.SimulateReference(reference, plan, ticks);
                Economy.Simulate(fast, plan, ticks);
                Assert.True(AreEqual(reference, fast), "case " + n + " diverged after " + ticks + " ticks");
                if (ticks > 1000) jumped++;
            }
            Assert.True(jumped > 100);
            Assert.True(harvesting > 600);
            Assert.True(relief > 300);
        }

        [Fact]
        public void SplittingAnIntervalNeverChangesTheResultWithHarvesters()
        {
            var rng = new Rng(4711);
            var extra = new Rng(1234);
            for (int n = 0; n < 400; n++)
            {
                long[] start;
                var plan = EconomyTests.RandomPlan(ref rng, out start, false);
                AddHarvest(plan, ref extra);
                long ticks = extra.Range(100, 43200);

                var whole = (long[])start.Clone();
                Economy.Simulate(whole, plan, ticks);
                var pieces = (long[])start.Clone();
                long left = ticks;
                while (left > 0)
                {
                    long part = Math.Min(left, extra.Range(1, 5000));
                    Economy.Simulate(pieces, plan, part);
                    left -= part;
                }
                Assert.True(AreEqual(whole, pieces), "case " + n);
            }
        }

        [Fact]
        public void HarvestStartingBelowTheReliefFloorHandsOverExactly()
        {
            // Relief tops credits up towards the floor; the harvest pushes them past it part-way
            // through. The fast-forward must cross that change exactly.
            var plan = new EconomyPlan
            {
                RefineRatio = Units.Alloy / (2 * Units.Ore), VectorSize = EconomyPlan.VColonyBase + 2,
                ReliefRate = Units.Credits / 2, ReliefFloor = 250 * Units.Credits,
                Colonies = new[] { new ColonyPlan { ColonyId = 1, OreIdx = 10, AlloyIdx = 11, HarvestRate = 1_234_567 } },
            };
            var a = new long[plan.VectorSize];
            var b = new long[plan.VectorSize];
            Economy.SimulateReference(a, plan, 100_000);
            Economy.Simulate(b, plan, 100_000);
            Assert.True(AreEqual(a, b));
            Assert.Equal(100_000L * 1_234_567 + ReliefTotal(plan), a[EconomyPlan.VStatCreditsIncome]);
            Assert.Equal(a[EconomyPlan.VCredits], a[EconomyPlan.VStatCreditsIncome]);
        }

        /// <summary>Relief paid when the harvest alone climbs from zero: grants stop once credits reach the floor.</summary>
        private static long ReliefTotal(EconomyPlan plan)
        {
            long credits = 0, paid = 0;
            var c = plan.Colonies[0];
            for (int t = 0; t < 100_000; t++)
            {
                long grant = Math.Min(plan.ReliefRate, Math.Max(0, plan.ReliefFloor - credits));
                credits += grant + c.HarvestRate;
                paid += grant;
            }
            return paid;
        }

        [Fact]
        public void SettlingOnceOrInPiecesGivesTheSameGameWithHarvesters()
        {
            Game a = RunningOrbitalGame(out long now), b = RunningOrbitalGame(out long nowB);
            Assert.Equal(now, nowB);
            Assert.Equal(Dump(a.State), Dump(b.State));

            long end = now + 10 * 3600_000L + 517;
            a.Settle(end, false);
            var rng = new Rng(31337);
            long t = now;
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, 2_400_000));
                b.Settle(t, false);
            }
            Assert.Equal(Dump(a.State), Dump(b.State));
            Assert.True(a.State.Stats.CreditsIncome > 0);
        }

        /// <summary>A gas-giant colony with harvesters and a lab, beside a mining colony with a route, and jobs in flight.</summary>
        private static Game RunningOrbitalGame(out long now)
        {
            Game g;
            var colony = OrbitalColony(out g, out now);
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeTier(colony.Id, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Harvester, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Harvester, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 3, FacilityType.Laboratory, now));

            int rocky = BodyOfType(g, BodyType.Rocky);
            Survey(g, rocky, ref now);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            var mine = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(mine.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(mine.Id, 1, FacilityType.Extractor, now));
            FinishJobs(g, ref now);

            Ship hauler = null;
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) hauler = s;
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, mine.Id, colony.Id, Res.Ore, now));   // ore hauled up to the platforms
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 1, now));   // a harvester upgrade finishes mid-interval
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 0, now));
            return g;
        }

        private static void AddHarvest(EconomyPlan plan, ref Rng rng)
        {
            foreach (var c in plan.Colonies)
                c.HarvestRate = rng.Chance(650) ? rng.Range(1, 20_000_000) : 0;
        }

        private static bool AreEqual(long[] a, long[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ saves

        /// <summary>
        /// The v0.1.0 fixture played for ten hours: a tier, an upgrade, a refinery, settles with and
        /// without the player present. The expected text was produced by the v0.11.0 rules
        /// (feature/strings, before orbital platforms) running this same script.
        /// </summary>
        private const string OldSaveBefore = "3|Ok|Ok|71948400000|30000000|0|0|37179200|300000000|35979200|71958400000|43200|600000/300000000|1:2,2:2,3:1,";

        private static string PlayOldSave(string json)
        {
            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(json, Json));
            long now = g.State.LastSettledMs;
            var sb = new StringBuilder();
            var colony = g.State.Colonies[0];
            sb.Append(g.UnlockedSlots(colony)).Append('|');
            now += 1800_000; g.Settle(now, false);
            sb.Append(g.Upgrade(colony.Id, 0, now)).Append('|');
            sb.Append(g.Build(colony.Id, 2, FacilityType.Refinery, now)).Append('|');
            now += 3 * 3600_000; g.Settle(now, false);
            now += 7 * 3600_000; g.Settle(now, true);
            var s = g.State;
            sb.Append(s.Credits).Append('|').Append(s.ResearchData).Append('|').Append(s.Station.Ore).Append('|').Append(s.Station.Alloy).Append('|');
            sb.Append(s.Stats.OreExtracted).Append('|').Append(s.Stats.AlloyProduced).Append('|').Append(s.Stats.OreDelivered).Append('|');
            sb.Append(s.Stats.CreditsIncome).Append('|').Append(s.AccrualBudgetTicks).Append('|');
            foreach (var c in s.Colonies) sb.Append(c.Inv.Ore).Append('/').Append(c.Inv.Alloy).Append('|');
            foreach (var c in s.Colonies) foreach (var f in c.Facilities) sb.Append((int)f.Type).Append(':').Append(f.Level).Append(',');
            return sb.ToString();
        }

        [Fact]
        public void OldSaveLoadsAndPlaysExactlyAsBefore()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            Assert.Equal(OldSaveBefore, PlayOldSave(text));

            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, Json));
            Assert.False(g.HasOrbitalPlatforms());
            Assert.Equal(ResearchStatus.NotStarted, g.FindResearch(GameConfig.ResearchOrbitalPlatforms).Status);
            foreach (var cp in g.Plan.Colonies) Assert.Equal(0, cp.HarvestRate);
            foreach (var s in g.State.Systems)
                foreach (var b in s.Bodies)
                    Assert.Equal(b.Surveyed && b.Colonizable, g.CanSettle(b));
        }

        [Fact]
        public void AGasGiantSurveyedBeforeThisUpdateCanBeSettledAfterTheResearch()
        {
            // A save from before v0.12.0 stores a surveyed gas giant exactly as a new survey does.
            long now;
            int gasGiant;
            var g = SurveyedGasGiant(out now, out gasGiant);
            var copy = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
            Assert.Equal(Err.PrerequisiteMissing, copy.EstablishOutpost(gasGiant, now));
            Research(copy, GameConfig.ResearchOrbitalPlatforms, ref now);
            Assert.Equal(Err.Ok, copy.EstablishOutpost(gasGiant, now));

            // And a gas-giant colony survives a save round trip with its harvester.
            var colony = copy.FindColonyOnBody(gasGiant);
            copy.State.ContractIndex = copy.Config.StarterOnlyUntilContract;
            Assert.Equal(Err.Ok, copy.Build(colony.Id, 0, FacilityType.Harvester, now));
            Assert.Equal(Err.Ok, copy.Build(colony.Id, 1, FacilityType.Generator, now));
            FinishJobs(copy, ref now);
            var again = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(copy.State), Json));
            Assert.Equal(FacilityType.Harvester, again.FindFacility(again.FindColonyOnBody(gasGiant), 0).Type);
            Assert.Equal(copy.Plan.FindColony(colony.Id).HarvestRate, again.Plan.FindColony(colony.Id).HarvestRate);
            Assert.True(again.Plan.FindColony(colony.Id).HarvestRate > 0);
        }

        [Fact]
        public void TheWorldGeneratorStillMakesGasGiantsUncolonizableWithNoSlots()
        {
            for (long seed = 1; seed < 300; seed++)
                for (int system = 0; system < 3; system++)
                {
                    var sys = WorldGenerator.Generate(seed, system, WorldGenerator.CurrentVersion);
                    Assert.Null(WorldGenerator.Validate(sys));
                    foreach (var t in sys.Traits)
                        if (t.Type == BodyType.GasGiant)
                        {
                            Assert.False(t.Colonizable);
                            Assert.Equal(0, t.Slots);
                            Assert.Equal(0, t.Solar);
                        }
                }
        }

        // ------------------------------------------------------------------ strings

        private static readonly string[] NewKeys =
        {
            "facility.harvester.name", "facility.harvester.blurb", "facility.harvester.a",
            "research.22.name", "research.22.blurb",
            "body.blurb.gasgiant",
            "hud.body.orbital_sites", "hud.body.orbital_power", "hud.body.orbital_text", "hud.body.orbital_needs", "hud.body.establish_orbital",
            "hud.stat.credits",
            "hud.colony.tap_platform", "hud.colony.no_ore_orbital", "hud.colony.harvest", "hud.colony.no_harvester",
            "hud.slot.option_unavailable", "hud.slot.no_extractor_orbital", "hud.slot.platform", "hud.slot.platform_locked",
        };

        [Fact]
        public void EveryNewTextResolvesInEnglish()
        {
            foreach (string key in NewKeys)
            {
                Assert.True(Strings.English.Has(key), key + " is missing");
                string text = Strings.English.F(key, "a", "b", "c");
                Assert.False(StringTable.IsMissing(text), key + " does not format");
            }
            Assert.Equal("Gas Harvester", Strings.FacilityName(FacilityType.Harvester));
            Assert.Equal("a Gas Harvester", Strings.FacilityWithArticle(FacilityType.Harvester));
            Assert.Equal("Orbital Platforms", Strings.ResearchName(GameConfig.ResearchOrbitalPlatforms));
            Assert.DoesNotContain("later update", Strings.T("body.blurb.gasgiant"));
            Assert.Equal("Establish orbital platform  -  150 cr", Strings.F("hud.body.establish_orbital", "150 cr"));
            Assert.Equal("Selling gas for 180/min credits", Strings.F("hud.colony.harvest", Format.PerMinute(3 * Units.Credits, Res.Credits)));
        }
    }
}
