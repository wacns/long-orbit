using System.Collections.Generic;
using System.Globalization;
using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Orbital platforms in the HUD (v0.12.0): the world drawer of a surveyed gas giant, the gas
    /// sales line of an orbital colony and the build menu's orbital rules. Called from BuildBody,
    /// BuildColonyView and BuildSlot.
    /// </summary>
    public sealed partial class Hud
    {
        private static readonly FacilityType[] SurfaceOptions =
            { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Depot };

        // The Extractor stays in the orbital list, greyed out with the reason, so the player learns why.
        private static readonly FacilityType[] OrbitalOptions =
            { FacilityType.Harvester, FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Laboratory, FacilityType.Depot };

        /// <summary>The facilities the build menu lists: Gas Harvesters only on orbital platforms.</summary>
        private static IEnumerable<FacilityType> BuildOptions(bool orbital) { return orbital ? OrbitalOptions : SurfaceOptions; }

        /// <summary>
        /// The rest of the world drawer for a surveyed gas giant (after its name; its blurb and what
        /// platforms do are in the drawer's details, <paramref name="info"/>, v0.32.0): the orbital
        /// sites and generator bonus, then the colony button, the research it needs, or the button
        /// that founds the platforms (named act-outpost, like any outpost).
        /// </summary>
        private void BuildOrbitalBody(VisualElement sheet, int bodyId, BodyState body, Colony colony, VisualElement info)
        {
            Text(info, Strings.F("hud.body.orbital_text", G.SiteCount(body), Format.Percent(G.Config.GasGiantGeneratorPermille - 1000)), "sub");
            var stats = Add(sheet, "inner");
            StatRow(stats, Strings.T("hud.body.orbital_sites"), G.SiteCount(body).ToString(CultureInfo.InvariantCulture));
            StatRow(stats, Strings.T("hud.body.orbital_power"), Format.Percent(G.GeneratorPermille(body)), "good");

            if (colony != null)
            {
                Btn(sheet, "act-view-colony", Strings.T("hud.body.view_tier." + WorldView.TierKey(colony.Tier)), "btn-primary", () => _app.FocusBody(bodyId));
                return;
            }

            if (!G.HasOrbitalPlatforms())
            {
                Text(sheet, Strings.F("hud.body.orbital_needs", Strings.ResearchName(GameConfig.ResearchOrbitalPlatforms)), "sub warn");
                Btn(sheet, "act-orbital-research", Strings.T("hud.common.open_research"), "btn-ghost", () => _app.SetTab(Tab.Research));
                return;
            }

            long credits = G.Config.OutpostCostCredits(G.State.Colonies.Count), alloy = G.Config.OutpostCostAlloy(G.State.Colonies.Count);
            if (G.State.Colonies.Count >= G.MaxColonies())
            {
                Text(sheet, Strings.F("hud.body.max_colonies", G.MaxColonies()), "sub warn");
                return;
            }
            var b = CostButton(sheet, "act-outpost", Strings.T("hud.body.establish_orbital_title"), credits, alloy, 0, 0, "btn-amber", () => _app.Run(G.EstablishOutpost(bodyId, Now), Sfx.Confirm));
            EnableWhen(b, () => CanPay(credits, alloy, 0));
            PayReason(sheet, credits, alloy, 0);
        }

        /// <summary>The gas sales line in an orbital colony's production card.</summary>
        private void HarvestLine(VisualElement card, int colonyId)
        {
            var line = Text(card, "", "sub");
            Live(line, () =>
            {
                var p = G.Plan.FindColony(colonyId);
                return p != null && p.HarvestRate > 0 ? Strings.F("hud.colony.harvest", Format.PerSecond(p.HarvestRate, Res.Credits))
                                                      : Strings.T("hud.colony.no_harvester");
            });
        }

        /// <summary>
        /// Screen height (pixels from the bottom) of the top of the bottom sheet, or 0 when none is
        /// showing. Used by the scripted smoke run to check that orbital platforms are not hidden under it.
        /// </summary>
        public float SheetTopScreenY()
        {
            if (_sheetHost == null || _sheetHost.childCount == 0) return 0f;
            float top = _sheetHost.worldBound.yMin;
            if (float.IsNaN(top)) return 0f;
            return PanelToScreen(new UnityEngine.Vector2(0f, top)).y;
        }

        /// <summary>A disabled build option for a facility this world cannot take, with the reason.</summary>
        private void UnavailableOption(VisualElement sheet, FacilityType type)
        {
            string reason = type == FacilityType.Extractor
                ? Strings.F("hud.slot.no_extractor_orbital", Strings.FacilityWithArticle(FacilityType.Harvester))
                : Format.ErrorText(Err.NotAllowed);
            var option = Option(sheet, "build-" + type, FacilityIcon(type), Strings.F("hud.slot.option_unavailable", Strings.FacilityName(type)), 0, 0, 0, 0, reason, Strings.FacilityBlurb(type), "btn-ghost", () => { });
            option.SetEnabled(false);
        }
    }
}
