using System;
using System.Collections.Generic;
using LongOrbit.Core;
using UnityEngine.UIElements;

namespace LongOrbit.Client
{
    /// <summary>
    /// The Empire card on the Command tab (v0.13.0): a few headline figures for the whole game and
    /// the milestones, with reached ones waiting to be claimed first and then the nearest few still
    /// ahead, each with a progress bar.
    /// </summary>
    public sealed partial class Hud
    {
        /// <summary>How many milestones still ahead are listed under "Next up".</summary>
        private const int MilestonesAheadShown = 3;

        /// <summary>Set by a successful claim: the rebuilt sheet scrolls back to the Empire card instead of the top.</summary>
        private bool _empireBackInView;

        private void BuildEmpireCard(VisualElement sheet)
        {
            if (OpeningQuiet() && G.State.MilestonesUnlocked.Count == 0) return;   // Hud.Mega
            var card = Add(sheet, "inner");
            card.name = "empire-card";
            if (_empireBackInView)
            {
                _empireBackInView = false;
                ScrollIntoView(card);
            }
            Text(card, Strings.T("hud.empire.title"), "h2");

            LiveStatRow(card, Strings.T("hud.empire.systems"), () => Format.Compact(G.State.Systems.Count, 1));
            if (G.FurthestSector() > 1) LiveStatRow(card, Strings.T("hud.empire.sector"), () => Format.Compact(G.FurthestSector(), 1));
            LiveStatRow(card, Strings.T("hud.empire.colonies"), () => Strings.F("hud.empire.colonies_value", G.State.Colonies.Count, G.MaxColonies()));
            LiveStatRow(card, Strings.T("hud.empire.surveyed"), () => Format.Compact(G.State.Stats.Surveys, 1));
            LiveStatRow(card, Strings.T("hud.empire.credits"), () => Format.Amount(G.CreditsEarnedTotal(), Res.Credits));
            LiveStatRow(card, Strings.T("hud.empire.age"), () => Format.Duration(Now - G.State.CreatedMs));
            // One for each weekly event whose third tier was received (v0.20.0). A badge, no bonus.
            LiveStatRow(card, Strings.T("hud.empire.commendations"), () => Format.Compact(G.State.Stats.Commendations, 1));
            TerraformEmpireRow(card);   // Hud.Terraform (v0.21.0): which world is being terraformed

            var head = Add(card, "row");
            Text(head, Strings.T("hud.empire.milestones"), "eyebrow");
            int listed = 0, reached = 0;
            foreach (var def in Milestones.All)
            {
                if (MilestoneHidden(def)) continue;
                listed++;
                if (G.IsMilestoneUnlocked(def.Id)) reached++;
            }
            Text(head, Strings.F("hud.empire.count", reached, listed), "sub");

            // Reached and waiting first, in catalogue order.
            // Show a few claimable milestones at a time so a long-running save doesn't push the rest
            // of the Command tab far down; the next ones appear as these are claimed.
            const int maxShown = 4;
            int shown = 0, waiting = 0;
            foreach (var def in Milestones.All)
            {
                if (MilestoneHidden(def) || !G.MilestoneClaimable(def.Id)) continue;
                if (shown < maxShown) { BuildMilestoneClaim(card, def); shown++; }
                else waiting++;
            }
            if (waiting > 0) Text(card, Strings.F("hud.empire.more_claimable", waiting), "sub gold");

            // Then the few still ahead that are closest to done.
            var ahead = new List<MilestoneDef>();
            foreach (var def in Milestones.All) if (!MilestoneHidden(def) && !G.IsMilestoneUnlocked(def.Id)) ahead.Add(def);
            if (ahead.Count == 0)
            {
                if (G.CountClaimableMilestones() == 0) Text(card, Strings.T("hud.empire.all_done"), "sub good");
                return;
            }
            ahead.Sort((a, b) =>
            {
                int byShare = MilestoneShare(b).CompareTo(MilestoneShare(a));
                return byShare != 0 ? byShare : a.Id.CompareTo(b.Id);
            });
            Text(card, Strings.T("hud.empire.next"), "sub");
            for (int i = 0; i < ahead.Count && i < MilestonesAheadShown; i++) BuildMilestoneAhead(card, ahead[i]);
        }

