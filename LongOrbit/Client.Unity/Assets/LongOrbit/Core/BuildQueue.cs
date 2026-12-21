using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>The two lines of the build queue. Stored in saves: never renumber.</summary>
    public enum BuildKind { None = 0, Megaproject = 1, Terraform = 2 }

    /// <summary>
    /// One stage of the build queue as the rules see it now: which stage it builds, what it costs
    /// (for a queued item, what was paid) and when it starts and finishes. Never stored; see
    /// Game.PlanBuildQueue.
    /// </summary>
    public sealed class PlannedBuild
    {
        /// <summary>The queued item, or null for the stage the player could queue next.</summary>
        public QueuedBuild Item;
        public BuildKind Kind;
        /// <summary>The megaproject id, or the colony whose world is terraformed.</summary>
        public int Target;
        /// <summary>The world being terraformed; 0 for a megaproject.</summary>
        public int BodyId;
        /// <summary>The stage it builds (1 for the first); 0 when it can no longer be built.</summary>
        public int Stage;
        /// <summary>Whole credits, alloy and research data.</summary>
        public long Credits, Alloy, Data;
        /// <summary>When it starts (the stage ahead of it finishes) and finishes, epoch milliseconds.</summary>
        public long StartMs, EndMs;
        /// <summary>Its place in the whole queue, from 1 (both lines together, in the player's order); 0 when not queued.</summary>
        public int Position;
    }

    /// <summary>What the last cancelled queue item gave back, in internal units (for the HUD's message).</summary>
    public sealed class QueueRefund
    {
        public long Credits, Data;
        /// <summary>Alloy returned to the station.</summary>
        public long AlloyKept;
        /// <summary>Alloy the station had no room for, sold at the market price, and the credits that sale made.</summary>
        public long AlloySold, SaleCredits;
    }

    // The build queue (v0.24.0): the next stages of megaprojects and of terraforming can be queued
    // behind the stage under way of their kind, up to Config.BuildQueueLimit for each kind. A queued
    // stage is paid in full when it is queued, at the price it will have when it starts: the stages
    // ahead of it in its line are counted, so a megaproject's fourth stage costs what a fourth stage
    // costs, and a project (or world) that will be complete before it makes it dearer exactly as it
    // would at a Start. The moment the stage ahead finishes, the next item of that kind starts by
    // itself, through the settlement job loop, from that stage's end: settling in one piece or many
    // gives the same state. Credits count as invested for Colony Development weeks when a stage
    // starts (queued or not), never when it is queued, so a queue and cancel cannot earn a tier.
    // A queued item can be cancelled for everything it cost; the items behind it in its line move up
    // and are repriced, and any difference is refunded too.
    public sealed partial class Game
    {
        /// <summary>What the last successful CancelQueuedBuild gave back, or null.</summary>
        public QueueRefund LastQueueRefund { get; private set; }

        // ------------------------------------------------------------------ lookups

        /// <summary>Most stages waiting behind each line; 0 when the queue is off.</summary>
        public int BuildQueueLimit() { return Math.Max(0, Config.BuildQueueLimit); }

        /// <summary>Stages of one kind waiting in the queue.</summary>
        public int QueuedCount(BuildKind kind)
        {
            int n = 0;
            if (State.BuildQueue != null) foreach (var q in State.BuildQueue) if (q.Kind == kind) n++;
            return n;
        }

        /// <summary>True when no more stages of this kind can be queued.</summary>
        public bool QueueFull(BuildKind kind) { return QueuedCount(kind) >= BuildQueueLimit(); }

        /// <summary>True while a stage of this kind is under way (a Start becomes a Queue).</summary>
        public bool BuildLineBusy(BuildKind kind)
        {
            return kind == BuildKind.Megaproject ? ActiveMegaproject() != null : ActiveTerraform() != null;
        }

        /// <summary>The queued item with this id, or null (it started, or was cancelled).</summary>
        public QueuedBuild FindQueuedBuild(int id)
        {
            if (State.BuildQueue == null) return null;
            foreach (var q in State.BuildQueue) if (q.Id == id) return q;
            return null;
        }

        /// <summary>Stages of a megaproject queued (not yet started).</summary>
        public int MegaStagesQueued(int id)
        {
            int n = 0;
            if (State.BuildQueue != null) foreach (var q in State.BuildQueue) if (q.Kind == BuildKind.Megaproject && q.Target == id) n++;
            return n;
        }

        /// <summary>Terraforming stages of a world queued (not yet started).</summary>
        public int TerraformStagesQueued(int bodyId)
        {
            int n = 0;
            if (State.BuildQueue == null) return 0;
            foreach (var q in State.BuildQueue)
            {
                if (q.Kind != BuildKind.Terraform) continue;
                var c = FindColony(q.Target);
                if (c != null && c.BodyId == bodyId) n++;
            }
            return n;
        }

        /// <summary>
        /// Every queued stage in the player's order, each with the stage it builds, what was paid for
        /// it and when it starts and finishes (each line runs from the end of its stage under way).
        /// Changes nothing.
        /// </summary>
        public List<PlannedBuild> PlanBuildQueue()
        {
            var mega = PlanLine(BuildKind.Megaproject, 0);
            var terraform = PlanLine(BuildKind.Terraform, 0);
            var all = new List<PlannedBuild>();
            int m = 0, t = 0;
            for (int i = 0; i < State.BuildQueue.Count; i++)
            {
                var q = State.BuildQueue[i];
                PlannedBuild p = q.Kind == BuildKind.Megaproject ? (m < mega.Count ? mega[m++] : null)
                               : q.Kind == BuildKind.Terraform ? (t < terraform.Count ? terraform[t++] : null) : null;
                if (p == null) p = new PlannedBuild { Item = q, Kind = q.Kind, Target = q.Target };
                p.Position = i + 1;
                all.Add(p);
            }
            return all;
        }

        /// <summary>
        /// The megaproject stage that queueing would add now, priced and timed after everything ahead
        /// of it; null when every stage of the project is built, under way or queued. Changes nothing.
        /// </summary>
        public PlannedBuild NextMegaToQueue(int id)
        {
            var line = PlanLine(BuildKind.Megaproject, id);
            var p = line.Count > 0 ? line[line.Count - 1] : null;
            return p != null && p.Item == null && p.Stage > 0 ? p : null;
        }

        /// <summary>The terraforming stage of a colony's world that queueing would add now; null when there is none left. Changes nothing.</summary>
        public PlannedBuild NextTerraformToQueue(int colonyId)
        {
            var line = PlanLine(BuildKind.Terraform, colonyId);
            var p = line.Count > 0 ? line[line.Count - 1] : null;
            return p != null && p.Item == null && p.Stage > 0 ? p : null;
        }

        /// <summary>
        /// One line of the queue, item by item: the stage each builds and its price at the moment it
        /// starts (stages and completions ahead of it counted), and its times. With
        /// <paramref name="extraTarget"/> one more entry is added at the end for that target, not queued.
        /// </summary>
        private List<PlannedBuild> PlanLine(BuildKind kind, int extraTarget)
        {
            var line = new List<PlannedBuild>();
            // Stages finished or under way, by project or world, and how many are complete with them.
            var planned = new Dictionary<int, int>();
            int complete = 0;
            long t;
            bool mega = kind == BuildKind.Megaproject;
            if (mega)
            {
                foreach (var ms in State.Megaprojects) planned[ms.Id] = ms.Stages + (ms.EndMs > 0 ? 1 : 0);
                foreach (var def in Config.Megaprojects) if (PlannedStages(planned, def.Id) >= def.StageCount) complete++;
                var active = ActiveMegaproject();
                t = active != null ? active.EndMs : State.LastSettledMs;
            }
            else
            {
                foreach (var ts in State.Terraforms)
                {
                    int n = Math.Min(ts.Stages, TerraformCatalog.StageCount) + (ts.EndMs > 0 ? 1 : 0);
                    planned[ts.BodyId] = n;
                    if (n >= TerraformCatalog.StageCount) complete++;
                }
                var active = ActiveTerraform();
                t = active != null ? active.EndMs : State.LastSettledMs;
            }

            int count = State.BuildQueue.Count;
            for (int i = 0; i <= count; i++)
            {
                QueuedBuild q = i < count ? State.BuildQueue[i] : null;
                if (q == null && extraTarget == 0) break;
                if (q != null && q.Kind != kind) continue;
                int target = q != null ? q.Target : extraTarget;
                var p = new PlannedBuild { Item = q, Kind = kind, Target = target };
                line.Add(p);

                int key, stages;
                if (mega)
                {
                    var def = Config.FindMegaproject(target);
                    key = target;
                    stages = def != null ? def.StageCount : 0;
                }
                else
                {
                    var c = FindColony(target);
                    var body = c != null ? FindBody(c.BodyId) : null;
                    key = c != null ? c.BodyId : 0;
                    stages = CanBeTerraformed(body) ? TerraformCatalog.StageCount : 0;
                    p.BodyId = key;
                }
                int stage = PlannedStages(planned, key) + 1;
                if (stage > stages) continue;   // nothing left to build: Stage stays 0

                p.Stage = stage;
                if (mega)
                {
                    int permille = 1000 + Config.MegaCompletedPermille * complete;
                    p.Credits = MegaStageCredits(stage, permille);
                    p.Alloy = MegaStageAlloy(stage);
                    p.Data = MegaStageData(stage, permille);
                    p.StartMs = t;
                    p.EndMs = t + MegaStageMs(stage);
                }
                else
                {
                    int permille = 1000 + Config.TerraformCompletedPermille * complete;
                    p.Credits = TerraformStageCredits(stage, permille);
                    p.Alloy = TerraformStageAlloy(stage);
                    p.Data = TerraformStageData(stage, permille);
                    p.StartMs = t;
                    p.EndMs = t + TerraformStageMs(stage);
                }
                t = p.EndMs;
                planned[key] = stage;
                if (stage >= stages) complete++;
            }
            return line;
        }

        private static int PlannedStages(Dictionary<int, int> planned, int key)
        {
            int n;
            return planned.TryGetValue(key, out n) ? n : 0;
        }

        // ------------------------------------------------------------------ commands

        /// <summary>
        /// Queues the next stage of a megaproject behind the stage under way: paid now, in full, at
        /// the price it will have when it starts; it starts by itself when the stages ahead of it are
        /// done. With nothing under way this is the same as StartMegaproject. Errors: UnknownTarget,
        /// PrerequisiteMissing (station level), MaxLevel (every stage built, under way or queued),
        /// LimitReached (Config.BuildQueueLimit stages already wait), Busy (the queue is off), or
        /// what is short.
        /// </summary>
        public Err QueueMegaproject(int id, long nowMs)
        {
            Begin(nowMs);
            var def = Config.FindMegaproject(id);
            if (def == null) return Err.UnknownTarget;
            if (!MegaprojectsUnlocked()) return Err.PrerequisiteMissing;
            if (MegaStagesDone(id) >= def.StageCount) return Err.MaxLevel;
            if (ActiveMegaproject() == null && QueuedCount(BuildKind.Megaproject) == 0) return StartMegaproject(id, nowMs);
            return Enqueue(BuildKind.Megaproject, id, NextMegaToQueue(id));
        }

        /// <summary>
        /// Queues the next terraforming stage of a colony's world behind the stage under way (on
        /// this world or another), like QueueMegaproject. Needs what StartTerraform needs; with no
        /// stage under way it is the same as StartTerraform.
        /// </summary>
        public Err QueueTerraform(int colonyId, long nowMs)
        {
            Begin(nowMs);
            var c = FindColony(colonyId);
            if (c == null) return Err.UnknownTarget;
            var body = FindBody(c.BodyId);
            if (!CanBeTerraformed(body)) return Err.NotAllowed;
            if (!HasTerraforming()) return Err.PrerequisiteMissing;
            if (TerraformComplete(c.BodyId)) return Err.MaxLevel;
            if (c.Tier < TerraformTierNeeded(body)) return Err.PrerequisiteMissing;
            if (ActiveTerraform() == null && QueuedCount(BuildKind.Terraform) == 0) return StartTerraform(colonyId, nowMs);
            return Enqueue(BuildKind.Terraform, colonyId, NextTerraformToQueue(colonyId));
        }

        private Err Enqueue(BuildKind kind, int target, PlannedBuild next)
        {
            if (BuildQueueLimit() == 0) return Err.Busy;   // no queue: the stage under way blocks, as before v0.24.0
            if (next == null) return Err.MaxLevel;
            if (QueueFull(kind)) return Err.LimitReached;
            var funds = CheckFunds(next.Credits, next.Alloy, next.Data);
            if (funds != Err.Ok) return funds;
            Spend(next.Credits, next.Alloy, next.Data);
            // Not counted as invested yet: that happens when it starts (StartQueued).
            State.BuildQueue.Add(new QueuedBuild { Id = State.NextId++, Kind = kind, Target = target, Credits = next.Credits, Alloy = next.Alloy, Data = next.Data });
            return Done();
        }

        /// <summary>
        /// Cancels a queued stage (by QueuedBuild.Id) and gives back everything it cost: credits and
        /// research data, and alloy to the station; alloy the station has no room for is sold at the
        /// market price instead. The stages behind it in its line move up a place and are repriced
        /// (a later stage of the same project becomes the one cancelled; a project that will no longer
        /// be complete first no longer makes them dearer), and the difference is refunded too.
        /// LastQueueRefund says what came back. UnknownTarget when the item has started or is gone.
        /// </summary>
        public Err CancelQueuedBuild(int queueId, long nowMs)
        {
            Begin(nowMs);
            int at = -1;
            for (int i = 0; i < State.BuildQueue.Count; i++) if (State.BuildQueue[i].Id == queueId) at = i;
            if (at < 0) return Err.UnknownTarget;
            var q = State.BuildQueue[at];
            State.BuildQueue.RemoveAt(at);
            var refund = new QueueRefund();
            RefundBuild(q.Credits, q.Alloy, q.Data, refund);
            RepriceLine(q.Kind, refund);
            LastQueueRefund = refund;
            return Done();
        }

        /// <summary>Lowers what the queued items of a line paid to their price now, refunding the difference.</summary>
        private void RepriceLine(BuildKind kind, QueueRefund refund)
        {
            foreach (var p in PlanLine(kind, 0))
            {
                var q = p.Item;
                if (q == null || p.Stage == 0) continue;
                // Prices only fall when an item ahead goes away (fewer stages, fewer completions ahead).
                long credits = Math.Max(0, q.Credits - p.Credits), alloy = Math.Max(0, q.Alloy - p.Alloy), data = Math.Max(0, q.Data - p.Data);
                if (credits == 0 && alloy == 0 && data == 0) continue;
                q.Credits -= credits;
                q.Alloy -= alloy;
                q.Data -= data;
                RefundBuild(credits, alloy, data, refund);
            }
        }

        /// <summary>
        /// Gives back what a queued stage cost (whole units). Alloy goes to the station; what it
        /// cannot hold is sold at the market price. A refund is not income or a reward, so no
        /// earnings counter moves.
        /// </summary>
        private void RefundBuild(long credits, long alloy, long data, QueueRefund refund)
        {
            long c = checked(credits * Units.Credits), a = checked(alloy * Units.Alloy), d = checked(data * Units.Data);
            State.Credits = checked(State.Credits + c);
            State.ResearchData = checked(State.ResearchData + d);
            long room = Math.Max(0, StationCap(Res.Alloy, StationLevel()) - State.Station.Alloy);
            long kept = Math.Min(a, room);
            State.Station.Alloy = checked(State.Station.Alloy + kept);
            long sale = checked((a - kept) * MarketPrice(Res.Alloy));
            State.Credits = checked(State.Credits + sale);
            if (refund == null) return;
            refund.Credits += c;
            refund.Data += d;
            refund.AlloyKept += kept;
            refund.AlloySold += a - kept;
            refund.SaleCredits += sale;
        }

        // ------------------------------------------------------------------ hooks (called from Game.cs)

        /// <summary>
        /// Finishes the megaproject and terraforming stages due by <paramref name="timeMs"/> and starts
        /// the next queued stage of each line from the moment the one ahead finished, so after a long
        /// absence a whole line can run in one call. Returns true if a stage finished (rates change).
        /// </summary>
        private bool ApplyDueLongBuilds(long timeMs, SettleReport report)
        {
            bool changed = false;
            // Every pass finishes a stage (and maybe starts one); the bound is only a guard.
            for (int pass = 0; pass < 10_000; pass++)
            {
                var ms = ActiveMegaproject();
                long megaEnd = ms != null && ms.EndMs <= timeMs ? ms.EndMs : 0;
                var ts = ActiveTerraform();
                long terraformEnd = ts != null && ts.EndMs <= timeMs ? ts.EndMs : 0;
                if (megaEnd == 0 && terraformEnd == 0) break;
                if (megaEnd > 0 && ApplyDueMegaprojects(timeMs, report)) changed = true;
                if (terraformEnd > 0 && ApplyDueTerraforms(timeMs, report)) changed = true;
                // After both lists are walked: a new entry may be inserted into either.
                if (megaEnd > 0) StartQueued(BuildKind.Megaproject, megaEnd, report);
                if (terraformEnd > 0) StartQueued(BuildKind.Terraform, terraformEnd, report);
            }
            return changed;
        }

        /// <summary>
        /// Starts the first queued stage of a line at <paramref name="atMs"/> (it was paid when queued)
        /// and counts its credits as invested. An item that can no longer start is left for its
        /// Cancel; none can become so while the game runs (colonies are never lost, research and
        /// tiers never undone), and LoadBuildQueue refunds any a rules change leaves behind.
        /// </summary>
        private void StartQueued(BuildKind kind, long atMs, SettleReport report)
        {
            if (State.BuildQueue == null || BuildLineBusy(kind)) return;
            for (int i = 0; i < State.BuildQueue.Count; i++)
            {
                var q = State.BuildQueue[i];
                if (q.Kind != kind || !CanStartQueued(q)) continue;
                State.BuildQueue.RemoveAt(i);
                if (kind == BuildKind.Megaproject)
                {
                    BeginMegaStage(q.Target, atMs);
                    report.Add(Strings.F("job.queue_mega_started", Strings.MegaprojectName(q.Target), MegaNextStage(q.Target)), CompletionKind.Other);
                }
                else
                {
                    int bodyId = FindColony(q.Target).BodyId;
                    BeginTerraformStage(bodyId, atMs);
                    report.Add(Strings.F("job.queue_terraform_started", BodyName(bodyId), TerraformNextStage(bodyId)), CompletionKind.Other);
                }
                NoteInvested(q.Credits);
                return;
            }
        }

        /// <summary>True when a queued item's next stage exists and could start (its research, station level and tier were checked when queued and never go back).</summary>
        private bool CanStartQueued(QueuedBuild q)
        {
            if (q.Kind == BuildKind.Megaproject)
            {
                var def = Config.FindMegaproject(q.Target);
                return def != null && MegaStagesDone(q.Target) < def.StageCount;
            }
            if (q.Kind == BuildKind.Terraform)
            {
                var c = FindColony(q.Target);
                return c != null && CanBeTerraformed(FindBody(c.BodyId)) && !TerraformComplete(c.BodyId) && HasTerraforming();
            }
            return false;
        }

        /// <summary>
        /// On load: an older save has no queue. Items a rules change made impossible (an unknown
        /// project or kind, a stage past the last) are refunded, those left are repriced if that
        /// made them cheaper, and a line with nothing under way starts its first item now.
        /// </summary>
        private void LoadBuildQueue()
        {
            if (State.BuildQueue == null) State.BuildQueue = new List<QueuedBuild>();
            if (State.BuildQueue.Count == 0) return;
            foreach (BuildKind kind in new[] { BuildKind.Megaproject, BuildKind.Terraform })
            {
                foreach (var p in PlanLine(kind, 0))
                {
                    if (p.Item == null || p.Stage > 0) continue;
                    State.BuildQueue.Remove(p.Item);
                    RefundBuild(p.Item.Credits, p.Item.Alloy, p.Item.Data, null);
                }
            }
            for (int i = State.BuildQueue.Count - 1; i >= 0; i--)
            {
                var q = State.BuildQueue[i];
                if (q.Kind != BuildKind.Megaproject && q.Kind != BuildKind.Terraform)
                {
                    State.BuildQueue.RemoveAt(i);
                    RefundBuild(q.Credits, q.Alloy, q.Data, null);
                }
            }
            RepriceLine(BuildKind.Megaproject, null);
            RepriceLine(BuildKind.Terraform, null);
            var ignored = new SettleReport();
            StartQueued(BuildKind.Megaproject, State.LastSettledMs, ignored);
            StartQueued(BuildKind.Terraform, State.LastSettledMs, ignored);
        }
    }
}
