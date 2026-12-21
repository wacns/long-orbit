using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// v0.31.0 "Climb past 10" on the HUD: the ladder bar, the ladder breakpoint announcements and
    /// Climb all.
    ///
    /// The ladder bar ("ladder-bar" on the facility sheet, "hauler-ladder-N" on the Fleet tab's
    /// hauler cards, class ladder-bar) replaces v0.29.1's ladder at the top of those cards, where it
    /// was drawn. Three rows: "Lv 17/25" beside "next at Lv 20: Mantle Drill" (or "Top of the
    /// ladder"), with Status markers also "3/5 tiers"; then one pip per level up to the ceiling
    /// (ladder-pip), in segments ending at each breakpoint (ladder-seg; a breakpoint pip has a gold
    /// edge, --bp), built (--done), paid for and waiting (--queued) or still to buy; then "To Lv 15:
    /// +46% ore, x2 ore cargo, x2 power draw" (Strings.LadderSegment) with v0.29.1's "for 380" (what every level to the
    /// breakpoint costs, kept current in place). Colour is never the only signal: the text rows give
    /// the level and the next breakpoint. The bar is decoration, with no tap target. The Upgrades
    /// view's rows show the same pips and the same next-breakpoint line.
    ///
    /// Audit 8: a level that lands while its sheet is open "clicks in": the bar's level number
    /// scales 1.0 to 1.15 and back in 0.15 s (none with Reduced motion); the settlement's one sound
    /// (GameApp.Announce, Sfx.LevelDone for a level) is its sound, so it is never heard twice.
    ///
    /// The facility sheet says before a buy would slow its colony: "Power would fall to 83% here:
    /// upgrade a Generator first" (hud.ladder.power_short, amber, following the quote in place).
    ///
    /// Ladder breakpoints (Lv 15, 20, 25 and the hauler's Lv 12): a name reached for the first time
    /// in this save gets the teal ladder banner (Hud.Banner, 4.2 s, 5 s at Larger text): "Core Tap", "Extractor on Ares
    /// II: +12% income" (the measured change in empire income, or the effect under 1%), joined into
    /// one banner when several land together ("Core Tap and 2 more breakpoints"). It brings
    /// Sfx.Ladder, a firm vibration and the income roll as it shows; a tap opens the facility (or the
    /// Fleet tab). A name seen before is one toast line for the batch (one facility's is its warm job
    /// line), with the sound at once. Calm mode: toasts only, with no stinger (the level's own chime).
    /// When the breakpoints left income lower (a world short of power) the banner's line says so in
    /// amber and a tap opens that world's Generator. The welcome-back summary lists the ones reached
    /// while away, and they count as seen once it closes.
    ///
    /// Climb all ("climb-all", at the top of the Colonies tab's Upgrades view and on the Fleet tab,
    /// once a producer is paid to Lv 10): one button that buys every next tier the empire can
    /// afford, cheapest first, and a Generator tier where those would leave a world short (Game.ClimbAll).
    /// </summary>
    public sealed partial class Hud
    {
        // ------------------------------------------------------------------ the bar

        /// <summary>The facility sheet's bar: the facility's ladder from the rules (Game.FacilityLadder).</summary>
        private VisualElement FacilityLadderBar(VisualElement parent, int colonyId, int slot, FacilityType type)
        {
            var l = G.FacilityLadder(colonyId, slot);
            var bar = LadderBar(parent, l, type, false, "ladder-bar", "f:" + colonyId + ":" + slot);
            BuildFacilityLadderCost(LadderSegmentRow(bar), colonyId, slot, _buyAmount);   // Hud.Upgrades: "for 380", in place
            return bar;
        }

        /// <summary>A hauler card's bar ("hauler-ladder-N"): 12 pips in three segments of 4 by default.</summary>
        private VisualElement HaulerLadderBar(VisualElement parent, int shipId, int haulerNumber)
        {
            var l = G.HaulerLadder(shipId);
            var bar = LadderBar(parent, l, FacilityType.None, true, "hauler-ladder-" + haulerNumber, null);
            BuildHaulerLadderCost(LadderSegmentRow(bar), shipId, _buyAmount);
            return bar;
        }

        /// <summary>The bar's last row (the segment line), where the cost to the breakpoint goes; the bar itself when it has none.</summary>
        private static VisualElement LadderSegmentRow(VisualElement bar)
        {
            var row = bar.Q(className: "ladder-bar-foot");
            return row ?? bar;
        }

        /// <summary>
        /// The bar's three rows for a ladder. <paramref name="type"/> is the facility type
        /// (FacilityType.None with <paramref name="hauler"/>). <paramref name="clickKey"/> names the
        /// facility for the click-in (null: none, the hauler cards).
        /// </summary>
        private VisualElement LadderBar(VisualElement parent, Game.Ladder l, FacilityType type, bool hauler, string name, string clickKey)
        {
            var bar = Add(parent, "ladder-bar");
            bar.name = name;
            bar.pickingMode = PickingMode.Ignore;

            var head = Add(bar, "ladder-bar-head");
            head.pickingMode = PickingMode.Ignore;
            var level = Text(head, Strings.F("hud.ladder.level_of", l.Level, l.MaxLevel), "ladder-level-of");
            level.name = name + "-level";
            string next = LadderTextRow(l);
            if (!string.IsNullOrEmpty(next)) Text(head, next, "ladder-next");
            if (Settings.StatusMarkers && l.BreakpointsTotal > 0)
                Text(head, Strings.F("hud.ladder.tiers", l.BreakpointsReached, l.BreakpointsTotal), "ladder-tiers");

            LadderPips(bar, l, type, hauler);

            if (l.NextBreakpoint > 0)
            {
                var foot = Add(bar, "ladder-bar-foot");
                foot.pickingMode = PickingMode.Ignore;
                Text(foot, LadderSegmentText(l, type, hauler), "ladder-segment");
            }
            if (clickKey != null) ClickInIfLanded(clickKey, l.Level, level);
            return bar;
        }

        /// <summary>
        /// The bar's text row, also read by the scripted smoke run (FacilityBreakpointText): "Building
        /// Core Tap" while a breakpoint is paid for and not yet finished (it keeps its name for the hour
        /// it builds), else "next at Lv 20: Mantle Drill", "Top of the ladder" once every level is paid
        /// for, or "" for a kind with no breakpoints below its ceiling (a Depot).
        /// </summary>
        private static string LadderTextRow(Game.Ladder l)
        {
            if (l.BuildingBreakpoint > 0) return Strings.F("hud.ladder.building", l.BuildingName ?? "");
            if (l.NextBreakpoint > 0) return Strings.F("hud.ladder.next", l.NextBreakpoint, l.NextName ?? "");
            if (l.MaxLevel > 0 && l.Paid >= l.MaxLevel) return Strings.T("hud.ladder.top");
            return "";
        }

        /// <summary>
        /// "To Lv 15: +120% ore, x2 ore cargo, x2 power draw" (a hauler: "To Lv 12: +117% cargo"): the
        /// gain from the level paid for to the next breakpoint in the facility's own output, said once,
        /// and what else the breakpoint changes (Strings.LadderSegment).
        /// </summary>
        private string LadderSegmentText(Game.Ladder l, FacilityType type, bool hauler)
        {
            int gain = l.SegmentGainPercent;
            if (gain <= 0) gain = hauler ? G.HaulerGainPercent(l.Paid, l.NextBreakpoint) : G.FacilityGainPercent(type, l.Paid, l.NextBreakpoint);
            return hauler ? Strings.HaulerLadderSegment(l.NextBreakpoint, gain) : Strings.LadderSegment(type, l.NextBreakpoint, gain);
        }

        /// <summary>
        /// One pip per level up to the ceiling, in segments that end at each breakpoint (the rest after
        /// the last one in a segment of its own): built, paid for and waiting, or still to buy; a
        /// breakpoint pip has a gold edge.
        /// </summary>
        private void LadderPips(VisualElement parent, Game.Ladder l, FacilityType type, bool hauler)
        {
            var track = Add(parent, "ladder-track");
            track.pickingMode = PickingMode.Ignore;
            VisualElement seg = null;
            for (int level = 1; level <= l.MaxLevel; level++)
            {
                if (seg == null)
                {
                    seg = Add(track, "ladder-seg");
                    seg.pickingMode = PickingMode.Ignore;
                }
                bool bp = hauler ? G.IsHaulerBreakpoint(level) : G.IsFacilityBreakpoint(type, level);
                string classes = "ladder-pip" + (level <= l.Level ? " ladder-pip--done" : level <= l.Paid ? " ladder-pip--queued" : "") + (bp ? " ladder-pip--bp" : "");
                var pip = Add(seg, classes);
                pip.pickingMode = PickingMode.Ignore;
                // A segment is as wide as its pips, so every pip of the bar has the same width.
                seg.style.flexGrow = seg.childCount;
                if (bp) seg = null;   // a breakpoint ends its segment
            }
        }

        // ------------------------------------------------------------------ audit 8: the click-in

        /// <summary>The facility whose bar was drawn last ("f:colony:slot") and the level it showed: a higher level on the same one is a level that landed with its sheet open.</summary>
        private string _clickInBar;
        private int _clickInLevel = -1, _clickInBuild = -1;
        private const float ClickInSeconds = 0.15f, ClickInScale = 1.15f;

        /// <summary>Levels that clicked in on an open sheet (counted with Reduced motion off, also in the scripted run, which draws nothing moving). Used by the scripted smoke run.</summary>
        public int ClickInCount { get; private set; }

        /// <summary>
        /// When the bar drawn now is the one drawn last and its level rose, the level number clicks
        /// in: scale 1.0 to 1.15 and back over 0.15 s, by a per-frame callback of this build. None
        /// with Reduced motion; counted but not drawn in the scripted run.
        /// </summary>
        private void ClickInIfLanded(string bar, int level, Label label)
        {
            // Only a sheet that was open on the rebuild just before: a sheet opened again later never clicks in.
            bool landed = bar == _clickInBar && _clickInLevel >= 0 && level > _clickInLevel && _clickInBuild == _rebuilds - 1;
            _clickInBar = bar;
            _clickInLevel = level;
            _clickInBuild = _rebuilds;
            if (!landed || Settings.ReducedMotion) return;
            ClickInCount++;
            if (Still) return;
            float start = Time.unscaledTime;
            bool done = false;
            _live.Add(() =>
            {
                if (done) return;
                float u = (Time.unscaledTime - start) / ClickInSeconds;
                if (u >= 1f || label.panel == null)
                {
                    done = true;
                    label.style.scale = StyleKeyword.Null;
                    return;
                }
                float s = 1f + (ClickInScale - 1f) * (u < 0.5f ? u * 2f : (1f - u) * 2f);
                label.style.scale = new Scale(new Vector2(s, s));
            });
        }

        /// <summary>
        /// True when every quick ladder level of a report landed on the facility whose sheet is open
        /// (its bar was drawn by the latest rebuild): its level clicks in there, so no toast is needed
        /// (GameApp.Announce). False for an empty list.
        /// </summary>
        public bool QuickLevelsAllOnOpenSheet(IList<BreakpointNotice> sites)
        {
            if (sites == null || sites.Count == 0 || _clickInBar == null || _clickInBuild != _rebuilds) return false;
            foreach (var n in sites)
                if (n == null || _clickInBar != "f:" + n.ColonyId + ":" + n.Slot) return false;
            return true;
        }

        // ------------------------------------------------------------------ the power warning

        /// <summary>
        /// Under the facility's buy button: "Power would fall to 83% here: upgrade a Generator first"
        /// while the quote shown would bring the colony's power under 100% (Game.PowerAfterPermille)
        /// and lower than it is with the levels already paid for, so the line appears only when this
        /// buy is what slows the colony (never on a Generator, which only adds power), in amber,
        /// following the quote in place. The button stays enabled: the player decides.
        /// </summary>
        private void PowerShortLine(VisualElement sheet, int colonyId, int slot, Func<int> targetLevel)
        {
            var line = Text(sheet, "", "sub warn power-short");
            line.name = "power-short";
            line.style.display = DisplayStyle.None;
            var c = G.FindColony(colonyId);
            var f = c != null ? G.FindFacility(c, slot) : null;
            if (f == null || f.Type == FacilityType.Generator) return;
            int shownPermille = int.MinValue;
            Action update = () =>
            {
                int target = targetLevel();
                int permille = target > 0 ? PowerDropPermille(colonyId, slot, target) : 1000;
                if (permille >= 1000) permille = 1000;
                if (permille == shownPermille) return;
                shownPermille = permille;
                bool show = permille < 1000;
                if (show) line.text = Strings.F("hud.ladder.power_short", Math.Max(0, permille) / 10);
                var display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (line.style.display != display) line.style.display = display;
            };
            update();
            _live.Add(update);
        }

        /// <summary>
        /// The colony's power with this facility at <paramref name="target"/>, when that is under 100%
        /// and lower than with the levels already paid for (this buy is what slows the colony); 1000
        /// otherwise. Also the Upgrades view's chip (hud.upgrades.power_short).
        /// </summary>
        private int PowerDropPermille(int colonyId, int slot, int target)
        {
            int after = G.PowerAfterPermille(colonyId, slot, target);
            if (after >= 1000) return 1000;
            int now = G.PowerAfterPermille(colonyId, slot, G.FacilityLevelPaid(colonyId, slot));
            return after < Math.Min(1000, now) ? after : 1000;
        }

        // ------------------------------------------------------------------ ladder breakpoints announced

        /// <summary>Ladder banners and toasts so far (v0.31.0). Used by the scripted smoke run.</summary>
        public int LadderBannersQueued { get; private set; }
        public int LadderToasts { get; private set; }

        /// <summary>Ladder breakpoints reached (GameApp.Announce, or the hauler's Lv 12 bought here): see the class summary.</summary>
        public void LadderAnnounce(IList<BreakpointNotice> notices)
        {
            LadderAnnounce(notices, true);
        }

        /// <summary>
        /// As <see cref="LadderAnnounce(IList{BreakpointNotice})"/>; with <paramref name="withSound"/>
        /// false (a golden catch landed with it, v0.30.0, and its sound is the one) no Sfx.Ladder.
        /// Returns true when a ladder banner was queued.
        /// </summary>
        public bool LadderAnnounce(IList<BreakpointNotice> notices, bool withSound)
        {
            if (notices == null || notices.Count == 0 || G == null) return false;
            var fresh = new List<BreakpointNotice>();
            var seen = new List<BreakpointNotice>();
            foreach (var n in notices)
            {
                if (n == null) continue;
                // Calm mode: toasts only. A name new to this save gets the banner, and is then seen.
                if (!Settings.CalmMode && !G.LadderSeen(n.Type, n.Level)) fresh.Add(n);
                else seen.Add(n);
            }
            if (fresh.Count > 0)
            {
                // The measured income change: the readout's figure before this settlement, the rules' after it.
                long before = StripIncomePerSecond >= 0 ? StripIncomePerSecond : _incomeShownLastFrame;
                long after = IncomeView.CreditsPerSecond(G);
                var entry = new BannerEntry { Kind = BannerKind.Ladder, Sound = withSound, IncomeBefore = before, IncomeAfter = after };
                entry.Notices.AddRange(fresh);
                var first = fresh[0];
                entry.OnTapped = () => OpenNotice(first);
                QueueKind(entry);   // Hud.Banner: joins a ladder banner up or waiting
                LadderBannersQueued++;
                foreach (var n in fresh) G.MarkLadderSeen(n.Type, n.Level);
                _app.Save();
            }
            if (seen.Count > 0)
            {
                Toast(SeenToast(seen));
                LadderToasts++;
                // No banner to bring it: the stinger now. Calm mode is toasts only, with no stinger: the
                // report's sound is then the level's own chime.
                if (fresh.Count == 0 && withSound)
                {
                    AudioDirector.Fx(Settings.CalmMode ? Sfx.LevelDone : Sfx.Ladder);
                    NoteActionSound();
                }
            }
            return fresh.Count > 0;
        }

        /// <summary>
        /// The toast for breakpoint names already celebrated (and every one in Calm mode): one facility's
        /// is its warm job line, which says what it did ("Core Tap! More ore on Kepra, and its haulers
        /// carry x2"); a hauler's is "Titan Hull on Kepra"; several are "3 breakpoints reached".
        /// </summary>
        private string SeenToast(List<BreakpointNotice> seen)
        {
            if (seen.Count > 1) return Strings.F("hud.ladder.toast_many", seen.Count);
            var n = seen[0];
            if (n.Type == FacilityType.None) return Strings.F("hud.ladder.toast", NoticeName(n), NoticeWhere(n, false));
            return Strings.BreakpointReached(n.Type, n.Level, NoticeWhere(n, false));
        }

        /// <summary>What a ladder banner brings as it shows: Sfx.Ladder and a firm vibration (once per settlement or buy) and the income roll.</summary>
        private void LadderMoment(BannerEntry entry)
        {
            if (entry.Sound)
            {
                // A banner that warns of a power shortfall (LadderBannerWords) is no celebration: the level's own chime.
                AudioDirector.Fx(entry.Warn ? Sfx.LevelDone : Sfx.Ladder);
                if (!entry.Warn) Haptics.Strong();
                NoteActionSound();
            }
            StartIncomeRoll(entry.IncomeBefore);   // Hud.Next
        }

        /// <summary>
        /// A ladder banner's title and line from its notices: the first one's name, or "Core Tap and 2
        /// more breakpoints"; "Extractor on Ares II: +12% income" when the measured change is 1% or
        /// more, else the effect ("Generator on Ares II: x1.5 power"). The world is cut to 14
        /// characters (Strings.ShortName), so the line fits a portrait banner.
        /// </summary>
        private void LadderBannerWords(BannerEntry entry)
        {
            if (entry.Notices.Count == 0) return;
            var n = entry.Notices[0];
            string name = NoticeName(n);
            entry.Title = entry.Notices.Count > 1 ? Strings.F("hud.banner.ladder_more", name, entry.Notices.Count - 1) : name;
            long gain = entry.IncomeBefore > 0 && entry.IncomeAfter > entry.IncomeBefore ? (entry.IncomeAfter - entry.IncomeBefore) * 100 / entry.IncomeBefore : 0;
            string who = NoticeWho(n), where = NoticeWhere(n, true);
            // Income fell with it (the doubled draw left the world short of power): say so in amber, and
            // a tap goes to that world's Generator instead of celebrating.
            var shortColony = n.Type != FacilityType.None && entry.IncomeBefore > 0 && entry.IncomeAfter < entry.IncomeBefore ? ShortColonyOf(entry) : null;
            entry.Warn = shortColony != null;
            if (shortColony != null)
            {
                var c = shortColony;
                entry.Sub = Strings.F("hud.banner.ladder_power", Strings.FacilityName(FindNotice(entry, c.Id).Type), Strings.ShortName(G.BodyName(c.BodyId)));
                int generator = GeneratorSlot(c);
                if (generator >= 0) entry.OnTapped = () => OpenNotice(new BreakpointNotice { ColonyId = c.Id, Slot = generator, Type = FacilityType.Generator, Level = 0 });
                return;
            }
            entry.Sub = gain >= 1 ? Strings.F("hud.banner.ladder_gain", who, where, gain)
                                  : Strings.F("hud.banner.ladder_effect", who, where, n.Type == FacilityType.None ? Strings.HaulerBreakpointEffect() : Strings.BreakpointEffect(n.Type, n.Level));
        }

        /// <summary>The first colony among a ladder banner's notices that is short of power now; null when none is.</summary>
        private Colony ShortColonyOf(BannerEntry entry)
        {
            foreach (var n in entry.Notices)
            {
                if (n == null || n.Type == FacilityType.None) continue;
                var cp = G.Plan != null ? G.Plan.FindColony(n.ColonyId) : null;
                if (cp != null && cp.PowerPermille < 1000) return G.FindColony(n.ColonyId);
            }
            return null;
        }

        private static BreakpointNotice FindNotice(BannerEntry entry, int colonyId)
        {
            foreach (var n in entry.Notices) if (n != null && n.ColonyId == colonyId) return n;
            return entry.Notices[0];
        }

        /// <summary>The slot of a colony's first finished Generator; -1 when it has none.</summary>
        private static int GeneratorSlot(Colony c)
        {
            foreach (var f in c.Facilities) if (f.Type == FacilityType.Generator && f.Level > 0) return f.Slot;
            return -1;
        }

        /// <summary>The breakpoint's name ("Core Tap", "Titan Hull").</summary>
        private static string NoticeName(BreakpointNotice n)
        {
            return n.Type == FacilityType.None ? Strings.HaulerBreakpointName(n.Level) : Strings.BreakpointName(n.Type, n.Level);
        }

        /// <summary>What reached it: the facility's kind, or "Hauler 2".</summary>
        private string NoticeWho(BreakpointNotice n)
        {
            return n.Type == FacilityType.None ? Strings.F("hud.fleet.hauler", HaulerNumberOf(n.Slot)) : Strings.FacilityName(n.Type);
        }

        /// <summary>Where: the facility's world, or the hauler's pick-up (the station without a route); cut to 14 characters when <paramref name="shortName"/>.</summary>
        private string NoticeWhere(BreakpointNotice n, bool shortName)
        {
            string where;
            if (n.Type == FacilityType.None)
            {
                // Without a route the hauler is at the station (never "Hauler 2 on Hauler 2").
                var route = G.FindRouteByShip(n.Slot);
                where = G.LocName(route != null ? route.FromLoc : 0);
            }
            else
            {
                var c = G.FindColony(n.ColonyId);
                where = c != null ? G.BodyName(c.BodyId) : "";
            }
            return shortName ? Strings.ShortName(where) : where;
        }

        /// <summary>A hauler's number on the Fleet tab (1 for the first hauler); 0 when it is not one.</summary>
        private int HaulerNumberOf(int shipId)
        {
            int number = 0;
            foreach (var s in G.State.Ships)
            {
                if (s.Role != ShipRole.Hauler) continue;
                number++;
                if (s.Id == shipId) return number;
            }
            return 0;
        }

        /// <summary>A tap on a ladder banner: the facility's sheet (the Next strip's path for an Upgrade goal), or the Fleet tab for a hauler.</summary>
        private void OpenNotice(BreakpointNotice n)
        {
            if (n.Type == FacilityType.None) { _app.SetTab(Tab.Fleet); return; }
            var c = G.FindColony(n.ColonyId);
            if (c == null) return;
            int system = WorldGenerator.SystemOf(c.BodyId);
            if (!G.IsSystemUnlocked(system)) return;
            if (_app.GalaxyOpen || system != _app.ViewSystem) _app.OpenSystem(system);
            _app.FocusBody(c.BodyId);
            _app.SelectSlot(n.Slot);
        }

        /// <summary>
        /// The welcome-back summary's line on the ladder breakpoints reached while away: "Breakpoints
        /// while you were away: Mantle Drill on Ares II, Core Tap on Kepra and 2 more breakpoints".
        /// </summary>
        private void AwayBreakpoints(VisualElement modal, SettleReport report)
        {
            if (report == null || report.LadderBreakpoints == null || report.LadderBreakpoints.Count == 0) return;
            var parts = new List<string>(2);
            for (int i = 0; i < report.LadderBreakpoints.Count && parts.Count < 2; i++)
            {
                var n = report.LadderBreakpoints[i];
                if (n != null) parts.Add(Strings.F("hud.ladder.toast", NoticeName(n), NoticeWhere(n, true)));
            }
            if (parts.Count == 0) return;
            string list = string.Join(Strings.T("hud.collect.join"), parts);
            int more = report.LadderBreakpoints.Count - parts.Count;
            if (more > 0) list = Strings.F("hud.banner.ladder_more", list, more);
            var line = Text(modal, Strings.F("hud.away.breakpoints", list), "sub good");
            line.name = "away-breakpoints";
        }

        /// <summary>The welcome-back summary closed: the ladder breakpoints it listed count as celebrated (no banner follows them).</summary>
        private void MarkAwayBreakpointsSeen(SettleReport report)
        {
            if (report == null || report.LadderBreakpoints == null || G == null) return;
            foreach (var n in report.LadderBreakpoints)
                if (n != null) G.MarkLadderSeen(n.Type, n.Level);
        }

        // ------------------------------------------------------------------ Climb all

        /// <summary>Tiers the last Climb all bought (also in its toast). Used by the scripted smoke run.</summary>
        public int LastClimbTiers { get; private set; }

        /// <summary>
        /// "Climb all: 7 tiers, 48M cr + 3.2K alloy" (Game.QuoteClimbAll: the alloy it spends is named
        /// too), enabled while it has a tier to buy, the title and price kept current in place. A press
        /// buys them (one command) with the reward sound and says "7 tiers bought!". It is built only
        /// once the climb past 10 has begun (Game.ClimbAllOpen: a producer paid to Lv 10), so the
        /// opening never shows it. With nothing affordable it reads "Climb all: next tier at 380 cr",
        /// greyed out with the reason under it. The quote is taken again at most twice a second
        /// (every frame in the scripted run).
        /// </summary>
        private void ClimbAllButton(VisualElement parent)
        {
            if (!G.ClimbAllOpen()) return;
            var q = G.QuoteClimbAll();
            if (q.Tiers <= 0 && q.CheapestCredits <= 0 && q.CheapestAlloy <= 0) return;   // every ladder climbed
            var button = Btn(parent, "climb-all", ClimbTitle(q), "btn-amber climb-all", ClimbAll);
            button.SetEnabled(q.Tiers > 0);
            var shown = q;
            ReasonLine(parent, () => shown.Tiers > 0 ? "" : NeedText(shown.CheapestCredits, shown.CheapestAlloy, 0)).name = "climb-all-reason";
            bool first = true;
            float next = 0f;
            _live.Add(() =>
            {
                float t = Time.unscaledTime;
                if (!first && !Still && t < next) return;
                next = t + ClimbQuoteSeconds;
                var now = first ? q : G.QuoteClimbAll();
                if (first || now.Tiers != shown.Tiers || now.Credits != shown.Credits || now.Alloy != shown.Alloy || now.CheapestCredits != shown.CheapestCredits)
                {
                    shown = now;
                    string title = ClimbTitle(now);
                    if (button.text != title) button.text = title;
                }
                first = false;
                SetEnabledLive(button, now.Tiers > 0);
            });
        }

        /// <summary>How often Climb all's quote is taken again (it walks every facility and hauler).</summary>
        private const float ClimbQuoteSeconds = 0.5f;

        private string ClimbTitle(Game.ClimbQuote q)
        {
            if (q.Tiers <= 0) return Strings.F("hud.climb.waiting", Cost(q.CheapestCredits, q.CheapestAlloy, 0));
            string cost = Cost(q.Credits, q.Alloy, 0);
            return q.Tiers == 1 ? Strings.F("hud.climb.button_one", cost) : Strings.F("hud.climb.button", q.Tiers, cost);
        }

        /// <summary>
        /// Climb all's press (also the Next strip's Climb all goal): buys every affordable next tier,
        /// then says how many the command bought (counted after its own settlement). A hauler that
        /// reached a breakpoint gets what a buy from its card gets: Titan Hull (Lv 12) the ladder
        /// announcement (banner the first time, marked seen), Lv 4 and 8 the breakpoint banner.
        /// </summary>
        private void ClimbAll()
        {
            var before = new Dictionary<int, int>();
            foreach (var s in G.State.Ships) if (s.Role == ShipRole.Hauler) before[s.Id] = s.Level;
            int tiers;
            var err = G.ClimbAll(Now, out tiers);
            if (!_app.Run(err, Sfx.Reward)) return;
            LastClimbTiers = tiers;
            Toast(tiers == 1 ? Strings.T("hud.climb.done_one") : Strings.F("hud.climb.done", tiers));
            if (!Still && !Settings.CalmMode) HudMotion.Flare(_resbar, HudSkin.Gold);
            var titan = new List<BreakpointNotice>();
            foreach (var s in G.State.Ships)
            {
                int was;
                if (s.Role != ShipRole.Hauler || !before.TryGetValue(s.Id, out was) || s.Level <= was) continue;
                if (was < HaulerLadderLevel && s.Level >= HaulerLadderLevel)
                    titan.Add(new BreakpointNotice { ColonyId = -1, Slot = s.Id, Type = FacilityType.None, Level = HaulerLadderLevel });
                else
                    for (int level = was + 1; level <= s.Level; level++)
                        if (G.IsHaulerBreakpoint(level) && level < HaulerLadderLevel) { HaulerBreakpointBanner(level, HaulerNumberOf(s.Id), false); break; }
            }
            // The press's reward sound is the sound: the ladder banner brings none of its own.
            if (titan.Count > 0) LadderAnnounce(titan, false);
        }

        // ------------------------------------------------------------------ Expansions

        /// <summary>
        /// The toast of an Expansion that just finished, with the measured change in income (v0.31.0
        /// review: +4% is a small step, so the toast says what it added, "Expansion 2 complete: every
        /// sale +4%, income +4.8M/h"): the readout's figure before the settlement against the rules'
        /// after it. Any other line, or no measurable gain, comes back as it was.
        /// </summary>
        public string WithExpansionGain(string line)
        {
            if (G == null || G.State.ExpansionsDone <= 0) return line;
            int percent = G.Config.ExpansionPermille / 10;
            if (line != Strings.F("job.expansion_done", G.State.ExpansionsDone, percent)) return line;
            long before = StripIncomePerSecond >= 0 ? StripIncomePerSecond : _incomeShownLastFrame;
            long after = IncomeView.CreditsPerSecond(G);
            if (before <= 0 || after <= before) return line;
            return Strings.F("job.expansion_done_gain", G.State.ExpansionsDone, percent, Format.Compact(checked((after - before) * 3600), Units.Credits));
        }

        // ------------------------------------------------------------------ hooks (also read by the scripted smoke run)

        /// <summary>Elements with a class under a named element (pips of a bar: "ladder-pip", "ladder-pip--done"); 0 when it is not there.</summary>
        public int CountIn(string name, string className)
        {
            var e = _root.Q(name);
            if (e == null) return 0;
            int n = 0;
            e.Query(className: className).ForEach(x => n++);
            return n;
        }
    }
}
