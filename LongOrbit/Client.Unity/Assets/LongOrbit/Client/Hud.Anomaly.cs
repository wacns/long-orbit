using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Anomalies in the HUD (v0.19.0):
    ///   - the anomaly drawer on the Map tab (tap a marker): what it is, the results on offer with
    ///     their numbers, what an analysis costs and takes, and the Analyse button
    ///     ("anomaly-analyse-ID"); while a vessel works, its progress; once done, one button per
    ///     result ("anomaly-choose-N", from 1); afterwards, the result chosen;
    ///   - on the Fleet tab, a card per research vessel ("vessel-open-N" opens its anomaly), the
    ///     buy button ("vessel-buy") and the Discoveries card listing what was found
    ///     ("discovery-open-ID").
    /// Greyed-out buttons get a reason line, as everywhere else (Hud.Accessibility).
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Entries shown on the Discoveries card; the rest are counted.</summary>
        private const int DiscoveriesShown = 6;

        /// <summary>What result <paramref name="choice"/> does, with its numbers, e.g. "+20K credits".</summary>
        private string AnomalyEffectText(AnomalySpec a, int choice)
        {
            var outcomes = G.AnomalyOutcomes(a);
            if (choice < 1 || choice > outcomes.Length) return "";
            return Strings.AnomalyEffect(outcomes[choice - 1], G.AnomalyOutcomeAmount(a, choice), G.BodyName(a.BodyId), a.Sector + 1);
        }

        private static bool IsWorldBonus(AnomalyOutcome o)
        {
            return o == AnomalyOutcome.OreBonus || o == AnomalyOutcome.PowerBonus || o == AnomalyOutcome.LabBonus;
        }

        // ------------------------------------------------------------------ drawer

        private void BuildAnomaly(VisualElement sheet, int id)
        {
            var a = G.FindAnomaly(id);
            if (a == null || !G.IsAnomalyRevealed(a)) { _app.SelectedAnomaly = -1; BuildMapHint(); return; }
            var st = G.FindAnomalyState(id);
            var status = st != null ? st.Status : AnomalyStatus.Found;

            var head = Add(sheet, "row");
            Text(head, Strings.AnomalyKindName(a.Kind), "h1");
            Text(head, Strings.AnomalyStatusName(status), "chip");
            Text(sheet, Strings.F("hud.anomaly.where", G.BodyName(a.BodyId), G.SystemName(a.System), a.Sector + 1), "sub");
            Text(sheet, Strings.AnomalyKindBlurb(a.Kind), "sub");

            var outcomes = G.AnomalyOutcomes(a);
            if (status == AnomalyStatus.Ready)
            {
                Text(sheet, Strings.T("hud.anomaly.choose"), "sub gold");
                for (int i = 1; i <= outcomes.Length; i++)
                {
                    int choice = i;
                    string detail = AnomalyEffectText(a, choice);
                    if (IsWorldBonus(outcomes[i - 1]) && G.FindColonyOnBody(a.BodyId) == null)
                        detail += "  " + Strings.F("hud.anomaly.no_colony", G.BodyName(a.BodyId));
                    if (outcomes[i - 1] == AnomalyOutcome.Coordinates && !G.CoordinatesUsable(a.Sector))
                        detail += "  " + Strings.F("hud.anomaly.no_jump_left", a.Sector + 1);
                    Option(sheet, "anomaly-choose-" + choice, IconId.Anomaly, Strings.AnomalyResultName(a.Kind, choice), 0, 0, 0, 0, detail, null, i == 1 ? "btn-gold" : "btn-primary",
                        () => { if (_app.Run(G.ChooseAnomalyOutcome(id, choice, Now), Sfx.Reward) && !Still) HudMotion.Flare(_resbar, HudSkin.Gold); });
                }
                return;
            }
            if (status == AnomalyStatus.Resolved)
            {
                int chosen = G.AnomalyChoiceOf(id);
                if (chosen > 0)
                    Text(sheet, Strings.F("hud.anomaly.chosen", Strings.F("hud.anomaly.result_line", Strings.AnomalyResultName(a.Kind, chosen), AnomalyEffectText(a, chosen))), "sub good");
                if (st.Outcome == AnomalyOutcome.Coordinates)
                    Text(sheet, st.CoordinatesUsed ? Strings.T("hud.anomaly.coords_used") : Strings.F("hud.anomaly.coords_ready", a.Sector + 1), "sub");
                return;
            }

            // Found or under analysis: the price and the results on offer, known before choosing.
            long data = G.AnomalyDataCost(a), ms = G.AnomalyMs(a);
            var stats = Add(sheet, "inner");
            StatRow(stats, Strings.T("hud.anomaly.cost"), Strings.F("hud.cost.data", Format.Compact(data, 1)));
            StatRow(stats, Strings.T("hud.anomaly.time"), Format.Duration(ms));
            Text(sheet, Strings.T("hud.anomaly.results"), "eyebrow");
            for (int i = 1; i <= outcomes.Length; i++)
                Text(sheet, Strings.F("hud.anomaly.result_line", Strings.AnomalyResultName(a.Kind, i), AnomalyEffectText(a, i)), "sub good");

            if (status == AnomalyStatus.Analysing)
            {
                var line = Text(sheet, "", "sub warn");
                long start = st.StartMs, end = st.EndMs;
                Live(line, () => Strings.F("hud.anomaly.analysing", Format.Duration(end - Now)));
                Bar(sheet, "", () => WorldView.Progress(start, end, Now));
                return;
            }
            if (!G.HasResearchVessels())
            {
                Text(sheet, Strings.F("hud.anomaly.needs_research", Strings.ResearchName(GameConfig.ResearchAnomalyScience)), "sub warn");
                Btn(sheet, "act-goto-research", Strings.T("hud.common.open_research"), "btn-ghost btn-small", () => _app.SetTab(Tab.Research));
                return;
            }
            if (G.CountResearchVessels() == 0)
            {
                Text(sheet, Strings.T("hud.anomaly.needs_vessel"), "sub warn");
                Btn(sheet, "anomaly-open-fleet", Strings.T("hud.anomaly.open_fleet"), "btn-ghost btn-small", () => _app.SetTab(Tab.Fleet));
                return;
            }
            var analyse = CostButton(sheet, "anomaly-analyse-" + id, Strings.T("hud.anomaly.analyse_title"), 0, 0, data, ms, "btn-primary",
                () => _app.Run(G.StartAnalysis(id, Now), Sfx.Launch));
            EnableWhen(analyse, () => G.IdleResearchVessel() != null && CanPay(0, 0, data));
            ReasonLine(sheet, () => G.IdleResearchVessel() == null ? Strings.T("hud.anomaly.vessels_busy") : NeedText(0, 0, data));
        }

        // ------------------------------------------------------------------ fleet tab

        /// <summary>A research vessel's card: idle, or analysing (with progress and a button to its anomaly).</summary>
        private void BuildVesselCard(VisualElement card, Ship ship, int number)
        {
            Text(card, Strings.F("hud.fleet.vessel", number), "h2");
            var job = G.VesselJob(ship.Id);
            if (job == null)
            {
                Text(card, Strings.T("hud.fleet.vessel_idle"), "sub");
                return;
            }
            string title = G.AnomalyTitle(job.Kind, job.BodyId);
            var status = Text(card, "", "sub");
            long start = job.StartMs, end = job.EndMs;
            Live(status, () => Strings.F("hud.fleet.vessel_busy", Format.Duration(end - Now)));
            Bar(card, "", () => WorldView.Progress(start, end, Now));
            int id = job.Id;
            Btn(card, "vessel-open-" + number, Strings.F("hud.common.open_named", title), "btn-ghost btn-small", () => _app.OpenAnomaly(id));
        }

        /// <summary>The research vessel purchase under the fleet, or why there is none yet.</summary>
        private void BuildVesselBuy(VisualElement sheet)
        {
            if (!G.HasJumpDrive()) return;   // anomalies lie beyond the home system: nothing to say before jumps
            if (!G.HasResearchVessels())
            {
                Text(sheet, Strings.F("hud.fleet.vessel_locked", Strings.ResearchName(GameConfig.ResearchAnomalyScience)), "sub");
                return;
            }
            if (G.CountResearchVessels() >= G.MaxResearchVessels()) return;
            long credits = G.ResearchVesselBuyCredits(), alloy = G.ResearchVesselBuyAlloy();
            var buy = CostButton(sheet, "vessel-buy", Strings.T("hud.fleet.buy_vessel_title"), credits, alloy, 0, 0, "btn-amber", () => _app.Run(G.BuyResearchVessel(Now), Sfx.Buy));
            EnableWhen(buy, () => CanPay(credits, alloy, 0));
            PayReason(sheet, credits, alloy, 0);
        }

        /// <summary>
        /// The Discoveries card: how many anomalies were found and analysed, then the ones that need
        /// the player first (results ready, then not analysed yet), then the rest, each with an Open
        /// button that shows it in its star system.
        /// </summary>
        private void BuildDiscoveries(VisualElement sheet)
        {
            if (!G.HasJumpDrive() && G.State.Stats.AnomaliesFound == 0) return;
            var card = Add(sheet, "inner");
            card.name = "discoveries-card";
            // v0.32.0: where anomalies come from is behind the card's (i).
            var info = InfoToggle(CardHead(card, Strings.T("hud.discoveries.title")), "discoveries");
            Text(info, Strings.T("hud.discoveries.info"), "sub");
            var found = G.RevealedAnomalies();
            int analysed = 0;
            foreach (var a in found) if (G.AnomalyStatusOf(a.Id) >= AnomalyStatus.Ready) analysed++;
            Text(card, Strings.F("hud.discoveries.summary", found.Count, analysed), "sub");
            if (found.Count == 0)
            {
                Text(card, Strings.T("hud.discoveries.none"), "sub");
                return;
            }

            // Results waiting first, then not analysed (nearest home first), then under way, then done.
            var order = new List<AnomalySpec>(found);
            order.Sort((x, y) =>
            {
                int c = DiscoveryRank(G.AnomalyStatusOf(x.Id)).CompareTo(DiscoveryRank(G.AnomalyStatusOf(y.Id)));
                return c != 0 ? c : x.Id.CompareTo(y.Id);
            });
            for (int i = 0; i < order.Count && i < DiscoveriesShown; i++) BuildDiscovery(card, order[i]);
            if (order.Count > DiscoveriesShown) Text(card, Strings.F("hud.discoveries.more", order.Count - DiscoveriesShown), "sub");
        }

        private static int DiscoveryRank(AnomalyStatus s)
        {
            return s == AnomalyStatus.Ready ? 0 : s == AnomalyStatus.Found ? 1 : s == AnomalyStatus.Analysing ? 2 : 3;
        }

        private void BuildDiscovery(VisualElement card, AnomalySpec a)
        {
            int id = a.Id;
            var status = G.AnomalyStatusOf(id);
            var row = Add(card, "row");
            var left = Add(row, "grow");
            Text(left, G.AnomalyTitle(a), "body");
            string detail = Strings.AnomalyStatusName(status);
            if (status == AnomalyStatus.Resolved)
            {
                int chosen = G.AnomalyChoiceOf(id);
                if (chosen > 0) detail = Strings.F("hud.discoveries.entry", detail, Strings.AnomalyResultName(a.Kind, chosen));
            }
            else detail = Strings.F("hud.discoveries.entry", detail, G.SystemName(a.System));
            Text(left, detail, status == AnomalyStatus.Ready ? "sub gold" : status == AnomalyStatus.Resolved ? "sub good" : "sub");
            Btn(row, "discovery-open-" + id, Strings.T("hud.discoveries.open"), (status == AnomalyStatus.Ready ? "btn-gold" : "btn-ghost") + " btn-small btn-inline", () => _app.OpenAnomaly(id));
        }
    }
}
