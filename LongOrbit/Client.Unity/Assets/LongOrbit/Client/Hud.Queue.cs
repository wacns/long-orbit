using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Build queue card in the Command tab's Station view (v0.24.0), under the Megaprojects card: every
    /// megaproject and terraforming stage waiting its turn, in the player's order, each with what it
    /// is, when it starts and is ready (worked out from the stage ahead of it), what was paid and a
    /// Cancel button ("queue-cancel-N", N its place from 1). A cancel says what came back, and
    /// whether alloy the station had no room for was sold. The card appears once megaprojects or
    /// terraforming are open.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a successful Cancel: the rebuilt sheet scrolls back to the queue card.</summary>
        private bool _queueBackInView;

        private void BuildQueueCard(VisualElement sheet)
        {
            int limit = G.BuildQueueLimit();
            if (limit == 0 || !G.MegaprojectsUnlocked() && !G.HasTerraforming()) return;
            var card = Add(sheet, "inner");
            card.name = "build-queue-card";
            if (_queueBackInView)
            {
                _queueBackInView = false;
                ScrollIntoView(card);
            }
            // v0.32.0: how the queue works is behind the card's (i); the card shows counts and stages.
            var info = InfoToggle(CardHead(card, Strings.T("hud.queue.title")), "queue");
            Text(info, Strings.F("hud.queue.intro", limit), "sub");
            Text(info, Strings.T("hud.queue.info"), "sub");

            var plan = G.PlanBuildQueue();
            if (plan.Count == 0)
            {
                Text(card, Strings.T("hud.queue.empty"), "sub");
                return;
            }
            StatRow(card, Strings.T("hud.queue.row_mega"), Strings.F("hud.queue.row_value", G.QueuedCount(BuildKind.Megaproject), limit), "good");
            StatRow(card, Strings.T("hud.queue.row_terraform"), Strings.F("hud.queue.row_value", G.QueuedCount(BuildKind.Terraform), limit), "good");
            foreach (var p in plan) BuildQueueItem(card, p);
        }

        /// <summary>One waiting stage: what it is, when it starts and is ready, what it cost, and its Cancel button.</summary>
        private void BuildQueueItem(VisualElement card, PlannedBuild p)
        {
            var item = p.Item;
            if (item == null) return;
            var row = Add(card, "inner");
            row.name = "queue-item-" + p.Position;
            string what = p.Kind == BuildKind.Megaproject
                ? Strings.F("hud.queue.item_mega", p.Position, Strings.MegaprojectName(p.Target), p.Stage)
                : Strings.F("hud.queue.item_terraform", p.Position, G.BodyName(p.BodyId), p.Stage);
            Text(row, what, "body");
            if (p.Stage > 0)
            {
                long start = p.StartMs, end = p.EndMs;
                var when = Text(row, "", "sub warn");
                // Amber says "waiting"; with status markers on, the word says it too.
                Live(when, () => Strings.F(Settings.StatusMarkers ? "hud.queue.when_marked" : "hud.queue.when",
                    Format.Duration(System.Math.Max(0, start - Now)), Format.Duration(System.Math.Max(0, end - Now))));
            }
            // What was paid, as chips (already paid, so never red).
            var paid = Add(row, "row-left");
            Text(paid, Strings.T("hud.queue.paid_title"), "sub");
            PlainChips(paid, item.Credits, item.Alloy, item.Data);
            int id = item.Id;
            Btn(row, "queue-cancel-" + p.Position, Strings.T("hud.queue.cancel"), "btn-ghost btn-small", () => CancelQueued(id));
        }

        private void CancelQueued(int queueId)
        {
            if (!_app.Run(G.CancelQueuedBuild(queueId, Now))) return;
            _queueBackInView = true;
            var r = G.LastQueueRefund;
            if (r == null) return;
            string back = Cost(r.Credits / Units.Credits, (r.AlloyKept + r.AlloySold) / Units.Alloy, r.Data / Units.Data);
            Toast(r.AlloySold > 0
                ? Strings.F("hud.queue.refund_sold", back, Format.Amount(r.AlloySold, Res.Alloy), Format.Compact(r.SaleCredits, Units.Credits))
                : Strings.F("hud.queue.refund", back));
        }
    }
}
