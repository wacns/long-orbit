using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// v0.29.1 "Hands on", the strings (Strings.HandsOn.cs): every key of the release with its exact
    /// English text, the formats the HUD fills in (banner titles, ladder lines, the mined rate, the
    /// income roll), the reworded selling note, the "Lv" site labels, and the v0.29.0 hold hint left
    /// untouched. The other parts of the release build against these texts.
    /// </summary>
    public class HandsOnStringsTests
    {
        private static readonly string[][] HandsOnKeys =
        {
            new[] { "hud.banner.breakpoint_eyebrow", "Breakpoint reached" },
            new[] { "hud.banner.breakpoint", "{0}: x2 {1}, x2 cargo" },
            new[] { "hud.banner.breakpoint_power", "{0}: x2 power" },
            new[] { "hud.banner.breakpoint_output", "{0}: x2 {1}" },
            new[] { "hud.banner.breakpoint_hauler", "{0}: x2 cargo" },
            new[] { "hud.banner.breakpoint_where", "On {0}" },
            new[] { "hud.banner.breakpoint_hauler_where", "Hauler {0}" },
            new[] { "hud.banner.breakpoint_more", "{0} more breakpoints" },
            new[] { "hud.banner.breakpoint_more_one", "1 more breakpoint" },
            new[] { "hud.banner.breakpoint_where_more", "{0}, {1}" },
            new[] { "hud.banner.word.ore", "ore" },
            new[] { "hud.banner.word.alloy", "alloy" },
            new[] { "hud.banner.word.data", "data" },
            new[] { "hud.banner.word.gas", "gas income" },
            new[] { "hud.income.roll", "<s>+{0}</s>  +{1}/s" },
            new[] { "hud.colonies.seg_list", "Colonies" },
            new[] { "hud.colonies.seg_upgrades", "Upgrades" },
            new[] { "hud.upgrades.facility", "{0} Lv {1}" },
            new[] { "hud.upgrades.hauler", "Hauler {0} Lv {1}" },
            new[] { "hud.upgrades.buy", "Buy" },
            new[] { "hud.upgrades.buy_to", "To Lv {0}" },
            new[] { "hud.upgrades.order", "Biggest income gain for your credits first" },
            new[] { "hud.upgrades.none", "Build a facility to see its upgrades here." },
            new[] { "hud.upgrades.no_route", "No route" },
            new[] { "hud.ladder.level", "Lv {0}" },
            new[] { "hud.ladder.to_breakpoint", "{0} levels to {1}: {2}" },
            new[] { "hud.ladder.to_breakpoint_one", "1 level to {0}: {1}" },
            new[] { "hud.ladder.building", "Building {0}" },
            new[] { "hud.ladder.cost", "for {0}" },
            new[] { "hud.ladder.top", "Top of the ladder" },
            new[] { "hud.ladder.pips_text", "{0}/{1}" },
            new[] { "hud.buy.to_breakpoint", "To {0}" },
            new[] { "hud.res.flow", "+{0}/s" },
            new[] { "hud.res.flow_min", "+{0}/min" },
            new[] { "hud.res.mined", "mined" },
            new[] { "hud.res.refined", "refined" },
            new[] { "hud.launch.keep_holding_tap", "Keep holding, or tap Launch now" },
            new[] { "hud.quality.auto_low", "Graphics set to Low for smoother play. You can change it in Settings." },
            new[] { "hud.quality.tier_low", "Graphics set to Low for this phone. You can change it in Settings." },
        };

        [Fact]
        public void EveryHandsOnKeyHasItsExactTextAndFormats()
        {
            Assert.Equal(39, HandsOnKeys.Length);
            foreach (var pair in HandsOnKeys)
            {
                string key = pair[0];
                Assert.True(Strings.English.Has(key), key + " is missing");
                Assert.Equal(pair[1], Strings.English.T(key));
                string text = Strings.English.F(key, "A", "B", "C");
                Assert.False(string.IsNullOrEmpty(text), key + " is empty");
                Assert.False(StringTable.IsMissing(text), key + " shows as missing");
                Assert.DoesNotContain("{", text);
                Assert.DoesNotContain("}", text);
            }
        }

        [Fact]
        public void TheTableHasNoDuplicatesAndNeverTheRetiredTitle()
        {
            Assert.Empty(Strings.English.Duplicates);
            // The old working title never comes back (kept as letters so this file does not carry it).
            string legacy = new string(new[] { 'f', 'r', 'o', 'n', 't', 'i', 'e', 'r' });
            foreach (string key in Strings.English.Keys)
                Assert.DoesNotContain(legacy, Strings.English.T(key).ToLowerInvariant());
        }

        [Fact]
        public void BannerTitlesNameTheBreakpointInCapitals()
        {
            string drills = Strings.BreakpointName(FacilityType.Extractor, 5).ToUpperInvariant();
            Assert.Equal("TWIN DRILLS", drills);
            Assert.Equal("TWIN DRILLS: x2 ore, x2 cargo", Strings.English.F("hud.banner.breakpoint", drills, Strings.English.T("hud.banner.word.ore")));
            Assert.Equal("TWIN CRUCIBLES: x2 alloy, x2 cargo",
                Strings.English.F("hud.banner.breakpoint", Strings.BreakpointName(FacilityType.Refinery, 5).ToUpperInvariant(), Strings.English.T("hud.banner.word.alloy")));
            Assert.Equal("TWIN CORES: x2 power", Strings.English.F("hud.banner.breakpoint_power", Strings.BreakpointName(FacilityType.Generator, 5).ToUpperInvariant()));
            Assert.Equal("QUANTUM STACK: x2 data",
                Strings.English.F("hud.banner.breakpoint_output", Strings.BreakpointName(FacilityType.Laboratory, 10).ToUpperInvariant(), Strings.English.T("hud.banner.word.data")));
            Assert.Equal("TWIN SCOOPS: x2 gas income",
                Strings.English.F("hud.banner.breakpoint_output", Strings.BreakpointName(FacilityType.Harvester, 5).ToUpperInvariant(), Strings.English.T("hud.banner.word.gas")));
            Assert.Equal("TWIN HOLDS: x2 cargo", Strings.English.F("hud.banner.breakpoint_hauler", Strings.HaulerBreakpointName(4).ToUpperInvariant()));
            Assert.Equal("On Kepra", Strings.English.F("hud.banner.breakpoint_where", "Kepra"));
            Assert.Equal("Hauler 2", Strings.English.F("hud.banner.breakpoint_hauler_where", 2));
        }

        [Fact]
        public void LadderAndUpgradeRowsReadAsDesigned()
        {
            // The ladder says what the breakpoint does, so a new player sees why it is worth saving for.
            Assert.Equal("2 levels to TWIN DRILLS: x2 ore, x2 ore cargo",
                Strings.English.F("hud.ladder.to_breakpoint", 2, "TWIN DRILLS", Strings.BreakpointEffect(FacilityType.Extractor)));
            Assert.Equal("1 level to TWIN HOLDS: x2 cargo", Strings.English.F("hud.ladder.to_breakpoint_one", "TWIN HOLDS", Strings.HaulerBreakpointEffect()));
            Assert.Equal("Building TWIN DRILLS", Strings.English.F("hud.ladder.building", "TWIN DRILLS"));
            Assert.Equal("To Lv 8", Strings.English.F("hud.upgrades.buy_to", 8));
            // Breakpoints joined to one banner are counted on its second line, never in the title.
            Assert.Equal("On Kepra, 2 more breakpoints",
                Strings.English.F("hud.banner.breakpoint_where_more", Strings.English.F("hud.banner.breakpoint_where", "Kepra"), Strings.English.F("hud.banner.breakpoint_more", 2)));
            Assert.Equal("1 more breakpoint", Strings.English.T("hud.banner.breakpoint_more_one"));
            Assert.Equal("Lv 3", Strings.English.F("hud.ladder.level", 3));
            Assert.Equal("3/5", Strings.English.F("hud.ladder.pips_text", 3, 5));
            Assert.Equal("To Twin Drills", Strings.English.F("hud.buy.to_breakpoint", Strings.BreakpointName(FacilityType.Extractor, 5)));
            Assert.Equal("Extractor Lv 4", Strings.English.F("hud.upgrades.facility", Strings.FacilityName(FacilityType.Extractor), 4));
            Assert.Equal("Hauler 2 Lv 3", Strings.English.F("hud.upgrades.hauler", 2, 3));
        }

        [Fact]
        public void RatesUseTheCompactNumberFormatOfTheIncomeReadout()
        {
            // The same call income.rate uses (Hud.Next: Format.Compact at the credits scale).
            Assert.Equal("+12.5K/s", Strings.English.F("hud.res.flow", Format.Compact(12_500 * Units.Credits, Units.Credits)));
            Assert.Equal(Strings.English.F("income.rate", Format.Compact(12_500 * Units.Credits, Units.Credits)),
                         Strings.English.F("hud.res.flow", Format.Compact(12_500 * Units.Credits, Units.Credits)));
            Assert.Equal("+3.2M/s", Strings.English.F("hud.res.flow", Format.Compact(3_200_000 * Units.Ore, Units.Ore)));
            Assert.Equal("+4.5/s", Strings.English.F("hud.res.flow", Format.Compact(4_500, Units.Ore)));
            Assert.Equal("+48/min", Strings.English.F("hud.res.flow_min", Format.Compact(48 * Units.Alloy, Units.Alloy)));
            // The roll after a breakpoint: the old rate struck through, then the new one.
            Assert.Equal("<s>+12.5K</s>  +25K/s",
                Strings.English.F("hud.income.roll", Format.Compact(12_500 * Units.Credits, Units.Credits), Format.Compact(25_000 * Units.Credits, Units.Credits)));
        }

        [Fact]
        public void SiteLabelsCarryTheLevel()
        {
            Assert.Equal("Extractor Lv 6", Strings.English.F("world.site.facility", "Extractor", 6));
            Assert.Equal("Generator Lv 1", Strings.English.F("world.site.facility", Strings.FacilityName(FacilityType.Generator), 1));
        }

        [Fact]
        public void TheSellingNoteNoLongerApologises()
        {
            string tip = Strings.English.T("tip.selling");
            Assert.Equal("Ore sells the moment it docks. The top bar shows how fast you mine it.", tip);
            Assert.DoesNotContain("stays at 0", tip);
            Assert.Contains("top bar", tip);
        }

        [Fact]
        public void TheHoldHintOfTheOpeningIsUnchanged()
        {
            // OpeningTests pins hud.launch.keep_holding; the short-tap hint is a new key beside it.
            Assert.Equal("Keep holding to launch", Strings.English.T("hud.launch.keep_holding"));
            Assert.NotEqual(Strings.English.T("hud.launch.keep_holding"), Strings.English.T("hud.launch.keep_holding_tap"));
        }
    }
}
