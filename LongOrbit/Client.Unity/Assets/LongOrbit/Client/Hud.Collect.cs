using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// Collect all (v0.28.0): a gold button at the top of the Command tab ("collect-all") whenever
    /// two or more rewards wait there (the same count as the Command badge: milestones and weekly
    /// event tiers ready to claim). One press claims them all through the usual claims
    /// (Game.ClaimMilestone and Game.ClaimEventReward), plays the reward sound once, flares the
    /// resource bar once and says what came in, in one line. The resource bar's own count-up rolls
    /// the combined amount. Contracts are not claimed here.
    /// v0.31.0: milestone rewards are the ones fixed at their unlock (G.MilestoneRewardCredits), and
    /// the commissions ready on the board (up to four, Game.CommissionsReady) are claimed too and
    /// counted on the badge; the authored contracts still are not. The count the badge and the button
    /// show is kept for 5 s of real time (or until the HUD is rebuilt) outside the scripted run:
    /// within it a job can finish or a reward be fixed, so the toast after the claim says what was
    /// actually paid.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>Rewards waiting on the Command tab (the badge's count). Used by the scripted smoke run.</summary>
        public int CommandWaiting { get { return CommandClaimables(); } }

        /// <summary>The button, shown live while two or more rewards wait (the settlement can add one between rebuilds).</summary>
        private void CollectAllButton(VisualElement sheet)
        {
            var button = Btn(sheet, "collect-all", "", "btn-gold collect-all", () => CollectAll());
            int shownCount = -1;
            _live.Add(() =>
            {
                int n = CommandClaimablesCached();
                if (n == shownCount) return;
                shownCount = n;
                button.style.display = n >= 2 ? DisplayStyle.Flex : DisplayStyle.None;
                if (n >= 2) button.text = Strings.F("hud.collect.button", n);
            });
        }

        /// <summary>
        /// Claims every milestone and event tier the Command badge counts, then one sound, one flare
        /// and one summary line. Returns how many were claimed (also kept in LastCollected). Event
        /// tiers go first, then milestones, pass after pass: a claim can reach a further milestone
        /// (a commendation, credits earned), which the rules unlock at once, and it is collected too.
        /// The summary adds up the rewards the claims granted (from the definitions), so income
        /// arriving in the same moment is not counted.
        /// </summary>
        public int CollectAll()
        {
            long credits = 0, alloy = 0, data = 0;
            int claimed = 0;
            long now = Now;
            bool quiet = OpeningQuiet();
            if (!quiet)
            {
                var events = new List<WeeklyEventState>(2);
                if (G.CurrentEvent() != null) events.Add(G.CurrentEvent());
                if (G.LastEvent() != null && G.LastEvent() != G.CurrentEvent()) events.Add(G.LastEvent());
                foreach (var e in events)
                {
                    int week = Game.WeekOfEvent(e);
                    for (int tier = 1; tier <= WeeklyEvents.Tiers; tier++)
                    {
                        if (!Game.EventTierClaimable(e, tier)) continue;
                        var reward = Game.EventReward(e, tier);
                        if (G.ClaimEventReward(week, tier, now) != Err.Ok) continue;
                        claimed++;
                        credits += reward[0];
                        alloy += reward[1];
                        data += reward[2];
                    }
                }
            }
            // v0.31.0: every commission ready on the board, one claim each (progress carries into the next).
            if (G.InCommissions)
            {
                for (int i = 0; i < CommissionClaimsMax && G.ContractReady(); i++)
                {
                    var c = G.CurrentContract();
                    if (c == null || !c.IsCommission) break;
                    long rc = c.RewardCredits, rd = c.RewardData;
                    if (G.ClaimContract(now) != Err.Ok) break;
                    claimed++;
                    credits += rc;
                    data += rd;
                }
            }
            if (!quiet || G.State.MilestonesUnlocked.Count > 0)
            {
                for (int pass = 0; pass < 8; pass++)
                {
                    int before = claimed;
                    foreach (var def in Milestones.All)
                    {
                        if (!G.MilestoneClaimable(def.Id)) continue;
                        // v0.31.0: what the claim pays, the reward fixed at the unlock.
                        long reward = G.MilestoneRewardCredits(def.Id);
                        if (G.ClaimMilestone(def.Id, now) != Err.Ok) continue;
                        claimed++;
                        credits += reward;
                        data += def.RewardData;
                    }
                    if (claimed == before) break;
                }
            }
            LastCollected = claimed;
            if (claimed == 0)
            {
                Toast(Strings.T("hud.collect.none"));
                return 0;
            }
            AudioDirector.Fx(Sfx.Reward);
            if (!Still) HudMotion.Flare(_resbar, HudSkin.Gold);
            Toast(Strings.F("hud.collect.summary", claimed, CollectedText(credits, alloy, data)));
            _empireBackInView = false;
            _eventBackInView = false;
            _app.StructureVersion++;
            return claimed;
        }

        /// <summary>The most commissions one Collect all claims (the board holds up to four; a guard, never reached).</summary>
        private const int CommissionClaimsMax = 16;

        /// <summary>The cached count of rewards waiting (CommandClaimables), when it was taken and for which build.</summary>
        private int _claimablesCached = -1, _claimablesVersion = -1;
        private float _claimablesAt;
        private const float ClaimablesCacheSeconds = 5f;

        /// <summary>
        /// Rewards waiting on the Command tab, kept for 5 s of real time or until the HUD is rebuilt
        /// (a claim, a finished job), counted afresh every time in the scripted run.
        /// </summary>
        private int CommandClaimablesCached()
        {
            float t = UnityEngine.Time.unscaledTime;
            if (Still || _claimablesCached < 0 || _claimablesVersion != _builtVersion || t - _claimablesAt >= ClaimablesCacheSeconds)
            {
                _claimablesCached = CommandClaimables();
                _claimablesVersion = _builtVersion;
                _claimablesAt = t;
            }
            return _claimablesCached;
        }

        /// <summary>How many rewards the last Collect all claimed. Used by the scripted smoke run.</summary>
        public int LastCollected { get; private set; }

        /// <summary>"+45K credits, +120 data": the parts above 0, in whole units.</summary>
        private static string CollectedText(long credits, long alloy, long data)
        {
            var parts = new List<string>(3);
            if (credits > 0) parts.Add(Strings.F("hud.collect.credits", Format.Compact(credits, 1)));
            if (alloy > 0) parts.Add(Strings.F("hud.collect.alloy", Format.Compact(alloy, 1)));
            if (data > 0) parts.Add(Strings.F("hud.collect.data", Format.Compact(data, 1)));
            return string.Join(Strings.T("hud.collect.join"), parts);
        }
    }
}
