using System;
using System.Collections.Generic;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The text of v0.31.0 "Climb past 10" (Strings.Ladders.cs): every key ASCII with no
    /// apostrophes, warm wording only on reward moments, no duplicate keys, the retired working title
    /// nowhere, numbers that match the rules, and banner lines that fit a portrait screen with the
    /// longest names.
    /// </summary>
    public class LadderStringsTests
    {
        /// <summary>The keys of AddLadders, in a table of their own.</summary>
        private static StringTable Ladders()
        {
            var t = new StringTable("en", false);
            Strings.AddLadders(t);
            return t;
        }

        private static readonly HashSet<string> Warm = new HashSet<string> { "hud.era.text.3", "hud.era.text.4", "hud.refit.continue", "hud.climb.done", "hud.climb.done_one" };

        [Fact]
        public void LadderTextIsAsciiAndWarmOnlyOnRewards()
        {
            var t = Ladders();
            Assert.Empty(t.Duplicates);
            Assert.Empty(Strings.English.Duplicates);
            Assert.True(t.Count >= 80, "keys: " + t.Count);
            // The game's retired working title, spelled out so this file never contains it.
            string retired = new string(new[] { 'f', 'r', 'o', 'n', 't', 'i', 'e', 'r' });
            foreach (string key in t.Keys)
            {
                string text = t.T(key);
                Assert.Equal(text, Strings.English.T(key));   // registered in English as written
                Assert.False(string.IsNullOrEmpty(text), key);
                foreach (char c in text) Assert.True(c >= 32 && c < 127, key + " is not ASCII");
                Assert.DoesNotContain("'", text);
                Assert.DoesNotContain(retired, text.ToLowerInvariant());
                Assert.DoesNotContain(retired, key.ToLowerInvariant());
                bool warm = Warm.Contains(key) || key.StartsWith("job.ladder.", StringComparison.Ordinal);
                Assert.True(text.Contains("!") == warm, key + ": warm wording only on rewards");
            }
            // v0.29.1 owns "Top of the ladder"; this release reuses it and adds no second one.
            Assert.False(t.Has("hud.ladder.top"));
            Assert.True(Strings.English.Has("hud.ladder.top"));
            Assert.False(t.Has("hud.ladder.level"));
        }

        [Fact]
        public void EveryLadderKeyFormats()
        {
            var t = Ladders();
            foreach (string key in t.Keys)
            {
                string text = Strings.English.F(key, "Kessa", "3", "4", "5");
                Assert.False(StringTable.IsMissing(text), key);
                Assert.DoesNotContain("{", text);
                Assert.DoesNotContain("}", text);
            }
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester })
                foreach (int level in new[] { 15, 20, 25 })
                {
                    Assert.False(StringTable.IsMissing(Strings.BreakpointName(type, level)), type + " " + level);
                    Assert.False(StringTable.IsMissing(Strings.BreakpointReached(type, level, "Kessa")), type + " " + level);
                    Assert.Contains("Kessa", Strings.BreakpointReached(type, level, "Kessa"));
                    Assert.False(StringTable.IsMissing(Strings.BreakpointEffect(type, level)));
                }
            for (int era = 1; era <= 4; era++) Assert.False(StringTable.IsMissing(Strings.EraName(era)));
            Assert.Equal("Titan Hull", Strings.HaulerBreakpointName(12));
        }

        [Fact]
        public void TheNumbersInTheTextAreTheRules()
        {
            var c = GameConfig.CreateDefault();
            string percent = (c.ExpansionPermille / 10).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
            Assert.Contains(percent, Strings.T("hud.mega.expansion"));
            Assert.Contains(percent, Strings.T("next.goal.expansion"));
            Assert.Equal("Expansion 3 complete: every sale +4%", Strings.F("job.expansion_done", 3, c.ExpansionPermille / 10));
            string sinks = "x" + c.SinkPricePermille / 1000;
            Assert.Contains(sinks, Strings.T("hud.refit.sinks"));
            Assert.Contains(sinks, Strings.T("hud.station.gain_sinks"));
            Assert.Contains("Lv " + c.SinkScaleFromStation, Strings.T("hud.refit.sale_ahead"));
            Assert.Contains("x" + c.StationSalePermille / 1000, Strings.T("hud.refit.sinks"));
            Assert.Contains("x" + c.StationSaleTopPermille / 1000, Strings.T("hud.era.text.4"));
            // "Levels 8 to 10 now cost up to 66% less": the largest cut of a level 8-10 price.
            var v029 = Pacing.PacingReport.V029Config();
            long best = 0;
            foreach (var type in c.Facilities.Keys)
                for (int level = c.UpgradeEaseFromLevel; level <= 10; level++)
                    best = Math.Max(best, 100 - c.CostCredits(c.Facilities[type], level) * 100 / v029.CostCredits(v029.Facilities[type], level));
            Assert.Equal(66, best);
            Assert.Contains(best + "%", Strings.T("hud.refit.cheaper"));
            Assert.Contains("10%", Strings.T("hud.refit.rules"));
            Assert.Equal(1100, c.LadderLevelPermille);
            Assert.Contains("+50%", Strings.T("breakpoint.effect_ladder.extractor"));
            Assert.Equal(1500, c.LadderBreakpointPermille);
            // Deep-space trade ships off in v0.31.0 (no banner); the text at the designed value:
            Assert.Equal("New sector: sales +8%", Strings.F("hud.banner.sector_depth", (SectorDepthTests.Designed - 1000) / 10));
        }

        [Fact]
        public void TheBannerSubFitsPortraitWithTheLongestNames()
        {
            // The banner's title is one line (at most 40 characters) and its sub two lines of 36.
            string longestName = "", longestEffect = "", longestFacility = "";
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester })
            {
                if (Strings.FacilityName(type).Length > longestFacility.Length) longestFacility = Strings.FacilityName(type);
                if (Strings.BreakpointEffect(type, 15).Length > longestEffect.Length) longestEffect = Strings.BreakpointEffect(type, 15);
                foreach (int level in new[] { 15, 20, 25 })
                    if (Strings.BreakpointName(type, level).Length > longestName.Length) longestName = Strings.BreakpointName(type, level);
            }
            Assert.Equal("Jet Stream Array", longestName);
            // The world name is capped at 14 characters plus "..." (Strings.ShortName).
            string world = Strings.ShortName("Abcdefghijklmnopqrstuvwxyz");
            Assert.Equal(17, world.Length);
            Assert.True(Strings.F("hud.banner.ladder_more", longestName, 11).Length <= 40, Strings.F("hud.banner.ladder_more", longestName, 11));
            Assert.True(longestName.Length <= 40);
            string gain = Strings.F("hud.banner.ladder_gain", longestFacility, world, 999);
            Assert.True(gain.Length <= 72, gain);
            // The effect sub names each facility with its own effect.
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester })
            {
                string effect = Strings.F("hud.banner.ladder_effect", Strings.FacilityName(type), world, Strings.BreakpointEffect(type, 15));
                Assert.True(effect.Length <= 72, effect + " (" + effect.Length + ")");
            }
            string toast = Strings.F("hud.ladder.toast", longestName, world);
            Assert.True(toast.Length <= 40, toast);
            for (int era = 2; era <= 4; era++)
            {
                string banner = Strings.F("hud.era.banner", Strings.T("hud.era.text." + era), Strings.T("hud.era.tap"));
                Assert.True(banner.Length <= 2 * 48, banner);
            }
        }

        /// <summary>
        /// The ladder bar's segment line says the output change once, with the facility's own noun,
        /// and adds only what else the breakpoint changes (review of v0.31.0); a hauler's is cargo.
        /// </summary>
        [Fact]
        public void TheSegmentLineSaysTheOutputOnce()
        {
            Assert.Equal("To Lv 15: +120% ore, x2 ore cargo, x2 power draw", Strings.LadderSegment(FacilityType.Extractor, 15, 120));
            Assert.Equal("To Lv 5: +46% ore, x2 ore cargo", Strings.LadderSegment(FacilityType.Extractor, 5, 46));
            Assert.Equal("To Lv 20: +61% alloy, x2 alloy cargo, x2 power draw", Strings.LadderSegment(FacilityType.Refinery, 20, 61));
            Assert.Equal("To Lv 10: +80% gas income", Strings.LadderSegment(FacilityType.Harvester, 10, 80));
            Assert.Equal("To Lv 25: +61% gas income, x2 power draw", Strings.LadderSegment(FacilityType.Harvester, 25, 61));
            Assert.Equal("To Lv 15: +61% power", Strings.LadderSegment(FacilityType.Generator, 15, 61));
            Assert.Equal("To Lv 12: +117% cargo", Strings.HaulerLadderSegment(12, 117));
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester })
                foreach (int level in new[] { 5, 10, 15, 20, 25 })
                {
                    string line = Strings.LadderSegment(type, level, 999);
                    Assert.DoesNotContain("output", line);
                    Assert.Equal(1, line.Split('%').Length - 1);   // one percentage
                    Assert.True(line.Length <= 52, line);
                }
        }
    }
}
