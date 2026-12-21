using System;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Breakpoints (v0.29.0): facility levels 5 and 10 double the output of every producer (never
    /// a Depot), and an Extractor (ore) or Refinery (alloy) there also doubles the cargo of every
    /// route from its colony, so both links of the supply line grow together; hauler levels 4 and 8
    /// double a hauler's capacity. All inside the existing level caps.
    /// v0.31.0 extends them on purpose (the ladder past 10): levels 15, 20 and 25 are x1.5 output
    /// (each level between them +10%) and still x2 route cargo, and hauler level 12 (Titan Hull) is
    /// x2 capacity again.
    /// </summary>
    public class BreakpointTests
    {
        private const long T0 = V029.T0;

        private static long Plain(FacilityDef d, int level) { return d.BaseRate * (1000 + (long)d.OutputGrowthPermille * (level - 1)) / 1000; }

        /// <summary>The grown output before the doublings: full growth up to level 5, GrowthAfterFirstBreakpointPermille of it after.</summary>
        private static long Grown(GameConfig c, FacilityDef d, int level)
        {
            if (level <= 5) return Plain(d, level);
            long micro = 1_000_000L + (long)d.OutputGrowthPermille * 1000 * 4 + (long)d.OutputGrowthPermille * c.GrowthAfterFirstBreakpointPermille * (level - 5);
            return d.BaseRate * micro / 1_000_000L;
        }

        private static GameConfig Off()
        {
            var c = GameConfig.CreateDefault();
            c.FacilityBreakpoints = new int[0];
            c.HaulerBreakpoints = new int[0];
            return c;
        }

        [Fact]
        public void ProducersDoubleAtLevelsFiveAndTenAndDepotsNever()
        {
            var c = GameConfig.CreateDefault();
            foreach (var d in c.Facilities.Values)
            {
                bool producer = d.Type != FacilityType.Depot;
                for (int level = 1; level <= Math.Min(10, d.MaxLevel); level++)
                {
                    long factor = !producer || level < 5 ? 1 : level < 10 ? 2 : 4;
                    Assert.Equal((producer ? Grown(c, d, level) : Plain(d, level)) * factor, c.Output(d, level));
                    Assert.Equal(Plain(d, level), Off().Output(d, level));
                }
                // v0.31.0: past 10 each level is +10% of the one before and 15, 20 and 25 are x1.5.
                for (int level = 11; level <= d.MaxLevel; level++)
                    Assert.Equal(c.Output(d, level - 1) * (level % 5 == 0 ? 1500 : 1100) / 1000, c.Output(d, level));
                Assert.Equal(0, c.Output(d, 0));
            }

            var g = Game.NewGame(c, 1, T0);
            foreach (FacilityType type in Enum.GetValues(typeof(FacilityType)))
            {
                bool producer = type != FacilityType.Depot && type != FacilityType.None;
                Assert.Equal(producer, g.IsFacilityBreakpoint(type, 5));
                Assert.Equal(producer, g.IsFacilityBreakpoint(type, 10));
                Assert.False(g.IsFacilityBreakpoint(type, 4));
                Assert.False(g.IsFacilityBreakpoint(type, 11));
                Assert.Equal(producer ? 5 : 0, g.NextFacilityBreakpoint(type, 0));
                Assert.Equal(producer ? 5 : 0, g.NextFacilityBreakpoint(type, 4));
                Assert.Equal(producer ? 10 : 0, g.NextFacilityBreakpoint(type, 5));
                // v0.31.0: past 10 the producers with the ladder (not the Laboratory, capped at 10) go on to 15, 20 and 25.
                bool ladder = producer && type != FacilityType.Laboratory;
                Assert.Equal(ladder ? 15 : 0, g.NextFacilityBreakpoint(type, 10));
                Assert.Equal(ladder ? 20 : 0, g.NextFacilityBreakpoint(type, 15));
                Assert.Equal(ladder ? 25 : 0, g.NextFacilityBreakpoint(type, 20));
                Assert.Equal(0, g.NextFacilityBreakpoint(type, 25));
                foreach (int level in new[] { 15, 20, 25 }) Assert.Equal(ladder, g.IsFacilityBreakpoint(type, level));
                if (producer)
                    foreach (int level in new[] { 5, 10 })
                        Assert.False(StringTable.IsMissing(Strings.BreakpointName(type, level)), type + " " + level);
                if (ladder)
                    foreach (int level in new[] { 15, 20, 25 })
                        Assert.False(StringTable.IsMissing(Strings.BreakpointName(type, level)), type + " " + level);
            }
        }

        [Fact]
        public void HaulersDoubleTheirCapacityAtLevelsFourAndEight()
        {
            var c = GameConfig.CreateDefault();
            for (int level = 1; level <= c.HaulerMaxLevel; level++)
            {
                long plain = c.HaulerBaseCapacity * (1000 + (long)c.HaulerCapacityGrowthPermille * (level - 1)) / 1000;
                long grown = level <= 4 ? plain
                    : c.HaulerBaseCapacity * (1_000_000L + c.HaulerCapacityGrowthPermille * 1000L * 3 + (long)c.HaulerCapacityGrowthPermille * c.GrowthAfterFirstBreakpointPermille * (level - 4)) / 1_000_000L;
                long factor = level < 4 ? 1 : level < 8 ? 2 : level < 12 ? 4 : 8;   // v0.31.0: x2 again at 12
                Assert.Equal(grown * factor, c.HaulerCapacity(level));
                Assert.Equal(plain, Off().HaulerCapacity(level));
            }
            // With the growth after the first breakpoint kept whole (1000) it is the plain formula times the doublings.
            var whole = GameConfig.CreateDefault();
            whole.GrowthAfterFirstBreakpointPermille = 1000;
            Assert.Equal(whole.HaulerBaseCapacity * (1000 + (long)whole.HaulerCapacityGrowthPermille * 7) / 1000 * 4, whole.HaulerCapacity(8));
            var g = Game.NewGame(c, 1, T0);
            Assert.True(g.IsHaulerBreakpoint(4));
            Assert.True(g.IsHaulerBreakpoint(8));
            Assert.False(g.IsHaulerBreakpoint(5));
            Assert.Equal(4, g.NextHaulerBreakpoint(1));
            Assert.Equal(8, g.NextHaulerBreakpoint(4));
            Assert.Equal(12, g.NextHaulerBreakpoint(8));   // v0.31.0: Titan Hull (it was 0: the end of the ladder)
            Assert.Equal(0, g.NextHaulerBreakpoint(12));
            Assert.True(g.IsHaulerBreakpoint(12));
            Assert.Equal(1000, c.HaulerCapacity(12));
            Assert.Equal("Twin Holds", Strings.HaulerBreakpointName(4));
            Assert.False(StringTable.IsMissing(Strings.HaulerBreakpointName(8)));
            Assert.Equal("Titan Hull", Strings.HaulerBreakpointName(12));
        }

        [Fact]
        public void TwinDrillsDoublesBothLinksOfTheSupplyLine()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            var hauler = V029.Hauler(g);
            var extractor = g.FindFacility(colony, 1);
            Assert.Equal(1000, g.RouteCargoPermille(colony.Id, Res.Ore));
            Assert.Equal(1000, g.RouteCargoPermille(colony.Id, Res.Alloy));   // no Refinery
            Assert.Equal(1000, g.RouteCargoPermille(0, Res.Ore));
            long rate = g.Plan.FindRouteByShip(hauler.Id).Rate;

            // To level 4: no change to the route; level 5 (Twin Drills): both doubled.
            g.State.Credits += 100_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 3, now));
            now = extractor.UpgradeEndMs;
            while (extractor.UpgradeEndMs > 0) { now = extractor.UpgradeEndMs; g.Settle(now + 1000, true); }
            Assert.Equal(4, extractor.Level);
            Assert.Equal(rate, g.Plan.FindRouteByShip(hauler.Id).Rate);
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 1, now + 1000));
            long end = extractor.UpgradeEndMs;
            var report = g.Settle(end + 1000, true);
            Assert.Equal(5, extractor.Level);
            // v0.29.0 review: the breakpoint's own line replaces the routine "ready" line, and is listed for the reward sound and flare.
            string line = Strings.F("job.breakpoint.extractor", "Twin Drills", g.BodyName(colony.BodyId));
            Assert.Contains(line, report.Completed);
            Assert.Equal(new[] { line }, report.Breakpoints.ToArray());
            Assert.DoesNotContain(Strings.F("job.facility_ready", Strings.FacilityName(FacilityType.Extractor), 5, g.BodyName(colony.BodyId)), report.Completed);
            Assert.Equal(2000, g.RouteCargoPermille(colony.Id, Res.Ore));
            var def = g.Config.Facilities[FacilityType.Extractor];
            Assert.Equal(Plain(def, 5) * 2, g.Config.Output(def, 5));
            long doubled = g.Plan.FindRouteByShip(hauler.Id).Rate;
            Assert.Equal(g.RouteRate(hauler.Level, Res.Ore, colony.Id, 0), doubled);
            Assert.InRange(doubled, 2 * rate - 2, 2 * rate);   // whole units per trip, over the round trip

            // Deep Bore at level 10: four times the cargo. A Generator breakpoint says only "x2 output".
            extractor.Level = 10;
            Assert.Equal(4000, g.RouteCargoPermille(colony.Id, Res.Ore));
            Assert.Equal("Deep Bore", Strings.BreakpointName(FacilityType.Extractor, 10));
        }

        [Fact]
        public void ARefineryBreakpointDoublesAlloyCargoAndAGeneratorsSaysOutputOnly()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 5 });
            Assert.Equal(2000, g.RouteCargoPermille(colony.Id, Res.Alloy));
            Assert.Equal(1000, g.RouteCargoPermille(colony.Id, Res.Ore));
            // The highest finished one counts: a second Refinery still under construction does not.
            colony.Facilities.Add(new Facility { Slot = 3, Type = FacilityType.Refinery, Level = 0, UpgradeEndMs = now + 1000 });
            Assert.Equal(2000, g.RouteCargoPermille(colony.Id, Res.Alloy));

            var generator = g.FindFacility(colony, 0);
            g.Settle(now + 10_000, true);
            g.State.Credits += 100_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 0, 4, now + 10_000));
            var report = g.Settle(now + 3600_000L, true);
            Assert.Equal(5, generator.Level);
            // Each type says what it doubles: a Generator only its power.
            string line = Strings.F("job.breakpoint.generator", "Twin Cores", g.BodyName(colony.BodyId));
            Assert.Equal("Twin Cores! x2 power on " + g.BodyName(colony.BodyId), line);
            Assert.Contains(line, report.Completed);
            Assert.Contains(line, report.Breakpoints);
            // Levels 2 to 4 still get their routine line, and are not breakpoints.
            Assert.Contains(Strings.F("job.facility_ready", Strings.FacilityName(FacilityType.Generator), 4, g.BodyName(colony.BodyId)), report.Completed);
            Assert.Single(report.Breakpoints);
        }

        [Fact]
        public void WithBreakpointsOffEveryRateIsAsBefore()
        {
            var off = Off();
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(off, out now, out colony, out extractorEnd);
            g.FindFacility(colony, 1).Level = 10;
            g.FindFacility(colony, 1).UpgradeEndMs = 0;
            Assert.Equal(1000, g.RouteCargoPermille(colony.Id, Res.Ore));
            Assert.False(g.IsFacilityBreakpoint(FacilityType.Extractor, 5));
            Assert.Equal(0, g.NextFacilityBreakpoint(FacilityType.Extractor, 1));
            Assert.Equal(0, g.NextHaulerBreakpoint(1));
        }
    }
}
