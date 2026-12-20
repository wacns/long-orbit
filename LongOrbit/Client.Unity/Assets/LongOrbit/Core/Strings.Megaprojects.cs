using System.Collections.Generic;
using System.Globalization;

namespace LongOrbit.Core
{
    /// <summary>
    /// Megaproject and auto-sell reserve text (v0.16.0). Megaproject names and descriptions come
    /// from the English fields of the definitions in MegaprojectCatalog.
    /// </summary>
    public static partial class Strings
    {
        /// <summary>"megaproject.4"; the name is "megaproject.4.name", the description "megaproject.4.blurb".</summary>
        public static string MegaprojectKey(int id) { return "megaproject." + id.ToString(CultureInfo.InvariantCulture); }

        public static string MegaprojectName(int id) { return T(MegaprojectKey(id) + ".name"); }

        public static string MegaprojectBlurb(int id) { return T(MegaprojectKey(id) + ".blurb"); }

        /// <summary>"mega.effect.market", ...: the template for one effect, or null for an effect megaprojects do not use.</summary>
        public static string MegaEffectKey(EffectKind kind)
        {
            switch (kind)
            {
                case EffectKind.StoragePermille: return "mega.effect.storage";
                case EffectKind.HaulerSlots: return "mega.effect.hauler_slots";
                case EffectKind.PowerPermille: return "mega.effect.power";
                case EffectKind.LabPermille: return "mega.effect.lab";
                case EffectKind.SurveyTimePermille: return "mega.effect.survey_time";
                case EffectKind.MarketPermille: return "mega.effect.market";
                case EffectKind.HaulPermille: return "mega.effect.haul";
                case EffectKind.RefinePermille: return "mega.effect.refine";
                case EffectKind.ExtractPermille: return "mega.effect.extract";
                case EffectKind.JumpCostPermille: return "mega.effect.jump_cost";
                case EffectKind.JumpTimePermille: return "mega.effect.jump_time";
                default: return null;
            }
        }

        /// <summary>One bonus in words, e.g. "+15% generator output" or "+1 hauler bay".</summary>
        public static string MegaEffect(EffectKind kind, int value)
        {
            if (kind == EffectKind.HaulerSlots) return F(value == 1 ? "mega.effect.hauler_slot" : "mega.effect.hauler_slots", value);
            string key = MegaEffectKey(kind);
            return key != null ? F(key, Format.Percent(value)) : F("mega.effect.other", value);
        }

        /// <summary>
        /// The bonuses of a megaproject's stages, one entry per effect group in stage order, each
        /// summed: all stages, or with <paramref name="stages"/> only the first that many.
        /// </summary>
        public static string MegaEffects(MegaprojectDef def, int stages)
        {
            var kinds = new List<EffectKind>();
            var sums = new List<int>();
            int n = System.Math.Min(stages, def.StageCount);
            for (int s = 0; s < n; s++)
            {
                int at = kinds.IndexOf(def.Effects[s]);
                if (at < 0) { kinds.Add(def.Effects[s]); sums.Add(def.Values[s]); }
                else sums[at] += def.Values[s];
            }
            var parts = new List<string>();
            for (int i = 0; i < kinds.Count; i++) parts.Add(MegaEffect(kinds[i], sums[i]));
            return string.Join(T("hud.mega.join"), parts);
        }

        private static void AddMegaprojects(StringTable t, GameConfig c)
        {
            foreach (var d in c.Megaprojects)
            {
                t.Add(MegaprojectKey(d.Id) + ".name", d.Name);
                t.Add(MegaprojectKey(d.Id) + ".blurb", d.Blurb);
            }

            t.Add("mega.effect.storage", "+{0} storage at colonies and the station")
             .Add("mega.effect.hauler_slot", "room for {0} more hauler")
             .Add("mega.effect.hauler_slots", "room for {0} more haulers")
             .Add("mega.effect.power", "+{0} generator output")
             .Add("mega.effect.lab", "+{0} laboratory output")
             .Add("mega.effect.survey_time", "surveys {0} faster")
             .Add("mega.effect.market", "ore and alloy sell for +{0}")
             .Add("mega.effect.haul", "+{0} hauler capacity")
             .Add("mega.effect.refine", "+{0} refinery throughput")
             .Add("mega.effect.extract", "+{0} ore extraction")
             .Add("mega.effect.jump_cost", "jumps cost {0} fewer credits")
             .Add("mega.effect.jump_time", "jumps take {0} less time")
             .Add("mega.effect.other", "+{0}");

            t.Add("job.mega_stage", "{0}: stage {1} of {2} complete")
             .Add("job.mega_complete", "Megaproject complete: {0}");

            // Megaprojects card (Command tab)
            t.Add("hud.mega.title", "Megaprojects")
             .Add("hud.mega.intro", "Great works built at your home star, one stage at a time. Every finished stage is a permanent bonus for your whole empire.")
             .Add("hud.mega.locked", "Megaprojects open once the command station reaches level {0}.")
             .Add("hud.mega.summary", "{0} of {1} stages built")
             .Add("hud.mega.stages", "{0} of {1}")
             .Add("hud.mega.complete", "Complete")
             .Add("hud.mega.bonus_now", "Now: {0}.")
             .Add("hud.mega.bonus_full", "When complete: {0}.")
             .Add("hud.mega.next", "Stage {0} adds {1}.")
             .Add("hud.mega.start", "Start stage {0}  -  {1}  -  {2}")
             .Add("hud.mega.building", "Building stage {0}. Ready in {1}")
             .Add("hud.mega.busy", "A stage is under way. One stage is built at a time: queue the next ones and they start by themselves, one after another.")
             .Add("hud.mega.join", ", ");

            // The landmark's label in the system view
            t.Add("world.mega.label", "{0}  {1} of {2}");

            // Auto-sell above a reserve (Command tab)
            t.Add("hud.command.ore_keep_all", "Ore on arrival: keep all")
             .Add("hud.command.ore_sell_all", "Ore on arrival: sell all")
             .Add("hud.command.ore_reserve", "Ore on arrival: keep {0}, sell the rest")
             .Add("hud.command.alloy_keep_all", "Alloy on arrival: keep all")
             .Add("hud.command.alloy_sell_all", "Alloy on arrival: sell all")
             .Add("hud.command.alloy_reserve", "Alloy on arrival: keep {0}, sell the rest")
             .Add("hud.command.reserve_note", "Deliveries are kept at the station up to the amount shown and sold beyond it. Tap to change the amount.");
        }

        /// <summary>The auto-sell button text for ore or alloy at a reserve (whole units; -1 keeps everything).</summary>
        public static string SellReserveLabel(Res resource, long reserve)
        {
            string prefix = resource == Res.Ore ? "hud.command.ore_" : "hud.command.alloy_";
            if (reserve < 0) return T(prefix + "keep_all");
            if (reserve == 0) return T(prefix + "sell_all");
            return F(prefix + "reserve", Format.Compact(reserve, 1));
        }
    }
}
