using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The string table: every key the rules use resolves in English, formatting is culture-invariant
    /// and never throws, and a missing key shows as "[key]". These tests never change the global table
    /// (other classes run in parallel and read English); see StringsSwitchTests for that.
    /// </summary>
    public class StringsTests
    {
        private const long T0 = 1_800_000_000_000;

        private static void Resolves(string text, string what)
        {
            Assert.False(string.IsNullOrEmpty(text), what + " is empty");
            Assert.False(StringTable.IsMissing(text), what + " is missing: " + text);
        }

        [Fact]
        public void EnglishIsTheDefaultLeftToRightTable()
        {
            Assert.Equal("en", Strings.English.Language);
            Assert.False(Strings.English.RightToLeft);
            Assert.False(Strings.IsRightToLeft);
            Assert.True(Strings.English.Count > 300, "only " + Strings.English.Count + " English entries");
        }

        [Fact]
        public void EnglishTableHasNoDuplicateKeysAndEveryTemplateFormats()
        {
            Assert.Empty(Strings.English.Duplicates);
            var args = new object[] { "a", "b", "c", "d", "e", "f" };
            foreach (string key in Strings.English.Keys)
            {
                Assert.Matches("^[a-z][a-z0-9_]*(\\.[a-z0-9_]+)+$", key);
                string text = Strings.English.F(key, args);
                Resolves(text, key);
                Assert.DoesNotContain("{", text);
                Assert.DoesNotContain("}", text);
            }
        }

        [Fact]
        public void EveryFacilityResearchAndContractResolvesToItsEnglishDefinition()
        {
            var c = GameConfig.CreateDefault();
            foreach (FacilityType type in Enum.GetValues(typeof(FacilityType)))
            {
                if (type == FacilityType.None) continue;
                var def = c.Facilities[type];
                Assert.Equal(def.Name, Strings.FacilityName(type));
                Assert.Equal(def.Blurb, Strings.FacilityBlurb(type));
                Resolves(Strings.FacilityWithArticle(type), type + " with article");
            }
            Assert.Equal("a Generator", Strings.FacilityWithArticle(FacilityType.Generator));
            Assert.Equal("an Extractor", Strings.FacilityWithArticle(FacilityType.Extractor));

            foreach (var def in c.Research)
            {
                Assert.Equal(def.Name, Strings.ResearchName(def.Id));
                Assert.Equal(def.Blurb, Strings.ResearchBlurb(def.Id));
            }
            Assert.Equal("Jump Drive", Strings.ResearchName(GameConfig.ResearchJumpDrive));

            foreach (var def in c.Contracts)
            {
                Assert.Equal(def.Title, Strings.ContractTitle(def));
                Assert.Equal(def.Goal, Strings.ContractGoal(def));
            }
            Assert.Equal("Power Up", Strings.ContractTitle(c.Contracts[2]));
        }

        [Fact]
        public void EveryCommissionKindResolvesInEveryRound()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 3, T0);
            int first = g.Config.Contracts.Count;
            var titles = new HashSet<string>();
            for (int n = 0; n < 12; n++)
            {
                g.State.ContractIndex = first + n;
                var c = g.CurrentContract();
                Assert.True(c.IsCommission);
                string title = Strings.ContractTitle(c), goal = Strings.ContractGoal(c);
                Resolves(title, "commission " + n + " title");
                Resolves(goal, "commission " + n + " goal");
                Assert.Equal(c.Title, title);
                Assert.Equal(c.Goal, goal);
                Assert.Contains(c.Target.ToString(CultureInfo.InvariantCulture), goal);
                titles.Add(title);
            }
            Assert.Equal(12, titles.Count);

            g.State.ContractIndex = first;
            Assert.Equal("Alloy Shipment", Strings.ContractTitle(g.CurrentContract()));
            Assert.Equal("Deliver 150 alloy to the station.", Strings.ContractGoal(g.CurrentContract()));
            g.State.ContractIndex = first + 3;
            Assert.Equal("Research Push", g.CurrentContract().Title);
            Assert.Equal("Produce 150 research data in your laboratories.", g.CurrentContract().Goal);
            g.State.ContractIndex = first + 4;
            Assert.Equal("Alloy Shipment II", g.CurrentContract().Title);
            Assert.Equal("Deliver 203 alloy to the station.", g.CurrentContract().Goal);
            g.State.ContractIndex = first + 9;
            Assert.Equal("Ore Quota III", g.CurrentContract().Title);
        }

        [Fact]
        public void EveryErrorAndLimitHasText()
        {
            foreach (Err e in Enum.GetValues(typeof(Err))) Resolves(Format.ErrorText(e), "error " + e);
            foreach (LimitReason r in Enum.GetValues(typeof(LimitReason))) Resolves(Format.LimitText(r), "limit " + r);
            Assert.Equal("Done", Format.ErrorText(Err.Ok));
            Assert.Equal("Not enough credits", Format.ErrorText(Err.InsufficientCredits));
            Assert.Equal("Invalid request", Format.ErrorText(Err.InvalidArgument));
            Assert.Equal("Already at the maximum level", Format.ErrorText(Err.MaxLevel));
            Assert.Equal("Out of ore", Format.LimitText(LimitReason.NoInput));
            Assert.Equal("Running", Format.LimitText(LimitReason.None));
        }

        [Fact]
        public void LocationNamesAndJobReportsResolve()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 3, T0);
            Assert.Equal("Station", g.LocName(0));
            Assert.Equal("Unknown", g.LocName(987654));

            Assert.Equal("Extractor Lv 2 ready on Kepra", Strings.F("job.facility_ready", Strings.FacilityName(FacilityType.Extractor), 2, "Kepra"));
            Assert.Equal("Research complete: Jump Drive", Strings.F("job.research_complete", Strings.ResearchName(GameConfig.ResearchJumpDrive)));
            Assert.Equal("Scout arrived at Vostan", Strings.F("job.scout_arrived", "Vostan"));
            Assert.Equal("Scout reached Kepra", Strings.F("job.scout_reached", "Kepra"));
            Assert.Equal("Command station upgraded to level 4", Strings.F("job.station_upgraded", 4));
        }

        [Fact]
        public void NumberFormatsComeFromTheTableUnchanged()
        {
            Assert.Equal("45s", Format.Duration(45_000));
            Assert.Equal("2m 05s", Format.Duration(125_000));
            Assert.Equal("2h 03m", Format.Duration((2 * 3600 + 3 * 60) * 1000L));
            Assert.Equal("3d 4h", Format.Duration((76 * 3600) * 1000L));
            Assert.Equal("25%", Format.Percent(255));
            Assert.Equal("60/min", Format.PerMinute(1000, Res.Ore));
            Assert.Equal("12.5K", Format.Compact(12_500, 1));
            Assert.Equal("-3.2M", Format.Compact(-3_200_000, 1));
            Assert.Equal("1.5B", Format.Compact(1_500_000_000, 1));
            Assert.Equal("7T", Format.Compact(7_000_000_000_000, 1));
        }

        [Fact]
        public void FormattingFillsArgumentsCultureInvariant()
        {
            Assert.Equal("CONTRACT 3 OF 16", Strings.F("hud.contract.number", 3, 16));
            Assert.Equal("Send scout  -  20s", Strings.F("hud.body.send_scout", 20));
            Assert.Equal("Galaxy map  -  4 systems open across 2 sectors. Tap a star.", Strings.F("hud.galaxy.hint_many_sectors", 4, 2));
            // Unused trailing arguments are fine (one key of a pair may use fewer).
            Assert.Equal("Galaxy map  -  1 system open. Tap a star.", Strings.F("hud.galaxy.hint_one", 1, 1));

            var saved = Thread.CurrentThread.CurrentCulture;
            try
            {
                // A culture with its own digits, separators and minus sign must not leak into the text.
                Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");
                Assert.Equal("1234567 / -5", Strings.F("hud.common.of_cap", 1234567, -5));
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Assert.Equal("12.5K", Format.Compact(12_500, 1));
                Assert.Equal("2m 05s", Format.Duration(125_000));
                Assert.Equal("1.5 / 2.5", Strings.F("hud.common.of_cap", 1.5, 2.5));
            }
            finally { Thread.CurrentThread.CurrentCulture = saved; }
        }

        [Fact]
        public void EveryLoadingStepHasItsOwnShortLine()
        {
            Assert.Equal(9, Strings.LoadingSteps.Length);
            var lines = new HashSet<string>();
            foreach (string step in Strings.LoadingSteps)
            {
                Assert.Equal("loading.step." + step, Strings.LoadingStepKey(step));
                string line = Strings.T(Strings.LoadingStepKey(step));
                Resolves(line, "loading step " + step);
                // One line under the progress bar, also at the largest text size.
                Assert.True(line.Length <= 30, "loading step " + step + " is " + line.Length + " characters: " + line);
                Assert.True(lines.Add(line), "two loading steps share the line: " + line);
            }
            Assert.Equal("Reading your save", Strings.T("loading.step.save"));
            Assert.Equal("Long Orbit", Strings.T("loading.title"));
            Assert.Equal("42%", Strings.F("loading.percent", 42));
            Assert.Equal("100%", Strings.F("loading.percent", 100));
            Resolves(Strings.T("loading.error"), "loading error line");
            Resolves(Strings.T("loading.retry"), "loading retry button");
        }

        [Fact]
        public void MissingKeysShowAsTheKeyInBracketsAndNeverThrow()
        {
            Assert.Equal("[no.such.key]", Strings.T("no.such.key"));
            Assert.Equal("[no.such.key]", Strings.F("no.such.key", 1, 2));
            Assert.Equal("[]", Strings.T(null));
            Assert.Equal("[]", Strings.F(null));
            Assert.True(StringTable.IsMissing(Strings.T("no.such.key")));
            Assert.False(StringTable.IsMissing("Claim reward"));
            Assert.False(StringTable.IsMissing("[x"));

            // A template that wants more arguments than it gets is a gap too, not an exception.
            Assert.Equal("[hud.contract.number]", Strings.F("hud.contract.number", 3));
            Assert.Equal("[hud.contract.number]", Strings.F("hud.contract.number", (object[])null));
        }

        [Fact]
        public void ATableInstanceKeepsItsFirstTextAndReportsDuplicates()
        {
            var t = new StringTable("ar", true)
                .Add("hud.tab.map", "\u062E\u0631\u064A\u0637\u0629")
                .Add("hud.tab.map", "second")
                .Add("bad.template", "{0} and {1");
            Assert.True(t.RightToLeft);
            Assert.Equal("\u062E\u0631\u064A\u0637\u0629", t.T("hud.tab.map"));
            Assert.Equal(new[] { "hud.tab.map" }, t.Duplicates);
            Assert.Equal("[bad.template]", t.F("bad.template", 1, 2));
            Assert.Equal("[hud.tab.fleet]", t.T("hud.tab.fleet"));
            Assert.True(t.Has("hud.tab.map"));
            Assert.False(t.Has("hud.tab.fleet"));
        }
    }

    [CollectionDefinition("Global string table", DisableParallelization = true)]
    public class GlobalStringTableCollection { }

    /// <summary>Switches the global table, so it runs alone (no other test sees the change) and always switches back.</summary>
    [Collection("Global string table")]
    public class StringsSwitchTests
    {
        [Fact]
        public void SetTableChangesEveryLookupUntilEnglishIsRestored()
        {
            var arabic = new StringTable("ar", true)
                .Add("hud.tab.map", "\u062E\u0631\u064A\u0637\u0629")
                .Add("fmt.seconds", "{0} \u062B");
            try
            {
                Strings.SetTable(arabic);
                Assert.True(Strings.IsRightToLeft);
                Assert.Equal("\u062E\u0631\u064A\u0637\u0629", Strings.T("hud.tab.map"));
                Assert.Equal("45 \u062B", Format.Duration(45_000));
                Assert.Equal("[hud.tab.fleet]", Strings.T("hud.tab.fleet"));
            }
            finally { Strings.SetTable(null); }
            Assert.False(Strings.IsRightToLeft);
            Assert.Equal("Map", Strings.T("hud.tab.map"));
            Assert.Same(Strings.English, Strings.Current);
        }
    }
}
