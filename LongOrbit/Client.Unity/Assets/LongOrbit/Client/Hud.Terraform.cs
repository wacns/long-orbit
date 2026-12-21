using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Terraforming card of the colony sheet (v0.21.0): stages done, the attributes this world's
    /// stages change ("Atmosphere 1 of 2"), the environment bonus so far, then either the stage under
    /// way with a progress bar or the next stage with its effect and a Start button
    /// ("terraform-start"). While a stage is under way (here or on another world) the button queues
    /// the next stage of this world instead ("terraform-queue", v0.24.0), and the stages of this
    /// world already queued are listed. The card appears once the research can be started; before it is done,
    /// or while the colony is too small, one line says what is needed. Gas giants (orbital
    /// platforms) have no card. The world label in the system
    /// view and the Empire card on the Command tab show which world is being terraformed.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a successful Start: the rebuilt sheet scrolls back to the card instead of the top.</summary>
        private bool _terraformBackInView;

        private void BuildTerraformCard(VisualElement sheet, Colony colony, BodyState body)
        {
            if (!Game.CanBeTerraformed(body)) return;
            // Not on a new player's first outposts: the card appears once the research can be started.
            var research = G.Config.FindResearch(GameConfig.ResearchTerraforming);
            if (!G.HasTerraforming() && (research == null || !G.ResearchAvailable(research))) return;
            var card = Add(sheet, "inner");
            card.name = "terraform-card";
            if (_terraformBackInView)
            {
                _terraformBackInView = false;
                ScrollIntoView(card);
            }

            int bodyId = body.Id, colonyId = colony.Id;
            int count = TerraformCatalog.StageCount, done = G.TerraformStagesDone(bodyId);
            bool complete = done >= count;
            var head = Add(card, "row");
            var left = Add(head, "row-left grow");
            Text(left, Strings.T("hud.terraform.title"), "h2");
            Text(left, complete ? Strings.T("hud.terraform.complete") : Strings.F("hud.terraform.stages", done, count), "chip");
            // v0.32.0: what terraforming does is behind the card's (i).
            var info = InfoToggle(head, "terraform");
            Text(info, Strings.F("hud.terraform.intro", Format.Percent(G.Config.TerraformStageBonusPermille)), "sub");
            Text(info, Strings.T("hud.terraform.info"), "sub");
            // Stages done as a segmented bar: one part per stage.
            Bar(card, "bar-good", () => count <= 0 ? 1f : (float)done / count, count);

            if (!G.HasTerraforming())
            {
                Text(card, Strings.F("hud.terraform.needs_research", Strings.ResearchName(GameConfig.ResearchTerraforming)), "sub warn");
                Btn(card, "terraform-research", Strings.T("hud.common.open_research"), "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }

            // What this world's stages change, each with how far it has come. Teal (and, with status
            // markers on, the word "done") when an attribute is finished.
            foreach (var a in TerraformCatalog.Attributes)
            {
                int steps = TerraformCatalog.StepsOf(body.Type, a);
                if (steps == 0) continue;
                int got = TerraformCatalog.StepsDone(body.Type, a, done);
                bool full = got >= steps;
                string value = Strings.F(full && Settings.StatusMarkers ? "hud.terraform.attr_done" : "hud.terraform.attr_value", got, steps);
                StatRow(card, Strings.TerraformAttributeName(a), value, full ? "good" : null);
            }
            if (done > 0) Text(card, Strings.F("hud.terraform.bonus_now", Format.Percent(G.TerraformBonusPermille(bodyId))), "sub good");
            if (complete)
            {
                Text(card, Strings.T("hud.terraform.site_open"), "sub good");
                return;
            }

            int stage = done + 1;
            string step = Strings.TerraformStepName(body.Type, TerraformCatalog.StageAttribute(body.Type, stage));
            var active = G.ActiveTerraform();
            if (active != null && active.BodyId == bodyId)
            {
                long start = active.StartMs, end = active.EndMs;
                Text(card, Strings.F("hud.terraform.stage_step", stage, step), "body");
                var status = Text(card, "", "sub warn");
                status.name = "terraform-status";
                Live(status, () => Strings.F("hud.terraform.working", Format.Duration(end - Now)));
                Bar(card, "bar-amber", () => WorldView.Progress(start, end, Now));
            }
            // This world's stages waiting in the build queue, each with when it starts.
            if (active != null && G.TerraformStagesQueued(bodyId) > 0)
            {
                foreach (var p in G.PlanBuildQueue())
                {
                    if (p.Kind != BuildKind.Terraform || p.BodyId != bodyId || p.Stage == 0) continue;
                    var plan = p;
                    var line = Text(card, "", "sub");
                    Live(line, () => Strings.F("hud.terraform.queued", plan.Stage, Format.Duration(System.Math.Max(0, plan.StartMs - Now))));
                }
            }

            int tier = G.TerraformTierNeeded(body);
            if (colony.Tier < tier)
            {
                Text(card, Strings.F("hud.terraform.needs_tier", WorldView.TierName(tier)), "sub warn");
                return;
            }

            if (active == null)
            {
                Text(card, Strings.F("hud.terraform.stage_step", stage, step), "body");
                Text(card, Strings.F(stage == count ? "hud.terraform.next_last" : "hud.terraform.next", Format.Percent(G.Config.TerraformStageBonusPermille)), "sub good");
                long credits = G.TerraformStageCredits(stage), alloy = G.TerraformStageAlloy(stage), data = G.TerraformStageData(stage);
                var button = CostButton(card, "terraform-start", Strings.F("hud.terraform.start_title", stage), credits, alloy, data, G.TerraformStageMs(stage), "btn-amber btn-small", () =>
                {
                    if (_app.Run(G.StartTerraform(colonyId, Now), Sfx.Confirm)) _terraformBackInView = true;
                });
                EnableWhen(button, () => G.ActiveTerraform() == null && CanPay(credits, alloy, data));
                ReasonLine(card, () => G.ActiveTerraform() != null ? "" : NeedText(credits, alloy, data));
                return;
            }

            // A stage is under way (here or on another world): this world's next stage can be queued.
            var next = G.NextTerraformToQueue(colonyId);
            if (next == null)
            {
                Text(card, Strings.T("hud.terraform.all_queued"), "sub");
                return;
            }
            if (active.BodyId != bodyId) Text(card, Strings.F("hud.terraform.busy", G.BodyName(active.BodyId)), "sub warn");
            int nextStage = next.Stage;
            string nextStep = Strings.TerraformStepName(body.Type, TerraformCatalog.StageAttribute(body.Type, nextStage));
            Text(card, Strings.F("hud.terraform.stage_step", nextStage, nextStep), "body");
            Text(card, Strings.F(nextStage == count ? "hud.terraform.next_last" : "hud.terraform.next", Format.Percent(G.Config.TerraformStageBonusPermille)), "sub good");
            long qc = next.Credits, qa = next.Alloy, qd = next.Data;
            var queue = CostButton(card, "terraform-queue", Strings.F("hud.terraform.queue_title", nextStage), qc, qa, qd, next.EndMs - next.StartMs, "btn-amber btn-small", () =>
            {
                if (_app.Run(G.QueueTerraform(colonyId, Now), Sfx.Confirm)) _terraformBackInView = true;
            });
            string fullText = Strings.F("hud.queue.full", G.BuildQueueLimit());
            EnableWhen(queue, () => !G.QueueFull(BuildKind.Terraform) && CanPay(qc, qa, qd));
            ReasonLine(card, () => G.QueueFull(BuildKind.Terraform) ? fullText : NeedText(qc, qa, qd));
        }

        /// <summary>The Empire card's terraforming line, once the research is done: the world under way and its stage, or how many are complete.</summary>
        private void TerraformEmpireRow(VisualElement card)
        {
            if (!G.HasTerraforming()) return;
            LiveStatRow(card, Strings.T("hud.empire.terraforming"), () =>
            {
                var active = G.ActiveTerraform();
                if (active == null) return Strings.F("hud.empire.terraform_idle", G.WorldsTerraformed());
                return Strings.F("hud.empire.terraform_active", G.BodyName(active.BodyId), active.Stages + 1, TerraformCatalog.StageCount);
            });
        }
    }
}
