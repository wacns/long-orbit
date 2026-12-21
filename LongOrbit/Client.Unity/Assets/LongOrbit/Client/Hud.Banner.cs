using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The banners under the resource bar: one slot, one banner at a time, fed by one queue. The
    /// queue keeps its order by kind (build plan): catches first (v0.30.0), then breakpoints, then
    /// milestones; within a kind, first in, first out. A banner already up is never interrupted.
    ///
    /// The milestone banner (v0.28.0, element "milestone-banner"): a reached milestone is a
    /// full-width gold banner with the reward icon, the milestone's name and its reward chips,
    /// instead of a toast line. Milestones reached together share one banner ("Contractor and 2
    /// more", their rewards added up), and milestones that arrive while it is up join it. It stays
    /// about four seconds, or until tapped; a tap opens the Command tab, where the rewards are
    /// claimed.
    ///
    /// The breakpoint banner (v0.29.1, element "breakpoint-banner"): a facility or hauler reaching
    /// a breakpoint is a moment, not a toast. Teal and gold, with a star, the breakpoint's name in
    /// capitals and what it doubles ("TWIN DRILLS: x2 ore, x2 cargo"), and where ("On Kepra",
    /// "Hauler 2"). About three seconds, or until tapped (a tap closes it). One banner per
    /// breakpoint; past three waiting, the rest join the last one, counted on its second line
    /// ("On Kepra, 2 more breakpoints"). The moment comes with the banner, not before it: when a
    /// breakpoint banner shows, its sound plays (Sfx.Breakpoint; in Calm mode the reward sound at
    /// half volume), the HUD flashes once (a pale full-screen wash fading from 0.35 to 0 in 0.4 s;
    /// none in Calm mode or with Reduced motion) and the income roll under Credits starts from the
    /// rate the readout showed when the breakpoint was reached (Hud.Next). So a banner waiting
    /// behind a milestone banner or an overlay is not announced early, and flashes are at least a
    /// banner's length apart.
    ///
    /// GameApp.Announce calls BreakpointBanner before MilestoneBanner, so in a settlement with
    /// both the breakpoint shows first. Everything waits while an overlay covers the HUD, and a
    /// banner already up keeps its time there. The next banner shows only once the previous one
    /// has faded out of the slot, so the top area never holds two. With Reduced motion, Calm mode
    /// (breakpoints) or in the scripted run a banner appears and goes without moving; otherwise it
    /// rises in (HudMotion.Enter) and fades out.
    ///
    /// v0.30.0: other banners (a Golden Derelict) queue through <see cref="QueueBanner(string, string, string)"/>
    /// ("verb-banner", with the milestone banner's look and an extra class such as "banner--golden").
    /// They show for the milestone banner's time, a tap closes them, and milestones never join one.
    ///
    /// v0.31.0: one typed queue (build plan), kinds in this order: Catch (the queued banners above),
    /// Breakpoint (Lv 5 and 10, as in v0.29.1), Ladder ("ladder-banner", class banner-ladder: Lv 15,
    /// 20 and 25 and the hauler's Lv 12, 4.2 s or 5 s at Larger text, Hud.Ladder), Milestones (4.2 s), Era ("era-banner",
    /// class banner-era, 6 s, Hud.Era) and Sector ("sector-banner", class banner-sector: deep-space
    /// trade, audit 7). An arrival of the same kind joins the banner of its kind, waiting or up:
    /// ladder notices add up ("World Engine and 3 more breakpoints"), a later era or sector replaces
    /// the earlier one. Ladder, era and sector banners use the banner slot's element (BannerShown).
    /// </summary>
    public sealed partial class Hud
    {
        private const float BannerSeconds = 4.2f;
        private const float BreakpointBannerSeconds = 3f;
        private const float BannerFadeSeconds = 0.3f;
        /// <summary>A banner that should have faded out of the slot by now is removed by force.</summary>
        private const float BannerLeaveLimitSeconds = 1f;
        /// <summary>At most this many breakpoint banners wait; later ones join the last.</summary>
        private const int BreakpointBannersWaiting = 3;
        private const float BreakpointFlashOpacity = 0.35f, BreakpointFlashSeconds = 0.4f;

        /// <summary>The breakpoint banner's frame (the teal of its USS border) and surface (a deep teal under the gold title).</summary>
        private static readonly Color BreakpointFrameTint = new Color(0.43f, 0.91f, 0.84f, 0.85f);
        private static readonly Color BreakpointSheen = new Color32(10, 44, 54, 240);
        /// <summary>The star's accent: a deep teal cut into the gold body.</summary>
        private static readonly Color BreakpointIconAccent = new Color32(14, 82, 92, 255);

        /// <summary>What a banner is, in queue order (build plan): catches, breakpoints (Lv 5 and 10), ladder breakpoints, milestones, eras, sectors.</summary>
        public enum BannerKind { Catch = 0, Breakpoint = 1, Ladder = 2, Milestones = 3, Era = 4, Sector = 5 }

        /// <summary>
        /// A ladder banner's time on screen (v0.31.0): a milestone's 4.2 s (its line can run to two
        /// lines), 5 s at the Larger text size. The era banner, once per save, stays 6 s.
        /// </summary>
        private const float LadderBannerSeconds = 4.2f, LadderBannerSecondsLarger = 5f, EraBannerSeconds = 6f;

        private static float LadderSeconds { get { return Settings.TextSize == TextSize.Larger ? LadderBannerSecondsLarger : LadderBannerSeconds; } }

        /// <summary>One waiting banner: a milestone group, one breakpoint (with the ones joined to it), a queued banner, ladder notices, an era or a sector.</summary>
        private sealed class BannerEntry
        {
            public BannerKind Kind;
            /// <summary>A milestone group (kept for the code that reads it; the kind says it).</summary>
            public bool Milestone { get { return Kind == BannerKind.Milestones; } }
            public readonly List<int> Ids = new List<int>();
            public string Title, Sub;
            /// <summary>Breakpoints joined to this one.</summary>
            public int More;
            /// <summary>A breakpoint: plays the breakpoint sound when it shows (one per settlement or buy).</summary>
            public bool Sound;
            /// <summary>A breakpoint: the income readout when it was reached, where the roll starts.</summary>
            public long IncomeBefore;
            /// <summary>A ladder banner (v0.31.0): the income measured after the settlement that reached it (the banner's gain).</summary>
            public long IncomeAfter;
            /// <summary>A queued banner (v0.30.0, QueueBanner): neither a milestone nor a breakpoint.</summary>
            public bool Queued;
            /// <summary>A ladder, era or sector entry on screen that was joined since it was drawn: drawn again on the next frame.</summary>
            public bool Joined;
            /// <summary>A queued banner's extra class ("banner--golden"), or null.</summary>
            public string Css;
            /// <summary>Where it stands in the queue: the kind's number.</summary>
            public int Order { get { return (int)Kind; } }
            /// <summary>A ladder banner's notices (v0.31.0), the first names it.</summary>
            public readonly List<BreakpointNotice> Notices = new List<BreakpointNotice>();
            /// <summary>An era banner's era (v0.31.0).</summary>
            public int Era;
            /// <summary>A ladder banner whose line warns (power short after the breakpoints): its line in amber.</summary>
            public bool Warn;
            /// <summary>Called when it shows, when it is tapped (then it closes) and when it ends by itself; any may be null.</summary>
            public Action OnShown, OnTapped, OnExpired;

            /// <summary>The second line: the place, and the breakpoints joined to it ("On Kepra, 2 more breakpoints"); never in the title, which stays one line.</summary>
            public string ShownSub
            {
                get
                {
                    if (More <= 0) return Sub;
                    string more = More == 1 ? Strings.T("hud.banner.breakpoint_more_one") : Strings.F("hud.banner.breakpoint_more", More);
                    return string.IsNullOrEmpty(Sub) ? more : Strings.F("hud.banner.breakpoint_where_more", Sub, more);
                }
            }
        }

        private VisualElement _bannerHost, _banner, _breakpointBanner, _flash;
        /// <summary>The ladder, era or sector entry on screen (v0.31.0), or null.</summary>
        private BannerEntry _bannerEntry;
        /// <summary>The credits the milestone banner up shows (v0.31.0: G.MilestoneRewardCredits of its milestones). Used by the scripted smoke run.</summary>
        public long MilestoneBannerCredits { get { return MilestoneBannerUp ? _bannerShownCredits : -1; } }

        /// <summary>The milestones on the milestone banner that is up (a copy; empty when none is). Used by the scripted smoke run.</summary>
        public List<int> MilestoneBannerIds { get { return MilestoneBannerUp ? new List<int>(_bannerIds) : new List<int>(); } }
        private long _bannerShownCredits;

        /// <summary>The milestones on the banner that is up.</summary>
        private readonly List<int> _bannerIds = new List<int>();
        /// <summary>Milestones that arrived while the milestone banner was up: they join it on the next frame.</summary>
        private readonly List<int> _bannerPending = new List<int>();
        private readonly List<BannerEntry> _bannerQueue = new List<BannerEntry>();
        private float _bannerUntil, _bannerLength, _bannerLeftAt;
        private string _breakpointText;
        private int _breakpointFlashes;
        /// <summary>The extra class of the queued banner on screen ("" for none), or null while a milestone banner (or none) is up.</summary>
        private string _bannerCss;

        /// <summary>Where a queued banner stands (v0.30.0): with the catches, or with the breakpoints.</summary>
        public enum BannerOrder { Catch = 0, Breakpoint = 1 }
        private const int BannerMilestones = (int)BannerKind.Milestones;

        /// <summary>
        /// Queues a banner that is not a milestone or a breakpoint (v0.30.0): a title, a line under it
        /// and an extra class on "milestone-banner" ("banner--golden"), at a catch's place in the
        /// queue. Shown after any banner already up, for the milestone banner's time (static under
        /// Reduced motion); a tap closes it.
        /// </summary>
        public void QueueBanner(string title, string sub, string cssClass)
        {
            QueueBanner(title, sub, cssClass, BannerOrder.Catch);
        }

        /// <summary>As <see cref="QueueBanner(string, string, string)"/>, at a place in the queue.</summary>
        public void QueueBanner(string title, string sub, string cssClass, BannerOrder order)
        {
            if (string.IsNullOrEmpty(title)) return;
            Enqueue(new BannerEntry { Queued = true, Title = title, Sub = sub, Css = cssClass, Kind = order == BannerOrder.Breakpoint ? BannerKind.Breakpoint : BannerKind.Catch });
        }

        /// <summary>The waiting entry of a kind (the first), or null.</summary>
        private BannerEntry WaitingOfKind(BannerKind kind)
        {
            foreach (var e in _bannerQueue) if (e.Kind == kind && !e.Queued) return e;
            return null;
        }

        /// <summary>Adds a waiting banner behind every one of its own kind or an earlier one (catches, breakpoints, ladders, milestones, eras, sectors).</summary>
        private void Enqueue(BannerEntry entry)
        {
            int at = _bannerQueue.Count;
            while (at > 0 && _bannerQueue[at - 1].Order > entry.Order) at--;
            _bannerQueue.Insert(at, entry);
        }

        /// <summary>True while a milestone banner (not a queued, ladder, era or sector one) is up: only then do milestones join it.</summary>
        private bool MilestoneBannerUp { get { return BannerShown && _bannerCss == null && _bannerEntry == null; } }

        /// <summary>True while a ladder banner (v0.31.0) is up.</summary>
        public bool LadderBannerShown { get { return BannerShown && _bannerEntry != null && _bannerEntry.Kind == BannerKind.Ladder; } }

        /// <summary>True while an era banner (v0.31.0) is up.</summary>
        public bool EraBannerShown { get { return BannerShown && _bannerEntry != null && _bannerEntry.Kind == BannerKind.Era; } }

        /// <summary>True while a deep-space trade banner (v0.31.0, audit 7) is up.</summary>
        public bool SectorBannerShown { get { return BannerShown && _bannerEntry != null && _bannerEntry.Kind == BannerKind.Sector; } }

        /// <summary>The ladder, era or sector banner's title and, on a second line, its sub line; null while none is up. Used by the scripted smoke run.</summary>
        public string KindBannerText { get { return BannerShown && _bannerEntry != null ? _kindBannerText : null; } }
        private string _kindBannerText;

        /// <summary>
        /// Taps the ladder, era or sector banner that is up, the same way a finger would (its tap
        /// sound, it closes, then its own tap action). False when none is up. Used by the scripted smoke run.
        /// </summary>
        public bool TapKindBanner()
        {
            if (!BannerShown || _bannerEntry == null) return false;
            var tapped = _bannerEntry;
            AudioDirector.Fx(Sfx.Tap);
            CloseBanner();
            if (tapped.OnTapped != null) tapped.OnTapped();
            return true;
        }

        /// <summary>Banners of a kind waiting in the queue (not the one up). Used by the scripted smoke run.</summary>
        public int BannersWaiting(BannerKind kind)
        {
            int n = 0;
            foreach (var e in _bannerQueue) if (e.Kind == kind) n++;
            return n;
        }

        /// <summary>True while the milestone banner is in the HUD. Used by the scripted smoke run.</summary>
        public bool BannerShown { get { return _banner != null && _banner.parent == _bannerHost; } }

        /// <summary>True if a toast on screen starts with this text. Used by the scripted smoke run.</summary>
        public bool ToastShows(string start)
        {
            if (string.IsNullOrEmpty(start)) return false;
            foreach (var t in _toasts)
            {
                var label = t.Root.Q<Label>();
                if (label != null && label.text != null && label.text.StartsWith(start, System.StringComparison.Ordinal)) return true;
            }
            return false;
        }

        /// <summary>Milestones just reached, from the settlement report: one banner for all of them.</summary>
        public void MilestoneBanner(IList<int> milestoneIds)
        {
            if (milestoneIds == null) return;
            foreach (int id in milestoneIds)
            {
                if (MilestoneWaiting(id)) continue;
                if (MilestoneBannerUp)
                {
                    _bannerPending.Add(id);
                    continue;
                }
                // Behind a breakpoint, or under an overlay: with the milestone group waiting, or a new one
                // (v0.31.0: era and sector banners may wait after it, so the group is looked for, not taken as the last).
                var group = WaitingOfKind(BannerKind.Milestones);
                if (group == null)
                {
                    group = new BannerEntry { Kind = BannerKind.Milestones };
                    Enqueue(group);
                }
                group.Ids.Add(id);
            }
        }

        /// <summary>True if the milestone is on the banner that is up, about to join it, or in a waiting group.</summary>
        private bool MilestoneWaiting(int id)
        {
            if (_bannerIds.Contains(id) || _bannerPending.Contains(id)) return true;
            foreach (var e in _bannerQueue)
                if (e.Milestone && e.Ids.Contains(id)) return true;
            return false;
        }

        /// <summary>
        /// One of the _always actions: milestones join the milestone banner that is up, a banner
        /// ends on time, and the next waiting one shows once the slot is empty.
        /// </summary>
        private void UpdateBanner()
        {
            if (_bannerHost == null) return;
            float now = Time.unscaledTime;
            bool shown = BannerShown || BreakpointBannerShown;
            if (OverlayOpen)
            {
                // Under an overlay the top area is covered: banners wait, and one already up keeps its time.
                if (shown) _bannerUntil = now + _bannerLength;
                return;
            }
            if (_bannerPending.Count > 0)
            {
                if (MilestoneBannerUp)
                {
                    _bannerIds.AddRange(_bannerPending);
                    _bannerPending.Clear();
                    BuildBanner(false);
                    _bannerUntil = now + BannerSeconds;
                }
                else
                {
                    // The banner they were joining went (a tap) before they could: they show next among
                    // the milestones, still after any catch, breakpoint or ladder banner waiting.
                    var group = WaitingOfKind(BannerKind.Milestones);
                    if (group != null) group.Ids.InsertRange(0, _bannerPending);
                    else
                    {
                        group = new BannerEntry { Kind = BannerKind.Milestones };
                        group.Ids.AddRange(_bannerPending);
                        Enqueue(group);
                    }
                    _bannerPending.Clear();
                }
            }
            // v0.31.0: ladder notices, an era or a sector that arrived while their kind is up join it.
            if (shown && _bannerEntry != null && _bannerEntry.Joined)
            {
                _bannerEntry.Joined = false;
                BuildKindBanner(_bannerEntry, false);
                _bannerUntil = now + _bannerLength;
            }
            if (shown && now >= _bannerUntil)
            {
                var ended = _bannerEntry;
                CloseBanner();
                shown = false;
                if (ended != null && ended.OnExpired != null) ended.OnExpired();
            }
            if (shown || _bannerQueue.Count == 0 || !BannerSlotFree(now)) return;

            var next = _bannerQueue[0];
            _bannerQueue.RemoveAt(0);
            if (next.Milestone)
            {
                _bannerIds.Clear();
                _bannerIds.AddRange(next.Ids);
                BuildBanner(true);
                _bannerLength = BannerSeconds;
            }
            else if (next.Queued)
            {
                BuildQueuedBanner(next);
                _bannerLength = BannerSeconds;
            }
            else if (next.Kind == BannerKind.Breakpoint)
            {
                BuildBreakpointBanner(next);
                _bannerLength = BreakpointBannerSeconds;
                BreakpointMoment(next);
            }
            else
            {
                BuildKindBanner(next, true);
                _bannerLength = next.Kind == BannerKind.Ladder ? LadderSeconds : next.Kind == BannerKind.Era ? EraBannerSeconds : BannerSeconds;
                if (next.Kind == BannerKind.Ladder) LadderMoment(next);   // Hud.Ladder: its sound, vibration and income roll
                if (next.OnShown != null) next.OnShown();
            }
            _bannerUntil = now + _bannerLength;
        }

        /// <summary>
        /// Adds a ladder, era or sector entry (v0.31.0): it joins the one of its kind that is up
        /// (rebuilt on the next frame) or waiting, else it queues. Ladder notices add up; a later era
        /// or sector replaces the earlier one (the era machine keeps one era banner at a time).
        /// </summary>
        private void QueueKind(BannerEntry entry)
        {
            BannerEntry into = _bannerEntry != null && BannerShown && _bannerEntry.Kind == entry.Kind ? _bannerEntry : WaitingOfKind(entry.Kind);
            if (into == null || into == entry)
            {
                if (into == null) Enqueue(entry);
                return;
            }
            into.Notices.AddRange(entry.Notices);
            if (entry.Kind == BannerKind.Ladder) into.IncomeAfter = Math.Max(into.IncomeAfter, entry.IncomeAfter);
            else
            {
                into.Title = entry.Title;
                into.Sub = entry.Sub;
                into.Era = Math.Max(into.Era, entry.Era);
                if (entry.OnShown != null) into.OnShown = entry.OnShown;
                if (entry.OnTapped != null) into.OnTapped = entry.OnTapped;
                if (entry.OnExpired != null) into.OnExpired = entry.OnExpired;
            }
            if (entry.Sound) into.Sound = true;
            if (into == _bannerEntry) into.Joined = true;
        }

        /// <summary>
        /// A ladder, era or sector banner (v0.31.0) in the banner slot: the teal star (ladder), the
        /// station (era) or the star map (sector), its eyebrow, title and line. A tap runs the entry's
        /// OnTapped and closes it. Static with Reduced motion, in Calm mode and in the scripted run.
        /// </summary>
        private void BuildKindBanner(BannerEntry entry, bool enter)
        {
            if (_banner != null) _banner.RemoveFromHierarchy();
            string name, css, eyebrow;
            IconId iconId;
            switch (entry.Kind)
            {
                case BannerKind.Ladder: name = "ladder-banner"; css = "banner-ladder"; eyebrow = Strings.T("hud.banner.ladder_eyebrow"); iconId = IconId.Ready; break;
                case BannerKind.Era: name = "era-banner"; css = "banner-era"; eyebrow = Strings.T("hud.era.eyebrow"); iconId = IconId.Station; break;
                default: name = "sector-banner"; css = "banner-sector"; eyebrow = null; iconId = IconId.Map; break;
            }
            if (entry.Kind == BannerKind.Ladder) LadderBannerWords(entry);   // Hud.Ladder: the title and line of its notices
            var banner = new VisualElement { name = name };
            banner.AddToClassList("milestone-banner");
            banner.AddToClassList(css);
            HudSkin.Decorate(banner, SkinPart.Frame, BreakpointFrameTint);
            HudSkin.Decorate(banner, SkinPart.GradientSurface, BreakpointSheen);
            banner.AddManipulator(new Clickable(() =>
            {
                if (_banner != banner) return;
                AudioDirector.Fx(Sfx.Tap);
                var tapped = _bannerEntry;
                CloseBanner();
                if (tapped != null && tapped.OnTapped != null) tapped.OnTapped();
            }));
            var icon = HudIcons.Make(iconId, 56f, LadderTeal, BreakpointIconAccent);
            icon.AddToClassList("banner-icon");
            banner.Add(icon);
            var words = Add(banner, "banner-words");
            words.pickingMode = PickingMode.Ignore;
            if (!string.IsNullOrEmpty(eyebrow)) Text(words, eyebrow, "eyebrow banner-eyebrow");
            Text(words, entry.Title ?? "", "h2 banner-title");
            if (!string.IsNullOrEmpty(entry.Sub)) Text(words, entry.Sub, entry.Warn ? "sub warn banner-sub" : "sub banner-sub");
            _bannerHost.Add(banner);
            _banner = banner;
            _bannerCss = css;
            _bannerEntry = entry;
            _kindBannerText = string.IsNullOrEmpty(entry.Sub) ? entry.Title : entry.Title + "\n" + entry.Sub;
            if (enter && !Still && !Settings.ReducedMotion && !Settings.CalmMode) HudMotion.Enter(banner);
        }

        /// <summary>The teal of the ladder banner and toast (#3FD0C8).</summary>
        private static readonly Color LadderTeal = new Color32(63, 208, 200, 255);

        /// <summary>True when no banner is in the slot. One still fading out after the time it needs is removed.</summary>
        private bool BannerSlotFree(float now)
        {
            if (_bannerHost.childCount == 0) return true;
            if (now - _bannerLeftAt < BannerLeaveLimitSeconds) return false;
            _bannerHost.Clear();
            return true;
        }

        private void BuildBanner(bool enter)
        {
            if (_banner != null) _banner.RemoveFromHierarchy();
            int first = _bannerIds[0];
            long credits = 0, data = 0;
            bool waiting = false;
            int minutes = 0;
            foreach (int id in _bannerIds)
            {
                var def = Milestones.Find(id);
                if (def == null) continue;
                // v0.31.0: the reward fixed at the first command after the unlock (or what a command now would fix).
                credits += G.MilestoneRewardCredits(id);
                data += def.RewardData;
                if (G.MilestoneClaimable(id)) waiting = true;
                minutes += RewardMinutesShown(id);
            }

            var banner = new VisualElement { name = "milestone-banner" };
            banner.AddToClassList("milestone-banner");
            HudSkin.Decorate(banner, SkinPart.Frame, new Color(1f, 0.84f, 0.42f, 0.85f));
            HudSkin.Decorate(banner, SkinPart.GradientSurface, PanelSheen);
            // A tap takes the player to the rewards (the whole banner is the target, at least 88 units tall).
            banner.AddManipulator(new Clickable(() =>
            {
                AudioDirector.Fx(Sfx.Tap);
                if (_banner == banner) CloseBanner();
                _app.SetTab(Tab.Command);
            }));
            var icon = HudIcons.Make(IconId.Reward, 56f, HudSkin.Gold, new Color(0.55f, 0.38f, 0.08f, 1f));
            icon.AddToClassList("banner-icon");
            banner.Add(icon);
            var words = Add(banner, "banner-words");
            words.pickingMode = PickingMode.Ignore;
            Text(words, Strings.T("hud.banner.eyebrow"), "eyebrow banner-eyebrow");
            string name = Strings.MilestoneName(first);
            Text(words, _bannerIds.Count > 1 ? Strings.F("hud.banner.more", name, _bannerIds.Count - 1) : name, "h2 banner-title");
            // Where the reward is, unless it was already collected (Collect all can claim a milestone its own claims reached).
            if (waiting) Text(words, Strings.T("hud.banner.claim"), "sub banner-sub");
            var chips = RewardChips(banner, credits, 0, data);
            chips.AddToClassList("banner-chips");
            // v0.31.0: "30 min of income" for a reward that grows with income (Hud.Empire).
            if (minutes > 0) Text(chips, Strings.F("hud.reward.minutes", minutes), "chip reward-minutes");
            _bannerShownCredits = credits;
            _bannerHost.Add(banner);
            _banner = banner;
            _bannerCss = null;
            // Static with Reduced motion (HudMotion.Enter fades only then, so it is skipped altogether).
            if (enter && !Still && !Settings.ReducedMotion) HudMotion.Enter(banner);
        }

        /// <summary>A queued banner (v0.30.0): the reward icon (a cache for a golden one), the title and its line; a tap closes it.</summary>
        private void BuildQueuedBanner(BannerEntry q)
        {
            var banner = new VisualElement { name = "verb-banner" };
            banner.AddToClassList("milestone-banner");
            AddClasses(banner, q.Css);
            bool golden = q.Css != null && q.Css.Contains("golden");
            HudSkin.Decorate(banner, SkinPart.Frame, new Color(1f, 0.84f, 0.42f, 0.85f));
            HudSkin.Decorate(banner, SkinPart.GradientSurface, PanelSheen);
            banner.AddManipulator(new Clickable(() =>
            {
                if (_banner != banner) return;
                AudioDirector.Fx(Sfx.Tap);
                CloseBanner();
            }));
            var icon = HudIcons.Make(golden ? IconId.Cache : IconId.Reward, 56f, HudSkin.Gold, new Color(0.55f, 0.38f, 0.08f, 1f));
            icon.AddToClassList("banner-icon");
            banner.Add(icon);
            var words = Add(banner, "banner-words");
            words.pickingMode = PickingMode.Ignore;
            Text(words, q.Title, "h2 banner-title");
            if (!string.IsNullOrEmpty(q.Sub)) Text(words, q.Sub, "sub banner-sub");
            _bannerHost.Add(banner);
            _banner = banner;
            _bannerCss = q.Css ?? "";
            if (!Still && !Settings.ReducedMotion) HudMotion.Enter(banner);
        }

        /// <summary>Ends the banner that is up (milestone, queued or breakpoint): it fades out of the slot, or goes at once when still.</summary>
        private void CloseBanner()
        {
            _bannerIds.Clear();
            _bannerCss = null;
            _bannerEntry = null;
            _kindBannerText = null;
            var banner = _banner ?? _breakpointBanner;
            _banner = null;
            _breakpointBanner = null;
            _breakpointText = null;
            if (banner == null) return;
            // A fading banner takes no taps: a tap on it must not close the next one.
            banner.pickingMode = PickingMode.Ignore;
            _bannerLeftAt = Time.unscaledTime;
            if (Still || Settings.ReducedMotion) banner.RemoveFromHierarchy();
            else HudMotion.FadeOut(banner, BannerFadeSeconds, () => banner.RemoveFromHierarchy());
        }

        // ------------------------------------------------------------------ breakpoints (v0.29.1)

        /// <summary>True while the "breakpoint-banner" element is up in the banner slot.</summary>
        public bool BreakpointBannerShown { get { return _breakpointBanner != null && _breakpointBanner.parent == _bannerHost; } }

        /// <summary>The breakpoint banner's title and, on a second line, its sub line (the title alone without one); null while it is not shown.</summary>
        public string BreakpointBannerText { get { return BreakpointBannerShown ? _breakpointText : null; } }

        /// <summary>Breakpoint banner calls that flashed (not Calm mode, not Reduced motion); counted in the scripted run too, where nothing is drawn.</summary>
        public int BreakpointFlashCount { get { return _breakpointFlashes; } }

        /// <summary>
        /// Facilities reached breakpoints in this settlement (GameApp.Announce, before the
        /// milestones): one banner per breakpoint, in report order; the first carries the
        /// settlement's sound, and each shows with a flash and the income roll. A line no built
        /// facility matches (BreakpointSites) shows as it is, with no place. With
        /// <paramref name="withSound"/> false (a golden catch landed with it and its sound is the
        /// settlement's one, v0.30.0) the banners come without the breakpoint sound.
        /// </summary>
        public void BreakpointBanner(SettleReport report, bool withSound = true)
        {
            if (report == null || report.Breakpoints == null || report.Breakpoints.Count == 0 || G == null) return;
            bool sound = withSound;
            foreach (var site in BreakpointSites.Resolve(G, report))
            {
                if (site.Found) QueueBreakpoint(BreakpointTitle(site), Strings.F("hud.banner.breakpoint_where", G.BodyName(site.BodyId)), sound);
                else QueueBreakpoint(site.Line, null, sound);
                sound = false;
            }
        }

        /// <summary>
        /// A hauler bought up to a breakpoint level (Fleet card or Upgrades row): its banner, which
        /// brings the breakpoint sound, the flash and the income roll when it shows. No toast. True
        /// when the banner shows at once (nothing ahead of it); otherwise the buyer plays a confirm.
        /// <paramref name="sound"/> false (Climb all, whose press already plays the reward): no sound of its own.
        /// </summary>
        public bool HaulerBreakpointBanner(int level, int haulerNumber, bool sound = true)
        {
            bool atOnce = !BannerShown && !BreakpointBannerShown && _bannerQueue.Count == 0 && _bannerPending.Count == 0
                          && !OverlayOpen && (_bannerHost == null || _bannerHost.childCount == 0);
            string name = Strings.HaulerBreakpointName(level).ToUpperInvariant();
            QueueBreakpoint(Strings.F("hud.banner.breakpoint_hauler", name), Strings.F("hud.banner.breakpoint_hauler_where", haulerNumber), sound);
            return atOnce;
        }

        /// <summary>"TWIN DRILLS: x2 ore, x2 cargo", by the facility type; the report line itself for a type without a banner text.</summary>
        private static string BreakpointTitle(BreakpointSite site)
        {
            string name = Strings.BreakpointName(site.Type, site.Level).ToUpperInvariant();
            switch (site.Type)
            {
                case FacilityType.Extractor: return Strings.F("hud.banner.breakpoint", name, Strings.T("hud.banner.word.ore"));
                case FacilityType.Refinery: return Strings.F("hud.banner.breakpoint", name, Strings.T("hud.banner.word.alloy"));
                case FacilityType.Generator: return Strings.F("hud.banner.breakpoint_power", name);
                case FacilityType.Laboratory: return Strings.F("hud.banner.breakpoint_output", name, Strings.T("hud.banner.word.data"));
                case FacilityType.Harvester: return Strings.F("hud.banner.breakpoint_output", name, Strings.T("hud.banner.word.gas"));
                default: return site.Line;
            }
        }

        /// <summary>
        /// A breakpoint banner joins the queue. With three breakpoint banners already waiting it
        /// joins the last of them instead ("... and 2 more"), which then names no place unless all
        /// of them share it.
        /// </summary>
        private void QueueBreakpoint(string title, string sub, bool sound)
        {
            if (string.IsNullOrEmpty(title)) return;
            int waiting = 0;
            BannerEntry last = null;
            foreach (var e in _bannerQueue)
            {
                if (e.Kind != BannerKind.Breakpoint || e.Queued) continue;
                waiting++;
                last = e;
            }
            if (waiting >= BreakpointBannersWaiting && last != null)
            {
                last.More++;
                if (last.Sub != sub) last.Sub = null;
                // Its settlement's sound comes with the banner it joined.
                if (sound) last.Sound = true;
                return;
            }
            // The readout now: the roll starts from it when the banner shows (by then it may have moved on).
            long before = _incomeRollUntil > 0f ? _incomeRollOld : _incomeShownLastFrame;
            Enqueue(new BannerEntry { Title = title, Sub = sub, Sound = sound, IncomeBefore = before, Kind = BannerKind.Breakpoint });
        }

        private void BuildBreakpointBanner(BannerEntry entry)
        {
            string title = entry.Title, sub = entry.ShownSub;
            var banner = new VisualElement { name = "breakpoint-banner" };
            banner.AddToClassList("milestone-banner");
            banner.AddToClassList("banner-breakpoint");
            HudSkin.Decorate(banner, SkinPart.Frame, BreakpointFrameTint);
            HudSkin.Decorate(banner, SkinPart.GradientSurface, BreakpointSheen);
            // A tap closes it (the whole banner is the target).
            banner.AddManipulator(new Clickable(() =>
            {
                if (_breakpointBanner != banner) return;
                AudioDirector.Fx(Sfx.Tap);
                CloseBanner();
            }));
            var icon = HudIcons.Make(IconId.Star, 56f, HudSkin.Gold, BreakpointIconAccent);
            icon.AddToClassList("banner-icon");
            banner.Add(icon);
            var words = Add(banner, "banner-words");
            words.pickingMode = PickingMode.Ignore;
            Text(words, Strings.T("hud.banner.breakpoint_eyebrow"), "eyebrow banner-eyebrow");
            Text(words, title, "h2 banner-title");
            if (!string.IsNullOrEmpty(sub)) Text(words, sub, "sub banner-sub");
            _bannerHost.Add(banner);
            _breakpointBanner = banner;
            _breakpointText = string.IsNullOrEmpty(sub) ? title : title + "\n" + sub;
            // Static in Calm mode and with Reduced motion (and in the scripted run, where Enter does nothing).
            if (!Still && !Settings.ReducedMotion && !Settings.CalmMode) HudMotion.Enter(banner);
        }

        /// <summary>
        /// What a breakpoint banner brings as it shows: its sound and a firm vibration (once per
        /// settlement or buy; v0.30.0 review: felt when it is seen and heard, not when it was reached),
        /// one flash and the income roll from the rate shown when the breakpoint was reached. Under a
        /// golden catch the banner comes silent, and the catch's own vibration is the one.
        /// </summary>
        private void BreakpointMoment(BannerEntry entry)
        {
            if (entry.Sound)
            {
                PlayBreakpointSound();
                Haptics.Strong();
            }
            BreakpointFlash();
            StartIncomeRoll(entry.IncomeBefore);   // Hud.Next
        }

        /// <summary>
        /// The breakpoint sound (build plan: above the milestone reward): Sfx.Breakpoint, or in Calm
        /// mode the reward sound at half volume. The Next strip then celebrates a goal it reached
        /// without a second sound. Facility and hauler breakpoints both play it.
        /// </summary>
        private void PlayBreakpointSound()
        {
            if (Settings.CalmMode) AudioDirector.Fx(Sfx.Reward, 0.5f);
            else AudioDirector.Fx(Sfx.Breakpoint);
            NoteActionSound();
        }

        /// <summary>
        /// The flash: one pale element over the whole HUD ("breakpoint-flash", last child of the
        /// root, never picked), from 0.35 to 0 in 0.4 s, then removed. Never two at once: a new
        /// flash replaces one still fading. None in Calm mode or with Reduced motion. Counted in
        /// the scripted run, which draws none (its screenshots stay steady).
        /// </summary>
        private void BreakpointFlash()
        {
            if (Settings.CalmMode || Settings.ReducedMotion) return;
            _breakpointFlashes++;
            if (Still || _root == null || _root.panel == null) return;
            if (_flash != null)
            {
                var old = _flash;
                _flash = null;
                old.RemoveFromHierarchy();
            }
            var f = new VisualElement { name = "breakpoint-flash", pickingMode = PickingMode.Ignore };
            f.AddToClassList("breakpoint-flash");
            var s = f.style;
            s.position = Position.Absolute;
            s.left = 0f;
            s.top = 0f;
            s.right = 0f;
            s.bottom = 0f;
            s.opacity = BreakpointFlashOpacity;
            _root.Add(f);
            _flash = f;
            HudMotion.FadeOut(f, BreakpointFlashSeconds, () =>
            {
                f.RemoveFromHierarchy();
                if (_flash == f) _flash = null;
            });
        }
    }
}
