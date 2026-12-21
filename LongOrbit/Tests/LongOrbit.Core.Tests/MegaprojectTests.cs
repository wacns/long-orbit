using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Megaprojects (v0.16.0): six wonders built at the home system in five stages, one stage at a
    /// time, each stage a permanent bonus through the research effect groups and their ceilings.
    /// </summary>
    public class MegaprojectTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        /// <summary>A game with the station at the level megaprojects need and a large stockpile.</summary>
        private static Game Ready(out long now)
        {
            now = T0;
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.State.StationLevel = g.Config.MegaMinStationLevel;
            g.State.Credits = 2_000_000_000L * Units.Credits;
            g.State.ResearchData = 5_000_000L * Units.Data;
            g.State.Station.Alloy = 7000L * Units.Alloy;
            // Deep Storage, so stage 5 (6,554 alloy) fits the level 6 station.
            g.FindResearch(5).Status = ResearchStatus.Done;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));   // rebuilds the plan
            return g;
        }

        /// <summary>Starts the next stage of a project and settles past its end.</summary>
        private static SettleReport BuildStage(Game g, int id, ref long now)
        {
            g.State.Station.Alloy = Math.Max(g.State.Station.Alloy, g.MegaStageAlloy(g.MegaNextStage(id)) * Units.Alloy);
            Assert.Equal(Err.Ok, g.StartMegaproject(id, now));
            now = g.FindMegaproject(id).EndMs;
            return g.Settle(now, true);
        }

        // ------------------------------------------------------------------ the catalogue

        [Fact]
        public void SixProjectsOfFiveStagesWithTextForEverything()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(6, c.Megaprojects.Count);
            var ids = new HashSet<int>();
            foreach (var def in c.Megaprojects)
            {
                Assert.True(def.Id > 0 && ids.Add(def.Id), "megaproject id " + def.Id);
                Assert.Equal(5, def.StageCount);
                Assert.Equal(def.Effects.Length, def.Values.Length);
                Assert.Equal(def.Name, Strings.MegaprojectName(def.Id));
                Assert.Equal(def.Blurb, Strings.MegaprojectBlurb(def.Id));
                for (int s = 0; s < def.StageCount; s++)
                {
                    Assert.True(def.Values[s] > 0);
                    Assert.NotNull(Strings.MegaEffectKey(def.Effects[s]));
                    Assert.False(StringTable.IsMissing(Strings.MegaEffect(def.Effects[s], def.Values[s])));
                }
                Assert.False(StringTable.IsMissing(Strings.MegaEffects(def, def.StageCount)));
            }
            Assert.Equal("Orbital Ring", Strings.MegaprojectName(MegaprojectCatalog.OrbitalRing));
            Assert.Equal("+100% storage at colonies and the station, room for 2 more haulers",
                Strings.MegaEffects(c.FindMegaproject(MegaprojectCatalog.OrbitalRing), 5));
            Assert.Equal("ore and alloy sell for +10%", Strings.MegaEffects(c.FindMegaproject(MegaprojectCatalog.TradeConcourse), 1));
            Assert.Equal("Trade Concourse: stage 2 of 5 complete", Strings.F("job.mega_stage", "Trade Concourse", 2, 5));
            Assert.Equal("Megaproject complete: Dyson Lattice", Strings.F("job.mega_complete", "Dyson Lattice"));
        }

        [Fact]
        public void PricesAreALateGameSinkAndEveryStageFitsTheStation()
        {
            var c = GameConfig.CreateDefault();
            // Twice the v0.16.0 prices since v0.29.0: the breakpoints double a built-up economy's income.
            long[] credits = { 8_000_000, 12_800_000, 20_480_000, 32_768_000, 52_428_800 };
            long total = 0;
            for (int s = 1; s <= 5; s++)
            {
                Assert.Equal(credits[s - 1], c.MegaStageCredits(s));
                total += c.MegaStageCredits(s);
                Assert.InRange(c.MegaStageMs(s), 2 * 3600_000L, 11 * 3600_000L);
                Assert.InRange(c.MegaStageData(s), 20_000, 140_000);
            }
            // 126M credits (63M before v0.29.0): two to five days of a built-up economy (2-4M an hour).
            Assert.InRange(total, 96_000_000, 240_000_000);

            // Alloy is paid from the station: every stage fits the level 10 station without research,
            // the station at the level megaprojects open with Deep Storage, and the largest reserve.
            var g = Game.NewGame(c, 12345, T0);
            long most = c.MegaStageAlloy(5);
            Assert.True(most * Units.Alloy <= g.StationCap(Res.Alloy, c.StationMaxLevel), "stage 5 alloy does not fit the station");
            g.FindResearch(5).Status = ResearchStatus.Done;
            Assert.True(most * Units.Alloy <= g.StationCap(Res.Alloy, c.MegaMinStationLevel));
            Assert.True(most <= c.AlloyReserveSteps[c.AlloyReserveSteps.Length - 1]);

            // v0.31.0 (on purpose): from station level 10, where sales double, every stage costs x3
            // credits (SinkPricePermille); alloy and data do not change. Below 10 the prices above hold.
            var station = Game.NewGame(c, 12345, T0);
            station.State.StationLevel = 9;
            for (int s = 1; s <= 5; s++) Assert.Equal(credits[s - 1], station.MegaStageCredits(s));
            station.State.StationLevel = 10;
            for (int s = 1; s <= 5; s++)
            {
                Assert.Equal(3 * credits[s - 1], station.MegaStageCredits(s));
                Assert.Equal(c.MegaStageData(s), station.MegaStageData(s));
                Assert.Equal(c.MegaStageAlloy(s), station.MegaStageAlloy(s));
            }
        }

        [Fact]
        public void EveryBonusStaysUnderItsCeilingWithAllResearchAndEveryStage()
        {
            var c = GameConfig.CreateDefault();
            var sums = new Dictionary<EffectKind, int>();
            foreach (var r in c.Research) { int v; sums.TryGetValue(r.Effect, out v); sums[r.Effect] = v + r.Value; }
            foreach (var m in c.Megaprojects)
                for (int s = 0; s < m.StageCount; s++) { int v; sums.TryGetValue(m.Effects[s], out v); sums[m.Effects[s]] = v + m.Values[s]; }
            foreach (var kv in sums)
            {
                bool reduction = kv.Key.ToString().EndsWith("TimePermille") || kv.Key.ToString().EndsWith("CostPermille");
                if (kv.Key == EffectKind.AccrualHours) continue;
                // The station adds docking and market bonuses on top; the research and megaproject
                // part alone leaves room under both ceilings, so nothing gets free or instant.
                Assert.True(kv.Value <= (reduction ? c.ReductionCeilingPermille - 100 : c.BonusCeilingPermille), kv.Key + " sums to " + kv.Value);
            }
        }

        // ------------------------------------------------------------------ the command

        [Fact]
        public void MegaprojectsOpenAtTheStationLevelAndChargeExactly()
        {
            long now;
            var g = Ready(out now);
            g.State.StationLevel = g.Config.MegaMinStationLevel - 1;
            Assert.False(g.MegaprojectsUnlocked());
            Assert.Equal(Err.PrerequisiteMissing, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            g.State.StationLevel = g.Config.MegaMinStationLevel;
            Assert.Equal(Err.UnknownTarget, g.StartMegaproject(99, now));

            // Short of any one resource changes nothing.
            string before = Dump(g.State);
            long credits = g.State.Credits;
            g.State.Credits = (g.MegaStageCredits(1) - 1) * Units.Credits;
            Assert.Equal(Err.InsufficientCredits, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            g.State.Credits = credits;
            long alloy = g.State.Station.Alloy;
            g.State.Station.Alloy = (g.MegaStageAlloy(1) - 1) * Units.Alloy;
            Assert.Equal(Err.InsufficientAlloy, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            g.State.Station.Alloy = alloy;
            long data = g.State.ResearchData;
            g.State.ResearchData = (g.MegaStageData(1) - 1) * Units.Data;
            Assert.Equal(Err.InsufficientData, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            g.State.ResearchData = data;
            Assert.Empty(g.State.Megaprojects);

            Assert.Equal(Err.Ok, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            Assert.Equal(credits - 8_000_000L * Units.Credits, g.State.Credits);
            Assert.Equal(alloy - 1000L * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(data - 20_000L * Units.Data, g.State.ResearchData);
            var active = g.ActiveMegaproject();
            Assert.Equal(MegaprojectCatalog.OrbitalRing, active.Id);
            Assert.Equal(now + 2 * 3600_000L, active.EndMs);
            // One stage at a time across every project.
            Assert.Equal(Err.Busy, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            Assert.Equal(Err.Busy, g.StartMegaproject(MegaprojectCatalog.TradeConcourse, now));
            Assert.NotEqual(before, Dump(g.State));
        }

        [Fact]
        public void AStageFinishesThroughTheSettlementAndGrantsItsBonus()
        {
            long now;
            var g = Ready(out now);
            long cap = g.Plan.StationAlloyCap;
            int haulers = g.MaxHaulers();

            Assert.Equal(Err.Ok, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            long end = g.FindMegaproject(MegaprojectCatalog.OrbitalRing).EndMs;
            var early = g.Settle(end - 1000, true);
            Assert.Equal(0, g.MegaStagesDone(MegaprojectCatalog.OrbitalRing));
            Assert.DoesNotContain(early.Completed, line => line.Contains("Orbital Ring"));
            var report = g.Settle(end, true);
            Assert.Equal(1, g.MegaStagesDone(MegaprojectCatalog.OrbitalRing));
            Assert.Null(g.ActiveMegaproject());
            Assert.Contains("Orbital Ring: stage 1 of 5 complete", report.Completed);
            // Stage 1: +25% storage, on top of Deep Storage's +100%.
            Assert.Equal(1250, g.Bonus(EffectKind.StoragePermille));
            Assert.Equal(g.StationCap(Res.Alloy, g.StationLevel()), g.Plan.StationAlloyCap);
            Assert.True(g.Plan.StationAlloyCap > cap * 1120 / 1000);
            Assert.Equal(haulers, g.MaxHaulers());

            now = end;
            BuildStage(g, MegaprojectCatalog.OrbitalRing, ref now);
            Assert.Equal(haulers + 1, g.MaxHaulers());   // stage 2: a hauler bay
            BuildStage(g, MegaprojectCatalog.OrbitalRing, ref now);
            BuildStage(g, MegaprojectCatalog.OrbitalRing, ref now);
            var last = BuildStage(g, MegaprojectCatalog.OrbitalRing, ref now);
            Assert.Contains("Megaproject complete: Orbital Ring", last.Completed);
            Assert.True(g.MegaprojectComplete(MegaprojectCatalog.OrbitalRing));
            Assert.Equal(1, g.MegaprojectsCompleted());
            Assert.Equal(haulers + 2, g.MaxHaulers());
            Assert.Equal(2000, g.Bonus(EffectKind.StoragePermille));
            Assert.Equal(Err.MaxLevel, g.StartMegaproject(MegaprojectCatalog.OrbitalRing, now));
            Assert.Equal(5, g.MegaStagesTotal());

            // Later projects cost 25% more for each one complete; alloy and time do not change.
            Assert.Equal(1250, g.MegaPricePermille());
            Assert.Equal(10_000_000, g.MegaStageCredits(1));
            Assert.Equal(25_000, g.MegaStageData(1));
            Assert.Equal(1000, g.MegaStageAlloy(1));
        }

        [Fact]
        public void EveryProjectChangesTheRules()
        {
            long now;
            var g = Ready(out now);
            Research(g, 18);   // Trade Exchange: +20% market
            long ore = g.MarketPrice(Res.Ore), alloy = g.MarketPrice(Res.Alloy);
            BuildStage(g, MegaprojectCatalog.TradeConcourse, ref now);
            Assert.Equal(g.Config.OrePrice * (1000 + 200 + 100 + g.StationMarketPermille(g.StationLevel())) / 1000, g.MarketPrice(Res.Ore));
            Assert.True(g.MarketPrice(Res.Ore) > ore && g.MarketPrice(Res.Alloy) > alloy);
            BuildStage(g, MegaprojectCatalog.TradeConcourse, ref now);
            Assert.Equal(100, g.MegaBonus(EffectKind.HaulPermille));

            BuildStage(g, MegaprojectCatalog.DysonLattice, ref now);
            Assert.Equal(150, g.Bonus(EffectKind.PowerPermille));
            BuildStage(g, MegaprojectCatalog.DeepSpaceArray, ref now);
            Assert.Equal(150, g.Bonus(EffectKind.LabPermille));
            BuildStage(g, MegaprojectCatalog.DeepSpaceArray, ref now);
            // 10% faster. Measured on a world in another system: the very first home survey takes
            // FirstSurveySeconds (5 s) since v0.29.0, and this game has surveyed nothing yet.
            Assert.Equal(60 * 900 / 1000, g.SurveySeconds(WorldGenerator.BodyId(1, 1)));
            BuildStage(g, MegaprojectCatalog.StellarFoundry, ref now);
            Assert.Equal(150, g.Bonus(EffectKind.RefinePermille));
            BuildStage(g, MegaprojectCatalog.StellarFoundry, ref now);
            Assert.Equal(100, g.Bonus(EffectKind.ExtractPermille));

            long jump = g.JumpCostCredits();
            BuildStage(g, MegaprojectCatalog.HyperlaneBeacon, ref now);
            Assert.Equal(jump * 900 / 1000, g.JumpCostCredits());
        }

        private static void Research(Game g, int id)
        {
            g.FindResearch(id).Status = ResearchStatus.Done;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, g.State.AutoSellOre, T0));
        }

        // ------------------------------------------------------------------ time and saves

        [Fact]
        public void SettlingAcrossAStageInOnePieceOrManyGivesTheSameState()
        {
            long now;
            var a = Ready(out now);
            int bodyId = WorldGenerator.BodyId(0, 1);
            var body = a.FindBody(bodyId);
            body.Surveyed = true; body.Colonizable = true; body.Slots = 5;
            body.OreRichness = body.Solar = body.RefineBonus = body.LabBonus = body.PowerUpkeep = 1000;
            var colony = new Colony { Id = a.State.NextId++, BodyId = bodyId };
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 3 });
            colony.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 4 });
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 2 });
            a.State.Colonies.Add(colony);
            var hauler = a.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, a.AssignRoute(hauler.Id, colony.Id, 0, Res.Ore, now));
            Assert.Equal(Err.Ok, a.SetSellReserve(Res.Ore, 1000, now));
            // The Foundry's first stage raises refining while the economy runs.
            Assert.Equal(Err.Ok, a.StartMegaproject(MegaprojectCatalog.StellarFoundry, now));
            var b = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(a.State), Json));

            long end = now + 9 * 3600_000L;
            a.Settle(end, false);
            var rng = new Rng(16);
            long t = now;
            while (t < end) { t = Math.Min(end, t + rng.Range(1, 5400) * 1000L + rng.Range(0, 999)); b.Settle(t, false); }
            Assert.Equal(1, a.MegaStagesDone(MegaprojectCatalog.StellarFoundry));
            Assert.Equal(Dump(a.State), Dump(b.State));
        }

        [Fact]
        public void ProgressSurvivesASaveAndLoad()
        {
            long now;
            var g = Ready(out now);
            BuildStage(g, MegaprojectCatalog.HyperlaneBeacon, ref now);
            BuildStage(g, MegaprojectCatalog.HyperlaneBeacon, ref now);
            Assert.Equal(Err.Ok, g.StartMegaproject(MegaprojectCatalog.DysonLattice, now));
            var copy = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
            Assert.Equal(Dump(g.State), Dump(copy.State));
            Assert.Equal(2, copy.MegaStagesDone(MegaprojectCatalog.HyperlaneBeacon));
            Assert.Equal(MegaprojectCatalog.DysonLattice, copy.ActiveMegaproject().Id);
            Assert.Equal(g.Bonus(EffectKind.JumpTimePermille), copy.Bonus(EffectKind.JumpTimePermille));
            // Sorted by id, whatever the order they were started in.
            Assert.Equal(MegaprojectCatalog.DysonLattice, copy.State.Megaprojects[0].Id);
        }
    }
}
