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

        // ------------------------------------------------------------------ v0.31.0 "Climb past 10"
        // These read the v0.31.0 rules (ladders, power past 10, the sale steps, Expansions, Climb all);
        // each setup check says which rule it relies on.

        /// <summary>The colony's Extractor taken past the old ceiling (a test state) and the plan rebuilt.</summary>
        private static Game WithExtractorAt(int level, out long now, out Colony colony)
        {
            var g = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            int id = colony.Id;
            foreach (var f in colony.Facilities) if (f.Type == FacilityType.Extractor) f.Level = level;
            g = Game.FromState(g.Config, g.State);
            colony = g.FindColony(id);
            return g;
        }

        [Fact]
        public void HorizonOffersTheGeneratorTierWhenPowerIsShort()
        {
            long now; Colony colony;
            var g = WithExtractorAt(15, out now, out colony);
            Assert.True(g.PowerShortAfterPaid(colony.Id), "setup: an Extractor at Lv 15 draws more power than one Generator at Lv 1 gives (v0.31.0 power past 10)");
            Facility generator = null;
            foreach (var f in colony.Facilities) if (f.Type == FacilityType.Generator) generator = f;
            Assert.NotNull(generator);
            int paid = g.FacilityLevelPaid(colony.Id, generator.Slot);

            // The Horizon: the Generator's next tier (to its next breakpoint, priced together), not the station or a jump.
            var rates = IncomeView.Measure(g);
            var set = NextGoals.Pick(g, rates, NoResearchTab);
            AllFilled(set);
            Assert.Equal(NextGoalKind.Upgrade, set.Horizon.Kind);
            Assert.Equal(FacilityType.Generator, set.Horizon.Facility);
            Assert.Equal(colony.Id, set.Horizon.ColonyId);
            Assert.Equal(generator.Slot, set.Horizon.Slot);
            int bp = g.NextFacilityBreakpoint(FacilityType.Generator, paid);
            Assert.True(bp > paid + 1, "the Generator's next breakpoint is a tier away (" + bp + ")");
            Assert.Equal(bp, set.Horizon.Level);
            var q = g.QuoteFacilityUpgrade(colony.Id, generator.Slot, bp - paid);
            Assert.Equal(q.Credits, set.Horizon.Credits);

            // Among the actions the colony's Generator carries the gain; its producers count none while power is short.
            var gains = NextGoals.CandidateGains(g, rates);
            Assert.Contains(gains, kv => kv.Key.EndsWith(":Generator", StringComparison.Ordinal) && kv.Key.StartsWith("Upgrade:", StringComparison.Ordinal) && kv.Value > 0);
            foreach (var kv in gains)
                if (kv.Key.StartsWith("Upgrade:", StringComparison.Ordinal) && kv.Key.EndsWith(":Extractor", StringComparison.Ordinal)) Assert.Equal(0, kv.Value);

            // Enough power again (the Generators climbed): the station leads once more.
            generator.Level = 25;
            g = Game.FromState(g.Config, g.State);
            Assert.False(g.PowerShortAfterPaid(colony.Id));
            var after = NextGoals.Pick(g, NoResearchTab);
            Assert.False(after.Horizon.Kind == NextGoalKind.Upgrade && after.Horizon.Facility == FacilityType.Generator);
        }

        [Fact]
        public void ExpansionGoalOnceOpen()
        {
            long now; Colony colony;
            var g = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            g.State.Credits = 0;
            Assert.DoesNotContain(NextGoals.All(g, IncomeView.Measure(g), null), x => x.Kind == NextGoalKind.Expansion);

            // Every megaproject complete (a test state): Expansions open.
            foreach (var def in g.Config.Megaprojects)
            {
                var ms = g.FindMegaproject(def.Id);
                if (ms == null)
                {
                    ms = new MegaprojectState { Id = def.Id };
                    g.State.Megaprojects.Add(ms);
                }
                ms.Stages = def.StageCount;
                ms.EndMs = 0;
            }
            g = Game.FromState(g.Config, g.State);
            Assert.True(g.ExpansionsOpen(), "setup: every megaproject complete opens Expansions (v0.31.0)");
            var goal = NextGoals.All(g, IncomeView.Measure(g), null).Find(x => x.Kind == NextGoalKind.Expansion);
            Assert.NotNull(goal);
            Assert.Equal(1, goal.Level);
            Assert.Equal(g.ExpansionCredits(), goal.Credits);
            Assert.Equal(NextGoals.TabCommand, goal.Tab);
            Assert.Equal(Strings.F("next.goal.expansion", 1), goal.Title);
            Assert.False(goal.Ready);
            // A hidden Command tab is never the target.
            Assert.DoesNotContain(NextGoals.All(g, IncomeView.Measure(g), id => id != NextGoals.TabCommand), x => x.Kind == NextGoalKind.Expansion);

            // Paid and started: done, and no second Expansion goal while it runs.
            g.State.Credits = 2 * goal.Credits * Units.Credits;
            Assert.True(NextGoals.All(g, IncomeView.Measure(g), null).Find(x => x.Kind == NextGoalKind.Expansion).Ready);
            Assert.False(NextGoals.IsDone(g, goal));
            Assert.Equal(Err.Ok, g.StartExpansion(now));
            Assert.True(NextGoals.IsDone(g, goal));
            Assert.DoesNotContain(NextGoals.All(g, IncomeView.Measure(g), null), x => x.Kind == NextGoalKind.Expansion);
        }

        /// <summary>
        /// Past the guided contracts with plenty to spend, every hauler bay filled and every hauler on a
        /// route (no idle hauler and no hauler to buy lead Now), the Extractor at <paramref name="extractorLevel"/>.
        /// </summary>
        private static Game ClimbEmpire(int extractorLevel, out long now, out Colony colony)
        {
            var g = IncomeViewTests.WithFirstRoute(out now, out colony);
            foreach (var f in colony.Facilities) if (f.Type == FacilityType.Extractor) f.Level = extractorLevel;
            g = IntoCommissions(g);
            colony = g.FindColony(colony.Id);
            g.State.Credits = 1_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 100_000L * Units.Alloy;
            while (g.CountHaulers() < g.MaxHaulers())
            {
                Assert.Equal(Err.Ok, g.BuyHauler(now));
                int newest = -1;
                foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler && g.FindRouteByShip(s.Id) == null) newest = s.Id;
                Assert.Equal(Err.Ok, g.AssignRoute(newest, colony.Id, 0, Res.Ore, now));
            }
            return g;
        }

        /// <summary>
        /// Before any producer reaches Lv 10 the opening is untouched (review of v0.31.0): Climb all
        /// is closed, so Now keeps its gain-ranked goal however many tiers could be bought.
        /// </summary>
        [Fact]
        public void ClimbAllStaysOutOfTheOpening()
        {
            long now; Colony colony;
            var g = ClimbEmpire(1, out now, out colony);
            Assert.False(g.ClimbAllOpen());
            Assert.Equal(0, g.QuoteClimbAll().Tiers);
            Assert.Equal(Err.NothingToDo, g.ClimbAll(now));
            Assert.NotEqual(NextGoalKind.ClimbAll, NextGoals.Pick(g).Now.Kind);
            Assert.DoesNotContain(NextGoals.All(g, IncomeView.Measure(g), null), x => x.Kind == NextGoalKind.ClimbAll);
        }

        [Fact]
        public void ClimbAllInNowWithThreeTiers()
        {
            long now; Colony colony;
            var g = ClimbEmpire(10, out now, out colony);
            Assert.True(g.ClimbAllOpen());
            var q = g.QuoteClimbAll();
            Assert.True(q.Tiers >= NextGoals.ClimbNowTiers, "setup: Climb all buys the Extractor's and every hauler's next tier (v0.31.0), " + q.Tiers + " tiers");

            var set = NextGoals.Pick(g);
            AllFilled(set);
            Assert.Equal(NextGoalKind.ClimbAll, set.Now.Kind);
            Assert.Equal(Strings.F("next.goal.climb", q.Tiers), set.Now.Title);
            Assert.Equal(NextGoals.TabColonies, set.Now.Tab);
            Assert.Equal(q.Credits, set.Now.Credits);
            Assert.True(set.Now.Ready);
            Assert.Equal(0, set.Now.EtaSeconds);
            // The guided contracts keep Now for the contract, whatever Climb all could buy.
            g.State.ContractIndex = 3;
            Assert.NotEqual(NextGoalKind.ClimbAll, NextGoals.Pick(g).Now.Kind);
            g.State.ContractIndex = g.Config.Contracts.Count;

            // Climbed: done.
            var climb = set.Now;
            Assert.False(NextGoals.IsDone(g, climb));
            Assert.Equal(Err.Ok, g.ClimbAll(now));
            Assert.True(NextGoals.IsDone(g, climb));
            // With fewer than three tiers left to buy, Now goes back to the other actions.
            g.State.Credits = 0;
            Assert.NotEqual(NextGoalKind.ClimbAll, NextGoals.Pick(g).Now.Kind);
        }

        [Fact]
        public void StationGoalNamesTheSaleStep()
        {
            long now; Colony colony;
            var g = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            Assert.Equal("2", NextGoals.SaleMultiple(2000));
            Assert.Equal("2.2", NextGoals.SaleMultiple(2200));

            // Station 4 to 5: no sale step, the plain title.
            g.State.StationLevel = 4;
            g = Game.FromState(g.Config, g.State);
            var plain = NextGoals.All(g, IncomeView.Measure(g), null).Find(x => x.Kind == NextGoalKind.Station);
            Assert.NotNull(plain);
            Assert.Equal(Strings.F("next.goal.station", 5), plain.Title);

            // Station 9 to 10: sales x2, named.
            g.State.StationLevel = 9;
            g = Game.FromState(g.Config, g.State);
            Assert.True(g.StationSalePermille(10) > g.StationSalePermille(9), "setup: station 10 doubles the sale (v0.31.0)");
            var station = NextGoals.All(g, IncomeView.Measure(g), null).Find(x => x.Kind == NextGoalKind.Station);
            Assert.NotNull(station);
            Assert.Equal(10, station.Level);
            Assert.Equal(Strings.F("next.goal.station_sale", 10, NextGoals.SaleMultiple(g.StationSalePermille(10))), station.Title);
            Assert.Equal(Strings.F("next.goal.station_sale", 10, "2"), station.Title);
        }

        [Fact]
        public void LadderBreakpointGainUsesOneAndAHalf()
        {
            long now; Colony colony;
            var g = IntoCommissions(IncomeViewTests.WithFirstRoute(out now, out colony));
            var cp = g.Plan.FindColony(colony.Id);
            Assert.NotNull(cp);
            Assert.True(g.Config.IsLadderBreakpoint(15) && !g.Config.IsLadderBreakpoint(5) && !g.Config.IsLadderBreakpoint(10),
                        "setup: 15 is a ladder breakpoint, 5 and 10 are v0.29's (v0.31.0 FacilityBreakpoints)");
            Assert.Equal(1500, g.Config.LadderBreakpointPermille);
            foreach (var kind in new[] { FacilityType.Extractor })
            {
                long at5 = NextGoals.BreakpointGain(g, colony, cp, kind, 5);
                long at10 = NextGoals.BreakpointGain(g, colony, cp, kind, 10);
                long at15 = NextGoals.BreakpointGain(g, colony, cp, kind, 15);
                long at20 = NextGoals.BreakpointGain(g, colony, cp, kind, 20);
                Assert.True(at5 > 0, "the route home carries ore, so a breakpoint is worth something");
                // v0.29's breakpoints double the output and the cargo: all of what arrives, again.
                Assert.Equal(at5, at10);
                // A ladder breakpoint: the cargo doubles but the output grows x1.5, so half of it.
                Assert.Equal(at5 * 500 / 1000, at15);
                Assert.Equal(at15, at20);
            }
            // A Generator is never an income breakpoint.
            Assert.Equal(0, NextGoals.BreakpointGain(g, colony, cp, FacilityType.Generator, 15));
        }
    }
}
