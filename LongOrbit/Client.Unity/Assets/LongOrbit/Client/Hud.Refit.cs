using System;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Refit card (v0.31.0, "refit-card"): once per older save, after its welcome-back summary,
    /// what this build changed for it (GameApp.PendingRefit, from Game.CompleteRefit). In the overlay
    /// slot after the welcome-back summary and before a story card; part of OverlayOpen, so banners,
    /// reveals, the story and the era machine wait under it.
    ///
    /// Its rows: "Refit complete" and "Your empire has been refitted"; the income per second before
    /// and after (counting up over 1.2 s, static with Reduced motion and in the scripted run), or only
    /// the income now for a save from before v0.29.0 (its time away was settled at the v0.29 rates);
    /// the era and the station's sale ("Citadel Era: your level 10 station sells ore and alloy for
    /// x2."), or for a save whose sale did not change "Your income is unchanged." with the concrete win
    /// (Game.RefitCheaperLine, or "Levels 8 to 10 now cost up to 66% less."); the new ladder rules;
    /// the sink prices (tripled, or ahead at station 10); the new ceilings; the scaled rewards; and
    /// for a save from before v0.29.0 the v0.29 rules note too (one card, not two: the reveal card
    /// for it waits while a Refit is pending, Hud.Reveal). "Start climbing!" ("refit-continue")
    /// dismisses the note, closes the card and plays the pull-back of an era the Refit made pending
    /// (Hud.Era, with no era card).
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>True while a Refit waits for its card (GameApp.PendingRefit), shown once the welcome-back summary has closed.</summary>
        public bool RefitOpen { get { return _app != null && _app.PendingRefit != null; } }

        /// <summary>The report whose entrance and count-up already played.</summary>
        private RefitReport _refitShown;

        /// <summary>How long the income count-up takes.</summary>
        private const float RefitCountSeconds = 1.2f;

        private void BuildRefit(RefitReport r)
        {
            _modalHost.pickingMode = PickingMode.Position;
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var card = Add(bg, "modal refit-card");
            card.name = "refit-card";
            ShadowUnder(bg, card);
            HudSkin.Decorate(card, SkinPart.GradientSurface, ModalSheen);
            bool first = !ReferenceEquals(_refitShown, r);
            _refitShown = r;
            bool jump = r.IncomeAfterPerSecond > r.IncomeBeforePerSecond || r.SalePermilleAfter > r.SalePermilleBefore;
            if (first)
            {
                if (!Still && !Settings.ReducedMotion) HudMotion.Enter(card);
                AudioDirector.Fx(jump ? Sfx.Reward : Sfx.Confirm);
            }
            var content = ModalScroll(card);
            Text(content, Strings.T("hud.refit.eyebrow"), "eyebrow reveal-eyebrow");
            Text(content, Strings.T("hud.refit.title"), "h1");

            // The income per second, before and after (or now only).
            var income = Add(content, "inner refit-income");
            if (r.ShowBefore)
            {
                Text(income, Strings.T("hud.refit.income"), "sub");
                var value = Text(income, RefitIncomeText(r.IncomeBeforePerSecond, r.IncomeAfterPerSecond), "refit-row");
                value.name = "refit-income";
                if (first && !Still && !Settings.ReducedMotion && r.IncomeAfterPerSecond > r.IncomeBeforePerSecond)
                {
                    float start = Time.unscaledTime;
                    long before = r.IncomeBeforePerSecond, after = r.IncomeAfterPerSecond;
                    bool done = false;
                    _live.Add(() =>
                    {
                        if (done) return;
                        float u = Mathf.Clamp01((Time.unscaledTime - start) / RefitCountSeconds);
                        u = 1f - (1f - u) * (1f - u) * (1f - u);   // ease out
                        long shown = before + (long)Math.Round((after - before) * (double)u);
                        value.text = RefitIncomeText(before, shown);
                        if (u >= 1f) done = true;
                    });
                }
            }
            else
            {
                var value = Text(income, Strings.F("hud.refit.income_now", Format.Compact(r.IncomeAfterPerSecond, Units.Credits)), "refit-row");
                value.name = "refit-income";
            }

            // The era and the station's sale, or the win for a save whose sale did not change.
            if (r.Era >= 3) Text(content, Strings.F("hud.refit.era", Strings.EraName(r.Era), r.StationLevel, Multiple(r.SalePermilleAfter)), "body good");
            else if (r.Era == 2) Text(content, Strings.T("hud.refit.era_harbour"), "body good");
            if (r.SalePermilleAfter == r.SalePermilleBefore)
            {
                Text(content, Strings.T("hud.refit.no_jump"), "body");
                var cheaper = Text(content, string.IsNullOrEmpty(r.CheaperLine) ? Strings.T("hud.refit.cheaper") : r.CheaperLine, "sub good");
                cheaper.name = "refit-cheaper";
            }

            Text(content, Strings.T("hud.refit.rules"), "sub");
            Text(content, Strings.T(r.SinksTripled ? "hud.refit.sinks" : "hud.refit.sale_ahead"), "sub");

            var ceilings = Add(content, "inner");
            Text(ceilings, Strings.T("hud.refit.ceilings"), "h2");
            Text(ceilings, Strings.F("hud.refit.facility", r.FacilityCapAfter, r.FacilityCapBefore), "sub good");
            Text(ceilings, Strings.F("hud.refit.hauler", r.HaulerCapAfter, r.HaulerCapBefore), "sub good");
            Text(ceilings, Strings.F("hud.refit.station", r.StationCapAfter, r.StationCapBefore), "sub good");
            Text(content, Strings.T("hud.refit.rewards"), "sub");

            // A save from before v0.29.0: the v0.29 note on this card (the reveal card for it waits, Hud.Reveal).
            if (r.RulesNoteMerged)
            {
                var note = Add(content, "inner");
                note.name = "refit-rules-note";
                Text(note, Strings.T("hud.rules_note.title"), "eyebrow reveal-eyebrow");
                Text(note, Strings.T("hud.rules_note.text"), "sub");
            }

            Btn(card, "refit-continue", Strings.T("hud.refit.continue"), "btn-primary", () =>
            {
                if (G.RulesNoteDue) G.DismissRulesNote();
                _app.PendingRefit = null;
                _refitShown = null;
                _overlayClosedAt = Time.unscaledTime;
                RefitsContinued++;
                EraAfterRefit();   // Hud.Era: the pull-back of the era the Refit made pending, with no era card
                _app.Save();
                _app.StructureVersion++;
            });
        }

        /// <summary>Refit cards continued so far. Used by the scripted smoke run.</summary>
        public int RefitsContinued { get; private set; }

        /// <summary>"1.1K/s to 2.2K/s".</summary>
        private static string RefitIncomeText(long before, long after)
        {
            return Strings.F("hud.refit.income_value", Format.Compact(before, Units.Credits), Format.Compact(after, Units.Credits));
        }
    }
}
