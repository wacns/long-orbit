using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// Text of v0.31.0 "Climb past 10": the breakpoint names and effects of levels 15, 20 and 25 and
    /// the hauler's level 12, the ladder bar, the ladder banner, the station's eras and sale steps,
    /// the era card, the Refit card, scaled rewards, Expansions, Climb all and deep-space trade.
    /// ASCII only (the fonts carry no arrows or middle dots) and no apostrophes. Warm wording and "!"
    /// only on reward moments: job.ladder.*, hud.era.text.3, hud.era.text.4, hud.refit.continue and
    /// hud.climb.done. "Top of the ladder" is v0.29.1's hud.ladder.top (Strings.HandsOn.cs), and the
    /// bar's "Lv 17/25" is hud.ladder.level_of, because v0.29.1's hud.ladder.level is "Lv {0}".
    /// </summary>
    public static partial class Strings
    {
        /// <summary>The first level whose breakpoint uses the ladder wording (job.ladder.*, breakpoint.effect_ladder.*).</summary>
        private const int LadderWordingFromLevel = 15;

        /// <summary>
        /// What a facility breakpoint at <paramref name="level"/> does, in a few words: from level 15
        /// the ladder's effect ("+50% ore, x2 ore cargo, x2 power draw"), below it v0.29's doubling.
        /// </summary>
        public static string BreakpointEffect(FacilityType type, int level)
        {
            if (level >= LadderWordingFromLevel)
            {
                string key = "breakpoint.effect_ladder." + TypeKey(type);
                if (Current.Has(key)) return T(key);
            }
            return BreakpointEffect(type);
        }

        /// <summary>A name cut to <paramref name="max"/> characters plus "..." when it is longer, so a banner line fits a portrait screen.</summary>
        public static string ShortName(string name, int max = 14)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";
            if (max < 1 || name.Length <= max) return name;
            return name.Substring(0, max) + "...";
        }

        /// <summary>A station era's name ("Citadel Era" for era 3).</summary>
        public static string EraName(int era)
        {
            return T("era." + era.ToString(CultureInfo.InvariantCulture) + ".name");
        }

        internal static void AddLadders(StringTable t)
        {
            // Breakpoint names of levels 15, 20 and 25, next to v0.29's 5 and 10 (Strings.Opening.cs).
            t.Add("breakpoint.generator.15.name", "Fusion Spire")
             .Add("breakpoint.generator.20.name", "Plasma Crown")
             .Add("breakpoint.generator.25.name", "Stellar Heart")
             .Add("breakpoint.extractor.15.name", "Core Tap")
             .Add("breakpoint.extractor.20.name", "Mantle Drill")
             .Add("breakpoint.extractor.25.name", "World Engine")
             .Add("breakpoint.refinery.15.name", "Arc Foundry")
             .Add("breakpoint.refinery.20.name", "Ring Smelter")
             .Add("breakpoint.refinery.25.name", "Star Forge")
             .Add("breakpoint.harvester.15.name", "Cyclone Rake")
             .Add("breakpoint.harvester.20.name", "Jet Stream Array")
             .Add("breakpoint.harvester.25.name", "Sky Lance")
             .Add("breakpoint.hauler.12.name", "Titan Hull");

            // What a ladder breakpoint does (Strings.BreakpointEffect from level 15).
            t.Add("breakpoint.effect_ladder.generator", "x1.5 power")
             .Add("breakpoint.effect_ladder.extractor", "+50% ore, x2 ore cargo, x2 power draw")
             .Add("breakpoint.effect_ladder.refinery", "+50% alloy, x2 alloy cargo, x2 power draw")
             .Add("breakpoint.effect_ladder.harvester", "+50% gas income, x2 power draw");

            // Job report lines of a ladder breakpoint (Strings.BreakpointReached from level 15): {0} the
            // breakpoint's name, {1} the world. A reward moment, so warmer wording.
            t.Add("job.ladder.generator", "{0}! x1.5 power on {1}")
             .Add("job.ladder.extractor", "{0}! More ore on {1}, and its haulers carry x2")
             .Add("job.ladder.refinery", "{0}! More alloy on {1}, and its haulers carry x2")
             .Add("job.ladder.harvester", "{0}! More gas income on {1}");

            // The ladder bar on a facility or hauler card: "Lv 17/25", "next at Lv 20: Mantle Drill",
            // the segment's gain ({0} percent, {1} Strings.BreakpointEffect), the tiers reached with
            // Status markers on, and the power warning ({0} the colony's power in percent after the buy).
            // Toasts for a breakpoint name already celebrated: one ({0} name, {1} world) or several.
            t.Add("hud.ladder.level_of", "Lv {0}/{1}")
             .Add("hud.ladder.next", "next at Lv {0}: {1}")
             .Add("hud.ladder.tiers", "{0}/{1} tiers")
             .Add("hud.ladder.segment", "Next tier: +{0}% output, {1}")
             .Add("hud.ladder.power_short", "Power would fall to {0}% here: upgrade a Generator first")
             .Add("hud.ladder.toast", "{0} on {1}")
             .Add("hud.ladder.toast_many", "{0} breakpoints reached");

            // The ladder banner: {0} the breakpoint's name (or hud.banner.ladder_more), {1} the world
            // (Strings.ShortName), {2} the measured income gain in percent or the short effect.
            t.Add("hud.banner.ladder_eyebrow", "Breakpoint")
             .Add("hud.banner.ladder_gain", "{0} on {1}: +{2}% income")
             .Add("hud.banner.ladder_effect", "{0} on {1}: {2}")
             .Add("hud.banner.ladder_more", "{0} and {1} more breakpoints")
             .Add("hud.away.breakpoints", "Breakpoints while you were away: {0}");

            // The station card: its era ({0} Strings.EraName, {1} the next era's level), the sale at a
            // level ({0} one decimal, "2.2"), the sink price step at level 10 and the next sale step.
            t.Add("hud.station.era", "{0}, next era at Lv {1}")
             .Add("hud.station.gain_sale", "Ore and alloy sell for x{0}")
             .Add("hud.station.gain_sinks", "Megaproject and terraform stages cost x3 from here")
             .Add("hud.station.next_sale", "Sales rise again at Lv {0}");

            // Next strip goals.
            t.Add("next.goal.station_sale", "Station Lv {0}: sales x{1}")
             .Add("next.goal.expansion", "Expansion {0}: +4% on every sale")
             .Add("next.goal.climb", "Climb all: {0} tiers");

            // Station eras: names, the era card and the era banner ({0} name, {1} hud.era.text.N).
            t.Add("era.1.name", "Outpost Era")
             .Add("era.2.name", "Harbour Era")
             .Add("era.3.name", "Citadel Era")
             .Add("era.4.name", "Beacon Era")
             .Add("hud.era.eyebrow", "New era")
             .Add("hud.era.text.2", "A second hauler bay, and megaprojects open.")
             .Add("hud.era.text.3", "A citadel now. Ore and alloy sell for twice as much from here on!")
             .Add("hud.era.text.4", "Your station shines like a beacon. Sales reach x4!")
             .Add("hud.era.widens", "The view widens")
             .Add("hud.era.see", "See it")
             .Add("hud.era.later", "Later")
             .Add("hud.era.banner", "{0}: {1}");

            // The Refit card for an older save. income_value: {0} before and {1} after (Format.Compact).
            // era: {0} the era's name, {1} the station level, {2} the sale ("2"). cheaper_one: {0} the
            // facility, {1} the world, {2} the level it can reach now. facility, hauler and station:
            // {0} the new ceiling, {1} the old one.
            t.Add("hud.refit.eyebrow", "Refit complete")
             .Add("hud.refit.title", "Your empire has been refitted")
             .Add("hud.refit.income", "Income per second")
             .Add("hud.refit.income_value", "{0}/s to {1}/s")
             .Add("hud.refit.income_now", "Income per second now: {0}/s")
             .Add("hud.refit.era", "{0}: your level {1} station sells ore and alloy for x{2}.")
             .Add("hud.refit.era_harbour", "Harbour Era: a second hauler bay, and megaprojects open.")
             .Add("hud.refit.no_jump", "Your income is unchanged.")
             .Add("hud.refit.cheaper", "Levels 8 to 10 now cost up to 66% less.")
             .Add("hud.refit.cheaper_one", "Levels 8 to 10 now cost up to 66% less: your {0} on {1} can reach Lv {2} now.")
             .Add("hud.refit.rules", "Every level past 10 adds 10% output. Levels 15, 20 and 25 are new breakpoints.")
             .Add("hud.refit.sinks", "Megaprojects and terraforming now cost x3 credits, matching the x2 sale price.")
             .Add("hud.refit.sale_ahead", "At station Lv 10 ore and alloy sell for x2, and megaproject and terraform stages cost x3.")
             .Add("hud.refit.ceilings", "New ceilings")
             .Add("hud.refit.facility", "Facilities: up to Lv {0} (was {1})")
             .Add("hud.refit.hauler", "Haulers: up to Lv {0} (was {1})")
             .Add("hud.refit.station", "Station: up to Lv {0} (was {1})")
             .Add("hud.refit.rewards", "Commission and milestone rewards now grow with your income.")
             .Add("hud.refit.away_note", "Your time away was counted before the new ceilings and sale prices.")
             .Add("hud.refit.continue", "Start climbing!");

            // Rewards that grow with income ({0} minutes) and the commission board ({0} more ready).
            t.Add("hud.reward.minutes", "{0} min of income")
             .Add("hud.commission.ready_more", "+{0} more ready");

            // Expansions on the Megaprojects card ({0} the Expansion's number).
            t.Add("hud.mega.expansion", "Expansion {0}: +4% on every sale")
             .Add("hud.mega.expansion_running", "Expansion {0} under way")
             .Add("hud.mega.expansion_done", "Every Expansion is built")
             .Add("hud.mega.expansion_locked", "Complete every megaproject to start Expansions")
             // The job line when one finishes ({0} its number, {1} the sale gain in percent).
             .Add("job.expansion_done", "Expansion {0} complete: every sale +{1}%");

            // Climb all: {0} tiers, {1} the price (Format.Compact).
            t.Add("hud.climb.button", "Climb all: {0} tiers, {1}")
             .Add("hud.climb.done", "{0} tiers bought!");

            // Deep-space trade (audit 7): {0} the sector (counted from 1), {1} or {0} the sale gain in percent.
            t.Add("hud.station.sector_depth", "Deep-space trade: sector {0}, sales +{1}%")
             .Add("hud.banner.sector_depth", "New sector: sales +{0}%");
        }
    }
}
