using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Expansions (v0.31.0, design 2.7): once every megaproject is complete, each 6-hour Expansion
    /// raises every ore and alloy sale and gas by 4%, costs 1.3x the one before, runs one at a time
    /// on its own job and stops at 25 (x2.0).
    /// </summary>
    public class ExpansionTests
    {
        /// <summary>A colony with an Extractor route and a Gas Harvester, every megaproject complete, credits for the lot.</summary>
        internal static Game Open(out long now, out Colony colony, bool complete = true)
        {
            var g = V031.WithColony(out now, out colony, (FacilityType.Generator, 15), (FacilityType.Extractor, 10), (FacilityType.Harvester, 5));
            g.State.Credits = 1_000_000_000_000L * Units.Credits;
            g.State.Megaprojects.Clear();
            foreach (var def in g.Config.Megaprojects)
                g.State.Megaprojects.Add(new MegaprojectState { Id = def.Id, Stages = complete ? def.StageCount : def.StageCount - 1 });
            g = V031.Clone(g);
            colony = g.FindColony(colony.Id);
            return g;
        }

        [Fact]
        public void ExpansionsOpenOnlyWhenEveryMegaprojectIsComplete()
        {
            long now; Colony colony;
            var g = Open(out now, out colony, false);
            Assert.False(g.ExpansionsOpen());
            string before = V031.Dump(g.State);
            Assert.Equal(Err.PrerequisiteMissing, g.StartExpansion(now));
            Assert.Equal(before, V031.Dump(g.State));
            g.State.Megaprojects[0].Stages = g.Config.Megaprojects[0].StageCount;
            Assert.False(g.ExpansionsOpen());   // one project still open
            g = Open(out now, out colony);
            Assert.True(g.ExpansionsOpen());
            // Off: never open.
            g.Config.ExpansionBaseCredits = 0;
            Assert.False(g.ExpansionsOpen());
        }

        [Fact]
        public void PricesGrow1300AndEachAdds40PermilleToEverySaleAndGas()
        {
            long now; Colony colony;
            var g = Open(out now, out colony);
            long[] prices = { 2_000_000_000, 2_600_000_000, 3_380_000_000, 4_394_000_000, 5_712_200_000 };
            for (int i = 0; i < prices.Length; i++)
            {
                g.State.ExpansionsDone = i;
                Assert.Equal(prices[i], g.ExpansionCredits());
            }
            g.State.ExpansionsDone = 9;
            Assert.InRange(g.ExpansionCredits(), 21_000_000_000, 21_300_000_000);   // the 10th
            g.State.ExpansionsDone = 0;

            var harvester = g.Config.Facilities[FacilityType.Harvester];
            long ore = g.MarketPrice(Res.Ore), gas = g.HarvestRate(harvester, 5);
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.StartExpansion(now));
            Assert.Equal(credits - 2_000_000_000L * Units.Credits, g.State.Credits);
            Assert.True(g.ExpansionRunning());
            Assert.Equal(now + 21_600_000, g.State.ExpansionEndMs);
            Assert.Equal(ore, g.MarketPrice(Res.Ore));   // nothing until it finishes
            var report = g.Settle(now + 21_600_000, true);
            Assert.Equal(1, g.State.ExpansionsDone);
            Assert.False(g.ExpansionRunning());
            Assert.Equal(1040, g.ExpansionPermilleNow());
            Assert.Equal(1040, g.MultiplierNowPermille(MultiplierSource.Expansions));
            Assert.Equal(ore * 1040 / 1000, g.MarketPrice(Res.Ore));
            Assert.Equal(gas * 1040 / 1000, g.HarvestRate(harvester, 5));
            Assert.Contains(Strings.F("job.expansion_done", 1, 4), report.Completed);
            Assert.Equal(1040, g.SalePermilleNow(g.StationLevel()));
        }

        [Fact]
        public void OneAtATimeAndAtMost25()
        {
            long now; Colony colony;
            var g = Open(out now, out colony);
            Assert.Equal(Err.Ok, g.StartExpansion(now));
            string before = V031.Dump(g.State);
            Assert.Equal(Err.Busy, g.StartExpansion(now));
            Assert.Equal(before, V031.Dump(g.State));
            g.State.ExpansionEndMs = 0;
            g.State.ExpansionsDone = 25;
            Assert.Equal(Err.MaxLevel, g.StartExpansion(now));
            Assert.Equal(2000, g.ExpansionPermilleNow());
            g.State.ExpansionsDone = 30;   // a damaged save never goes past the cap
            Assert.Equal(2000, g.ExpansionPermilleNow());
            g.State.ExpansionsDone = 3;
            g.State.Credits = 1;
            Assert.Equal(Err.InsufficientCredits, g.StartExpansion(now));
        }

        [Fact]
        public void AnExpansionFinishingMidAbsenceIsSplitInvariant()
        {
            long now; Colony colony;
            var g = Open(out now, out colony);
            Assert.Equal(Err.Ok, g.StartExpansion(now + 1_500));   // off the tick grid
            V031.AssertSplitInvariant(g, now + 9 * V031.Hour);
            V031.AssertSplitInvariant(g, now + 9 * V031.Hour, true);
            // The job is in the fingerprint the HUD watches.
            var copy = V031.Clone(g);
            long sig = copy.JobSignature();
            copy.Settle(copy.State.ExpansionEndMs + 1000, true);
            Assert.NotEqual(sig, copy.JobSignature());
        }

        [Fact]
        public void ExpansionsNeverExceedTheirBudgetRow()
        {
            long now; Colony colony;
            var g = Open(out now, out colony);
            var row = MultiplierBudget.Find(MultiplierSource.Expansions);
            for (int done = 0; done <= 30; done++)
            {
                g.State.ExpansionsDone = done;
                Assert.True(g.MultiplierNowPermille(MultiplierSource.Expansions) <= row.MaxPermille);
            }
            Assert.Equal(row.MaxPermille, 1000 + g.Config.ExpansionPermille * g.Config.ExpansionMax);
        }
    }
}
