using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Climb all (v0.31.0, design 2.10): one command buys every affordable Next segment of the
    /// empire (each finished Extractor, Refinery and Gas Harvester, each hauler, and Generators only
    /// where power is short now or once the paid levels are built), cheapest first, skipping what it
    /// cannot pay by then. The quote is exactly what the command buys.
    /// </summary>
    public class ClimbAllTests
    {
        /// <summary>Two level 10 Generators, a level 10 Extractor and Refinery, the starting hauler at level 8 on its ore route.</summary>
        private static Game Empire(long credits, out long now, out Colony colony)
        {
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 10), (FacilityType.Generator, 10),
                                    (FacilityType.Extractor, 10), (FacilityType.Refinery, 10));
            V029.Hauler(g).Level = 8;
            g.State.Credits = credits * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            return V031.Clone(g);
        }

        private static long Segment(Game g, Colony c, int slot) { return g.QuoteFacilityBuy(c.Id, slot, BuyAmount.Next).Credits; }

        [Fact]
        public void ClimbAllBuysEveryAffordableNextTierCheapestFirst()
        {
            long now; Colony colony;
            var probe = Empire(0, out now, out colony);
            long hauler = probe.QuoteHaulerBuy(V029.Hauler(probe).Id, BuyAmount.Next).Credits;
            long extractor = Segment(probe, colony, 2), refinery = Segment(probe, colony, 3);
            Assert.Equal(4_932 + 8_385 + 14_255 + 24_234, hauler);   // 8 -> 12 (Titan Hull)
            Assert.True(hauler < extractor && extractor < refinery);

            // Credits for the hauler and the Extractor, not the Refinery.
            var g = Empire(hauler + extractor + refinery / 2, out now, out colony);
            var quote = g.QuoteClimbAll();
            Assert.Equal(2, quote.Tiers);
            Assert.Equal(hauler + extractor, quote.Credits);
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.ClimbAll(now));
            Assert.Equal(12, V029.Hauler(g).Level);
            Assert.Equal(15, g.FacilityLevelPaid(colony.Id, 2));
            Assert.Equal(10, g.FacilityLevelPaid(colony.Id, 3));
            Assert.Equal(10, g.FacilityLevelPaid(colony.Id, 0));   // Generators with power to spare are left alone
            Assert.Equal(credits - (hauler + extractor) * Units.Credits, g.State.Credits);

            // Plenty: everything climbs one tier.
            g = Empire(1_000_000_000, out now, out colony);
            Assert.Equal(3, g.QuoteClimbAll().Tiers);
            Assert.Equal(Err.Ok, g.ClimbAll(now));
            Assert.Equal(15, g.FacilityLevelPaid(colony.Id, 3));
            Assert.Equal(20, g.QuoteFacilityBuy(colony.Id, 2, BuyAmount.Next).TargetLevel);
        }

        [Fact]
        public void ACheaperTierLaterInTheListIsStillBoughtWhenAnEarlierOneIsNotAffordable()
        {
            long now; Colony colony;
            var probe = Empire(0, out now, out colony);
            long hauler = probe.QuoteHaulerBuy(V029.Hauler(probe).Id, BuyAmount.Next).Credits;
            long extractor = Segment(probe, colony, 2);
            // Enough for the Extractor only after the hauler: cheapest first, then what still fits.
            var g = Empire(extractor, out now, out colony);
            var quote = g.QuoteClimbAll();
            Assert.Equal(1, quote.Tiers);
            Assert.Equal(hauler, quote.Credits);
            Assert.Equal(Err.Ok, g.ClimbAll(now));
            Assert.Equal(12, V029.Hauler(g).Level);
            Assert.Equal(10, g.FacilityLevelPaid(colony.Id, 2));
        }

        [Fact]
        public void ClimbAllSkipsGeneratorsWithPowerToSpare()
        {
            long now; Colony colony;
            var g = Empire(1_000_000_000, out now, out colony);
            Assert.False(g.PowerShortAfterPaid(colony.Id));
            Assert.Equal(Err.Ok, g.ClimbAll(now));
            Assert.Equal(10, g.FacilityLevelPaid(colony.Id, 0));
            Assert.Equal(10, g.FacilityLevelPaid(colony.Id, 1));

            // One Generator against three producers paid to their first ladder breakpoint: short, so
            // its tier is part of the climb.
            var s = V031.WithColony(out now, out colony, (FacilityType.Generator, 10),
                                    (FacilityType.Extractor, 14), (FacilityType.Refinery, 14), (FacilityType.Refinery, 14));
            for (int slot = 1; slot <= 3; slot++) Assert.Equal(Err.Ok, s.UpgradeFacilityTo(colony.Id, slot, 15, now));
            Assert.True(s.PowerShortAfterPaid(colony.Id));
            Assert.Equal(Err.Ok, s.ClimbAll(now));
            Assert.Equal(15, s.FacilityLevelPaid(colony.Id, 0));
        }

        [Fact]
        public void QuoteMatchesWhatClimbAllBuys()
        {
            foreach (long credits in new long[] { 30_000, 1_000_000, 16_000_000, 40_000_000, 80_000_000, 5_000_000_000 })
            {
                long now; Colony colony;
                var g = Empire(credits, out now, out colony);
                var quote = g.QuoteClimbAll();
                long before = g.State.Credits, alloy = g.State.Station.Alloy, invested = g.State.Stats.CreditsInvested;
                string dump = V031.Dump(g.State);
                var err = g.ClimbAll(now);
                if (quote.Tiers == 0)
                {
                    Assert.Equal(Err.InsufficientCredits, err);
                    Assert.Equal(dump, V031.Dump(g.State));
                    continue;
                }
                Assert.Equal(Err.Ok, err);
                Assert.Equal(before - quote.Credits * Units.Credits, g.State.Credits);
                Assert.Equal(alloy - quote.Alloy * Units.Alloy, g.State.Station.Alloy);
                Assert.Equal(invested + quote.Credits * Units.Credits, g.State.Stats.CreditsInvested);
            }
        }

        [Fact]
        public void ClimbAllIsOneCommandAndSplitSafe()
        {
            long now; Colony colony;
            var g = Empire(1_000_000_000, out now, out colony);
            long rev = g.State.Revision;
            Assert.Equal(Err.Ok, g.ClimbAll(now + 500));   // off the tick grid
            Assert.Equal(rev + 1, g.State.Revision);
            V031.AssertSplitInvariant(g, now + 3 * V031.Hour);
            // The same buys as the single commands, in the same order.
            var h = Empire(1_000_000_000, out now, out colony);
            Assert.Equal(Err.Ok, h.UpgradeHaulerTo(V029.Hauler(h).Id, 12, now + 500));
            Assert.Equal(Err.Ok, h.UpgradeFacilityTo(colony.Id, 2, 15, now + 500));
            Assert.Equal(Err.Ok, h.UpgradeFacilityTo(colony.Id, 3, 15, now + 500));
            var a = V031.Clone(g);
            var b = V031.Clone(h);
            a.Settle(now + 3 * V031.Hour, false);
            b.Settle(now + 3 * V031.Hour, false);
            a.State.Revision = b.State.Revision = 0;
            Assert.Equal(V031.Dump(b.State), V031.Dump(a.State));
        }

        [Fact]
        public void NothingToClimbOrNothingAffordableChangesNothing()
        {
            long now; Colony colony;
            var broke = Empire(0, out now, out colony);
            string dump = V031.Dump(broke.State);
            Assert.Equal(0, broke.QuoteClimbAll().Tiers);
            Assert.Equal(Err.InsufficientCredits, broke.ClimbAll(now));
            Assert.Equal(dump, V031.Dump(broke.State));

            var top = V031.WithColony(out now, out colony, (FacilityType.Generator, 25), (FacilityType.Extractor, 25));
            V029.Hauler(top).Level = 12;
            Assert.Equal(Err.NothingToDo, top.ClimbAll(now));
            Assert.Equal(0, top.QuoteClimbAll().Tiers);
        }
    }
}
