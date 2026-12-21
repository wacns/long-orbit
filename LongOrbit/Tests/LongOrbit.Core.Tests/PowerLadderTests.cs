using LongOrbit.Core.Tests.Pacing;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Power past 10 (v0.31.0, design 2.2): a producer's draw grows with its ladder (x1.1 a level)
    /// and doubles at each of its breakpoints, so the Generator ladder is a real dependency; the
    /// sheet's warning (PowerAfterPermille) uses the plan's own integer steps.
    /// </summary>
    public class PowerLadderTests
    {
        [Fact]
        public void PowerUpTo10IsUnchanged()
        {
            var c = GameConfig.CreateDefault();
            var v029 = PacingReport.V029Config();
            foreach (var type in c.Facilities.Keys)
                for (int level = 0; level <= 10; level++)
                    Assert.Equal(v029.Power(v029.Facilities[type], level), c.Power(c.Facilities[type], level));
        }

        [Fact]
        public void ConsumerDrawFollowsTheLadderAndDoublesAtBreakpoints()
        {
            var c = GameConfig.CreateDefault();
            var extractor = c.Facilities[FacilityType.Extractor];
            Assert.Equal(13_000, c.Power(extractor, 10));
            Assert.Equal(38_066, c.Power(extractor, 15));
            Assert.Equal(111_460, c.Power(extractor, 20));
            Assert.Equal(326_374, c.Power(extractor, 25));
            Assert.Equal(19_500, c.Power(c.Facilities[FacilityType.Refinery], 10));
            Assert.Equal(57_098, c.Power(c.Facilities[FacilityType.Refinery], 15));
            Assert.Equal(489_554, c.Power(c.Facilities[FacilityType.Refinery], 25));
            Assert.Equal(26_000, c.Power(c.Facilities[FacilityType.Harvester], 10));
            Assert.Equal(652_766, c.Power(c.Facilities[FacilityType.Harvester], 25));
            for (int level = 11; level <= 25; level++)
                Assert.Equal(c.Power(extractor, level - 1) * (c.IsLadderBreakpoint(level) ? 2000 : 1100) / 1000, c.Power(extractor, level));
            // Demand outgrows supply: x25.1 against the Generator's x10.6 from level 10 to 25.
            var generator = c.Facilities[FacilityType.Generator];
            Assert.True(c.Power(extractor, 25) * 10 / c.Power(extractor, 10) > 2 * (c.Output(generator, 25) * 10 / c.Output(generator, 10)));
        }

        [Fact]
        public void GeneratorDrawStaysZero()
        {
            var c = GameConfig.CreateDefault();
            for (int level = 1; level <= 25; level++) Assert.Equal(0, c.Power(c.Facilities[FacilityType.Generator], level));
        }

        [Fact]
        public void PowerAfterPermilleMatchesTheRebuiltPlan()
        {
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Extractor, 14), (FacilityType.Refinery, 14));
            var cp = g.Plan.FindColony(colony.Id);
            int before = cp.PowerPermille;
            Assert.Equal(before, g.PowerAfterPermille(colony.Id, 1, 14));   // nothing changes: the plan's own value
            for (int target = 15; target <= 20; target++)
            {
                int predicted = g.PowerAfterPermille(colony.Id, 1, target);
                var copy = V031.Clone(g);
                Assert.Equal(Err.Ok, copy.UpgradeFacilityTo(colony.Id, 1, target, now));
                copy.Settle(now + 3 * V031.Hour, true);
                Assert.Equal(target, copy.FindFacility(copy.FindColony(colony.Id), 1).Level);
                Assert.Equal(predicted, copy.Plan.FindColony(colony.Id).PowerPermille);
            }
            // A Generator level the other way round.
            int withGenerator = g.PowerAfterPermille(colony.Id, 0, 15);
            var gen = V031.Clone(g);
            Assert.Equal(Err.Ok, gen.UpgradeFacilityTo(colony.Id, 0, 15, now));
            gen.Settle(now + 3 * V031.Hour, true);
            Assert.Equal(withGenerator, gen.Plan.FindColony(colony.Id).PowerPermille);
            // Quoting changes nothing.
            string dump = V031.Dump(g.State);
            g.PowerAfterPermille(colony.Id, 1, 25);
            g.PowerShortAfterPaid(colony.Id);
            Assert.Equal(dump, V031.Dump(g.State));
            Assert.Equal(1000, g.PowerAfterPermille(987654, 0, 3));
        }

        [Fact]
        public void AnUnpoweredBreakpointSlowsTheColonyAndAGeneratorTierRestoresIt()
        {
            // One level 10 Generator (88,500 x the world's 90% sun) against three level 14 producers
            // (76,131 draw): just enough power, until the producers reach their first ladder breakpoint.
            long now; Colony colony;
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10),
                                    (FacilityType.Extractor, 14), (FacilityType.Refinery, 14), (FacilityType.Refinery, 14));
            Assert.Equal(1000, g.Plan.FindColony(colony.Id).PowerPermille);
            Assert.False(g.PowerShortAfterPaid(colony.Id));

            // Every producer to its first ladder breakpoint (x2 draw each): the warning shows before the buy.
            Assert.True(g.PowerAfterPermille(colony.Id, 1, 15) < 1000, "the first one already slows the colony");
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 1, 15, now));
            Assert.True(g.PowerShortAfterPaid(colony.Id), "paid levels that outrun the Generator read as short before they finish");
            Assert.Equal(1000, g.Plan.FindColony(colony.Id).PowerPermille);   // not yet: nothing has finished
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 2, 15, now));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 3, 15, now));
            int predicted = g.PowerAfterPermille(colony.Id, 3, 15);
            now += 3 * V031.Hour;
            g.Settle(now, true);
            int slowed = g.Plan.FindColony(colony.Id).PowerPermille;
            Assert.True(slowed < 600, "power " + slowed);
            Assert.Equal(predicted, slowed);
            Assert.True(g.PowerShortAfterPaid(colony.Id));

            // A Generator tier (Fusion Spire) restores it.
            Assert.Equal(1000, g.PowerAfterPermille(colony.Id, 0, 15));
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 0, 15, now));
            Assert.True(g.PowerShortAfterPaid(colony.Id));   // short now, though the paid tier will cover it
            g.Settle(now + 3 * V031.Hour, true);
            Assert.Equal(1000, g.Plan.FindColony(colony.Id).PowerPermille);
            Assert.False(g.PowerShortAfterPaid(colony.Id));
        }
    }
}
