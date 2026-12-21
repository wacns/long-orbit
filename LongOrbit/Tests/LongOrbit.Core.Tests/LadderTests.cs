using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using LongOrbit.Core.Tests.Pacing;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>Helpers shared by the v0.31.0 tests ("Climb past 10"), built on V029.</summary>
    internal static class V031
    {
        public const long T0 = V029.T0;
        public const long Minute = 60_000, Hour = 3600_000;

        public static string Dump(GameState s) { return V029.Dump(s); }

        public static Game Clone(Game g) { return V029.Clone(g); }

        /// <summary>
        /// A game with one colony made by hand on the rocky home world: the given facilities in slots
        /// 0, 1, ... at the given levels, tier 3, the starting hauler on an ore route to the station,
        /// plenty of credits and alloy, settled 5 s.
        /// </summary>
        public static Game WithColony(out long now, out Colony colony, GameConfig config, params (FacilityType Type, int Level)[] facilities)
        {
            var g = Game.NewGame(config ?? GameConfig.CreateDefault(), 12345, T0);
            int rocky = V029.BodyOfType(g, BodyType.Rocky);
            now = V029.Survey(g, rocky, T0);
            var c = new Colony { Id = g.State.NextId++, BodyId = rocky, Tier = 3 };
            for (int i = 0; i < facilities.Length; i++) c.Facilities.Add(new Facility { Slot = i, Type = facilities[i].Type, Level = facilities[i].Level });
            g.State.Colonies.Add(c);
            g.State.Credits = 1_000_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 10_000L * Units.Alloy;
            g = Game.FromState(g.Config, g.State);
            colony = g.FindColony(c.Id);
            Assert.Equal(Err.Ok, g.AssignRoute(V029.Hauler(g).Id, colony.Id, 0, Res.Ore, now));
            now += 5_000;
            g.Settle(now, true);
            return g;
        }

        public static Game WithColony(out long now, out Colony colony, params (FacilityType Type, int Level)[] facilities)
        {
            return WithColony(out now, out colony, null, facilities);
        }

        /// <summary>A released save loaded under this build, its Refit not yet completed.</summary>
        public static Game Loaded(string fixture)
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
            return Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, V029.Json));
        }

        /// <summary>The v0.30.0 late save (station 10, day 8) with its Refit completed: a v0.31.0 game of a week.</summary>
        public static Game Late()
        {
            var g = Loaded("save_v0.30.0_late.json");
            g.CompleteRefit();
            return g;
        }

        /// <summary>Settles a copy of <paramref name="g"/> to <paramref name="end"/> in <paramref name="pieces"/> equal steps and returns its dump.</summary>
        public static string SettleInPieces(Game g, long end, int pieces, bool present = false)
        {
            var copy = Clone(g);
            long from = copy.State.LastSettledMs;
            for (int i = 1; i <= pieces; i++) copy.Settle(from + (end - from) * i / pieces, present);
            return Dump(copy.State);
        }

        /// <summary>Asserts that settling to <paramref name="end"/> in 1, 7 and 61 pieces gives the same state.</summary>
        public static void AssertSplitInvariant(Game g, long end, bool present = false)
        {
            string whole = SettleInPieces(g, end, 1, present);
            Assert.Equal(whole, SettleInPieces(g, end, 7, present));
            Assert.Equal(whole, SettleInPieces(g, end, 61, present));
        }
    }

    /// <summary>
    /// The facility ladder past 10 (v0.31.0, design 2.1 and audit 8): caps of 25 for the producers,
    /// +10% output a level and x1.5 at 15, 20 and 25, x1.4 credits a level, levels 8-10 cheaper,
    /// alloy that every level of every type fits in, quick levels (2 s) between the breakpoints, the
    /// hauler ladder to 12, and the buy amounts over it. Levels 1-10 are exactly v0.29's output.
    /// </summary>
    public class LadderTests
    {
        private static readonly FacilityType[] Ladder = { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester };

        [Fact]
        public void ProducersReachLevel25AndLabsAndDepotsStayAt10()
        {
            var c = GameConfig.CreateDefault();
            foreach (var type in Ladder) Assert.Equal(25, c.Facilities[type].MaxLevel);
            Assert.Equal(10, c.Facilities[FacilityType.Laboratory].MaxLevel);
            Assert.Equal(10, c.Facilities[FacilityType.Depot].MaxLevel);
            Assert.Equal(new[] { 5, 10, 15, 20, 25 }, c.FacilityBreakpoints);
            Assert.Equal(16, c.RulesVersion);
            Assert.Equal(GameConfig.LadderRulesVersion, c.RulesVersion);
        }

        [Fact]
        public void OutputUpToLevel10IsExactlyV029()
        {
            var now = GameConfig.CreateDefault();
            var v029 = PacingReport.V029Config();
            foreach (var type in now.Facilities.Keys)
                for (int level = 0; level <= 10; level++)
                {
                    Assert.Equal(v029.Output(v029.Facilities[type], level), now.Output(now.Facilities[type], level));
                    Assert.Equal(v029.Power(v029.Facilities[type], level), now.Power(now.Facilities[type], level));
                }
            for (int level = 1; level <= 8; level++) Assert.Equal(v029.HaulerCapacity(level), now.HaulerCapacity(level));
        }

        [Fact]
        public void EveryLevelPast10Adds10PercentAndBreakpointsAdd50()
        {
            var c = GameConfig.CreateDefault();
            var extractor = c.Facilities[FacilityType.Extractor];
            Assert.Equal(7_104, c.Output(extractor, 10));
            Assert.Equal(7_814, c.Output(extractor, 11));
            Assert.Equal(10_399, c.Output(extractor, 14));
            Assert.Equal(15_598, c.Output(extractor, 15));
            Assert.Equal(34_251, c.Output(extractor, 20));
            Assert.Equal(75_217, c.Output(extractor, 25));
            Assert.Equal(5_680, c.Output(c.Facilities[FacilityType.Refinery], 10));
            Assert.Equal(60_136, c.Output(c.Facilities[FacilityType.Refinery], 25));
            Assert.Equal(88_500, c.Output(c.Facilities[FacilityType.Generator], 10));
            Assert.Equal(194_358, c.Output(c.Facilities[FacilityType.Generator], 15));
            Assert.Equal(937_389, c.Output(c.Facilities[FacilityType.Generator], 25));
            Assert.Equal(25_095_000, c.Output(c.Facilities[FacilityType.Harvester], 10));
            Assert.Equal(265_811_139, c.Output(c.Facilities[FacilityType.Harvester], 25));
            // A tier of five levels is 1.1^4 x 1.5 = x2.196 (each step rounded down).
            foreach (var type in Ladder)
            {
                var d = c.Facilities[type];
                for (int level = 11; level <= 25; level++)
                    Assert.Equal(c.Output(d, level - 1) * (c.IsLadderBreakpoint(level) ? 1500 : 1100) / 1000, c.Output(d, level));
                Assert.InRange(c.Output(d, 15) * 1000 / c.Output(d, 10), 2190, 2196);
            }
        }

        [Fact]
        public void CostsUpToLevel7AreUnchangedAndLevels8To10AreCheaper()
        {
            var now = GameConfig.CreateDefault();
            var v029 = PacingReport.V029Config();
            foreach (var type in now.Facilities.Keys)
            {
                var d = now.Facilities[type];
                for (int level = 1; level <= 7; level++) Assert.Equal(v029.CostCredits(v029.Facilities[type], level), now.CostCredits(d, level));
                for (int level = 8; level <= 10; level++)
                {
                    long before = v029.CostCredits(v029.Facilities[type], level), after = now.CostCredits(d, level);
                    // 30% to 66% less than v0.29.
                    Assert.InRange(after * 1000 / before, 340, 700);
                }
            }
            var extractor = now.Facilities[FacilityType.Extractor];
            Assert.Equal(10_975, now.CostCredits(extractor, 7));
            Assert.Equal(49_963, now.CostCredits(extractor, 8));
            Assert.Equal(227_546, now.CostCredits(extractor, 9));
            Assert.Equal(1_035_433, now.CostCredits(extractor, 10));
            Assert.Equal(2_487_828, now.CostCredits(now.Facilities[FacilityType.Generator], 10));
            Assert.Equal(3_199_553, now.CostCredits(now.Facilities[FacilityType.Refinery], 10));
            Assert.Equal(5_129_996, now.CostCredits(now.Facilities[FacilityType.Harvester], 10));
            Assert.Equal(2_510_333, now.CostCredits(now.Facilities[FacilityType.Laboratory], 10));
        }

        [Fact]
        public void LadderCostsGrow1400PerLevelFrom10()
        {
            var c = GameConfig.CreateDefault();
            var extractor = c.Facilities[FacilityType.Extractor];
            Assert.Equal(1_449_607, c.CostCredits(extractor, 11));
            Assert.Equal(5_568_811, c.CostCredits(extractor, 15));
            Assert.Equal(29_950_408, c.CostCredits(extractor, 20));
            Assert.Equal(161_080_488, c.CostCredits(extractor, 25));
            var harvester = c.Facilities[FacilityType.Harvester];
            Assert.Equal(7_181_995, c.CostCredits(harvester, 11));
            Assert.Equal(27_590_355, c.CostCredits(harvester, 15));
            Assert.Equal(148_387_553, c.CostCredits(harvester, 20));
            Assert.Equal(798_063_877, c.CostCredits(harvester, 25));
            Assert.Equal(387_026_848, c.CostCredits(c.Facilities[FacilityType.Generator], 25));
            Assert.Equal(497_748_485, c.CostCredits(c.Facilities[FacilityType.Refinery], 25));
            foreach (var type in Ladder)
                for (int level = 11; level <= 25; level++)
                    Assert.Equal(GameConfig.GrowCeil(c.CostCredits(c.Facilities[type], level - 1), 1400, 1), c.CostCredits(c.Facilities[type], level));
            // The whole ladder of the Extractor from 11 to 25 costs about 560M.
            long sum = 0;
            for (int level = 11; level <= 25; level++) sum += c.CostCredits(extractor, level);
            Assert.InRange(sum, 555_000_000, 565_000_000);
        }

        [Fact]
        public void PreLadderCostCreditsIsTheV029Price()
        {
            var v029 = PacingReport.V029Config();
            foreach (var d in v029.Facilities.Values)
                for (int level = 1; level <= 10; level++)
                    Assert.Equal(v029.CostCredits(d, level), GameConfig.PreLadderCostCredits(d, level));
            var extractor = GameConfig.CreateDefault().Facilities[FacilityType.Extractor];
            Assert.Equal(71_375, GameConfig.PreLadderCostCredits(extractor, 8));
            Assert.Equal(464_375, GameConfig.PreLadderCostCredits(extractor, 9));
            Assert.Equal(3_018_750, GameConfig.PreLadderCostCredits(extractor, 10));
        }

        [Fact]
        public void AlloyPastTenGrows1250AndTheHarvester1060()
        {
            var c = GameConfig.CreateDefault();
            var expected = new Dictionary<FacilityType, long[]>
            {
                // L10, L11, L15, L20, L25 (design 2.1)
                { FacilityType.Extractor, new long[] { 55, 69, 172, 528, 1613 } },
                { FacilityType.Generator, new long[] { 42, 53, 132, 405, 1240 } },
                { FacilityType.Refinery, new long[] { 68, 85, 210, 644, 1968 } },
                { FacilityType.Harvester, new long[] { 1420, 1506, 1903, 2551, 3418 } },
            };
            int[] levels = { 10, 11, 15, 20, 25 };
            foreach (var e in expected)
                for (int i = 0; i < levels.Length; i++)
                    Assert.Equal(e.Value[i], c.CostAlloy(c.Facilities[e.Key], levels[i]));
        }

        [Fact]
        public void EveryLadderLevelFitsALevel2StationWithDeepStorage()
        {
            var c = GameConfig.CreateDefault();
            var g = Game.NewGame(c, 12345, V031.T0);
            g.FindResearch(5).Status = ResearchStatus.Done;   // Deep Storage
            long cap = g.StationCap(Res.Alloy, 2);
            Assert.Equal(4_500L * Units.Alloy, cap);
            foreach (var d in c.Facilities.Values)
                for (int level = 1; level <= d.MaxLevel; level++)
                    Assert.True(c.CostAlloy(d, level) * Units.Alloy <= cap, d.Type + " level " + level);
        }

        [Fact]
        public void BuildTimesPastTenAreQuickBetweenBreakpointsAndCappedAtThem()
        {
            var c = GameConfig.CreateDefault();
            var v029 = PacingReport.V029Config();
            foreach (var type in c.Facilities.Keys)
            {
                var d = c.Facilities[type];
                // Levels 1-10: v0.29's x1.4 a level, any one level capped at 600 s.
                for (int level = 1; level <= 10; level++)
                    Assert.Equal(Math.Min(v029.BuildMs(v029.Facilities[type], level), 600_000), c.BuildMs(d, level));
                for (int level = 11; level <= d.MaxLevel; level++)
                {
                    if (!c.IsLadderBreakpoint(level)) Assert.Equal(2_000, c.BuildMs(d, level));
                    else Assert.Equal(Math.Min(GameConfig.GrowCeil(GameConfig.GrowCeil(d.BuildSeconds, 1400, 9), 1150, level - 10), 3600) * 1000, c.BuildMs(d, level));
                }
            }
            // The audit 8 table, in seconds.
            var extractor = c.Facilities[FacilityType.Extractor];
            var harvester = c.Facilities[FacilityType.Harvester];
            var generator = c.Facilities[FacilityType.Generator];
            Assert.Equal(189, c.BuildMs(extractor, 10) / 1000);
            Assert.Equal(2, c.BuildMs(extractor, 11) / 1000);
            Assert.Equal(383, c.BuildMs(extractor, 15) / 1000);
            Assert.Equal(774, c.BuildMs(extractor, 20) / 1000);
            Assert.InRange(c.BuildMs(extractor, 25) / 1000, 25 * 60, 27 * 60);
            Assert.Equal(932, c.BuildMs(generator, 25) / 1000);
            // Only the Gas Harvester's level 10 (632 s) moves in levels 1-10.
            Assert.Equal(632_000, v029.BuildMs(v029.Facilities[FacilityType.Harvester], 10));
            Assert.Equal(600_000, c.BuildMs(harvester, 10));
            Assert.InRange(c.BuildMs(harvester, 15) / 1000, 20 * 60, 22 * 60);
            Assert.Equal(3600, c.BuildMs(harvester, 25) / 1000);   // 86 min, capped at an hour
            int moved = 0;
            foreach (var type in c.Facilities.Keys)
                for (int level = 1; level <= 10; level++)
                    if (c.BuildMs(c.Facilities[type], level) != v029.BuildMs(v029.Facilities[type], level)) moved++;
            Assert.Equal(1, moved);
        }

        [Fact]
        public void QueuedLevelsPastTenLand2SecondsApartUpToTheBreakpoint()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Generator, 10), (FacilityType.Extractor, 10));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 15, now));
            var f = g.FindFacility(colony, 2);
            Assert.Equal(now + 2_000, f.UpgradeEndMs);
            Assert.Equal(4, f.QueuedLevels);
            g.Settle(now + 8_000, true);
            Assert.Equal(14, f.Level);   // 11-14 in 8 s
            Assert.Equal(now + 8_000 + g.BuildMs(g.Config.Facilities[FacilityType.Extractor], 15), f.UpgradeEndMs);
        }

        [Fact]
        public void RouteCargoReaches32x()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 25), (FacilityType.Extractor, 10), (FacilityType.Refinery, 25));
            Assert.Equal(4_000, g.RouteCargoPermille(colony.Id, Res.Ore));
            Assert.Equal(32_000, g.RouteCargoPermille(colony.Id, Res.Alloy));
            int[] expected = { 4_000, 4_000, 4_000, 4_000, 8_000, 8_000, 8_000, 8_000, 8_000, 16_000, 16_000, 16_000, 16_000, 16_000, 32_000 };
            for (int level = 11; level <= 25; level++)
            {
                g.FindFacility(colony, 1).Level = level;
                Assert.Equal(expected[level - 11], g.RouteCargoPermille(colony.Id, Res.Ore));
            }
        }

        [Fact]
        public void HaulersReach12WithTitanHullAndCapacity1000()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(12, c.HaulerMaxLevel);
            Assert.Equal(new[] { 4, 8, 12 }, c.HaulerBreakpoints);
            Assert.Equal(460, c.HaulerCapacity(8));
            Assert.Equal(1_000, c.HaulerCapacity(12));
            Assert.InRange(c.HaulerCapacity(12) * 10 / c.HaulerCapacity(1), 165, 168);
            Assert.Equal("Titan Hull", Strings.HaulerBreakpointName(12));
            Assert.True(c.HaulerCapacity(12) >= 2 * c.HaulerCapacity(11));
        }

        [Fact]
        public void HaulerPricesFollowTheV029FormulaToLevel12()
        {
            var c = GameConfig.CreateDefault();
            long[] credits = { 4_932, 8_385, 14_255, 24_234 };
            long[] alloy = { 141, 226, 362, 580 };
            for (int level = 9; level <= 12; level++)
            {
                Assert.Equal(credits[level - 9], c.HaulerUpgradeCredits(level));
                Assert.Equal(alloy[level - 9], c.HaulerUpgradeAlloy(level));
                Assert.Equal(GameConfig.GrowCeil(120, 1700, level - 2), c.HaulerUpgradeCredits(level));
            }
        }

        [Fact]
        public void NextBuysATierFromLevel10()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Generator, 10), (FacilityType.Extractor, 10));
            var next = g.QuoteFacilityBuy(colony.Id, 2, BuyAmount.Next);
            Assert.Equal(5, next.Levels);
            Assert.Equal(15, next.TargetLevel);
            var max = g.QuoteFacilityBuy(colony.Id, 2, BuyAmount.Max);
            Assert.Equal(15, max.TargetLevel);   // plenty of credits, never past Core Tap
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 15, now));
            Assert.Equal(20, g.QuoteFacilityBuy(colony.Id, 2, BuyAmount.Next).TargetLevel);
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 20, now));
            Assert.Equal(25, g.QuoteFacilityBuy(colony.Id, 2, BuyAmount.Max).TargetLevel);
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 25, now));
            Assert.Equal(0, g.QuoteFacilityBuy(colony.Id, 2, BuyAmount.Next).Levels);
            Assert.Equal(Err.MaxLevel, g.UpgradeFacilityTo(colony.Id, 2, 26, now));
            // The ladder bar's view of it.
            var ladder = g.FacilityLadder(colony.Id, 2);
            Assert.Equal(25, ladder.Paid);
            Assert.Equal(0, ladder.NextBreakpoint);
            Assert.Null(ladder.NextName);
        }

        [Fact]
        public void TheLadderBarNamesTheNextTierAndItsGain()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, 17));
            var ladder = g.FacilityLadder(colony.Id, 1);
            Assert.Equal(17, ladder.Level);
            Assert.Equal(25, ladder.MaxLevel);
            Assert.Equal(20, ladder.NextBreakpoint);
            Assert.Equal("Mantle Drill", ladder.NextName);
            Assert.Equal(3, ladder.BreakpointsReached);
            Assert.Equal(5, ladder.BreakpointsTotal);
            Assert.Equal(g.FacilityGainPercent(FacilityType.Extractor, 17, 20), ladder.SegmentGainPercent);
            Assert.InRange(ladder.SegmentGainPercent, 80, 82);   // 18 and 19 x1.1, 20 x1.5: +81.5%
            var hauler = V029.Hauler(g);
            hauler.Level = 9;
            var h = g.HaulerLadder(hauler.Id);
            Assert.Equal(12, h.NextBreakpoint);
            Assert.Equal("Titan Hull", h.NextName);
            Assert.Equal(g.HaulerGainPercent(9, 12), h.SegmentGainPercent);
        }

        [Fact]
        public void MaxBuyQuotesAFullLadderWithoutOverflow()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Harvester, 10));
            g.State.Credits = 1_000_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            var q = g.QuoteFacilityUpgrade(colony.Id, 1, Game.BuyMax);
            Assert.Equal(25, q.TargetLevel);
            Assert.True(q.Affordable);
            long sum = 0;
            for (int level = 11; level <= 25; level++) sum += g.FacilityCostCredits(g.Config.Facilities[FacilityType.Harvester], level);
            Assert.Equal(sum, q.Credits);
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, Game.BuyMax, now));
            g.Settle(now + 30L * 24 * V031.Hour, false);
            Assert.Equal(25, g.FindFacility(colony, 1).Level);
        }

        [Fact]
        public void OffMeansV029()
        {
            var off = PacingReport.V029Config();
            Assert.Equal(99, off.LadderFromLevel);
            foreach (var d in off.Facilities.Values)
            {
                Assert.Equal(10, d.MaxLevel);
                for (int level = 1; level <= 10; level++)
                {
                    Assert.True(off.CostCredits(d, level) > 0);
                    Assert.Equal(GameConfig.GrowCeil(d.BuildSeconds, 1400, level - 1) * 1000, off.BuildMs(d, level));
                    Assert.Equal(off.BuildMsBeforeLadder(d, level), off.BuildMs(d, level));
                }
            }
            // No level past 10 is ever reached, and the ladder path never runs with "off".
            Assert.False(off.IsLadderBreakpoint(15));
            var g = Game.NewGame(off, 12345, V031.T0);
            Assert.Equal(1000, g.StationSalePermille(10));
            Assert.Equal(1000, g.StationSalePermille(15));
            Assert.Equal(1000, g.SectorDepthPermilleNow());
            Assert.False(g.ExpansionsOpen());
            Assert.Equal(8, off.HaulerMaxLevel);
            Assert.Equal(10, off.StationMaxLevel);
        }

        [Fact]
        public void SettlingAcrossALevel15BreakpointIsSplitInvariant()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 15), (FacilityType.Generator, 15), (FacilityType.Extractor, 10), (FacilityType.Refinery, 10));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 16, now));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 3, 15, now + 1_000));
            long end = now + 2 * V031.Hour;
            V031.AssertSplitInvariant(g, end);
            V031.AssertSplitInvariant(g, end, true);
        }

        [Fact]
        public void ALadderBreakpointIsNotedForTheBannerAndKeepsItsJobLine()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 15), (FacilityType.Generator, 15), (FacilityType.Extractor, 14));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 15, now));
            long end = g.FindFacility(colony, 2).UpgradeEndMs;
            var report = g.Settle(end + 1_000, true);
            Assert.Single(report.LadderBreakpoints);
            var n = report.LadderBreakpoints[0];
            Assert.Equal(colony.Id, n.ColonyId);
            Assert.Equal(2, n.Slot);
            Assert.Equal(FacilityType.Extractor, n.Type);
            Assert.Equal(15, n.Level);
            string line = Strings.BreakpointReached(FacilityType.Extractor, 15, g.BodyName(colony.BodyId));
            Assert.StartsWith("Core Tap!", line);
            Assert.Contains(line, report.Completed);
            Assert.Contains(line, report.Breakpoints);
            Assert.Empty(g.Settle(end + 2_000, true).LadderBreakpoints);

            // Level 10 (a v0.29 breakpoint) is not a ladder notice; a level finished inside a
            // command's settlement waits for the next report.
            var h = V031.WithColony(out now, out colony, (FacilityType.Generator, 15), (FacilityType.Extractor, 9), (FacilityType.Refinery, 19));
            Assert.Equal(Err.Ok, h.UpgradeFacilityTo(colony.Id, 1, 10, now));
            Assert.Equal(Err.Ok, h.UpgradeFacilityTo(colony.Id, 2, 20, now));
            long refineryEnd = h.FindFacility(colony, 2).UpgradeEndMs;
            Assert.Equal(Err.Ok, h.SetAutoSell(Res.Ore, true, refineryEnd + 1_000));   // a command settles past both
            var later = h.Settle(refineryEnd + 2_000, true);
            Assert.Single(later.LadderBreakpoints);
            Assert.Equal(FacilityType.Refinery, later.LadderBreakpoints[0].Type);
            Assert.Equal(20, later.LadderBreakpoints[0].Level);
        }

        /// <summary>
        /// Quick ladder levels (past 10, not a breakpoint, 2 s apart) are counted in the report, not
        /// given a job line each, so a queue of them is one toast (review of v0.31.0); a level up to 10
        /// keeps its line, and the breakpoint at the end keeps its own.
        /// </summary>
        [Fact]
        public void QuickLevelsAreCountedNotListed()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 15), (FacilityType.Generator, 15), (FacilityType.Extractor, 10), (FacilityType.Refinery, 8));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 15, now));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 3, 9, now));
            var quick = g.Settle(now + 9_000, true);   // Lv 11-14 land 2 s apart
            Assert.Equal(4, quick.QuickLevels);
            string world = g.BodyName(colony.BodyId);
            for (int level = 11; level <= 14; level++)
                Assert.DoesNotContain(Strings.F("job.facility_ready", Strings.FacilityName(FacilityType.Extractor), level, world), quick.Completed);
            Assert.Equal(14, g.FindFacility(colony, 2).Level);
            var rest = g.Settle(now + 2 * V031.Hour, true);
            Assert.Equal(0, rest.QuickLevels);
            Assert.Equal(15, g.FindFacility(colony, 2).Level);
            Assert.Contains(Strings.BreakpointReached(FacilityType.Extractor, 15, world), rest.Completed);
            var lines = new List<string>(quick.Completed);
            lines.AddRange(rest.Completed);
            Assert.Contains(Strings.F("job.facility_ready", Strings.FacilityName(FacilityType.Refinery), 9, world), lines);   // up to 10: its own line
        }
    }
}
