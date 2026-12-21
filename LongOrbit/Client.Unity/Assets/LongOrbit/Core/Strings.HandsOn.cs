namespace LongOrbit.Core
{
    /// <summary>
    /// Text of v0.29.1 "Hands on": the breakpoint banner (a reached breakpoint is a moment, not a
    /// toast), the income roll under Credits, the Upgrades view on the Colonies tab, the ladder at
    /// the top of the facility and hauler cards with its "To Twin Drills" Next chip, the mined and
    /// refined rates in the resource bar, the short-tap hint of the hold-to-launch control, and the
    /// note for the automatic switch to Low graphics. Warm wording only on the banner.
    /// </summary>
    public static partial class Strings
    {
        private static void AddHandsOn(StringTable t)
        {
            // The breakpoint banner. In every title {0} is the breakpoint's name in capitals
            // (BreakpointName or HaulerBreakpointName, ToUpperInvariant). {1} is one of the
            // hud.banner.word.* words. Extractor and Refinery use hud.banner.breakpoint, a Generator
            // breakpoint_power, a Laboratory or Harvester breakpoint_output, a hauler breakpoint_hauler.
            // The second line names the place: the world ({0} = body name) or the hauler number.
            // Breakpoints that joined one banner are counted on that line, never in the title
            // (breakpoint_more{_one}, after the place with breakpoint_where_more when all share it).
            t.Add("hud.banner.breakpoint_eyebrow", "Breakpoint reached")
             .Add("hud.banner.breakpoint", "{0}: x2 {1}, x2 cargo")
             .Add("hud.banner.breakpoint_power", "{0}: x2 power")
             .Add("hud.banner.breakpoint_output", "{0}: x2 {1}")
             .Add("hud.banner.breakpoint_hauler", "{0}: x2 cargo")
             .Add("hud.banner.breakpoint_where", "On {0}")
             .Add("hud.banner.breakpoint_hauler_where", "Hauler {0}")
             .Add("hud.banner.breakpoint_more", "{0} more breakpoints")
             .Add("hud.banner.breakpoint_more_one", "1 more breakpoint")
             .Add("hud.banner.breakpoint_where_more", "{0}, {1}")
             .Add("hud.banner.word.ore", "ore")
             .Add("hud.banner.word.alloy", "alloy")
             .Add("hud.banner.word.data", "data")
             .Add("hud.banner.word.gas", "gas income");

            // The income roll: for a moment after a breakpoint the readout under Credits shows the
            // old rate struck through and the new one. Rich text; {0} old and {1} new, both
            // Format.Compact at the credits scale, as income.rate.
            t.Add("hud.income.roll", "<s>+{0}</s>  +{1}/s");

            // The Upgrades view: a two-way segmented control at the top of the Colonies tab, then one
            // row per built facility ("Extractor Lv 4") and per hauler ("Hauler 2 Lv 3").
            t.Add("hud.colonies.seg_list", "Colonies")
             .Add("hud.colonies.seg_upgrades", "Upgrades")
             .Add("hud.upgrades.facility", "{0} Lv {1}")
             .Add("hud.upgrades.hauler", "Hauler {0} Lv {1}")
             .Add("hud.upgrades.buy", "Buy")
             .Add("hud.upgrades.buy_to", "To Lv {0}")
             .Add("hud.upgrades.order", "Biggest income gain for your credits first")
             .Add("hud.upgrades.none", "Build a facility to see its upgrades here.")
             .Add("hud.upgrades.no_route", "No route");

            // The ladder at the top of a facility or hauler card: the pips, then how far the next
            // breakpoint is and what it does ({1} or {0} of the _one form is its name in capitals,
            // the last argument Strings.BreakpointEffect or HaulerBreakpointEffect). building: a
            // breakpoint paid for and under construction. cost: on the cards, what every level to it
            // costs ({0} = the price), while the selected amount does not reach it. pips_text is the
            // pips as text when Status markers are on. hud.buy.to_breakpoint is the Next chip on a
            // facility card while a breakpoint is ahead ({0} = the breakpoint's name).
            t.Add("hud.ladder.level", "Lv {0}")
             .Add("hud.ladder.to_breakpoint", "{0} levels to {1}: {2}")
             .Add("hud.ladder.to_breakpoint_one", "1 level to {0}: {1}")
             .Add("hud.ladder.building", "Building {0}")
             .Add("hud.ladder.cost", "for {0}")
             .Add("hud.ladder.top", "Top of the ladder")
             .Add("hud.ladder.pips_text", "{0}/{1}")
             .Add("hud.buy.to_breakpoint", "To {0}");

            // Resource bar slots that show a rate while the stock is 0 (ore and alloy sell on
            // arrival): {0} is Format.Compact of the rate, with a small caption under it.
            t.Add("hud.res.flow", "+{0}/s")
             .Add("hud.res.flow_min", "+{0}/min")
             .Add("hud.res.mined", "mined")
             .Add("hud.res.refined", "refined");

            // A press on the hold-to-launch control let go too soon.
            t.Add("hud.launch.keep_holding_tap", "Keep holding, or tap Launch now");

            // Shown once when slow frames switch graphics to Low on their own.
            t.Add("hud.quality.auto_low", "Graphics set to Low for smoother play. You can change it in Settings.");
            // Shown once to a player with a game in progress whose phone the first-launch check put on Low.
            t.Add("hud.quality.tier_low", "Graphics set to Low for this phone. You can change it in Settings.");
        }
    }
}
