using LongOrbit.Client;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The HUD's buy amounts after the v0.29.0 review (Game.Buy.cs): x1, Next (every level to the
    /// next breakpoint, all or nothing) and Max (as many as can be paid, never past the next
    /// breakpoint); buys to an exact target level, so a button never buys more than it showed; the
    /// gain of a level in percent; and the opening's waiting hauler as the Next strip and the guide
    /// see it, up to the Autopilot.
    /// </summary>
    public class BuyAmountTests
    {
        private static GuideUi Ui(GuideTab tab = GuideTab.Map)
        {
            return new GuideUi { Tab = tab, ViewSystem = 0, SelectedBody = -1, FocusedBody = -1, SelectedSlot = -1, SelectedStar = -1, RouteShip = -1 };
        }

        /// <summary>The opening with the Extractor (slot 1) finished at level 1 and the hauler launched.</summary>
        private static Game Launched(out long now, out Colony colony)
        {
            long extractorEnd;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            return g;
        }

        [Fact]
        public void NextStopsAtTheBreakpointAndMaxNeverPassesIt()
        {
            long now; Colony colony;
            var g = Launched(out now, out colony);
            g.State.Credits = 10_000_000L * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;

            var one = g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.One);
            Assert.Equal(1, one.Levels);
            Assert.Equal(2, one.TargetLevel);
            var next = g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.Next);
            Assert.Equal(4, next.Levels);
            Assert.Equal(5, next.TargetLevel);
            Assert.Equal(g.QuoteFacilityUpgrade(colony.Id, 1, 4).Credits, next.Credits);
            var max = g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.Max);
            Assert.Equal(5, max.TargetLevel);   // plenty of credits, but never past Twin Drills
            Assert.True(max.Affordable);

            // With credits for two levels only: Max buys those two, Next waits for all four.
            g.State.Credits = g.QuoteFacilityUpgrade(colony.Id, 1, 2).Credits * Units.Credits;
            Assert.Equal(3, g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.Max).TargetLevel);
            Assert.False(g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.Next).Affordable);
            Assert.Equal(Err.InsufficientCredits, g.UpgradeFacilityTo(colony.Id, 1, 5, now));

            // Past Twin Drills the next stop is Deep Bore at level 10, counted from the level paid for.
            g.State.Credits = 10_000_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 1, 5, now));
            Assert.Equal(5, g.FacilityLevelPaid(colony.Id, 1));
            next = g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.Next);
            Assert.Equal(10, next.TargetLevel);
            Assert.Equal(5, next.Levels);
            Assert.Equal(6, g.QuoteFacilityBuy(colony.Id, 1, BuyAmount.One).TargetLevel);
        }

        [Fact]
        public void ABuyToATargetBuysExactlyThatLevel()
        {
            long now; Colony colony;
            var g = Launched(out now, out colony);
            g.State.Credits = 10_000_000L * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            var q = g.QuoteFacilityUpgrade(colony.Id, 1, 2);
            long before = g.State.Credits;
            // The Max button shows two levels; whatever is affordable by the tap, it buys those two.
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 1, 3, now));
            Assert.Equal(3, g.FacilityLevelPaid(colony.Id, 1));
            Assert.Equal(before - q.Credits * Units.Credits, g.State.Credits);
            Assert.Equal(Err.NothingToDo, g.UpgradeFacilityTo(colony.Id, 1, 3, now));
            Assert.Equal(Err.NothingToDo, g.UpgradeFacilityTo(colony.Id, 1, 2, now));
            var def = g.Config.Facilities[FacilityType.Extractor];
            Assert.Equal(Err.MaxLevel, g.UpgradeFacilityTo(colony.Id, 1, def.MaxLevel + 1, now));
            Assert.Equal(Err.UnknownTarget, g.UpgradeFacilityTo(colony.Id, 7, 3, now));
            Assert.Equal(3, g.FacilityLevelPaid(colony.Id, 1));
            Assert.Equal(-1, g.FacilityLevelPaid(colony.Id, 7));

            // Haulers: Next to Twin Holds at level 4, then Max up to Bulk Freighter at 8.
            var hauler = V029.Hauler(g);
            Assert.Equal(4, g.QuoteHaulerBuy(hauler.Id, BuyAmount.Next).TargetLevel);
            Assert.Equal(4, g.QuoteHaulerBuy(hauler.Id, BuyAmount.Max).TargetLevel);
            Assert.Equal(Err.Ok, g.UpgradeHaulerTo(hauler.Id, 4, now));
            Assert.Equal(4, hauler.Level);
            Assert.Equal(Err.NothingToDo, g.UpgradeHaulerTo(hauler.Id, 4, now));
            Assert.Equal(8, g.QuoteHaulerBuy(hauler.Id, BuyAmount.Max).TargetLevel);
            Assert.Equal(Err.MaxLevel, g.UpgradeHaulerTo(hauler.Id, g.Config.HaulerMaxLevel + 1, now));
            Assert.Equal(Err.Ok, g.UpgradeHaulerTo(hauler.Id, 8, now));
            // v0.31.0: past Bulk Freighter the ladder goes on to Titan Hull at 12 (it ended at 8).
            Assert.Equal(12, g.QuoteHaulerBuy(hauler.Id, BuyAmount.Next).TargetLevel);
            Assert.Equal(Err.Ok, g.UpgradeHaulerTo(hauler.Id, 12, now));
            Assert.Equal(0, g.QuoteHaulerBuy(hauler.Id, BuyAmount.Next).Levels);   // nothing left to buy
        }

        [Fact]
        public void TheGainOfALevelIsInWholePercent()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, V029.T0);
            var def = g.Config.Facilities[FacilityType.Extractor];
            long a = g.Config.Output(def, 5), b = g.Config.Output(def, 6);
            Assert.Equal((int)(((b - a) * 100 + a / 2) / a), g.FacilityGainPercent(FacilityType.Extractor, 5, 6));
            Assert.InRange(g.FacilityGainPercent(FacilityType.Extractor, 5, 6), 1, 4);      // past Twin Drills: a small step
            Assert.True(g.FacilityGainPercent(FacilityType.Extractor, 4, 5) >= 100);      // Twin Drills itself
            Assert.Equal(0, g.FacilityGainPercent(FacilityType.Extractor, 0, 1));
            Assert.Equal(0, g.FacilityGainPercent(FacilityType.Extractor, 3, 3));
            Assert.True(g.HaulerGainPercent(3, 4) >= 100);
            Assert.Equal(0, g.HaulerGainPercent(4, 4));
        }

        [Fact]
        public void TheWaitingHaulerIsLaunchedInTheNextStripTheGuideAndTheAutopilot()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));   // Power Up
            var waiting = g.LaunchableHauler();
            Assert.NotNull(waiting);

            // The strip's Now names the launch, as the guide does; neither speaks of a route.
            var set = NextGoals.Pick(g);
            Assert.Equal(Strings.T("next.goal.launch"), set.Now.Title);
            Assert.Equal("hauler-launch-1", Guide.Next(g, Ui(GuideTab.Fleet)).Button);
            NextGoal routeGoal = null;
            foreach (var goal in NextGoals.All(g, IncomeView.Measure(g), null))
                if (goal.Kind == NextGoalKind.HaulerRoute) routeGoal = goal;
            Assert.NotNull(routeGoal);
            Assert.Equal(waiting.Id, routeGoal.ShipId);
            Assert.Equal(Strings.T("next.goal.launch"), routeGoal.Title);

            // Nobody launches: the Autopilot does, with its plain line, and the goal is done.
            var report = g.Settle(g.AutopilotAtMs + 1000, true);
            Assert.Contains(Strings.F("job.autopilot_launched", g.BodyName(colony.BodyId)), report.Completed);
            Assert.Null(g.LaunchableHauler());
            Assert.True(NextGoals.IsDone(g, routeGoal));
        }

        [Fact]
        public void TheNextStripOffersTheBreakpointWithItsWholePrice()
        {
            long now; Colony colony;
            var g = Launched(out now, out colony);
            now += 300_000;
            g.Settle(now, true);
            NextGoal twin = null;
            foreach (var goal in NextGoals.All(g, IncomeView.Measure(g), null))
                if (goal.Kind == NextGoalKind.Upgrade && goal.Facility == FacilityType.Extractor && goal.Level == 5) twin = goal;
            Assert.NotNull(twin);
            Assert.Equal(Strings.F("next.goal.breakpoint", "Twin Drills", Strings.FacilityName(FacilityType.Extractor), 5), twin.Title);
            Assert.Equal(g.QuoteFacilityUpgrade(colony.Id, 1, 4).Credits, twin.Credits);
            Assert.False(NextGoals.IsDone(g, twin));
            g.State.Credits = 10_000_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 1, 5, now));
            Assert.True(NextGoals.IsDone(g, twin));   // paid for, with levels still queued
            g.Settle(now + 3600_000L, true);
            Assert.True(NextGoals.IsDone(g, twin));
        }
    }
}
