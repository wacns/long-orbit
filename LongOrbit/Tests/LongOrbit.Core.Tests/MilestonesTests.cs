using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Milestones (v0.13.0): permanent achievements reached on settlement or after a command, each
    /// with a one-time reward claimed by ClaimMilestone. Also the lifetime counters they read.
    /// </summary>
    public class MilestonesTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        // ------------------------------------------------------------------ helpers

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Clone(Game g)
        {
            return Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
        }

        private static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        private static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            var m = g.FindMissionForBody(bodyId);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            return now;
        }

        /// <summary>A home colony with a generator and an extractor running, an ore route and spare money.</summary>
        private static Game ColonyGame(out long now, out Colony colony)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            now = T0;
            g.State.Credits = 50_000 * Units.Credits;
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            g.State.ResearchData = 2000 * Units.Data;
            g.State.Station.Alloy = 500 * Units.Alloy;
            int rocky = BodyOfType(g, BodyType.Rocky);
            now = Survey(g, rocky, now);
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            colony = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now));
            now += 60_000;
            g.Settle(now, true);
            Ship hauler = null;
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) hauler = s;
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony.Id, 0, Res.Ore, now));
            return g;
        }

        private static bool HasMilestoneLine(SettleReport report, int id)
        {
            string line = Strings.F("job.milestone_reached", Strings.MilestoneName(id));
            foreach (var l in report.Completed) if (l == line) return true;
            return false;
        }

        private static int CountMilestoneLines(SettleReport report)
        {
            int n = 0;
            foreach (var l in report.Completed) if (l.StartsWith("Milestone reached: ", StringComparison.Ordinal)) n++;
            return n;
        }

        /// <summary>Puts the state into one that meets the milestone, through the counters and lists it reads.</summary>
        private static void Satisfy(Game g, MilestoneDef d)
        {
            var s = g.State;
            switch (d.Kind)
            {
                case MilestoneKind.Surveys: s.Stats.Surveys = d.Target; break;
                case MilestoneKind.SystemsOpen:
                    for (int i = s.Systems.Count; i < d.Target; i++) s.Systems.Add(new SystemState { Index = i, GenVersion = 1 });
                    break;
                case MilestoneKind.Sector:
                    s.Systems.Add(new SystemState { Index = GalaxyGenerator.EntryStarOf((int)d.Target - 1), GenVersion = 1 });
                    break;
                case MilestoneKind.Scouts:
                    while (g.CountScouts() < d.Target) s.Ships.Add(new Ship { Id = s.NextId++, Role = ShipRole.Scout });
                    break;
                case MilestoneKind.Colonies:
                    while (s.Colonies.Count < d.Target) s.Colonies.Add(new Colony { Id = s.NextId++, BodyId = 900 + s.Colonies.Count });
                    break;
                case MilestoneKind.FacilitiesBuilt: s.Stats.FacilitiesBuilt = d.Target; break;
                case MilestoneKind.FacilityLevel: s.Stats.HighestFacilityLevel = d.Target; break;
                case MilestoneKind.Upgrades: s.Stats.UpgradesCompleted = d.Target; break;
                case MilestoneKind.StationLevel: s.StationLevel = (int)d.Target; break;
                case MilestoneKind.CreditsEarned: s.Stats.CreditsIncome = d.Target * Units.Credits; break;
                case MilestoneKind.OreMined: s.Stats.OreExtracted = d.Target * Units.Ore; break;
                case MilestoneKind.AlloyDelivered: s.Stats.AlloyDelivered = d.Target * Units.Alloy; break;
                case MilestoneKind.AllContracts: s.ContractIndex = g.Config.Contracts.Count; break;
                case MilestoneKind.Commissions: s.Stats.CommissionsCompleted = d.Target; break;
                case MilestoneKind.ResearchBranch:
                    foreach (var r in g.Config.Research) if (r.Branch == d.Branch) g.FindResearch(r.Id).Status = ResearchStatus.Done;
                    break;
                case MilestoneKind.ResearchProjects:
                    for (int i = 0; i < d.Target; i++) s.Research[i].Status = ResearchStatus.Done;
                    break;
                case MilestoneKind.AnomaliesFound: s.Stats.AnomaliesFound = d.Target; break;
                case MilestoneKind.AnomaliesAnalysed: s.Stats.AnomaliesAnalysed = d.Target; break;
                case MilestoneKind.EventsEntered: s.Stats.EventsEntered = d.Target; break;
                case MilestoneKind.Commendations: s.Stats.Commendations = d.Target; break;
                case MilestoneKind.TerraformStages: s.Stats.TerraformStages = d.Target; break;
                case MilestoneKind.WorldsTerraformed: s.Stats.WorldsTerraformed = d.Target; break;
                case MilestoneKind.TransientsCaught: s.Stats.TransientsCaught = d.Target; break;
                default: throw new InvalidOperationException("no way to satisfy " + d.Kind);
            }
        }

        // ------------------------------------------------------------------ catalogue and strings

        [Fact]
        public void CatalogueIsValidWithUniqueIdsAndResolvingText()
        {
            Assert.Null(Milestones.Validate());
            // 44 since v0.30.0: the catch milestones 41-44 (Spotter, Comet Chaser, Salvager, Long Watch).
            // 47 since v0.31.0: the ladder milestones 45-47 (Summit, Zenith, Apex at levels 15, 20, 25).
            Assert.Equal(47, Milestones.All.Count);
            var ids = new HashSet<int>();
            var names = new HashSet<string>();
            foreach (var d in Milestones.All)
            {
                Assert.True(ids.Add(d.Id), "milestone id " + d.Id + " is used twice");
                Assert.Same(d, Milestones.Find(d.Id));
                string name = Strings.MilestoneName(d.Id), goal = Strings.MilestoneGoal(d);
                Assert.Equal(d.Name, name);
                Assert.True(names.Add(name), "milestone name " + name + " is used twice");
                Assert.False(StringTable.IsMissing(goal), "goal of milestone " + d.Id + " is missing: " + goal);
                Assert.DoesNotContain("{", goal);
                Assert.False(StringTable.IsMissing(Strings.F("job.milestone_reached", name)));
                Assert.False(StringTable.IsMissing(Strings.T("hud.empire.tier." + d.Tier)));
                Assert.True(d.RewardCredits + d.RewardData > 0, "milestone " + d.Id + " has no reward");
            }
            Assert.Null(Milestones.Find(0));
            Assert.Null(Milestones.Find(99999));
            Assert.Equal("Survey 25 worlds", Strings.MilestoneGoal(Milestones.Find(2)));
            Assert.Equal("Earn 100M credits in total", Strings.MilestoneGoal(Milestones.Find(22)));
            Assert.Equal("Research every Industry project", Strings.MilestoneGoal(Milestones.Find(32)));
            Assert.Equal("Milestone reached: Pathfinder", Strings.F("job.milestone_reached", Strings.MilestoneName(1)));
        }

        [Fact]
        public void StringsCoverEveryKindAndTheEmpireCard()
        {
            foreach (MilestoneKind kind in Enum.GetValues(typeof(MilestoneKind)))
                Assert.True(Strings.English.Has(Strings.MilestoneGoalKey(kind)), "no goal text for " + kind);
            foreach (var d in Milestones.All) Assert.True(Strings.English.Has(Strings.MilestoneKey(d.Id) + ".name"));
            string[] hud =
            {
                "hud.empire.title", "hud.empire.systems", "hud.empire.colonies", "hud.empire.colonies_value", "hud.empire.surveyed",
                "hud.empire.sector", "hud.empire.credits", "hud.empire.age", "hud.empire.milestones", "hud.empire.count",
                "hud.empire.claim_detail", "hud.empire.claim", "hud.empire.progress", "hud.empire.next", "hud.empire.all_done",
                "job.milestone_reached",
            };
            foreach (string key in hud) Assert.True(Strings.English.Has(key), key + " is missing");
            Assert.Equal("12 / 25", Strings.F("hud.empire.progress", 12, 25));
            Assert.Equal("4 of 33 reached", Strings.F("hud.empire.count", 4, 33));
            Assert.Equal("Survey 5 worlds  -  reward 300 cr + 15 data", Strings.F("hud.empire.claim_detail", Strings.MilestoneGoal(Milestones.Find(1)), "300 cr + 15 data"));
        }

        // ------------------------------------------------------------------ conditions

        [Fact]
        public void EveryConditionCanBeMetWithinTheGamesLimits()
        {
            var c = GameConfig.CreateDefault();
            int colonySlots = 0, scoutSlots = 0, maxFacilityLevel = 0;
            foreach (var r in c.Research)
            {
                if (r.Effect == EffectKind.ColonySlots) colonySlots += r.Value;
                if (r.Effect == EffectKind.ScoutSlots) scoutSlots += r.Value;
            }
            foreach (var f in c.Facilities.Values) maxFacilityLevel = Math.Max(maxFacilityLevel, f.MaxLevel);

            foreach (var d in Milestones.All)
            {
                // Capped quantities: the target must be reachable in the real game.
                switch (d.Kind)
                {
                    case MilestoneKind.Colonies: Assert.InRange(d.Target, 1, c.MaxColonies + colonySlots); break;
                    case MilestoneKind.Scouts: Assert.InRange(d.Target, 2, c.MaxScouts + scoutSlots); break;
                    case MilestoneKind.StationLevel: Assert.InRange(d.Target, 2, c.StationMaxLevel); break;
                    case MilestoneKind.FacilityLevel: Assert.InRange(d.Target, 2, maxFacilityLevel); break;
                    case MilestoneKind.ResearchProjects: Assert.InRange(d.Target, 1, c.Research.Count); break;
                    case MilestoneKind.ResearchBranch: Assert.NotEmpty(c.ResearchInBranch(d.Branch)); break;
                    case MilestoneKind.AllContracts: Assert.NotEmpty(c.Contracts); break;
                    default: Assert.True(d.Target > 0, "milestone " + d.Id + " has no target"); break;
                }

                // And the evaluator unlocks it once the state shows it, on the next settlement.
                var g = Game.NewGame(GameConfig.CreateDefault(), 7, T0);
                Assert.False(g.MilestoneMet(d), "milestone " + d.Id + " is met by a new game");
                Satisfy(g, d);
                Assert.True(g.MilestoneMet(d), "milestone " + d.Id + " (" + Strings.MilestoneGoal(d) + ") cannot be met");
                var p = g.MilestoneProgress(d);
                Assert.True(p[0] >= p[1] && p[1] > 0);
                var report = g.Settle(T0 + 1000, true);
                Assert.True(g.IsMilestoneUnlocked(d.Id), "milestone " + d.Id + " did not unlock");
                Assert.True(g.MilestoneClaimable(d.Id));
                Assert.True(HasMilestoneLine(report, d.Id), "no report line for milestone " + d.Id);
            }
        }

        [Fact]
        public void ANewGameHasReachedNothing()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 3, T0);
            var report = g.Settle(T0 + 60_000, true);
            Assert.Empty(g.State.MilestonesUnlocked);
            Assert.Empty(g.State.MilestonesClaimed);
            Assert.Equal(0, CountMilestoneLines(report));
            Assert.Equal(0, g.CountClaimableMilestones());
            foreach (var d in Milestones.All) Assert.False(g.MilestoneClaimable(d.Id));
        }

        [Fact]
        public void ProgressReadsTheStateAsWellAsTheLifetimeCounters()
        {
            long now;
            Colony colony;
            var g = ColonyGame(out now, out colony);
            // Facilities that stand count even though no counter saw them (as in an older save).
            g.State.Stats.FacilitiesBuilt = 0;
            g.State.Stats.HighestFacilityLevel = 0;
            colony.Facilities[1].Level = 4;
            Assert.Equal(2, g.MilestoneProgress(Milestones.Find(13))[0]);
            Assert.Equal(4, g.MilestoneProgress(Milestones.Find(15))[0]);
            Assert.Equal(3, g.MilestoneProgress(Milestones.Find(17))[0]);
            // A demolished facility keeps its record.
            g.State.Stats.HighestFacilityLevel = 6;
            Assert.Equal(6, g.MilestoneProgress(Milestones.Find(15))[0]);
            // Commissions count from ContractIndex too.
            g.State.ContractIndex = g.Config.Contracts.Count + 3;
            Assert.Equal(3, g.MilestoneProgress(Milestones.Find(28))[0]);
            var all = g.MilestoneProgress(Milestones.Find(27));
            Assert.Equal(g.Config.Contracts.Count, all[0]);
            Assert.Equal(g.Config.Contracts.Count, all[1]);
            // Branches: the target is the number of projects in the branch.
            Assert.Equal(g.Config.ResearchInBranch(ResearchBranch.Development).Count, g.MilestoneProgress(Milestones.Find(33))[1]);
            // Sectors count from 1.
            Assert.Equal(1, g.FurthestSector());
        }

        // ------------------------------------------------------------------ unlocking

        [Fact]
        public void MilestonesUnlockOnSettlementAndAreReportedOnce()
        {
            long now;
            Colony colony;
            var g = ColonyGame(out now, out colony);
            var prospector = Milestones.Find(23);   // mine 10K ore
            g.State.Stats.OreExtracted = (prospector.Target - 1) * Units.Ore;
            g.Settle(now, true);
            Assert.False(g.IsMilestoneUnlocked(prospector.Id));

            var report = g.Settle(now + 600_000, true);
            Assert.True(g.IsMilestoneUnlocked(prospector.Id));
            Assert.True(g.MilestoneClaimable(prospector.Id));
            Assert.False(g.IsMilestoneClaimed(prospector.Id));
            Assert.True(HasMilestoneLine(report, prospector.Id));
            Assert.Contains("Milestone reached: Prospector", report.Completed);

            var again = g.Settle(now + 1_200_000, true);
            Assert.False(HasMilestoneLine(again, prospector.Id));
            Assert.Single(g.State.MilestonesUnlocked, prospector.Id);
        }

        [Fact]
        public void MilestonesUnlockAfterACommandAndAreReportedByTheNextSettlement()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long now = T0;
            g.State.Stats.Surveys = 4;
            g.Settle(now, true);
            Assert.False(g.IsMilestoneUnlocked(1));

            int rocky = BodyOfType(g, BodyType.Rocky);
            Assert.Equal(Err.Ok, g.StartSurvey(rocky, now));
            now += g.SurveySeconds(rocky) * 1000L + 1000;
            g.Settle(now, true);
            Assert.False(g.IsMilestoneUnlocked(1));
            var m = g.FindMissionForBody(rocky);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            // Unlocked by the command itself ...
            Assert.Equal(5, g.State.Stats.Surveys);
            Assert.True(g.IsMilestoneUnlocked(1));
            // ... a later command's own settlement does not swallow the notice ...
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Alloy, true, now));
            // ... and the next settlement report carries it, once.
            var report = g.Settle(now, true);
            Assert.True(HasMilestoneLine(report, 1));
            Assert.Equal(1, CountMilestoneLines(report));
            Assert.Equal(new List<int> { 1 }, report.Milestones);
            var later = g.Settle(now + 1000, true);
            Assert.Equal(0, CountMilestoneLines(later));
            Assert.Empty(later.Milestones);
        }

        // ------------------------------------------------------------------ claiming

        [Fact]
        public void AClaimGrantsTheRewardOnceAndFailedClaimsChangeNothing()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            long now = T0 + 5000;
            var trader = Milestones.Find(20);   // earn 10K credits
            var pathfinder = Milestones.Find(1);
            g.State.Stats.CreditsIncome = trader.Target * Units.Credits;
            g.Settle(now, true);
            Assert.True(g.MilestoneClaimable(trader.Id));
            Assert.Equal(1, g.CountClaimableMilestones());

            // Failures first: not reached, unknown, and nothing changes.
            string before = Dump(g.State);
            Assert.Equal(Err.PrerequisiteMissing, g.ClaimMilestone(pathfinder.Id, now));
            Assert.Equal(Err.UnknownTarget, g.ClaimMilestone(99999, now));
            Assert.Equal(Err.UnknownTarget, g.ClaimMilestone(0, now));
            Assert.Equal(before, Dump(g.State));

            long credits = g.State.Credits, data = g.State.ResearchData, rewarded = g.State.Stats.CreditsRewarded;
            Assert.Equal(Err.Ok, g.ClaimMilestone(trader.Id, now));
            Assert.Equal(credits + trader.RewardCredits * Units.Credits, g.State.Credits);
            Assert.Equal(data + trader.RewardData * Units.Data, g.State.ResearchData);
            Assert.Equal(rewarded + trader.RewardCredits * Units.Credits, g.State.Stats.CreditsRewarded);
            Assert.True(g.IsMilestoneClaimed(trader.Id));
            Assert.False(g.MilestoneClaimable(trader.Id));
            Assert.Equal(0, g.CountClaimableMilestones());
            // Rewards are not sales or lab output: commissions measuring those must not move.
            Assert.Equal(trader.Target * Units.Credits, g.State.Stats.CreditsIncome);
            Assert.Equal(0, g.State.Stats.DataProduced);

            string claimed = Dump(g.State);
            Assert.Equal(Err.AlreadyDone, g.ClaimMilestone(trader.Id, now));
            Assert.Equal(claimed, Dump(g.State));
            Assert.Equal(new List<int> { trader.Id }, g.State.MilestonesClaimed);
        }

        [Fact]
        public void ClaimingStaysSortedAndSurvivesASave()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            long now = T0 + 5000;
            foreach (int id in new[] { 30, 4, 20, 13 }) Satisfy(g, Milestones.Find(id));
            g.Settle(now, true);
            Assert.Equal(new List<int> { 4, 13, 20, 30 }, g.State.MilestonesUnlocked);
            foreach (int id in new[] { 20, 4, 30 }) Assert.Equal(Err.Ok, g.ClaimMilestone(id, now));
            Assert.Equal(new List<int> { 4, 20, 30 }, g.State.MilestonesClaimed);

            var copy = Clone(g);
            Assert.Equal(Dump(g.State), Dump(copy.State));
            Assert.True(copy.MilestoneClaimable(13));
            Assert.Equal(Err.AlreadyDone, copy.ClaimMilestone(20, now));
            Assert.Equal(Err.Ok, copy.ClaimMilestone(13, now));
        }

        // ------------------------------------------------------------------ settlement invariant

        [Fact]
        public void OneLongSettlementEqualsManySmallOnesWithMilestones()
        {
            long now;
            Colony colony;
            var g = ColonyGame(out now, out colony);
            // Two milestones that unlock during the interval, the higher id first:
            // 30 (five research projects) after 40 seconds, 15 (a facility at level 5) after two hours.
            Assert.Equal(Err.Ok, g.StartResearch(1, now));
            g.FindResearch(1).EndMs = now + 1000;
            now += 2000;
            g.Settle(now, true);
            Assert.True(g.IsResearched(1));
            g.State.Research[2].Status = ResearchStatus.Done;    // research 3
            g.FindResearch(5).Status = ResearchStatus.Done;
            g.FindResearch(8).Status = ResearchStatus.Done;
            Assert.Equal(4, g.CountResearchDone());
            Assert.Equal(Err.Ok, g.StartResearch(2, now));
            g.FindResearch(2).EndMs = now + 40_000;

            colony.Facilities[1].Level = 4;
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 1, now));
            colony.Facilities[1].UpgradeEndMs = now + 2 * 3600_000L + 500;
            g.State.Stats.HighestFacilityLevel = 4;
            g.Settle(now, true);   // evaluate the hand-made state before copying it
            Assert.False(g.IsMilestoneUnlocked(30));
            Assert.False(g.IsMilestoneUnlocked(15));

            var pieces = Clone(g);
            Assert.Equal(Dump(g.State), Dump(pieces.State));

            long end = now + 5 * 3600_000L + 12_345;
            var whole = g.Settle(end, false);
            Assert.True(HasMilestoneLine(whole, 30));
            Assert.True(HasMilestoneLine(whole, 15));

            var order = new List<int>();
            var rng = new Rng(4711);
            long t = now;
            int settlements = 0;
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, 600_000));
                var before = new List<int>(pieces.State.MilestonesUnlocked);
                pieces.Settle(t, false);
                foreach (int id in pieces.State.MilestonesUnlocked) if (!before.Contains(id)) order.Add(id);
                settlements++;
            }
            Assert.True(settlements > 20);
            Assert.True(order.IndexOf(30) >= 0 && order.IndexOf(15) > order.IndexOf(30), "unlock order " + string.Join(",", order));
            Assert.Equal(Dump(g.State), Dump(pieces.State));
            Assert.True(g.IsMilestoneUnlocked(30) && g.IsMilestoneUnlocked(15));
        }

        // ------------------------------------------------------------------ lifetime counters

        [Fact]
        public void LifetimeCountersFollowTheRules()
        {
            long now;
            Colony colony;
            var g = ColonyGame(out now, out colony);
            var st = g.State.Stats;
            Assert.Equal(1, st.ColoniesFounded);
            Assert.Equal(2, st.FacilitiesBuilt);
            Assert.Equal(0, st.UpgradesCompleted);
            Assert.Equal(1, st.HighestFacilityLevel);

            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 1, now));
            now += 600_000;
            g.Settle(now, true);
            Assert.Equal(2, st.FacilitiesBuilt);
            Assert.Equal(1, st.UpgradesCompleted);
            Assert.Equal(2, st.HighestFacilityLevel);

            // Demolishing keeps the records.
            Assert.Equal(Err.Ok, g.Demolish(colony.Id, 1, now));
            Assert.Equal(2, st.FacilitiesBuilt);
            Assert.Equal(2, st.HighestFacilityLevel);

            Assert.Equal(Err.Ok, g.StartResearch(1, now));
            now += 600_000;
            g.Settle(now, true);
            Assert.Equal(1, st.ResearchCompleted);

            // A contract claim counts, and so does its reward.
            g.State.ContractIndex = 0;
            long rewarded = st.CreditsRewarded;
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(1, st.ContractsCompleted);
            Assert.Equal(0, st.CommissionsCompleted);
            Assert.Equal(rewarded + g.Config.Contracts[0].RewardCredits * Units.Credits, st.CreditsRewarded);

            // A commission counts as both.
            g.State.ContractIndex = g.Config.Contracts.Count;
            g.Settle(now, true);   // takes the commission's starting snapshot
            g.State.Stats.AlloyDelivered += 10_000 * Units.Alloy;
            Assert.True(g.ContractReady());
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(2, st.ContractsCompleted);
            Assert.Equal(1, st.CommissionsCompleted);
            Assert.Equal(st.CreditsIncome + st.CreditsRewarded, g.CreditsEarnedTotal());
        }

        // ------------------------------------------------------------------ old saves

        [Fact]
        public void AnOldSaveLoadsAndUnlocksWhatItAlreadyMeets()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            Assert.DoesNotContain("Milestones", text);
            var game = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(text, Json));
            Assert.NotNull(game);

            // About 11.5K credits from sales and two surveys: Trader yes, Pathfinder not yet.
            Assert.True(game.IsMilestoneUnlocked(20));
            Assert.True(game.MilestoneClaimable(20));
            Assert.False(game.IsMilestoneUnlocked(1));
            Assert.Empty(game.State.MilestonesClaimed);
            foreach (var d in Milestones.All) Assert.Equal(game.MilestoneMet(d), game.IsMilestoneUnlocked(d.Id));

            // Quietly: the first settlement after loading does not announce them.
            long now = game.State.LastSettledMs;
            Assert.Equal(0, CountMilestoneLines(game.Settle(now, true)));

            long credits = game.State.Credits;
            Assert.Equal(Err.Ok, game.ClaimMilestone(20, now));
            Assert.Equal(credits + Milestones.Find(20).RewardCredits * Units.Credits, game.State.Credits);
            Assert.Equal(Err.AlreadyDone, game.ClaimMilestone(20, now));
        }

        [Fact]
        public void MissingOrUnsortedListsInASaveAreRepaired()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            g.State.Stats.CreditsIncome = 20_000 * Units.Credits;
            g.State.MilestonesUnlocked = null;
            g.State.MilestonesClaimed = null;
            var loaded = Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
            Assert.NotNull(loaded.State.MilestonesClaimed);
            Assert.Equal(new List<int> { 20 }, loaded.State.MilestonesUnlocked);

            loaded.State.MilestonesUnlocked = new List<int> { 20, 4, 20 };
            loaded.State.MilestonesClaimed = new List<int> { 4 };
            var again = Game.FromState(loaded.Config, JsonSerializer.Deserialize<GameState>(Dump(loaded.State), Json));
            Assert.Equal(new List<int> { 4, 20 }, again.State.MilestonesUnlocked);
            Assert.True(again.MilestoneClaimable(20));
            Assert.False(again.MilestoneClaimable(4));
        }
    }
}
