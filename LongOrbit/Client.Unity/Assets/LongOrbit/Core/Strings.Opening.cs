using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// The opening that grabs (v0.29.0): the x1 / x10 / Max buy buttons, breakpoint names and
    /// lines, the first launch (hold to launch, the one-tap alternative and the Autopilot), the quick
    /// first survey and the guide's launch step. Warmer wording only where something is won: the
    /// job lines for a breakpoint and for the Autopilot's launch.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>A facility breakpoint's name ("Twin Drills" for an Extractor at level 5).</summary>
        public static string BreakpointName(FacilityType type, int level)
        {
            return T("breakpoint." + type.ToString().ToLowerInvariant() + "." + level.ToString(CultureInfo.InvariantCulture) + ".name");
        }

        /// <summary>A hauler breakpoint's name.</summary>
        public static string HaulerBreakpointName(int level)
        {
            return T("breakpoint.hauler." + level.ToString(CultureInfo.InvariantCulture) + ".name");
        }

        private static void AddOpening(StringTable t)
        {
            // Buy buttons (facility card and Fleet tab)
            t.Add("hud.buy.x1", "x1")
             .Add("hud.buy.x10", "x10")
             .Add("hud.buy.max", "Max")
             .Add("hud.buy.selected", "\u00BB{0}\u00AB")
             .Add("hud.buy.upgrade_levels", "Upgrade to Lv {0} (+{1})")
             .Add("hud.buy.queued", "Paid ahead: +{0} after this level");

            // Breakpoints
            t.Add("hud.breakpoint.next", "Lv {0}, next at Lv {1}: {2}")
             .Add("hud.breakpoint.facility_link", "x2 output, and x2 cargo on every route from here")
             .Add("hud.breakpoint.facility_output", "x2 output")
             .Add("hud.breakpoint.hauler", "x2 cargo")
             .Add("hud.breakpoint.route_bonus", "x{0} cargo from {1}");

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

            // The first launch
            t.Add("hud.launch.waiting", "Your hauler is loaded and waiting to launch.")
             .Add("hud.launch.hold", "Hold to launch")
             .Add("hud.launch.tap", "Launch now")
             .Add("hud.launch.autopilot_in", "Autopilot launches it in {0}")
             .Add("hud.survey.first_quick", "First survey: quick");

            t.Add("guide.launch.open_fleet", "Open the Fleet tab to launch your hauler")
             .Add("guide.launch.hold", "Hold Launch to send your hauler off with the ore");

            // Job report lines: reward moments, so warmer wording.
            t.Add("job.autopilot_launched", "Autopilot launched your hauler from {0}. Your first ore is on its way to market!")
             .Add("job.breakpoint", "{0} on {1}: {2}. Production just jumped!");
        }
    }
}
