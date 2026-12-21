using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// What one terraforming stage changes on a world (v0.21.0). Never stored: a world's stage list
    /// follows from its type (TerraformCatalog), and saves keep only how many stages are done.
    /// </summary>
    public enum TerraformAttribute { None = 0, Atmosphere = 1, Water = 2, Temperature = 3, Biosphere = 4 }

    /// <summary>
    /// Which stages each kind of world goes through, in order. Every surface world has four; gas
    /// giants (orbital platforms) have none. A released list must never change: a save records only
    /// the number of stages done, so a changed list would silently change a world in progress.
    /// </summary>
    public static class TerraformCatalog
    {
        public const int StageCount = 4;

        private const TerraformAttribute Air = TerraformAttribute.Atmosphere;
        private const TerraformAttribute Water = TerraformAttribute.Water;
        private const TerraformAttribute Heat = TerraformAttribute.Temperature;
        private const TerraformAttribute Life = TerraformAttribute.Biosphere;

        // A rocky world gains an atmosphere, a desert water, a frozen world warms, a volcanic world
        // cools; an ocean world already has air and seas, so it mostly gains life.
        private static readonly TerraformAttribute[] RockyStages = { Air, Air, Water, Life };
        private static readonly TerraformAttribute[] DesertStages = { Water, Water, Air, Life };
        private static readonly TerraformAttribute[] FrozenStages = { Heat, Heat, Water, Life };
        private static readonly TerraformAttribute[] VolcanicStages = { Heat, Heat, Air, Life };
        private static readonly TerraformAttribute[] OceanStages = { Heat, Life, Life, Life };
        private static readonly TerraformAttribute[] NoStages = new TerraformAttribute[0];

        /// <summary>The attributes in the order a world's panel lists them.</summary>
        public static readonly TerraformAttribute[] Attributes = { Air, Water, Heat, Life };

        /// <summary>True for the kinds of world that can be terraformed: every world with a surface.</summary>
        public static bool Terraformable(BodyType type) { return Stages(type).Length > 0; }

        /// <summary>A world type's stages in order; empty for gas giants and unknown worlds.</summary>
        public static TerraformAttribute[] Stages(BodyType type)
        {
            switch (type)
            {
                case BodyType.Rocky: return RockyStages;
                case BodyType.Desert: return DesertStages;
                case BodyType.Frozen: return FrozenStages;
                case BodyType.Volcanic: return VolcanicStages;
                case BodyType.Ocean: return OceanStages;
                default: return NoStages;
            }
        }

        /// <summary>What stage <paramref name="stage"/> (1 for the first) changes on this kind of world; None past the last.</summary>
        public static TerraformAttribute StageAttribute(BodyType type, int stage)
        {
            var list = Stages(type);
            return stage >= 1 && stage <= list.Length ? list[stage - 1] : TerraformAttribute.None;
        }

        /// <summary>How many of a world type's stages change one attribute.</summary>
        public static int StepsOf(BodyType type, TerraformAttribute attribute)
        {
            int n = 0;
            foreach (var a in Stages(type)) if (a == attribute) n++;
            return n;
        }

        /// <summary>How many of the first <paramref name="done"/> stages changed one attribute.</summary>
        public static int StepsDone(BodyType type, TerraformAttribute attribute, int done)
        {
            var list = Stages(type);
            int n = 0;
            for (int i = 0; i < list.Length && i < done; i++) if (list[i] == attribute) n++;
            return n;
        }
    }

    // The terraforming rules: one project per world, one stage under way across the empire at a
    // time, each finished stage a bounded environment bonus for that world's production, and the
    // last stage one more building site. Stages finish through the settlement job loop (Game.cs),
    // like megaproject stages.
    public sealed partial class Game
    {
        // ------------------------------------------------------------------ lookups

        /// <summary>The saved terraforming of a world, or null if none of its stages was ever started.</summary>
        public TerraformState FindTerraform(int bodyId)
        {
            var list = State.Terraforms;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++) if (list[i].BodyId == bodyId) return list[i];
            return null;
        }

        /// <summary>Terraforming stages finished on a world.</summary>
        public int TerraformStagesDone(int bodyId)
        {
            var ts = FindTerraform(bodyId);
            return ts != null ? Math.Min(ts.Stages, TerraformCatalog.StageCount) : 0;
        }

        /// <summary>True once every terraforming stage of a world is finished.</summary>
        public bool TerraformComplete(int bodyId) { return TerraformStagesDone(bodyId) >= TerraformCatalog.StageCount; }

        /// <summary>The world with a terraforming stage under way, or null. Only one is ever worked on at a time.</summary>
        public TerraformState ActiveTerraform()
        {
            var list = State.Terraforms;
            if (list == null) return null;
            foreach (var ts in list) if (ts.EndMs > 0) return ts;
            return null;
        }

        /// <summary>True once a research with the Terraforming effect is complete.</summary>
        public bool HasTerraforming()
        {
            foreach (var def in Config.Research)
                if (def.Effect == EffectKind.Terraforming && IsResearched(def.Id)) return true;
            return false;
        }

        /// <summary>True for a surveyed world with a surface (gas giants and their platforms cannot be terraformed).</summary>
        public static bool CanBeTerraformed(BodyState body)
        {
            return body != null && body.Surveyed && !IsOrbital(body) && TerraformCatalog.Terraformable(body.Type);
        }

        /// <summary>Worlds whose terraforming is complete.</summary>
        public int WorldsTerraformed()
        {
            int n = 0;
            if (State.Terraforms != null) foreach (var ts in State.Terraforms) if (ts.Stages >= TerraformCatalog.StageCount) n++;
            return n;
        }

        /// <summary>Terraforming stages finished on every world.</summary>
        public int TerraformStagesTotal()
        {
            int n = 0;
            if (State.Terraforms != null) foreach (var ts in State.Terraforms) n += Math.Min(ts.Stages, TerraformCatalog.StageCount);
            return n;
        }

        /// <summary>The stage a world would start next (1 for the first); past the last once complete.</summary>
        public int TerraformNextStage(int bodyId) { return TerraformStagesDone(bodyId) + 1; }

        // ------------------------------------------------------------------ prices and effects

        /// <summary>Permille the credit and data prices of a stage are at now: 1000 plus Config.TerraformCompletedPermille per world complete.</summary>
        public int TerraformPricePermille() { return 1000 + Config.TerraformCompletedPermille * WorldsTerraformed(); }

        /// <summary>Credits for terraforming stage <paramref name="stage"/> (1 for the first) at today's price, whole credits.</summary>
        public long TerraformStageCredits(int stage) { return TerraformStageCredits(stage, TerraformPricePermille()); }

        /// <summary>Credits for a stage at a price level (TerraformPricePermille), for a stage that starts later (BuildQueue.cs).</summary>
        public long TerraformStageCredits(int stage, int permille)
        {
            // v0.31.0: from station level 10 times SinkPricePermille (x3, as sales double).
            return checked(GameConfig.GrowCeil(Config.TerraformBaseCredits, Config.TerraformCreditGrowthPermille, Math.Max(0, stage - 1)) * permille / 1000 * SinkPricePermille() / 1000);
        }

        /// <summary>Station alloy for terraforming stage <paramref name="stage"/>, whole units (does not rise with worlds complete).</summary>
        public long TerraformStageAlloy(int stage)
        {
            return GameConfig.GrowCeil(Config.TerraformBaseAlloy, Config.TerraformAlloyGrowthPermille, Math.Max(0, stage - 1));
        }

        /// <summary>Research data for terraforming stage <paramref name="stage"/> at today's price, whole units.</summary>
        public long TerraformStageData(int stage) { return TerraformStageData(stage, TerraformPricePermille()); }

        /// <summary>Research data for a stage at a price level (TerraformPricePermille).</summary>
        public long TerraformStageData(int stage, int permille)
        {
            return checked(GameConfig.GrowCeil(Config.TerraformBaseData, Config.TerraformDataGrowthPermille, Math.Max(0, stage - 1)) * permille / 1000);
        }

        /// <summary>How long terraforming stage <paramref name="stage"/> takes, in milliseconds (hours).</summary>
        public long TerraformStageMs(int stage)
        {
            return GameConfig.GrowCeil(Config.TerraformBaseSeconds, Config.TerraformTimeGrowthPermille, Math.Max(0, stage - 1)) * 1000;
        }

        /// <summary>
        /// The environment bonus of a world in permille: Config.TerraformStageBonusPermille for
        /// every finished stage. It adds to the extraction, refining and laboratory groups of that
        /// world only (Game.RebuildPlan), and the bonus ceiling applies to the sum.
        /// </summary>
        public int TerraformBonusPermille(int bodyId)
        {
            return TerraformStagesDone(bodyId) * Math.Max(0, Config.TerraformStageBonusPermille);
        }

        /// <summary>True when a colony's world is fully terraformed, which opens one more building site there.</summary>
        public bool TerraformSiteOpen(Colony c)
        {
            return c != null && TerraformComplete(c.BodyId) && CanBeTerraformed(FindBody(c.BodyId));
        }

        /// <summary>
        /// The colony tier at which every building site of the world is open (a settlement on a
        /// world of four sites, a colony on one of five): terraforming needs at least that.
        /// </summary>
        public int TerraformTierNeeded(BodyState body)
        {
            int sites = SiteCount(body);
            for (int tier = 1; tier < Config.MaxTier; tier++)
                if (tier < Config.TierSlots.Length && Config.TierSlots[tier] >= sites) return tier;
            return Config.MaxTier;
        }

        /// <summary>Building sites a colony's world has: the world's own, plus the terraformed one.</summary>
        public int ColonySites(Colony c)
        {
            if (c == null) return 0;
            int sites = SiteCount(FindBody(c.BodyId));
            return TerraformSiteOpen(c) ? sites + 1 : sites;
        }

        // ------------------------------------------------------------------ the command

        /// <summary>True when the colony's next terraforming stage could start now, ignoring its price. Changes nothing.</summary>
        public bool CanTerraform(int colonyId, out Err reason)
        {
            reason = CheckTerraform(colonyId);
            return reason == Err.Ok;
        }

        private Err CheckTerraform(int colonyId)
        {
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            var body = FindBody(c.BodyId);
            if (!CanBeTerraformed(body)) return Err.NotAllowed;
            if (!HasTerraforming()) return Err.PrerequisiteMissing;
            if (TerraformComplete(c.BodyId)) return Err.MaxLevel;
            // Only a colony grown far enough to use every site of its world: the new site comes after them.
            if (c.Tier < TerraformTierNeeded(body)) return Err.PrerequisiteMissing;
            if (ActiveTerraform() != null) return Err.Busy;
            return Err.Ok;
        }

        /// <summary>
        /// Starts the next terraforming stage of a colony's world: paid at once in credits, station
        /// alloy and research data, finished after some hours through the settlement job loop. Needs
        /// the Planetary Engineering research and a colony on a world with a surface, grown far enough
        /// to use every site of its world (TerraformTierNeeded);
        /// only one stage is under way across the empire at a time.
        /// </summary>
        public Err StartTerraform(int colonyId, long nowMs)
        {
            Begin(nowMs);
            var check = CheckTerraform(colonyId);
            if (check != Err.Ok) return check;
            var c = FindColony(colonyId);
            int stage = TerraformNextStage(c.BodyId);
            long credits = TerraformStageCredits(stage);
            long alloy = TerraformStageAlloy(stage);
            long data = TerraformStageData(stage);
            var funds = CheckFunds(credits, alloy, data);
            if (funds != Err.Ok) return funds;

            Spend(credits, alloy, data);
            NoteInvested(credits);
            BeginTerraformStage(c.BodyId, nowMs);
            return Done();
        }

        /// <summary>Puts the next stage of a world under way from <paramref name="atMs"/> (already paid for).</summary>
        private void BeginTerraformStage(int bodyId, long atMs)
        {
            var ts = FindTerraform(bodyId);
            if (ts == null)
            {
                ts = new TerraformState { BodyId = bodyId };
                // Sorted by world, so the order worlds were started in never shows in the state.
                int at = 0;
                while (at < State.Terraforms.Count && State.Terraforms[at].BodyId < ts.BodyId) at++;
                State.Terraforms.Insert(at, ts);
            }
            ts.StartMs = atMs;
            ts.EndMs = atMs + TerraformStageMs(TerraformNextStage(bodyId));
        }

        // ------------------------------------------------------------------ hooks (called from Game.cs)

        /// <summary>
        /// On load: an older save has no terraforming list (every world untouched). The list is kept
        /// sorted, and the lifetime counters never read less than the worlds show.
        /// </summary>
        private void LoadTerraforming()
        {
            if (State.Terraforms == null) State.Terraforms = new List<TerraformState>();
            bool sorted = true;
            for (int i = 1; i < State.Terraforms.Count; i++) if (State.Terraforms[i].BodyId <= State.Terraforms[i - 1].BodyId) sorted = false;
            if (!sorted) State.Terraforms.Sort((x, y) => x.BodyId.CompareTo(y.BodyId));
            State.Stats.TerraformStages = Math.Max(State.Stats.TerraformStages, TerraformStagesTotal());
            State.Stats.WorldsTerraformed = Math.Max(State.Stats.WorldsTerraformed, WorldsTerraformed());
        }

        /// <summary>The earliest terraforming stage end, or long.MaxValue (for Game.NextJobEndMs).</summary>
        private long NextTerraformEndMs()
        {
            long next = long.MaxValue;
            if (State.Terraforms == null) return next;
            foreach (var ts in State.Terraforms) if (ts.EndMs > 0 && ts.EndMs < next) next = ts.EndMs;
            return next;
        }

        /// <summary>Finishes every terraforming stage due by <paramref name="timeMs"/>. Returns true if one did (rates and sites change).</summary>
        private bool ApplyDueTerraforms(long timeMs, SettleReport report)
        {
            if (State.Terraforms == null) return false;
            bool changed = false;
            foreach (var ts in State.Terraforms)
            {
                if (ts.EndMs <= 0 || ts.EndMs > timeMs) continue;
                ts.Stages++;
                ts.StartMs = 0;
                ts.EndMs = 0;
                changed = true;
                State.Stats.TerraformStages++;
                if (ts.Stages >= TerraformCatalog.StageCount)
                {
                    State.Stats.WorldsTerraformed++;
                    report.Add(Strings.F("job.terraform_complete", BodyName(ts.BodyId)), CompletionKind.Tier);
                }
                else report.Add(Strings.F("job.terraform_stage", BodyName(ts.BodyId), ts.Stages, TerraformCatalog.StageCount), CompletionKind.Tier);
            }
            return changed;
        }
    }
}
