using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// The opening that grabs (v0.29.0): the x1 / Next / Max buy buttons, breakpoint names, effects
    /// and lines, the first launch (hold to launch, the one-tap alternative and the Autopilot), the
    /// quick first survey, the guide's launch and breakpoint steps, and the one note on the new
    /// levels for older saves. Warmer wording only where something is won: a breakpoint reached and
    /// the player's own launch. The Autopilot's launch is told plainly.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>A facility breakpoint's name ("Twin Drills" for an Extractor at level 5).</summary>
        public static string BreakpointName(FacilityType type, int level)
        {
            return T("breakpoint." + TypeKey(type) + "." + level.ToString(CultureInfo.InvariantCulture) + ".name");
        }

        /// <summary>A hauler breakpoint's name.</summary>
        public static string HaulerBreakpointName(int level)
        {
            return T("breakpoint.hauler." + level.ToString(CultureInfo.InvariantCulture) + ".name");
        }

        /// <summary>What a facility breakpoint doubles, in a few words ("x2 ore, x2 ore cargo" for an Extractor).</summary>
        public static string BreakpointEffect(FacilityType type) { return T("breakpoint.effect." + TypeKey(type)); }

        /// <summary>What a hauler breakpoint doubles.</summary>
        public static string HaulerBreakpointEffect() { return T("breakpoint.effect.hauler"); }

        /// <summary>
        /// The job line for a facility reaching a breakpoint on a world ("Twin Drills! The Extractor on
        /// Kepra ..."); from level 15 the ladder's line ("Core Tap! More ore on Kepra ...", v0.31.0).
        /// </summary>
        public static string BreakpointReached(FacilityType type, int level, string world)
        {
            string prefix = level >= LadderWordingFromLevel ? "job.ladder." : "job.breakpoint.";
            return F(prefix + TypeKey(type), BreakpointName(type, level), world);
        }

        private static string TypeKey(FacilityType type) { return type.ToString().ToLowerInvariant(); }

        private static void AddOpening(StringTable t)
        {
            // Buy buttons (facility card and Fleet tab)
            t.Add("hud.buy.x1", "x1")
             .Add("hud.buy.next", "Next")
             .Add("hud.buy.max", "Max")
             .Add("hud.buy.selected", "\u00BB{0}\u00AB")
             .Add("hud.buy.upgrade_one", "Upgrade to Lv {0}")
             .Add("hud.buy.upgrade_levels", "Upgrade to Lv {0} (+{1})")
             .Add("hud.buy.upgrade_breakpoint", "Upgrade to Lv {0}: {1}")
             .Add("hud.buy.gain", "{0}, +{1}%")
             .Add("hud.buy.queued", "Paid ahead: +{0} after this level")
             .Add("hud.slot.level_gain", "Level {0}, +{1}%");

            // Breakpoints: the next one on a card, in one line
            t.Add("hud.breakpoint.next", "Next: {0} at Lv {1} ({2})")
             .Add("hud.breakpoint.next_cost", "Next: {0} at Lv {1} ({2}), {3} levels for {4}")
             .Add("hud.breakpoint.route_bonus", "x{0} cargo from {1}")
             .Add("hud.breakpoint.hauler_reached", "{0}! Hauler {1} carries x2 cargo");

            t.Add("breakpoint.generator.5.name", "Twin Cores")
             .Add("breakpoint.generator.10.name", "Star Furnace")
             .Add("breakpoint.extractor.5.name", "Twin Drills")
             .Add("breakpoint.extractor.10.name", "Deep Bore")
             .Add("breakpoint.refinery.5.name", "Twin Crucibles")
             .Add("breakpoint.refinery.10.name", "Blast Forge")
             .Add("breakpoint.laboratory.5.name", "Twin Arrays")
             .Add("breakpoint.laboratory.10.name", "Quantum Stack")
             .Add("breakpoint.harvester.5.name", "Twin Scoops")
             .Add("breakpoint.harvester.10.name", "Storm Siphon")
             .Add("breakpoint.hauler.4.name", "Twin Holds")
             .Add("breakpoint.hauler.8.name", "Bulk Freighter");

            t.Add("breakpoint.effect.generator", "x2 power")
             .Add("breakpoint.effect.extractor", "x2 ore, x2 ore cargo")
             .Add("breakpoint.effect.refinery", "x2 alloy, x2 alloy cargo")
             .Add("breakpoint.effect.laboratory", "x2 data")
             .Add("breakpoint.effect.harvester", "x2 gas income")
             .Add("breakpoint.effect.hauler", "x2 cargo");

            // The first launch
            t.Add("hud.launch.waiting", "Your hauler is loaded and waiting to launch.")
             .Add("hud.launch.hold", "Hold to launch")
             .Add("hud.launch.keep_holding", "Keep holding to launch")
             .Add("hud.launch.tap", "Launch now")
             .Add("hud.launch.autopilot_in", "Autopilot launches it in {0}")
             .Add("hud.launch.done", "Launched! Your first ore is on its way to market.")
             .Add("hud.survey.first_quick", "First survey: quick");

            t.Add("guide.launch.open_fleet", "Open the Fleet tab to launch your hauler")
             .Add("guide.launch.hold", "Press and hold Hold to launch to send your hauler off")
             .Add("guide.breakpoint.extractor", "Upgrade your Extractor to Lv {0} for {1}: x2 ore and x2 cargo on its route ({2} levels, {3})")
             .Add("guide.breakpoint.extractor_one", "Upgrade your Extractor to Lv {0} for {1}: x2 ore and x2 cargo on its route")
             .Add("guide.breakpoint.save", "Save up for {0}: an Extractor at Lv {1} gives x2 ore and x2 cargo on its route ({2} in all)")
             .Add("guide.breakpoint.label", "Tap to upgrade");

            t.Add("next.goal.launch", "Launch your hauler")
             .Add("next.goal.breakpoint", "{0}: {1} Lv {2}");

            // Job report lines. A breakpoint reached is a reward moment, so warmer wording; the
            // Autopilot's launch is not (it happens because the player did nothing), so it is plain.
            t.Add("job.autopilot_launched", "Autopilot launched your hauler from {0}.")
             .Add("job.breakpoint.generator", "{0}! x2 power on {1}")
             .Add("job.breakpoint.extractor", "{0}! The Extractor on {1} digs x2 ore, and its haulers carry x2")
             .Add("job.breakpoint.refinery", "{0}! x2 alloy on {1}, and its haulers carry x2")
             .Add("job.breakpoint.laboratory", "{0}! x2 data on {1}")
             .Add("job.breakpoint.harvester", "{0}! x2 gas income on {1}");

            // The one note for a save from before v0.29.0 (SaveMigration, GameState.RulesNoteDue)
            t.Add("hud.rules_note.title", "New: breakpoints")
             .Add("hud.rules_note.text", "Levels 5 and 10 are now breakpoints that double a building's output, and Extractors and Refineries also double their haulers' cargo. Levels 2 to 4, 8 and 9 now give less than before, so your income may be lower than you remember. Each building shows its next breakpoint.")
             .Add("hud.rules_note.ok", "Got it");
        }
    }
}
