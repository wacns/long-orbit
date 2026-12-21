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

        /// <summary>One waiting banner: a milestone group, or one breakpoint (with the ones joined to it).</summary>
        private sealed class BannerEntry
        {
            public bool Milestone;
            public readonly List<int> Ids = new List<int>();
            public string Title, Sub;
            /// <summary>Breakpoints joined to this one.</summary>
            public int More;
            /// <summary>A breakpoint: plays the breakpoint sound when it shows (one per settlement or buy).</summary>
            public bool Sound;
            /// <summary>A breakpoint: the income readout when it was reached, where the roll starts.</summary>
            public long IncomeBefore;
            /// <summary>A queued banner (v0.30.0, QueueBanner): neither a milestone nor a breakpoint.</summary>
            public bool Queued;
            /// <summary>A queued banner's extra class ("banner--golden"), or null.</summary>
            public string Css;
            /// <summary>Where it stands in the queue: <see cref="BannerOrder"/>, or <see cref="BannerMilestones"/> for a milestone group.</summary>
            public int Order;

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

        /// <summary>Where a banner stands in the queue (build plan): catches first, then breakpoints, then milestones (BannerMilestones).</summary>
        public enum BannerOrder { Catch = 0, Breakpoint = 1 }
        private const int BannerMilestones = 2;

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
            Enqueue(new BannerEntry { Queued = true, Title = title, Sub = sub, Css = cssClass, Order = (int)order });
        }

        /// <summary>Adds a waiting banner behind every one of its own kind or an earlier one (catches, breakpoints, milestones).</summary>
        private void Enqueue(BannerEntry entry)
        {
            int at = _bannerQueue.Count;
            while (at > 0 && _bannerQueue[at - 1].Order > entry.Order) at--;
            _bannerQueue.Insert(at, entry);
        }

        /// <summary>True while a milestone banner (not a queued one) is up: only then do milestones join it.</summary>
        private bool MilestoneBannerUp { get { return BannerShown && _bannerCss == null; } }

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

        /// <summary>How many toasts on screen start with this text. Used by the scripted smoke run.</summary>
        public int ToastsShowing(string start)
        {
            if (string.IsNullOrEmpty(start)) return 0;
            int n = 0;
            foreach (var t in _toasts)
            {
                var label = t.Root.Q<Label>();
                if (label != null && label.text != null && label.text.StartsWith(start, System.StringComparison.Ordinal)) n++;
            }
            return n;
        }

        /// <summary>Banners waiting for the slot (queued, or milestones about to join the one up). Used by the scripted smoke run.</summary>
        public int BannersWaiting { get { return _bannerQueue.Count + _bannerPending.Count; } }

        /// <summary>Banner elements in the banner slot now (one at most: the next shows only once the slot is empty). Used by the scripted smoke run.</summary>
        public int BannersInSlot { get { return _bannerHost != null ? _bannerHost.childCount : 0; } }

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
                // Behind a breakpoint, or under an overlay: with the milestone group at the end of the queue, or a new one.
                var last = _bannerQueue.Count > 0 ? _bannerQueue[_bannerQueue.Count - 1] : null;
                if (last == null || !last.Milestone)
                {
                    last = new BannerEntry { Milestone = true, Order = BannerMilestones };
                    Enqueue(last);
                }
                last.Ids.Add(id);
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
                    // The banner they were joining went (a tap) before they could: they show next.
                    var group = new BannerEntry { Milestone = true, Order = BannerMilestones };
                    group.Ids.AddRange(_bannerPending);
                    _bannerPending.Clear();
                    int at = 0;   // first among the milestones, still after any catch or breakpoint waiting
                    while (at < _bannerQueue.Count && _bannerQueue[at].Order < BannerMilestones) at++;
                    _bannerQueue.Insert(at, group);
                }
            }
            if (shown && now >= _bannerUntil)
            {
                CloseBanner();
                shown = false;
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
            else
            {
                BuildBreakpointBanner(next);
                _bannerLength = BreakpointBannerSeconds;
                BreakpointMoment(next);
            }
            _bannerUntil = now + _bannerLength;
        }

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
            foreach (int id in _bannerIds)
            {
                var def = Milestones.Find(id);
                if (def == null) continue;
                credits += def.RewardCredits;
                data += def.RewardData;
                if (G.MilestoneClaimable(id)) waiting = true;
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
            RewardChips(banner, credits, 0, data).AddToClassList("banner-chips");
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
        /// </summary>
        public bool HaulerBreakpointBanner(int level, int haulerNumber)
        {
            bool atOnce = !BannerShown && !BreakpointBannerShown && _bannerQueue.Count == 0 && _bannerPending.Count == 0
                          && !OverlayOpen && (_bannerHost == null || _bannerHost.childCount == 0);
            string name = Strings.HaulerBreakpointName(level).ToUpperInvariant();
            QueueBreakpoint(Strings.F("hud.banner.breakpoint_hauler", name), Strings.F("hud.banner.breakpoint_hauler_where", haulerNumber), true);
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
                if (e.Milestone || e.Queued) continue;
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
            Enqueue(new BannerEntry { Title = title, Sub = sub, Sound = sound, IncomeBefore = before, Order = (int)BannerOrder.Breakpoint });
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
