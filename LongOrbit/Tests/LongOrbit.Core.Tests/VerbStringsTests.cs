using System;
using System.Globalization;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The text of v0.30.0 "Something to catch" (Core/Strings.Verbs.cs and the catch milestone goal):
    /// every key resolves and formats, the copy rules hold (ASCII, no exclamation marks, no
    /// apostrophes, never the retired working title), every count has its "_one" variant, the
    /// reward lines read with the K/M/B/T format, and the odds the Handbook shows add up.
    /// </summary>
    public class VerbStringsTests
    {
        /// <summary>Every key of design 3.9, plus the seam's haptics and scene-launch keys.</summary>
        internal static readonly string[] Keys =
        {
            "verb.overdrive.name", "verb.overdrive.hold", "verb.overdrive.tap", "verb.overdrive.tap_all", "verb.overdrive.ready",
            "verb.overdrive.full", "verb.overdrive.charges", "verb.overdrive.next", "verb.overdrive.left", "verb.overdrive.fired",
            "verb.trade.active", "verb.boost.suffix",
            "verb.transient.kind.1", "verb.transient.kind.2", "verb.transient.kind.3", "verb.transient.kind.4", "verb.transient.kind.5",
            "verb.transient.catch", "verb.transient.left", "verb.transient.first", "verb.transient.welcome", "verb.transient.from_cache",
            "verb.transient.flying", "verb.transient.golden_in", "verb.transient.golden_in_one",
            "verb.transient.range.credits", "verb.transient.range.data", "verb.transient.range.alloy", "verb.transient.range.trade",
            "verb.transient.fixed.credits", "verb.tier.2", "verb.tier.3",
            "job.catch.1", "job.catch.2", "job.catch.3", "job.catch.4", "job.catch.5",
            "verb.caches.badge", "verb.caches.label", "verb.caches.label_one", "verb.caches.open", "verb.caches.opened", "verb.caches.opened_one",
            "verb.coach.transients", "verb.coach.overdrive", "verb.coach.ok",
            "milestone.perk.42", "milestone.perk.43", "milestone.perk.44",
            "hud.settings.music", "hud.settings.autofire", "hud.settings.autofire_note",
            "hud.help.verbs_title", "hud.help.verbs", "hud.help.odds_title", "hud.help.odds", "hud.help.first_comet", "hud.help.tiers",
            "hud.help.golden", "hud.help.golden_in", "hud.help.golden_in_one",
            "away.caches", "away.caches_one", "away.overdrive", "away.overdrive_one",
            "milestone.goal.catches", "milestone.goal.catches_one",
            // The seam's extras (haptics setting, the scene launch).
            "hud.settings.haptics", "hud.settings.haptics_note", "guide.launch.scene",
            // v0.30.0 review: the haptics note without catches, the scene ring's short-tap hint, the guide's way back.
            "hud.settings.haptics_note_plain", "hud.launch.keep_holding_scene", "guide.launch.back",
        };

        /// <summary>The keys that take a count, each with a "_one" variant.</summary>
        private static readonly string[] CountKeys =
        {
            "verb.transient.golden_in", "verb.caches.label", "verb.caches.opened", "hud.help.golden_in", "away.caches", "away.overdrive",
            "milestone.goal.catches",
        };

        [Fact]
        public void EveryVerbKeyResolvesAndFormats()
        {
            foreach (string key in Keys)
            {
                Assert.True(Strings.English.Has(key), key + " is missing");
                string text = Strings.English.F(key, "a", "b", "c", "d", "e");
                Assert.False(string.IsNullOrEmpty(text), key + " is empty");
                Assert.False(StringTable.IsMissing(text), key + " shows as missing");
                Assert.DoesNotContain("{", text);
                Assert.DoesNotContain("}", text);
            }
        }

        [Fact]
        public void TheCopyRulesHold()
        {
            // The old working title never comes back (kept as letters so this file does not carry it).
            string legacy = new string(new[] { 'f', 'r', 'o', 'n', 't', 'i', 'e', 'r' });
            foreach (string key in Keys)
            {
                string text = Strings.English.T(key);
                foreach (char ch in text) Assert.True(ch >= 32 && ch < 127, key + " is not plain ASCII");
                Assert.DoesNotContain("!", text);
                Assert.DoesNotContain("'", text);
                Assert.DoesNotContain(legacy, text.ToLowerInvariant());
            }
            // The calm mode note names what calm mode does to the verbs, and keeps its chime.
            string calm = Strings.English.T("hud.settings.calm_note");
            Assert.Contains("chime", calm);
            Assert.Contains("Transients", calm);
            Assert.Contains("Overdrive", calm);
        }

        [Fact]
        public void EveryCountHasAOneVariant()
        {
            foreach (string key in CountKeys)
            {
                Assert.True(Strings.English.Has(key + "_one"), key + "_one is missing");
                Assert.Equal(key + "_one", Strings.Plural(key, 1));
                Assert.Equal(key, Strings.Plural(key, 0));
                Assert.Equal(key, Strings.Plural(key, 2));
            }
            Assert.Equal("Golden Derelict in 3 catches", Strings.F(Strings.Plural("verb.transient.golden_in", 3), 3));
            Assert.Equal("Golden Derelict on your next catch", Strings.F(Strings.Plural("verb.transient.golden_in", 1), 1));
            Assert.Equal("1 drift cache waiting", Strings.F(Strings.Plural("away.caches", 1), 1));
            Assert.Equal("3 Overdrive charges banked", Strings.F(Strings.Plural("away.overdrive", 3), 3));
            Assert.Equal("Opened a drift cache: +80", Strings.F(Strings.Plural("verb.caches.opened", 1), 1, "+80"));
            Assert.Equal("Catch a Transient", Strings.F(Strings.Plural("milestone.goal.catches", 1), 1));
            Assert.Equal("Catch 15 Transients", Strings.MilestoneGoal(Milestones.Find(42)));
            Assert.Equal("Catch 250 Transients", Strings.MilestoneGoal(Milestones.Find(44)));
            Assert.Equal("milestone.goal.catches", Strings.MilestoneGoalKey(MilestoneKind.TransientsCaught));
            foreach (int id in new[] { 41, 42, 43, 44 }) Assert.False(StringTable.IsMissing(Strings.MilestoneName(id)));
            Assert.Equal("Comet Chaser", Strings.MilestoneName(42));
            Assert.Equal("Overdrive Ace", Strings.MilestoneName(44));
        }

        [Fact]
        public void RewardLinesReadAsCompactAmounts()
        {
            Assert.Equal("Comet hauled in: +960 credits", Strings.F("job.catch.1", Format.Amount(960 * Units.Credits, Res.Credits)));
            Assert.Equal("Pulsar echo recorded: +12.5K data", Strings.F("job.catch.2", Format.Amount(12_500 * Units.Data, Res.Data)));
            Assert.Equal("Derelict salvaged: +45 alloy", Strings.F("job.catch.4", Format.Amount(45 * Units.Alloy, Res.Alloy)));
            Assert.Equal("Golden Derelict salvaged: +45K credits", Strings.F("job.catch.5", Format.Amount(45_000 * Units.Credits, Res.Credits)));
            Assert.StartsWith("Trade convoy met: sales x2 for ", Strings.F("job.catch.3", 2, Format.Duration(120_000)));
            Assert.Equal("+300 to +30K credits", Strings.F("verb.transient.range.credits", Format.Amount(300 * Units.Credits, Res.Credits), Format.Amount(30_000 * Units.Credits, Res.Credits)));
            Assert.Equal("Overdrive: every sale x5 for 30s", Strings.F("verb.overdrive.fired", 5, "30s"));
            Assert.Equal("Fire x3", Strings.F("verb.overdrive.tap_all", 3));
            Assert.Equal("Rich find", Strings.T("verb.tier.2"));
            Assert.Equal("Motherlode", Strings.T("verb.tier.3"));
            for (int k = 1; k <= 5; k++) Assert.Equal(Strings.T("verb.transient.kind." + k), Strings.T("verb.transient.kind." + k).Trim());
        }

        [Fact]
        public void TheOddsShownAddUp()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 1, V029.T0);
            var ci = CultureInfo.InvariantCulture;
            int sum = 0;
            for (int kind = 1; kind <= 4; kind++)
            {
                int p = g.TransientOddsPermille((TransientKind)kind);
                sum += p;
                string line = Strings.F("hud.help.odds", Strings.T("verb.transient.kind." + kind), (p / 10.0).ToString("0.0", ci) + "%");
                Assert.EndsWith("%", line);
            }
            Assert.Equal(1000, sum);
            Assert.Equal("Ice comet: 42.0%", Strings.F("hud.help.odds", Strings.T("verb.transient.kind.1"), (g.TransientOddsPermille(TransientKind.IceComet) / 10.0).ToString("0.0", ci) + "%"));
            int tiers = g.TransientTierOddsPermille(1) + g.TransientTierOddsPermille(2) + g.TransientTierOddsPermille(3);
            Assert.Equal(1000, tiers);
            string tierLine = Strings.F("hud.help.tiers", g.TransientTierOddsPermille(1) / 10 + "%", g.Config.TransientTierMultiplier[1],
                                        g.TransientTierOddsPermille(2) / 10 + "%", g.Config.TransientTierMultiplier[2], g.TransientTierOddsPermille(3) / 10 + "%");
            Assert.Equal("Size: ordinary 70%, Rich find (x3) 25%, Motherlode (x10) 5%", tierLine);
        }
    }
}
