namespace Frontier.Core
{
    /// <summary>Weekly event text (v0.20.0): the four events, their goals and the "This week" card.</summary>
    public static partial class Strings
    {
        /// <summary>"event.frontiersurvey"; the name is "event.frontiersurvey.name".</summary>
        public static string EventKey(WeeklyEventKind kind) { return "event." + kind.ToString().ToLowerInvariant(); }

        public static string EventName(WeeklyEventKind kind) { return T(EventKey(kind) + ".name"); }

        public static string EventBlurb(WeeklyEventKind kind) { return T(EventKey(kind) + ".blurb"); }

        /// <summary>"12 / 20 points", "1.2K / 3K alloy": progress and goal in the event's own unit (internal amounts).</summary>
        public static string EventProgress(WeeklyEventKind kind, long progress, long goal)
        {
            long scale = WeeklyEvents.Scale(kind);
            return F(EventKey(kind) + ".progress", Format.Compact(System.Math.Min(progress, goal), scale), Format.Compact(goal, scale));
        }

        /// <summary>"3 days left", "1 day left", "Ends within a day": whole days, never a countdown.</summary>
        public static string DaysLeft(long ms)
        {
            long days = ms / WeeklyEvents.DayMs;
            if (days >= 2) return F("hud.event.days_left", days);
            return T(days == 1 ? "hud.event.day_left" : "hud.event.less_than_a_day");
        }

        private static void AddEvents(StringTable t)
        {
            t.Add("event.frontiersurvey.name", "Frontier Survey")
             .Add("event.frontiersurvey.blurb", "Explore: every world your scouts survey scores 1 point, every star system you open 3 and every anomaly analysed 2.")
             .Add("event.frontiersurvey.progress", "{0} / {1} points")
             .Add("event.industrialinitiative.name", "Industrial Initiative")
             .Add("event.industrialinitiative.blurb", "Deliver alloy to the station. Every unit your haulers bring in counts, kept or sold.")
             .Add("event.industrialinitiative.progress", "{0} / {1} alloy")
             .Add("event.scientificbreakthrough.name", "Scientific Breakthrough")
             .Add("event.scientificbreakthrough.blurb", "Research data from your laboratories counts, and so does the data cost of every research project and anomaly analysis that finishes.")
             .Add("event.scientificbreakthrough.progress", "{0} / {1} data")
             .Add("event.colonydevelopment.name", "Colony Development")
             .Add("event.colonydevelopment.blurb", "Invest in your empire: credits spent on colonies, facilities, colony tiers, ships, the command station, megaprojects, terraforming and jumps count.")
             .Add("event.colonydevelopment.progress", "{0} / {1} cr invested");

            t.Add("job.event_tier", "{0}: tier {1} reached. Its reward waits on the Command tab.")
             .Add("job.event_granted", "Unclaimed rewards from {0} were added for you.");

            // The "This week" card (Command tab)
            t.Add("hud.event.this_week", "THIS WEEK")
             .Add("hud.event.last_week", "LAST WEEK")
             .Add("hud.event.days_left", "{0} days left")
             .Add("hud.event.day_left", "1 day left")
             .Add("hud.event.less_than_a_day", "Ends within a day")
             .Add("hud.event.tier", "Tier {0}")
             .Add("hud.event.reward", "Reward: {0}")
             .Add("hud.event.reward_commendation", "Reward: {0} and a commendation")
             .Add("hud.event.claim", "Claim")
             .Add("hud.event.claimed", "Received")
             .Add("hud.event.joined_late", "You joined part-way through the week, so this week's goals are shorter.")
             .Add("hud.event.note", "Goals are set from your empire when the week starts. Rewards stay claimable for a week after it ends, then they are added for you.")
             .Add("hud.event.last_text", "{0} has ended. Its rewards are added for you if you have not claimed them by the end of this week.")
             .Add("hud.event.next", "Next week: {0}");
        }
    }
}
