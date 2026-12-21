using System.Collections.Generic;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The command station to level 15 (v0.31.0, design 2.4-2.6): its prices and times, the sale
    /// steps (x2 at 10, +10% a level to x2.8, x4 at 15) applied outside the bonus ceiling and
    /// multiplied before dividing, gas left out of the station's sale, the hauler bays, the eras, and
    /// megaproject and terraform stages at x3 from station 10 with queued stages keeping their price.
    /// </summary>
    public class StationLadderTests
    {
        private const long T0 = V031.T0;

        private static Game NewGame() { return Game.NewGame(GameConfig.CreateDefault(), 12345, T0); }

        [Fact]
        public void StationReaches15WithPricesAndTimes()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(15, c.StationMaxLevel);
            long[] credits = { 22_090_861, 44_181_722, 88_363_444, 176_726_888, 353_453_776, 706_907_552 };
            long[] alloy = { 1_735, 2_776, 4_442, 7_108, 11_373, 18_197 };
            double[] hours = { 2.0, 2.6, 3.4, 4.5, 5.8, 7.6 };
            for (int level = 10; level <= 15; level++)
            {
                Assert.Equal(credits[level - 10], c.StationUpgradeCredits(level));
                Assert.Equal(alloy[level - 10], c.StationUpgradeAlloy(level));
                Assert.InRange(c.StationUpgradeMs(level) / 3_600_000.0, hours[level - 10] - 0.05, hours[level - 10] + 0.05);
            }
            Assert.Equal(GameConfig.GrowCeil(GameConfig.GrowCeil(60, 1820, 8), 1300, 5) * 1000, c.StationUpgradeMs(15));
        }

        [Fact]
        public void SaleIs2000At10RisingBy200To2800ThenTops4000At15()
        {
            var g = NewGame();
            var expected = new Dictionary<int, int> { { 1, 1000 }, { 9, 1000 }, { 10, 2000 }, { 11, 2200 }, { 12, 2400 }, { 13, 2600 }, { 14, 2800 }, { 15, 4000 } };
            foreach (var e in expected) Assert.Equal(e.Value, g.StationSalePermille(e.Key));
            Assert.Equal(10, g.NextStationSaleLevel());
            g.State.StationLevel = 12;
            Assert.Equal(13, g.NextStationSaleLevel());
            g.State.StationLevel = 15;
            Assert.Equal(0, g.NextStationSaleLevel());
            // A new game has no Expansion and is in the home sector: the sale now is the station's.
            Assert.Equal(4000, g.SalePermilleNow(15));
            Assert.Equal(4000, g.MultiplierNowPermille(MultiplierSource.StationSale));
        }

        [Fact]
        public void MarketPriceMultipliesBeforeDividing()
        {
            var g = NewGame();
            Assert.Equal(2_000, g.MarketPriceAt(Res.Ore, 1));
            Assert.Equal(4_720, g.MarketPriceAt(Res.Ore, 10));    // 2,000 x 1,180 x 2,000 / 10^6
            Assert.Equal(5_856, g.MarketPriceAt(Res.Ore, 12));    // 2,000 x 1,220 x 2,400 / 10^6
            Assert.Equal(51, g.MarketPriceAt(Res.Alloy, 15));     // 10 x 1,280 x 4,000 / 10^6 (dividing first gave 48)
            Assert.Equal(23, g.MarketPriceAt(Res.Alloy, 10));     // 10 x 1,180 x 2,000 / 10^6 = 23.6
            // Outside the bonus ceiling: a market group at its ceiling still doubles at station 10.
            g.Config.BonusCeilingPermille = 100;
            Assert.Equal(2_000L * 1_100 * 2_000 / 1_000_000, g.MarketPriceAt(Res.Ore, 10));
        }

        [Fact]
        public void HarvestersAreNotRaisedByTheStationSale()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Generator, 10));
            var harvester = g.Config.Facilities[FacilityType.Harvester];
            g.State.StationLevel = 9;
            long at9 = g.HarvestRate(harvester, 10);
            g.State.StationLevel = 10;
            long at10 = g.HarvestRate(harvester, 10);
            // Only the market bonus (+2% a level) moves gas, not the x2 sale.
            Assert.Equal(g.Config.Output(harvester, 10) * (1000 + g.MarketBonusPermille(10)) / 1000, at10);
            Assert.True(at10 < at9 * 11 / 10);
            Assert.Equal(1000, g.HarvestGrowthPermille());
        }

        [Fact]
        public void HaulerBaysAt12And15()
        {
            var g = NewGame();
            Assert.Equal(3, g.StationHaulerSlots(10));
            Assert.Equal(3, g.StationHaulerSlots(11));
            Assert.Equal(4, g.StationHaulerSlots(12));
            Assert.Equal(4, g.StationHaulerSlots(14));
            Assert.Equal(5, g.StationHaulerSlots(15));
        }

        [Fact]
        public void Level15AlloyFitsALevel14StationWithDeepStorage()
        {
            var g = NewGame();
            Assert.True(g.Config.StationUpgradeAlloy(15) * Units.Alloy > g.StationCap(Res.Alloy, 14));
            g.FindResearch(5).Status = ResearchStatus.Done;   // Deep Storage
            Assert.Equal(22_500L * Units.Alloy, g.StationCap(Res.Alloy, 14));
            Assert.True(g.Config.StationUpgradeAlloy(15) * Units.Alloy <= g.StationCap(Res.Alloy, 14));
        }

        [Fact]
        public void SinkPricesTripleFromStation10AndQueuedStagesKeepTheirPrice()
        {
            var g = NewGame();
            g.State.StationLevel = 9;
            g.FindResearch(5).Status = ResearchStatus.Done;   // Deep Storage
            g.FindResearch(GameConfig.ResearchTerraforming).Status = ResearchStatus.Done;
            g.State.Credits = 5_000_000_000L * Units.Credits;
            g.State.ResearchData = 50_000_000L * Units.Data;
            g.State.Station.Alloy = g.StationCap(Res.Alloy, 9);
            g = V031.Clone(g);
            Assert.Equal(1000, g.SinkPricePermille());
            Assert.Equal(8_000_000, g.MegaStageCredits(1));
            Assert.Equal(500_000, g.TerraformStageCredits(1));

            int ring = MegaprojectCatalog.OrbitalRing;
            Assert.Equal(Err.Ok, g.StartMegaproject(ring, T0));   // stage 1: 2 h
            Assert.Equal(Err.Ok, g.QueueMegaproject(ring, T0));   // stage 2: 3 h, from 2 h
            Assert.Equal(Err.Ok, g.QueueMegaproject(ring, T0));   // stage 3: from 5 h
            Assert.Equal(2, g.State.BuildQueue.Count);
            Assert.Equal(12_800_000, g.State.BuildQueue[0].Credits);   // stage 2 at x1
            Assert.Equal(20_480_000, g.State.BuildQueue[1].Credits);   // stage 3 at x1
            int stage3 = g.State.BuildQueue[1].Id;

            // The station reaches level 10 (about 2 h) while stage 3 waits.
            g.State.Station.Alloy = g.StationCap(Res.Alloy, 9);
            Assert.Equal(Err.Ok, g.UpgradeStation(T0));
            long end = g.State.StationUpgradeEndMs;
            g.Settle(end + 1000, true);
            Assert.Equal(10, g.StationLevel());
            Assert.Equal(3000, g.SinkPricePermille());
            Assert.Equal(24_000_000, g.MegaStageCredits(1));
            Assert.Equal(38_400_000, g.MegaStageCredits(2));
            Assert.Equal(1_500_000, g.TerraformStageCredits(1));
            Assert.Equal(3_450_000, g.TerraformStageCredits(2));
            // The queued stage keeps its price through a reload and when it starts.
            Assert.Single(g.State.BuildQueue);
            Assert.Equal(stage3, g.State.BuildQueue[0].Id);
            Assert.Equal(20_480_000, g.State.BuildQueue[0].Credits);
            var copy = V031.Clone(g);
            Assert.Equal(20_480_000, copy.State.BuildQueue[0].Credits);
            long credits = g.State.Credits;
            long invested = g.State.Stats.CreditsInvested;
            g.Settle(T0 + 6 * V031.Hour, true);
            Assert.Empty(g.State.BuildQueue);
            Assert.True(g.State.Credits >= credits, "starting the queued stage charged nothing more");
            Assert.Equal(invested + 20_480_000L * Units.Credits, g.State.Stats.CreditsInvested);   // counted at what it paid
            // A stage queued now pays the new price.
            Assert.Equal(Err.Ok, g.QueueMegaproject(ring, T0 + 6 * V031.Hour));
            Assert.Equal(g.MegaStageCredits(4), g.State.BuildQueue[0].Credits);
            Assert.Equal(3 * 32_768_000L, g.State.BuildQueue[0].Credits);
        }

        [Fact]
        public void SettlingAcrossStation10And11IsSplitInvariant()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, 10), (FacilityType.Harvester, 3));
            g.FindResearch(5).Status = ResearchStatus.Done;   // Deep Storage
            g = V031.Clone(g);
            g.State.StationLevel = 9;
            g.State.Station.Alloy = g.StationCap(Res.Alloy, 9);
            g = V031.Clone(g);
            Assert.Equal(Err.Ok, g.UpgradeStation(now));
            long end = g.State.StationUpgradeEndMs + 10 * V031.Minute;
            V031.AssertSplitInvariant(g, end);

            // Once at 10 the price doubles from the tick the job finished; then to 11.
            var at10 = V031.Clone(g);
            at10.Settle(end, true);
            Assert.Equal(10, at10.StationLevel());
            Assert.Equal(4_720, at10.MarketPrice(Res.Ore));
            at10.State.Station.Alloy = at10.StationCap(Res.Alloy, 10);
            Assert.Equal(Err.Ok, at10.UpgradeStation(end));
            V031.AssertSplitInvariant(at10, at10.State.StationUpgradeEndMs + V031.Hour);
        }

        [Fact]
        public void EraPendingAndMarkEraShownBumpsTheRevision()
        {
            var g = NewGame();
            Assert.Equal(0, g.EraPending());
            g.State.StationLevel = 6;
            Assert.Equal(2, g.EraPending());
            g.State.StationLevel = 15;
            Assert.Equal(4, g.EraPending());   // two eras pending: only the highest is shown
            long rev = g.State.Revision;
            g.MarkEraShown(4);
            Assert.Equal(0, g.EraPending());
            Assert.True(g.State.Revision > rev);
            g.State.EraShown = 0;   // a damaged save: the first era never needs a moment
            g.State.StationLevel = 3;
            Assert.Equal(0, g.EraPending());
        }

        [Fact]
        public void NewGameStartsAtEra1Shown()
        {
            var g = NewGame();
            Assert.Equal(1, g.State.EraShown);
            Assert.Equal(1, g.StationEra());
            Assert.Contains("\"EraShown\":1", V031.Dump(g.State));
        }
    }
}
