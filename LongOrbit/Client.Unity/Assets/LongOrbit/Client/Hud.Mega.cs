using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Megaprojects card on the Command tab (v0.16.0): one block per great work with its
    /// stages, the bonus it gives now and when complete, and either the stage under way (with a
    /// progress bar) or a Start button for the next stage. While a stage is under way the Start
    /// buttons become Queue buttons ("mega-queue-ID", v0.24.0) for the next stage of each project
    /// after the stages already queued; the Build queue card below lists what waits. Also the
    /// auto-sell reserve buttons of the station stock cards, which cycle in place.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a successful Start or Queue: the rebuilt sheet scrolls back to the Megaprojects card instead of the top.</summary>
        private bool _megaBackInView;

        /// <summary>
        /// True during the first six contracts (v0.26.0): the weekly event, empire and megaproject
        /// cards stay off the Command tab, so a new player meets the station and the market first.
        /// The weekly event keeps running meanwhile, and its rewards are added as always.
        /// </summary>
        private bool OpeningQuiet() { return G.State.ContractIndex < 6 && !G.InCommissions; }

        private void BuildMegaCard(VisualElement sheet)
        {
            if (OpeningQuiet()) return;
            // Held back until the station can start one, or one has started (Hud.Reveal, v0.28.0).
            if (!MegaCardShown()) return;
            var card = Add(sheet, "inner");
            card.name = "mega-card";
            if (_megaBackInView)
            {
                _megaBackInView = false;
                ScrollIntoView(card);
            }
            Text(card, Strings.T("hud.mega.title"), "h2");
            Text(card, Strings.T("hud.mega.intro"), "sub");

            if (!G.MegaprojectsUnlocked())
            {
                Text(card, Strings.F("hud.mega.locked", G.Config.MegaMinStationLevel), "sub warn");
                return;
            }

            Text(card, Strings.F("hud.mega.summary", G.MegaStagesTotal(), MegaStagesAll()), "sub good");
            // While a stage is under way, one line says why the buttons queue rather than start.
            ReasonLine(card, () => G.ActiveMegaproject() != null ? Strings.T("hud.mega.busy") : "");

            var active = G.ActiveMegaproject();
            // The queue as it stands when the sheet was built (any change rebuilds it): which stage
            // each project would queue next, and the stages of each already waiting.
            var queued = active != null ? G.PlanBuildQueue() : new System.Collections.Generic.List<PlannedBuild>();
            foreach (var def in G.Config.Megaprojects) BuildMegaproject(card, def, active, queued);
            BuildExpansions(card);   // v0.31.0
        }

        /// <summary>
        /// Expansions (v0.31.0), under the projects: once every megaproject is complete, the next one
        /// ("Expansion 1: +4% on every sale") with its price and time and "expansion-start"; while one
        /// runs, its line and progress; after the last, "Every Expansion is built". Before they open,
        /// one line says what opens them, once a first megaproject is complete.
        /// </summary>
        private void BuildExpansions(VisualElement card)
        {
            var c = G.Config;
            if (c.ExpansionBaseCredits <= 0) return;
            int done = G.State.ExpansionsDone;
            var item = Add(card, "inner");
            item.name = "expansion-row";
            if (done >= c.ExpansionMax)
            {
                Text(item, Strings.T("hud.mega.expansion_done"), "sub good");
                return;
            }
            long end = G.State.ExpansionEndMs;
            if (end > 0)
            {
                long total = c.ExpansionSeconds * 1000L;
                var status = Text(item, Strings.F("hud.mega.expansion_running", done + 1), "body");
                status.name = "expansion-running";
                var eta = Text(item, "", "sub warn");
                Live(eta, () => Format.Duration(Math.Max(0, G.State.ExpansionEndMs - Now)));
                Bar(item, "bar-amber", () => WorldView.Progress(end - total, end, Now));
                return;
            }
            if (!G.ExpansionsOpen())
            {
                bool anyComplete = false;
                foreach (var def in c.Megaprojects) if (G.MegaprojectComplete(def.Id)) anyComplete = true;
                if (anyComplete) Text(item, Strings.T("hud.mega.expansion_locked"), "sub");
                else item.RemoveFromHierarchy();
                return;
            }
            long credits = G.ExpansionCredits();
            var start = CostButton(item, "expansion-start", Strings.F("hud.mega.expansion", done + 1), credits, 0, 0, c.ExpansionSeconds * 1000L, "btn-amber", () =>
            {
                if (_app.Run(G.StartExpansion(Now), Sfx.Confirm)) _megaBackInView = true;
            });
            EnableWhen(start, () => G.State.ExpansionEndMs == 0 && CanPay(credits, 0, 0));
            PayReason(item, credits, 0, 0);
        }

        /// <summary>Stages across every megaproject.</summary>
        private int MegaStagesAll()
        {
            int n = 0;
            foreach (var def in G.Config.Megaprojects) n += def.StageCount;
            return n;
        }

        /// <summary>
        /// One project: name and stages, description, bonuses, then the stage under way, its queued
        /// stages, and the Start button ("mega-start-ID") or, while any stage is under way, the Queue
        /// button ("mega-queue-ID") for the next stage not yet under way or queued.
        /// </summary>
        private void BuildMegaproject(VisualElement card, MegaprojectDef def, MegaprojectState active, System.Collections.Generic.List<PlannedBuild> queued)
        {
            int id = def.Id, stages = def.StageCount, done = G.MegaStagesDone(id);
            bool complete = done >= stages;
            var item = Add(card, "inner");
            item.name = "mega-" + id;
            var head = Add(item, "row");
            var left = Add(head, "row-left grow");
            Text(left, Strings.MegaprojectName(id), "body");
            Text(left, complete ? Strings.T("hud.mega.complete") : Strings.F("hud.mega.stages", done, stages), "chip");
            // Stages done as a segmented bar: one part per stage.
            Bar(item, "bar-steel", () => stages <= 0 ? 1f : (float)done / stages, stages);
            Text(item, Strings.MegaprojectBlurb(id), "sub");
            if (done > 0) Text(item, Strings.F("hud.mega.bonus_now", Strings.MegaEffects(def, done)), "sub good");
            if (complete) return;
            Text(item, Strings.F("hud.mega.bonus_full", Strings.MegaEffects(def, stages)), "sub");

            int stage = done + 1;
            if (active != null && active.Id == id)
            {
                var state = active;
                long total = G.MegaStageMs(stage);
                var status = Text(item, "", "sub warn");
                Live(status, () => Strings.F("hud.mega.building", stage, Format.Duration(state.EndMs - Now)));
                Bar(item, "bar-amber", () => WorldView.Progress(state.EndMs - total, state.EndMs, Now));
            }
            // Its stages waiting in the queue, each with when it starts.
            foreach (var p in queued)
            {
                if (p.Kind != BuildKind.Megaproject || p.Target != id || p.Stage == 0) continue;
                var plan = p;
                var line = Text(item, "", "sub");
                Live(line, () => Strings.F("hud.mega.queued", plan.Stage, Format.Duration(System.Math.Max(0, plan.StartMs - Now))));
            }

            if (active == null)
            {
                Text(item, Strings.F("hud.mega.next", stage, Strings.MegaEffect(def.Effects[stage - 1], def.Values[stage - 1])), "body");
                long credits = G.MegaStageCredits(stage), alloy = G.MegaStageAlloy(stage), data = G.MegaStageData(stage);
                var start = CostButton(item, "mega-start-" + id, Strings.F("hud.mega.start_title", stage), credits, alloy, data, G.MegaStageMs(stage), "btn-amber btn-small", () =>
                {
                    if (_app.Run(G.StartMegaproject(id, Now), Sfx.Confirm)) _megaBackInView = true;
                });
                EnableWhen(start, () => G.ActiveMegaproject() == null && CanPay(credits, alloy, data));
                // A stage that started meanwhile greys it out until the card is rebuilt.
                ReasonLine(item, () => G.ActiveMegaproject() != null ? "" : NeedText(credits, alloy, data));
                return;
            }

            // A stage is under way somewhere: the next stage of this project can be queued.
            var next = G.NextMegaToQueue(id);
            if (next == null)
            {
                Text(item, Strings.T("hud.mega.all_queued"), "sub");
                return;
            }
            int nextStage = next.Stage;
            Text(item, Strings.F("hud.mega.next", nextStage, Strings.MegaEffect(def.Effects[nextStage - 1], def.Values[nextStage - 1])), "body");
            long qc = next.Credits, qa = next.Alloy, qd = next.Data;
            var queue = CostButton(item, "mega-queue-" + id, Strings.F("hud.mega.queue_title", nextStage), qc, qa, qd, next.EndMs - next.StartMs, "btn-amber btn-small", () =>
            {
                if (_app.Run(G.QueueMegaproject(id, Now), Sfx.Confirm)) _megaBackInView = true;
            });
            string fullText = Strings.F("hud.queue.full", G.BuildQueueLimit());
            EnableWhen(queue, () => !G.QueueFull(BuildKind.Megaproject) && CanPay(qc, qa, qd));
            ReasonLine(item, () => G.QueueFull(BuildKind.Megaproject) ? fullText : NeedText(qc, qa, qd));
        }

        /// <summary>
        /// Auto-sell reserve button for ore or alloy ("auto-ore-reserve", "auto-alloy-reserve"): each
        /// press moves to the next reserve option. It updates in place rather than rebuilding the
        /// sheet, so the Command tab keeps its scroll position while the player cycles through,
        /// unless the press's settlement changed a job (Game.JobSignature): then the sheet is rebuilt.
        /// </summary>
        private void ReserveButton(VisualElement parent, string name, Res res)
        {
            Button button = null;
            button = Btn(parent, name, "", "btn-small", () =>
            {
                // The command settles first. If that settlement finished or started a job (a
                // megaproject stage ending in the last moments, a queued stage taking over), the cards
                // show stale state and prices, so the sheet is rebuilt; otherwise it is not, and the
                // Command tab keeps its scroll position.
                long jobs = G.JobSignature();
                var result = G.SetSellReserve(res, G.NextSellReserve(res), Now);
                if (result != Err.Ok) { _app.Run(result); return; }
                AudioDirector.Fx(Sfx.Confirm);
                ShowReserve(button, res);
                if (G.JobSignature() != jobs) _app.StructureVersion++;
            });
            ShowReserve(button, res);
        }

        private void ShowReserve(Button button, Res res)
        {
            long reserve = G.SellReserve(res);
            SetToggle(button, Strings.SellReserveLabel(res, reserve), reserve >= 0);
        }
    }
}