        /// <summary>A reached milestone with its reward and a Claim button ("milestone-claim-ID").</summary>
        private void BuildMilestoneClaim(VisualElement card, MilestoneDef def)
        {
            int id = def.Id;
            var item = Add(card, "inner");
            var head = Add(item, "row");
            var left = Add(head, "row-left grow");
            Text(left, Strings.MilestoneName(id), "body");
            Text(left, Strings.T("hud.empire.tier." + def.Tier), "chip");
            Btn(head, "milestone-claim-" + id, Strings.T("hud.empire.claim"), "btn-gold btn-small btn-inline", () =>
            {
                if (!_app.Run(G.ClaimMilestone(id, Now), Sfx.Reward)) return;
                _empireBackInView = true;
                if (!Still) HudMotion.Flare(_resbar, HudSkin.Gold);
            });
            Text(item, Strings.MilestoneGoal(def), "sub");
            PerkLine(item, def);
            // v0.31.0: the reward fixed at the first command after the unlock, and "30 min of income" when it grows with income.
            var chips = RewardChips(item, G.MilestoneRewardCredits(id), 0, def.RewardData);
            int minutes = RewardMinutesShown(id);
            if (minutes > 0)
            {
                var chip = Text(chips, Strings.F("hud.reward.minutes", minutes), "chip reward-minutes");
                chip.name = "milestone-minutes-" + id;
            }
        }

        /// <summary>
        /// The minutes of income a milestone's reward is worth (v0.31.0, "30 min of income"): shown when
        /// it has any and the game is old enough for rewards to grow (the reward ramp above 0); else 0.
        /// </summary>
        private int RewardMinutesShown(int id)
        {
            int minutes = G.MilestoneRewardMinutes(id);
            return minutes > 0 && G.RewardRampPermille(Now) > 0 ? minutes : 0;
        }

        /// <summary>
        /// The catch milestones (v0.30.0, kind TransientsCaught) are left out of the list and its count
        /// in a scripted run that does not show the verbs, so the pinned Empire shot is unchanged, and
        /// while Transients are switched off in the rules (GameConfig.TransientsEnabled), when nothing
        /// can be caught and they could never be reached.
        /// </summary>
        private bool MilestoneHidden(MilestoneDef def)
        {
            return def.Kind == MilestoneKind.TransientsCaught && (!VerbsShown || !G.Config.TransientsEnabled);
        }

        /// <summary>What a catch milestone's perk does, under its goal (milestones 42 to 44); nothing for the others.</summary>
        private void PerkLine(VisualElement item, MilestoneDef def)
        {
            if (def.Kind != MilestoneKind.TransientsCaught) return;
            var c = G.Config;
            string line;
            switch (def.Id)
            {
                case 42: line = Strings.F("milestone.perk.42", c.TransientStaySeconds + c.StayBonusSeconds); break;
                case 43: line = Strings.F("milestone.perk.43", Multiple(c.CatchMasteryPermille)); break;
                case 44: line = Strings.F("milestone.perk.44", c.OverdriveSeconds + c.OverdriveBonusSeconds); break;
                default: return;
            }
            Text(item, line, "sub good milestone-perk");
        }

        /// <summary>A milestone still ahead: name, goal, "12 / 25" and a bar, kept current every frame.</summary>
        private void BuildMilestoneAhead(VisualElement card, MilestoneDef def)
        {
            var item = Add(card, null);
            item.style.marginTop = 8;
            var head = Add(item, "row");
            var left = Add(head, "row-left grow");
            Text(left, Strings.MilestoneName(def.Id), "body");
            Text(left, Strings.T("hud.empire.tier." + def.Tier), "chip");
            var row = Add(item, "row");
            Text(row, Strings.MilestoneGoal(def), "sub grow");
            PerkLine(item, def);
            var count = Text(row, "", "sub");
            count.style.marginLeft = 14;
            Live(count, () =>
            {
                var p = G.MilestoneProgress(def);
                return Strings.F("hud.empire.progress", Format.Compact(Math.Min(p[0], p[1]), 1), Format.Compact(p[1], 1));
            });
            Bar(item, "bar-gold", () => MilestoneShare(def) / 1000f);
        }

        /// <summary>How far along a milestone is, in permille (0 to 1000).</summary>
        private long MilestoneShare(MilestoneDef def)
        {
            var p = G.MilestoneProgress(def);
            if (p[1] <= 0) return 1000;
            return Math.Min(1000, Math.Max(0, p[0]) * 1000 / p[1]);
        }

        /// <summary>A name and value row whose value is kept current every frame.</summary>
        private void LiveStatRow(VisualElement parent, string name, Func<string> value)
        {
            var row = Add(parent, "stat-row");
            Text(row, name, "sub");
            var label = Text(row, value(), "body");
            Live(label, value);
        }

        /// <summary>Scrolls the open sheet so the named element is in view. Used by the scripted smoke run.</summary>
        public bool ScrollTo(string name)
        {
            var element = _root.Q(name);
            var scroll = element != null ? element.GetFirstAncestorOfType<ScrollView>() : null;
            if (scroll == null) return false;
            scroll.ScrollTo(element);
            return true;
        }
    }
}
