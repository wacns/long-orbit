using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The research tree (v0.5.0): three branches, a valid prerequisite graph, and every effect
    /// measurably changing the rules. Each probe researches through the public commands.
    /// </summary>
    public class ResearchTreeTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        // Every effect family with a probe test below. A new EffectKind used by a project must be
        // added here together with a test that shows it changes the rules.
        private static readonly EffectKind[] Probed =
        {
            EffectKind.ExtractPermille, EffectKind.HaulPermille, EffectKind.PowerPermille, EffectKind.RefinePermille,
            EffectKind.StoragePermille, EffectKind.JumpDrive, EffectKind.AccrualHours, EffectKind.LabPermille,
            EffectKind.SurveyTimePermille, EffectKind.RouteTimePermille, EffectKind.JumpTimePermille,
            EffectKind.JumpCostPermille, EffectKind.ScoutSlots, EffectKind.BuildTimePermille,
            EffectKind.FacilityCostPermille, EffectKind.MarketPermille, EffectKind.ColonySlots,
            EffectKind.SectorGates,   // probed in SectorTests
            EffectKind.OrbitalPlatforms,   // probed in OrbitalTests
            EffectKind.ResearchVessels,    // probed in AnomalyTests
            EffectKind.Terraforming,       // probed in TerraformingTests
        };

        // ------------------------------------------------------------------ helpers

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

        private static int IdOf(Game g, EffectKind effect, int value)
        {
            foreach (var def in g.Config.Research) if (def.Effect == effect && def.Value == value) return def.Id;
            throw new InvalidOperationException("no project with " + effect + " " + value);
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

        /// <summary>A command that changes nothing but rebuilds the economy plan.</summary>
        private static void Refresh(Game g, long now) { Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, g.State.AutoSellOre, now)); }

        private static Game NewGame(out long now)
        {
            now = T0;
            return Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
        }

        // ------------------------------------------------------------------ structure

        [Fact]
        public void TreeHasThreeBranchesAndAValidPrerequisiteGraph()
        {
            var config = GameConfig.CreateDefault();
            Assert.Null(config.ValidateResearch());
            Assert.InRange(config.Research.Count, 18, 24);

            var seen = new HashSet<int>();
            foreach (ResearchBranch branch in Enum.GetValues(typeof(ResearchBranch)))
            {
                var list = config.ResearchInBranch(branch);
                Assert.InRange(list.Count, 5, 8);
                var placed = new HashSet<int>();
                foreach (var def in list)
                {
                    Assert.Equal(branch, def.Branch);
                    foreach (int p in def.Prereqs)
                    {
                        var pre = config.FindResearch(p);
                        Assert.NotNull(pre);
                        if (pre.Branch == branch) Assert.True(placed.Contains(p), def.Name + " is listed before its prerequisite " + pre.Name);
                    }
                    placed.Add(def.Id);
                    Assert.True(seen.Add(def.Id), def.Name + " appears in two branches");
                }
            }
            Assert.Equal(config.Research.Count, seen.Count);
        }

        [Fact]
        public void ValidationRejectsCyclesAndMissingPrerequisites()
        {
            var cyclic = GameConfig.CreateDefault();
            cyclic.Research.Add(new ResearchDef { Id = 901, Name = "A", Seconds = 1, Prereqs = new[] { 902 } });
            cyclic.Research.Add(new ResearchDef { Id = 902, Name = "B", Seconds = 1, Prereqs = new[] { 903 } });
            cyclic.Research.Add(new ResearchDef { Id = 903, Name = "C", Seconds = 1, Prereqs = new[] { 901 } });
            Assert.Contains("cycle", cyclic.ValidateResearch());
            Assert.DoesNotContain(cyclic.ResearchInBranch(ResearchBranch.Propulsion), d => d.Id >= 901);

            var missing = GameConfig.CreateDefault();
            missing.Research.Add(new ResearchDef { Id = 901, Name = "A", Seconds = 1, Prereqs = new[] { 999 } });
            Assert.Contains("unknown", missing.ValidateResearch());

            var self = GameConfig.CreateDefault();
            self.Research.Add(new ResearchDef { Id = 901, Name = "A", Seconds = 1, Prereqs = new[] { 901 } });
            Assert.NotNull(self.ValidateResearch());

            var duplicate = GameConfig.CreateDefault();
            duplicate.Research.Add(new ResearchDef { Id = 1, Name = "Again", Seconds = 1, Prereqs = new int[0] });
            Assert.Contains("twice", duplicate.ValidateResearch());
        }

        [Fact]
        public void OriginalProjectsKeepTheirIdsAndMeaning()
        {
            // Saves store research by id. These must never be renumbered or change what they do.
            var c = GameConfig.CreateDefault();
            void Check(int id, string name, EffectKind effect, int value)
            {
                var d = c.FindResearch(id);
                Assert.NotNull(d);
                Assert.Equal(name, d.Name);
                Assert.Equal(effect, d.Effect);
                Assert.Equal(value, d.Value);
            }
            Check(1, "Efficient Drills", EffectKind.ExtractPermille, 250);
            Check(2, "Cargo Pods", EffectKind.HaulPermille, 500);
            Check(3, "Fusion Cells", EffectKind.PowerPermille, 300);
            Check(4, "Smelting Arrays", EffectKind.RefinePermille, 300);
            Check(5, "Deep Storage", EffectKind.StoragePermille, 1000);
            Check(6, "Jump Drive", EffectKind.JumpDrive, 0);
            Check(7, "Autonomous Operations", EffectKind.AccrualHours, 24);
            Check(8, "Data Lattice", EffectKind.LabPermille, 400);
            Assert.Equal(6, GameConfig.ResearchJumpDrive);
        }

        [Fact]
        public void CostsAndTimesRiseAlongTheTreeAndStayAffordable()
        {
            var c = GameConfig.CreateDefault();
            int deepest = 0;
            foreach (var def in c.Research)
            {
                Assert.True(def.CostData > 0, def.Name);
                // The Sector Gate (v0.7.0) is the deepest project at 90 minutes.
                Assert.InRange(def.Seconds, 30, 5400);
                // Alloy is paid from the station, whose base storage must be able to hold it.
                Assert.True(def.CostAlloy <= c.StationAlloyCap, def.Name + " costs more alloy than the station can store");
                foreach (int p in def.Prereqs)
                {
                    var pre = c.FindResearch(p);
                    Assert.True(def.CostData >= pre.CostData, def.Name + " is cheaper than its prerequisite " + pre.Name);
                    Assert.True(def.Seconds >= pre.Seconds, def.Name + " is quicker than its prerequisite " + pre.Name);
                }
                deepest = Math.Max(deepest, def.Seconds);
            }
            Assert.True(deepest >= 3000, "the deepest projects should take close to an hour");
        }

        [Fact]
        public void EveryEffectUsedByAProjectHasAProbe()
        {
            var probed = new HashSet<EffectKind>(Probed);
            foreach (var def in GameConfig.CreateDefault().Research)
                Assert.True(probed.Contains(def.Effect), def.Name + " uses " + def.Effect + ", which no test probes");
        }

        // ------------------------------------------------------------------ propulsion

        [Fact]
        public void SurveyOpticsShortensSurveys()
        {
            long now;
            var g = NewGame(out now);
            int home = g.State.Systems[0].Bodies[0].Id;
            // The very first survey of a home world is quick (v0.29.0); after it, 20 s.
            Assert.Equal(g.Config.FirstSurveySeconds, g.SurveySeconds(home));
            int other = g.State.Systems[0].Bodies[1].Id;
            Assert.Equal(Err.Ok, g.StartSurvey(other, now));
            now += g.Config.FirstSurveySeconds * 1000L;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(other).Id, now));
            Assert.Equal(20, g.SurveySeconds(home));
            Assert.Equal(60, g.SurveySeconds(WorldGenerator.BodyId(1, 1)));

            Research(g, OnlyIdOf(g, EffectKind.SurveyTimePermille), ref now);
            Assert.Equal(12, g.SurveySeconds(home));
            Assert.Equal(36, g.SurveySeconds(WorldGenerator.BodyId(1, 1)));

            Assert.Equal(Err.Ok, g.StartSurvey(home, now));
            var m = g.FindMissionForBody(home);
            Assert.Equal(12_000, m.EndMs - m.StartMs);
        }

        [Fact]
        public void IonThrustersShortenRoundTripsAndRaiseRouteRates()
        {
            long now;
            var g = NewGame(out now);
            var colony = AddColony(g, 1, FacilityType.Generator, FacilityType.Extractor);
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony.Id, 0, Res.Ore, now));
            Assert.Equal(75, g.TravelSeconds(colony.Id, 0));

            // Research the prerequisite (Cargo Pods, more capacity) first, so only the trip time changes below.
            int id = OnlyIdOf(g, EffectKind.RouteTimePermille);
            Research(g, 2, ref now);
            long rateBefore = g.Plan.FindRouteByShip(hauler.Id).Rate;
            Research(g, id, ref now);

            Assert.Equal(60, g.TravelSeconds(colony.Id, 0));
            var rp = g.Plan.FindRouteByShip(hauler.Id);
            Assert.Equal(60, rp.RoundTripSeconds);
            Assert.Equal(rateBefore * 75 / 60, rp.Rate);
            Assert.True(rp.Rate > rateBefore);
        }

        [Fact]
        public void LanePlottingShortensJumpsAndFoldedSpaceMakesThemCheaper()
        {
            long now;
            var g = NewGame(out now);
            Research(g, GameConfig.ResearchJumpDrive, ref now);
            int target = g.Galaxy.Neighbours(0)[0];
            int seconds = g.JumpSeconds(target);
            Assert.Equal(1200, g.JumpCostCredits());

            Research(g, OnlyIdOf(g, EffectKind.JumpTimePermille), ref now);
            Assert.Equal(seconds * 650 / 1000, g.JumpSeconds(target));
            Assert.Equal(1200, g.JumpCostCredits());

            Research(g, OnlyIdOf(g, EffectKind.JumpCostPermille), ref now);
            Assert.Equal(840, g.JumpCostCredits());

            g.State.Credits = 1000 * Units.Credits;
            g.State.Station.Alloy = g.JumpCostAlloy() * Units.Alloy;
            Assert.Equal(Err.Ok, g.StartJump(target, now));
            Assert.Equal(160 * Units.Credits, g.State.Credits);
            var m = g.FindMissionForSystem(target);
            Assert.Equal(seconds * 650 / 1000 * 1000L, m.EndMs - m.StartMs);
        }

        [Fact]
        public void ScoutWingAllowsAFourthScout()
        {
            long now;
            var g = NewGame(out now);
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(Err.LimitReached, g.BuyScout(now));
            Assert.Equal(3, g.MaxScouts());
            Assert.Equal(0, g.ScoutBuyCredits());

            Research(g, OnlyIdOf(g, EffectKind.ScoutSlots), ref now);
            Assert.Equal(4, g.MaxScouts());
            Assert.Equal(6000, g.ScoutBuyCredits());
            Assert.Equal(120, g.ScoutBuyAlloy());
            long credits = g.State.Credits, alloy = g.State.Station.Alloy;
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(4, g.CountScouts());
            Assert.Equal(credits - 6000 * Units.Credits, g.State.Credits);
            Assert.Equal(alloy - 120 * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(Err.LimitReached, g.BuyScout(now));
        }

        // ------------------------------------------------------------------ industry

        [Fact]
        public void ModularConstructionShortensBuildsAndStandardPartsMakesThemCheaper()
        {
            long now;
            var g = NewGame(out now);
            var gen = g.Config.Facilities[FacilityType.Generator];
            var ext = g.Config.Facilities[FacilityType.Extractor];
            Assert.Equal(5000, g.BuildMs(gen, 1));
            Assert.Equal(90, g.FacilityCostCredits(ext, 1));
            long upgradeMs = g.BuildMs(ext, 5), upgradeCredits = g.FacilityCostCredits(ext, 5);

            Research(g, OnlyIdOf(g, EffectKind.BuildTimePermille), ref now);
            Assert.Equal(3750, g.BuildMs(gen, 1));
            Assert.Equal(upgradeMs * 750 / 1000, g.BuildMs(ext, 5));
            Assert.Equal(90, g.FacilityCostCredits(ext, 1));

            Research(g, OnlyIdOf(g, EffectKind.FacilityCostPermille), ref now);
            Assert.Equal(72, g.FacilityCostCredits(ext, 1));
            Assert.Equal(upgradeCredits * 800 / 1000, g.FacilityCostCredits(ext, 5));

            // The commands charge and time exactly what the accessors say.
            var colony = AddColony(g, 1);
            g.State.Credits = 1000 * Units.Credits;
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Extractor, now));
            Assert.Equal(928 * Units.Credits, g.State.Credits);
            Assert.Equal(now + g.BuildMs(ext, 1), g.FindFacility(colony, 0).UpgradeEndMs);
            Assert.Equal(6000, g.FindFacility(colony, 0).UpgradeEndMs - now);
        }

        [Fact]
        public void DeepCoreDrillsAndArcFurnacesStackOnTheFirstTier()
        {
            long now;
            var g = NewGame(out now);
            var colony = AddColony(g, 1, FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery);
            Refresh(g, now);
            var cp = g.Plan.FindColony(colony.Id);
            Assert.Equal(1000, cp.PowerPermille);
            long extract = cp.ExtractRate, refine = cp.RefineOreRate;

            Research(g, 1, ref now);
            Research(g, 4, ref now);
            Assert.Equal(extract * 1250 / 1000, g.Plan.FindColony(colony.Id).ExtractRate);
            Assert.Equal(refine * 1300 / 1000, g.Plan.FindColony(colony.Id).RefineOreRate);

            Research(g, IdOf(g, EffectKind.ExtractPermille, 350), ref now);
            Research(g, IdOf(g, EffectKind.RefinePermille, 400), ref now);
            Assert.Equal(600, g.Bonus(EffectKind.ExtractPermille));
            Assert.Equal(700, g.Bonus(EffectKind.RefinePermille));
            Assert.Equal(extract * 1600 / 1000, g.Plan.FindColony(colony.Id).ExtractRate);
            Assert.Equal(refine * 1700 / 1000, g.Plan.FindColony(colony.Id).RefineOreRate);
        }

        // ------------------------------------------------------------------ development

        [Fact]
        public void TradeExchangeRaisesMarketPrices()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(2 * Units.Credits / Units.Ore, g.MarketPrice(Res.Ore));
            Assert.Equal(10 * Units.Credits / Units.Alloy, g.MarketPrice(Res.Alloy));

            Research(g, OnlyIdOf(g, EffectKind.MarketPermille), ref now);
            Assert.Equal(g.Config.OrePrice * 12 / 10, g.MarketPrice(Res.Ore));
            Assert.Equal(g.Config.AlloyPrice * 12 / 10, g.MarketPrice(Res.Alloy));

            // Selling at the station and auto-selling deliveries both use the new price.
            g.State.Station.Ore = 100 * Units.Ore;
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.Sell(Res.Ore, -1, now));
            Assert.Equal(credits + 240 * Units.Credits, g.State.Credits);

            var colony = AddColony(g, 1);
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony.Id, 0, Res.Alloy, now));
            Assert.Equal(12, g.Plan.FindRouteByShip(hauler.Id).Price);
        }

        [Fact]
        public void LongWatchExtendsOfflineAccrualTo36Hours()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(12 * 3600, g.AccrualCapTicks());
            Research(g, 7, ref now);
            Assert.Equal(24 * 3600, g.AccrualCapTicks());
            Research(g, IdOf(g, EffectKind.AccrualHours, 36), ref now);
            Assert.Equal(36 * 3600, g.AccrualCapTicks());
            Assert.Equal(36 * 3600, g.State.AccrualBudgetTicks);

            // Production really runs for 36 hours away, and stops there.
            var report = g.Settle(now + 40 * 3600_000L, false);
            Assert.Equal(36 * 3600, report.ProductionTicks);
            Assert.True(report.CapReached);
        }

        [Fact]
        public void ColonialCharterRaisesTheColonyLimit()
        {
            long now;
            var g = NewGame(out now);
            Assert.Equal(6, g.MaxColonies());
            for (int i = 0; i < 6; i++) g.State.Colonies.Add(new Colony { Id = 1000 + i, BodyId = WorldGenerator.BodyId(0, 1) });
            var body = g.State.Systems[0].Bodies[1];
            body.Surveyed = true;
            body.Colonizable = true;
            body.Slots = 3;
            g.State.Credits = 20_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.LimitReached, g.EstablishOutpost(body.Id, now));

            Research(g, OnlyIdOf(g, EffectKind.ColonySlots), ref now);
            Assert.Equal(7, g.MaxColonies());
            Assert.Equal(Err.Ok, g.EstablishOutpost(body.Id, now));
            Assert.Equal(7, g.State.Colonies.Count);
        }

        [Fact]
        public void OriginalEffectsStillApply()
        {
            long now;
            var g = NewGame(out now);
            var colony = AddColony(g, 1, FacilityType.Generator, FacilityType.Extractor, FacilityType.Laboratory);
            Refresh(g, now);
            var cp = g.Plan.FindColony(colony.Id);
            long power = cp.PowerSupply, lab = cp.LabRate, cap = g.Plan.StationOreCap;
            long haul = g.RouteRate(1, Res.Ore, colony.Id, 0);
            Assert.False(g.HasJumpDrive());

            Research(g, 2, ref now);
            Research(g, 3, ref now);
            Research(g, 5, ref now);
            Research(g, 8, ref now);
            Research(g, GameConfig.ResearchJumpDrive, ref now);
            cp = g.Plan.FindColony(colony.Id);
            Assert.Equal(haul * 3 / 2, g.RouteRate(1, Res.Ore, colony.Id, 0));
            Assert.Equal(power * 1300 / 1000, cp.PowerSupply);
            Assert.Equal(lab * 1400 / 1000, cp.LabRate);
            Assert.Equal(cap * 2, g.Plan.StationOreCap);
            Assert.True(g.HasJumpDrive());
        }

        // ------------------------------------------------------------------ floors and ceilings

        private static Game WithExtremeResearch(int reductionCeiling)
        {
            var config = GameConfig.CreateDefault();
            config.ReductionCeilingPermille = reductionCeiling;
            int id = 900;
            foreach (EffectKind kind in Enum.GetValues(typeof(EffectKind)))
            {
                if (kind == EffectKind.AccrualHours || kind == EffectKind.JumpDrive) continue;
                // Two huge projects per kind: the group total far exceeds every ceiling.
                for (int k = 0; k < 2; k++)
                    config.Research.Add(new ResearchDef { Id = id++, Name = kind + " " + k, Seconds = 1, Prereqs = new int[0], Effect = kind, Value = 5000 });
            }
            var g = Game.NewGame(config, 12345, T0);
            foreach (var r in g.State.Research) r.Status = ResearchStatus.Done;
            return g;
        }

        [Fact]
        public void BonusesStopAtTheCeilingAndReductionsAtTheirOwnCeiling()
        {
            var g = WithExtremeResearch(750);
            foreach (EffectKind kind in Enum.GetValues(typeof(EffectKind)))
                if (kind != EffectKind.AccrualHours && kind != EffectKind.JumpDrive) Assert.Equal(3000, g.Bonus(kind));

            // No reduction ever takes more than 75% off. (A far world: the first home survey is
            // already a quick 5 s since v0.29.0, which the floor of 1 s would hide.)
            Assert.Equal(15, g.SurveySeconds(WorldGenerator.BodyId(1, 1)));
            Assert.Equal(300, g.JumpCostCredits());
            var ext = g.Config.Facilities[FacilityType.Extractor];
            Assert.Equal(g.Config.CostCredits(ext, 1) / 4, g.FacilityCostCredits(ext, 1));
            Assert.Equal(g.Config.BuildMs(ext, 1) / 4, g.BuildMs(ext, 1));
            Assert.Equal(g.Config.OrePrice * 4, g.MarketPrice(Res.Ore));
            Assert.Equal(g.Config.MaxColonies + 3000, g.MaxColonies());
        }

        [Fact]
        public void DurationsNeverDropBelowOneSecondAndCostsNeverBelowOne()
        {
            // Even with the reduction ceiling removed entirely, nothing becomes instant or free.
            var g = WithExtremeResearch(1000);
            long now = T0;
            int home = g.State.Systems[0].Bodies[0].Id;
            Assert.Equal(WorldGenerator.BodyId(0, 1), home);   // the colony below sits on another world
            Assert.Equal(1, g.SurveySeconds(home));
            Assert.Equal(1, g.JumpCostCredits());
            int target = g.Galaxy.Neighbours(0)[0];
            Assert.Equal(1, g.JumpSeconds(target));
            Assert.Equal(-1, g.JumpSeconds(g.Galaxy.Stars.Count));
            var gen = g.Config.Facilities[FacilityType.Generator];
            Assert.Equal(1, g.FacilityCostCredits(gen, 1));
            Assert.Equal(1000, g.BuildMs(gen, 1));
            Assert.Equal(0, g.Reduce(0, EffectKind.FacilityCostPermille, 1));
            Assert.Equal(1, g.Reduce(1, EffectKind.FacilityCostPermille, 1));

            var colony = AddColony(g, 2, FacilityType.Generator, FacilityType.Extractor);
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony.Id, 0, Res.Ore, now));
            Assert.Equal(1, g.TravelSeconds(colony.Id, 0));
            Assert.Equal(1, g.Plan.FindRouteByShip(hauler.Id).RoundTripSeconds);

            Assert.Equal(Err.Ok, g.StartSurvey(home, now));
            var m = g.FindMissionForBody(home);
            Assert.Equal(1000, m.EndMs - m.StartMs);

            // The economy still settles exactly with the shortest round trip.
            g.Settle(now + 3600_000, true);
        }

        // ------------------------------------------------------------------ saves

        [Fact]
        public void OldSaveLoadsWithTheNewProjectsNotStarted()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            var original = JsonSerializer.Deserialize<GameState>(text, Json).Research;
            var g = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(g);
            // v0.31.0: a save with progress records the rules that apply once its Refit is completed (Game.Refit.cs).
            Assert.True(g.RefitDue);
            g.CompleteRefit();
            Assert.Equal(g.Config.RulesVersion, g.State.RulesVersion);

            Assert.Equal(g.Config.Research.Count, g.State.Research.Count);
            foreach (var def in g.Config.Research)
            {
                var rs = g.FindResearch(def.Id);
                Assert.NotNull(rs);
                var old = original.Find(r => r.Id == def.Id);
                if (old == null) Assert.Equal(ResearchStatus.NotStarted, rs.Status);
                else Assert.Equal(old.Status, rs.Status);
            }
            Assert.True(g.State.Research.Count > original.Count);
            Assert.Equal(6, g.MaxColonies());
            Assert.Equal(3, g.MaxScouts());

            // A new project can be researched from the old save, and survives a save round trip.
            long now = g.State.LastSettledMs + 1000;
            Research(g, OnlyIdOf(g, EffectKind.SurveyTimePermille), ref now);
            var copy = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(g.State, Json), Json));
            Assert.True(copy.IsResearched(OnlyIdOf(copy, EffectKind.SurveyTimePermille)));
            Assert.Equal(g.Config.Research.Count, copy.State.Research.Count);
        }

        [Fact]
        public void ResearchStillRunsOneProjectAtATime()
        {
            long now;
            var g = NewGame(out now);
            g.State.ResearchData = 1000 * Units.Data;
            Assert.Equal(Err.Ok, g.StartResearch(1, now));
            Assert.Equal(Err.Busy, g.StartResearch(2, now));
            Assert.Equal(Err.PrerequisiteMissing, g.StartResearch(OnlyIdOf(g, EffectKind.SurveyTimePermille), now));
        }
    }
}
