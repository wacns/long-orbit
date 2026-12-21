using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The milestone banner (v0.28.0): a reached milestone is a full-width gold banner under the
    /// resource bar ("milestone-banner") with the reward icon, the milestone's name and its reward
    /// chips, instead of a toast line. Milestones reached together share one banner ("Contractor
    /// and 2 more", their rewards added up). It stays about four seconds, or until tapped; a tap
    /// opens the Command tab, where the rewards are claimed. One at a time: a banner that arrives
    /// while one is up joins it. It waits while an overlay covers the HUD. With Reduced motion it
    /// appears and goes without moving; otherwise it drops in (HudMotion.Enter) and fades out.
    /// GameApp.Announce routes the settlement's milestone lines here and the rest to toasts.
    ///
    /// v0.30.0: other banners (a Golden Derelict) queue through <see cref="QueueBanner"/> and use
    /// the same build and close cycle, one at a time. None interrupts a banner already up; when
    /// several wait, catches go first, then breakpoints, then milestones.
    /// </summary>
    public sealed partial class Hud
    {
        private const float BannerSeconds = 4.2f;

        private VisualElement _bannerHost, _banner;
        private readonly List<int> _bannerIds = new List<int>();
        private readonly List<int> _bannerPending = new List<int>();
        private float _bannerUntil;
        /// <summary>The extra class of the queued banner on screen, or null while a milestone banner (or none) is up.</summary>
        private string _bannerCss;

        /// <summary>Where a queued banner stands in the queue: catches first, then breakpoints, then milestones (BannerMilestones).</summary>
        public enum BannerOrder { Catch = 0, Breakpoint = 1 }
        private const int BannerMilestones = 2;

        private sealed class QueuedBanner
        {
            public string Title, Sub, Css;
            public int Order;
        }

        private readonly List<QueuedBanner> _bannerQueue = new List<QueuedBanner>();

        /// <summary>
        /// Queues a banner that is not a milestone (v0.30.0): a title, a line under it and an extra
        /// class on "milestone-banner" ("banner--golden"). Shown after any banner already up, for the
        /// same 4.2 s (static under Reduced motion); a tap closes it.
        /// </summary>
        public void QueueBanner(string title, string sub, string cssClass)
        {
            QueueBanner(title, sub, cssClass, BannerOrder.Catch);
        }

        /// <summary>As <see cref="QueueBanner(string, string, string)"/>, at a place in the queue.</summary>
        public void QueueBanner(string title, string sub, string cssClass, BannerOrder order)
        {
            if (string.IsNullOrEmpty(title)) return;
            var q = new QueuedBanner { Title = title, Sub = sub, Css = cssClass, Order = (int)order };
            int at = _bannerQueue.Count;
            while (at > 0 && _bannerQueue[at - 1].Order > q.Order) at--;
            _bannerQueue.Insert(at, q);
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
                if (!_bannerPending.Contains(id) && !_bannerIds.Contains(id)) _bannerPending.Add(id);
        }

        /// <summary>One of the _always actions: shows waiting milestones (joining a banner already up) and ends the banner on time.</summary>
        private void UpdateBanner()
        {
            if (_bannerHost == null) return;
            if (OverlayOpen)
            {
                // Under an overlay the top area is covered: the banner waits, and one already up keeps its time.
                if (BannerShown) _bannerUntil = Time.unscaledTime + BannerSeconds;
                return;
            }
            if (BannerShown)
            {
                // Milestones reached while a milestone banner is up join it; anything else waits its turn.
                if (_bannerCss == null && _bannerPending.Count > 0)
                {
                    _bannerIds.AddRange(_bannerPending);
                    _bannerPending.Clear();
                    BuildBanner(false);
                    _bannerUntil = Time.unscaledTime + BannerSeconds;
                }
                if (Time.unscaledTime >= _bannerUntil) CloseBanner();
                return;
            }
            if (_bannerQueue.Count > 0 && (_bannerPending.Count == 0 || _bannerQueue[0].Order < BannerMilestones))
            {
                var q = _bannerQueue[0];
                _bannerQueue.RemoveAt(0);
                BuildQueuedBanner(q);
                _bannerUntil = Time.unscaledTime + BannerSeconds;
            }
            else if (_bannerPending.Count > 0)
            {
                _bannerIds.AddRange(_bannerPending);
                _bannerPending.Clear();
                BuildBanner(true);
                _bannerUntil = Time.unscaledTime + BannerSeconds;
            }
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
                CloseBanner();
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

        /// <summary>A queued banner: the reward icon, an eyebrow, the title and its line; a tap closes it.</summary>
        private void BuildQueuedBanner(QueuedBanner q)
        {
            if (_banner != null) _banner.RemoveFromHierarchy();
            var banner = new VisualElement { name = "verb-banner" };
            banner.AddToClassList("milestone-banner");
            AddClasses(banner, q.Css);
            bool golden = q.Css != null && q.Css.Contains("golden");
            HudSkin.Decorate(banner, SkinPart.Frame, new Color(1f, 0.84f, 0.42f, 0.85f));
            HudSkin.Decorate(banner, SkinPart.GradientSurface, PanelSheen);
            banner.AddManipulator(new Clickable(() =>
            {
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

        private void CloseBanner()
        {
            _bannerIds.Clear();
            _bannerCss = null;
            var banner = _banner;
            _banner = null;
            if (banner == null) return;
            if (Still || Settings.ReducedMotion) banner.RemoveFromHierarchy();
            else HudMotion.FadeOut(banner, 0.3f, () => banner.RemoveFromHierarchy());
        }
    }
}
