using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>What a milestone measures. Stored nowhere: saves keep milestone ids only.</summary>
    public enum MilestoneKind
    {
        Surveys = 0,
        SystemsOpen = 1,
        /// <summary>The furthest sector with an open system, counted from 1 (the home sector).</summary>
        Sector = 2,
        Scouts = 3,
        Colonies = 4,
        FacilitiesBuilt = 5,
        FacilityLevel = 6,
        Upgrades = 7,
        StationLevel = 8,
        /// <summary>Credits from sales plus credits from rewards, in whole credits.</summary>
        CreditsEarned = 9,
        OreMined = 10,
        AlloyDelivered = 11,
        /// <summary>Every authored contract claimed (Target 0: the number comes from the config).</summary>
        AllContracts = 12,
        Commissions = 13,
        /// <summary>Every project of one research branch done (Target 0: the number comes from the config).</summary>
        ResearchBranch = 14,
        ResearchProjects = 15,
        /// <summary>Anomalies found by scout surveys (v0.19.0).</summary>
        AnomaliesFound = 16,
        /// <summary>Anomaly analyses finished (v0.19.0).</summary>
        AnomaliesAnalysed = 17,
        /// <summary>Weekly events with at least their first tier reached (v0.20.0).</summary>
        EventsEntered = 18,
        /// <summary>Commendations received: weekly events whose third tier reward was received (v0.20.0).</summary>
        Commendations = 19,
        /// <summary>Terraforming stages finished, on any world (v0.21.0).</summary>
        TerraformStages = 20,
        /// <summary>Worlds whose terraforming is complete (v0.21.0).</summary>
        WorldsTerraformed = 21,
        /// <summary>Transients caught, Drift Caches caught from the chip included (v0.30.0).</summary>
        TransientsCaught = 22,
    }

    /// <summary>A permanent achievement: reached once, its reward claimed once.</summary>
    public sealed class MilestoneDef
    {
        /// <summary>Stored in saves: never renumber or reuse one, and keep its meaning.</summary>
        public int Id;
        /// <summary>1 (first steps) to 3 (long term). Presentation only.</summary>
        public int Tier;
        public MilestoneKind Kind;
        /// <summary>The amount to reach, in display units; 0 for the "every ..." kinds.</summary>
        public long Target;
        /// <summary>The branch, for MilestoneKind.ResearchBranch.</summary>
        public ResearchBranch Branch;
        /// <summary>English name (the source of the English table). Show Strings.MilestoneName instead.</summary>
        public string Name;
        /// <summary>One-time reward in whole credits.</summary>
        public long RewardCredits;
        /// <summary>One-time reward in whole research data.</summary>
        public long RewardData;
        /// <summary>
        /// Minutes of income the credit reward is worth when rewards scale with income (v0.31.0,
        /// GameConfig.MilestoneRewardsScale), fixed at the first command after the unlock; never less
        /// than RewardCredits. By tier unless a milestone sets its own: 0 (tier 1, the table only),
        /// 30 (tier 2) and 90 (tier 3).
        /// </summary>
        public int RewardMinutes;
    }

    /// <summary>
    /// The milestone catalogue. Milestones are permanent: once a condition is met the milestone is
    /// unlocked for good (GameState.MilestonesUnlocked) and its small reward can be claimed once
    /// with Game.ClaimMilestone. Every condition only ever grows during a settlement (lifetime
    /// counters, levels, open systems), so settling in one piece or in many unlocks the same set.
    /// </summary>
    public static class Milestones
    {
        /// <summary>The ladder milestones of v0.31.0 (a facility at level 15, 20 and 25). Ids 41-44 are v0.30.0's catches.</summary>
        public const int SummitId = 45, ZenithId = 46, ApexId = 47;

        /// <summary>RewardMinutes of a milestone that does not set its own, by tier 1, 2 and 3 (v0.31.0).</summary>
        private static readonly int[] TierRewardMinutes = { 0, 30, 90 };

        private static readonly List<MilestoneDef> _all = Build();

        /// <summary>Every milestone, in display order (by id).</summary>
        public static IReadOnlyList<MilestoneDef> All { get { return _all; } }

        public static MilestoneDef Find(int id)
        {
            for (int i = 0; i < _all.Count; i++) if (_all[i].Id == id) return _all[i];
            return null;
        }

        private static List<MilestoneDef> Build()
        {
            var list = new List<MilestoneDef>();
            // Ids are stored in saves. Append new milestones with new ids; never renumber.
            // Exploration
            Add(list, 1, 1, MilestoneKind.Surveys, 5, "Pathfinder", 300, 15);
            Add(list, 2, 2, MilestoneKind.Surveys, 25, "Cartographer", 2000, 60);
            Add(list, 3, 3, MilestoneKind.Surveys, 100, "Surveyor General", 12000, 250);
            Add(list, 4, 1, MilestoneKind.SystemsOpen, 3, "Neighbourhood Watch", 1000, 40);
            Add(list, 5, 2, MilestoneKind.SystemsOpen, 10, "Star Charter", 6000, 150);
            Add(list, 6, 3, MilestoneKind.SystemsOpen, 30, "Wide Reach", 40000, 500);
            Add(list, 7, 2, MilestoneKind.Sector, 2, "Gatecrasher", 8000, 200);
            Add(list, 8, 3, MilestoneKind.Sector, 3, "Far Reach", 30000, 400);
            Add(list, 9, 2, MilestoneKind.Scouts, 4, "Full Wing", 5000, 100);
            // Expansion
            Add(list, 10, 1, MilestoneKind.Colonies, 3, "Settler", 800, 30);
            Add(list, 11, 2, MilestoneKind.Colonies, 5, "Governor", 4000, 100);
            Add(list, 12, 3, MilestoneKind.Colonies, 7, "Colonial Power", 15000, 300);
            Add(list, 13, 1, MilestoneKind.FacilitiesBuilt, 10, "Builder", 500, 20);
            // 24 since v0.14.0: six colonies of four sites. It was 30, more than seven colonies of
            // four sites can hold, so it needed an ocean world or demolishing and rebuilding.
            Add(list, 14, 2, MilestoneKind.FacilitiesBuilt, 24, "Architect", 3000, 80);
            Add(list, 15, 1, MilestoneKind.FacilityLevel, 5, "Engineer", 600, 25);
            Add(list, 16, 3, MilestoneKind.FacilityLevel, 10, "Pinnacle", 10000, 250);
            Add(list, 17, 2, MilestoneKind.Upgrades, 50, "Overhaul", 3000, 80);
            Add(list, 18, 2, MilestoneKind.StationLevel, 5, "Harbourmaster", 4000, 100);
            Add(list, 19, 3, MilestoneKind.StationLevel, 10, "Citadel", 25000, 400);
            // Economy
            Add(list, 20, 1, MilestoneKind.CreditsEarned, 10_000, "Trader", 300, 15);
            Add(list, 21, 2, MilestoneKind.CreditsEarned, 1_000_000, "Magnate", 20000, 150);
            Add(list, 22, 3, MilestoneKind.CreditsEarned, 100_000_000, "Tycoon", 200000, 500);
            Add(list, 23, 1, MilestoneKind.OreMined, 10_000, "Prospector", 400, 15);
            Add(list, 24, 3, MilestoneKind.OreMined, 1_000_000, "Deep Core", 15000, 250);
            Add(list, 25, 1, MilestoneKind.AlloyDelivered, 1_000, "Supplier", 1000, 40);
            Add(list, 26, 2, MilestoneKind.AlloyDelivered, 10_000, "Foundry", 8000, 150);
            Add(list, 27, 2, MilestoneKind.AllContracts, 0, "Contractor", 5000, 150);
            Add(list, 28, 2, MilestoneKind.Commissions, 10, "On Commission", 6000, 150);
            Add(list, 29, 3, MilestoneKind.Commissions, 50, "Trusted Partner", 50000, 500);
            // Research
            Add(list, 30, 1, MilestoneKind.ResearchProjects, 5, "Scholar", 800, 40);
            Add(list, 31, 2, MilestoneKind.ResearchBranch, 0, "Navigator", 4000, 100, ResearchBranch.Propulsion);
            Add(list, 32, 2, MilestoneKind.ResearchBranch, 0, "Industrialist", 4000, 100, ResearchBranch.Industry);
            Add(list, 33, 2, MilestoneKind.ResearchBranch, 0, "Visionary", 4000, 100, ResearchBranch.Development);
            // Anomalies (v0.19.0)
            Add(list, 34, 1, MilestoneKind.AnomaliesAnalysed, 1, "Field Scientist", 1500, 50);
            Add(list, 35, 2, MilestoneKind.AnomaliesFound, 25, "Strange Skies", 6000, 150);
            Add(list, 36, 3, MilestoneKind.AnomaliesAnalysed, 25, "Xenologist", 30000, 400);
            // Weekly events (v0.20.0)
            Add(list, 37, 1, MilestoneKind.EventsEntered, 4, "Regular", 3000, 80);
            Add(list, 38, 2, MilestoneKind.Commendations, 3, "Decorated", 10000, 200);
            // Terraforming (v0.21.0)
            Add(list, 39, 2, MilestoneKind.TerraformStages, 1, "First Breath", 10000, 200);
            Add(list, 40, 3, MilestoneKind.WorldsTerraformed, 2, "Worldshaper", 40000, 500);
            // Catches (v0.30.0). Perks, read by the rules once reached: 42 Transients stay longer
            // (StayBonusSeconds), 43 catches and caches pay more (CatchMasteryPermille), 44 Overdrive
            // burns longer (OverdriveBonusSeconds).
            Add(list, 41, 1, MilestoneKind.TransientsCaught, 3, "Spotter", 400, 15);
            Add(list, 42, 1, MilestoneKind.TransientsCaught, 15, "Comet Chaser", 2000, 60);
            Add(list, 43, 2, MilestoneKind.TransientsCaught, 60, "Salvager", 8000, 150);
            Add(list, 44, 3, MilestoneKind.TransientsCaught, 250, "Long Watch", 40000, 400);
            // The ladder (v0.31.0): a facility at level 15, 20 and 25. Apex is worth 120 minutes of
            // income, above its tier's 90; it lands late in the first month or in the second.
            Add(list, SummitId, 2, MilestoneKind.FacilityLevel, 15, "Summit", 50_000, 300);
            Add(list, ZenithId, 3, MilestoneKind.FacilityLevel, 20, "Zenith", 400_000, 600);
            Add(list, ApexId, 3, MilestoneKind.FacilityLevel, 25, "Apex", 2_000_000, 1000, rewardMinutes: 120);
            return list;
        }

        private static void Add(List<MilestoneDef> list, int id, int tier, MilestoneKind kind, long target, string name,
                                long credits, long data, ResearchBranch branch = ResearchBranch.Propulsion, int rewardMinutes = -1)
        {
            // rewardMinutes -1: the tier's default (TierRewardMinutes).
            int minutes = rewardMinutes >= 0 ? rewardMinutes : tier >= 1 && tier <= TierRewardMinutes.Length ? TierRewardMinutes[tier - 1] : 0;
            list.Add(new MilestoneDef
            {
                Id = id, Tier = tier, Kind = kind, Target = target, Name = name,
                RewardCredits = credits, RewardData = data, Branch = branch, RewardMinutes = minutes,
            });
        }

        /// <summary>
        /// Checks the catalogue: positive, unique ids in ascending order, tiers 1 to 3, a target for
        /// every counted kind and a non-negative reward. Returns null when valid, otherwise the first problem.
        /// </summary>
        public static string Validate()
        {
            int last = 0;
            foreach (var d in _all)
            {
                if (d.Id <= last) return "milestone id " + d.Id + " is not positive, unique and ascending";
                last = d.Id;
                if (d.Tier < 1 || d.Tier > 3) return "milestone " + d.Id + " has tier " + d.Tier;
                bool every = d.Kind == MilestoneKind.AllContracts || d.Kind == MilestoneKind.ResearchBranch;
                if (every != (d.Target == 0) || d.Target < 0) return "milestone " + d.Id + " has target " + d.Target;
                if (d.RewardCredits < 0 || d.RewardData < 0 || d.RewardCredits + d.RewardData == 0) return "milestone " + d.Id + " has no reward";
                if (d.RewardMinutes < 0) return "milestone " + d.Id + " has reward minutes " + d.RewardMinutes;
                if (string.IsNullOrEmpty(d.Name)) return "milestone " + d.Id + " has no name";
            }
            return null;
        }
    }

    // The milestone rules: progress, unlocking, claiming and the lifetime counters they read.
    public sealed partial class Game
    {
        /// <summary>Milestones reached since the last Settle report; not saved (the unlock itself is).</summary>
        private readonly List<int> _milestoneNotices = new List<int>();
        /// <summary>True while a command settles first: its report is thrown away, so notices wait.</summary>
        private bool _quietSettle;

        public bool IsMilestoneUnlocked(int id) { return State.MilestonesUnlocked.BinarySearch(id) >= 0; }

        public bool IsMilestoneClaimed(int id) { return State.MilestonesClaimed.BinarySearch(id) >= 0; }

        /// <summary>Reached and its reward not yet claimed.</summary>
        public bool MilestoneClaimable(int id) { return IsMilestoneUnlocked(id) && !IsMilestoneClaimed(id); }

        public int CountClaimableMilestones()
        {
            int n = 0;
            foreach (int id in State.MilestonesUnlocked) if (!IsMilestoneClaimed(id)) n++;
            return n;
        }

        /// <summary>Credits earned in total: market sales plus contract, commission and milestone rewards (internal units).</summary>
        /// <remarks>Saturates like the lifetime statistics it adds (v0.31.0, Game.SatAdd).</remarks>
        public long CreditsEarnedTotal() { return SatAdd(State.Stats.CreditsIncome, State.Stats.CreditsRewarded); }

        /// <summary>The furthest sector with an open system, counted from 1.</summary>
        public int FurthestSector()
        {
            int sector = 0;
            foreach (var s in State.Systems) sector = Math.Max(sector, s.Index / GalaxyGenerator.SectorSize);
            return sector + 1;
        }

        /// <summary>Highest level any facility has reached: the lifetime record or a facility standing now.</summary>
        public long HighestFacilityLevel()
        {
            long best = State.Stats.HighestFacilityLevel;
            foreach (var c in State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Level > best) best = f.Level;
            return best;
        }

        /// <summary>Current progress and the target of a milestone, both in display units. Changes nothing.</summary>
        public long[] MilestoneProgress(MilestoneDef def)
        {
            var st = State.Stats;
            long value, target = def.Target;
            switch (def.Kind)
            {
                case MilestoneKind.Surveys: value = st.Surveys; break;
                case MilestoneKind.SystemsOpen: value = State.Systems.Count; break;
                case MilestoneKind.Sector: value = FurthestSector(); break;
                case MilestoneKind.Scouts: value = CountScouts(); break;
                case MilestoneKind.Colonies: value = State.Colonies.Count; break;
                case MilestoneKind.FacilitiesBuilt:
                {
                    long standing = 0;
                    foreach (var c in State.Colonies) foreach (var f in c.Facilities) if (f.Level > 0) standing++;
                    value = Math.Max(st.FacilitiesBuilt, standing);
                    break;
                }
                case MilestoneKind.FacilityLevel: value = HighestFacilityLevel(); break;
                case MilestoneKind.Upgrades:
                {
                    long standing = 0;
                    foreach (var c in State.Colonies) foreach (var f in c.Facilities) if (f.Level > 1) standing += f.Level - 1;
                    value = Math.Max(st.UpgradesCompleted, standing);
                    break;
                }
                case MilestoneKind.StationLevel: value = StationLevel(); break;
                case MilestoneKind.CreditsEarned: value = CreditsEarnedTotal() / Units.Credits; break;
                case MilestoneKind.OreMined: value = st.OreExtracted / Units.Ore; break;
                case MilestoneKind.AlloyDelivered: value = st.AlloyDelivered / Units.Alloy; break;
                case MilestoneKind.AllContracts:
                    target = Config.Contracts.Count;
                    value = Math.Min(State.ContractIndex, Config.Contracts.Count);
                    break;
                case MilestoneKind.Commissions:
                    value = Math.Max(st.CommissionsCompleted, Math.Max(0, State.ContractIndex - Config.Contracts.Count));
                    break;
                case MilestoneKind.ResearchBranch:
                {
                    long done = 0, all = 0;
                    foreach (var r in Config.Research)
                    {
                        if (r.Branch != def.Branch) continue;
                        all++;
                        if (IsResearched(r.Id)) done++;
                    }
                    target = all;
                    value = done;
                    break;
                }
                case MilestoneKind.ResearchProjects: value = Math.Max(st.ResearchCompleted, CountResearchDone()); break;
                case MilestoneKind.AnomaliesFound: value = st.AnomaliesFound; break;
                case MilestoneKind.AnomaliesAnalysed: value = st.AnomaliesAnalysed; break;
                case MilestoneKind.EventsEntered: value = st.EventsEntered; break;
                case MilestoneKind.Commendations: value = st.Commendations; break;
                case MilestoneKind.TerraformStages: value = Math.Max(st.TerraformStages, TerraformStagesTotal()); break;
                case MilestoneKind.WorldsTerraformed: value = Math.Max(st.WorldsTerraformed, WorldsTerraformed()); break;
                case MilestoneKind.TransientsCaught: value = st.TransientsCaught; break;
                default: value = 0; break;
            }
            return new[] { value, target };
        }

        /// <summary>True when the milestone's condition holds now (whether or not it was unlocked before).</summary>
        public bool MilestoneMet(MilestoneDef def)
        {
            var p = MilestoneProgress(def);
            return p[1] > 0 && p[0] >= p[1];
        }

        /// <summary>
        /// Claims a reached milestone's reward: its credits and data, once. The credits are the value
        /// fixed at the first command after the unlock (v0.31.0, Game.Ladders.cs; this command's own
        /// Begin fixes it if none came before), else the table's. A milestone not reached yet fails
        /// with PrerequisiteMissing, one already claimed with AlreadyDone, an unknown id with
        /// UnknownTarget; a failed claim changes nothing but the terms its Begin fixed.
        /// </summary>
        public Err ClaimMilestone(int id, long nowMs)
        {
            Begin(nowMs);
            var def = Milestones.Find(id);
            if (def == null) return Err.UnknownTarget;
            if (IsMilestoneClaimed(id)) return Err.AlreadyDone;
            if (!IsMilestoneUnlocked(id)) return Err.PrerequisiteMissing;

            long frozen = TakeMilestoneTerm(id);
            long credits = checked((frozen >= 0 ? frozen : def.RewardCredits) * Units.Credits);
            State.Credits = checked(State.Credits + credits);
            State.ResearchData = checked(State.ResearchData + def.RewardData * Units.Data);
            State.Stats.CreditsRewarded = SatAdd(State.Stats.CreditsRewarded, credits);
            InsertSorted(State.MilestonesClaimed, id);
            return Done();
        }

        // ------------------------------------------------------------------ evaluation (called from Game.cs)

        /// <summary>
        /// Unlocks every milestone whose condition holds. About thirty checks, each a few list scans.
        /// With <paramref name="announce"/> the new ones are queued for the next Settle report.
        /// Returns how many were unlocked.
        /// </summary>
        private int UnlockMilestones(bool announce)
        {
            EnsureMilestoneLists();
            int added = 0;
            foreach (var def in Milestones.All)
            {
                if (IsMilestoneUnlocked(def.Id) || !MilestoneMet(def)) continue;
                // Sorted by id, so the order milestones were reached in never shows in the state.
                InsertSorted(State.MilestonesUnlocked, def.Id);
                if (announce) _milestoneNotices.Add(def.Id);
                added++;
            }
            return added;
        }

        /// <summary>
        /// End of every settlement: unlocks what is now met and, unless a command is settling first,
        /// adds a "Milestone reached" line for everything reached since the last report.
        /// </summary>
        private void ReportMilestones(SettleReport report)
        {
            UnlockMilestones(true);
            if (_quietSettle) return;
            foreach (int id in _milestoneNotices)
            {
                report.Add(Strings.F("job.milestone_reached", Strings.MilestoneName(id)), CompletionKind.Other);
                report.Milestones.Add(id);
            }
            _milestoneNotices.Clear();
        }

        /// <summary>
        /// On load: an older save may already meet milestones it never saw. They unlock at once,
        /// quietly (no flood of toasts), and wait on the Empire card to be claimed.
        /// </summary>
        private void LoadMilestones()
        {
            EnsureMilestoneLists();
            // Keep the lists canonical even if a save was edited by hand.
            Canonicalise(State.MilestonesUnlocked);
            Canonicalise(State.MilestonesClaimed);
            UnlockMilestones(false);
        }

        private void EnsureMilestoneLists()
        {
            if (State.MilestonesUnlocked == null) State.MilestonesUnlocked = new List<int>();
            if (State.MilestonesClaimed == null) State.MilestonesClaimed = new List<int>();
        }

        private static void InsertSorted(List<int> list, int id)
        {
            int at = list.BinarySearch(id);
            if (at < 0) list.Insert(~at, id);
        }

        private static void Canonicalise(List<int> list)
        {
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i] > list[i - 1]) continue;
                list.Sort();
                for (int j = list.Count - 1; j > 0; j--) if (list[j] == list[j - 1]) list.RemoveAt(j);
                return;
            }
        }

        /// <summary>Lifetime counters for a facility job that just finished (its level already raised).</summary>
        private void NoteFacilityReady(Facility f)
        {
            if (f.Level == 1) State.Stats.FacilitiesBuilt++;
            else State.Stats.UpgradesCompleted++;
            if (f.Level > State.Stats.HighestFacilityLevel) State.Stats.HighestFacilityLevel = f.Level;
        }

        /// <summary>Lifetime counters for a claimed contract or commission (before ContractIndex moves on).</summary>
        private void NoteContractClaimed(ContractDef c)
        {
            State.Stats.ContractsCompleted++;
            if (c.IsCommission) State.Stats.CommissionsCompleted++;
            State.Stats.CreditsRewarded = SatAdd(State.Stats.CreditsRewarded, checked(c.RewardCredits * Units.Credits));
        }
    }
}
