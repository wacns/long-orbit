using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// v0.29.1 "Hands on", BreakpointSites: the breakpoint lines of a settlement report (text only)
    /// map back to the facilities that reached them, so the world can pulse the right site. One
    /// entry per line, in line order; a facility exactly at the breakpoint wins over one already
    /// past it; each facility is used once per call; a line that matches nothing is not found.
    /// </summary>
    public class BreakpointSitesTests
    {
        /// <summary>A game at Power Up on the rocky home world, the Generator (slot 0) and the Extractor (slot 1) still being built.</summary>
        private static Game Start(out Colony colony, out long now)
        {
            long extractorEnd;
            return V029.ToPowerUp(null, out now, out colony, out extractorEnd);
        }

        private static string Line(Game g, Colony colony, FacilityType type, int level)
        {
            return Strings.BreakpointReached(type, level, g.BodyName(colony.BodyId));
        }

        private static void AssertSite(BreakpointSite site, Colony colony, int slot, FacilityType type, int level)
        {
            Assert.True(site.Found);
            Assert.Equal(colony.Id, site.ColonyId);
            Assert.Equal(colony.BodyId, site.BodyId);
            Assert.Equal(slot, site.Slot);
            Assert.Equal(type, site.Type);
            Assert.Equal(level, site.Level);
        }

        [Fact]
        public void AnExtractorAtItsBreakpointResolvesToItsSite()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            g.FindFacility(colony, 1).Level = 5;
            var report = new SettleReport();
            string line = Line(g, colony, FacilityType.Extractor, 5);
            report.Breakpoints.Add(line);

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Single(sites);
            AssertSite(sites[0], colony, 1, FacilityType.Extractor, 5);
            Assert.Equal(line, sites[0].Line);
        }

        [Fact]
        public void ALineThatMatchesNothingIsNotFound()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            g.FindFacility(colony, 1).Level = 5;
            var report = new SettleReport();
            report.Breakpoints.Add("Nothing reached anything");
            // A line for a breakpoint no facility has reached (the Extractor is at 5, not 10).
            report.Breakpoints.Add(Line(g, colony, FacilityType.Extractor, 10));
            // A line for a type that is not built here.
            report.Breakpoints.Add(Line(g, colony, FacilityType.Refinery, 5));

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Equal(3, sites.Count);
            for (int i = 0; i < sites.Count; i++)
            {
                Assert.False(sites[i].Found);
                Assert.Equal(-1, sites[i].ColonyId);
                Assert.Equal(-1, sites[i].BodyId);
                Assert.Equal(-1, sites[i].Slot);
                Assert.Equal(0, sites[i].Level);
                Assert.Equal(report.Breakpoints[i], sites[i].Line);
            }
        }

        [Fact]
        public void TwoIdenticalLinesMapToTwoSitesInSlotOrder()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            g.FindFacility(colony, 1).Level = 5;
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Extractor, Level = 5 });
            var report = new SettleReport();
            string line = Line(g, colony, FacilityType.Extractor, 5);
            report.Breakpoints.Add(line);
            report.Breakpoints.Add(line);

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Equal(2, sites.Count);
            AssertSite(sites[0], colony, 1, FacilityType.Extractor, 5);
            AssertSite(sites[1], colony, 2, FacilityType.Extractor, 5);

            // A third identical line has no facility left to match.
            report.Breakpoints.Add(line);
            sites = BreakpointSites.Resolve(g, report);
            Assert.Equal(3, sites.Count);
            Assert.False(sites[2].Found);
            Assert.Equal(-1, sites[2].Slot);
        }

        [Fact]
        public void AFacilityPastTheBreakpointStillResolvesAtTheBreakpoint()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            // Bought past it in the same settlement: level 6, and the report holds the line for 5.
            g.FindFacility(colony, 1).Level = 6;
            var report = new SettleReport();
            report.Breakpoints.Add(Line(g, colony, FacilityType.Extractor, 5));

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Single(sites);
            AssertSite(sites[0], colony, 1, FacilityType.Extractor, 5);
        }

        [Fact]
        public void AFacilityExactlyAtTheBreakpointWinsOverAnEarlierOnePastIt()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            // Slot 1 comes first in the list and is past Twin Drills; slot 2 has just reached it.
            g.FindFacility(colony, 1).Level = 6;
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Extractor, Level = 5 });
            var report = new SettleReport();
            string line = Line(g, colony, FacilityType.Extractor, 5);
            report.Breakpoints.Add(line);

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Single(sites);
            AssertSite(sites[0], colony, 2, FacilityType.Extractor, 5);

            // A second line for 5 then falls to the one past it.
            report.Breakpoints.Add(line);
            sites = BreakpointSites.Resolve(g, report);
            AssertSite(sites[0], colony, 2, FacilityType.Extractor, 5);
            AssertSite(sites[1], colony, 1, FacilityType.Extractor, 5);
        }

        [Fact]
        public void OutputFollowsLineOrder()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            g.FindFacility(colony, 0).Level = 5;    // Generator: Twin Cores
            g.FindFacility(colony, 1).Level = 10;   // Extractor: Deep Bore
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 5 });
            var report = new SettleReport();
            report.Breakpoints.Add(Line(g, colony, FacilityType.Refinery, 5));
            report.Breakpoints.Add(Line(g, colony, FacilityType.Extractor, 10));
            report.Breakpoints.Add(Line(g, colony, FacilityType.Generator, 5));

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Equal(3, sites.Count);
            AssertSite(sites[0], colony, 2, FacilityType.Refinery, 5);
            AssertSite(sites[1], colony, 1, FacilityType.Extractor, 10);
            AssertSite(sites[2], colony, 0, FacilityType.Generator, 5);
            for (int i = 0; i < sites.Count; i++) Assert.Equal(report.Breakpoints[i], sites[i].Line);
        }

        [Fact]
        public void TheWorldNameTellsColoniesApart()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            g.FindFacility(colony, 1).Level = 5;
            int otherBody = -1;
            foreach (var b in g.GetSystem(0).Layout.Bodies)
                if (b.Id != colony.BodyId && g.BodyName(b.Id) != g.BodyName(colony.BodyId)) { otherBody = b.Id; break; }
            Assert.NotEqual(-1, otherBody);
            int otherId = 1;
            foreach (var c in g.State.Colonies) if (c.Id >= otherId) otherId = c.Id + 1;
            var other = new Colony { Id = otherId, BodyId = otherBody };
            other.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Extractor, Level = 5 });
            g.State.Colonies.Add(other);
            var report = new SettleReport();
            // The later colony's line first: each line goes to the Extractor on its own world.
            report.Breakpoints.Add(Line(g, other, FacilityType.Extractor, 5));
            report.Breakpoints.Add(Line(g, colony, FacilityType.Extractor, 5));

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Equal(2, sites.Count);
            AssertSite(sites[0], other, 0, FacilityType.Extractor, 5);
            AssertSite(sites[1], colony, 1, FacilityType.Extractor, 5);
        }

        [Fact]
        public void BothBreakpointsInOneSettlementResolveToTheSameFacility()
        {
            // Changed on review: a facility is used once per breakpoint level, so when one Extractor
            // passes Twin Drills and Deep Bore in one settlement (a long pause) both lines are found,
            // and both get the full banner and a pulse (Deep Bore is usually the bigger one).
            Colony colony; long now;
            var g = Start(out colony, out now);
            g.FindFacility(colony, 1).Level = 10;
            var report = new SettleReport();
            report.Breakpoints.Add(Line(g, colony, FacilityType.Extractor, 5));
            report.Breakpoints.Add(Line(g, colony, FacilityType.Extractor, 10));

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Equal(2, sites.Count);
            AssertSite(sites[0], colony, 1, FacilityType.Extractor, 5);
            AssertSite(sites[1], colony, 1, FacilityType.Extractor, 10);
            Assert.Equal(report.Breakpoints[1], sites[1].Line);
        }

        [Fact]
        public void ANullOrEmptyReportGivesAnEmptyList()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            var none = BreakpointSites.Resolve(g, null);
            Assert.NotNull(none);
            Assert.Empty(none);
            Assert.Empty(BreakpointSites.Resolve(g, new SettleReport()));
        }

        [Fact]
        public void ALineFromARealSettlementResolvesToTheFacilityThatReachedIt()
        {
            Colony colony; long now;
            var g = Start(out colony, out now);
            var generator = g.FindFacility(colony, 0);
            g.Settle(now + 10_000, true);
            g.State.Credits += 100_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 0, 4, now + 10_000));
            var report = g.Settle(now + 3600_000L, true);
            Assert.Equal(5, generator.Level);
            Assert.Single(report.Breakpoints);

            var sites = BreakpointSites.Resolve(g, report);
            Assert.Single(sites);
            AssertSite(sites[0], colony, 0, FacilityType.Generator, 5);
            // Resolving reads only: the game is unchanged and a second call gives the same answer.
            Assert.Equal(5, generator.Level);
            Assert.Equal(sites[0].Slot, BreakpointSites.Resolve(g, report)[0].Slot);
        }
    }
}
