using System;
using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The "This week" card of the Command tab's Goals view (v0.20.0; v0.32.0 moved what counts and
    /// the rules behind the card's (i), "info-event"): the weekly event's name, how many whole days are left, and its three tiers, each with progress, its
    /// reward and a Claim button once reached ("event-claim-1" to "event-claim-3"). Last week's
    /// event follows while it still has rewards waiting ("event-last-claim-N"). Inside the sheet,
    /// so it scrolls with it and never makes the top area taller. No seconds, no countdown: the
    /// time left is shown in days, and nothing is lost by waiting (the rules grant unclaimed
    /// rewards a week after the event ends).
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Set by a successful claim: the rebuilt sheet scrolls back to the card instead of the top.</summary>
        private bool _eventBackInView;

        private void BuildEventCard(VisualElement sheet)
        {
            if (OpeningQuiet()) return;   // Hud.Mega: kept off the Command tab until the opening is behind the player
            var now = G.CurrentEvent();
            var last = G.LastEvent();
            if (now == null && last == null) return;
            var card = Add(sheet, "inner");
            card.name = "event-card";
            if (_eventBackInView)
            {
                _eventBackInView = false;
                ScrollIntoView(card);
            }

            // v0.32.0: what counts and the rules are behind the card's (i); the card shows the tiers.
            var head = Add(card, "row card-head");
            Text(head, Strings.T(now != null ? "hud.event.this_week" : "hud.event.last_week"), "eyebrow grow");
            Label left = now != null ? Text(head, "", "chip") : null;
            var info = InfoToggle(head, "event");
            if (now != null)
            {
                left.name = "event-days-left";
                long end = now.EndMs;
                Live(left, () => Strings.DaysLeft(end - Now));
                Text(card, Strings.EventName(now.Kind), "h2");
                Text(info, Strings.EventBlurb(now.Kind), "sub");
                // An older save that joined mid-week (a new game's first week has its own, gentler goals).
                if (now.StartMs > WeeklyEvents.WeekStartMs(Game.WeekOfEvent(now)) + 3600_000L && now.StartMs != G.State.CreatedMs)
                    Text(info, Strings.T("hud.event.joined_late"), "sub");
                Text(info, Strings.T("hud.event.note"), "sub");
                for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++) BuildEventTier(card, now, tier, "event-claim-");
                var next = WeeklyEvents.KindOf(G.State.UniverseSeed, Game.WeekOfEvent(now) + 1);
                Text(card, Strings.F("hud.event.next", Strings.EventName(next)), "sub");
            }

            if (last != null)
            {
                Text(info, Strings.T("hud.event.last_info"), "sub");
                var item = Add(card, "inner");
                item.name = "event-last";
                if (now != null) Text(item, Strings.T("hud.event.last_week"), "eyebrow");
                Text(item, Strings.F("hud.event.last_text", Strings.EventName(last.Kind)), "sub");
                for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++)
                    if (Game.EventTierReached(last, tier)) BuildEventTier(item, last, tier, "event-last-claim-");
            }
        }

        /// <summary>One tier: its name, progress and bar, its reward, and the Claim button or "Received".</summary>
        private void BuildEventTier(VisualElement card, WeeklyEventState e, int tier, string buttonPrefix)
        {
            int week = Game.WeekOfEvent(e);
            var item = Add(card, null);
            item.style.marginTop = 8;
            var head = Add(item, "row");
            var left = Add(head, "row-left grow");
            Text(left, Strings.F("hud.event.tier", tier), "body");
            if (Game.EventTierClaimed(e, tier)) Text(left, Strings.T("hud.event.claimed"), "chip");
            else
            {
                var claim = Btn(head, buttonPrefix + tier, Strings.T("hud.event.claim"), "btn-gold btn-small btn-inline", () =>
                {
                    if (!_app.Run(G.ClaimEventReward(week, tier, Now), Sfx.Reward)) return;
                    _eventBackInView = true;
                    if (!Still) HudMotion.Flare(_resbar, HudSkin.Gold);
                });
                // Shown once the tier is reached: the settlement can reach it between rebuilds.
                _live.Add(() =>
                {
                    var show = Game.EventTierClaimable(e, tier) ? DisplayStyle.Flex : DisplayStyle.None;
                    if (claim.style.display != show) claim.style.display = show;
                });
            }

            long goal = Game.EventGoal(e, tier);
            var count = Text(item, "", "sub");
            Live(count, () => Strings.EventProgress(e.Kind, G.EventProgress(e), goal));
            Bar(item, "bar-gold", () => goal <= 0 ? 1f : (float)Math.Min(1.0, (double)G.EventProgress(e) / goal));
            var reward = Game.EventReward(e, tier);
            // The reward as gold chips, and the commendation of the last tier in words.
            var line = Add(item, "row-left");
            Text(line, Strings.T(tier == WeeklyEvents.Tiers ? "hud.event.reward_title_commendation" : "hud.event.reward_title"), "sub gold");
            RewardChips(line, reward[0], reward[1], reward[2]);
        }
    }
}
