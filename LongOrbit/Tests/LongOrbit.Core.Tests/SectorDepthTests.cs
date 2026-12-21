using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Deep-space trade (v0.31.0, audit 7): every sale (and gas) grows by SectorDepthPermille for
    /// each sector reached past the free ones (0-based sectors 0-2 add nothing), with no designed
    /// cap but an overflow guard. It is derived from the open systems (no save field), changes only
    /// when a jump is claimed (a command), and reads 1000 while a Refit is due.
    /// </summary>
    public class SectorDepthTests
    {
        /// <summary>The designed value (audit 7). v0.31.0 ships the factor off (GameConfig 1000, docs/BALANCE.md), so these tests switch it on.</summary>
        internal const int Designed = 1080;

        private static void Open(Game g, int sector) { g.State.Systems.Add(new SystemState { Index = sector * GalaxyGenerator.SectorSize + 1 }); }

        [Fact]
        public void SectorDepthCompoundsPerSector()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, 10), (FacilityType.Harvester, 5));
            g.Config.SectorDepthPermille = Designed;
            var harvester = g.Config.Facilities[FacilityType.Harvester];
            long ore = g.MarketPrice(Res.Ore), alloy = g.MarketPriceAt(Res.Alloy, 10), gas = g.HarvestRate(harvester, 5);
            Assert.Equal(1000, g.SectorDepthPermilleNow());
            long[] expected = { 1000, 1000, 1000, 1080, 1167, 1261, 1362, 1471, 1589 };   // x1.08 a sector from sector 3, rounded up each step
            for (int sector = 0; sector < expected.Length; sector++)
            {
                if (sector > 0) Open(g, sector);
                Assert.Equal(sector, g.DeepestSector());
                Assert.Equal(expected[sector], g.SectorDepthPermilleNow());
                Assert.Equal(GameConfig.GrowCeil(1000, 1080, System.Math.Max(0, sector - 2)), g.SectorDepthPermilleNow());
                Assert.Equal((int)expected[sector], g.MultiplierNowPermille(MultiplierSource.SectorDepth));
            }
            // Every sale and gas, multiplied before dividing; not the bonus group.
            long depth = g.SectorDepthPermilleNow();
            Assert.Equal(2_000L * (1000 + g.MarketBonusPermille(g.StationLevel())) * depth / 1_000_000, g.MarketPrice(Res.Ore));
            Assert.Equal(10L * (1000 + g.MarketBonusPermille(10)) * 2000 * depth / 1_000_000_000, g.MarketPriceAt(Res.Alloy, 10));
            Assert.True(g.MarketPrice(Res.Ore) > ore * 3 / 2);
            Assert.True(g.MarketPriceAt(Res.Alloy, 10) > alloy * 3 / 2);
            Assert.Equal(g.Config.Output(harvester, 5) * (1000 + g.MarketBonusPermille(g.StationLevel())) / 1000 * depth / 1000, g.HarvestRate(harvester, 5));
            Assert.True(gas < g.HarvestRate(harvester, 5));
            // The plan reads it when it is rebuilt (a reload here; the jump's claim in play).
            var rebuilt = V031.Clone(g);
            Assert.Equal(g.MarketPrice(Res.Ore), rebuilt.Plan.FindRouteByShip(V029.Hauler(rebuilt).Id).BasePrice);
            // Off.
            g.Config.SectorDepthPermille = 1000;
            Assert.Equal(1000, g.SectorDepthPermilleNow());
        }

        [Fact]
        public void SectorDepthReadsBaseDuringRefit()
        {
            var g = V031.Loaded("save_v0.30.0_late.json");
            g.Config.SectorDepthPermille = Designed;
            Assert.True(g.RefitDue);
            Assert.Equal(9, g.DeepestSector());
            Assert.Equal(1000, g.SectorDepthPermilleNow());
            Assert.Equal(1000, g.HarvestGrowthPermille());
            g.CompleteRefit();
            Assert.Equal(GameConfig.GrowCeil(1000, 1080, 7), g.SectorDepthPermilleNow());
            Assert.Equal(2000L * g.SectorDepthPermilleNow() / 1000, g.SalePermilleNow(10));
        }

        [Fact]
        public void AJumpIntoANewSectorArrivingDuringAnAbsenceIsSplitInvariantAndCountsWhenClaimed()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, 10), (FacilityType.Harvester, 5));
            g.Config.SectorDepthPermille = Designed;
            Open(g, 2);
            g = V031.Clone(g);
            Assert.Equal(1000, g.SectorDepthPermilleNow());
            int scout = g.IdleScout().Id;
            int target = 3 * GalaxyGenerator.SectorSize;
            g.State.Missions.Add(new Mission
            {
                Id = g.State.NextId++, ShipId = scout, Kind = MissionKind.Jump, TargetSystem = target, TargetBodyId = -1,
                StartMs = now, EndMs = now + V031.Hour + 500, State = MissionState.Traveling,
            });
            long end = now + 5 * V031.Hour;
            V031.AssertSplitInvariant(g, end);
            V031.AssertSplitInvariant(g, end, true);
            // Arriving changes nothing; claiming the jump opens sector 3 and the sale rises from then.
            var copy = V031.Clone(g);
            copy.Settle(end, true);
            long ore = copy.MarketPrice(Res.Ore);
            Assert.Equal(1000, copy.SectorDepthPermilleNow());
            var mission = copy.FindMissionForSystem(target);
            Assert.Equal(MissionState.Arrived, mission.State);
            Assert.Equal(Err.Ok, copy.ClaimMission(mission.Id, end));
            Assert.Equal(3, copy.DeepestSector());
            Assert.Equal(1080, copy.SectorDepthPermilleNow());
            Assert.Equal(ore * 1080 / 1000, copy.MarketPrice(Res.Ore));
            Assert.Equal(copy.MarketPrice(Res.Ore), copy.Plan.FindRouteByShip(V029.Hauler(copy).Id).BasePrice);
            // And settling on from there is split-invariant too.
            V031.AssertSplitInvariant(copy, end + 3 * V031.Hour);
        }
    }
}
