using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace Frontier.Core.Tests
{
    /// <summary>
    /// Weekly events (v0.20.0): one event a UTC week, the four kinds in turn, goals and rewards set
    /// from the player's economy when the week starts, progress from counters the rules keep, tier
    /// rewards claimable until the end of the following week and then granted by the rules. Week
    /// ends are handled like finished jobs, so settling in one piece or many gives the same state.
    /// </summary>
    public class EventTests
    {
        /// <summary>Friday 2027-01-15 08:00 UTC, the time every other test starts at.</summary>
        private const long T0 = 1_800_000_000_000;
        private const long Hour = 3600_000L, Day = 24 * Hour, Week = 7 * Day;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Clone(Game g) { return Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json)); }

        private static int WeekT0 { get { return WeeklyEvents.WeekOf(T0); } }

        /// <summary>Monday 00:00 UTC after T0 (64 hours later).</summary>
        private static long Monday { get { return WeeklyEvents.WeekStartMs(WeekT0 + 1); } }

        // ------------------------------------------------------------------ helpers

        /// <summary>A universe seed whose event in <paramref name="week"/> is of this kind.</summary>
        private static long SeedFor(WeeklyEventKind kind, int week)
        {
            for (long seed = 1; seed < 1000; seed++) if (WeeklyEvents.KindOf(seed, week) == kind) return seed;
            throw new InvalidOperationException("no seed runs " + kind);
        }

        private static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            var m = g.FindMissionForBody(bodyId);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            return now;
        }

        private static int Unsurveyed(Game g)
        {
            foreach (var sys in g.State.Systems)
                foreach (var b in sys.Bodies)
                    if (!b.Surveyed && g.FindMissionForBody(b.Id) == null) return b.Id;
            return -1;
        }

        /// <summary>
        /// A new game with money in the bank and a home colony producing alloy and data: a generator,
        /// an extractor, a refinery and a laboratory, and the hauler on an alloy route to the station.
        /// </summary>
        private static Game Producing(long seed, long now)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, now);
            g.State.Credits = 1_000_000L * Units.Credits;
            g.State.Station.Alloy = 400 * Units.Alloy;
            g.State.ResearchData = 50_000L * Units.Data;
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            int bodyId = WorldGenerator.BodyId(0, 1);
            var body = g.FindBody(bodyId);
            body.Surveyed = true; body.Colonizable = true; body.Slots = 5; body.Type = BodyType.Rocky;
            body.OreRichness = body.Solar = body.RefineBonus = body.LabBonus = body.PowerUpkeep = 1000;
            var colony = new Colony { Id = g.State.NextId++, BodyId = bodyId, Tier = 3 };
            colony.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 5 });
            colony.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 4 });
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 3 });
            colony.Facilities.Add(new Facility { Slot = 3, Type = FacilityType.Laboratory, Level = 3 });
            g.State.Colonies.Add(colony);
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony.Id, 0, Res.Alloy, now));   // rebuilds the plan
            return g;
        }

        /// <summary>Test grant: moves an event's scored counter by <paramref name="amount"/> internal units.</summary>
        private static void Score(Game g, WeeklyEventKind kind, long amount)
        {
            var st = g.State.Stats;
            switch (kind)
            {
                case WeeklyEventKind.FrontierSurvey: st.Surveys += amount; break;
                case WeeklyEventKind.IndustrialInitiative: st.AlloyDelivered += amount; break;
                case WeeklyEventKind.ScientificBreakthrough: st.DataProduced += amount; break;
                default: st.CreditsInvested += amount; break;
            }
        }

        private static long[] Scores(Game g)
        {
            var list = new List<long>();
            foreach (WeeklyEventKind k in Enum.GetValues(typeof(WeeklyEventKind))) list.Add(g.EventScore(k));
            return list.ToArray();
        }

        // ------------------------------------------------------------------ the calendar

        [Fact]
        public void WeeksStartOnMondayAtMidnightUtc()
        {
            var epoch = DateTimeOffset.FromUnixTimeMilliseconds(WeeklyEvents.EpochMs).UtcDateTime;
            Assert.Equal(new DateTime(1970, 1, 5, 0, 0, 0, DateTimeKind.Utc), epoch);
            Assert.Equal(DayOfWeek.Monday, epoch.DayOfWeek);
            Assert.Equal(0, WeeklyEvents.WeekOf(WeeklyEvents.EpochMs));
            Assert.Equal(-1, WeeklyEvents.WeekOf(WeeklyEvents.EpochMs - 1));
            Assert.Equal(WeeklyEvents.EpochMs, WeeklyEvents.WeekStartMs(0));

            // T0 is a Friday at 08:00 UTC; its week ends 64 hours later, on Monday at midnight.
            var t0 = DateTimeOffset.FromUnixTimeMilliseconds(T0).UtcDateTime;
            Assert.Equal(DayOfWeek.Friday, t0.DayOfWeek);
            Assert.Equal(64 * Hour, Monday - T0);
            var monday = DateTimeOffset.FromUnixTimeMilliseconds(Monday).UtcDateTime;
            Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);
            Assert.Equal(TimeSpan.Zero, monday.TimeOfDay);
            // Sunday 23:59:59.999 is the old week, Monday 00:00:00 the new one.
            Assert.Equal(WeekT0, WeeklyEvents.WeekOf(Monday - 1));
            Assert.Equal(WeekT0 + 1, WeeklyEvents.WeekOf(Monday));
            // Today's date in this release: Sunday 20 December 2026 and the Monday after.
            long sunday = new DateTimeOffset(2026, 12, 20, 23, 59, 59, TimeSpan.Zero).ToUnixTimeMilliseconds();
            long next = new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            Assert.Equal(WeeklyEvents.WeekOf(sunday) + 1, WeeklyEvents.WeekOf(next));
            Assert.Equal(next, WeeklyEvents.WeekStartMs(WeeklyEvents.WeekOf(next)));
        }

        [Fact]
        public void TheFourKindsTakeTurnsFromAStartTheSeedPicks()
        {
            var starts = new HashSet<WeeklyEventKind>();
            foreach (long seed in new long[] { 1, 2, 3, 7, 99, 2026, 12345, -42 })
            {
                var seen = new HashSet<WeeklyEventKind>();
                for (int w = WeekT0; w < WeekT0 + 4; w++)
                {
                    var kind = WeeklyEvents.KindOf(seed, w);
                    Assert.NotEqual(WeeklyEventKind.None, kind);
                    Assert.Equal(kind, WeeklyEvents.KindOf(seed, w + 4));
                    Assert.Equal(kind, WeeklyEvents.KindOf(seed, w));   // deterministic
                    // The order is the same for everyone: Frontier, Industrial, Science, Colony.
                    Assert.Equal((int)kind % 4 + 1, (int)WeeklyEvents.KindOf(seed, w + 1));
                    seen.Add(kind);
                }
                Assert.Equal(4, seen.Count);
                starts.Add(WeeklyEvents.KindOf(seed, WeekT0));
            }
            Assert.True(starts.Count > 1, "every seed starts the cycle at the same kind");
        }

        // ------------------------------------------------------------------ starting

        [Fact]
        public void ANewGameJoinsThisWeeksEventFromItsFirstMoment()
        {
            long seed = SeedFor(WeeklyEventKind.IndustrialInitiative, WeekT0);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            var e = g.CurrentEvent();
            Assert.NotNull(e);
            Assert.Equal(WeekT0, Game.WeekOfEvent(e));
            Assert.Equal(WeeklyEventKind.IndustrialInitiative, e.Kind);
            Assert.Equal(WeeklyEvents.ScoringVersion, e.Version);
            Assert.Equal(T0, e.StartMs);
            Assert.Equal(Monday, e.EndMs);
            Assert.Equal(0, g.EventProgress(e));
            Assert.Null(g.LastEvent());
            Assert.True(e.Goal1 > 0 && e.Goal1 < e.Goal2 && e.Goal2 < e.Goal3);
            Assert.Equal(0, e.Goal1 % Units.Alloy);   // whole alloy

            // A new empire produces nothing yet: its goals and rewards are the floors, which take the
            // first hours of play, so the onboarding is not changed by an opening event won in minutes.
            var c = g.Config;
            Assert.Equal(c.EventAlloyGoalFloor[0] * Units.Alloy, e.Goal1);
            Assert.Equal(c.EventAlloyGoalFloor[2] * Units.Alloy, e.Goal3);
            Assert.Equal(c.EventRewardCreditsFloor[0], e.Credits1);
            Assert.Equal(c.EventRewardAlloyFloor, e.Alloy2);
            Assert.Equal(c.EventRewardDataFloor, e.Data3);
            // However late in the week it starts.
            var late = Game.NewGame(GameConfig.CreateDefault(), seed, Monday - Hour);
            Assert.Equal(e.Goal1, late.CurrentEvent().Goal1);
            Assert.Equal(e.Credits3, late.CurrentEvent().Credits3);
            // Frontier Survey's points are shortened to the 64 of 168 hours left, down to its floors.
            var survey = Game.NewGame(GameConfig.CreateDefault(), SeedFor(WeeklyEventKind.FrontierSurvey, WeekT0), T0);
            Assert.Equal(Math.Max(c.EventSurveyGoalFloor[0], (c.EventSurveyGoals[0] * 380 + 999) / 1000), survey.CurrentEvent().Goal1);
            Assert.Equal(Math.Max(c.EventSurveyGoalFloor[2], (c.EventSurveyGoals[2] * 380 + 999) / 1000), survey.CurrentEvent().Goal3);
        }

        [Fact]
        public void GoalsAndRewardsFollowTheEconomyWhenTheWeekStarts()
        {
            long seed = SeedFor(WeeklyEventKind.IndustrialInitiative, WeekT0 + 1);
            var g = Producing(seed, T0);
            // This week's event was set up before the colony existed: floors.
            Assert.Equal(g.Config.EventRewardCreditsFloor[0], g.CurrentEvent().Credits1);
            g.Settle(Monday + 1000, true);
            var e = g.CurrentEvent();
            Assert.Equal(WeekT0 + 1, Game.WeekOfEvent(e));
            Assert.Equal(WeeklyEventKind.IndustrialInitiative, e.Kind);

            // The colony delivers a steady stream of alloy: the goals are hours of it.
            long perHour = g.Plan.Routes[0].Rate * 3600;   // the route, not production, is the limit here
            long produced = g.Plan.Colonies[0].RefineOutRate * 3600;
            Assert.True(Math.Min(perHour, produced) > 0);
            long expected1 = WeeklyEvents.RoundUpNice((Math.Min(perHour, produced) * g.Config.EventGoalHours[0] + Units.Alloy - 1) / Units.Alloy);
            // Measured over a few hours, so alloy waiting at the colony when the week starts adds a little.
            Assert.InRange(e.Goal1 / Units.Alloy, expected1 * 9 / 10, expected1 * 13 / 10);
            Assert.True(e.Goal1 > g.Config.EventAlloyGoalFloor[0] * Units.Alloy);
            Assert.True(e.Credits1 > g.Config.EventRewardCreditsFloor[0], "credits reward " + e.Credits1);
            Assert.True(e.Credits1 < e.Credits2 && e.Credits2 < e.Credits3);
            Assert.True(e.Alloy2 > g.Config.EventRewardAlloyFloor && e.Data3 > g.Config.EventRewardDataFloor);
            Assert.Equal(0, e.Alloy1 + e.Alloy3 + e.Data1 + e.Data2);
            // Measuring left the plan's bottleneck display as the economy left it.
            Assert.Equal(Dump(g.State), Dump(Clone(g).State));

            // The same empire joining half-way through the week (an older save loading then) gets
            // about half the goals and the whole rewards.
            var half = Clone(g);
            half.Settle(Monday + Week / 2, false);
            half.State.EventNow = null;
            half.State.EventLast = null;
            var joined = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(half.State), Json)).CurrentEvent();
            Assert.Equal(Monday + Week / 2, joined.StartMs);
            Assert.InRange(joined.Goal3, e.Goal3 * 4 / 10, e.Goal3 * 6 / 10);
            Assert.InRange(joined.Credits3, e.Credits3 * 8 / 10, e.Credits3 * 12 / 10);
        }

        // ------------------------------------------------------------------ progress

        [Fact]
        public void OnlyWhatHappensInsideTheWeekCounts()
        {
            long seed = SeedFor(WeeklyEventKind.FrontierSurvey, WeekT0);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0 - Week);
            // Last week (Colony Development, the kind before Frontier Survey): a survey that must not count this week.
            long now = Survey(g, Unsurveyed(g), T0 - Week + Hour);
            Assert.Equal(WeeklyEventKind.ColonyDevelopment, g.CurrentEvent().Kind);
            g.Settle(T0, true);
            var e = g.CurrentEvent();
            Assert.Equal(WeeklyEventKind.FrontierSurvey, e.Kind);
            Assert.Equal(WeeklyEvents.WeekStartMs(WeekT0), e.StartMs);   // the week's first tick: the game was settled across it
            Assert.Equal(0, g.EventProgress(e));

            now = Survey(g, Unsurveyed(g), T0);
            Assert.Equal(g.Config.EventPointsSurvey, g.EventProgress(e));
            now = Survey(g, Unsurveyed(g), now);
            Assert.Equal(2 * g.Config.EventPointsSurvey, g.EventProgress(e));

            // A survey after the week ended counts for the next week only.
            g.Settle(Monday + 10_000, true);
            var last = g.State.EventLast;
            Assert.True(last.WeekPlus1 == 0 || last.Final == 2, "last week froze at " + last.Final);
            var next = g.CurrentEvent();
            Assert.Equal(WeeklyEventKind.IndustrialInitiative, next.Kind);
            Assert.Equal(0, g.EventProgress(next));
            int more = Unsurveyed(g);
            if (more >= 0) Survey(g, more, Monday + 20_000);
            Assert.Equal(0, g.EventProgress(next));   // Industrial Initiative scores alloy, not surveys
            Assert.True(last.WeekPlus1 == 0 || last.Final == 2);
        }

        [Fact]
        public void EveryKindScoresItsOwnFactsAndRewardsNeverScore()
        {
            long now = T0;
            var g = Producing(5, now);
            var before = Scores(g);
            g.Settle(now + Hour, true);
            var after = Scores(g);
            Assert.True(after[(int)WeeklyEventKind.IndustrialInitiative] > before[(int)WeeklyEventKind.IndustrialInitiative], "alloy delivered");
            Assert.True(after[(int)WeeklyEventKind.ScientificBreakthrough] > before[(int)WeeklyEventKind.ScientificBreakthrough], "laboratory data");
            Assert.Equal(before[(int)WeeklyEventKind.ColonyDevelopment], after[(int)WeeklyEventKind.ColonyDevelopment]);
            now += Hour;

            // Investing: an upgrade's credits count for Colony Development.
            long invested = g.State.Stats.CreditsInvested;
            var colony = g.State.Colonies[0];
            long price = g.FacilityCostCredits(g.Config.Facilities[FacilityType.Extractor], 5);
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 1, now));
            Assert.Equal(invested + price * Units.Credits, g.State.Stats.CreditsInvested);
            // A focus change is not an investment.
            invested = g.State.Stats.CreditsInvested;
            Assert.Equal(Err.Ok, g.SetFocus(colony.Id, Focus.Industry, now));
            Assert.Equal(Err.Ok, g.SetFocus(colony.Id, Focus.Mining, now));
            Assert.Equal(invested, g.State.Stats.CreditsInvested);

            // Research that finishes adds its data cost for Scientific Breakthrough.
            long breakthrough = g.State.Stats.BreakthroughData;
            Assert.Equal(Err.Ok, g.StartResearch(1, now));
            g.Settle(now + 46_000, true);
            Assert.Equal(breakthrough + g.Config.FindResearch(1).CostData * Units.Data, g.State.Stats.BreakthroughData);

            // A survey scores a Frontier Survey point.
            long points = g.EventScore(WeeklyEventKind.FrontierSurvey);
            Survey(g, Unsurveyed(g), now + 50_000);
            Assert.Equal(points + g.Config.EventPointsSurvey, g.EventScore(WeeklyEventKind.FrontierSurvey));

            // Rewards (credits, alloy into a full station, data) move no scored counter.
            var e = g.CurrentEvent();
            Score(g, e.Kind, e.Goal3);
            g.State.Station.Alloy = g.Plan.StationAlloyCap;
            g.Settle(now + 60_000, true);
            var scores = Scores(g);
            for (int tier = 1; tier <= 3; tier++) Assert.Equal(Err.Ok, g.ClaimEventReward(Game.WeekOfEvent(e), tier, now + 60_000));
            Assert.Equal(scores, Scores(g));
        }

        [Fact]
        public void AnAnalysisAddsWhatItCostToScientificBreakthrough()
        {
            var g = Producing(12345, T0);
            foreach (var r in g.State.Research) r.Status = ResearchStatus.Done;
            long now = T0;
            int target = g.Galaxy.Neighbours(0)[0];
            Assert.Equal(Err.Ok, g.StartJump(target, now));
            now = g.FindMissionForSystem(target).EndMs;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForSystem(target).Id, now));
            var a = g.AnomaliesOf(target)[0];
            now = Survey(g, a.BodyId, now);
            Assert.Equal(Err.Ok, g.BuyResearchVessel(now));
            Assert.Equal(Err.Ok, g.StartAnalysis(a.Id, now));
            long before = g.State.Stats.BreakthroughData, points = g.EventScore(WeeklyEventKind.FrontierSurvey);
            g.Settle(g.FindAnomalyState(a.Id).EndMs, true);
            Assert.Equal(before + g.AnomalyDataCost(a) * Units.Data, g.State.Stats.BreakthroughData);
            Assert.Equal(points + g.Config.EventPointsAnomaly, g.EventScore(WeeklyEventKind.FrontierSurvey));
        }

        // ------------------------------------------------------------------ claims

        [Fact]
        public void ATierIsClaimedOnceAndOnlyOnceItIsReached()
        {
            long seed = SeedFor(WeeklyEventKind.FrontierSurvey, WeekT0);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            var e = g.CurrentEvent();
            int week = Game.WeekOfEvent(e);
            long now = T0 + 1000;
            Assert.Equal(Err.PrerequisiteMissing, g.ClaimEventReward(week, 1, now));
            Assert.Equal(Err.UnknownTarget, g.ClaimEventReward(week + 5, 1, now));
            Assert.Equal(Err.UnknownTarget, g.ClaimEventReward(week - 1, 1, now));
            Assert.Equal(Err.InvalidArgument, g.ClaimEventReward(week, 0, now));
            Assert.Equal(Err.InvalidArgument, g.ClaimEventReward(week, 4, now));
            Assert.Equal(0, g.CountEventClaimable());

            Score(g, e.Kind, e.Goal1);
            var report = g.Settle(now + 1000, true);
            Assert.Contains(Strings.F("job.event_tier", Strings.EventName(e.Kind), 1), report.Completed);
            Assert.True(Game.EventTierClaimable(e, 1));
            Assert.False(Game.EventTierReached(e, 2));
            Assert.Equal(1, g.CountEventClaimable());
            Assert.Equal(1, g.State.Stats.EventsEntered);
            Assert.Equal(1, g.State.Stats.EventTiers);

            long credits = g.State.Credits, data = g.State.ResearchData, rewarded = g.State.Stats.CreditsRewarded;
            Assert.Equal(Err.Ok, g.ClaimEventReward(week, 1, now + 2000));
            Assert.Equal(credits + e.Credits1 * Units.Credits, g.State.Credits);
            Assert.Equal(rewarded + e.Credits1 * Units.Credits, g.State.Stats.CreditsRewarded);
            Assert.Equal(data, g.State.ResearchData);   // the first tier pays credits only
            Assert.Equal(Err.AlreadyDone, g.ClaimEventReward(week, 1, now + 3000));
            Assert.Equal(credits + e.Credits1 * Units.Credits, g.State.Credits);
            Assert.Equal(0, g.CountEventClaimable());

            // The third tier brings a commendation, once.
            Score(g, e.Kind, e.Goal3);
            g.Settle(now + 4000, true);
            Assert.Equal(3, g.State.Stats.EventTiers);
            Assert.Equal(Err.Ok, g.ClaimEventReward(week, 3, now + 5000));
            Assert.Equal(1, g.State.Stats.Commendations);
            Assert.Equal(Err.AlreadyDone, g.ClaimEventReward(week, 3, now + 6000));
            Assert.Equal(1, g.State.Stats.Commendations);
            Assert.Equal(1, g.CountEventClaimable());   // tier 2 still waits
        }

        [Fact]
        public void LastWeeksRewardsWaitAWeekThenArriveByThemselvesOnce()
        {
            long seed = SeedFor(WeeklyEventKind.FrontierSurvey, WeekT0);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            var e = g.CurrentEvent();
            int week = Game.WeekOfEvent(e);
            Score(g, e.Kind, e.Goal2);   // tiers 1 and 2, not 3
            g.Settle(T0 + 1000, true);

            // The week ends with both unclaimed: they wait in last week's slot.
            g.Settle(Monday + 5000, true);
            var last = g.LastEvent();
            Assert.NotNull(last);
            Assert.Equal(week, Game.WeekOfEvent(last));
            Assert.True(last.Ended);
            Assert.Equal(e.Goal2, last.Final);
            Assert.Equal(3, last.Reached);
            Assert.Equal(WeekT0 + 1, Game.WeekOfEvent(g.CurrentEvent()));
            Assert.Equal(2, g.CountEventClaimable());

            // Claimed during the grace week.
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.ClaimEventReward(week, 1, Monday + 6000));
            Assert.Equal(credits + last.Credits1 * Units.Credits, g.State.Credits);
            Assert.NotNull(g.LastEvent());

            // Tier 2 is never claimed: at the end of the grace week the rules grant it, once.
            long rewarded = g.State.Stats.CreditsRewarded, alloy = g.State.Station.Alloy;
            long end = Monday + Week;
            g.Settle(end - 1000, true);
            Assert.Equal(rewarded, g.State.Stats.CreditsRewarded);
            var granted = g.Settle(end + 1000, true);
            Assert.Equal(rewarded + last.Credits2 * Units.Credits, g.State.Stats.CreditsRewarded);
            Assert.Contains(Strings.F("job.event_granted", Strings.EventName(last.Kind)), granted.Completed);
            Assert.Equal(alloy + last.Alloy2 * Units.Alloy, g.State.Station.Alloy);
            Assert.True(g.LastEvent() == null || Game.WeekOfEvent(g.LastEvent()) == week + 1);
            Assert.Equal(Err.UnknownTarget, g.ClaimEventReward(week, 2, end + 2000));
            Assert.Equal(0, g.State.Stats.Commendations);
            g.Settle(end + 3 * Week, true);
            Assert.Equal(rewarded + last.Credits2 * Units.Credits, g.State.Stats.CreditsRewarded);
        }

        [Fact]
        public void ClaimingEverythingOfLastWeekEmptiesItsSlot()
        {
            long seed = SeedFor(WeeklyEventKind.ColonyDevelopment, WeekT0);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            var e = g.CurrentEvent();
            Score(g, e.Kind, e.Goal3);
            g.Settle(Monday + 1000, true);
            Assert.NotNull(g.LastEvent());
            for (int tier = 1; tier <= 3; tier++) Assert.Equal(Err.Ok, g.ClaimEventReward(Game.WeekOfEvent(e), tier, Monday + 2000));
            Assert.Null(g.LastEvent());
            Assert.Equal(1, g.State.Stats.Commendations);
            // A week that reached nothing leaves nothing behind.
            g.Settle(Monday + Week + 1000, true);
            Assert.Null(g.LastEvent());
        }

        // ------------------------------------------------------------------ time

        [Fact]
        public void SettlingAcrossAWeekEndInOnePieceOrManyGivesTheSameState()
        {
            // A research project and a station upgrade still running when the week ends; the game
            // was not started on a whole second, so its ticks do not fall on Monday 00:00.
            long now = Monday - 100_000 + 437;
            var a = Producing(2026, now);
            a.FindResearch(2).Status = ResearchStatus.Done;
            a.FindResearch(3).Status = ResearchStatus.Done;
            a.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, a.StartResearch(GameConfig.ResearchJumpDrive, now));
            Assert.Equal(Err.Ok, a.UpgradeStation(now));
            Assert.True(a.ActiveResearch().EndMs > Monday);
            var b = Clone(a);
            Assert.Equal(Dump(a.State), Dump(b.State));

            long end = Monday + 9 * Hour + 777;
            a.Settle(end, false);
            var rng = new Rng(20);
            long t = now;
            while (t < end) { t = Math.Min(end, t + rng.Range(1, 3 * 3600) * 1000L + rng.Range(0, 999)); b.Settle(t, false); }
            Assert.Equal(WeekT0 + 1, Game.WeekOfEvent(a.CurrentEvent()));
            Assert.Equal(Monday + 437, a.CurrentEvent().StartMs);   // the first tick of the week
            Assert.Equal(Dump(a.State), Dump(b.State));
        }

        [Fact]
        public void AWeekStartingOnALateTickStillGetsTheWholeWeeksGoals()
        {
            // Created 495 ms past a whole second: the week's first tick is 495 ms after Monday 00:00.
            long seed = SeedFor(WeeklyEventKind.FrontierSurvey, WeekT0);
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0 - Week + 495);
            g.Settle(T0, true);
            var e = g.CurrentEvent();
            Assert.Equal(WeeklyEvents.WeekStartMs(WeekT0) + 495, e.StartMs);
            Assert.Equal(g.Config.EventSurveyGoals[0], e.Goal1);
            Assert.Equal(g.Config.EventSurveyGoals[1], e.Goal2);
            Assert.Equal(g.Config.EventSurveyGoals[2], e.Goal3);
        }

        [Fact]
        public void SettlingAcrossTheEndOfTheGraceWeekInOnePieceOrManyGivesTheSameState()
        {
            long seed = SeedFor(WeeklyEventKind.IndustrialInitiative, WeekT0);
            long now = T0 + Hour;
            var a = Producing(seed, now);
            var e = a.CurrentEvent();
            // Every tier reached and none claimed; the station full, so the alloy reward is sold.
            Score(a, e.Kind, e.Goal3);
            a.State.Station.Alloy = a.Plan.StationAlloyCap;
            Assert.Equal(Err.Ok, a.SetSellReserve(Res.Alloy, -1, now));   // keep every delivery: the station stays full
            var b = Clone(a);

            long end = Monday + Week + 5 * Hour + 321;
            long rewarded = a.State.Stats.CreditsRewarded;
            a.Settle(end, false);
            var rng = new Rng(21);
            long t = now;
            while (t < end) { t = Math.Min(end, t + rng.Range(1, 9 * 3600) * 1000L + rng.Range(0, 999)); b.Settle(t, false); }
            Assert.Equal(1, a.State.Stats.Commendations);
            long alloyValue = e.Alloy2 * Units.Alloy * a.MarketPrice(Res.Alloy);
            Assert.Equal(rewarded + (e.Credits1 + e.Credits2 + e.Credits3) * Units.Credits + alloyValue, a.State.Stats.CreditsRewarded);
            Assert.Equal(Dump(a.State), Dump(b.State));
        }

        [Fact]
        public void ALongAbsenceSkipsToTheCurrentWeekWithoutReplayingIt()
        {
            long now = T0 + Hour;
            var a = Producing(99, now);
            var b = Clone(a);
            long end = now + 60 * Week + 5 * Hour;
            var watch = Stopwatch.StartNew();
            a.Settle(end, false);
            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < 3000, "60 weeks took " + watch.ElapsedMilliseconds + " ms");
            var rng = new Rng(22);
            long t = now;
            while (t < end) { t = Math.Min(end, t + rng.Range(1, 21 * 24) * Hour + rng.Range(0, 3_599_999)); b.Settle(t, false); }
            Assert.Equal(Dump(a.State), Dump(b.State));

            var e = a.CurrentEvent();
            Assert.Equal(WeeklyEvents.WeekOf(a.State.LastSettledMs), Game.WeekOfEvent(e));
            Assert.Equal(WeeklyEvents.WeekStartMs(Game.WeekOfEvent(e)), e.StartMs);
            var last = a.LastEvent();
            Assert.True(last == null || Game.WeekOfEvent(last) == Game.WeekOfEvent(e) - 1);
            // The first week ran on the accrual budget; nothing after it produced, so nothing was reached.
            Assert.True(a.State.Stats.EventTiers <= 3, a.State.Stats.EventTiers + " tiers in an absence");
        }

        [Fact]
        public void AClockThatGoesBackwardsChangesNothing()
        {
            var g = Producing(7, T0);
            g.Settle(Monday + Hour, true);
            var e = g.CurrentEvent();
            string dump = Dump(g.State);
            g.Settle(T0, true);
            g.Settle(Monday - Day, false);
            Assert.Equal(dump, Dump(g.State));
            // A command stamped before the last settlement neither restarts nor ends the week.
            int body = Unsurveyed(g);
            Assert.Equal(Err.Ok, g.StartSurvey(body, T0 + Hour));
            Assert.Same(e, g.CurrentEvent());
            Assert.Equal(WeekT0 + 1, Game.WeekOfEvent(g.CurrentEvent()));
            Assert.Equal(Monday + Hour, g.State.LastSettledMs);
        }

        // ------------------------------------------------------------------ saves

        [Fact]
        public void TheEventSurvivesASaveAndLoad()
        {
            long seed = SeedFor(WeeklyEventKind.ScientificBreakthrough, WeekT0);
            var g = Producing(seed, T0);
            var e = g.CurrentEvent();
            Score(g, e.Kind, e.Goal1);
            g.Settle(Monday + 1000, true);
            var copy = Clone(g);
            Assert.Equal(Dump(g.State), Dump(copy.State));
            Assert.Equal(Game.WeekOfEvent(g.CurrentEvent()), Game.WeekOfEvent(copy.CurrentEvent()));
            Assert.Equal(Err.Ok, copy.ClaimEventReward(WeekT0, 1, Monday + 2000));
        }

        [Fact]
        public void OldSavesJoinTheEventOfTheWeekTheyWereLastPlayed()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            Assert.DoesNotContain("EventNow", text);
            var g = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, Json));
            var e = g.CurrentEvent();
            Assert.NotNull(e);
            long last = g.State.LastSettledMs;
            Assert.Equal(WeeklyEvents.WeekOf(last), Game.WeekOfEvent(e));
            Assert.Equal(last, e.StartMs);
            Assert.Equal(WeeklyEvents.KindOf(12345, WeeklyEvents.WeekOf(last)), e.Kind);
            Assert.Equal(g.EventScore(e.Kind), e.Base);
            Assert.Null(g.LastEvent());
            Assert.Equal(0, g.State.Stats.Commendations);
            // Loading twice gives the same state.
            Assert.Equal(Dump(g.State), Dump(Clone(g).State));

            // A v0.19.0 save: the same, from wherever it was left.
            var v019 = Producing(31337, T0 + 30 * Hour);
            v019.State.EventNow = null;
            v019.State.EventLast = null;
            var loaded = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(v019.State), Json));
            Assert.Equal(T0 + 30 * Hour, loaded.CurrentEvent().StartMs);
            Assert.NotNull(loaded.State.EventLast);
            // It then plays on through the weeks like any game.
            loaded.Settle(T0 + 3 * Week, false);
            Assert.Equal(WeeklyEvents.WeekOf(loaded.State.LastSettledMs), Game.WeekOfEvent(loaded.CurrentEvent()));
        }

        [Fact]
        public void EventsCanBeSwitchedOff()
        {
            var c = GameConfig.CreateDefault();
            c.EventsEnabled = false;
            var g = Game.NewGame(c, 3, T0);
            Assert.Null(g.CurrentEvent());
            g.Settle(T0 + 3 * Week, true);
            Assert.Null(g.CurrentEvent());
            Assert.Null(g.LastEvent());
            Assert.Equal(Err.UnknownTarget, g.ClaimEventReward(WeekT0, 1, T0 + 3 * Week));
        }

        // ------------------------------------------------------------------ late game

        [Fact]
        public void AFinishedEmpireCanStillScoreEveryKind()
        {
            long now = T0;
            var g = Producing(12345, now);
            foreach (var r in g.State.Research) r.Status = ResearchStatus.Done;
            g.State.StationLevel = g.Config.StationMaxLevel;
            foreach (var def in g.Config.Megaprojects) g.State.Megaprojects.Add(new MegaprojectState { Id = def.Id, Stages = def.StageCount });
            g.State.Credits = 1_000_000_000L * Units.Credits;
            g.State.Station.Alloy = 5000 * Units.Alloy;
            var before = Scores(g);
            // Nothing left to research, build or upgrade at the station: a jump still opens a system
            // (Frontier Survey) and costs credits (Colony Development) ...
            int target = g.Galaxy.Neighbours(0)[0];
            Assert.Equal(Err.Ok, g.StartJump(target, now));
            now = g.FindMissionForSystem(target).EndMs;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForSystem(target).Id, now));
            // ... and the colonies still deliver alloy and make data.
            g.Settle(now + Hour, true);
            var after = Scores(g);
            for (int k = 1; k <= WeeklyEvents.KindCount; k++) Assert.True(after[k] > before[k], (WeeklyEventKind)k + " cannot move");
        }

        // ------------------------------------------------------------------ the scripted run

        /// <summary>
        /// The SmokeRunner's weekly event section, in the rules alone, for every kind: an action
        /// moves the event's progress, a test grant reaches the first tier, its Claim pays the reward.
        /// </summary>
        [Fact]
        public void TheScriptedRunsEventSectionWorksForEveryKind()
        {
            foreach (WeeklyEventKind kind in new[] { WeeklyEventKind.FrontierSurvey, WeeklyEventKind.IndustrialInitiative, WeeklyEventKind.ScientificBreakthrough, WeeklyEventKind.ColonyDevelopment })
            {
                long now = T0;
                var g = Producing(SeedFor(kind, WeekT0), now);
                var e = g.CurrentEvent();
                Assert.Equal(kind, e.Kind);
                long p0 = g.EventProgress(e);
                switch (kind)
                {
                    case WeeklyEventKind.FrontierSurvey: now = Survey(g, Unsurveyed(g), now); break;
                    case WeeklyEventKind.ColonyDevelopment: Assert.Equal(Err.Ok, g.Upgrade(g.State.Colonies[0].Id, 0, now)); break;
                    default: now += 10 * 60_000; g.Settle(now, true); break;
                }
                long p1 = g.EventProgress(e);
                Assert.True(p1 > p0, kind + ": progress did not move (" + p0 + " -> " + p1 + ")");

                if (p1 < e.Goal1) Score(g, kind, e.Goal1 - p1);
                now += 1000;
                g.Settle(now, true);
                Assert.True(Game.EventTierClaimable(e, 1), kind + ": tier 1 not reached");
                long credits = g.State.Credits;
                Assert.Equal(Err.Ok, g.ClaimEventReward(Game.WeekOfEvent(e), 1, now));
                Assert.True(g.State.Credits >= credits + e.Credits1 * Units.Credits, kind + ": no reward");
                Assert.True(Game.EventTierClaimed(e, 1));
                Assert.False(StringTable.IsMissing(Strings.EventName(kind)));
                Assert.False(StringTable.IsMissing(Strings.EventBlurb(kind)));
                Assert.False(StringTable.IsMissing(Strings.EventProgress(kind, p1, e.Goal3)));
            }
        }

        [Fact]
        public void TheCardsTextResolves()
        {
            Assert.Equal("Frontier Survey", Strings.EventName(WeeklyEventKind.FrontierSurvey));
            Assert.Equal("12 / 80 points", Strings.EventProgress(WeeklyEventKind.FrontierSurvey, 12, 80));
            Assert.Equal("1200 / 30K alloy", Strings.EventProgress(WeeklyEventKind.IndustrialInitiative, 1200 * Units.Alloy, 30_000 * Units.Alloy));
            Assert.Equal("80 / 80 points", Strings.EventProgress(WeeklyEventKind.FrontierSurvey, 95, 80));
            Assert.Equal("6 days left", Strings.DaysLeft(6 * Day + 5 * Hour));
            Assert.Equal("1 day left", Strings.DaysLeft(Day + Hour));
            Assert.Equal("Ends within a day", Strings.DaysLeft(5 * Hour));
            Assert.Equal("Ends within a day", Strings.DaysLeft(-5));
            Assert.Equal("Frontier Survey: tier 2 reached. Its reward waits on the Command tab.", Strings.F("job.event_tier", "Frontier Survey", 2));
            Assert.Equal(1300, WeeklyEvents.RoundUpNice(1234));
            Assert.Equal(87, WeeklyEvents.RoundUpNice(87));
            Assert.Equal(150, WeeklyEvents.RoundUpNice(150));
            Assert.Equal(990_000, WeeklyEvents.RoundUpNice(981_001));
        }
    }
}
