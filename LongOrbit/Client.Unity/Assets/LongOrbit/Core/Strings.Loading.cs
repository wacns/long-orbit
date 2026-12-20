namespace LongOrbit.Core
{
    /// <summary>
    /// Text of the loading screen shown while the game starts: the name, the percentage, one short
    /// line per startup step, and the line and button shown if a step fails.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>
        /// The startup steps in the order they run. Each has a line under "loading.step.&lt;name&gt;";
        /// the client pairs every step it runs with one of these names.
        /// </summary>
        public static readonly string[] LoadingSteps =
        {
            "settings", "save", "catch_up", "sounds", "art", "world", "shaders", "interface", "reveal",
        };

        /// <summary>"loading.step.sounds" and so on.</summary>
        public static string LoadingStepKey(string step) { return "loading.step." + step; }

        private static void AddLoading(StringTable t)
        {
            t.Add("loading.title", "Long Orbit")
             .Add("loading.percent", "{0}%")
             .Add("loading.error", "Something went wrong while loading.")
             .Add("loading.retry", "Retry");

            // One short, warm line per step. Kept under 30 characters: it sits on one line at the largest text size.
            t.Add("loading.step.settings", "Powering up the bridge")
             .Add("loading.step.save", "Reading your save")
             .Add("loading.step.catch_up", "Waking the colonies")
             .Add("loading.step.sounds", "Tuning the instruments")
             .Add("loading.step.art", "Unpacking surface detail")
             .Add("loading.step.world", "Charting the system")
             .Add("loading.step.shaders", "Lighting the stars")
             .Add("loading.step.interface", "Setting out the controls")
             .Add("loading.step.reveal", "Opening the viewport");
        }
    }
}
