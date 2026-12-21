using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Handbook (v0.26.0): one page for players who want to read how the game works, opened
    /// from the Help card of the Settings overlay (v0.32.0; the Command tab before). It covers
    /// Settings, and closing it shows Settings again. It shares the overlay slot (Hud.Story) and scrolls, so it
    /// fits any screen at any text size. Its last section is the expedition log: every story card
    /// the player has reached, newest first, with the names worked out again when it is read.
    /// Each section is led by its icon (the resource icons, Info, Timer, the event mark); the
    /// page enters once per opening (Hud.Story, OverlayReveal).
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The "Open the Handbook" button ("help-open") on the Settings overlay's Help card.</summary>
        private void HandbookButton(VisualElement sheet)
        {
            var open = Btn(sheet, "help-open", Strings.T("hud.help.open"), "btn-small btn-primary", () =>
            {
                _helpOpen = true;
                _overlayOpening++;
                _app.StructureVersion++;
            });
            open.style.alignSelf = Align.FlexStart;
        }

        private void BuildHelp()
        {
            var bg = Add(_modalHost, "modal-bg");
            PadSafe(bg, 0f);
            var modal = Add(bg, "modal");
            modal.name = "handbook";
            var content = ModalScroll(modal);
            var head = Add(content, "row-left");
            head.pickingMode = PickingMode.Ignore;
            head.style.flexWrap = Wrap.NoWrap;
            OverlayIcon(head, IconId.Info, HelpTitleIcon);
            Text(head, Strings.T("hud.help.title"), "h1");
            Text(content, Strings.T("hud.help.intro"), "sub");

            HelpResource(content, Res.Credits, Strings.T("res.credits"), Strings.T("hud.help.credits"));
            HelpResource(content, Res.Ore, Strings.T("res.ore"), Strings.T("hud.help.ore"));
            HelpResource(content, Res.Alloy, Strings.T("res.alloy"), Strings.T("hud.help.alloy"));
            HelpResource(content, Res.Data, Strings.T("res.data"), Strings.T("hud.help.data"));
            HelpSection(content, IconId.Info, Strings.T("hud.help.tabs_title"), Strings.T("hud.help.tabs"));

            var away = HelpSection(content, IconId.Timer, Strings.T("hud.command.away"), Strings.F("hud.command.away_text", G.AccrualCapTicks() / 3600));
            Text(away, Strings.F("hud.command.relief", Format.Compact(G.Config.ReliefFloorCredits, 1)), "sub");

            HelpVerbs(content);   // v0.30.0

            var log = Add(content, "inner");
            log.name = "help-log";
            HelpHeading(log, IconId.Event, Strings.T("hud.help.log_title"));
            int entries = 0;
            for (int id = Story.LastCard; id >= Story.FirstCard; id--)
            {
                if (!G.IsStoryShown(id)) continue;
                string key = Story.BeatKey(id);
                var entry = Text(log, Strings.T(key + ".title"), "h2 help-entry");
                entry.style.marginTop = 12;
                Text(log, Strings.F(key + ".body", Story.BeatName(G, id)), "sub");
                entries++;
            }
            if (entries == 0) Text(log, Strings.T("hud.help.log_empty"), "sub");

            Btn(modal, "help-close", Strings.T("hud.common.close"), "btn-primary", CloseHandbook);
            OverlayReveal(modal, null, null);
        }

        /// <summary>Closes the Handbook (its Close button, the back gesture); Settings shows again if it was under it.</summary>
        private void CloseHandbook()
        {
            if (!_helpOpen) return;
            _helpOpen = false;
            _overlayClosedAt = Time.unscaledTime;
            _app.StructureVersion++;
        }

        /// <summary>
        /// Transients and Overdrive (v0.30.0), once either is unlocked where the verbs show (so the
        /// scripted Handbook shot is unchanged): how they work, the true odds of each kind and size,
        /// the sure first comet, and the Golden Derelict with how many catches are left to it.
        /// Odds lines carry the class "help-odds", the size line "help-tiers" (section "help-verbs").
        /// </summary>
        private void HelpVerbs(VisualElement content)
        {
            if (!VerbsShown || !(G.TransientsUnlocked || G.OverdriveUnlocked)) return;
            var section = HelpSection(content, IconId.Comet, Strings.T("hud.help.verbs_title"), Strings.F("hud.help.verbs", G.TransientStaySeconds()));
            section.name = "help-verbs";
            var odds = Text(section, Strings.T("hud.help.odds_title"), "h2 help-odds-title");
            odds.style.marginTop = 12;
            for (int k = (int)TransientKind.IceComet; k <= (int)TransientKind.Derelict; k++)
            {
                var kind = (TransientKind)k;
                Text(section, Strings.F("hud.help.odds", KindName(kind), PercentTenths(G.TransientOddsPermille(kind))), "sub help-odds");
            }
            int[] mult = G.Config.TransientTierMultiplier;
            int m2 = mult != null && mult.Length > 1 ? mult[1] : 3, m3 = mult != null && mult.Length > 2 ? mult[2] : 10;
            Text(section, Strings.F("hud.help.tiers", Format.Percent(G.TransientTierOddsPermille(1)), m2, Format.Percent(G.TransientTierOddsPermille(2)),
                                    m3, Format.Percent(G.TransientTierOddsPermille(3))), "sub help-tiers");
            if (G.State.Stats.TransientsCaught == 0) Text(section, Strings.T("hud.help.first_comet"), "sub");
            Text(section, Strings.T("hud.help.golden"), "sub");
            int toGolden = G.CatchesToGolden;
            if (toGolden > 0) Text(section, Strings.F(Strings.Plural("hud.help.golden_in", toGolden), toGolden), "sub good");
        }

        /// <summary>A permille as a percentage with one decimal: 420 reads "42.0%".</summary>
        private static string PercentTenths(int permille)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return Strings.F("fmt.percent", (permille / 10).ToString(inv) + "." + (permille % 10).ToString(inv));
        }

        /// <summary>Entries in the Handbook's expedition log as last built. Used by the scripted smoke run.</summary>
        public int HandbookLogEntries()
        {
            var log = _root.Q("help-log");
            return log == null ? 0 : log.Query(className: "help-entry").ToList().Count;
        }

        /// <summary>Panel units of the icons by the Handbook's title and its section headings.</summary>
        private const float HelpTitleIcon = 44f, HelpSectionIcon = 36f;

        private static VisualElement HelpSection(VisualElement parent, IconId icon, string title, string text)
        {
            var section = Add(parent, "inner");
            HelpHeading(section, icon, title);
            Text(section, text, "sub");
            return section;
        }

        /// <summary>A resource's section, its icon in the resource bar's own colour for it (white under high contrast).</summary>
        private static void HelpResource(VisualElement parent, Res res, string title, string text)
        {
            var section = Add(parent, "inner");
            Color tone = HelpResColor(res);
            HelpHeading(section, HudIcons.ForRes(res), title, tone, Color.Lerp(tone, Color.white, 0.45f));
            Text(section, text, "sub");
        }

        /// <summary>The resource colours of the resource bar (Hud.BuildResourceBar).</summary>
        private static Color HelpResColor(Res res)
        {
            switch (res)
            {
                case Res.Credits: return new Color(1f, 0.84f, 0.42f);
                case Res.Ore: return new Color(0.96f, 0.65f, 0.14f);
                case Res.Alloy: return new Color(0.55f, 0.75f, 1f);
                default: return new Color(0.21f, 0.82f, 0.78f);
            }
        }

        /// <summary>A section heading led by its icon; the heading wraps beside the icon at large text sizes.</summary>
        private static void HelpHeading(VisualElement section, IconId icon, string title, Color? a = null, Color? b = null)
        {
            var head = Add(section, "row-left");
            head.pickingMode = PickingMode.Ignore;
            head.style.flexWrap = Wrap.NoWrap;
            OverlayIcon(head, icon, HelpSectionIcon, a, b);
            var label = Text(head, title, "h2");
            label.style.flexShrink = 1;
            label.style.whiteSpace = WhiteSpace.Normal;
        }
    }
}
