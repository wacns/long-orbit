using System;
using Xunit;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// Locks in the pacing of the v0.14.0 balance pass, the v0.16.0 late game (megaprojects,
    /// auto-sell above a reserve, a later Autonomous Operations), the v0.19.0 anomalies and the
    /// v0.20.0 weekly events, v0.21.0 terraforming, the v0.24.0 build queue and the v0.29.0 opening
    /// (breakpoints; its own first-hour curve is TargetCurveTests) (docs/BALANCE.md). The simulated player
    /// (PacingSim) plays 30 days of game time; these tests check broad bands, not exact numbers,
    /// so ordinary tuning passes but a change that makes a ladder race or stall again fails.
    /// Bands come from five seeds per profile, with margin; each run happens once and is shared.
    /// </summary>
    public class PacingTests
    {
        private const int Days = 30;

        /// <summary>The four runs every band reads: two engaged players, a casual and a daily one.</summary>
        public sealed class Runs
        {
            public PacingResult Engaged, EngagedOther, Casual, Daily;
            /// <summary>The rules the runs played (null: the default rules), for a band that plays more runs.</summary>
            public Func<GameConfig> Config;

            /// <summary>Plays the four runs (in parallel; each is deterministic) with a config, or the default rules.</summary>
            public static Runs For(Func<GameConfig> config)
            {
                var r = new Runs { Config = config };
                System.Threading.Tasks.Parallel.Invoke(
                    () => r.Engaged = PacingSim.Run(2026, Days, PlayerProfile.Engaged, config != null ? config() : null),
                    () => r.EngagedOther = PacingSim.Run(99, Days, PlayerProfile.Engaged, config != null ? config() : null),
                    () => r.Casual = PacingSim.Run(7, Days, PlayerProfile.Casual, config != null ? config() : null),
                    () => r.Daily = PacingSim.Run(2026, Days, PlayerProfile.Daily, config != null ? config() : null));
                return r;
            }
        }

        private static readonly Lazy<Runs> Default = new Lazy<Runs>(() => Runs.For(null));

        // The bands, each a check over the four runs, so a tuning sweep (PacingReport.Sweep) can list
        // the ones a variant breaks. Every [Fact] below runs its band on the default rules.
        public static readonly Tuple<string, Action<Runs>>[] Bands =
        {
            Tuple.Create<string, Action<Runs>>("TheFirstDiscoveryAndContractComeInTheFirstMinutes", FirstMinutes),
            Tuple.Create<string, Action<Runs>>("EveryAuthoredContractIsDoneOnTheFirstDay", ContractsOnDayOne),
            Tuple.Create<string, Action<Runs>>("TheStationIsALongTermGoal", Station),
            Tuple.Create<string, Action<Runs>>("FacilityLevelsLastDaysNotHours", FacilityLevels),
            Tuple.Create<string, Action<Runs>>("ResearchAndColoniesFinishInTheFirstDays", ResearchAndColonies),
            Tuple.Create<string, Action<Runs>>("CommissionsKeepComingWithoutOutgrowingIncome", Commissions),
            Tuple.Create<string, Action<Runs>>("SectorsOpenOverTheMonth", Sectors),
            Tuple.Create<string, Action<Runs>>("MegaprojectsAreTheLateGameCreditSink", Megaprojects),
            Tuple.Create<string, Action<Runs>>("TheAwayLimitMattersUntilTheSecondDay", AwayLimit),
            Tuple.Create<string, Action<Runs>>("AnomaliesGiveExplorationSomethingToDoAndUseUpData", Anomalies),
            Tuple.Create<string, Action<Runs>>("WeeklyEventsRewardTakingPartWithoutDemandingIt", WeeklyEvents),
            Tuple.Create<string, Action<Runs>>("TerraformingIsALongProjectForTheSecondWeekOn", Terraforming),
            Tuple.Create<string, Action<Runs>>("TheBuildQueueStopsADailyPlayerBankingHundredsOfMillions", BuildQueue),
            Tuple.Create<string, Action<Runs>>("NoDayAfterTheFirstPassesWithoutProgress", NoDeadAir),
            Tuple.Create<string, Action<Runs>>("EveryMilestoneIsReachableByAnEngagedPlayer", MilestonesReachable),
        };

        private static PacingResult[] EngagedRuns(Runs x) { return new[] { x.Engaged, x.EngagedOther }; }

        private static PacingResult[] AllRuns(Runs x) { return new[] { x.Engaged, x.EngagedOther, x.Casual, x.Daily }; }

        private static string Why(PacingResult r) { return "seed " + r.Seed + " " + r.Profile + ": " + r.Ladders(); }

        // ------------------------------------------------------------------ the first session

        [Fact]
        public void TheFirstDiscoveryAndContractComeInTheFirstMinutes() { FirstMinutes(Default.Value); }

        public static void FirstMinutes(Runs x)
        {
            foreach (var r in AllRuns(x))
            {
                double firstLight = r.FirstHours("contract", 1);
                // The first world is surveyed within half a minute (a minute before v0.29.0: the first
                // survey takes 5 s now, 20 s before).
                Assert.InRange(firstLight, 0, 0.5 / 60.0);
                Assert.InRange(r.FirstHours("contract", 2), 0, 2 / 60.0);
                // The first session (10-15 minutes) finishes contracts and opens a second colony.
                Assert.InRange(r.FirstHours("colonies", 2), 0, 15 / 60.0);
                Assert.True(r.Count("contract", 15 / 60.0) >= 5, Why(r));
            }
        }

        [Fact]
        public void EveryAuthoredContractIsDoneOnTheFirstDay() { ContractsOnDayOne(Default.Value); }

        public static void ContractsOnDayOne(Runs x)
        {
            foreach (var r in AllRuns(x))
            {
                double all = r.FirstHours("contract", r.Game.Config.Contracts.Count);
                Assert.InRange(all, 0, 3);   // about an hour, as the onboarding was designed
                Assert.True(r.FirstHours("commission") >= 0 && r.FirstHours("commission") < 24, Why(r));
            }
        }

        // ------------------------------------------------------------------ the finite ladders

        [Fact]
        public void TheStationIsALongTermGoal() { Station(Default.Value); }

        public static void Station(Runs x)
        {
            foreach (var r in AllRuns(x))
            {
                // Level 5 within two weeks, level 10 not on the first evening (it was before v0.14.0).
                Assert.True(r.DayStats[13].StationLevel >= 5, Why(r));
                Assert.True(r.DayStats[1].StationLevel <= 9, Why(r));
                Assert.True(r.DayStats[Days - 1].StationLevel == r.Game.Config.StationMaxLevel, Why(r));
            }
            foreach (var r in EngagedRuns(x)) Assert.InRange(r.FirstHours("station", 10), 48, 21 * 24);
            // Since v0.16.0 alloy is sold above a reserve, so saving the 1,735 alloy for level 10 no
            // longer stalls the routes for whole absences: Casual and Daily reach it days earlier
            // (day 3.6-6.6 and 6.5; it was day 10-14 and 14-21). Credits set the date now.
            Assert.True(x.Casual.FirstHours("station", 10) >= 3 * 24, Why(x.Casual));
            Assert.True(x.Daily.FirstHours("station", 10) >= 5 * 24, Why(x.Daily));
        }

        [Fact]
        public void FacilityLevelsLastDaysNotHours() { FacilityLevels(Default.Value); }

        public static void FacilityLevels(Runs x)
        {
            foreach (var r in EngagedRuns(x))
            {
                // Plenty still to build after three days; everything maxed by the end of week three
                // (since v0.21.0 not counting the sites terraforming opens, which are built later).
                Assert.True(r.DayStats[2].LevelsToMax >= 10, Why(r) + ", levels to max on day 3: " + r.DayStats[2].LevelsToMax);
                Assert.Equal(0, r.DayStats[20].LevelsToMax);
                // The first level 10 (usually a generator at 564K) comes at 8 h to day 2 since alloy is
                // sold above a reserve (v0.16.0): no stalled alloy routes in the first evening.
                Assert.True(r.FirstHours("facility", 10) >= 6, Why(r));
            }
            Assert.True(x.Casual.DayStats[6].LevelsToMax >= 10, Why(x.Casual));
        }

        [Fact]
        public void ResearchAndColoniesFinishInTheFirstDays() { ResearchAndColonies(Default.Value); }

        public static void ResearchAndColonies(Runs x)
        {
            foreach (var r in AllRuns(x))
            {
                int projects = r.Game.Config.Research.Count;
                // The whole tree: day 1 (Engaged), 3 (Casual), 5-6 (Daily).
                double limit = (r.Profile == PlayerProfile.Daily ? 10 : 7) * 24;
                Assert.True(r.Count("research", limit) == projects, Why(r));
                Assert.True(r.Count("research", 12) < projects, Why(r));
                Assert.InRange(r.FirstHours("colonies", 5), 0, 3);
            }
        }

        // ------------------------------------------------------------------ the endless tracks

        [Fact]
        public void CommissionsKeepComingWithoutOutgrowingIncome() { Commissions(Default.Value); }

        public static void Commissions(Runs x)
        {
            foreach (var r in EngagedRuns(x))
            {
                Assert.True(r.DayStats[6].Commissions >= 30, Why(r) + ", commissions by day 7: " + r.DayStats[6].Commissions);
                Assert.True(r.DayStats[Days - 1].Commissions >= r.DayStats[14].Commissions + 40, "seed " + r.Seed + ": commissions stall in the second half");
                // Targets level off with income: the last ones take hours, not days (they took 50-75 hours before v0.14.0).
                for (int i = r.CommissionHours.Count - 8; i < r.CommissionHours.Count; i++)
                    Assert.True(r.CommissionHours[i] <= 18, "seed " + r.Seed + ": commission " + i + " took " + r.CommissionHours[i] + " h");
            }
            Assert.True(x.Casual.DayStats[6].Commissions >= 15, Why(x.Casual));
            Assert.True(x.Daily.DayStats[Days - 1].Commissions >= 30, Why(x.Daily));
        }

        [Fact]
        public void SectorsOpenOverTheMonth() { Sectors(Default.Value); }

        public static void Sectors(Runs x)
        {
            foreach (var r in EngagedRuns(x))
            {
                Assert.InRange(r.FirstHours("sector", 2), 0, 4 * 24);
                Assert.InRange(r.FirstHours("sector", 3), 0, 10 * 24);
                Assert.True(r.DayStats[Days - 1].Sector >= 6, Why(r));
            }
            Assert.InRange(x.Casual.FirstHours("sector", 2), 0, 10 * 24);
            Assert.InRange(x.Daily.FirstHours("sector", 2), 0, 14 * 24);
        }

        // ------------------------------------------------------------------ megaprojects (v0.16.0)

        private static long MostBanked(PacingResult r, int fromDay)
        {
            long most = 0;
            for (int d = fromDay; d < r.DayStats.Count; d++) most = Math.Max(most, r.DayStats[d].Credits);
            return most;
        }

        /// <summary>
        /// The worst day from <paramref name="fromDay"/> on of credits banked over what is allowed: 50M,
        /// or 1.2 times the price of the megaproject stage the player starts or queues next
        /// (PacingDay.NextMegaCredits) when that is more, so at most a visit's income on top of the
        /// stage it is saving for. Above 0 when some day banked more; that day in <paramref name="worst"/>.
        /// </summary>
        private static long BankedOverTheLimit(PacingResult r, int fromDay, out string worst)
        {
            long most = long.MinValue;
            worst = "";
            for (int d = fromDay; d < r.DayStats.Count; d++)
            {
                long limit = Math.Max(50L * 1_000_000, r.DayStats[d].NextMegaCredits * 6 / 5) * Units.Credits;
                long over = r.DayStats[d].Credits - limit;
                if (over <= most) continue;
                most = over;
                worst = "day " + d + ": " + PacingResult.Short(r.DayStats[d].Credits) + " banked, next stage " + PacingResult.Short(r.DayStats[d].NextMegaCredits * Units.Credits);
            }
            return most;
        }

        [Fact]
        public void MegaprojectsAreTheLateGameCreditSink() { Megaprojects(Default.Value); }

        public static void Megaprojects(Runs x)
        {
            foreach (var r in EngagedRuns(x))
            {
                // The first stage in the first twelve days, not in the first session. v0.29.0: it was
                // the first week (day 1.0-1.1 in v0.27); with stages at twice the price the engaged
                // player finishes the station first and starts one on day 4.6-10.6 across five seeds
                // (docs/BALANCE.md).
                Assert.InRange(r.FirstHours("mega", 1), 12, 12 * 24);
                // At least one whole project and ten stages in the month (two to three and 13-19).
                // v0.30.1: the ten stages are the median of this run and four redraws of its session
                // times (PacingNoise.SessionSalt 1-4), the same rules. With the v0.30.0 rules seed 2026
                // builds 14 stages, but 9 when the player is given one minute of income at hour 30 or
                // hour 100, and 10 on two of eight redraws: a single run's count moves by more than the
                // band's margin with no rule changed, so one run cannot tell a rules change from the
                // simulated player's path (docs/BALANCE.md, v0.30.1).
                Assert.True(r.DayStats[Days - 1].MegaComplete >= 1, Why(r));
                var stages = new int[5];
                stages[0] = r.DayStats[Days - 1].MegaStages;
                System.Threading.Tasks.Parallel.For(1, 5, k =>
                    stages[k] = PacingSim.Run(r.Seed, Days, r.Profile, x.Config != null ? x.Config() : null, false, PacingBot.Current, VerbPlay.None,
                                              new PacingNoise { SessionSalt = k }).DayStats[Days - 1].MegaStages);
                var sorted = (int[])stages.Clone();
                Array.Sort(sorted);
                Assert.True(sorted[2] >= 10, Why(r) + ", stages by day 30 (this run, then four session redraws): " + string.Join(" ", stages));
                // Credits no longer pile up: an engaged player banked 50-110M from week two in v0.15.0.
                // v0.30.1: at most 50M, or the next stage's price and a visit's income (1.2 times) when
                // that is more. The fixed 50M was set when stages cost half as much (v0.16.0); since
                // v0.29.0 a stage costs 8M to 52M, plus 25% for every project already complete, so the
                // fifth stage of a later project costs 65-91M and saving for it banks more than 50M.
                // With the v0.30.0 rules seed 99 banked 34-60M across eight redraws of its session times,
                // every peak at or just above the stage being saved for (docs/BALANCE.md, v0.30.1).
                string worst;
                Assert.True(BankedOverTheLimit(r, 10, out worst) <= 0, Why(r) + ", most banked after day 10: " + PacingResult.Short(MostBanked(r, 10)) + "; the worst day against the limit: " + worst);
            }
            // Casual players build most of them (4-6 projects); daily players queue a day's worth (v0.24.0).
            Assert.True(x.Casual.DayStats[Days - 1].MegaComplete >= 3, Why(x.Casual));
            // 250M since v0.19.0 (was 150M). Casual megaprojects wait on alloy, and where the alloy
            // runs short is chaotic: across five seeds casual players banked 37-218M on day 29 in
            // v0.16.0 and 59-247M in v0.19.0, and seed 7 alone moved from 58M to 159M with the
            // anomaly actions switched off (only the extra research project). docs/BALANCE.md.
            // v0.29.0: unless everything is built (nothing left to spend on), as for the build queue: the
            // casual player finishes all six projects in the month (25 stages in v0.27, 30 now).
            Assert.True(x.Casual.DayStats[Days - 1].Credits <= 250L * 1_000_000 * Units.Credits || x.Casual.EverythingBuilt(), Why(x.Casual));
            Assert.True(x.Daily.DayStats[Days - 1].MegaComplete >= 1, Why(x.Daily));
        }

        [Fact]
        public void TheAwayLimitMattersUntilTheSecondDay() { AwayLimit(Default.Value); }

        public static void AwayLimit(Runs x)
        {
            // Autonomous Operations (24 h away) is a goal for the end of the first day since v0.16.0
            // (it used to land 45 minutes in): it needs the Colonial Charter and the Sector Gate.
            var seen = new System.Text.StringBuilder();
            foreach (var r in AllRuns(x))
            {
                double at = r.FirstHours("research", "Autonomous Operations");
                seen.Append(r.Profile).Append(' ').Append(r.Seed).Append(": ").Append(at.ToString("0.0")).Append(" h; ");
                double from = r.Profile == PlayerProfile.Engaged ? 8 : r.Profile == PlayerProfile.Casual ? 12 : 20;
                double to = r.Profile == PlayerProfile.Engaged ? 3 * 24 : r.Profile == PlayerProfile.Casual ? 5 * 24 : 8 * 24;
                Assert.True(at >= from && at <= to, "Autonomous Operations outside its band: " + seen);
            }
            // A once-a-day player still feels the 12-hour cap before then.
            double capped = 0;
            foreach (var d in x.Daily.DayStats) capped += d.CappedHours;
            Assert.True(capped >= 6 && capped <= 120, "daily player's capped hours: " + capped.ToString("0.0") + " (" + seen + ")");
        }

        // ------------------------------------------------------------------ anomalies (v0.19.0)

        [Fact]
        public void AnomaliesGiveExplorationSomethingToDoAndUseUpData() { Anomalies(Default.Value); }

        public static void Anomalies(Runs x)
        {
            foreach (var r in EngagedRuns(x))
            {
                // The first result is chosen by the end of the second day (hour 32-33 in practice:
                // Anomaly Science comes last in the research order).
                double first = r.FirstHours("anomaly");
                Assert.True(first > 0 && first <= 48, Why(r) + ", first anomaly result at " + first.ToString("0.0") + " h");
                // Something to check in for all month: 25 or more analyses (the Xenologist milestone).
                Assert.True(r.DayStats[Days - 1].AnomaliesAnalysed >= 25, Why(r) + ", analysed " + r.DayStats[Days - 1].AnomaliesAnalysed);
                // The data pile-up is gone: v0.16.0 banked 5.8M (seed 99) and 8.6M (seed 2026) on day 29.
                Assert.True(r.DayStats[Days - 1].Data <= 2_000_000, Why(r) + ", data on day 29: " + r.DayStats[Days - 1].Data);
                // ... without starving the research tree: the anomaly bands above (megaprojects,
                // Autonomous Operations) still hold, and the whole tree is done on day 1-2.
                Assert.True(r.FirstHours("research", "Anomaly Science") <= 2 * 24, Why(r));
            }
            // Players who look in less often still get there, later.
            Assert.InRange(x.Casual.FirstHours("anomaly"), 0, 7 * 24);
            Assert.InRange(x.Daily.FirstHours("anomaly"), 0, 12 * 24);
        }

        // ------------------------------------------------------------------ weekly events (v0.20.0)

        [Fact]
        public void WeeklyEventsRewardTakingPartWithoutDemandingIt() { WeeklyEvents(Default.Value); }

        public static void WeeklyEvents(Runs x)
        {
            foreach (var r in AllRuns(x))
            {
                // The game starts on a Friday at 08:00 UTC: a 64-hour opener and three whole weeks end
                // within the 30 days, and a fifth week is under way.
                var ended = r.EndedWeeks();
                Assert.True(ended.Count == 4, Why(r) + ", weeks: " + r.DescribeWeeks());
                Assert.Equal(PacingSim.StartMs, ended[0].StartMs);
                var kinds = new System.Collections.Generic.HashSet<WeeklyEventKind>();
                foreach (var w in ended) kinds.Add(w.Kind);
                Assert.Equal(4, kinds.Count);   // the four kinds take turns
                Assert.True(r.Count("event", Days * 24) > 0, "seed " + r.Seed + " " + r.Profile + " claimed no event reward");
            }
            // An engaged player completes all three tiers of most weeks (every week of these seeds).
            foreach (var r in EngagedRuns(x))
            {
                int full = 0;
                foreach (var w in r.EndedWeeks()) if (w.TiersReached == 3) full++;
                Assert.True(full >= 3, "seed " + r.Seed + ": " + r.DescribeWeeks());
            }
            // Once a day is enough for the first tier every week; the third may need more.
            foreach (var w in x.Daily.EndedWeeks()) Assert.True(w.TiersReached >= 1, "daily: " + x.Daily.DescribeWeeks());
            foreach (var w in x.Casual.EndedWeeks()) Assert.True(w.TiersReached >= 1, "casual: " + x.Casual.DescribeWeeks());
        }

        // ------------------------------------------------------------------ terraforming (v0.21.0)

        [Fact]
        public void TerraformingIsALongProjectForTheSecondWeekOn() { Terraforming(Default.Value); }

        public static void Terraforming(Runs x)
        {
            foreach (var r in AllRuns(x))
            {
                // Not in the first days: it needs the last research project, and this player
                // finishes the station first (the first stage ends on day 4.7-11.6 across five seeds).
                double first = r.FirstHours("terraform");
                Assert.True(first >= 3 * 24, Why(r) + ", first terraforming stage at " + first.ToString("0.0") + " h");
                // Something to come back to for weeks: two to five worlds in the month.
                Assert.True(r.DayStats[Days - 1].WorldsTerraformed >= 2, Why(r) + ", worlds terraformed: " + r.DayStats[Days - 1].WorldsTerraformed);
            }
            // An engaged player completes a world in the second week (day 9.6-15.9 across five seeds;
            // seed 7 reaches station level 10 last, on day 11.4) ...
            foreach (var r in EngagedRuns(x)) Assert.InRange(r.FirstHours("terraformed", 1), 0, 17 * 24);
            // ... a casual player has a stage done within ten days (day 4.7-7.1), a daily one a world within 16 (day 12.1-12.2).
            Assert.InRange(x.Casual.FirstHours("terraform", 1), 0, 10 * 24);
            Assert.InRange(x.Daily.FirstHours("terraformed", 1), 0, 16 * 24);
        }

        // ------------------------------------------------------------------ the build queue (v0.24.0)

        [Fact]
        public void TheBuildQueueStopsADailyPlayerBankingHundredsOfMillions() { BuildQueue(Default.Value); }

        public static void BuildQueue(Runs x)
        {
            // v0.23.0: daily players banked 227-411M on day 29, one stage of each kind a visit. With
            // the queue (five seeds): 26-72M, or 242M for the one seed with every megaproject and
            // world already done (nothing left to spend on).
            var daily = x.Daily;
            long limit = 100L * 1_000_000 * Units.Credits;
            Assert.True(daily.DayStats[Days - 1].Credits <= limit || daily.EverythingBuilt(), Why(daily) + ", banked on day 29: " + PacingResult.Short(daily.DayStats[Days - 1].Credits));
            Assert.True(MostBanked(daily, 10) <= limit || daily.EverythingBuilt(), Why(daily) + ", most banked after day 10: " + PacingResult.Short(MostBanked(daily, 10)));
            // It uses the queue (4-10 megaproject and 2-5 terraforming stages in the month; alloy for
            // the dearer stages is what limits it), and builds more (17-23 megaproject stages by day
            // 29 before, 27-30 now).
            Assert.True(daily.MegaQueued >= 3 && daily.TerraformQueued >= 2, "daily queued " + daily.MegaQueued + " megaproject and " + daily.TerraformQueued + " terraforming stages");
            Assert.True(daily.DayStats[Days - 1].MegaStages >= 25, Why(daily) + ", stages by day 30: " + daily.DayStats[Days - 1].MegaStages);
            // ... without rushing: nothing queued before megaprojects open, no terraforming in the
            // first days (TerraformingIsALongProjectForTheSecondWeekOn), and the last project not
            // complete in the first two weeks.
            Assert.True(daily.FirstHours("megaproject", 6) < 0 || daily.FirstHours("megaproject", 6) >= 14 * 24, Why(daily));

            // Casual players bank less than before (17-59M on day 29 across five seeds; now 10-43M,
            // or 279M for the seed that built everything, 304M before).
            var casual = x.Casual;
            Assert.True(casual.DayStats[Days - 1].Credits <= limit || casual.EverythingBuilt(), Why(casual));
            // Engaged players look in every few hours and seldom need it: they play as before
            // (MegaprojectsAreTheLateGameCreditSink keeps them under 50M after day 10).
            foreach (var r in EngagedRuns(x)) Assert.True(r.MegaQueued <= 20, "seed " + r.Seed + " queued " + r.MegaQueued + " megaproject stages");
        }

        // ------------------------------------------------------------------ no dead air

        [Fact]
        public void NoDayAfterTheFirstPassesWithoutProgress() { NoDeadAir(Default.Value); }

        public static void NoDeadAir(Runs x)
        {
            foreach (var r in new[] { x.Engaged, x.EngagedOther, x.Casual })
            {
                double from;
                double quiet = r.LongestQuietHours(24, out from);
                Assert.True(quiet < 24, "seed " + r.Seed + " " + r.Profile + ": " + quiet.ToString("0.0") + " h with nothing new from hour " + from.ToString("0"));
            }
            foreach (var r in EngagedRuns(x))
            {
                int empty = 0, checkIns = 0;
                for (int d = 1; d < r.DayStats.Count; d++) { empty += r.DayStats[d].EmptyCheckIns; checkIns += r.DayStats[d].CheckIns; }
                // At most a third: since v0.16.0 an engaged player saves for megaproject stages of
                // 4-50M, so some check-ins only find the stage under way (it was a quarter while
                // credits simply piled up).
                Assert.True(empty * 3 <= checkIns, "seed " + r.Seed + ": " + empty + " of " + checkIns + " check-ins had nothing to do");
            }
        }

        [Fact]
        public void EveryMilestoneIsReachableByAnEngagedPlayer() { MilestonesReachable(Default.Value); }

        public static void MilestonesReachable(Runs x)
        {
            // The catch milestones (v0.30.0, kind TransientsCaught) need catches, which this player
            // (PacingSim with no verb play) never makes; VerbBandTests checks an active month reaches them.
            int reachable = 0;
            foreach (var m in Milestones.All) if (m.Kind != MilestoneKind.TransientsCaught) reachable++;
            foreach (var r in EngagedRuns(x))
            {
                Assert.Equal(reachable, r.Count("milestone", Days * 24));
                // ... but not all in the first few days.
                Assert.True(r.Count("milestone", 3 * 24) < reachable, Why(r));
            }
        }

        [Fact]
        public void TheSimulationIsDeterministic()
        {
            var again = PacingSim.Run(2026, 3, PlayerProfile.Engaged);
            var first = Default.Value.Engaged;
            int n = 0;
            foreach (var e in again.Events)
            {
                if (e.AtMs >= 3 * 24 * 3600_000L) break;
                Assert.Equal(first.Events[n].AtMs, e.AtMs);
                Assert.Equal(first.Events[n].Label, e.Label);
                n++;
            }
            Assert.True(n > 50);
        }
    }
}
