using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// Anomaly and research vessel text (v0.19.0). Kind names, descriptions and result names come
    /// from the English fields of the definitions in AnomalyCatalog.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>"anomaly.derelicthulk"; the name is "anomaly.derelicthulk.name", result n "anomaly.derelicthulk.result.n".</summary>
        public static string AnomalyKindKey(AnomalyKind kind) { return "anomaly." + kind.ToString().ToLowerInvariant(); }

        public static string AnomalyKindName(AnomalyKind kind) { return T(AnomalyKindKey(kind) + ".name"); }

        public static string AnomalyKindBlurb(AnomalyKind kind) { return T(AnomalyKindKey(kind) + ".blurb"); }

        /// <summary>The name of result <paramref name="choice"/> (from 1) of a kind, e.g. "Salvage the hull".</summary>
        public static string AnomalyResultName(AnomalyKind kind, int choice)
        {
            return T(AnomalyKindKey(kind) + ".result." + choice.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>"anomaly.status.ready", ...</summary>
        public static string AnomalyStatusName(AnomalyStatus status)
        {
            return T("anomaly.status." + status.ToString().ToLowerInvariant());
        }

        /// <summary>
        /// What a result does, with its numbers: "+12K credits", "+20% ore extraction on Kepra, for
        /// good", "your next jump in or out of Sector 2 costs 50% fewer credits".
        /// </summary>
        public static string AnomalyEffect(AnomalyOutcome outcome, long amount, string world, int sectorNumber)
        {
            switch (outcome)
            {
                case AnomalyOutcome.Credits: return F("anomaly.effect.credits", Format.Compact(amount, 1));
                case AnomalyOutcome.Alloy: return F("anomaly.effect.alloy", Format.Compact(amount, 1));
                case AnomalyOutcome.Data: return F("anomaly.effect.data", Format.Compact(amount, 1));
                case AnomalyOutcome.OreBonus: return F("anomaly.effect.ore", Format.Percent((int)amount), world);
                case AnomalyOutcome.PowerBonus: return F("anomaly.effect.power", Format.Percent((int)amount), world);
                case AnomalyOutcome.LabBonus: return F("anomaly.effect.lab", Format.Percent((int)amount), world);
                case AnomalyOutcome.Coordinates: return F("anomaly.effect.coordinates", sectorNumber, Format.Percent((int)amount));
                default: return T("anomaly.effect.none");
            }
        }

        private static void AddAnomalies(StringTable t, GameConfig c)
        {
            foreach (var d in c.Anomalies)
            {
                string key = AnomalyKindKey(d.Kind);
                t.Add(key + ".name", d.Name);
                t.Add(key + ".blurb", d.Blurb);
                for (int i = 0; i < d.OutcomeNames.Length; i++) t.Add(key + ".result." + (i + 1).ToString(CultureInfo.InvariantCulture), d.OutcomeNames[i]);
            }

            t.Add("anomaly.title", "{0} near {1}")
             .Add("anomaly.status.found", "Not analysed")
             .Add("anomaly.status.analysing", "Analysing")
             .Add("anomaly.status.ready", "Results ready")
             .Add("anomaly.status.resolved", "Analysed");

            t.Add("anomaly.effect.credits", "+{0} credits")
             .Add("anomaly.effect.alloy", "+{0} alloy at the station (what it cannot store is sold)")
             .Add("anomaly.effect.data", "+{0} research data")
             .Add("anomaly.effect.ore", "+{0} ore extraction on {1}, for good")
             .Add("anomaly.effect.power", "+{0} generator output on {1}, for good")
             .Add("anomaly.effect.lab", "+{0} laboratory output on {1}, for good")
             .Add("anomaly.effect.coordinates", "Your next jump in or out of Sector {0} costs {1} fewer credits")
             .Add("anomaly.effect.none", "Nothing");

            t.Add("job.anomaly_ready", "Analysis complete: {0}. Choose its result.");

            // Anomaly drawer (Map tab)
            t.Add("hud.anomaly.where", "Near {0} in the {1} system, Sector {2}.")
             .Add("hud.anomaly.cost", "Analysis cost")
             .Add("hud.anomaly.time", "Analysis time")
             .Add("hud.anomaly.results", "RESULTS ON OFFER  -  YOU CHOOSE ONE")
             .Add("hud.anomaly.result_line", "{0}: {1}")
             .Add("hud.anomaly.analyse", "Analyse  -  {0}  -  {1}")
             .Add("hud.anomaly.needs_research", "Analysing anomalies takes a research vessel. Research {0} first.")
             .Add("hud.anomaly.needs_vessel", "Buy a research vessel on the Fleet tab to analyse it.")
             .Add("hud.anomaly.vessels_busy", "All your research vessels are busy.")
             .Add("hud.anomaly.analysing", "Research vessel analysing. Results in {0}")
             .Add("hud.anomaly.choose", "Analysis complete. Choose one result; the others are lost.")
             .Add("hud.anomaly.chosen", "Result: {0}")
             .Add("hud.anomaly.coords_ready", "The coordinates are saved for your next jump in or out of Sector {0}.")
             .Add("hud.anomaly.coords_used", "The saved coordinates have been used.")
             .Add("hud.anomaly.no_colony", "{0} has no colony yet. The bonus starts once you settle it.")
             .Add("hud.anomaly.no_jump_left", "Every star in Sector {0} and its gate is already open, so there is no jump left to use these on.")
             .Add("hud.anomaly.open_fleet", "Open Fleet");

            // Fleet tab: research vessels and the discoveries log
            t.Add("hud.fleet.vessel", "Research vessel {0}")
             .Add("hud.fleet.vessel_idle", "Idle. Tap a found anomaly in a star system to analyse it.")
             .Add("hud.fleet.vessel_busy", "Analysing {0}. Results in {1}")
             .Add("hud.fleet.buy_vessel", "Buy a research vessel  -  {0}")
             .Add("hud.fleet.vessel_locked", "Research vessels analyse the anomalies your scouts find. They need the {0} research.")
             .Add("hud.discoveries.title", "Discoveries")
             .Add("hud.discoveries.summary", "{0} anomalies found, {1} analysed")
             .Add("hud.discoveries.none", "Scouts find anomalies when they survey worlds in other star systems.")
             .Add("hud.discoveries.entry", "{0}  -  {1}")
             .Add("hud.discoveries.open", "Open")
             .Add("hud.discoveries.more", "and {0} more");

            // The marker's label in the system view
            t.Add("world.anomaly.found", "Not analysed")
             .Add("world.anomaly.analysing", "Analysing {0}")
             .Add("world.anomaly.ready", "Results ready")
             .Add("world.anomaly.done", "Analysed");
        }
    }
}
