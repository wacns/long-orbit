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
            // Now: the first contract, which the guide also works on, named by the action that moves
            // it on: the free survey the scout can fly at once (v0.28.0 review: not the contract's name).
            Assert.Equal(NextGoalKind.Contract, set.Now.Kind);
            Assert.Equal(0, set.Now.Level);
            Assert.False(set.Now.Ready);
            var survey = NextGoals.All(g, IncomeView.Measure(g), null).Find(x => x.Kind == NextGoalKind.Survey);
            Assert.NotNull(survey);
            Assert.True(survey.Ready);
            Assert.False(g.FindBody(survey.BodyId).Surveyed);
            Assert.Equal(survey.Title, set.Now.Title);
            Assert.Equal(Strings.ContractTitle(g.CurrentContract()), set.Now.Name);
            // Soon: the survey is not offered twice; nothing else can be done yet, so Soon previews the
            // step after First Light, the outpost on that world (never Ready, "After First Light").
            Assert.NotEqual(NextGoalKind.Survey, set.Soon.Kind);
            Assert.Equal(NextGoalKind.Outpost, set.Soon.Kind);
            Assert.Equal(survey.BodyId, set.Soon.BodyId);
            Assert.False(set.Soon.Ready);
            Assert.Equal(Strings.ContractTitle(g.CurrentContract()), set.Soon.After);
            // Horizon: the Jump Drive, priced for the whole way there (its prerequisites included).
            Assert.Equal(NextGoalKind.JumpDrive, set.Horizon.Kind);
            Assert.Equal(GameConfig.ResearchJumpDrive, set.Horizon.ResearchId);
            long data = 0;
            foreach (var def in g.Config.Research)
                if (def.Id == GameConfig.ResearchJumpDrive || IsPrereqOfJumpDrive(g, def.Id)) data += def.CostData;
            Assert.Equal(data, set.Horizon.Data);
            Assert.True(set.Horizon.Data > g.Config.FindResearch(GameConfig.ResearchJumpDrive).CostData);
            Assert.Equal(NextGoals.TabResearch, set.Horizon.Tab);
            // No data comes in: the ETA says what is missing, not "waiting on income".
            Assert.Equal(-1, set.Horizon.EtaSeconds);
            Assert.Equal(Res.Data, set.Horizon.Short);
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

        private static bool IsPrereqOfJumpDrive(Game g, int id)
        {
            var seen = new HashSet<int>();
            var todo = new Stack<int>();
            todo.Push(GameConfig.ResearchJumpDrive);
            while (todo.Count > 0)
            {
                var def = g.Config.FindResearch(todo.Pop());
                if (def == null || def.Prereqs == null) continue;
                foreach (int p in def.Prereqs)
                {
                    if (p == id) return true;
                    if (seen.Add(p)) todo.Push(p);
                }
            }
            return false;
        }

        [Fact]
        public void TheGuidedNowNamesTheActionAndTheClaim()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = IncomeViewTests.BodyOfType(g, BodyType.Rocky);
            // A survey on its way: nothing to tap, so Now keeps the contract's own name.
            Assert.Equal(Err.Ok, g.StartSurvey(rocky, T0));
            var flying = NextGoals.Pick(g);
            Assert.Equal(NextGoalKind.Contract, flying.Now.Kind);
            Assert.Equal(Strings.ContractTitle(g.CurrentContract()), flying.Now.Title);
            // Review: no second scout is suggested during the first flight (no colony earns yet);
            // Soon previews the outpost on the world being surveyed instead.
            Assert.DoesNotContain(NextGoals.All(g, IncomeView.Measure(g), null), x => x.Kind == NextGoalKind.Scout);
            Assert.Equal(NextGoalKind.Outpost, flying.Soon.Kind);
            Assert.Equal(rocky, flying.Soon.BodyId);
            Assert.NotNull(flying.Soon.After);
            // In: the contract is ready, and Now says to claim it, by name.
            long now = T0 + g.SurveySeconds(rocky) * 1000L + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(rocky).Id, now));
            var ready = NextGoals.Pick(g);
            Assert.True(ready.Now.Ready);
            Assert.Equal(Strings.F("next.goal.claim", Strings.ContractTitle(g.CurrentContract())), ready.Now.Title);
            Assert.Equal(g.CurrentContract().RewardCredits, ready.Now.RewardCredits);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.True(NextGoals.IsDone(g, ready.Now));

            // Foothold: settle the surveyed world.
            var foothold = NextGoals.Pick(g);
            Assert.Equal(Strings.F("next.goal.outpost", g.BodyName(rocky)), foothold.Now.Title);
            Assert.NotEqual(NextGoalKind.Outpost, foothold.Soon.Kind);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));

            // Power Up: the Generator first, as the guide asks, with the world on the ETA line.
            var power = NextGoals.Pick(g);
            Assert.Equal(Strings.F("next.goal.build", Strings.FacilityWithArticle(FacilityType.Generator)), power.Now.Title);
            Assert.Equal(g.BodyName(rocky), power.Now.Place);
            Assert.Equal(2, g.State.ContractIndex);
            Assert.False(power.Soon.Kind == NextGoalKind.Build && power.Soon.Facility == FacilityType.Generator);
            Assert.Equal(2, power.Now.Goal);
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
            // With the Jump Drive hidden, the next station level is the long goal; nothing earns yet,
            // so credits are what is short.
            Assert.Equal(NextGoalKind.Station, set.Horizon.Kind);
            Assert.Equal(2, set.Horizon.Level);
            Assert.Equal(NextGoals.TabCommand, set.Horizon.Tab);
            Assert.Equal(Res.Credits, set.Horizon.Short);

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
            var survey = NextGoals.All(g, IncomeView.Measure(g), null).Find(x => x.Kind == NextGoalKind.Survey);
            Assert.NotNull(survey);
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
        public void TheResearchTabWaitsForDataEnoughForAProject()
        {
            // Review of v0.28.0: the first survey's data bought no project, yet opened the tab.
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            Assert.False(NextGoals.ResearchShown(g));
            long cheapest = long.MaxValue;
            foreach (var def in g.Config.Research)
                if (g.ResearchAvailable(def) && def.CostData < cheapest) cheapest = def.CostData;
            int rocky = IncomeViewTests.BodyOfType(g, BodyType.Rocky);
            long now = IncomeViewTests.Survey(g, rocky, T0);
            Assert.True(g.State.ResearchData > 0);
            Assert.True(g.State.ResearchData < cheapest * Units.Data, "the first survey brings less data than any project costs");
            Assert.False(NextGoals.ResearchShown(g));
            g.State.ResearchData = cheapest * Units.Data;
            Assert.True(NextGoals.ResearchShown(g));
            // Shown once a laboratory is ordered, whatever the data.
            g.State.ResearchData = 0;
            Assert.False(NextGoals.ResearchShown(g));
            g.State.Colonies.Add(new Colony { Id = g.State.NextId++, BodyId = rocky });
            g.State.Colonies[0].Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Laboratory, Level = 0 });
            Assert.True(NextGoals.ResearchShown(g));
        }

        [Fact]
        public void AHorizonShortOfAlloySaysSo()
        {
            long now; Colony colony;
            var g = IncomeViewTests.WithFirstRoute(out now, out colony);
            g.State.Station.Alloy = 0;
            g.State.Credits = 0;
            var set = NextGoals.Pick(g, IncomeView.Measure(g), NoResearchTab);
            Assert.Equal(NextGoalKind.Station, set.Horizon.Kind);
            Assert.Equal(-1, set.Horizon.EtaSeconds);
            Assert.Equal(Res.Alloy, set.Horizon.Short);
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

        /// <summary>v0.30.0: firing Overdrive changes no goal, ETA or gain (every measurement is at base).</summary>
        [Fact]
        public void EtasAndGainsAreEqualInsideAndOutsideOverdrive()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            // A Harvester's gain is measured too (it reads the base harvest).
            var before = NextGoals.All(g, IncomeView.Measure(g), null);
            var pick = NextGoals.Pick(g);
            var gainsBefore = NextGoals.CandidateGains(g, IncomeView.Measure(g));
            Assert.Contains(gainsBefore, kv => kv.Key.Contains("Harvester") && kv.Value > 0);   // a gas gain is ranked
            g.State.OverdriveCharge = 1800;
            Assert.Equal(Err.Ok, g.FireOverdrive(now, 3));
            Assert.Equal(5000, g.SaleBoostPermille());
            var after = NextGoals.All(g, IncomeView.Measure(g), null);
            var during = NextGoals.Pick(g);
            Assert.Equal(gainsBefore, NextGoals.CandidateGains(g, IncomeView.Measure(g)));
            Assert.Equal(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
            {
                Assert.Equal(before[i].Key, after[i].Key);
                Assert.Equal(before[i].EtaSeconds, after[i].EtaSeconds);
                Assert.Equal(before[i].Ready, after[i].Ready);
            }
            foreach (var pair in new[] { Tuple.Create(pick.Now, during.Now), Tuple.Create(pick.Soon, during.Soon), Tuple.Create(pick.Horizon, during.Horizon) })
            {
                Assert.Equal(pair.Item1.Key, pair.Item2.Key);
                Assert.Equal(pair.Item1.EtaSeconds, pair.Item2.EtaSeconds);
            }
        }
    }
}
