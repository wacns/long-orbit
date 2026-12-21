namespace LongOrbit.Core
{
    /// <summary>
    /// Text of v0.30.0 "Something to catch": Overdrive, the Trade Window, Transients and Drift
    /// Caches, their coach marks, Handbook section, settings rows and welcome-back lines, plus the
    /// haptics setting and the scene launch hint. ASCII only, no exclamation marks, no apostrophes;
    /// warm wording only on reward lines (the job.catch lines, tier names, verb.caches.opened).
    /// Every count has a "_one" variant, picked by <see cref="Plural"/>.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>The key for a count of <paramref name="n"/>: key + "_one" when n is 1, otherwise key itself.</summary>
        public static string Plural(string key, long n) { return n == 1 ? key + "_one" : key; }

        private static void AddVerbs(StringTable t)
        {
            // Overdrive and the Trade Window.
            t.Add("verb.overdrive.name", "Overdrive")
             .Add("verb.overdrive.hold", "Hold to fire")
             .Add("verb.overdrive.tap", "Fire")
             .Add("verb.overdrive.tap_all", "Fire x{0}")
             .Add("verb.overdrive.ready", "Overdrive ready")
             .Add("verb.overdrive.full", "Full")
             .Add("verb.overdrive.charges", "{0} of {1} charges")
             .Add("verb.overdrive.next", "Next charge in {0}")
             .Add("verb.overdrive.left", "{0} left")
             .Add("verb.overdrive.fired", "Overdrive: every sale x{0} for {1}")
             .Add("verb.trade.active", "Trade Window x{0}: {1}")
             .Add("verb.boost.suffix", "x{0}");

            // Transients: the catch chip.
            t.Add("verb.transient.kind.1", "Ice comet")
             .Add("verb.transient.kind.2", "Pulsar echo")
             .Add("verb.transient.kind.3", "Trade convoy")
             .Add("verb.transient.kind.4", "Derelict")
             .Add("verb.transient.kind.5", "Golden Derelict")
             .Add("verb.transient.catch", "Catch")
             .Add("verb.transient.left", "{0} left")
             .Add("verb.transient.first", "First catch: a sure comet")
             .Add("verb.transient.welcome", "First catch in a while: x{0}")
             .Add("verb.transient.from_cache", "Still in reach")
             .Add("verb.transient.flying", "A hauler is on its way")
             .Add("verb.transient.golden_in", "Golden Derelict in {0} catches")
             .Add("verb.transient.golden_in_one", "Golden Derelict on your next catch")
             .Add("verb.transient.range.credits", "+{0} to +{1} credits")
             .Add("verb.transient.range.data", "+{0} to +{1} data")
             .Add("verb.transient.range.alloy", "+{0} to +{1} alloy")
             .Add("verb.transient.range.trade", "Sales x{0} for {1} to {2}")
             .Add("verb.transient.fixed.credits", "+{0} credits")
             .Add("verb.tier.2", "Rich find")
             .Add("verb.tier.3", "Motherlode");

            // Catch payouts (reward lines).
            t.Add("job.catch.1", "Comet hauled in: +{0} credits")
             .Add("job.catch.2", "Pulsar echo recorded: +{0} data")
             .Add("job.catch.3", "Trade convoy met: sales x{0} for {1}")
             .Add("job.catch.4", "Derelict salvaged: +{0} alloy")
             .Add("job.catch.5", "Golden Derelict salvaged: +{0} credits");

            // Drift Caches.
            t.Add("verb.caches.badge", "{0}")
             .Add("verb.caches.label", "Drift caches: {0}")
             .Add("verb.caches.label_one", "Drift cache: 1")
             .Add("verb.caches.open", "Open")
             .Add("verb.caches.opened", "Opened {0} drift caches: {1}")
             .Add("verb.caches.opened_one", "Opened a drift cache: {1}");

            // Coach marks.
            t.Add("verb.coach.transients", "Tap to send a hauler")
             .Add("verb.coach.overdrive", "Overdrive charges while your haulers deliver. When it is full, hold it or tap Fire: every sale x{0} for {1}.")
             .Add("verb.coach.ok", "Got it");

            // Catch milestone perks (milestones 42-44).
            t.Add("milestone.perk.42", "Transients stay {0} seconds")
             .Add("milestone.perk.43", "Catches pay x{0}")
             .Add("milestone.perk.44", "Overdrive lasts {0} seconds");

            // Settings.
            t.Add("hud.settings.music", "Music: {0}%")
             .Add("hud.settings.autofire", "Overdrive auto-fire: {0}")
             .Add("hud.settings.autofire_note", "Fires as soon as a charge is ready, and spends banked charges together when you come back. Always on in Calm mode.")
             .Add("hud.settings.haptics", "Haptics: {0}")
             .Add("hud.settings.haptics_note", "Short vibrations when a hauler docks, on a catch, on a breakpoint and when a hold completes. Off in Calm mode.")
             // While Transients are switched off (v0.30.0 shipped them off; on since v0.30.1, off in a
             // scripted run): nothing can be caught.
             .Add("hud.settings.haptics_note_plain", "Short vibrations when a hauler docks, on a breakpoint and when a hold completes. Off in Calm mode.");

            // The Handbook section.
            t.Add("hud.help.verbs_title", "Transients and Overdrive")
             .Add("hud.help.verbs", "A Transient stays {0} seconds and a new one comes every 3 to 5 minutes. One you miss leaves a drift cache with part of its reward; up to 3 wait for you. After half an hour without a catch you can still catch the oldest one in full. Overdrive charges while your haulers deliver, up to 3 charges, and never runs down.")
             .Add("hud.help.odds_title", "The odds")
             .Add("hud.help.odds", "{0}: {1}")
             .Add("hud.help.first_comet", "Your first catch is always a comet.")
             .Add("hud.help.tiers", "Size: ordinary {0}, Rich find (x{1}) {2}, Motherlode (x{3}) {4}")
             .Add("hud.help.golden", "Your 8th catch is a Golden Derelict, and then every 40th. Caught drift caches count toward it, but the golden itself is always a live Transient.")
             .Add("hud.help.golden_in", "Next Golden Derelict: in {0} catches.")
             .Add("hud.help.golden_in_one", "Next Golden Derelict: your next catch.");

            // The welcome-back card.
            t.Add("away.caches", "{0} drift caches waiting")
             .Add("away.caches_one", "1 drift cache waiting")
             .Add("away.overdrive", "{0} Overdrive charges banked")
             .Add("away.overdrive_one", "1 Overdrive charge banked");

            // The first launch from the scene (hold the hauler itself), its short-tap hint naming the tap
            // alternative, and the guide's way back to the system view where the ring shows.
            t.Add("guide.launch.scene", "Press and hold your hauler to launch it, or open the Fleet tab")
             .Add("guide.launch.back", "Back to the system view to launch your hauler")
             .Add("hud.launch.keep_holding_scene", "Keep holding, or tap Launch now in Fleet");
        }
    }
}
