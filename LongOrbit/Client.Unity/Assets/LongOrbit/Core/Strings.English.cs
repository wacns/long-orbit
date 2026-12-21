namespace LongOrbit.Core
{
    /// <summary>
    /// The built-in English table. Facility, research and contract text comes from the definitions
    /// in GameConfig.CreateDefault (their English fields are the source); everything else is listed
    /// here. A translation supplies the same keys (Strings.English.Keys lists them all).
    /// </summary>
    public static partial class Strings
    {
        private static StringTable BuildEnglish()
        {
            var t = new StringTable("en", false);
            var config = GameConfig.CreateDefault();
            AddDefinitions(t, config);
            AddCore(t);
            AddNames(t);
            AddHud(t);
            AddWorld(t);
            AddGuide(t);
            AddMilestones(t);
            AddAccessibility(t);
            AddLoading(t);
            AddMegaprojects(t, config);
            AddAnomalies(t, config);
            AddEvents(t);
            AddTerraforming(t);
            AddBuildQueue(t);
            AddOpening(t);
            AddStory(t);
            AddCredits(t);
            AddFeel(t);
            AddHandsOn(t);
            AddVerbs(t);
            AddLadders(t);
            return t;
        }

        /// <summary>facility.*, research.*, contract.* from the English fields of the definitions.</summary>
        private static void AddDefinitions(StringTable t, GameConfig c)
        {
            foreach (var d in c.Facilities.Values)
            {
                string key = FacilityKey(d.Type);
                t.Add(key + ".name", d.Name);
                t.Add(key + ".blurb", d.Blurb);
                // English indefinite article: "a Generator", "an Extractor".
                bool vowel = d.Name.Length > 0 && "AEIOU".IndexOf(char.ToUpperInvariant(d.Name[0])) >= 0;
                t.Add(key + ".a", (vowel ? "an " : "a ") + d.Name);
            }
            foreach (var r in c.Research)
            {
                string key = ResearchKey(r.Id);
                t.Add(key + ".name", r.Name);
                t.Add(key + ".blurb", r.Blurb);
            }
            foreach (var k in c.Contracts)
            {
                string key = ContractKey(k);
                t.Add(key + ".title", k.Title);
                t.Add(key + ".goal", k.Goal);
            }
        }

        /// <summary>Text made by the rules: errors, limits, job reports, commissions, number formats.</summary>
        private static void AddCore(StringTable t)
        {
            t.Add("err.ok", "Done")
             .Add("err.insufficient_credits", "Not enough credits")
             .Add("err.insufficient_alloy", "Not enough alloy at the station")
             .Add("err.insufficient_data", "Not enough research data")
             .Add("err.unknown_target", "That is no longer available")
             .Add("err.busy", "Already busy")
             .Add("err.not_allowed", "Not possible here")
             .Add("err.prerequisite_missing", "Requirements not met yet")
             .Add("err.already_done", "Already done")
             .Add("err.slot_occupied", "That site is already in use")
             .Add("err.max_level", "Already at the maximum level")
             .Add("err.limit_reached", "Limit reached")
             .Add("err.nothing_to_do", "Nothing to do")
             .Add("err.invalid", "Invalid request");

            t.Add("limit.storage_full", "Storage full")
             .Add("limit.no_input", "Out of ore")
             .Add("limit.output_full", "Alloy storage full")
             .Add("limit.hauler_capacity", "Hauler at capacity")
             .Add("limit.source_empty", "Waiting for cargo")
             .Add("limit.destination_full", "Destination full")
             .Add("limit.running", "Running");

            t.Add("loc.station", "Station")
             .Add("loc.unknown", "Unknown");

            t.Add("job.facility_ready", "{0} Lv {1} ready on {2}")
             .Add("job.research_complete", "Research complete: {0}")
             .Add("job.scout_arrived", "Scout arrived at {0}")
             .Add("job.scout_reached", "Scout reached {0}")
             .Add("job.station_upgraded", "Command station upgraded to level {0}");

            t.Add("commission.alloy.title", "Alloy Shipment")
             .Add("commission.alloy.goal", "Deliver {0} alloy to the station.")
             .Add("commission.ore.title", "Ore Quota")
             .Add("commission.ore.goal", "Mine {0} ore across your colonies.")
             .Add("commission.credits.title", "Trade Drive")
             .Add("commission.credits.goal", "Earn {0} credits from sales.")
             .Add("commission.data.title", "Research Push")
             .Add("commission.data.goal", "Produce {0} research data in your laboratories.")
             .Add("commission.numbered", "{0} {1}");

            // Number formats (Format.cs). Digits are always formatted culture-invariant before they get here.
            t.Add("fmt.seconds", "{0}s")
             .Add("fmt.minutes_seconds", "{0}m {1}s")
             .Add("fmt.hours_minutes", "{0}h {1}m")
             .Add("fmt.days_hours", "{0}d {1}h")
             .Add("fmt.per_minute", "{0}/min")
             .Add("fmt.percent", "{0}%")
             .Add("fmt.suffix.thousand", "K")
             .Add("fmt.suffix.million", "M")
             .Add("fmt.suffix.billion", "B")
             .Add("fmt.suffix.trillion", "T");
        }

        /// <summary>Names shared by the HUD, the world labels and the guide.</summary>
        private static void AddNames(StringTable t)
        {
            t.Add("res.credits", "Credits")
             .Add("res.ore", "Ore")
             .Add("res.alloy", "Alloy")
             .Add("res.data", "Data")
             .Add("cargo.ore", "ore")
             .Add("cargo.alloy", "alloy");

            t.Add("body.type.rocky", "Rocky world")
             .Add("body.type.desert", "Desert world")
             .Add("body.type.frozen", "Frozen world")
             .Add("body.type.ocean", "Ocean world")
             .Add("body.type.volcanic", "Volcanic world")
             .Add("body.type.gasgiant", "Gas giant")
             .Add("body.type.unknown", "Unknown world")
             .Add("body.blurb.rocky", "Rich, easy ore. Weak sunlight means more generators.")
             .Add("body.blurb.desert", "Blazing sun makes power cheap. Thin ore deposits.")
             .Add("body.blurb.frozen", "Cold and dim, but its ice cores boost laboratories by 50%.")
             .Add("body.blurb.ocean", "Gentle and roomy: five building sites and a 20% lab bonus. Little ore.")
             .Add("body.blurb.volcanic", "The richest ore and 30% faster smelting, but everything draws 30% more power.")
             .Add("body.blurb.gasgiant", "No surface and no ore, but platforms in orbit can skim its atmosphere for gas to sell, and generators run stronger here.")
             .Add("body.blurb.unknown", "Nothing is known about this world yet.")
             .Add("body.unsurveyed", "Unsurveyed");

            t.Add("tier.1", "Outpost")
             .Add("tier.2", "Settlement")
             .Add("tier.3", "Colony");

            t.Add("star.kind.0", "Yellow star")
             .Add("star.kind.1", "Orange dwarf")
             .Add("star.kind.2", "Blue-white star")
             .Add("star.kind.3", "Red dwarf");

            t.Add("focus.mining", "Mining")
             .Add("focus.industry", "Industry")
             .Add("focus.science", "Science");

            t.Add("branch.propulsion.name", "Propulsion")
             .Add("branch.propulsion.blurb", "Scouts, haulers and jump expeditions.")
             .Add("branch.industry.name", "Industry")
             .Add("branch.industry.blurb", "Power, mining, refining and construction.")
             .Add("branch.development.name", "Development")
             .Add("branch.development.blurb", "Colonies, storage, trade and time away.");
        }

        private static void AddHud(StringTable t)
        {
            // Shared bits
            t.Add("hud.common.on", "ON")
             .Add("hud.common.off", "OFF")
             .Add("hud.common.and", " and ")
             .Add("hud.common.of_cap", "{0} / {1}")
             .Add("hud.common.open_named", "Open {0}")
             .Add("hud.common.open_research", "Open research")
             .Add("hud.common.scouts_busy", "All your scouts are busy.")
             .Add("hud.common.collect_survey", "Collect survey results")
             .Add("hud.common.upgrading", "Upgrading to level {0}. Ready in {1}")
             .Add("hud.common.close", "Close")
             .Add("hud.common.cancel", "Cancel")
             .Add("hud.common.plus", "+{0}")
             // The disclosure for longer descriptions (the build menu), and the headings of chip rows
             .Add("hud.common.details", "Details")
             .Add("hud.common.hide_details", "Hide details");

            t.Add("hud.cost.credits", "{0} cr")
             .Add("hud.cost.alloy", "{0} alloy")
             .Add("hud.cost.data", "{0} data")
             .Add("hud.cost.free", "free")
             .Add("hud.cost.join", " + ");

            // Contract card
            t.Add("hud.contract.all_done", "ALL CONTRACTS COMPLETE")
             .Add("hud.contract.all_done_text", "Every contract is fulfilled. Keep expanding your colonies; new contracts arrive with future updates.")
             .Add("hud.contract.commission", "COMMISSION {0}")
             .Add("hud.contract.number", "CONTRACT {0} OF {1}")
             .Add("hud.contract.reward", "Reward {0}")
             .Add("hud.contract.claim", "Claim reward");

            // Tabs
            t.Add("hud.tab.map", "Map")
             .Add("hud.tab.colonies", "Colonies")
             .Add("hud.tab.fleet", "Fleet")
             .Add("hud.tab.research", "Research")
             .Add("hud.tab.command", "Command");

            // System view and galaxy map
            t.Add("hud.map.hint", "{0} system  -  tap a world to inspect it")
             .Add("hud.map.galaxy", "Galaxy map")
             .Add("hud.galaxy.hint_one", "Galaxy map  -  {0} system open. Tap a star.")
             .Add("hud.galaxy.hint_many", "Galaxy map  -  {0} systems open. Tap a star.")
             .Add("hud.galaxy.hint_one_sectors", "Galaxy map  -  {0} system open across {1} sectors. Tap a star.")
             .Add("hud.galaxy.hint_many_sectors", "Galaxy map  -  {0} systems open across {1} sectors. Tap a star.")
             .Add("hud.galaxy.back", "Back to {0}");

            t.Add("hud.star.uncharted", "Uncharted star")
             .Add("hud.star.home", "Home")
             .Add("hud.star.open", "Open")
             .Add("hud.star.charted", "Charted")
             .Add("hud.star.unknown", "Unknown")
             .Add("hud.star.back", "Back")
             .Add("hud.star.uncharted_text", "No jump lane from an open system reaches this star yet. Open one of its neighbours first.")
             .Add("hud.star.summary", "{0} with {1} worlds.")
             .Add("hud.star.summary_sector", "{0} with {1} worlds in Sector {2}.")
             .Add("hud.star.surveyed", "Worlds surveyed")
             .Add("hud.star.surveyed_value", "{0} of {1}")
             .Add("hud.star.colonies", "Colonies")
             .Add("hud.star.jumping", "Scout jumping. Arrives in {0}")
             .Add("hud.star.charted_ready", "The scout has charted a safe approach. Collect its findings to open the system.")
             .Add("hud.star.needs_jump_drive", "Scouts need the Jump Drive to travel between stars.")
             .Add("hud.star.needs_gate", "This star lies across a sector gate. Scouts need the Sector Gate research to cross into Sector {0}.")
             .Add("hud.star.gate_text", "A gate jump crosses into Sector {0} and opens this system. It costs {1} times a normal jump and takes {2} longer.")
             .Add("hud.star.jump_text", "A jump expedition opens this system so your scouts can survey its worlds. It also brings back research data.")
             .Add("hud.star.gate_button", "Jump through the gate  -  {0}  -  {1}")
             .Add("hud.star.jump_button", "Send jump expedition  -  {0}  -  {1}")
             // Button titles: the price and time are shown as chips under them
             .Add("hud.star.gate_title", "Jump through the gate")
             .Add("hud.star.jump_title", "Send jump expedition")
             .Add("hud.star.cannot_pay", "Not enough credits or alloy yet.");

            // World drawer
            t.Add("hud.body.unknown_text", "Nothing is known about this world yet. A scout survey reveals its deposits, sunlight and building sites, and brings back research data.")
             .Add("hud.body.send_scout", "Send scout  -  {0}s")
             .Add("hud.body.en_route", "Scout en route. Arrives in {0}")
             .Add("hud.body.in_orbit", "The scout is in orbit and has finished scanning.")
             .Add("hud.body.ore_richness", "Ore richness")
             .Add("hud.body.sunlight", "Sunlight")
             .Add("hud.body.sites", "Building sites")
             .Add("hud.body.view_tier.1", "View outpost")
             .Add("hud.body.view_tier.2", "View settlement")
             .Add("hud.body.view_tier.3", "View colony")
             .Add("hud.body.max_colonies", "You already run the maximum of {0} colonies.")
             .Add("hud.body.establish", "Establish outpost  -  {0}")
             // Gas giants (v0.12.0): orbital platforms
             .Add("hud.body.orbital_sites", "Orbital sites")
             .Add("hud.body.orbital_power", "Generator output")
             .Add("hud.body.orbital_text", "A colony here lives on up to {0} platforms circling the planet. Gas Harvesters sell its gases for credits, generators run {1} stronger, and refineries work on ore hauled in.")
             .Add("hud.body.orbital_needs", "Settling a gas giant needs the {0} research.")
             .Add("hud.body.establish_orbital", "Establish orbital platform  -  {0}")
             .Add("hud.body.establish_title", "Establish outpost")
             .Add("hud.body.establish_orbital_title", "Establish orbital platform");

            // Facility figures
            t.Add("hud.stat.power", "{0} power")
             .Add("hud.stat.ore", "{0} ore")
             .Add("hud.stat.alloy", "{0} alloy")
             .Add("hud.stat.data", "{0} data")
             .Add("hud.stat.depot", "+{0} ore, +{1} alloy storage")
             .Add("hud.stat.credits", "{0} credits")
             .Add("hud.stat.no_power", "no power needed")
             .Add("hud.stat.uses_power", "uses {0} power")
             .Add("hud.stat.line", "{0}, {1}");

            // Colony close-up
            t.Add("hud.colony.system_view", "System view")
             .Add("hud.colony.tap_site", "{0}. Tap a site on the planet to build or upgrade.")
             .Add("hud.colony.power", "Power")
             .Add("hud.colony.power_line", "{0} made / {1} needed")
             .Add("hud.colony.power_short", "{0} made / {1} needed  -  machines at {2}")
             .Add("hud.colony.no_extractor", "No extractor running yet.")
             .Add("hud.colony.mining", "Mining {0} of {1}")
             .Add("hud.colony.mining_full", "Mining {0} of {1}  -  storage full, haul ore away faster")
             .Add("hud.colony.no_refinery", "No refinery running yet.")
             .Add("hud.colony.smelting", "Smelting {0} of {1}")
             .Add("hud.colony.smelting_short", "Smelting {0} of {1}  -  short of ore")
             .Add("hud.colony.smelting_full", "Smelting {0} of {1}  -  alloy storage full")
             .Add("hud.colony.lab", "Research {0} data")
             .Add("hud.colony.tap_platform", "{0}. Tap a platform in orbit to build or upgrade.")
             .Add("hud.colony.no_ore_orbital", "No ore to mine in orbit. Haul ore in to run a refinery.")
             .Add("hud.colony.harvest", "Selling gas for {0} credits")
             .Add("hud.colony.no_harvester", "No gas harvester running yet.")
             .Add("hud.colony.focus", "Colony focus")
             .Add("hud.colony.focus_rule", "+{0}% to the chosen work, -{1}% to the other two.")
             .Add("hud.colony.focus_first", "Pick a speciality: {0} The first choice is free.")
             .Add("hud.colony.focus_change", "{0} Changing costs {1} cr.")
             .Add("hud.colony.grow", "Grow to {0}  -  {1}")
             .Add("hud.colony.grow_title", "Grow to {0}")
             .Add("hud.colony.grow_site", "Adds one more building site and more storage.")
             .Add("hud.colony.grow_storage", "Adds more storage.");

            // Building site
            t.Add("hud.slot.back", "Back to colony overview")
             .Add("hud.slot.locked", "Site {0} is locked")
             .Add("hud.slot.locked_text", "Grow the colony to its next tier to open this site.")
             .Add("hud.slot.choose", "Site {0}  -  choose what to build")
             .Add("hud.slot.option_detail", "{0}  {1}, {2}.")
             .Add("hud.slot.option_locked", "{0}  -  locked")
             .Add("hud.slot.option_locked_detail", "Available once you claim the \"{0}\" contract. Start with {1} and {2}.")
             .Add("hud.slot.option", "{0}  -  {1}  -  {2}")
             .Add("hud.slot.option_unavailable", "{0}  -  not possible here")
             .Add("hud.slot.no_extractor_orbital", "A gas giant has no surface ore to mine. Build {0} instead.")
             .Add("hud.slot.platform", "Platform {0}  -  choose what to build")
             .Add("hud.slot.platform_locked", "Platform {0} is locked")
             .Add("hud.slot.title_level", "{0}  -  level {1}")
             .Add("hud.slot.constructing", "Under construction. Ready in {0}")
             .Add("hud.slot.now", "Now")
             .Add("hud.slot.level", "Level {0}")
             .Add("hud.slot.upgrade", "Upgrade  -  {0}  -  {1}")
             .Add("hud.slot.upgrade_title", "Upgrade to level {0}")
             .Add("hud.slot.max_level", "Maximum level reached.")
             .Add("hud.slot.demolish_confirm", "Confirm: demolish with no refund")
             .Add("hud.slot.demolish", "Demolish to free this site");

            // Colonies tab
            t.Add("hud.colonies.title", "Colonies")
             .Add("hud.colonies.slots", "{0} of {1} colony slots in use")
             .Add("hud.colonies.none", "No colonies yet. Send your scout to survey a world, then establish an outpost there.")
             .Add("hud.colonies.open", "Open")
             .Add("hud.colonies.where", "{0} in the {1} system")
             .Add("hud.colonies.stock", "Ore {0} / {1}    Alloy {2} / {3}")
             .Add("hud.status.short_power", "Short of power ({0})")
             .Add("hud.status.ore_full", "Ore storage full")
             .Add("hud.status.mining", "Mining {0}")
             .Add("hud.status.refinery_short", "Refinery short of ore")
             .Add("hud.status.alloy_full", "Alloy storage full")
             .Add("hud.status.smelting", "Smelting {0}")
             .Add("hud.status.research", "Research {0}")
             .Add("hud.status.gas_sales", "Gas sales {0} credits")
             .Add("hud.status.nothing", "Nothing built yet.")
             .Add("hud.status.join", "  -  ");

            // Fleet tab and route editor
            t.Add("hud.fleet.title", "Fleet")
             .Add("hud.fleet.scout", "Scout {0}")
             .Add("hud.fleet.scout_idle", "Idle. Tap an unsurveyed world, or a star on the galaxy map, to send it out.")
             .Add("hud.fleet.jumping", "Jumping to {0}. Arrives in {1}")
             .Add("hud.fleet.surveying", "Surveying {0}. Arrives in {1}")
             .Add("hud.fleet.arrived", "Arrived at {0} with results ready.")
             .Add("hud.fleet.in_orbit", "In orbit around {0} with results ready.")
             .Add("hud.fleet.hauler", "Hauler {0}")
             .Add("hud.fleet.hauler_level", "Level {0}  -  holds {1}")
             .Add("hud.fleet.no_route", "No route. An idle hauler moves nothing.")
             .Add("hud.fleet.route", "{0} to {1}  -  {2}  -  round trip {3}s")
             .Add("hud.fleet.moving", "Moving {0} of {1}  -  {2}")
             .Add("hud.fleet.set_route", "Set route")
             .Add("hud.fleet.change_route", "Change route")
             .Add("hud.fleet.upgrade", "Upgrade  -  {0}")
             .Add("hud.fleet.buy_scout", "Buy another scout  -  {0}")
             .Add("hud.fleet.buy_hauler", "Buy another hauler  -  {0}")
             .Add("hud.fleet.upgrade_title", "Upgrade to level {0}")
             .Add("hud.fleet.buy_scout_title", "Buy another scout")
             .Add("hud.fleet.buy_hauler_title", "Buy another hauler")
             .Add("hud.fleet.buy_vessel_title", "Buy a research vessel")
             .Add("hud.route.needs_colony", "Routes need a colony. Establish an outpost first.")
             .Add("hud.route.tap_line", "Tap a line to change it")
             .Add("hud.route.from", "Pick up at:  {0}")
             .Add("hud.route.to", "Deliver to:  {0}")
             .Add("hud.route.cargo", "Cargo:  {0}")
             .Add("hud.route.carries", "Carries up to {0}, round trip {1}s.")
             .Add("hud.route.assign", "Assign")
             .Add("hud.route.stop", "Stop route");

            // Research tab
            t.Add("hud.research.title", "Research")
             .Add("hud.research.balance", "{0} data available. Surveys, contracts and laboratories produce data. One project runs at a time.")
             .Add("hud.research.branch", "{0}  -  {1} OF {2}")
             .Add("hud.research.done", "Done")
             .Add("hud.research.cost", "{0}  -  {1}")
             .Add("hud.research.in_progress", "In progress. Done in {0}")
             .Add("hud.research.needs", "Needs {0} first.")
             .Add("hud.research.start", "Start research");

            // Command tab
            t.Add("hud.command.title", "Command station")
             .Add("hud.command.intro", "Everything your haulers deliver arrives here. Alloy kept in stock pays for upgrades and research.")
             .Add("hud.command.sell_ore", "Sell all ore  (+{0} cr)")
             .Add("hud.command.sell_alloy", "Sell all alloy  (+{0} cr)")
             .Add("hud.command.away", "While you are away")
             .Add("hud.command.away_text", "Colonies and haulers keep working for up to {0} hours after you close the game. Research, construction and surveys always finish on time.")
             .Add("hud.command.relief", "If your credits ever fall below {0}, the station tops them back up slowly, so you can never be stuck with nothing to build.")
             .Add("hud.command.market", "Market price")
             .Add("hud.command.market_value", "ore {0} cr, alloy {1} cr")
             .Add("hud.command.systems", "Star systems")
             .Add("hud.command.view_system", "View {0}")
             .Add("hud.about.title", "About")
             .Add("hud.about.text", "Long Orbit {0}. Progress is saved on this device only and is not backed up online.")
             .Add("hud.about.startup", "Last start: {1} s to ready ({0}).")
             .Add("hud.about.reset_confirm", "Confirm: erase all progress")
             .Add("hud.about.keep", "Keep my progress")
             .Add("hud.about.reset", "Start over");

            // Station card
            t.Add("hud.station.title", "Station")
             .Add("hud.station.level", "Level {0} of {1}")
             .Add("hud.station.now", "Now: {0}.")
             .Add("hud.station.full", "Fully upgraded.")
             .Add("hud.station.will_give", "Level {0} will give:")
             .Add("hud.station.gives", "Level {0} gives:")
             .Add("hud.station.under_way", "Upgrade under way")
             .Add("hud.station.upgrade", "Upgrade to level {0}  -  {1}  -  {2}")
             .Add("hud.station.upgrade_title", "Upgrade to level {0}")
             .Add("hud.station.summary", "stores {0} ore and {1} alloy, room for {2} haulers")
             .Add("hud.station.summary_upgraded", "stores {0} ore and {1} alloy, room for {2} haulers, station round trips {3} shorter, ore sells for +{4}")
             .Add("hud.station.gain_storage", "Storage: {0} ore (now {1}) and {2} alloy (now {3}).")
             .Add("hud.station.gain_docking", "Docking: hauler round trips to and from the station {0} shorter (now {1}), so those routes carry more.")
             .Add("hud.station.gain_market", "Market: ore sells for +{0} (now +{1}).")
             .Add("hud.station.gain_market_alloy", "Market: ore sells for +{0} (now +{1}), alloy for {2} cr (now {3} cr).")
             .Add("hud.station.gain_bay", "Hauler bay: room for {0} haulers (now {1}).")
             .Add("hud.station.next_bay", "Next hauler bay at level {0}.");

            // Settings card
            t.Add("hud.settings.title", "Settings")
             .Add("hud.settings.text", "Kept on this device, separately from your progress.")
             .Add("hud.settings.sound", "Sound: {0}")
             .Add("hud.settings.effects", "Effects volume  {0}%")
             .Add("hud.settings.ambience", "Ambience volume  {0}%")
             .Add("hud.settings.motion", "Reduced motion: {0}")
             .Add("hud.settings.quality", "Graphics quality: {0}")
             .Add("hud.settings.high", "High")
             .Add("hud.settings.low", "Low")
             .Add("hud.settings.high_note", "Glow effects at full resolution.")
             .Add("hud.settings.low_note", "No glow effects, lower resolution, 30 fps. Saves battery.")
             .Add("hud.settings.guidance", "Guidance hints: {0}");

            // Welcome-back summary
            t.Add("hud.away.eyebrow", "WELCOME BACK")
             .Add("hud.away.title", "Away for {0}")
             .Add("hud.away.text", "Here is what your colonies did while you were gone.")
             .Add("hud.away.credits", "Credits earned")
             .Add("hud.away.ore", "Ore mined")
             .Add("hud.away.alloy", "Alloy smelted")
             .Add("hud.away.data", "Research data")
             .Add("hud.away.finished", "Finished while away")
             .Add("hud.away.more", "and {0} more")
             .Add("hud.away.cap", "Production paused after {0} away. That is the current away-time limit; research can extend it.")
             .Add("hud.away.continue", "Continue");

            // Button and line titles of the Megaprojects, Terraforming, Build queue, This week and
            // anomaly cards: their prices, rewards and times are shown as chips beside them.
            t.Add("hud.mega.start_title", "Start stage {0}")
             .Add("hud.mega.queue_title", "Queue next: stage {0}")
             .Add("hud.terraform.start_title", "Start stage {0}")
             .Add("hud.terraform.queue_title", "Queue next: stage {0}")
             .Add("hud.queue.paid_title", "Paid:")
             .Add("hud.event.reward_title", "Reward:")
             .Add("hud.event.reward_title_commendation", "Reward, with a commendation:")
             .Add("hud.anomaly.analyse_title", "Analyse");

            // Guidance line and app messages
            t.Add("hud.guide.next", "Next: {0}")
             .Add("app.save_restored", "Your latest save could not be read. The previous one was restored.")
             .Add("app.save_unreadable", "Your save could not be read. It was kept safe and a new game was started.");
        }

        /// <summary>Labels drawn over the 3D view (WorldView).</summary>
        private static void AddWorld(StringTable t)
        {
            t.Add("world.station", "Station")
             .Add("world.scout_en_route", "Scout en route {0}")
             .Add("world.survey_ready", "Survey ready")
             .Add("world.type_open", "{0} - open")
             .Add("world.site.locked", "Locked")
             .Add("world.site.build", "Build here")
             .Add("world.site.building", "Building {0}")
             .Add("world.site.facility", "{0} Lv {1}")
             .Add("world.site.upgrading", "Upgrading {0}")
             .Add("world.sector", "Sector {0}")
             .Add("world.star.home", "Home")
             .Add("world.star.colony_one", "{0} colony")
             .Add("world.star.colony_many", "{0} colonies")
             .Add("world.star.explored", "Explored")
             .Add("world.star.jumping", "Scout jumping {0}")
             .Add("world.star.jump_complete", "Jump complete")
             .Add("world.star.needs_jump_drive", "Needs Jump Drive")
             .Add("world.star.needs_gate", "Needs Sector Gate")
             .Add("world.star.gate", "Sector gate")
             .Add("world.star.reachable", "Reachable");
        }

        /// <summary>First-session guidance hints (Guide.cs). Hints start with a verb; the HUD adds "Next: ".</summary>
        private static void AddGuide(StringTable t)
        {
            t.Add("guide.claim", "Claim your contract reward")
             .Add("guide.scouts_busy", "Your scouts are busy. Wait for one to come back.")
             .Add("guide.survey.en_route", "Your scout is on its way to {0}. A survey shows what a world holds and brings back data.")
             .Add("guide.survey.send", "Send your scout to survey {0}")
             .Add("guide.survey.tap", "Tap {0} to send your scout")
             .Add("guide.survey.label", "Tap to send your scout")
             .Add("guide.claim_survey.fleet", "Collect the survey of {0}")
             .Add("guide.claim_survey.button", "Collect the survey results from {0}")
             .Add("guide.claim_survey.tap", "Tap {0} to see what your scout found")
             .Add("guide.claim_survey.label", "Survey ready")
             .Add("guide.outpost.first", "Establish your first outpost on {0}")
             .Add("guide.outpost.second", "Establish a second outpost on {0}")
             .Add("guide.outpost.tap", "Tap {0} to settle it")
             .Add("guide.outpost.label", "Tap to settle")
             .Add("guide.power_up.wait", "Your buildings are under construction. The Generator powers the Extractor, which mines ore.")
             .Add("guide.supply.wait", "Your hauler is carrying ore to the station, where it is sold for credits.")
             .Add("guide.refinery.working", "Your refinery is smelting ore into alloy. Alloy pays for upgrades and research.")
             .Add("guide.refinery.building", "Your refinery is under construction.")
             .Add("guide.alloy.wait", "Your hauler is bringing alloy home. Work like this carries on after you close the game.")
             .Add("guide.research.under_way", "Research under way: {0}.")
             .Add("guide.focus.back", "Go back to the colony overview to pick its focus")
             .Add("guide.focus.give", "Give {0} a focus. {1} suits it.")
             .Add("guide.jump.wait", "Your scout is jumping to {0}.")
             .Add("guide.jump.send", "Send a jump expedition to {0}")
             .Add("guide.jump.tap", "Tap {0} on the galaxy map")
             .Add("guide.jump.label", "Tap to plan a jump")
             .Add("guide.claim_jump.open", "Open {0} for your colonies")
             .Add("guide.claim_jump.tap", "Tap {0} to collect your scout's findings")
             .Add("guide.claim_jump.label", "Jump complete")
             .Add("guide.lab.building", "Your laboratory is under construction.")
             .Add("guide.lab.needs_power", "Your laboratory needs power. Upgrade the Generator on {0}.")
             .Add("guide.generator.building", "Your new generator is under construction.")
             .Add("guide.why.power_your_lab", "to power your laboratory")
             .Add("guide.why.research_data", "to produce research data")
             .Add("guide.why.power_a_lab", "to power a laboratory")
             .Add("guide.build.here", "Build {0} on this site")
             .Add("guide.build.here_for", "Build {0} on this site {1}")
             .Add("guide.build.tap", "Tap an empty site to build {0}")
             .Add("guide.build.tap_for", "Tap an empty site to build {0} {1}")
             .Add("guide.build.label", "Tap to build")
             .Add("guide.route.fleet_for_alloy", "Open the Fleet tab to get a hauler for alloy")
             .Add("guide.route.buy_hauler", "Buy a second hauler to carry alloy home")
             .Add("guide.route.open_fleet", "Open the Fleet tab to give your hauler a route")
             .Add("guide.route.edit", "Set a route for your hauler")
             .Add("guide.route.cargo", "Change the cargo to {0}")
             .Add("guide.route.from", "Pick up at {0}")
             .Add("guide.route.to", "Deliver to the station")
             .Add("guide.route.assign", "Assign the route to start hauling {0}")
             .Add("guide.research.open_tab", "Open the Research tab")
             .Add("guide.research.need_data", "{0} data")
             .Add("guide.research.need_alloy", "{0} alloy at the station")
             .Add("guide.research.start", "Start {0} research")
             .Add("guide.research.start_when", "Start {0} research once you have {1}")
             .Add("guide.nav.view_system", "View the {0} system")
             .Add("guide.nav.command_systems", "Open the Command tab to switch star systems")
             .Add("guide.nav.open_map", "Open the Map tab")
             .Add("guide.nav.back_to_system", "Go back to the {0} system")
             .Add("guide.nav.return", "Return to the system view")
             .Add("guide.nav.open_outpost", "Open your outpost on {0}")
             .Add("guide.nav.tap_outpost", "Tap {0} to open your outpost")
             .Add("guide.nav.tap_outpost_label", "Tap to open")
             .Add("guide.nav.open_galaxy", "Open the galaxy map")
             .Add("guide.nav.command_galaxy", "Open the Command tab to reach the galaxy map");
        }
    }
}
