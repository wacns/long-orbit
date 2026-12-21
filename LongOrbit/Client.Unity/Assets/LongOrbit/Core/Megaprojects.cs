using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// A megaproject (v0.16.0): a civilisation wonder built at the home system in stages, one stage
    /// at a time across the whole empire. Every finished stage grants a permanent bonus through the
    /// same effect groups as research, so the same ceilings apply.
    /// </summary>
    public sealed class MegaprojectDef
    {
        /// <summary>Stored in saves: never renumber or reuse one, and keep its meaning.</summary>
        public int Id;
        /// <summary>English name (the source of the English table). Show Strings.MegaprojectName instead.</summary>
        public string Name;
        /// <summary>English description (the source of the English table). Show Strings.MegaprojectBlurb instead.</summary>
        public string Blurb;
        /// <summary>What each stage grants, stage 1 first. The length is the number of stages.</summary>
        public EffectKind[] Effects;
        /// <summary>The value of each stage's effect, in the effect's own units (permille or a count).</summary>
        public int[] Values;

        public int StageCount { get { return Effects.Length; } }
    }

    /// <summary>The built-in megaprojects.</summary>
    public static class MegaprojectCatalog
    {
        public const int OrbitalRing = 1;
        public const int DysonLattice = 2;
        public const int DeepSpaceArray = 3;
        public const int TradeConcourse = 4;
        public const int StellarFoundry = 5;
        public const int HyperlaneBeacon = 6;

        /// <summary>
        /// Adds the six projects. Each stage's bonus is bounded so that a finished project matters
        /// late (it roughly matches one research project of its kind) without trivialising content:
        /// reductions stay under the 75% ceiling with all research done.
        /// </summary>
        public static void AddDefaults(GameConfig c)
        {
            var storage = EffectKind.StoragePermille;
            var bays = EffectKind.HaulerSlots;
            Add(c, OrbitalRing, "Orbital Ring", "A ring of docks and silos around the home star: more storage everywhere and room for more haulers.",
                new[] { storage, bays, storage, bays, storage }, new[] { 250, 1, 250, 1, 500 });
            var power = EffectKind.PowerPermille;
            Add(c, DysonLattice, "Dyson Lattice", "Collector panels around the home star beam power to every colony: generators everywhere produce more.",
                new[] { power, power, power, power, power }, new[] { 150, 150, 150, 150, 150 });
            var lab = EffectKind.LabPermille;
            var survey = EffectKind.SurveyTimePermille;
            Add(c, DeepSpaceArray, "Deep-Space Array", "A field of great dishes listening to the deep sky: laboratories produce more data and surveys finish sooner.",
                new[] { lab, survey, lab, survey, lab }, new[] { 150, 100, 150, 100, 150 });
            var market = EffectKind.MarketPermille;
            var haul = EffectKind.HaulPermille;
            Add(c, TradeConcourse, "Trade Concourse", "A trading hub around the command station: ore and alloy sell for more and haulers carry more.",
                new[] { market, haul, market, haul, market }, new[] { 100, 100, 100, 100, 100 });
            var refine = EffectKind.RefinePermille;
            var extract = EffectKind.ExtractPermille;
            Add(c, StellarFoundry, "Stellar Foundry", "A forge that draws on the home star itself: refineries smelt faster and extractors dig deeper.",
                new[] { refine, extract, refine, extract, refine }, new[] { 150, 100, 150, 100, 150 });
            var jumpCost = EffectKind.JumpCostPermille;
            var jumpTime = EffectKind.JumpTimePermille;
            Add(c, HyperlaneBeacon, "Hyperlane Beacon", "A beacon that lights the jump lanes: jumps and gate crossings cost less and take less time.",
                new[] { jumpCost, jumpTime, jumpCost, jumpTime, jumpCost }, new[] { 100, 100, 100, 100, 100 });
        }

        private static void Add(GameConfig c, int id, string name, string blurb, EffectKind[] effects, int[] values)
        {
            c.Megaprojects.Add(new MegaprojectDef { Id = id, Name = name, Blurb = blurb, Effects = effects, Values = values });
        }
    }

    // The megaproject rules: state lookups, the bonus they add, and the command that starts a stage.
    // Stages finish through the settlement job loop (Game.cs), like station upgrades.
    public sealed partial class Game
    {
        /// <summary>The saved progress of a megaproject, or null if none of its stages was ever started.</summary>
        public MegaprojectState FindMegaproject(int id)
        {
            var list = State.Megaprojects;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return list[i];
            return null;
        }

        /// <summary>Stages of a megaproject finished so far.</summary>
        public int MegaStagesDone(int id)
        {
            var ms = FindMegaproject(id);
            return ms != null ? ms.Stages : 0;
        }

        /// <summary>True once every stage of the project is finished.</summary>
        public bool MegaprojectComplete(int id)
        {
            var def = Config.FindMegaproject(id);
            return def != null && MegaStagesDone(id) >= def.StageCount;
        }

        /// <summary>The megaproject with a stage under way, or null. Only one is ever built at a time.</summary>
        public MegaprojectState ActiveMegaproject()
        {
            var list = State.Megaprojects;
            if (list == null) return null;
            foreach (var ms in list) if (ms.EndMs > 0) return ms;
            return null;
        }

        /// <summary>True once the command station is far enough along to start megaprojects.</summary>
        public bool MegaprojectsUnlocked() { return StationLevel() >= Config.MegaMinStationLevel; }

        /// <summary>Finished stages across every megaproject.</summary>
        public int MegaStagesTotal()
        {
            int n = 0;
            if (State.Megaprojects != null) foreach (var ms in State.Megaprojects) n += ms.Stages;
            return n;
        }

        /// <summary>Megaprojects with every stage finished.</summary>
        public int MegaprojectsCompleted()
        {
            int n = 0;
            foreach (var def in Config.Megaprojects) if (MegaprojectComplete(def.Id)) n++;
            return n;
        }

        /// <summary>The stage a megaproject would build next (1 for the first); past the last stage once complete.</summary>
        public int MegaNextStage(int id) { return MegaStagesDone(id) + 1; }

        /// <summary>Permille the credit and data prices of a stage are at now: 1000 plus Config.MegaCompletedPermille per complete megaproject.</summary>
        public int MegaPricePermille() { return 1000 + Config.MegaCompletedPermille * MegaprojectsCompleted(); }

        /// <summary>Credits for megaproject stage <paramref name="stage"/> (1 for the first) at today's price, whole credits.</summary>
        public long MegaStageCredits(int stage) { return MegaStageCredits(stage, MegaPricePermille()); }

        /// <summary>Research data for megaproject stage <paramref name="stage"/> at today's price, whole units.</summary>
        public long MegaStageData(int stage) { return MegaStageData(stage, MegaPricePermille()); }

        /// <summary>
        /// Credits for a stage at a price level (MegaPricePermille), for a stage that starts later
        /// (BuildQueue.cs); from station level 10 times SinkPricePermille (v0.31.0: x3, as sales
        /// double). A stage already paid or queued keeps the price it paid.
        /// </summary>
        public long MegaStageCredits(int stage, int permille) { return checked(Config.MegaStageCredits(stage) * permille / 1000 * SinkPricePermille() / 1000); }

        /// <summary>Research data for a stage at a price level (MegaPricePermille).</summary>
        public long MegaStageData(int stage, int permille) { return checked(Config.MegaStageData(stage) * permille / 1000); }

        /// <summary>Station alloy for megaproject stage <paramref name="stage"/>, whole units (does not rise with completed projects).</summary>
        public long MegaStageAlloy(int stage) { return Config.MegaStageAlloy(stage); }

        /// <summary>Construction time of megaproject stage <paramref name="stage"/> in milliseconds.</summary>
        public long MegaStageMs(int stage) { return Config.MegaStageMs(stage); }

        /// <summary>
        /// The total of one effect group from finished megaproject stages, before any ceiling.
        /// Game.Bonus adds it to the research total, so the ceilings apply to the sum.
        /// </summary>
        public int MegaBonus(EffectKind kind)
        {
            if (State.Megaprojects == null || State.Megaprojects.Count == 0) return 0;
            int sum = 0;
            foreach (var ms in State.Megaprojects)
            {
                var def = Config.FindMegaproject(ms.Id);
                if (def == null) continue;
                int stages = Math.Min(ms.Stages, def.StageCount);
                for (int s = 0; s < stages; s++) if (def.Effects[s] == kind) sum += def.Values[s];
            }
            return sum;
        }

        /// <summary>
        /// The total one finished project grants for an effect group (for the HUD summary), or for
        /// the stages finished so far when <paramref name="doneOnly"/> is set.
        /// </summary>
        public int MegaprojectEffect(int id, EffectKind kind, bool doneOnly)
        {
            var def = Config.FindMegaproject(id);
            if (def == null) return 0;
            int stages = doneOnly ? Math.Min(MegaStagesDone(id), def.StageCount) : def.StageCount;
            int sum = 0;
            for (int s = 0; s < stages; s++) if (def.Effects[s] == kind) sum += def.Values[s];
            return sum;
        }

        /// <summary>
        /// Starts the next stage of a megaproject: paid at once in credits, station alloy and
        /// research data, finished after a few hours through the settlement job loop. Only one stage
        /// across all projects is under way at a time, and only once the command station has
        /// reached Config.MegaMinStationLevel. Further stages can be queued behind it (BuildQueue.cs).
        /// </summary>
        public Err StartMegaproject(int id, long nowMs)
        {
            Begin(nowMs);
            var def = Config.FindMegaproject(id);
            if (def == null) return Err.UnknownTarget;
            if (!MegaprojectsUnlocked()) return Err.PrerequisiteMissing;
            if (MegaStagesDone(id) >= def.StageCount) return Err.MaxLevel;
            if (ActiveMegaproject() != null) return Err.Busy;

            int stage = MegaNextStage(id);
            long credits = MegaStageCredits(stage);
            long alloy = MegaStageAlloy(stage);
            long data = MegaStageData(stage);
            var funds = CheckFunds(credits, alloy, data);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, data);
            NoteInvested(credits);
            BeginMegaStage(id, nowMs);
            return Done();
        }

        /// <summary>Puts the next stage of a project under way from <paramref name="atMs"/> (already paid for).</summary>
        private void BeginMegaStage(int id, long atMs)
        {
            var ms = FindMegaproject(id);
            if (ms == null)
            {
                ms = new MegaprojectState { Id = id };
                // Sorted by id, so the order projects were started in never shows in the state.
                int at = 0;
                while (at < State.Megaprojects.Count && State.Megaprojects[at].Id < id) at++;
                State.Megaprojects.Insert(at, ms);
            }
            ms.EndMs = atMs + MegaStageMs(MegaNextStage(id));
        }

        /// <summary>On load: an older save has no megaproject list.</summary>
        private void LoadMegaprojects()
        {
            if (State.Megaprojects == null) State.Megaprojects = new List<MegaprojectState>();
        }

        /// <summary>The earliest megaproject stage end, or long.MaxValue (for Game.NextJobEndMs).</summary>
        private long NextMegaEndMs()
        {
            long next = long.MaxValue;
            if (State.Megaprojects == null) return next;
            foreach (var ms in State.Megaprojects) if (ms.EndMs > 0 && ms.EndMs < next) next = ms.EndMs;
            return next;
        }

        /// <summary>Finishes every megaproject stage due by <paramref name="timeMs"/>. Returns true if one did.</summary>
        private bool ApplyDueMegaprojects(long timeMs, SettleReport report)
        {
            if (State.Megaprojects == null) return false;
            bool changed = false;
            foreach (var ms in State.Megaprojects)
            {
                if (ms.EndMs <= 0 || ms.EndMs > timeMs) continue;
                ms.Stages++;
                ms.EndMs = 0;
                changed = true;
                var def = Config.FindMegaproject(ms.Id);
                int stages = def != null ? def.StageCount : ms.Stages;
                report.Add(ms.Stages >= stages
                    ? Strings.F("job.mega_complete", Strings.MegaprojectName(ms.Id))
                    : Strings.F("job.mega_stage", Strings.MegaprojectName(ms.Id), ms.Stages, stages), CompletionKind.Megaproject);
            }
            return changed;
        }
    }
}
