using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>Milestone and Empire card text (v0.13.0). Milestone names come from the catalogue's English fields.</summary>
    public static partial class Strings
    {
        /// <summary>"milestone.12"; the name is "milestone.12.name".</summary>
        public static string MilestoneKey(int id) { return "milestone." + id.ToString(CultureInfo.InvariantCulture); }

        public static string MilestoneName(int id) { return T(MilestoneKey(id) + ".name"); }

        /// <summary>"milestone.goal.surveys", ...: one template per kind, filled with the target.</summary>
        public static string MilestoneGoalKey(MilestoneKind kind)
        {
            switch (kind)
            {
                case MilestoneKind.Surveys: return "milestone.goal.surveys";
                case MilestoneKind.SystemsOpen: return "milestone.goal.systems";
                case MilestoneKind.Sector: return "milestone.goal.sector";
                case MilestoneKind.Scouts: return "milestone.goal.scouts";
                case MilestoneKind.Colonies: return "milestone.goal.colonies";
                case MilestoneKind.FacilitiesBuilt: return "milestone.goal.facilities";
                case MilestoneKind.FacilityLevel: return "milestone.goal.facility_level";
                case MilestoneKind.Upgrades: return "milestone.goal.upgrades";
                case MilestoneKind.StationLevel: return "milestone.goal.station";
                case MilestoneKind.CreditsEarned: return "milestone.goal.credits";
                case MilestoneKind.OreMined: return "milestone.goal.ore";
                case MilestoneKind.AlloyDelivered: return "milestone.goal.alloy";
                case MilestoneKind.AllContracts: return "milestone.goal.contracts";
                case MilestoneKind.Commissions: return "milestone.goal.commissions";
                case MilestoneKind.ResearchBranch: return "milestone.goal.research_branch";
                case MilestoneKind.AnomaliesFound: return "milestone.goal.anomalies_found";
                case MilestoneKind.AnomaliesAnalysed: return "milestone.goal.anomalies_analysed";
                case MilestoneKind.EventsEntered: return "milestone.goal.events_entered";
                case MilestoneKind.Commendations: return "milestone.goal.commendations";
                case MilestoneKind.TerraformStages: return "milestone.goal.terraform_stages";
                case MilestoneKind.WorldsTerraformed: return "milestone.goal.worlds_terraformed";
                case MilestoneKind.TransientsCaught: return "milestone.goal.catches";
                default: return "milestone.goal.research";
            }
        }

        /// <summary>What a milestone asks for, e.g. "Survey 25 worlds" or "Research every Industry project".</summary>
        public static string MilestoneGoal(MilestoneDef def)
        {
            string key = MilestoneGoalKey(def.Kind);
            if (def.Kind == MilestoneKind.TransientsCaught) key = Plural(key, def.Target);
            if (def.Kind == MilestoneKind.ResearchBranch)
                return F(key, T("branch." + def.Branch.ToString().ToLowerInvariant() + ".name"));
            return F(key, Format.Compact(def.Target, 1));
        }

        private static void AddMilestones(StringTable t)
        {
            foreach (var d in Milestones.All) t.Add(MilestoneKey(d.Id) + ".name", d.Name);

            t.Add("milestone.goal.surveys", "Survey {0} worlds")
             .Add("milestone.goal.systems", "Have {0} star systems open")
             .Add("milestone.goal.sector", "Open a star system in Sector {0}")
             .Add("milestone.goal.scouts", "Own {0} scouts")
             .Add("milestone.goal.colonies", "Run {0} colonies at once")
             .Add("milestone.goal.facilities", "Build {0} facilities")
             .Add("milestone.goal.facility_level", "Upgrade a facility to level {0}")
             .Add("milestone.goal.upgrades", "Complete {0} facility upgrades")
             .Add("milestone.goal.station", "Upgrade the command station to level {0}")
             .Add("milestone.goal.credits", "Earn {0} credits in total")
             .Add("milestone.goal.ore", "Mine {0} ore")
             .Add("milestone.goal.alloy", "Deliver {0} alloy to the station")
             .Add("milestone.goal.contracts", "Complete every contract")
             .Add("milestone.goal.commissions", "Complete {0} commissions")
             .Add("milestone.goal.research_branch", "Research every {0} project")
             .Add("milestone.goal.research", "Complete {0} research projects")
             .Add("milestone.goal.anomalies_found", "Find {0} anomalies")
             .Add("milestone.goal.anomalies_analysed", "Analyse {0} anomalies")
             .Add("milestone.goal.events_entered", "Reach the first tier of {0} weekly events")
             .Add("milestone.goal.commendations", "Earn {0} commendations")
             .Add("milestone.goal.terraform_stages", "Finish {0} terraforming stage")
             .Add("milestone.goal.worlds_terraformed", "Terraform {0} worlds completely")
             .Add("milestone.goal.catches", "Catch {0} Transients")
             .Add("milestone.goal.catches_one", "Catch a Transient");

            t.Add("job.milestone_reached", "Milestone reached: {0}");

            // Empire card (Command tab)
            t.Add("hud.empire.title", "Empire")
             .Add("hud.empire.systems", "Star systems open")
             .Add("hud.empire.colonies", "Colonies")
             .Add("hud.empire.colonies_value", "{0} of {1}")
             .Add("hud.empire.surveyed", "Worlds surveyed")
             .Add("hud.empire.sector", "Furthest sector")
             .Add("hud.empire.credits", "Credits earned in total")
             .Add("hud.empire.age", "Time since founding")
             .Add("hud.empire.commendations", "Commendations")
             .Add("hud.empire.milestones", "MILESTONES")
             .Add("hud.empire.count", "{0} of {1} reached")
             .Add("hud.empire.claim_detail", "{0}  -  reward {1}")
             .Add("hud.empire.claim", "Claim")
             .Add("hud.empire.more_claimable", "+{0} more ready to claim")
             .Add("hud.empire.progress", "{0} / {1}")
             .Add("hud.empire.next", "Next up")
             .Add("hud.empire.all_done", "Every milestone is reached.")
             .Add("hud.empire.tier.1", "Bronze")
             .Add("hud.empire.tier.2", "Silver")
             .Add("hud.empire.tier.3", "Gold");
        }
    }
}
