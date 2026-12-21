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
    /// </summary>
    public sealed partial class Hud
    {
        private const float BannerSeconds = 4.2f;

        private VisualElement _bannerHost, _banner;
        private readonly List<int> _bannerIds = new List<int>();
        private readonly List<int> _bannerPending = new List<int>();
        private float _bannerUntil;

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
            if (_bannerPending.Count > 0)
            {
                bool joining = BannerShown;
                _bannerIds.AddRange(_bannerPending);
                _bannerPending.Clear();
                BuildBanner(!joining);
                _bannerUntil = Time.unscaledTime + BannerSeconds;
            }
            if (BannerShown && Time.unscaledTime >= _bannerUntil) CloseBanner();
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
            // Static with Reduced motion (HudMotion.Enter fades only then, so it is skipped altogether).
            if (enter && !Still && !Settings.ReducedMotion) HudMotion.Enter(banner);
        }

        private void CloseBanner()
        {
            _bannerIds.Clear();
            var banner = _banner;
            _banner = null;
            if (banner == null) return;
            if (Still || Settings.ReducedMotion) banner.RemoveFromHierarchy();
            else HudMotion.FadeOut(banner, 0.3f, () => banner.RemoveFromHierarchy());
        }

        // ------------------------------------------------------------------ breakpoints (v0.29.1)

        /// <summary>
        /// Facilities reached breakpoints in this settlement (GameApp.Announce): a "breakpoint-banner"
        /// through the banner queue, the flash and the income roll. For now it keeps the v0.29.0
        /// moment: the gold flare on the resource bar.
        /// </summary>
        public void BreakpointBanner(SettleReport report)
        {
            if (report != null && report.Breakpoints.Count > 0) CelebrateBreakpoint();
        }

        /// <summary>A hauler bought up to a breakpoint level: its banner. For now the v0.29.0 toast and flare.</summary>
        public void HaulerBreakpointBanner(int level, int haulerNumber)
        {
            Toast(Strings.F("hud.breakpoint.hauler_reached", Strings.HaulerBreakpointName(level), haulerNumber));
            CelebrateBreakpoint();
        }

        /// <summary>True while the "breakpoint-banner" element is in the banner host.</summary>
        public bool BreakpointBannerShown { get { return false; } }

        /// <summary>The breakpoint banner's title and, on a second line, its sub line; null while it is not shown.</summary>
        public string BreakpointBannerText { get { return null; } }

        /// <summary>Breakpoint banner calls that flashed (not Calm mode, not Reduced motion); counted in SmokeMode too.</summary>
        public int BreakpointFlashCount { get { return 0; } }

        /// <summary>True during the income roll after a breakpoint.</summary>
        public bool IncomeRollShown { get { return false; } }
    }
}
