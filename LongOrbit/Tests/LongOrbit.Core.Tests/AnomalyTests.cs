using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Anomalies and research vessels (v0.19.0): placed from the seed, revealed by scout surveys,
    /// analysed by research vessels for research data through the settlement job loop, and resolved
    /// by choosing one of the results shown, each with its numbers known in advance.
    /// </summary>
    public class AnomalyTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Clone(Game g) { return Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json)); }

        // ------------------------------------------------------------------ helpers

        /// <summary>A seed and a home-sector system whose first anomaly is of this kind (and not by a gas giant, for the world bonuses).</summary>
        private static void FindKind(AnomalyKind kind, out long seed, out int system)
        {
            for (seed = 1; seed < 400; seed++)
                for (system = 1; system < GalaxyGenerator.SectorSize; system++)
                {
                    var gen = WorldGenerator.Generate(seed, system, WorldGenerator.CurrentVersion);
                    var list = AnomalyGenerator.Generate(seed, system, AnomalyGenerator.CurrentVersion, gen, 2);
                    if (list.Count == 0 || list[0].Kind != kind) continue;
                    if (gen.Traits[WorldGenerator.SlotOf(list[0].BodyId) - 1].Type == BodyType.GasGiant) continue;
                    return;
                }
            throw new InvalidOperationException("no " + kind + " found");
        }

        /// <summary>A new game with plenty of everything, the Jump Drive and Anomaly Science done.</summary>
        private static Game Rich(long seed, out long now)
        {
            now = T0;
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            g.State.Credits = 10_000_000L * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            g.State.ResearchData = 1_000_000L * Units.Data;
            g.FindResearch(GameConfig.ResearchJumpDrive).Status = ResearchStatus.Done;
            g.FindResearch(GameConfig.ResearchAnomalyScience).Status = ResearchStatus.Done;
            return g;
        }

        /// <summary>Opens a system through a real jump (adding the lane's neighbour chain if needed is not required: the system is opened directly).</summary>
        private static void Open(Game g, int system)
        {
            if (g.IsSystemUnlocked(system)) return;
            var state = new SystemState { Index = system, GenVersion = 1 };
            foreach (var b in g.GetSystem(system).Layout.Bodies) state.Bodies.Add(new BodyState { Id = b.Id });
            g.State.Systems.Add(state);
        }

        [Fact]
        public void SavedCoordinatesAreUsableOnlyWhileAJumpIsLeft()
        {
            long now;
            var g = Rich(2026, out now);
            Assert.True(g.CoordinatesUsable(0));
            for (int s = 0; s < GalaxyGenerator.SectorSize; s++) Open(g, s);
            Assert.True(g.CoordinatesUsable(0));          // the gate to sector 2 is still closed
            Open(g, GalaxyGenerator.EntryStarOf(1));
            Assert.False(g.CoordinatesUsable(0));
            Assert.True(g.CoordinatesUsable(1));
        }

        private static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L;
            g.Settle(now, true);
            var m = g.FindMissionForBody(bodyId);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            return now;
        }

        /// <summary>A game with a revealed anomaly of the kind, a research vessel, and the analysis done: results ready.</summary>
        private static Game Analysed(AnomalyKind kind, out long now, out AnomalySpec a)
        {
            long seed;
            int system;
            FindKind(kind, out seed, out system);
            var g = Rich(seed, out now);
            Open(g, system);
            a = g.AnomaliesOf(system)[0];
            now = Survey(g, a.BodyId, now);
            Assert.True(g.IsAnomalyRevealed(a));
            Assert.Equal(Err.Ok, g.BuyResearchVessel(now));
            Assert.Equal(Err.Ok, g.StartAnalysis(a.Id, now));
            now = g.FindAnomalyState(a.Id).EndMs;
            g.Settle(now, true);
            Assert.Equal(AnomalyStatus.Ready, g.AnomalyStatusOf(a.Id));
            return g;
        }

        private static int ChoiceOf(Game g, AnomalySpec a, AnomalyOutcome outcome)
        {
            var outcomes = g.AnomalyOutcomes(a);
            for (int i = 0; i < outcomes.Length; i++) if (outcomes[i] == outcome) return i + 1;
            throw new InvalidOperationException(a.Kind + " offers no " + outcome);
        }

        /// <summary>A colony on the anomaly's world with the given facilities at level 3, and the plan rebuilt.</summary>
        private static Colony AddColony(Game g, AnomalySpec a, long now, params FacilityType[] facilities)
        {
            var c = new Colony { Id = g.State.NextId++, BodyId = a.BodyId, Tier = 3 };
            for (int i = 0; i < facilities.Length; i++) c.Facilities.Add(new Facility { Slot = i, Type = facilities[i], Level = 3 });
            g.State.Colonies.Add(c);
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, g.State.AutoSellOre, now));   // rebuilds the plan
            return c;
        }

        // ------------------------------------------------------------------ the catalogue

        [Fact]
        public void SixKindsEachOfferingTwoOrThreeResultsWithTextForEverything()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(6, c.Anomalies.Count);
            var kinds = new HashSet<AnomalyKind>();
            foreach (var d in c.Anomalies)
            {
                Assert.True(d.Kind != AnomalyKind.None && kinds.Add(d.Kind));
                Assert.InRange(d.Outcomes.Length, 2, 3);
                Assert.Equal(d.Outcomes.Length, d.OutcomeNames.Length);
                Assert.Equal(d.Outcomes.Length, d.Factors.Length);
                Assert.Equal(d.Name, Strings.AnomalyKindName(d.Kind));
                Assert.Equal(d.Blurb, Strings.AnomalyKindBlurb(d.Kind));
                var seen = new HashSet<AnomalyOutcome>();
                for (int i = 0; i < d.Outcomes.Length; i++)
                {
                    Assert.True(d.Outcomes[i] != AnomalyOutcome.None && seen.Add(d.Outcomes[i]), d.Name + " repeats a result");
                    Assert.Equal(d.OutcomeNames[i], Strings.AnomalyResultName(d.Kind, i + 1));
                    Assert.False(StringTable.IsMissing(Strings.AnomalyEffect(d.Outcomes[i], 250, "Kepra", 2)));
                }
            }
            foreach (AnomalyStatus s in Enum.GetValues(typeof(AnomalyStatus))) Assert.False(StringTable.IsMissing(Strings.AnomalyStatusName(s)));
            Assert.Equal("Derelict hulk near Kepra", Strings.F("anomaly.title", Strings.AnomalyKindName(AnomalyKind.DerelictHulk), "Kepra"));
            Assert.Equal("+20% ore extraction on Kepra, for good", Strings.AnomalyEffect(AnomalyOutcome.OreBonus, 200, "Kepra", 1));
            Assert.Equal("Your next jump in or out of Sector 3 costs 25% fewer credits", Strings.AnomalyEffect(AnomalyOutcome.Coordinates, 250, "", 3));
            Assert.Equal("+12.5K credits", Strings.AnomalyEffect(AnomalyOutcome.Credits, 12_500, "", 1));
        }

        // ------------------------------------------------------------------ generation

        [Fact]
        public void GenerationIsDeterministicAndBounded()
        {
            int total = 0, empty = 0;
            var kinds = new HashSet<AnomalyKind>();
            foreach (long seed in new long[] { 1, 12345, 2026, 99 })
                for (int system = 0; system < 6 * GalaxyGenerator.SectorSize; system++)
                {
                    var gen = WorldGenerator.Generate(seed, system, WorldGenerator.CurrentVersion);
                    var a = AnomalyGenerator.Generate(seed, system, 1, gen, 2);
                    var b = AnomalyGenerator.Generate(seed, system, 1, gen, 2);
                    Assert.Equal(a.Count, b.Count);
                    int sector = system / GalaxyGenerator.SectorSize;
                    if (system == 0) Assert.Empty(a);
                    else if (sector == 0) Assert.InRange(a.Count, 1, 2);
                    else Assert.InRange(a.Count, 0, 2);
                    if (system > 0 && a.Count == 0) empty++;
                    var bodies = new HashSet<int>();
                    for (int i = 0; i < a.Count; i++)
                    {
                        Assert.Equal(b[i].Id, a[i].Id);
                        Assert.Equal(b[i].Kind, a[i].Kind);
                        Assert.Equal(b[i].BodyId, a[i].BodyId);
                        Assert.Equal(b[i].Roll, a[i].Roll);
                        Assert.Equal(system, AnomalyGenerator.SystemOf(a[i].Id));
                        Assert.Equal(system * AnomalyGenerator.IdStride + 1 + i, a[i].Id);
                        Assert.Equal(sector, a[i].Sector);
                        Assert.Equal(system, WorldGenerator.SystemOf(a[i].BodyId));
                        Assert.True(bodies.Add(a[i].BodyId), "two anomalies by one world");
                        Assert.InRange(a[i].Roll, 900, 1100);
                        Assert.InRange(a[i].AngleMilli, 0, 999);
                        if (a[i].Kind == AnomalyKind.CrystalField)
                            Assert.NotEqual(BodyType.GasGiant, gen.Traits[WorldGenerator.SlotOf(a[i].BodyId) - 1].Type);
                        kinds.Add(a[i].Kind);
                        total++;
                    }
                    // Turned off, there are none.
                    Assert.Empty(AnomalyGenerator.Generate(seed, system, 1, gen, 0));
                }
            Assert.Equal(6, kinds.Count);
            Assert.True(empty > 0, "some systems beyond the home sector should have none");
            Assert.InRange(total, 4 * 5 * GalaxyGenerator.SectorSize, 4 * 6 * GalaxyGenerator.SectorSize * 2);
        }

        [Fact]
        public void PricesTimesAndRewardsGrowWithTheSectorAndStop()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            AnomalySpec At(int sector) { return new AnomalySpec { Id = 1, System = sector * GalaxyGenerator.SectorSize + 1, Sector = sector, Kind = AnomalyKind.DerelictHulk, Roll = 1000 }; }
            Assert.Equal(800, g.AnomalyDataCost(At(0)));
            Assert.Equal(1280, g.AnomalyDataCost(At(1)));
            Assert.Equal(2 * 3600_000L, g.AnomalyMs(At(0)));
            Assert.Equal(7 * 3600_000L, g.AnomalyMs(At(5)));
            Assert.Equal(12 * 3600_000L, g.AnomalyMs(At(10)));
            Assert.Equal(12 * 3600_000L, g.AnomalyMs(At(40)));
            Assert.Equal(20_000, g.AnomalyOutcomeAmount(At(0), 1));   // credits
            Assert.Equal(40, g.AnomalyOutcomeAmount(At(0), 2));       // alloy
            Assert.Equal(1200, g.AnomalyOutcomeAmount(At(0), 3));     // data: 1.5x the cost
            // Growth stops at the twelfth sector out, like commissions.
            Assert.Equal(g.AnomalyDataCost(At(12)), g.AnomalyDataCost(At(30)));
            Assert.Equal(g.AnomalyOutcomeAmount(At(12), 1), g.AnomalyOutcomeAmount(At(30), 1));
            Assert.InRange(g.AnomalyDataCost(At(12)), 200_000, 250_000);
            // The furthest credits are about an hour of a built-up economy (1-1.5M an hour), never more than two.
            Assert.InRange(g.AnomalyOutcomeAmount(At(12), 1), 1_000_000, 2_000_000);
            // Data back is always less than twice the cost: a data result is never a data fountain.
            for (int s = 0; s < 15; s++) Assert.True(g.AnomalyOutcomeAmount(At(s), 3) < 2 * g.AnomalyDataCost(At(s)));
            Assert.Equal(0, g.AnomalyOutcomeAmount(At(0), 4));
            Assert.Equal(0, g.AnomalyOutcomeAmount(At(0), 0));
        }

        // ------------------------------------------------------------------ finding anomalies

        [Fact]
        public void TheHomeSystemHasNoneAndAScoutSurveyRevealsThem()
        {
            long now;
            var g = Rich(12345, out now);
            Assert.Empty(g.AnomaliesOf(0));
            Assert.Empty(g.RevealedAnomalies());
            // A real jump to a neighbour, then a survey of the world each anomaly is by.
            int target = g.Galaxy.Neighbours(0)[0];
            Assert.Equal(Err.Ok, g.StartJump(target, now));
            now = g.FindMissionForSystem(target).EndMs;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForSystem(target).Id, now));
            var placed = g.AnomaliesOf(target);
            Assert.InRange(placed.Count, 1, 2);
            Assert.Empty(g.RevealedAnomalies(target));
            Assert.Equal(0, g.State.Stats.AnomaliesFound);
            Assert.Equal(Err.UnknownTarget, g.StartAnalysis(placed[0].Id, now));   // not found yet

            now = Survey(g, placed[0].BodyId, now);
            Assert.True(g.IsAnomalyRevealed(placed[0]));
            Assert.Single(g.RevealedAnomalies(target));
            Assert.Equal(1, g.State.Stats.AnomaliesFound);
            Assert.Equal(1, g.CountAnomaliesFound());
            Assert.Equal(AnomalyStatus.Found, g.AnomalyStatusOf(placed[0].Id));
            // Found anomalies are not saved: they follow from the seed and the surveys.
            Assert.Empty(g.State.Anomalies);
        }

        // ------------------------------------------------------------------ research vessels

        [Fact]
        public void AnomalyScienceLetsResearchVesselsBeBought()
        {
            long now = T0;
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.False(g.HasResearchVessels());
            Assert.Equal(Err.PrerequisiteMissing, g.BuyResearchVessel(now));

            // Researched through the command: it needs the Jump Drive and Data Lattice.
            var def = g.Config.FindResearch(GameConfig.ResearchAnomalyScience);
            Assert.Equal(EffectKind.ResearchVessels, def.Effect);
            Assert.Equal(ResearchBranch.Development, def.Branch);
            foreach (int p in def.Prereqs) g.FindResearch(p).Status = ResearchStatus.Done;
            g.State.ResearchData = def.CostData * Units.Data;
            Assert.Equal(Err.Ok, g.StartResearch(def.Id, now));
            now += def.Seconds * 1000L;
            g.Settle(now, true);
            Assert.True(g.HasResearchVessels());

            Assert.Equal(3000, g.ResearchVesselBuyCredits());
            Assert.Equal(60, g.ResearchVesselBuyAlloy());
            long credits = g.State.Credits, alloy = g.State.Station.Alloy;
            Assert.Equal(Err.Ok, g.BuyResearchVessel(now));
            Assert.Equal(credits - 3000 * Units.Credits, g.State.Credits);
            Assert.Equal(alloy - 60 * Units.Alloy, g.State.Station.Alloy);
            Assert.Equal(1, g.CountResearchVessels());
            Assert.Equal(40_000, g.ResearchVesselBuyCredits());
            Assert.Equal(Err.Ok, g.BuyResearchVessel(now));
            Assert.Equal(2, g.CountResearchVessels());
            Assert.Equal(0, g.ResearchVesselBuyCredits());
            Assert.Equal(Err.LimitReached, g.BuyResearchVessel(now));
            // Vessels are not scouts or haulers.
            Assert.Equal(1, g.CountScouts());
            Assert.Equal(1, g.CountHaulers());
        }

        // ------------------------------------------------------------------ analyses

        [Fact]
        public void AnAnalysisCostsDataTakesHoursAndFinishesThroughTheSettlement()
        {
            long seed;
            int system;
            FindKind(AnomalyKind.DerelictHulk, out seed, out system);
            long now;
            var g = Rich(seed, out now);
            Open(g, system);
            var a = g.AnomaliesOf(system)[0];
            now = Survey(g, a.BodyId, now);

            Err why;
            Assert.False(g.CanAnalyse(a.Id, out why));
            Assert.Equal(Err.NotAllowed, why);   // no vessel yet
            Assert.Equal(Err.Ok, g.BuyResearchVessel(now));
            long data0 = g.State.ResearchData;
            g.State.ResearchData = (g.AnomalyDataCost(a) - 1) * Units.Data;
            string before = Dump(g.State);
            Assert.Equal(Err.InsufficientData, g.StartAnalysis(a.Id, now));
            Assert.Equal(Err.UnknownTarget, g.StartAnalysis(99999, now));
            Assert.Equal(before, Dump(g.State));
            g.State.ResearchData = data0;

            long data = g.State.ResearchData;
            Assert.Equal(Err.Ok, g.StartAnalysis(a.Id, now));
            Assert.Equal(data - 800 * Units.Data, g.State.ResearchData);   // the home sector's price
            var st = g.FindAnomalyState(a.Id);
            Assert.Equal(AnomalyStatus.Analysing, st.Status);
            Assert.Equal(now + 2 * 3600_000L, st.EndMs);
            Assert.Equal(a.Kind, st.Kind);
            Assert.Equal(a.BodyId, st.BodyId);
            Assert.Null(g.IdleResearchVessel());
            Assert.Same(st, g.VesselJob(st.ShipId));
            Assert.Equal(Err.Busy, g.StartAnalysis(a.Id, now));
            Assert.Equal(Err.Busy, g.ChooseAnomalyOutcome(a.Id, 1, now));

            var early = g.Settle(st.EndMs - 1000, true);
            Assert.Equal(AnomalyStatus.Analysing, st.Status);
            Assert.DoesNotContain(early.Completed, l => l.StartsWith("Analysis complete", StringComparison.Ordinal));
            var report = g.Settle(st.EndMs, false);
            Assert.Equal(AnomalyStatus.Ready, st.Status);
            Assert.Contains(Strings.F("job.anomaly_ready", g.AnomalyTitle(a)), report.Completed);
            Assert.Equal(1, g.State.Stats.AnomaliesAnalysed);
            Assert.Equal(1, g.CountAnomaliesReady());
            Assert.NotNull(g.IdleResearchVessel());   // the vessel is free again
            Assert.Equal(Err.AlreadyDone, g.StartAnalysis(a.Id, st.EndMs));
            Assert.True(g.IsMilestoneUnlocked(34));   // Field Scientist
        }

        [Fact]
        public void AResultIsChosenOnceAndAFailedChoiceChangesNothing()
        {
            long now;
            AnomalySpec a;
            var g = Analysed(AnomalyKind.DerelictHulk, out now, out a);
            string before = Dump(g.State);
            Assert.Equal(Err.InvalidArgument, g.ChooseAnomalyOutcome(a.Id, 0, now));
            Assert.Equal(Err.InvalidArgument, g.ChooseAnomalyOutcome(a.Id, 4, now));
            Assert.Equal(Err.UnknownTarget, g.ChooseAnomalyOutcome(99999, 1, now));
            Assert.Equal(before, Dump(g.State));

            int choice = ChoiceOf(g, a, AnomalyOutcome.Credits);
            long amount = g.AnomalyOutcomeAmount(a, choice);
            Assert.Equal(20_000L * a.Roll / 1000, amount);
            long credits = g.State.Credits, rewarded = g.State.Stats.CreditsRewarded, income = g.State.Stats.CreditsIncome;
            Assert.Equal(Err.Ok, g.ChooseAnomalyOutcome(a.Id, choice, now));
            Assert.Equal(credits + amount * Units.Credits, g.State.Credits);
            Assert.Equal(rewarded + amount * Units.Credits, g.State.Stats.CreditsRewarded);
            Assert.Equal(income, g.State.Stats.CreditsIncome);   // a reward, not a sale
            Assert.Equal(AnomalyStatus.Resolved, g.AnomalyStatusOf(a.Id));
            Assert.Equal(choice, g.AnomalyChoiceOf(a.Id));
            Assert.Equal(0, g.CountAnomaliesReady());

            string chosen = Dump(g.State);
            Assert.Equal(Err.AlreadyDone, g.ChooseAnomalyOutcome(a.Id, choice, now));
            Assert.Equal(Err.AlreadyDone, g.ChooseAnomalyOutcome(a.Id, 2, now));
            Assert.Equal(chosen, Dump(g.State));
        }

        [Fact]
        public void AlloyGoesToTheStationAndWhatDoesNotFitIsSold()
        {
            long now;
            AnomalySpec a;
            var g = Analysed(AnomalyKind.DerelictHulk, out now, out a);
            int choice = ChoiceOf(g, a, AnomalyOutcome.Alloy);
            long amount = g.AnomalyOutcomeAmount(a, choice);
            long cap = g.StationCap(Res.Alloy, g.StationLevel());
            g.State.Station.Alloy = cap - 10 * Units.Alloy;
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.ChooseAnomalyOutcome(a.Id, choice, now));
            Assert.Equal(cap, g.State.Station.Alloy);
            Assert.Equal(credits + (amount - 10) * Units.Alloy * g.MarketPrice(Res.Alloy), g.State.Credits);
        }

        [Fact]
        public void DataComesBackAtOneAndAHalfTimesTheCost()
        {
            long now;
            AnomalySpec a;
            var g = Analysed(AnomalyKind.AncientBeacon, out now, out a);
            int choice = ChoiceOf(g, a, AnomalyOutcome.Data);
            long data = g.State.ResearchData, produced = g.State.Stats.DataProduced;
            Assert.Equal(Err.Ok, g.ChooseAnomalyOutcome(a.Id, choice, now));
            Assert.Equal(data + g.AnomalyDataCost(a) * 3 / 2 * Units.Data, g.State.ResearchData);
            Assert.Equal(produced, g.State.Stats.DataProduced);   // not laboratory output
        }

        [Fact]
        public void WorldBonusesRaiseThatWorldOnlyAndForGood()
        {
            long now;
            AnomalySpec a;
            var g = Analysed(AnomalyKind.CrystalField, out now, out a);
            var colony = AddColony(g, a, now, FacilityType.Generator, FacilityType.Generator, FacilityType.Extractor);
            long extract = g.Plan.FindColony(colony.Id).ExtractRate;
            Assert.True(extract > 0);
            Assert.Equal(Err.Ok, g.ChooseAnomalyOutcome(a.Id, ChoiceOf(g, a, AnomalyOutcome.OreBonus), now));
            Assert.Equal(200, g.WorldBonusPermille(a.BodyId, AnomalyOutcome.OreBonus));
            Assert.Equal(0, g.WorldBonusPermille(a.BodyId + 1, AnomalyOutcome.OreBonus));
            Assert.Equal(0, g.Bonus(EffectKind.ExtractPermille));   // not an empire-wide research bonus
            long boosted = g.Plan.FindColony(colony.Id).ExtractRate;
            Assert.InRange(boosted, extract * 1200 / 1000 * 995 / 1000, extract * 1200 / 1000 * 1005 / 1000);
            // It survives a save and load.
            Assert.Equal(boosted, Clone(g).Plan.FindColony(colony.Id).ExtractRate);

            var storm = Analysed(AnomalyKind.IonStorm, out now, out a);
            colony = AddColony(storm, a, now, FacilityType.Generator, FacilityType.Extractor);
            long power = storm.Plan.FindColony(colony.Id).PowerSupply;
            Assert.Equal(Err.Ok, storm.ChooseAnomalyOutcome(a.Id, ChoiceOf(storm, a, AnomalyOutcome.PowerBonus), now));
            Assert.InRange(storm.Plan.FindColony(colony.Id).PowerSupply, power * 1250 / 1000 * 995 / 1000, power * 1250 / 1000 * 1005 / 1000);

            var lens = Analysed(AnomalyKind.GravitationalLens, out now, out a);
            colony = AddColony(lens, a, now, FacilityType.Generator, FacilityType.Generator, FacilityType.Laboratory);
            long lab = lens.Plan.FindColony(colony.Id).LabRate;
            Assert.True(lab > 0);
            Assert.Equal(Err.Ok, lens.ChooseAnomalyOutcome(a.Id, ChoiceOf(lens, a, AnomalyOutcome.LabBonus), now));
            Assert.InRange(lens.Plan.FindColony(colony.Id).LabRate, lab * 1250 / 1000 * 995 / 1000, lab * 1250 / 1000 * 1005 / 1000);
        }

        [Fact]
        public void SavedCoordinatesTakeAQuarterOffOneJumpInTheirSector()
        {
            long now;
            AnomalySpec a;
            var g = Analysed(AnomalyKind.AncientBeacon, out now, out a);
            // A home-sector system still to open, next to an open one.
            int target = -1;
            foreach (int n in g.Galaxy.Neighbours(0)) if (!g.IsSystemUnlocked(n)) { target = n; break; }
            Assert.True(target > 0 && target < GalaxyGenerator.SectorSize);
            long full = g.JumpCostCredits(target);
            Assert.Equal(Err.Ok, g.ChooseAnomalyOutcome(a.Id, ChoiceOf(g, a, AnomalyOutcome.Coordinates), now));
            Assert.Equal(1, g.CountCoordinates(0));
            Assert.Equal(full * 750 / 1000, g.JumpCostCredits(target));
            Assert.Equal(full, g.JumpCostCredits());   // the plain price is unchanged
            // Not for a jump into another sector.
            Assert.Null(g.CoordinatesFor(GalaxyGenerator.EntryStarOf(2)));
            // But for the gate out of the sector.
            Assert.NotNull(g.CoordinatesFor(GalaxyGenerator.EntryStarOf(1)));

            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.StartJump(target, now));
            Assert.Equal(credits - full * 750 / 1000 * Units.Credits, g.State.Credits);
            Assert.True(g.FindAnomalyState(a.Id).CoordinatesUsed);
            Assert.Equal(0, g.CountCoordinates(0));
            Assert.Null(g.CoordinatesFor(target));
        }

        // ------------------------------------------------------------------ time and saves

        [Fact]
        public void SettlingAcrossAnAnalysisInOnePieceOrManyGivesTheSameState()
        {
            long seed;
            int system;
            FindKind(AnomalyKind.CrystalField, out seed, out system);
            long now;
            var a = Rich(seed, out now);
            Open(a, system);
            var spec = a.AnomaliesOf(system)[0];
            now = Survey(a, spec.BodyId, now);
            var colony = AddColony(a, spec, now, FacilityType.Generator, FacilityType.Extractor);
            var hauler = a.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, a.AssignRoute(hauler.Id, colony.Id, 0, Res.Ore, now));
            Assert.Equal(Err.Ok, a.BuyResearchVessel(now));
            Assert.Equal(Err.Ok, a.StartAnalysis(spec.Id, now));
            var b = Clone(a);
            Assert.Equal(Dump(a.State), Dump(b.State));

            long end = now + 5 * 3600_000L + 777;
            var whole = a.Settle(end, false);
            var rng = new Rng(18);
            long t = now;
            int lines = 0;
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, 2400) * 1000L + rng.Range(0, 999));
                foreach (var l in b.Settle(t, false).Completed) if (l.StartsWith("Analysis complete", StringComparison.Ordinal)) lines++;
            }
            Assert.Equal(AnomalyStatus.Ready, a.AnomalyStatusOf(spec.Id));
            Assert.Equal(1, lines);
            Assert.Contains(whole.Completed, l => l.StartsWith("Analysis complete", StringComparison.Ordinal));
            Assert.Equal(Dump(a.State), Dump(b.State));
        }

        [Fact]
        public void ProgressSurvivesASaveAndOldSavesCountWhatTheyAlreadyFound()
        {
            long now;
            AnomalySpec a;
            var g = Analysed(AnomalyKind.DerelictHulk, out now, out a);
            var copy = Clone(g);
            Assert.Equal(Dump(g.State), Dump(copy.State));
            Assert.Equal(AnomalyStatus.Ready, copy.AnomalyStatusOf(a.Id));
            Assert.Equal(Err.Ok, copy.ChooseAnomalyOutcome(a.Id, 1, now));

            // A save from before v0.19.0: no anomaly list, no counters, but surveys that found some.
            g.State.Anomalies = null;
            g.State.Stats.AnomaliesFound = 0;
            g.State.Stats.AnomaliesAnalysed = 0;
            var old = Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
            Assert.NotNull(old.State.Anomalies);
            Assert.Empty(old.State.Anomalies);
            Assert.Equal(1, old.State.Stats.AnomaliesFound);
            Assert.True(old.IsAnomalyRevealed(a));
            Assert.Equal(AnomalyStatus.Found, old.AnomalyStatusOf(a.Id));
            // Loading changed nothing that was generated before.
            foreach (var sys in g.State.Systems)
                foreach (var body in sys.Bodies)
                {
                    var after = old.FindBody(body.Id);
                    Assert.Equal(body.Surveyed, after.Surveyed);
                    Assert.Equal(body.OreRichness, after.OreRichness);
                }
        }

        [Fact]
        public void TheReleasedSaveLoadsWithItsAnomaliesFound()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            Assert.DoesNotContain("Anomalies", text);
            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, Json));
            Assert.NotNull(g);
            Assert.Empty(g.State.Anomalies);
            Assert.Equal(g.CountAnomaliesFound(), g.State.Stats.AnomaliesFound);
            Assert.Equal(0, g.CountResearchVessels());
            Assert.False(g.HasResearchVessels());
            // v0.31.0: a save with progress keeps its old rules version until its Refit is completed
            // (Game.Refit.cs); then it records the rules that apply.
            Assert.True(g.RefitDue);
            Assert.True(g.State.RulesVersion < GameConfig.LadderRulesVersion);
            // Loading twice gives the same state.
            Assert.Equal(Dump(g.State), Dump(Clone(g).State));
        }

        // ------------------------------------------------------------------ the scripted run

        /// <summary>
        /// The SmokeRunner's anomaly section, in the rules alone (seed 12345, as the in-memory run):
        /// with every research done and resources granted, open systems towards the first anomaly,
        /// survey its world, buy a vessel, analyse, advance the clock, pick each result in turn on
        /// copies and check its effect.
        /// </summary>
        [Fact]
        public void TheScriptedRunsAnomalySectionWorks()
        {
            long now;
            var g = Rich(12345, out now);
            foreach (var r in g.State.Research) r.Status = ResearchStatus.Done;
            int target = g.Galaxy.Neighbours(0)[0];
            Assert.Equal(Err.Ok, g.StartJump(target, now));
            now = g.FindMissionForSystem(target).EndMs;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForSystem(target).Id, now));
            var a = g.AnomaliesOf(target)[0];
            now = Survey(g, a.BodyId, now);
            Assert.Equal(Err.Ok, g.BuyResearchVessel(now));
            Assert.Equal(Err.Ok, g.StartAnalysis(a.Id, now));
            now = g.FindAnomalyState(a.Id).EndMs + 2000;
            g.Settle(now, true);
            Assert.Equal(AnomalyStatus.Ready, g.AnomalyStatusOf(a.Id));
            for (int choice = 1; choice <= g.AnomalyOutcomes(a).Length; choice++)
            {
                var copy = Clone(g);
                long credits = copy.State.Credits, data = copy.State.ResearchData, alloy = copy.State.Station.Alloy;
                Assert.Equal(Err.Ok, copy.ChooseAnomalyOutcome(a.Id, choice, now));
                var outcome = g.AnomalyOutcomes(a)[choice - 1];
                switch (outcome)
                {
                    case AnomalyOutcome.Credits: Assert.True(copy.State.Credits > credits); break;
                    case AnomalyOutcome.Alloy: Assert.True(copy.State.Station.Alloy > alloy || copy.State.Credits > credits); break;
                    case AnomalyOutcome.Data: Assert.True(copy.State.ResearchData > data); break;
                    case AnomalyOutcome.Coordinates: Assert.NotNull(copy.CoordinatesFor(a.System)); break;
                    default: Assert.True(copy.WorldBonusPermille(a.BodyId, outcome) > 0); break;
                }
            }
        }
    }
}
