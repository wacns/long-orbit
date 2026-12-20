using System;
using System.Collections.Generic;
using LongOrbit.Client;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The Next strip's goals (Core/NextGoals.cs, v0.28.0). The next.* texts come from part hud's
    /// string table and may be missing in this branch, so these checks read kinds, targets, prices,
    /// ETAs and the Ready flag, never the English text.
    /// </summary>
    public class NextGoalsTests
    {
        private const long T0 = 1_800_000_000_000;

        private static readonly Predicate<string> NoResearchTab = id => id != NextGoals.TabResearch;

        private static void AllFilled(NextGoalSet set)
        {
            Assert.NotNull(set);
            foreach (var goal in new[] { set.Now, set.Soon, set.Horizon })
            {
                Assert.NotNull(goal);
                Assert.False(string.IsNullOrEmpty(goal.Title), "a slot has no title: " + goal);
            }
            Assert.NotEqual(set.Now.Key, set.Soon.Key);
            Assert.NotEqual(set.Soon.Key, set.Horizon.Key);
        }

        /// <summary>The game moved into the endless commissions (the authored contracts all claimed), with its commission snapshot taken.</summary>
        private static Game IntoCommissions(Game g)
        {
            g.State.ContractIndex = g.Config.Contracts.Count;
            g = Game.FromState(g.Config, g.State);
            Assert.True(g.InCommissions);
            return g;
        }

        [Fact]
        public void AFreshGameGivesANowASoonAndAHorizon()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            var set = NextGoals.Pick(g);
            AllFilled(set);
            // Now: the first contract, which the guide also works on.
            Assert.Equal(NextGoalKind.Contract, set.Now.Kind);
            Assert.Equal(0, set.Now.Level);
            Assert.False(set.Now.Ready);
            // Soon: the free survey the scout can fly at once.
            Assert.Equal(NextGoalKind.Survey, set.Soon.Kind);
            Assert.True(set.Soon.Ready);
            Assert.Equal(0, set.Soon.EtaSeconds);
            Assert.False(g.FindBody(set.Soon.BodyId).Surveyed);
            // Horizon: the Jump Drive, with its own data price.
            Assert.Equal(NextGoalKind.JumpDrive, set.Horizon.Kind);
            Assert.Equal(GameConfig.ResearchJumpDrive, set.Horizon.ResearchId);
            Assert.Equal(g.Config.FindResearch(GameConfig.ResearchJumpDrive).CostData, set.Horizon.Data);
            Assert.Equal(NextGoals.TabResearch, set.Horizon.Tab);
        }

        [Fact]
        public void DuringTheGuidedContractsNowIsTheContractTheGuideWorksOn()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithExtractor(out now, out colony);
            var ui = new GuideUi { Tab = GuideTab.Map, ViewSystem = 0, SelectedBody = -1, FocusedBody = -1, SelectedSlot = -1, SelectedStar = -1, RouteShip = -1 };
            for (int step = 0; step < 4 && g.State.ContractIndex < Guide.GuidedContracts; step++)
            {
                var set = NextGoals.Pick(g);
                AllFilled(set);
                Assert.Equal(NextGoalKind.Contract, set.Now.Kind);
                Assert.Equal(g.State.ContractIndex, set.Now.Level);
                Assert.Equal(g.ContractReady(), set.Now.Ready);
                var guide = Guide.Next(g, ui);
                Assert.False(guide.Kind == GuideKind.None && guide.Hint == null, "the guide went silent at contract " + g.State.ContractIndex);
                if (g.ContractReady())
                {
                    // Both point at the claim: the guide's button, and Now's Ready.
                    Assert.Equal("contract-claim", guide.Button);
                    Assert.True(set.Now.Ready);
                    Assert.Equal(Err.Ok, g.ClaimContract(now));
                    Assert.True(NextGoals.IsDone(g, set.Now));
                }
                else
                {
                    if (g.FindRouteByShip(IncomeViewTests.FirstHauler(g)) == null)
                        Assert.Equal(Err.Ok, g.AssignRoute(IncomeViewTests.FirstHauler(g), colony.Id, 0, Res.Ore, now));
                    now += 60_000; g.Settle(now, true);
                }
            }
        }

        [Fact]
        public void TheGuidedContractCountMatchesTheGuide()
        {
            Assert.Equal(Guide.GuidedContracts, NextGoals.GuidedContracts);
        }

        [Fact]
        public void AfterTheGuidedContractsNowIsAnAction()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithFirstRoute(out now, out colony);
            g.State.Credits = 10_000L * Units.Credits;
            g.State.ContractIndex = NextGoals.GuidedContracts;
            Assert.False(g.InCommissions);
            var set = NextGoals.Pick(g);
            AllFilled(set);
            Assert.NotEqual(NextGoalKind.Contract, set.Now.Kind);
            Assert.NotEqual(NextGoalKind.None, set.Now.Kind);
            Assert.Equal(NextGoalKind.Hauler, set.Now.Kind);
        }

        [Fact]
        public void AHaulerCappedRouteProposesAnotherHauler()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithFirstRoute(out now, out colony);
            g.State.Credits = 10_000L * Units.Credits;
            Assert.Equal(LimitReason.HaulerCapacity, g.Plan.FindRouteByShip(IncomeViewTests.FirstHauler(g)).Limit);

            // Still in the authored contracts: Now is the contract, Soon the hauler.
            var set = NextGoals.Pick(g);
            AllFilled(set);
            Assert.Equal(NextGoalKind.Hauler, set.Soon.Kind);
            Assert.Equal(NextGoals.TabFleet, set.Soon.Tab);
            Assert.Equal(g.Config.HaulerBuyCredits(g.CountHaulers()), set.Soon.Credits);
            Assert.True(set.Soon.Ready);

            // In the commissions the hauler is the quick action.
            var c = IntoCommissions(g);
            var later = NextGoals.Pick(c);
            AllFilled(later);
            Assert.Equal(NextGoalKind.Hauler, later.Now.Kind);

            // Bought: done, and the slot moves on to something else.
            var hauler = later.Now;
            Assert.False(NextGoals.IsDone(c, hauler));
            Assert.Equal(Err.Ok, c.BuyHauler(now));
            Assert.True(NextGoals.IsDone(c, hauler));
            Assert.NotEqual(hauler.Key, NextGoals.Pick(c).Now.Key);
        }

        [Fact]
        public void AnIdleHaulerIsPutOnARouteFirst()
        {
            long now; Colony colony;
            var g = IntoCommissions(IncomeViewTests.WithExtractor(out now, out colony));
            var set = NextGoals.Pick(g);
            Assert.Equal(NextGoalKind.HaulerRoute, set.Now.Kind);
            Assert.True(set.Now.Ready);
            Assert.Equal(IncomeViewTests.FirstHauler(g), set.Now.ShipId);
            Assert.Equal(Err.Ok, g.AssignRoute(set.Now.ShipId, g.State.Colonies[0].Id, 0, Res.Ore, now));
            Assert.True(NextGoals.IsDone(g, set.Now));
        }

        [Fact]
        public void InTheCommissionsSoonIsTheCommission()
        {
            long now; Colony colony;
            var g = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            var set = NextGoals.Pick(g);
            AllFilled(set);
            Assert.Equal(NextGoalKind.Commission, set.Soon.Kind);
            Assert.Equal(g.State.ContractIndex, set.Soon.Level);
            Assert.Equal(g.ContractReady(), set.Soon.Ready);
            Assert.True(set.Soon.Goal > 0);
            Assert.InRange(set.Soon.Done, 0, set.Soon.Goal);
            Assert.NotEqual(NextGoalKind.Commission, set.Now.Kind);

            // Whatever the commission counts, the counters move past it: Ready, then done once claimed.
            long goal = set.Soon.Goal;
            g.State.Stats.AlloyDelivered += goal * Units.Alloy;
            g.State.Stats.OreExtracted += goal * Units.Ore;
            g.State.Stats.CreditsIncome += goal * Units.Credits;
            g.State.Stats.DataProduced += goal * Units.Data;
            Assert.True(g.ContractReady());
            var ready = NextGoals.Pick(g).Soon;
            Assert.Equal(NextGoalKind.Commission, ready.Kind);
            Assert.True(ready.Ready);
            Assert.Equal(0, ready.EtaSeconds);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.True(NextGoals.IsDone(g, ready));
            Assert.Equal(g.State.ContractIndex, NextGoals.Pick(g).Soon.Level);
        }

        [Fact]
        public void EtasAreUnknownWithNoIncome()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithExtractor(out now, out colony);   // no route: nothing sells
            g.State.Credits = 0;
            g.State.ResearchData = 0;
            g.State.Station.Alloy = 0;
            var rates = IncomeView.Measure(g);
            Assert.Equal(0, rates.CreditsPerSecond);
            Assert.Equal(0, rates.DataPerSecond);
            var all = NextGoals.All(g, rates, null);
            Assert.NotEmpty(all);
            bool priced = false;
            foreach (var goal in all)
            {
                if (!goal.HasCost) continue;
                priced = true;
                Assert.Equal(-1, goal.EtaSeconds);
                Assert.False(goal.Ready, "nothing is affordable with no credits: " + goal);
            }
            Assert.True(priced);
            var set = NextGoals.Pick(g, rates, null);
            foreach (var goal in new[] { set.Now, set.Soon, set.Horizon })
                if (goal.HasCost) Assert.Equal(-1, goal.EtaSeconds);
        }

        [Fact]
        public void EtasFollowTheIncome()
        {
            long now; Colony colony;
            var g = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            g.State.Credits = 0;
            var rates = IncomeView.Measure(g);
            Assert.True(rates.CreditsPerSecond > 0);
            foreach (var goal in NextGoals.All(g, rates, null))
            {
                if (goal.Alloy > 0 || goal.Data > 0 || goal.Credits <= 0) continue;
                Assert.Equal(IncomeView.SecondsToAfford(g, rates, goal.Credits, 0, 0), goal.EtaSeconds);
                Assert.True(goal.EtaSeconds > 0);
            }
        }

        [Fact]
        public void TheSameStateGivesTheSameGoals()
        {
            long nowA, nowB; Colony a, b;
            var ga = IncomeViewTests.WithFirstRoute(out nowA, out a);
            var gb = IncomeViewTests.WithFirstRoute(out nowB, out b);
            var first = NextGoals.Pick(ga);
            var again = NextGoals.Pick(ga);
            var twin = NextGoals.Pick(gb);
            foreach (var other in new[] { again, twin })
            {
                Assert.Equal(first.Now.ToString(), other.Now.ToString());
                Assert.Equal(first.Soon.ToString(), other.Soon.ToString());
                Assert.Equal(first.Horizon.ToString(), other.Horizon.ToString());
            }
            Assert.Equal(nowA, nowB);
        }

        [Fact]
        public void AHiddenTabIsNeverTargeted()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.State.ResearchData = 1_000L * Units.Data;
            var set = NextGoals.Pick(g, NoResearchTab);
            AllFilled(set);
            foreach (var goal in new[] { set.Now, set.Soon, set.Horizon }) Assert.NotEqual(NextGoals.TabResearch, goal.Tab);
            foreach (var goal in NextGoals.All(g, IncomeView.Measure(g), NoResearchTab)) Assert.NotEqual(NextGoals.TabResearch, goal.Tab);
            // With the Jump Drive hidden, the next station level is the long goal.
            Assert.Equal(NextGoalKind.Station, set.Horizon.Kind);
            Assert.Equal(2, set.Horizon.Level);
            Assert.Equal(NextGoals.TabCommand, set.Horizon.Tab);

            // Nothing at all shown: the open horizon, never an empty slot.
            var none = NextGoals.Pick(g, id => false);
            AllFilled(none);
            Assert.Equal(NextGoalKind.None, none.Horizon.Kind);
        }

        [Fact]
        public void HeldBackButtonsAreNotGoals()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithFirstRoute(out now, out colony);
            g.State.Credits = 1_000_000L * Units.Credits;
            g.State.Station.Alloy = 10_000L * Units.Alloy;
            var all = NextGoals.All(g, IncomeView.Measure(g), null);
            // Station level 1: no megaproject; no alloy delivered and every colony at tier 1: no tier.
            Assert.DoesNotContain(all, x => x.Kind == NextGoalKind.Megaproject);
            Assert.DoesNotContain(all, x => x.Kind == NextGoalKind.Tier);
            Assert.False(NextGoals.TierShown(g));

            g.State.Stats.AlloyDelivered = 1;
            Assert.True(NextGoals.TierShown(g));
            Assert.Contains(NextGoals.All(g, IncomeView.Measure(g), null), x => x.Kind == NextGoalKind.Tier && x.ColonyId == colony.Id && x.Level == 2);

            g.State.StationLevel = g.Config.MegaMinStationLevel;
            Assert.Contains(NextGoals.All(g, IncomeView.Measure(g), null), x => x.Kind == NextGoalKind.Megaproject && x.Level == 1);
        }

        [Fact]
        public void ReachedGoalsAreDoneAndReplacedOnesAreNot()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            var survey = NextGoals.Pick(g).Soon;
            Assert.Equal(NextGoalKind.Survey, survey.Kind);
            Assert.False(NextGoals.IsDone(g, survey));
            Assert.Equal(Err.Ok, g.StartSurvey(survey.BodyId, T0));
            Assert.True(NextGoals.IsDone(g, survey));

            var station = new NextGoal { Kind = NextGoalKind.Station, Level = 2 };
            Assert.False(NextGoals.IsDone(g, station));
            g.State.Credits = 1_000_000L * Units.Credits;
            g.State.Station.Alloy = 10_000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeStation(T0));
            Assert.True(NextGoals.IsDone(g, station));

            // A goal of nothing is never done, so an empty slot never celebrates.
            Assert.False(NextGoals.IsDone(g, NextGoals.Pick(g, id => false).Horizon));
        }

        [Fact]
        public void LaterStatesStillFillEverySlot()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithFirstRoute(out now, out colony);
            var states = new List<Game> { g };
            var rich = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            rich.State.Credits = 1_000_000_000L * Units.Credits;
            rich.State.ResearchData = 1_000_000L * Units.Data;
            rich.State.Station.Alloy = 100_000L * Units.Alloy;
            states.Add(rich);
            foreach (var s in states)
            {
                AllFilled(NextGoals.Pick(s));
                AllFilled(NextGoals.Pick(s, NoResearchTab));
            }
        }
    }
}
