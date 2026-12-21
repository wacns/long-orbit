using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Text of v0.32.0 "Clean deck": the Command tab's Station and Goals views, the Settings overlay
    /// behind the gear (Help, Your game, About and the developer details), the per-card details
    /// toggle and overflow button, the Smooth (60 fps) setting and the save code (copy, load,
    /// confirm and its errors), the cards' details (*.info) and the commission requests. ASCII
    /// only, no exclamation marks, no apostrophes.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>
        /// Every key shown by default in the body of a card that has a details toggle (v0.32.0,
        /// audit 18): one line each. StringsTests.CardLinesFitOneLine checks that each English value
        /// fits 44 characters after formatting with the longest arguments of <see cref="CardLineSamples"/>
        /// ("999.9K" for each placeholder of a key without samples). Explanations live in *.info keys
        /// and the other text behind the toggles, with no limit. The descriptions that come from the
        /// definitions (facility, research) are not here: they are pinned to Definitions.cs; a
        /// facility's sits behind its (i), a research project's is its effect in one line. Nor is the
        /// breakpoint line of the ladder (hud.ladder.to_breakpoint and _one, v0.29.1): it names the
        /// breakpoint and its effect, both pinned by OpeningTests, and wraps under the ladder's pips.
        /// </summary>
        public static readonly string[] CardLineKeys =
        {
            // The facility card ("info-facility"): title, status, the now / next rows, the buy row and the overflow.
            "hud.slot.title_level", "hud.slot.constructing", "hud.common.upgrading", "hud.slot.now", "hud.slot.level", "hud.slot.level_gain",
            "hud.stat.line", "hud.stat.power", "hud.stat.ore", "hud.stat.alloy", "hud.stat.data", "hud.stat.credits", "hud.stat.depot",
            "hud.stat.no_power", "hud.stat.uses_power", "hud.slot.max_level", "hud.card.more", "hud.slot.demolish", "hud.slot.demolish_confirm",
            "hud.ladder.level", "hud.ladder.building", "hud.ladder.cost", "hud.ladder.top",
            "hud.slot.back", "hud.ladder.pips_text", "hud.buy.to_breakpoint", "hud.buy.gain", "hud.buy.x1", "hud.buy.next", "hud.buy.max", "hud.buy.upgrade_one", "hud.buy.upgrade_levels", "hud.buy.upgrade_breakpoint",
            "hud.buy.queued", "hud.reason.credits", "hud.reason.alloy", "hud.reason.data", "hud.reason.credits_alloy", "hud.reason.alloy_data",
            // The colony card ("info-colony"): power, ore and alloy with their fix lines, laboratory, gas, focus and growth.
            "hud.colony.system_view", "res.ore", "res.alloy", "hud.colony.power", "hud.colony.power_line", "hud.colony.power_short", "hud.common.of_cap",
            "hud.colony.no_extractor", "hud.colony.no_ore_orbital", "hud.colony.mining", "hud.fix.mining_no_route", "hud.fix.mining_full",
            "hud.fix.mining_blocked", "hud.fix.mining_haulers", "hud.fix.mining_faster", "hud.colony.no_refinery", "hud.colony.smelting",
            "hud.colony.smelting_short", "hud.fix.smelting_no_route", "hud.fix.smelting_full", "hud.fix.smelting_blocked",
            "hud.fix.smelting_haulers", "hud.fix.smelting_faster", "hud.colony.lab", "hud.colony.harvest", "hud.colony.no_harvester",
            "hud.colony.focus", "hud.colony.focus_free", "hud.colony.focus_cost", "focus.mining", "focus.industry", "focus.science",
            "hud.colony.grow_title", "hud.colony.grow_site", "hud.colony.grow_storage",
            // The Fleet tab ("info-fleet"): scout, hauler and research vessel cards.
            "hud.fleet.title", "hud.fleet.too_early", "hud.fleet.buy_scout_title", "hud.fleet.buy_hauler_title", "cargo.ore", "cargo.alloy",
            "hud.launch.waiting", "hud.launch.hold", "hud.launch.keep_holding_tap", "hud.launch.tap", "hud.launch.autopilot_in",
            "hud.breakpoint.route_bonus", "hud.fleet.buy_vessel_title", "hud.fleet.vessel_locked", "hud.fleet.scout", "hud.fleet.scout_idle", "hud.fleet.jumping", "hud.fleet.surveying", "hud.fleet.arrived", "hud.fleet.in_orbit",
            "hud.common.collect_survey", "hud.common.open_named", "hud.fleet.hauler", "hud.fleet.hauler_level", "hud.fleet.no_route", "hud.fleet.route",
            "hud.fleet.moving", "hud.fix.route_full", "hud.fix.route_behind", "hud.fix.route_behind_faster", "hud.fix.route_behind_alloy",
            "hud.fix.route_behind_alloy_faster", "hud.fleet.set_route", "hud.fleet.change_route", "hud.fleet.vessel", "hud.fleet.vessel_idle",
            "hud.fleet.vessel_busy",
            // The route editor ("info-route").
            "hud.route.tap_line", "hud.route.from", "hud.route.to", "hud.route.cargo", "hud.route.carries", "hud.route.assign", "hud.route.stop",
            "hud.common.cancel", "hud.common.close", "hud.route.needs_colony",
            // The Research tab ("info-research").
            "hud.research.title", "hud.research.balance", "hud.reason.research_busy", "hud.research.branch", "branch.propulsion.blurb", "branch.industry.blurb",
            "branch.development.blurb", "hud.research.done", "hud.research.in_progress", "hud.research.needs", "hud.research.needs_more", "hud.research.start",
            // The station's stock ("info-command-stock").
            "hud.command.stock_title", "hud.command.sell_ore", "hud.command.sell_alloy", "hud.command.ore_keep_all", "hud.command.ore_sell_all",
            "hud.command.ore_reserve", "hud.command.alloy_keep_all", "hud.command.alloy_sell_all", "hud.command.alloy_reserve",
            // While you are away ("info-command-away").
            "hud.command.away", "hud.command.away_limit", "hud.command.away_hours", "hud.command.relief_row", "hud.command.relief_value",
            "hud.command.market", "hud.command.market_value",
            // The weekly event ("info-event").
            "hud.event.this_week", "hud.event.last_week", "hud.event.days_left", "hud.event.day_left", "hud.event.less_than_a_day",
            "event.starsurvey.name", "event.industrialinitiative.name", "event.scientificbreakthrough.name", "event.colonydevelopment.name",
            "hud.event.tier", "hud.event.claim", "hud.event.claimed", "event.starsurvey.progress", "event.industrialinitiative.progress",
            "event.scientificbreakthrough.progress", "event.colonydevelopment.progress", "hud.event.reward_title",
            "hud.event.reward_title_commendation", "hud.event.next", "hud.event.last_text",
            // The build queue ("info-queue").
            "hud.queue.title", "hud.queue.empty", "hud.queue.row_mega", "hud.queue.row_terraform", "hud.queue.row_value", "hud.queue.item_mega",
            "hud.queue.item_terraform", "hud.queue.when", "hud.queue.when_marked", "hud.queue.paid_title", "hud.queue.cancel",
            // Terraforming ("info-terraform").
            "hud.terraform.title", "hud.terraform.stages", "hud.terraform.complete", "hud.terraform.needs_research", "hud.common.open_research",
            "terraform.attr.atmosphere", "terraform.attr.water", "terraform.attr.temperature", "terraform.attr.biosphere",
            "hud.terraform.attr_value", "hud.terraform.attr_done", "hud.terraform.bonus_now", "hud.terraform.site_open",
            "hud.terraform.stage_step", "hud.terraform.working", "hud.terraform.queued", "hud.terraform.needs_tier", "hud.terraform.next",
            "hud.terraform.next_last", "hud.terraform.start_title", "hud.terraform.queue_title", "hud.terraform.all_queued",
            "hud.terraform.busy", "hud.queue.full",
            // A gas giant's drawer ("info-orbital").
            "hud.body.orbital_sites", "hud.body.orbital_power", "hud.body.view_tier.1", "hud.body.view_tier.2", "hud.body.view_tier.3",
            "hud.body.orbital_needs", "hud.body.max_colonies", "hud.body.establish_orbital_title",
            // Discoveries ("info-discoveries").
            "hud.discoveries.title", "hud.discoveries.summary", "hud.discoveries.none", "hud.discoveries.entry", "hud.discoveries.open",
            "hud.discoveries.more",
        };

        /// <summary>The longest arguments each template of <see cref="CardLineKeys"/> is shown with (key to arguments).</summary>
        public static readonly Dictionary<string, object[]> CardLineSamples = new Dictionary<string, object[]>
        {
            // Names: facilities up to "Gas Harvester", worlds up to nine letters ("Quastania", WorldGenerator's
            // longest syllables), events up to "Scientific Breakthrough", terraforming steps up to 30 characters.
            { "hud.slot.title_level", new object[] { "Gas Harvester", 10 } },
            { "hud.common.upgrading", new object[] { 10, "12h 05m" } },
            { "hud.slot.constructing", new object[] { "12h 05m" } },
            { "hud.slot.level", new object[] { 10 } },
            { "hud.slot.level_gain", new object[] { 10, 100 } },
            { "hud.stat.line", new object[] { "+1500 ore, +600 alloy storage", "no power use" } },
            { "hud.stat.power", new object[] { "1.2K" } },
            { "hud.stat.ore", new object[] { "12.5K/s" } },
            { "hud.stat.alloy", new object[] { "12.5K/s" } },
            { "hud.stat.data", new object[] { "12.5K/s" } },
            { "hud.stat.credits", new object[] { "12.5K/s" } },
            { "hud.stat.depot", new object[] { "1500", "600" } },
            { "hud.stat.uses_power", new object[] { "1.2K" } },
            { "hud.ladder.level", new object[] { 10 } },
            { "hud.ladder.pips_text", new object[] { 4, 5 } },
            { "hud.buy.to_breakpoint", new object[] { "Bulk Freighter" } },
            { "hud.buy.gain", new object[] { "Upgrade to Lv 10 (+9)", 100 } },
            { "hud.launch.autopilot_in", new object[] { "12m 05s" } },
            { "hud.breakpoint.route_bonus", new object[] { 4, "Quastania" } },
            { "hud.fleet.vessel_locked", new object[] { "Anomaly Science" } },
            { "hud.ladder.building", new object[] { "Twin Crucibles" } },
            { "hud.ladder.cost", new object[] { "999.9K cr" } },
            { "hud.buy.upgrade_one", new object[] { 10 } },
            { "hud.buy.upgrade_levels", new object[] { 10, 9 } },
            { "hud.buy.upgrade_breakpoint", new object[] { 10, "Bulk Freighter" } },
            { "hud.buy.queued", new object[] { 9 } },
            { "hud.colony.power_line", new object[] { "1.2K", "1.5K" } },
            { "hud.colony.power_short", new object[] { "1.2K", "1.5K", "80%" } },
            { "hud.common.of_cap", new object[] { "999.9K", "999.9K" } },
            { "hud.colony.mining", new object[] { "48.5/s", "99.5/s" } },
            { "hud.colony.smelting", new object[] { "48.5/s", "99.5/s" } },
            { "hud.colony.smelting_short", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.mining_no_route", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.mining_full", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.mining_blocked", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.smelting_no_route", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.smelting_full", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.smelting_blocked", new object[] { "48.5/s", "99.5/s" } },
            { "hud.fix.mining_haulers", new object[] { "48.5", "99.5" } },
            { "hud.fix.mining_faster", new object[] { "48.5", "99.5" } },
            { "hud.fix.smelting_haulers", new object[] { "48.5", "99.5" } },
            { "hud.fix.smelting_faster", new object[] { "48.5", "99.5" } },
            { "hud.fix.route_behind", new object[] { "48.5", "99.5" } },
            { "hud.fix.route_behind_faster", new object[] { "48.5", "99.5" } },
            { "hud.fix.route_behind_alloy", new object[] { "48.5", "99.5" } },
            { "hud.fix.route_behind_alloy_faster", new object[] { "48.5", "99.5" } },
            { "hud.fix.route_full", new object[] { "99.5/s" } },
            { "hud.colony.lab", new object[] { "12.5K/s" } },
            { "hud.colony.harvest", new object[] { "12.5K/s" } },
            { "hud.colony.focus_cost", new object[] { "1500" } },
            { "hud.colony.grow_title", new object[] { "Settlement" } },
            { "hud.fleet.scout", new object[] { 4 } },
            { "hud.fleet.jumping", new object[] { "Quastania", "12m 05s" } },
            { "hud.fleet.surveying", new object[] { "Quastania", "12m 05s" } },
            { "hud.fleet.arrived", new object[] { "Quastania" } },
            { "hud.fleet.in_orbit", new object[] { "Quastania" } },
            { "hud.common.open_named", new object[] { "Gravitational lens near Quastania" } },
            { "hud.fleet.hauler", new object[] { 12 } },
            { "hud.fleet.hauler_level", new object[] { 12, "12.5K" } },
            { "hud.fleet.route", new object[] { "Quastania", "Quastania", "alloy", 999 } },
            { "hud.fleet.moving", new object[] { "48.5/s", "99.5/s", "Hauler at capacity" } },
            { "hud.fleet.vessel", new object[] { 3 } },
            { "hud.fleet.vessel_busy", new object[] { "12m 05s" } },
            { "hud.route.from", new object[] { "Quastania" } },
            { "hud.route.to", new object[] { "Quastania" } },
            { "hud.route.cargo", new object[] { "Alloy" } },
            { "hud.route.carries", new object[] { "99.5/s", 120 } },
            { "hud.research.balance", new object[] { "999.9K" } },
            { "hud.research.branch", new object[] { "DEVELOPMENT", 12, 12 } },
            { "hud.research.in_progress", new object[] { "12h 05m" } },
            { "hud.research.needs", new object[] { "Planetary Engineering" } },
            { "hud.research.needs_more", new object[] { "Planetary Engineering", 2 } },
            { "hud.command.sell_ore", new object[] { "999.9K" } },
            { "hud.command.sell_alloy", new object[] { "999.9K" } },
            { "hud.command.ore_reserve", new object[] { "9999" } },
            { "hud.command.alloy_reserve", new object[] { "9999" } },
            { "hud.command.away_hours", new object[] { 36 } },
            { "hud.command.relief_value", new object[] { "1500" } },
            { "hud.command.market_value", new object[] { "99.9", "999.9" } },
            { "hud.event.days_left", new object[] { 7 } },
            { "hud.event.tier", new object[] { 3 } },
            { "hud.event.next", new object[] { "Scientific Breakthrough" } },
            { "hud.event.last_text", new object[] { "Scientific Breakthrough" } },
            { "hud.queue.row_value", new object[] { 3, 3 } },
            { "hud.queue.item_mega", new object[] { 6, "Interstellar Relay", 10 } },
            { "hud.queue.item_terraform", new object[] { 6, "Quastania", 4 } },
            { "hud.queue.when", new object[] { "12h 05m", "13h 10m" } },
            { "hud.queue.when_marked", new object[] { "12h 05m", "13h 10m" } },
            { "hud.queue.full", new object[] { 3 } },
            { "hud.terraform.needs_research", new object[] { "Planetary Engineering" } },
            { "hud.terraform.stages", new object[] { 4, 4 } },
            { "hud.terraform.attr_value", new object[] { 2, 2 } },
            { "hud.terraform.attr_done", new object[] { 2, 2 } },
            { "hud.terraform.bonus_now", new object[] { "100%" } },
            { "hud.terraform.stage_step", new object[] { 4, "Spread life across the islands" } },
            { "hud.terraform.working", new object[] { "12h 05m" } },
            { "hud.terraform.queued", new object[] { 4, "12h 05m" } },
            { "hud.terraform.needs_tier", new object[] { "Settlement" } },
            { "hud.terraform.next", new object[] { "25%" } },
            { "hud.terraform.next_last", new object[] { "25%" } },
            { "hud.terraform.start_title", new object[] { 4 } },
            { "hud.terraform.queue_title", new object[] { 4 } },
            { "hud.terraform.busy", new object[] { "Quastania" } },
            { "hud.body.orbital_needs", new object[] { "Orbital Platforms" } },
            { "hud.body.max_colonies", new object[] { 12 } },
            { "hud.discoveries.summary", new object[] { 99, 99 } },
            { "hud.discoveries.entry", new object[] { "Not analysed", "Quastania" } },
            { "hud.discoveries.more", new object[] { 99 } },
        };

        private static void AddClean(StringTable t)
        {
            // fmt.per_second ("{0}/s") is already in the table since v0.28.0 (AddFeel); Format.PerSecond uses it.

            // The Command tab's two views, and the Goals view before it has anything to show.
            t.Add("hud.command.seg_station", "Station")
             .Add("hud.command.seg_goals", "Goals")
             .Add("hud.command.goals_empty", "Milestones and the weekly event appear here once the first contracts are done.");

            // The Settings overlay behind the gear in the top bar.
            t.Add("hud.settings.open", "Settings")
             .Add("hud.settings.help_title", "Help")
             .Add("hud.settings.game_title", "Your game")
             .Add("hud.settings.smooth", "Smooth (60 fps): {0}")
             .Add("hud.settings.smooth_note", "60 frames a second while you touch the screen and for 2 seconds after, slower when idle to save battery.");

            // About: the version line (7 taps flip the developer details) and the toggle toasts.
            t.Add("hud.about.version", "Version {0}")
             .Add("hud.about.developer_on", "Developer details on")
             .Add("hud.about.developer_off", "Developer details off");

            // Cards: the details toggle in the header and the overflow button (with its text alternative).
            t.Add("hud.card.info", "Details")
             .Add("hud.card.more", "...")
             .Add("hud.card.more_tip", "More actions");

            // The station's stock and the away rules, as rows.
            t.Add("hud.command.stock_title", "Station stock")
             .Add("hud.command.away_limit", "Work goes on for")
             .Add("hud.command.away_hours", "up to {0} h")
             .Add("hud.command.relief_row", "Credit floor")
             .Add("hud.command.relief_value", "{0} cr");

            // The cards' details (*.info): the explanations that used to fill the cards.
            t.Add("hud.colony.info", "Power runs the machines. Ore and alloy wait in storage here until a hauler takes them to the station.")
             .Add("hud.colony.focus_info", "Colony focus: {0} The first pick is free; a change costs credits.")
             .Add("hud.colony.focus_free", "The first pick is free")
             .Add("hud.colony.focus_cost", "A change costs {0} cr")
             .Add("hud.fleet.info", "Scouts survey worlds and jump to new stars: tap an unsurveyed world, or a star on the galaxy map, to send one. Haulers carry ore and alloy along their route; one with no route moves nothing.")
             .Add("hud.fleet.info_vessels", "Research vessels study the anomalies your scouts find: tap a found anomaly in a star system to send one.")
             .Add("hud.route.info", "A hauler picks up at one place and delivers to another, trip after trip. Ore and alloy that reach the station sell there, or wait in its stock up to the amount you keep.")
             .Add("hud.research.info", "Surveys, contracts and laboratories bring in data. Research spends it one project at a time, and every finished project lasts for the rest of the game.")
             .Add("hud.event.last_info", "The rewards of last week are added for you at the end of this week if you have not claimed them.")
             .Add("hud.queue.info", "While a stage is building, the Megaprojects card and the Terraforming card of a colony offer Queue next. A full queue frees a place when its next stage starts, or when you cancel one.")
             .Add("hud.queue.row_mega", "Megaprojects")
             .Add("hud.queue.row_terraform", "Terraforming")
             .Add("hud.queue.row_value", "{0} of {1} queued")
             .Add("hud.terraform.info", "The last stage opens one more building site. One stage is worked on at a time across all your worlds; queue the next and it starts by itself.")
             .Add("hud.terraform.stage_step", "Stage {0}: {1}")
             .Add("hud.discoveries.info", "Scouts find anomalies when they survey worlds in other star systems. A research vessel studies one, and you choose what to do with the result.");

            // Commissions with a sender and a place (Next strip, Soon slot): {0} the place, {1} the target.
            t.Add("commission.ask.alloy", "{0} foundry wants {1} alloy")
             .Add("commission.ask.ore", "{0} smelters want {1} ore")
             .Add("commission.ask.credits", "{0} traders want {1} credits")
             .Add("commission.ask.data", "{0} labs want {1} data");

            // The save code: copy, load, the confirm with its before and after summary, and the errors.
            t.Add("hud.savecode.title", "Save code")
             .Add("hud.savecode.info", "Copy your game as a code to keep it safe or move it to another phone. No account, and nothing is sent anywhere.")
             .Add("hud.savecode.copy", "Copy save code")
             .Add("hud.savecode.copied", "Save code copied")
             .Add("hud.savecode.load", "Load save code")
             .Add("hud.savecode.paste", "Paste")
             .Add("hud.savecode.field_hint", "Paste a save code here")
             .Add("hud.savecode.confirm_title", "Load this game?")
             .Add("hud.savecode.confirm_text", "Your current game is kept as a backup on this phone.")
             .Add("hud.savecode.col_now", "Now")
             .Add("hud.savecode.col_code", "In the code")
             .Add("hud.savecode.row_credits", "Credits")
             .Add("hud.savecode.row_station", "Station level")
             .Add("hud.savecode.row_colonies", "Colonies")
             .Add("hud.savecode.row_systems", "Systems")
             .Add("hud.savecode.row_time", "Since the start")
             .Add("hud.savecode.confirm_ok", "Load it")
             .Add("hud.savecode.confirm_cancel", "Keep my game")
             .Add("hud.savecode.loaded", "Save code loaded")
             .Add("hud.savecode.err.empty", "Paste a save code first.")
             .Add("hud.savecode.err.prefix", "That is not a Long Orbit save code.")
             .Add("hud.savecode.err.checksum", "This code is damaged or cut short. Copy it again.")
             .Add("hud.savecode.err.corrupt", "This code could not be read.")
             .Add("hud.savecode.err.newer", "This code is from a newer version of Long Orbit.")
             .Add("hud.savecode.err.unreadable", "This code does not hold a game this version can load.");
        }
    }
}
