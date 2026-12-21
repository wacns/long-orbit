using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Terraforming (v0.21.0): a long project per colony world, four stages along a few attributes
    /// that depend on the world type, one stage at a time across the empire, a bounded environment
    /// bonus for that world's production, and one more building site once complete.
    /// </summary>
    public class TerraformingTests
    {
        private const long T0 = 1_800_000_000_000;
        private const long Hour = 3600_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        /// <summary>
        /// A game with Planetary Engineering done, a large stockpile, and a settlement (tier 2, all
        /// four sites open) on the home system's rocky world with a generator, an extractor and a
        /// refinery and a laboratory at level 1.
        /// </summary>
        private static Game Ready(out Colony colony, out long now)
        {
            now = T0;
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.FindResearch(GameConfig.ResearchTerraforming).Status = ResearchStatus.Done;
            g.State.Credits = 2_000_000_000L * Units.Credits;
            g.State.ResearchData = 5_000_000L * Units.Data;
            g.State.Station.Alloy = 20_000L * Units.Alloy;
            colony = AddColony(g, 1, BodyType.Rocky, 4, 2);
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 10 });
            colony.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 1 });
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 1 });
            colony.Facilities.Add(new Facility { Slot = 3, Type = FacilityType.Laboratory, Level = 1 });
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));   // rebuilds the plan
            return g;
        }

        /// <summary>A colony on a home-system world of the given type, surveyed with neutral traits.</summary>
        private static Colony AddColony(Game g, int slot, BodyType type, int sites, int tier)
        {
            var body = g.FindBody(WorldGenerator.BodyId(0, slot));
            Assert.NotNull(body);
            body.Surveyed = true;
            body.Type = type;
            body.Colonizable = type != BodyType.GasGiant;
            body.OreRichness = body.Solar = body.RefineBonus = body.LabBonus = body.PowerUpkeep = 1000;
            body.Slots = type == BodyType.GasGiant ? 0 : sites;
            var c = new Colony { Id = g.State.NextId++, BodyId = body.Id, Tier = tier };
            g.State.Colonies.Add(c);
            return c;
        }

        /// <summary>Starts the next stage of a colony's world and settles to its end.</summary>
        private static SettleReport Stage(Game g, Colony c, ref long now)
        {
            Assert.Equal(Err.Ok, g.StartTerraform(c.Id, now));
            now = g.FindTerraform(c.BodyId).EndMs;
            return g.Settle(now, true);
        }

        // ------------------------------------------------------------------ the catalogue

        [Fact]
        public void EverySurfaceWorldHasFourStagesWithText()
        {
            foreach (BodyType type in Enum.GetValues(typeof(BodyType)))
            {
                var stages = TerraformCatalog.Stages(type);
                bool surface = type != BodyType.GasGiant && type != BodyType.Unknown;
                Assert.Equal(surface, TerraformCatalog.Terraformable(type));
                Assert.Equal(surface ? TerraformCatalog.StageCount : 0, stages.Length);
                int counted = 0;
                foreach (var a in TerraformCatalog.Attributes)
                {
                    counted += TerraformCatalog.StepsOf(type, a);
                    Assert.False(StringTable.IsMissing(Strings.TerraformAttributeName(a)));
                }
                Assert.Equal(stages.Length, counted);
                for (int s = 1; s <= stages.Length; s++)
                {
                    var a = TerraformCatalog.StageAttribute(type, s);
                    Assert.NotEqual(TerraformAttribute.None, a);
                    Assert.False(StringTable.IsMissing(Strings.TerraformStepName(type, a)), type + " stage " + s);
                }
                Assert.Equal(TerraformAttribute.None, TerraformCatalog.StageAttribute(type, stages.Length + 1));
            }
            // What each kind of world is missing comes first.
            Assert.Equal(TerraformAttribute.Atmosphere, TerraformCatalog.StageAttribute(BodyType.Rocky, 1));
            Assert.Equal(TerraformAttribute.Water, TerraformCatalog.StageAttribute(BodyType.Desert, 1));
            Assert.Equal(TerraformAttribute.Temperature, TerraformCatalog.StageAttribute(BodyType.Frozen, 1));
            Assert.Equal(TerraformAttribute.Temperature, TerraformCatalog.StageAttribute(BodyType.Volcanic, 1));
            Assert.Equal(3, TerraformCatalog.StepsOf(BodyType.Ocean, TerraformAttribute.Biosphere));
            Assert.Equal(1, TerraformCatalog.StepsDone(BodyType.Rocky, TerraformAttribute.Atmosphere, 1));
            Assert.Equal("Warm the frozen crust", Strings.TerraformStepName(BodyType.Frozen, TerraformAttribute.Temperature));
            Assert.Equal("Kepra: terraforming stage 2 of 4 complete", Strings.F("job.terraform_stage", "Kepra", 2, 4));
            Assert.Equal("Kepra is fully terraformed. A new building site is open.", Strings.F("job.terraform_complete", "Kepra"));
        }

        [Fact]
        public void PricesAreAMidToLateGameOptionAndEveryStageFitsTheStation()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long[] credits = { 500_000, 1_150_000, 2_645_000, 6_083_500 };
            long total = 0, hours = 0;
            for (int s = 1; s <= TerraformCatalog.StageCount; s++)
            {
                Assert.Equal(credits[s - 1], g.TerraformStageCredits(s));
                total += g.TerraformStageCredits(s);
                hours += g.TerraformStageMs(s);
                Assert.InRange(g.TerraformStageMs(s), 4 * Hour, 17 * Hour);
                Assert.InRange(g.TerraformStageData(s), 4_000, 32_000);
                // Alloy comes from the station: every stage fits the level 1 station with Deep Storage.
                Assert.True(g.TerraformStageAlloy(s) * Units.Alloy <= 2 * g.StationCap(Res.Alloy, 1));
            }
            // 10.4M a world: hours of a built-up economy (1-1.7M an hour), well under a megaproject (63M).
            Assert.InRange(total, 8_000_000, 14_000_000);
            Assert.InRange(hours, 30 * Hour, 40 * Hour);

            // v0.31.0 (on purpose): from station level 10, where sales double, every stage costs x3
            // credits (SinkPricePermille): 1.5M, 3.45M, 7.9M and 18.3M; data and alloy unchanged.
            g.State.StationLevel = 10;
            for (int s = 1; s <= TerraformCatalog.StageCount; s++) Assert.Equal(3 * credits[s - 1], g.TerraformStageCredits(s));
        }

        // ------------------------------------------------------------------ the command

        [Fact]
        public void PlanetaryEngineeringIsTheLastIndustryProjectAndOpensTerraforming()
        {
            var c = GameConfig.CreateDefault();
            var def = c.FindResearch(GameConfig.ResearchTerraforming);
            Assert.Equal(EffectKind.Terraforming, def.Effect);
            Assert.Equal(ResearchBranch.Industry, def.Branch);
            var industry = c.ResearchInBranch(ResearchBranch.Industry);
            Assert.Same(def, industry[industry.Count - 1]);

            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            g.FindResearch(GameConfig.ResearchTerraforming).Status = ResearchStatus.NotStarted;
            Assert.False(g.HasTerraforming());
            string before = Dump(g.State);
            Assert.Equal(Err.PrerequisiteMissing, g.StartTerraform(colony.Id, now));
            Assert.Equal(before, Dump(g.State));
            g.FindResearch(GameConfig.ResearchTerraforming).Status = ResearchStatus.Done;
            Assert.True(g.HasTerraforming());
            Assert.Equal(Err.Ok, g.StartTerraform(colony.Id, now));
        }

        [Fact]
        public void AStageChargesExactlyAndCountsAsInvestment()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            long credits = g.State.Credits, alloy = g.State.Station.Alloy, data = g.State.ResearchData, invested = g.State.Stats.CreditsInvested;
            Assert.Equal(Err.Ok, g.StartTerraform(colony.Id, now));
            Assert.Equal(credits - g.TerraformStageCredits(1) * Units.Credits, g.State.Credits);
            Assert.Equal(alloy - g.TerraformStageAlloy(1) * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(data - g.TerraformStageData(1) * Units.Data, g.State.ResearchData);
            // Colony Development weeks count it (Events.cs).
            Assert.Equal(invested + g.TerraformStageCredits(1) * Units.Credits, g.State.Stats.CreditsInvested);
            var ts = g.FindTerraform(colony.BodyId);
            Assert.Equal(now, ts.StartMs);
            Assert.Equal(now + g.TerraformStageMs(1), ts.EndMs);
            Assert.Equal(0, ts.Stages);
            Assert.Same(ts, g.ActiveTerraform());
        }

        [Fact]
        public void ShortOfAnythingOrNotAllowedChangesNothing()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            var gas = AddColony(g, 3, BodyType.GasGiant, 0, 3);
            var outpost = AddColony(g, 2, BodyType.Desert, 4, 1);
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));   // milestones catch up with the new colonies

            string before = Dump(g.State);
            Assert.Equal(Err.UnknownTarget, g.StartTerraform(987654, now));
            Assert.Equal(Err.NotAllowed, g.StartTerraform(gas.Id, now));
            // An outpost has not opened every site of its world yet.
            Assert.Equal(Err.PrerequisiteMissing, g.StartTerraform(outpost.Id, now));
            Assert.Equal(2, g.TerraformTierNeeded(g.FindBody(outpost.BodyId)));
            long credits = g.State.Credits;
            g.State.Credits = (g.TerraformStageCredits(1) - 1) * Units.Credits;
            Assert.Equal(Err.InsufficientCredits, g.StartTerraform(colony.Id, now));
            g.State.Credits = credits;
            long alloy = g.State.Station.Alloy;
            g.State.Station.Alloy = (g.TerraformStageAlloy(1) - 1) * Units.Alloy;
            Assert.Equal(Err.InsufficientAlloy, g.StartTerraform(colony.Id, now));
            g.State.Station.Alloy = alloy;
            long data = g.State.ResearchData;
            g.State.ResearchData = (g.TerraformStageData(1) - 1) * Units.Data;
            Assert.Equal(Err.InsufficientData, g.StartTerraform(colony.Id, now));
            g.State.ResearchData = data;
            Assert.Equal(before, Dump(g.State));
            Assert.Empty(g.State.Terraforms);

            // An ocean world (five sites) needs the colony tier, a rocky one the settlement tier.
            var ocean = AddColony(g, 4, BodyType.Ocean, 5, 2);
            Assert.Equal(3, g.TerraformTierNeeded(g.FindBody(ocean.BodyId)));
            Assert.Equal(Err.PrerequisiteMissing, g.StartTerraform(ocean.Id, now));
            ocean.Tier = 3;
            Assert.Equal(Err.Ok, g.StartTerraform(ocean.Id, now));
        }

        [Fact]
        public void OneWorldIsTerraformedAtATime()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            var other = AddColony(g, 2, BodyType.Desert, 4, 2);
            Assert.Equal(Err.Ok, g.StartTerraform(colony.Id, now));
            Err why;
            Assert.False(g.CanTerraform(other.Id, out why));
            Assert.Equal(Err.Busy, why);
            Assert.Equal(Err.Busy, g.StartTerraform(other.Id, now));
            Assert.Equal(Err.Busy, g.StartTerraform(colony.Id, now));

            // Free again on the tick the stage finishes.
            now = g.FindTerraform(colony.BodyId).EndMs;
            g.Settle(now, true);
            Assert.Null(g.ActiveTerraform());
            Assert.Equal(Err.Ok, g.StartTerraform(other.Id, now));
            // Sorted by world, whatever the order they were started in.
            Assert.True(g.State.Terraforms[0].BodyId < g.State.Terraforms[1].BodyId);
        }

        // ------------------------------------------------------------------ stages and their effects

        [Fact]
        public void EachStageRaisesThatWorldsProductionAndTheLastOpensASite()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            var other = AddColony(g, 2, BodyType.Desert, 4, 2);
            other.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 10 });
            other.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 1 });
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));
            var cp = g.Plan.FindColony(colony.Id);
            Assert.Equal(1000, cp.PowerPermille);
            long extract = cp.ExtractRate, refine = cp.RefineOreRate, lab = cp.LabRate;
            long otherExtract = g.Plan.FindColony(other.Id).ExtractRate;
            Assert.Equal(4, g.UnlockedSlots(colony));
            Assert.Equal(4, g.ColonySites(colony));

            for (int stage = 1; stage <= TerraformCatalog.StageCount; stage++)
            {
                var report = Stage(g, colony, ref now);
                Assert.Equal(stage, g.TerraformStagesDone(colony.BodyId));
                Assert.Equal(stage * 100, g.TerraformBonusPermille(colony.BodyId));
                // No research: each stage adds 10% of the base to extraction, refining and laboratories.
                cp = g.Plan.FindColony(colony.Id);
                Assert.Equal(extract * (1000 + 100 * stage) / 1000, cp.ExtractRate);
                Assert.Equal(refine * (1000 + 100 * stage) / 1000, cp.RefineOreRate);
                Assert.Equal(lab * (1000 + 100 * stage) / 1000, cp.LabRate);
                Assert.Equal(otherExtract, g.Plan.FindColony(other.Id).ExtractRate);   // only this world
                string line = stage < TerraformCatalog.StageCount
                    ? Strings.F("job.terraform_stage", g.BodyName(colony.BodyId), stage, TerraformCatalog.StageCount)
                    : Strings.F("job.terraform_complete", g.BodyName(colony.BodyId));
                Assert.Contains(line, report.Completed);
                Assert.Equal(stage < TerraformCatalog.StageCount ? 4 : 5, g.UnlockedSlots(colony));
            }

            Assert.True(g.TerraformComplete(colony.BodyId));
            Assert.Equal(Err.MaxLevel, g.StartTerraform(colony.Id, now));
            Assert.Equal(1, g.WorldsTerraformed());
            Assert.Equal(4, g.State.Stats.TerraformStages);
            Assert.Equal(1, g.State.Stats.WorldsTerraformed);
            // The new site is the fifth (index 4), after the world's own four, and takes a facility.
            Assert.Equal(5, g.ColonySites(colony));
            Assert.True(g.TerraformSiteOpen(colony));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 4, FacilityType.Generator, now));
            Assert.Equal(Err.NotAllowed, g.Build(colony.Id, 5, FacilityType.Generator, now));
            // The second world costs more.
            Assert.Equal(g.Config.TerraformBaseCredits * 2, g.TerraformStageCredits(1));
            // And the milestones followed.
            g.Settle(now + 1000, true);
            Assert.True(g.IsMilestoneUnlocked(39));
        }

        [Fact]
        public void AnOceanWorldGetsASixthSite()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            var ocean = AddColony(g, 2, BodyType.Ocean, 5, 3);
            Assert.Equal(5, g.UnlockedSlots(ocean));
            for (int stage = 1; stage <= TerraformCatalog.StageCount; stage++) Stage(g, ocean, ref now);
            Assert.Equal(6, g.UnlockedSlots(ocean));
            Assert.Equal(6, g.ColonySites(ocean));
            Assert.Equal(Err.Ok, g.Build(ocean.Id, 5, FacilityType.Generator, now));
        }

        [Fact]
        public void TheEnvironmentBonusStaysUnderTheResearchCeiling()
        {
            var config = GameConfig.CreateDefault();
            config.TerraformStageBonusPermille = 900;
            // Research worth more than the ceiling in each production group.
            config.Research.Add(new ResearchDef { Id = 901, Name = "x", Seconds = 1, Prereqs = new int[0], Effect = EffectKind.ExtractPermille, Value = 2500 });
            var g = Game.NewGame(config, 12345, T0);
            long now = T0;
            foreach (var r in g.State.Research) r.Status = ResearchStatus.Done;
            g.State.Credits = 2_000_000_000L * Units.Credits;
            g.State.ResearchData = 5_000_000L * Units.Data;
            g.State.Station.Alloy = 20_000L * Units.Alloy;
            var colony = AddColony(g, 1, BodyType.Rocky, 4, 2);
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 10 });
            colony.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 1 });
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));
            Assert.Equal(g.Config.BonusCeilingPermille, g.Bonus(EffectKind.ExtractPermille));
            long extract = g.Plan.FindColony(colony.Id).ExtractRate;
            for (int stage = 1; stage <= TerraformCatalog.StageCount; stage++) Stage(g, colony, ref now);
            Assert.Equal(3600, g.TerraformBonusPermille(colony.BodyId));
            Assert.Equal(extract, g.Plan.FindColony(colony.Id).ExtractRate);
        }

        // ------------------------------------------------------------------ time and saves

        [Fact]
        public void SettlingAcrossStagesInOnePieceOrManyGivesTheSameState()
        {
            Colony a, b;
            long now0, now1;
            var one = Ready(out a, out now0);
            var many = Ready(out b, out now1);
            Assert.Equal(Err.Ok, one.StartTerraform(a.Id, now0));
            Assert.Equal(Err.Ok, many.StartTerraform(b.Id, now1));
            Assert.Equal(Dump(one.State), Dump(many.State));

            long end = now0 + 30 * Hour;
            one.Settle(end, false);
            for (long t = now1; t < end; t += 7 * 60_000 + 13_000) many.Settle(t, false);
            many.Settle(end, false);
            Assert.Equal(1, one.TerraformStagesDone(a.BodyId));
            Assert.Equal(Dump(one.State), Dump(many.State));
        }

        [Fact]
        public void AnOlderSaveLoadsWithEveryWorldUntouched()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            var state = JsonSerializer.Deserialize<GameState>(Dump(g.State), Json);
            state.Terraforms = null;   // as a save from before v0.21.0 reads
            var loaded = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(loaded);
            Assert.NotNull(loaded.State.Terraforms);
            Assert.Empty(loaded.State.Terraforms);
            Assert.Equal(0, loaded.TerraformBonusPermille(colony.BodyId));
            Assert.Equal(4, loaded.UnlockedSlots(loaded.FindColony(colony.Id)));
            // Rules version 12 brought terraforming; later versions (13: the build queue) keep it.
            Assert.True(loaded.Config.RulesVersion >= 12);
            Assert.Equal(loaded.Config.RulesVersion, loaded.State.RulesVersion);
        }

        [Fact]
        public void TerraformingSurvivesASaveRoundTripAndCountsOnLoad()
        {
            Colony colony;
            long now;
            var g = Ready(out colony, out now);
            for (int stage = 1; stage <= TerraformCatalog.StageCount; stage++) Stage(g, colony, ref now);
            var other = AddColony(g, 2, BodyType.Volcanic, 4, 2);
            Assert.Equal(Err.Ok, g.StartTerraform(other.Id, now));

            var state = JsonSerializer.Deserialize<GameState>(Dump(g.State), Json);
            // A save edited by hand (or from a build that kept no counters) still counts what it shows.
            state.Stats.TerraformStages = 0;
            state.Stats.WorldsTerraformed = 0;
            state.Terraforms.Reverse();
            var loaded = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.True(loaded.TerraformComplete(colony.BodyId));
            Assert.Equal(4, loaded.State.Stats.TerraformStages);
            Assert.Equal(1, loaded.State.Stats.WorldsTerraformed);
            Assert.True(loaded.State.Terraforms[0].BodyId < loaded.State.Terraforms[1].BodyId);
            Assert.Equal(other.BodyId, loaded.ActiveTerraform().BodyId);
            Assert.Equal(5, loaded.UnlockedSlots(loaded.FindColony(colony.Id)));
            Assert.Equal(g.Plan.FindColony(colony.Id).ExtractRate, loaded.Plan.FindColony(colony.Id).ExtractRate);
        }
    }
}
