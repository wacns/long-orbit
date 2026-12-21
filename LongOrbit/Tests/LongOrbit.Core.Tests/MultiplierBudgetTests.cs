using System;
using LongOrbit.Core.Tests.Pacing;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The multiplier budget (v0.31.0, design 2.11 and audit 7): one row for every source that
    /// multiplies income, with its maximum, owner and reach window; the Rate rows read from the state
    /// never pass their maximum, even on a maximal save.
    /// </summary>
    public class MultiplierBudgetTests
    {
        [Fact]
        public void EveryRowHasAMaximumAndAnOwner()
        {
            var sources = (MultiplierSource[])Enum.GetValues(typeof(MultiplierSource));
            Assert.Equal(sources.Length, MultiplierBudget.Rows.Count);
            for (int i = 0; i < sources.Length; i++)
            {
                var row = MultiplierBudget.Rows[i];
                Assert.Equal((MultiplierSource)i, row.Source);
                Assert.False(string.IsNullOrEmpty(row.Owner));
                Assert.False(string.IsNullOrEmpty(row.Rule));
                if (row.Source == MultiplierSource.SectorDepth) Assert.Equal(0, row.MaxPermille);   // no designed cap
                else Assert.True(row.MaxPermille > 0, row.Source.ToString());
            }
            Assert.Equal(89_000, MultiplierBudget.Find(MultiplierSource.FacilityLadder).MaxPermille);
            Assert.Equal(32_000, MultiplierBudget.Find(MultiplierSource.RouteCargo).MaxPermille);
            Assert.Equal(16_700, MultiplierBudget.Find(MultiplierSource.HaulerLadder).MaxPermille);
            Assert.Equal(4_000, MultiplierBudget.Find(MultiplierSource.StationSale).MaxPermille);
            Assert.Equal(2_000, MultiplierBudget.Find(MultiplierSource.Expansions).MaxPermille);
            Assert.Equal(1_650, MultiplierBudget.Find(MultiplierSource.WorldBonus).MaxPermille);
            Assert.Equal(MultiplierKind.Flow, MultiplierBudget.Find(MultiplierSource.Commissions).Kind);
            Assert.Equal(MultiplierKind.Flow, MultiplierBudget.Find(MultiplierSource.Milestones).Kind);
            Assert.Equal(MultiplierKind.ActiveRate, MultiplierBudget.Find(MultiplierSource.Overdrive).Kind);
            Assert.Equal(MultiplierKind.Reserved, MultiplierBudget.Find(MultiplierSource.CharterMarks).Kind);
            // Rows 14-16 read v0.30.0's constants, never literals.
            var c = GameConfig.CreateDefault();
            Assert.Equal(c.OverdriveSalePermille, MultiplierBudget.Find(MultiplierSource.Overdrive).MaxPermille);
            Assert.Equal(c.OverdriveSalePermille * c.TradeWindowSalePermille / 1000, MultiplierBudget.Find(MultiplierSource.TradeWindow).MaxPermille);
            Assert.Equal(220, MultiplierBudget.CommissionMonthMaxPermille);
            Assert.Equal(50_000_000_000, MultiplierBudget.MaxIncomePerHourWhole);
            Assert.Null(MultiplierBudget.Find((MultiplierSource)999));
        }

        [Fact]
        public void TheReachWindowsAreTheDesignedOnes()
        {
            var ladder = MultiplierBudget.Find(MultiplierSource.FacilityLadder);
            Assert.Equal(15_000, ladder.ReachPermille);
            Assert.Equal(2.5, ladder.NotBeforeDay);
            var sale = MultiplierBudget.Find(MultiplierSource.StationSale);
            Assert.Equal(2_000, sale.ReachPermille);
            Assert.Equal(1.5, sale.NotBeforeDay);
            Assert.Equal(4_000, sale.LateReachPermille);
            Assert.Equal(14, sale.LateNotBeforeDay);
            var expansions = MultiplierBudget.Find(MultiplierSource.Expansions);
            Assert.Equal(1_001, expansions.ReachPermille);
            Assert.Equal(14, expansions.NotBeforeDay);
            var depth = MultiplierBudget.Find(MultiplierSource.SectorDepth);
            Assert.Equal(MultiplierKind.Rate, depth.Kind);
            Assert.Equal(1_501, depth.ReachPermille);   // not above 1,500 before day 7
            Assert.Equal(7, depth.NotBeforeDay);
        }

        [Fact]
        public void RateRowsOnTheMaximalSaveStayWithinTheirMaximum()
        {
            var g = OverflowTests.Maximal();
            foreach (var row in MultiplierBudget.Rows)
            {
                int now = g.MultiplierNowPermille(row.Source);
                Assert.True(now >= 1000, row.Source + " " + now);
                if (row.Kind == MultiplierKind.Rate && row.MaxPermille > 0) Assert.True(now <= row.MaxPermille, row.Source + " " + now + " > " + row.MaxPermille);
                if (row.Kind != MultiplierKind.Rate) Assert.Equal(1000, now);   // flows, idle verbs and reserved rows
            }
            Assert.Equal(4_000, g.MultiplierNowPermille(MultiplierSource.StationSale));
            Assert.Equal(2_000, g.MultiplierNowPermille(MultiplierSource.Expansions));
            Assert.Equal(32_000, g.MultiplierNowPermille(MultiplierSource.RouteCargo));
            Assert.InRange(g.MultiplierNowPermille(MultiplierSource.HaulerLadder), 16_600, 16_700);
            Assert.InRange(g.MultiplierNowPermille(MultiplierSource.FacilityLadder), 75_000, 89_000);
            Assert.Equal((int)g.SectorDepthPermilleNow(), g.MultiplierNowPermille(MultiplierSource.SectorDepth));
        }

        [Fact]
        public void FacilityLadderIgnoresGenerators()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 25), (FacilityType.Extractor, 5), (FacilityType.Laboratory, 10));
            var extractor = g.Config.Facilities[FacilityType.Extractor];
            Assert.Equal(g.Config.Output(extractor, 5) * 1000 / g.Config.Output(extractor, 1), g.MultiplierNowPermille(MultiplierSource.FacilityLadder));
        }

        [Fact]
        public void TheV029ConfigNeverExceedsItsV029Maxima()
        {
            var config = PacingReport.V029Config();
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, config, (FacilityType.Generator, 10), (FacilityType.Extractor, 10), (FacilityType.Refinery, 10), (FacilityType.Harvester, 10));
            V029.Hauler(g).Level = config.HaulerMaxLevel;
            g.State.StationLevel = config.StationMaxLevel;
            g.State.Systems.Add(new SystemState { Index = 20 * GalaxyGenerator.SectorSize });
            g = V031.Clone(g);
            Assert.Equal(1000, g.MultiplierNowPermille(MultiplierSource.StationSale));
            Assert.Equal(1000, g.MultiplierNowPermille(MultiplierSource.Expansions));
            Assert.Equal(1000, g.MultiplierNowPermille(MultiplierSource.SectorDepth));
            Assert.Equal(4000, g.MultiplierNowPermille(MultiplierSource.RouteCargo));
            Assert.Equal(config.HaulerCapacity(8) * 1000 / config.HaulerCapacity(1), g.MultiplierNowPermille(MultiplierSource.HaulerLadder));
            long best = 0;
            foreach (var type in new[] { FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester })
                best = Math.Max(best, config.Output(config.Facilities[type], 10) * 1000 / config.Output(config.Facilities[type], 1));
            Assert.Equal(best, g.MultiplierNowPermille(MultiplierSource.FacilityLadder));
            Assert.True(best < 15_000);   // the v0.29 rules never reach the ladder's window
        }

        [Fact]
        public void TheActiveRowsReadTheVerbs()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, V030.Config(), (FacilityType.Generator, 10), (FacilityType.Extractor, 10));
            Assert.Equal(1000, g.MultiplierNowPermille(MultiplierSource.Overdrive));
            Assert.Equal(1000, g.MultiplierNowPermille(MultiplierSource.TradeWindow));
            g.State.OverdriveEndMs = g.State.LastSettledMs + 30_000;
            Assert.Equal(g.Config.OverdriveSalePermille, g.MultiplierNowPermille(MultiplierSource.Overdrive));
            g.State.TradeEndMs = g.State.LastSettledMs + 30_000;
            Assert.Equal(g.SaleBoostPermille(), g.MultiplierNowPermille(MultiplierSource.TradeWindow));
            Assert.Equal(MultiplierBudget.Find(MultiplierSource.TradeWindow).MaxPermille, g.MultiplierNowPermille(MultiplierSource.TradeWindow));
        }
    }
}
