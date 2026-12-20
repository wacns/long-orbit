namespace LongOrbit.Core
{
    /// <summary>
    /// Text of v0.28.0 "Feel it": the per-second income readout, the Next strip (Now, Soon and
    /// Horizon goals, filled by the HUD's Next part), the peek strip and its sheet toggle, the
    /// staged reveals, the milestone banner, Collect all, and the bottleneck lines written as fixes.
    /// Warmer wording is kept to reward and unlock moments (reveals, banner, Collect all).
    /// </summary>
    public static partial class Strings
    {
        private static void AddFeel(StringTable t)
        {
            // Per-second numbers and the income readout. income.rate: {0} is Format.Compact of
            // internal credits per second at the credits scale.
            t.Add("fmt.per_second", "{0}/s")
             .Add("income.rate", "+{0}/s")
             // Under the alloy balance: alloy reaching the station's stock, per minute ({0} is Format.Compact at the alloy scale).
             .Add("income.rate_min", "+{0}/min")
             // Under the alloy balance while no alloy reaches the station yet: what the refineries make.
             .Add("income.made_min", "{0}/min made");

            // The Next strip: three slots (Now, Soon, Horizon), each a small-caps eyebrow, a short
            // title (verb and object) and an ETA line, which also carries the place and the progress.
            t.Add("next.cap.now", "NOW")
             .Add("next.cap.soon", "SOON")
             .Add("next.cap.horizon", "HORIZON")
             .Add("next.eta", "in {0}")
             .Add("next.eta.ready", "Ready")
             .Add("next.eta.waiting", "Waiting on income")
             .Add("next.eta.needs_data", "Needs a working Laboratory")
             .Add("next.eta.needs_alloy", "Needs alloy deliveries")
             .Add("next.eta.needs_ore", "Needs a working Extractor")
             .Add("next.eta.join", "{0}, {1}")
             .Add("next.eta.progress", "{0} of {1}")
             .Add("next.eta.progress_in", "{0} of {1}, in {2}")
             .Add("next.eta.claim", "Ready: tap for {0}")
             .Add("next.eta.after", "After {0}")
             .Add("next.celebrate", "Done: {0}")
             .Add("next.empty", "All caught up")
             .Add("next.goal.claim", "Claim {0}")
             .Add("next.goal.build", "Build {0}")
             .Add("next.goal.upgrade", "{0} Lv {1}")
             .Add("next.goal.hauler", "Buy another hauler")
             .Add("next.goal.hauler_route", "Assign a hauler")
             .Add("next.goal.hauler_upgrade", "Hauler to Lv {0}")
             .Add("next.goal.scout", "Buy another scout")
             .Add("next.goal.survey", "Survey {0}")
             .Add("next.goal.outpost", "Settle {0}")
             .Add("next.goal.tier", "Grow {0} to {1}")
             .Add("next.goal.research", "Research {0}")
             .Add("next.goal.station", "Station Lv {0}")
             .Add("next.goal.jump", "Jump to {0}")
             .Add("next.goal.jump_drive", "Jump Drive, {0} data")
             .Add("next.goal.megaproject", "{0}, stage {1}")
             .Add("next.goal.horizon_none", "Chart the galaxy");

            // The peek strip under the bottom sheet, and its toggle (the caption says what a tap does).
            t.Add("hud.peek.open", "Open")
             .Add("hud.peek.more", "More")
             .Add("hud.peek.hide", "Hide");

            // Staged reveals: one card when a tab or card first opens up during play.
            t.Add("hud.reveal.eyebrow", "Unlocked")
             .Add("hud.reveal.research.title", "Research is open")
             .Add("hud.reveal.research.text", "You have enough data for a first project. Research turns it into faster ships, richer mines and, one day, the Jump Drive.")
             .Add("hud.reveal.mega.title", "Megaprojects are open")
             .Add("hud.reveal.mega.text", "Your station is ready for great works. Find Megaprojects on the Command tab: each stage lifts every colony you run.")
             .Add("hud.reveal.ok", "Got it");

            // The milestone banner under the resource bar.
            t.Add("hud.banner.eyebrow", "Milestone reached")
             .Add("hud.banner.more", "{0} and {1} more")
             .Add("hud.banner.claim", "Claim it on the Command tab");

            // Collect all on the Command tab.
            t.Add("hud.collect.button", "Collect all ({0})")
             .Add("hud.collect.summary", "Collected {0} rewards: {1}")
             .Add("hud.collect.credits", "+{0} credits")
             .Add("hud.collect.alloy", "+{0} alloy")
             .Add("hud.collect.data", "+{0} data")
             .Add("hud.collect.join", ", ")
             .Add("hud.collect.none", "Nothing waiting to collect.");

            // Bottlenecks written as fixes. Full storage and full hauler loads are the normal state of
            // a working colony, so these lines are neutral; only real stalls (no ore for the refinery,
            // short of power, a route with nothing to carry or nowhere to put it) stay amber. Each line
            // names the fix that applies: a route when there is none, another hauler while a hauler
            // bay is free, a faster hauler when every bay is taken, and the drop-off when it is full.
            t.Add("hud.fix.mining_haulers", "Haulers carry {0} of {1} ore/min: buy another hauler")
             .Add("hud.fix.mining_faster", "Haulers carry {0} of {1} ore/min: upgrade a hauler")
             .Add("hud.fix.mining_no_route", "Mining {0} of {1}: storage full. Put a hauler on a route from here")
             .Add("hud.fix.mining_full", "Mining {0} of {1}: storage full until the next pickup")
             .Add("hud.fix.mining_blocked", "Mining {0} of {1}: storage full while the drop-off is full")
             .Add("hud.fix.smelting_haulers", "Haulers carry {0} of {1} alloy/min: buy another hauler")
             .Add("hud.fix.smelting_faster", "Haulers carry {0} of {1} alloy/min: upgrade a hauler")
             .Add("hud.fix.smelting_no_route", "Smelting {0} of {1}: alloy storage full. Put a hauler on an alloy route")
             .Add("hud.fix.smelting_full", "Smelting {0} of {1}: alloy storage full until the next pickup")
             .Add("hud.fix.smelting_blocked", "Smelting {0} of {1}: alloy storage full while the drop-off is full")
             .Add("hud.fix.status_ore_full", "Ore waiting: buy another hauler")
             .Add("hud.fix.status_ore_faster", "Ore waiting: upgrade a hauler")
             .Add("hud.fix.status_ore_no_route", "Ore waiting: put a hauler on a route")
             .Add("hud.fix.status_ore_pickup", "Ore waiting for the next pickup")
             .Add("hud.fix.status_ore_blocked", "Ore waiting: the drop-off is full")
             .Add("hud.fix.status_alloy_full", "Alloy waiting: buy another hauler")
             .Add("hud.fix.status_alloy_faster", "Alloy waiting: upgrade a hauler")
             .Add("hud.fix.status_alloy_no_route", "Alloy waiting: put a hauler on an alloy route")
             .Add("hud.fix.status_alloy_pickup", "Alloy waiting for the next pickup")
             .Add("hud.fix.status_alloy_blocked", "Alloy waiting: the drop-off is full")
             .Add("hud.fix.route_behind", "Haulers carry {0} of {1} ore/min: buy another hauler")
             .Add("hud.fix.route_behind_faster", "Haulers carry {0} of {1} ore/min: upgrade a hauler")
             .Add("hud.fix.route_behind_alloy", "Haulers carry {0} of {1} alloy/min: buy another hauler")
             .Add("hud.fix.route_behind_alloy_faster", "Haulers carry {0} of {1} alloy/min: upgrade a hauler")
             .Add("hud.fix.route_full", "Moving {0}, full loads every trip");
        }
    }
}
