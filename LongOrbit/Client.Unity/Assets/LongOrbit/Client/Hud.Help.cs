using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Handbook (v0.26.0): one page for players who want to read how the game works, opened
    /// from the top of the Command tab. It shares the overlay slot (Hud.Story) and scrolls, so it
    /// fits any screen at any text size. Its last section is the expedition log: every story card
    /// the player has reached, newest first, with the names worked out again when it is read.
    /// Each section is led by its icon (the resource icons, Info, Timer, the event mark); the
    /// page enters once per opening (Hud.Story, OverlayReveal).
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>The "Open the Handbook" button under the Command tab's intro line.</summary>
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

            HelpSection(content, HudIcons.ForRes(Res.Credits), Strings.T("res.credits"), Strings.T("hud.help.credits"));
            HelpSection(content, HudIcons.ForRes(Res.Ore), Strings.T("res.ore"), Strings.T("hud.help.ore"));
            HelpSection(content, HudIcons.ForRes(Res.Alloy), Strings.T("res.alloy"), Strings.T("hud.help.alloy"));
            HelpSection(content, HudIcons.ForRes(Res.Data), Strings.T("res.data"), Strings.T("hud.help.data"));
            HelpSection(content, IconId.Info, Strings.T("hud.help.tabs_title"), Strings.T("hud.help.tabs"));

            var away = HelpSection(content, IconId.Timer, Strings.T("hud.command.away"), Strings.F("hud.command.away_text", G.AccrualCapTicks() / 3600));
            Text(away, Strings.F("hud.command.relief", G.Config.ReliefFloorCredits), "sub");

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

            Btn(modal, "help-close", Strings.T("hud.common.close"), "btn-primary", () =>
            {
                _helpOpen = false;
                _overlayClosedAt = Time.unscaledTime;
                _app.StructureVersion++;
            });
            OverlayReveal(modal, null, null);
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

        /// <summary>A section heading led by its icon; the heading wraps beside the icon at large text sizes.</summary>
        private static void HelpHeading(VisualElement section, IconId icon, string title)
        {
            var head = Add(section, "row-left");
            head.pickingMode = PickingMode.Ignore;
            head.style.flexWrap = Wrap.NoWrap;
            OverlayIcon(head, icon, HelpSectionIcon);
            var label = Text(head, title, "h2");
            label.style.flexShrink = 1;
            label.style.whiteSpace = WhiteSpace.Normal;
        }
    }
}
