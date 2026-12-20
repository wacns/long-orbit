using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Megaprojects card on the Command tab (v0.16.0): one block per great work with its
    /// stages, the bonus it gives now and when complete, and either the stage under way (with a
    /// progress bar) or a Start button for the next stage. Also the auto-sell reserve buttons of
    /// the station stock cards, which cycle in place.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a successful Start: the rebuilt sheet scrolls back to the Megaprojects card instead of the top.</summary>
        private bool _megaBackInView;

        private void BuildMegaCard(VisualElement sheet)
        {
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
            // While a stage is under way, one line says why every Start is greyed out.
            ReasonLine(card, () => G.ActiveMegaproject() != null ? Strings.T("hud.mega.busy") : "");

            var active = G.ActiveMegaproject();
            foreach (var def in G.Config.Megaprojects) BuildMegaproject(card, def, active);
        }

        /// <summary>Stages across every megaproject.</summary>
        private int MegaStagesAll()
        {
            int n = 0;
            foreach (var def in G.Config.Megaprojects) n += def.StageCount;
            return n;
        }

        /// <summary>One project: name and stages, description, bonuses, then the stage under way or the Start button ("mega-start-ID").</summary>
        private void BuildMegaproject(VisualElement card, MegaprojectDef def, MegaprojectState active)
        {
            int id = def.Id, stages = def.StageCount, done = G.MegaStagesDone(id);
            bool complete = done >= stages;
            var item = Add(card, "inner");
            item.name = "mega-" + id;
            var head = Add(item, "row");
            var left = Add(head, "row-left grow");
            Text(left, Strings.MegaprojectName(id), "body");
            Text(left, complete ? Strings.T("hud.mega.complete") : Strings.F("hud.mega.stages", done, stages), "chip");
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
                Bar(item, "bar-amber", () => 1f - Mathf.Clamp01((float)(state.EndMs - Now) / Mathf.Max(1f, total)));
                return;
            }

            Text(item, Strings.F("hud.mega.next", stage, Strings.MegaEffect(def.Effects[stage - 1], def.Values[stage - 1])), "body");
            long credits = G.MegaStageCredits(stage), alloy = G.MegaStageAlloy(stage), data = G.MegaStageData(stage);
            string label = Strings.F("hud.mega.start", stage, Cost(credits, alloy, data), Format.Duration(G.MegaStageMs(stage)));
            var start = Btn(item, "mega-start-" + id, label, "btn-amber btn-small", () =>
            {
                if (_app.Run(G.StartMegaproject(id, Now))) _megaBackInView = true;
            });
            EnableWhen(start, () => G.ActiveMegaproject() == null && CanPay(credits, alloy, data));
            // While a stage is under way the card's single busy line explains the grey buttons.
            ReasonLine(item, () => G.ActiveMegaproject() != null ? "" : NeedText(credits, alloy, data));
        }

        /// <summary>
        /// Auto-sell reserve button for ore or alloy ("auto-ore-reserve", "auto-alloy-reserve"): each
        /// press moves to the next reserve option. It updates in place rather than rebuilding the
        /// sheet, so the Command tab keeps its scroll position while the player cycles through.
        /// </summary>
        private void ReserveButton(VisualElement parent, string name, Res res)
        {
            Button button = null;
            button = Btn(parent, name, "", "btn-small", () =>
            {
                var result = G.SetSellReserve(res, G.NextSellReserve(res), Now);
                if (result != Err.Ok) { _app.Run(result); return; }
                AudioDirector.Fx(Sfx.Confirm);
                ShowReserve(button, res);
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
