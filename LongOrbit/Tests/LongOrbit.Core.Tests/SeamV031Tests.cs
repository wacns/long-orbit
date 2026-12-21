using System;
using System.Collections.Generic;
using LongOrbit.Core.Tests.Pacing;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The v0.31.0 "Climb past 10" interface the parts build on (the seam): the new config fields at
    /// their final values, the save fields, the string table, the multiplier budget's rows and the
    /// state reads that are already real (eras, ladder marks, the reward ramp, the deepest sector,
    /// the Expansion price, the v0.29 price). Handed to Part A with the rest of the Core tests.
    /// </summary>
    public class SeamV031Tests
    {
        private const long T0 = 1_700_000_000_000L;

        [Fact]
        public void TheNewConfigFieldsHaveTheirFinalValues()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(16, GameConfig.LadderRulesVersion);
            Assert.Equal(8, c.UpgradeEaseFromLevel);
            Assert.Equal(3500, c.UpgradeEaseGrowthPermille);
            Assert.Equal(10, c.LadderFromLevel);
            Assert.Equal(1400, c.LadderGrowthPermille);
            Assert.Equal(1100, c.LadderLevelPermille);
            Assert.Equal(1500, c.LadderBreakpointPermille);
            Assert.Equal(1100, c.PowerLevelPermille);
            Assert.Equal(2000, c.PowerBreakpointPermille);
            Assert.Equal(1250, c.LadderAlloyGrowthPermille);
            Assert.Equal(1060, c.HarvesterLadderAlloyGrowthPermille);
            Assert.Equal(1150, c.LadderBuildGrowthPermille);
            Assert.Equal(10, c.StationLadderFromLevel);
            Assert.Equal(2000, c.StationLadderGrowthPermille);
            Assert.Equal(1300, c.StationLadderTimeGrowthPermille);
            Assert.Equal(new[] { 10, 15 }, c.StationSaleBreakpoints);
            Assert.Equal(2000, c.StationSalePermille);
            Assert.Equal(200, c.StationSaleStepPermille);
            Assert.Equal(4000, c.StationSaleTopPermille);
            Assert.Equal(new[] { 6, 10, 15 }, c.StationEraLevels);
            Assert.Equal(10, c.SinkScaleFromStation);
            Assert.Equal(3000, c.SinkPricePermille);
            Assert.Equal(2_000_000_000, c.ExpansionBaseCredits);
            Assert.Equal(1300, c.ExpansionGrowthPermille);
            Assert.Equal(21_600, c.ExpansionSeconds);
            Assert.Equal(40, c.ExpansionPermille);
            Assert.Equal(25, c.ExpansionMax);
            Assert.Equal(180, c.CommissionTargetMinutes);
            Assert.Equal(4, c.CommissionBoardSize);
            Assert.Equal(25, c.CommissionRewardMinutesBase);
            Assert.Equal(5, c.CommissionRewardMinutesPerRound);
            Assert.Equal(35, c.CommissionRewardMinutesMax);
            Assert.Equal(250_000_000, c.CommissionRewardCeilingCredits);
            Assert.Equal(750, c.CommissionRateFloorPermille);
            Assert.Equal(500, c.CommissionDataPermille);
            Assert.Equal(500_000_000, c.MilestoneRewardCeilingCredits);
            Assert.True(c.MilestoneRewardsScale);
            Assert.Equal(2, c.RewardRampStartHours);
            Assert.Equal(6, c.RewardRampFullHours);
            Assert.Equal(1000, c.SectorDepthPermille);   // shipped off in v0.31.0 (designed 1080; SectorDepthTests run it at 1080)
            Assert.Equal(3, c.SectorDepthFreeSectors);
            Assert.Equal(120, c.SectorDepthGuardSectors);
            Assert.Equal(2, c.LadderQuickBuildSeconds);
            Assert.Equal(3600, c.LadderBreakpointBuildCapSeconds);
            Assert.Equal(600, c.EarlyBuildCapSeconds);
        }

        [Fact]
        public void PreLadderCostCreditsIsTheV029PriceUpToLevel10()
        {
            // The v0.29 rules (UndoV031Tuning) price every level up to 10 exactly as the static v0.29 price.
            var c = PacingReport.V029Config();
            foreach (var d in c.Facilities.Values)
                for (int level = 1; level <= 10; level++)
                    Assert.Equal(c.CostCredits(d, level), GameConfig.PreLadderCostCredits(d, level));
            var extractor = c.Facilities[FacilityType.Extractor];
            Assert.Equal(10_975, GameConfig.PreLadderCostCredits(extractor, 7));
            Assert.Equal(3_018_750, GameConfig.PreLadderCostCredits(extractor, 10));
        }

        [Fact]
        public void LadderBreakpointsAreTheBreakpointsPastLadderFromLevel()
        {
            var c = GameConfig.CreateDefault();
            c.FacilityBreakpoints = new[] { 5, 10, 15, 20, 25 };
            foreach (int level in new[] { 15, 20, 25 }) Assert.True(c.IsLadderBreakpoint(level));
            foreach (int level in new[] { 1, 5, 10, 11, 14, 16, 24, 26 }) Assert.False(c.IsLadderBreakpoint(level));
            c.LadderFromLevel = 99;   // off
            Assert.False(c.IsLadderBreakpoint(15));
        }

        [Fact]
        public void UndoV031TuningPutsBackTheV029RulesAndV027KeepsNoBreakpoints()
        {
            var c = PacingReport.V029Config();
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester, FacilityType.Laboratory, FacilityType.Depot })
                Assert.Equal(10, c.Facilities[type].MaxLevel);
            Assert.Equal(new[] { 5, 10 }, c.FacilityBreakpoints);
            Assert.Equal(new[] { 4, 8 }, c.HaulerBreakpoints);
            Assert.Equal(8, c.HaulerMaxLevel);
            Assert.Equal(10, c.StationMaxLevel);
            Assert.Equal(99, c.LadderFromLevel);
            Assert.Equal(99, c.UpgradeEaseFromLevel);
            Assert.Equal(99, c.StationLadderFromLevel);
            Assert.Empty(c.StationSaleBreakpoints);
            Assert.Equal(0, c.SinkScaleFromStation);
            Assert.Equal(0, c.ExpansionBaseCredits);
            Assert.Equal(0, c.CommissionTargetMinutes);
            Assert.False(c.MilestoneRewardsScale);
            Assert.Equal(1000, c.SectorDepthPermille);
            Assert.Equal(0, c.LadderQuickBuildSeconds + c.LadderBreakpointBuildCapSeconds + c.EarlyBuildCapSeconds);
            // "Off" never makes a growth 0.
            foreach (int growth in new[] { c.UpgradeEaseGrowthPermille, c.LadderGrowthPermille, c.LadderLevelPermille, c.LadderBreakpointPermille,
                                           c.PowerLevelPermille, c.PowerBreakpointPermille, c.LadderAlloyGrowthPermille, c.HarvesterLadderAlloyGrowthPermille,
                                           c.LadderBuildGrowthPermille, c.StationLadderGrowthPermille, c.StationLadderTimeGrowthPermille, c.ExpansionGrowthPermille })
                Assert.True(growth >= 1000);
            Assert.Equal(new[] { 6, 10, 15 }, c.StationEraLevels);

            var v027 = PacingReport.V027Config();
            Assert.Empty(v027.FacilityBreakpoints);
            Assert.Empty(v027.HaulerBreakpoints);
            Assert.Equal(8, v027.HaulerMaxLevel);
            Assert.Equal(99, v027.LadderFromLevel);
        }

        [Fact]
        public void TheNewSaveFieldsStartEmptyAndRoundTrip()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            var s = g.State;
            Assert.Empty(s.CommissionBoard);
            Assert.Equal(new long[4], s.CommissionKindRate);
            Assert.Empty(s.MilestoneTerms);
            Assert.Equal(0, s.ExpansionsDone);
            Assert.Equal(0, s.ExpansionEndMs);
            Assert.Equal(0, s.LadderSeenMask);
            s.CommissionBoard.Add(new CommissionTerms { Index = 16, Target = 1200, Reward = 50_000, Data = 40 });
            s.CommissionKindRate[2] = 7;
            s.MilestoneTerms.Add(new MilestoneTerm { Id = Milestones.SummitId, Credits = 123_456 });
            s.EraShown = 3;
            s.ExpansionsDone = 2;
            s.ExpansionEndMs = T0 + 1000;
            s.LadderSeenMask = 1 << 12;
            var json = V029.Dump(s);
            var back = System.Text.Json.JsonSerializer.Deserialize<GameState>(json, V029.Json);
            Assert.Equal(json, V029.Dump(back));
            Assert.Equal(123_456, back.MilestoneTerms[0].Credits);
            Assert.NotNull(new SettleReport().LadderBreakpoints);
        }

        [Fact]
        public void StationErasAre1To4AtLevels6_10_15()
        {
            var c = GameConfig.CreateDefault();
            var expected = new Dictionary<int, int> { { 1, 1 }, { 5, 1 }, { 6, 2 }, { 9, 2 }, { 10, 3 }, { 14, 3 }, { 15, 4 } };
            foreach (var e in expected) Assert.Equal(e.Value, Game.StationEra(c, e.Key));
            var g = Game.NewGame(c, 12345, T0);
            Assert.Equal(1, g.StationEra());
        }

        [Fact]
        public void MarkEraShownNeverGoesDownAndBumpsTheRevisionOnAChange()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long rev = g.State.Revision;
            g.MarkEraShown(3);
            Assert.Equal(3, g.State.EraShown);
            Assert.True(g.State.Revision > rev);
            rev = g.State.Revision;
            g.MarkEraShown(2);
            Assert.Equal(3, g.State.EraShown);
            Assert.Equal(rev, g.State.Revision);
        }

        [Fact]
        public void LadderSeenUsesOneBitPerNameAndTheHaulerBit12()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            var types = new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester };
            for (int t = 0; t < types.Length; t++)
                for (int step = 0; step < 3; step++)
                {
                    int level = 15 + 5 * step;
                    g.State.LadderSeenMask = 0;
                    Assert.False(g.LadderSeen(types[t], level));
                    long rev = g.State.Revision;
                    g.MarkLadderSeen(types[t], level);
                    Assert.Equal(1 << (t * 3 + step), g.State.LadderSeenMask);
                    Assert.True(g.LadderSeen(types[t], level));
                    Assert.True(g.State.Revision > rev);
                }
            g.State.LadderSeenMask = 0;
            g.MarkLadderSeen(FacilityType.None, 12);
            Assert.Equal(1 << 12, g.State.LadderSeenMask);
            Assert.True(g.LadderSeen(FacilityType.None, 12));
            // Anything without a name of its own is never marked.
            g.State.LadderSeenMask = 0;
            g.MarkLadderSeen(FacilityType.Laboratory, 15);
            g.MarkLadderSeen(FacilityType.Extractor, 10);
            g.MarkLadderSeen(FacilityType.Extractor, 16);
            g.MarkLadderSeen(FacilityType.None, 8);
            Assert.Equal(0, g.State.LadderSeenMask);
        }

        [Fact]
        public void TheRewardRampIsZeroBeforeHourTwoAndFullAtHourSix()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            const long hour = 3_600_000L;
            Assert.Equal(0, g.RewardRampPermille(T0));
            Assert.Equal(0, g.RewardRampPermille(T0 + 2 * hour));
            Assert.Equal(500, g.RewardRampPermille(T0 + 4 * hour));
            Assert.Equal(1000, g.RewardRampPermille(T0 + 6 * hour));
            Assert.Equal(1000, g.RewardRampPermille(T0 + 400 * 24 * hour));
        }

        [Fact]
        public void SatAddClampsLifetimeStatisticsAtAQuarterOfTheLongRange()
        {
            const long cap = long.MaxValue / 4;
            Assert.Equal(cap, Game.StatCap);
            Assert.Equal(7, Game.SatAdd(3, 4));
            Assert.Equal(-1, Game.SatAdd(3, -4));
            Assert.Equal(cap, Game.SatAdd(cap - 1, 5));
            Assert.Equal(cap, Game.SatAdd(long.MaxValue, 1));
            Assert.Equal(cap, Game.SatAdd(1, long.MaxValue));
            Assert.Equal(-cap, Game.SatAdd(long.MinValue, -1));
            // Two saturated statistics still add without overflow (CreditsEarnedTotal adds two).
            long both = checked(Game.SatAdd(long.MaxValue, 1) + Game.SatAdd(cap, cap));
            Assert.Equal(2 * cap, both);
        }

        [Fact]
        public void TheLaddersCountPaidLevelsAndNameTheNextBreakpoint()
        {
            long now; Colony colony; long extractorEnd;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            var f = g.FindFacility(colony, 1);
            var def = g.Config.Facilities[FacilityType.Extractor];
            int total = 0;
            foreach (int b in g.Config.FacilityBreakpoints) if (b <= def.MaxLevel) total++;

            // Level 3 finished, level 4 under way and level 5 queued: paid to 5, the next breakpoint is past it.
            f.Level = 3; f.UpgradeEndMs = now + 60_000; f.QueuedLevels = 1;
            var ladder = g.FacilityLadder(colony.Id, 1);
            Assert.Equal(3, ladder.Level);
            Assert.Equal(5, ladder.Paid);
            Assert.Equal(def.MaxLevel, ladder.MaxLevel);
            Assert.Equal(g.NextFacilityBreakpoint(FacilityType.Extractor, 5), ladder.NextBreakpoint);
            Assert.Equal(10, ladder.NextBreakpoint);
            Assert.Equal("Deep Bore", ladder.NextName);
            Assert.Equal(0, ladder.BreakpointsReached);
            Assert.Equal(total, ladder.BreakpointsTotal);

            // Level 5 finished, nothing paid ahead: one breakpoint reached.
            f.Level = 5; f.UpgradeEndMs = 0; f.QueuedLevels = 0;
            ladder = g.FacilityLadder(colony.Id, 1);
            Assert.Equal(5, ladder.Paid);
            Assert.Equal(1, ladder.BreakpointsReached);
            Assert.Equal(10, ladder.NextBreakpoint);

            // No facility there: an empty ladder.
            Assert.Equal(0, g.FacilityLadder(colony.Id, 4).MaxLevel);
            Assert.Equal(0, g.FacilityLadder(-5, 0).MaxLevel);

            var hauler = V029.Hauler(g);
            hauler.Level = 3;
            var h = g.HaulerLadder(hauler.Id);
            Assert.Equal(3, h.Level);
            Assert.Equal(3, h.Paid);
            Assert.Equal(g.Config.HaulerMaxLevel, h.MaxLevel);
            Assert.Equal(4, h.NextBreakpoint);
            Assert.Equal("Twin Holds", h.NextName);
            Assert.Equal(0, h.BreakpointsReached);
            Assert.True(h.BreakpointsTotal >= 2);
            foreach (var ship in g.State.Ships)
                if (ship.Role != ShipRole.Hauler) Assert.Equal(0, g.HaulerLadder(ship.Id).MaxLevel);
        }

        [Fact]
        public void ARefitOfAGameThatIsNotDueChangesNothing()
        {
            long now; Colony colony; long extractorEnd;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            g.Settle(extractorEnd + 1000, true);
            Assert.False(g.RefitDue);
            string before = V029.Dump(g.State);
            long income = IncomeView.CreditsPerSecond(g);
            var report = g.CompleteRefit();
            Assert.Equal(before, V029.Dump(g.State));
            Assert.False(g.RefitDue);
            Assert.Equal(income, report.IncomeBeforePerSecond);
            Assert.Equal(income, report.IncomeAfterPerSecond);
            Assert.Equal(g.Config.RulesVersion, report.ToRules);
            Assert.Equal(g.StationLevel(), report.StationLevel);
            Assert.Equal(g.StationEra(), report.Era);
            Assert.Equal(g.Config.HaulerMaxLevel, report.HaulerCapAfter);
            Assert.Equal(g.Config.StationMaxLevel, report.StationCapAfter);
            Assert.Equal(g.Config.Facilities[FacilityType.Extractor].MaxLevel, report.FacilityCapAfter);
            Assert.Equal(10, report.FacilityCapBefore);
            Assert.Equal(8, report.HaulerCapBefore);
            Assert.Equal(10, report.StationCapBefore);
            Assert.True(report.ShowBefore);
            Assert.False(report.RulesNoteMerged);
        }

        [Fact]
        public void TheDeepestSectorIsZeroBasedAndTheExpansionPriceGrows1300()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            Assert.Equal(0, g.DeepestSector());
            g.State.Systems.Add(new SystemState { Index = 3 * GalaxyGenerator.SectorSize + 2 });
            Assert.Equal(3, g.DeepestSector());
            Assert.Equal(2_000_000_000, g.ExpansionCredits());
            g.State.ExpansionsDone = 1;
            Assert.Equal(2_600_000_000, g.ExpansionCredits());
        }

        [Fact]
        public void MilestoneRewardMinutesFollowTheTierBeforeTheLadderMilestones()
        {
            // Every milestone before the ladder's own (catches 41-44 included) takes its tier's default.
            foreach (var d in Milestones.All)
                if (d.Id < Milestones.SummitId) Assert.Equal(d.Tier == 1 ? 0 : d.Tier == 2 ? 30 : 90, d.RewardMinutes);
            Assert.Equal(new[] { 45, 46, 47 }, new[] { Milestones.SummitId, Milestones.ZenithId, Milestones.ApexId });
        }

        [Fact]
        public void TheMultiplierBudgetHasOneRowPerSourceAndReadsTheV030Boosts()
        {
            var sources = (MultiplierSource[])Enum.GetValues(typeof(MultiplierSource));
            Assert.Equal(19, sources.Length);
            Assert.Equal(17, (int)MultiplierSource.CharterMarks);
            Assert.Equal(18, (int)MultiplierSource.SectorDepth);
            Assert.Equal(sources.Length, MultiplierBudget.Rows.Count);
            for (int i = 0; i < sources.Length; i++)
            {
                var row = MultiplierBudget.Rows[i];
                Assert.Equal((MultiplierSource)i, row.Source);
                Assert.Same(row, MultiplierBudget.Find(row.Source));
                Assert.False(string.IsNullOrEmpty(row.Owner));
                Assert.False(string.IsNullOrEmpty(row.Rule));
                Assert.True(row.MaxPermille > 0 || row.Source == MultiplierSource.SectorDepth);
            }
            var c = GameConfig.CreateDefault();
            Assert.Equal(c.OverdriveSalePermille, MultiplierBudget.Find(MultiplierSource.Overdrive).MaxPermille);
            Assert.Equal(c.OverdriveSalePermille * c.TradeWindowSalePermille / 1000, MultiplierBudget.Find(MultiplierSource.TradeWindow).MaxPermille);
            var depth = MultiplierBudget.Find(MultiplierSource.SectorDepth);
            Assert.Equal(0, depth.MaxPermille);
            Assert.Equal(1501, depth.ReachPermille);
            Assert.Equal(7, depth.NotBeforeDay);
            var sale = MultiplierBudget.Find(MultiplierSource.StationSale);
            Assert.Equal(2000, sale.ReachPermille);
            Assert.Equal(1.5, sale.NotBeforeDay);
            Assert.Equal(4000, sale.LateReachPermille);
            Assert.Equal(14, sale.LateNotBeforeDay);
        }

        [Fact]
        public void TheLadderTextIsThereOnceAsciiWithoutApostrophesAndWarmOnlyOnRewards()
        {
            Assert.Empty(Strings.English.Duplicates);
            string[] ladder =
            {
                "breakpoint.generator.15.name", "breakpoint.extractor.20.name", "breakpoint.harvester.25.name", "breakpoint.hauler.12.name",
                "breakpoint.effect_ladder.generator", "breakpoint.effect_ladder.extractor", "breakpoint.effect_ladder.refinery", "breakpoint.effect_ladder.harvester",
                "job.ladder.generator", "job.ladder.extractor", "job.ladder.refinery", "job.ladder.harvester",
                "hud.ladder.level_of", "hud.ladder.next", "hud.ladder.top", "hud.ladder.tiers", "hud.ladder.segment", "hud.ladder.power_short",
                "hud.ladder.toast", "hud.ladder.toast_many", "hud.banner.ladder_eyebrow", "hud.banner.ladder_gain", "hud.banner.ladder_effect",
                "hud.banner.ladder_more", "hud.away.breakpoints", "hud.station.era", "hud.station.gain_sale", "hud.station.gain_sinks",
                "hud.station.next_sale", "next.goal.station_sale", "next.goal.expansion", "next.goal.climb", "era.1.name", "era.4.name",
                "hud.era.eyebrow", "hud.era.text.2", "hud.era.text.3", "hud.era.text.4", "hud.era.widens", "hud.era.see", "hud.era.later",
                "hud.era.banner", "hud.refit.eyebrow", "hud.refit.title", "hud.refit.income", "hud.refit.income_value", "hud.refit.income_now",
                "hud.refit.era", "hud.refit.era_harbour", "hud.refit.no_jump", "hud.refit.cheaper", "hud.refit.cheaper_one", "hud.refit.rules",
                "hud.refit.sinks", "hud.refit.sale_ahead", "hud.refit.ceilings", "hud.refit.facility", "hud.refit.hauler", "hud.refit.station",
                "hud.refit.rewards", "hud.refit.away_note", "hud.refit.continue", "hud.reward.minutes", "hud.commission.ready_more",
                "hud.mega.expansion", "hud.mega.expansion_running", "hud.mega.expansion_done", "hud.mega.expansion_locked",
                "hud.climb.button", "hud.climb.done", "hud.station.sector_depth", "hud.banner.sector_depth",
            };
            var warm = new HashSet<string> { "hud.era.text.3", "hud.era.text.4", "hud.refit.continue", "hud.climb.done", "hud.climb.done_one" };
            foreach (string key in ladder)
            {
                Assert.True(Strings.English.Has(key), key);
                string text = Strings.English.T(key);
                foreach (char ch in text) Assert.True(ch >= 32 && ch < 127, key + " is not ASCII");
                Assert.DoesNotContain("'", text);
                Assert.True(text.Contains("!") == (warm.Contains(key) || key.StartsWith("job.ladder.", StringComparison.Ordinal)), key + ": warm wording only on rewards");
            }
            Assert.Equal("Lv {0}", Strings.English.T("hud.ladder.level"));   // v0.29.1's, unchanged
        }

        [Fact]
        public void TheLadderHelpersPickTheLadderWordingFrom15()
        {
            Assert.Equal(Strings.BreakpointEffect(FacilityType.Extractor), Strings.BreakpointEffect(FacilityType.Extractor, 10));
            Assert.Equal("+50% ore, x2 ore cargo, x2 power draw", Strings.BreakpointEffect(FacilityType.Extractor, 15));
            Assert.Equal(Strings.BreakpointEffect(FacilityType.Laboratory), Strings.BreakpointEffect(FacilityType.Laboratory, 15));
            Assert.Equal("Core Tap! More ore on Kepra, and its haulers carry x2", Strings.BreakpointReached(FacilityType.Extractor, 15, "Kepra"));
            Assert.StartsWith("Deep Bore!", Strings.BreakpointReached(FacilityType.Extractor, 10, "Kepra"));
            Assert.Equal("Abcdefghijklmn...", Strings.ShortName("Abcdefghijklmnop"));
            Assert.Equal("Kepra", Strings.ShortName("Kepra"));
            Assert.Equal("Citadel Era", Strings.EraName(3));
            Assert.Equal("Titan Hull", Strings.HaulerBreakpointName(12));
        }
    }
}
