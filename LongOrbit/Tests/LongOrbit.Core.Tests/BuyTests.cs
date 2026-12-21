using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// x1 / x10 / Max buying (v0.29.0, Game.Buy.cs). A facility still builds one level at a time:
    /// levels paid ahead wait in QueuedLevels and each starts at the exact end of the one before, so
    /// Level and UpgradeEndMs mean what they always did. Hauler levels apply at once.
    /// </summary>
    public class BuyTests
    {
        private const long T0 = V029.T0;

        /// <summary>A launched opening with a finished level 1 Generator and Extractor, plenty of alloy and the given credits.</summary>
        private static Game Ready(long credits, out long now, out Colony colony)
        {
            long extractorEnd;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            g.State.Credits = credits * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            return g;
        }

        private static long SumCredits(Game g, FacilityType type, int from, int to)
        {
            var def = g.Config.Facilities[type];
            long sum = 0;
            for (int t = from + 1; t <= to; t++) sum += g.FacilityCostCredits(def, t);
            return sum;
        }

        [Fact]
        public void X1X10AndMaxQuoteFromTheLastLevelPaidFor()
        {
            long now; Colony colony;
            var g = Ready(10_000_000, out now, out colony);
            var one = g.QuoteFacilityUpgrade(colony.Id, 1, 1);
            Assert.Equal(1, one.Levels);
            Assert.Equal(2, one.TargetLevel);
            Assert.Equal(g.FacilityCostCredits(g.Config.Facilities[FacilityType.Extractor], 2), one.Credits);
            Assert.Equal(g.BuildMs(g.Config.Facilities[FacilityType.Extractor], 2), one.Ms);
            Assert.True(one.Affordable);

            // v0.31.0: the Extractor climbs to 25, so x10 from level 1 is ten whole levels (it was
            // "only 9 are left" below the old cap of 10).
            var ten = g.QuoteFacilityUpgrade(colony.Id, 1, 10);
            Assert.Equal(10, ten.Levels);
            Assert.Equal(11, ten.TargetLevel);
            Assert.Equal(SumCredits(g, FacilityType.Extractor, 1, 11), ten.Credits);
            Assert.True(ten.Affordable);

            // Max buys every level 10M credits pay for, from level 1 up the ladder, and no more.
            var max = g.QuoteFacilityUpgrade(colony.Id, 1, Game.BuyMax);
            Assert.True(max.Affordable);
            Assert.InRange(max.TargetLevel, 11, 24);
            Assert.Equal(max.TargetLevel - 1, max.Levels);
            Assert.Equal(SumCredits(g, FacilityType.Extractor, 1, max.TargetLevel), max.Credits);
            Assert.True(SumCredits(g, FacilityType.Extractor, 1, max.TargetLevel + 1) > 10_000_000);

            // Nothing changes by quoting.
            string before = V029.Dump(g.State);
            g.QuoteFacilityUpgrade(colony.Id, 1, Game.BuyMax);
            g.QuoteHaulerUpgrade(V029.Hauler(g).Id, 10);
            Assert.Equal(before, V029.Dump(g.State));
        }

        [Fact]
        public void X10NeverBuysPartOfItsLevelsAndMaxBuysWhatCanBePaid()
        {
            long now; Colony colony;
            var g = Ready(0, out now, out colony);
            long two = SumCredits(g, FacilityType.Extractor, 1, 3);
            g.State.Credits = two * Units.Credits;

            var ten = g.QuoteFacilityUpgrade(colony.Id, 1, 10);
            Assert.Equal(10, ten.Levels);   // v0.31.0: ten levels are left below the cap of 25 (it was 9 below 10)
            Assert.False(ten.Affordable);
            string before = V029.Dump(g.State);
            Assert.Equal(Err.InsufficientCredits, g.UpgradeLevels(colony.Id, 1, 10, now));
            Assert.Equal(before, V029.Dump(g.State));

            var max = g.QuoteFacilityUpgrade(colony.Id, 1, Game.BuyMax);
            Assert.Equal(2, max.Levels);
            Assert.Equal(3, max.TargetLevel);
            Assert.Equal(two, max.Credits);
            Assert.True(max.Affordable);

            // Max with nothing payable quotes the next level, not affordable, so the button shows its price.
            g.State.Credits = 1 * Units.Credits;
            var none = g.QuoteFacilityUpgrade(colony.Id, 1, Game.BuyMax);
            Assert.Equal(1, none.Levels);
            Assert.Equal(2, none.TargetLevel);
            Assert.False(none.Affordable);
            Assert.Equal(Err.InsufficientCredits, g.UpgradeLevels(colony.Id, 1, Game.BuyMax, now));

            // Short of alloy rather than credits.
            g.State.Credits = 10_000_000L * Units.Credits;
            g.State.Station.Alloy = 0;
            Assert.Equal(Err.InsufficientAlloy, g.UpgradeLevels(colony.Id, 1, 10, now));
        }

        [Fact]
        public void LevelsBoughtAheadEachStartAtTheExactEndOfTheOneBefore()
        {
            long now; Colony colony;
            var g = Ready(10_000_000, out now, out colony);
            var def = g.Config.Facilities[FacilityType.Extractor];
            var f = g.FindFacility(colony, 1);
            var quote = g.QuoteFacilityUpgrade(colony.Id, 1, 3);
            long credits = g.State.Credits, invested = g.State.Stats.CreditsInvested;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 3, now));
            Assert.Equal(credits - quote.Credits * Units.Credits, g.State.Credits);
            Assert.Equal(invested + quote.Credits * Units.Credits, g.State.Stats.CreditsInvested);
            // The first starts now; Level and UpgradeEndMs mean what they always did.
            Assert.Equal(1, f.Level);
            Assert.Equal(now + g.BuildMs(def, 2), f.UpgradeEndMs);
            Assert.Equal(2, f.QueuedLevels);
            // The legacy one-level command still refuses while a level is being built.
            Assert.Equal(Err.Busy, g.Upgrade(colony.Id, 1, now));

            long firstEnd = f.UpgradeEndMs;
            g.Settle(firstEnd, true);
            Assert.Equal(2, f.Level);
            Assert.Equal(1, f.QueuedLevels);
            Assert.Equal(firstEnd + g.BuildMs(def, 3), f.UpgradeEndMs);
            long secondEnd = f.UpgradeEndMs;
            // More can be queued behind a running level: they count from the last level paid for.
            var next = g.QuoteFacilityUpgrade(colony.Id, 1, 1);
            Assert.Equal(5, next.TargetLevel);
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 1, firstEnd));
            Assert.Equal(2, f.QueuedLevels);
            Assert.Equal(secondEnd, f.UpgradeEndMs);

            g.Settle(secondEnd + g.BuildMs(def, 4) + g.BuildMs(def, 5), true);
            Assert.Equal(5, f.Level);
            Assert.Equal(0, f.QueuedLevels);
            Assert.Equal(0, f.UpgradeEndMs);
            Assert.True(g.State.Stats.UpgradesCompleted >= 4);
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 1, secondEnd + 3600_000L));   // the legacy command works again
        }

        [Fact]
        public void LevelsCanBeQueuedBehindTheFirstConstructionAndNeverPastTheMaximum()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            // v0.31.0: the cap is 25 (it was 10), so the credits pay for the whole ladder.
            g.State.Credits = 1_000_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            var f = g.FindFacility(colony, 1);
            Assert.Equal(0, f.Level);   // still being built
            var max = g.QuoteFacilityUpgrade(colony.Id, 1, Game.BuyMax);
            Assert.Equal(24, max.Levels);
            Assert.Equal(25, max.TargetLevel);
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, Game.BuyMax, now));
            Assert.Equal(24, f.QueuedLevels);
            Assert.Equal(extractorEnd, f.UpgradeEndMs);

            var left = g.QuoteFacilityUpgrade(colony.Id, 1, 1);
            Assert.Equal(0, left.Levels);
            Assert.False(left.Affordable);
            Assert.Equal(Err.MaxLevel, g.UpgradeLevels(colony.Id, 1, 1, now));
            Assert.Equal(Err.MaxLevel, g.UpgradeLevels(colony.Id, 1, Game.BuyMax, now));

            g.Settle(now + 30L * 24 * 3600_000, false);
            Assert.Equal(25, f.Level);
            Assert.Equal(0, f.QueuedLevels);
            Assert.Equal(0, f.UpgradeEndMs);
        }

        [Fact]
        public void DemolishingDiscardsLevelsBoughtAheadWithNoRefund()
        {
            long now; Colony colony;
            var g = Ready(10_000_000, out now, out colony);
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 5, now));
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.Demolish(colony.Id, 1, now));
            Assert.Null(g.FindFacility(colony, 1));
            Assert.Equal(credits, g.State.Credits);
        }

        [Fact]
        public void BadRequestsChangeNothing()
        {
            long now; Colony colony;
            var g = Ready(10_000_000, out now, out colony);
            string before = V029.Dump(g.State);
            Assert.Equal(Err.UnknownTarget, g.UpgradeLevels(987654, 1, 1, now));
            Assert.Equal(Err.UnknownTarget, g.UpgradeLevels(colony.Id, 4, 1, now));
            Assert.Equal(Err.InvalidArgument, g.UpgradeLevels(colony.Id, 1, -1, now));
            Assert.Equal(Err.UnknownTarget, g.UpgradeHaulerLevels(987654, 1, now));
            int scout = 0;
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Scout) scout = s.Id;
            Assert.Equal(Err.NotAllowed, g.UpgradeHaulerLevels(scout, 1, now));
            Assert.Equal(Err.InvalidArgument, g.UpgradeHaulerLevels(V029.Hauler(g).Id, -1, now));
            Assert.Equal(0, g.QuoteFacilityUpgrade(987654, 1, 1).Levels);
            Assert.Equal(0, g.QuoteHaulerUpgrade(scout, 1).Levels);
            // Commands settle first; nothing else may have moved.
            g.Settle(now, true);
            Assert.Equal(before, V029.Dump(g.State));
        }

        [Fact]
        public void HaulerLevelsApplyAtOnce()
        {
            long now; Colony colony;
            var g = Ready(0, out now, out colony);
            var ship = V029.Hauler(g);
            long toFour = 0;
            for (int t = 2; t <= 4; t++) toFour += g.Config.HaulerUpgradeCredits(t);
            g.State.Credits = toFour * Units.Credits;
            var max = g.QuoteHaulerUpgrade(ship.Id, Game.BuyMax);
            Assert.Equal(3, max.Levels);
            Assert.Equal(4, max.TargetLevel);
            Assert.Equal(toFour, max.Credits);
            Assert.Equal(0, max.Ms);
            var ten = g.QuoteHaulerUpgrade(ship.Id, 10);
            Assert.Equal(10, ten.Levels);   // v0.31.0: HaulerMaxLevel 12 leaves 11 (it was 8, leaving 7)
            Assert.False(ten.Affordable);
            Assert.Equal(Err.InsufficientCredits, g.UpgradeHaulerLevels(ship.Id, 10, now));

            long rate = g.Plan.FindRouteByShip(ship.Id).Rate;
            Assert.Equal(Err.Ok, g.UpgradeHaulerLevels(ship.Id, Game.BuyMax, now));
            Assert.Equal(4, ship.Level);
            Assert.Equal(0, g.State.Credits);
            Assert.True(g.Plan.FindRouteByShip(ship.Id).Rate > rate * 2);   // level 4 is a breakpoint (Twin Holds)

            g.State.Credits = 10_000_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.UpgradeHaulerLevels(ship.Id, 10, now));
            Assert.Equal(12, ship.Level);   // v0.31.0: x10 from 4 stops at the cap of 12 (Titan Hull)
            Assert.Equal(0, g.QuoteHaulerUpgrade(ship.Id, 1).Levels);
            Assert.Equal(Err.MaxLevel, g.UpgradeHaulerLevels(ship.Id, Game.BuyMax, now));
        }

        [Fact]
        public void QueuedLevelsSurviveASaveAndContinueIdentically()
        {
            long now; Colony colony;
            var g = Ready(10_000_000, out now, out colony);
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 6, now));
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 0, 4, now));
            var copy = V029.Clone(g);
            Assert.Equal(V029.Dump(g.State), V029.Dump(copy.State));
            Assert.Equal(5, copy.FindFacility(copy.FindColony(colony.Id), 1).QueuedLevels);
            g.Settle(now + 2 * 3600_000L, false);
            copy.Settle(now + 2 * 3600_000L, false);
            Assert.Equal(V029.Dump(g.State), V029.Dump(copy.State));
        }
    }
}
