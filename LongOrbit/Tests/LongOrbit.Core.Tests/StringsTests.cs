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

        /// <summary>The v0.28.0 keys the Next strip and the income readout use (defined in Strings.Feel.cs), with their English text.</summary>
        private static readonly string[][] FeelKeys =
        {
            new[] { "fmt.per_second", "{0}/s" },
            new[] { "income.rate", "+{0}/s" },
            new[] { "income.rate_min", "+{0}/min" },
            new[] { "income.made_min", "{0}/min made" },
            new[] { "next.cap.now", "NOW" },
            new[] { "next.cap.soon", "SOON" },
            new[] { "next.cap.horizon", "HORIZON" },
            new[] { "next.eta", "in {0}" },
            new[] { "next.eta.ready", "Ready" },
            new[] { "next.eta.waiting", "Waiting on income" },
            new[] { "next.eta.needs_data", "Needs a working Laboratory" },
            new[] { "next.eta.needs_alloy", "Needs alloy deliveries" },
            new[] { "next.eta.needs_ore", "Needs a working Extractor" },
            new[] { "next.eta.join", "{0}, {1}" },
            new[] { "next.eta.progress", "{0} of {1}" },
            new[] { "next.eta.progress_in", "{0} of {1}, in {2}" },
            new[] { "next.eta.claim", "Ready: tap for {0}" },
            new[] { "next.eta.after", "After {0}" },
            new[] { "next.celebrate", "Done: {0}" },
            new[] { "next.empty", "All caught up" },
            new[] { "next.goal.claim", "Claim {0}" },
            new[] { "next.goal.build", "Build {0}" },
            new[] { "next.goal.upgrade", "{0} Lv {1}" },
            new[] { "next.goal.hauler", "Buy another hauler" },
            new[] { "next.goal.hauler_route", "Assign a hauler" },
            new[] { "next.goal.hauler_upgrade", "Hauler to Lv {0}" },
            new[] { "next.goal.scout", "Buy another scout" },
            new[] { "next.goal.survey", "Survey {0}" },
            new[] { "next.goal.outpost", "Settle {0}" },
            new[] { "next.goal.tier", "Grow {0} to {1}" },
            new[] { "next.goal.research", "Research {0}" },
            new[] { "next.goal.station", "Station Lv {0}" },
            new[] { "next.goal.jump", "Jump to {0}" },
            new[] { "next.goal.jump_drive", "Jump Drive, {0} data" },
            new[] { "next.goal.megaproject", "{0}, stage {1}" },
            new[] { "next.goal.horizon_none", "Chart the galaxy" },
        };

        [Fact]
        public void EveryNextStripAndIncomeKeyResolvesWithItsTextAndFormats()
        {
            foreach (var pair in FeelKeys)
            {
                Assert.True(Strings.English.Has(pair[0]), pair[0] + " is not in the English table");
                Assert.Equal(pair[1], Strings.English.T(pair[0]));
                // Every template takes its arguments through StringTable.F with no braces left over.
                string text = Strings.English.F(pair[0], "x", "y", "z");
                Resolves(text, pair[0]);
                Assert.DoesNotContain("{", text);
            }
            Assert.Equal("+1.6/s", Strings.F("income.rate", Format.Compact(1_600_000, Units.Credits)));
            Assert.Equal("12.5K/s", Strings.F("fmt.per_second", Format.Compact(12_500, 1)));
            Assert.Equal("in 2m 05s", Strings.F("next.eta", Format.Duration(125_000)));
            Assert.Equal("Build an Extractor", Strings.F("next.goal.build", Strings.FacilityWithArticle(FacilityType.Extractor)));
            Assert.Equal("Kepra, Ready", Strings.F("next.eta.join", "Kepra", Strings.T("next.eta.ready")));
            Assert.Equal("12.5K of 30K, in 2m 05s", Strings.F("next.eta.progress_in", Format.Compact(12_500, 1), Format.Compact(30_000, 1), Format.Duration(125_000)));
            Assert.Equal("Ready: tap for +500 credits", Strings.F("next.eta.claim", Strings.F("hud.collect.credits", Format.Compact(500, 1))));
            Assert.Equal("+12/min", Strings.F("income.rate_min", Format.Compact(200_000 * 60, Units.Alloy)));
            // The short titles fit a slot at Normal text (about 20 characters of bold 21px).
            foreach (string key in new[] { "next.goal.hauler_route", "next.empty", "next.goal.horizon_none", "next.goal.hauler", "next.goal.scout" })
                Assert.True(Strings.T(key).Length <= 20, key + " is too long for a Next slot: " + Strings.T(key));
        }

        [Fact]
        public void FeelKeysOfTheHudResolveAndFormat()
        {
            foreach (string key in new[] { "hud.peek.open", "hud.peek.more", "hud.peek.hide", "hud.reveal.eyebrow", "hud.reveal.research.title",
                                           "hud.reveal.research.text", "hud.reveal.mega.title", "hud.reveal.mega.text", "hud.reveal.ok",
                                           "hud.banner.eyebrow", "hud.banner.claim", "hud.collect.join", "hud.collect.none" })
                Resolves(Strings.T(key), key);
            Assert.Equal("Collect all (6)", Strings.F("hud.collect.button", 6));
            Assert.Equal("Collected 6 rewards: +45K credits, +120 data",
                Strings.F("hud.collect.summary", 6, Strings.F("hud.collect.credits", Format.Compact(45_000, 1)) + Strings.T("hud.collect.join")
                                                     + Strings.F("hud.collect.data", Format.Compact(120, 1))));
            Assert.Equal("Contractor and 2 more", Strings.F("hud.banner.more", "Contractor", 2));
            // v0.32.0: rates per second (audit 20).
            Assert.Equal("Ore 0.8 of 1.3/s moved: buy a hauler", Strings.F("hud.fix.mining_haulers", Format.PerSecondNumber(800, Res.Ore), Format.PerSecondNumber(1300, Res.Ore)));
            Assert.Equal("Ore 0.8 of 1.3/s moved: upgrade a hauler", Strings.F("hud.fix.mining_faster", "0.8", "1.3"));
            Assert.Equal("Alloy 6 of 9/s moved: buy a hauler", Strings.F("hud.fix.route_behind_alloy", "6", "9"));
            Assert.Equal("Mining 0.8/s of 1.3/s: full, set a route", Strings.F("hud.fix.mining_no_route", Format.PerSecond(800, Res.Ore), Format.PerSecond(1300, Res.Ore)));
            Assert.Equal("Moving 0.8/s, full loads every trip", Strings.F("hud.fix.route_full", Format.PerSecond(800, Res.Ore)));
            foreach (string key in Strings.English.Keys)
                if (key.StartsWith("hud.fix.", StringComparison.Ordinal)) Assert.DoesNotContain("/min", Strings.English.T(key));
            foreach (string key in new[] { "hud.fix.mining_no_route", "hud.fix.mining_full", "hud.fix.mining_blocked", "hud.fix.smelting_haulers",
                                           "hud.fix.smelting_faster", "hud.fix.smelting_no_route", "hud.fix.smelting_full", "hud.fix.smelting_blocked",
                                           "hud.fix.status_ore_full", "hud.fix.status_ore_faster", "hud.fix.status_ore_no_route", "hud.fix.status_ore_pickup",
                                           "hud.fix.status_ore_blocked", "hud.fix.status_alloy_full", "hud.fix.status_alloy_faster", "hud.fix.status_alloy_no_route",
                                           "hud.fix.status_alloy_pickup", "hud.fix.status_alloy_blocked", "hud.fix.route_behind", "hud.fix.route_behind_faster",
                                           "hud.fix.route_behind_alloy", "hud.fix.route_behind_alloy_faster" })
                Resolves(Strings.F(key, "1/s", "2/s"), key);
            // None of these keys belong to the other v0.28.0 parts' prefixes.
            foreach (string key in Strings.English.Keys)
                if (key.StartsWith("hud.peek.") || key.StartsWith("hud.reveal.") || key.StartsWith("hud.banner.") || key.StartsWith("hud.collect.") || key.StartsWith("hud.fix."))
                    Resolves(Strings.F(key, "a", "b", "c"), key);
        }

        [Fact]
        public void PerMinuteNumberIsThePerMinuteFigureWithoutItsUnit()
        {
            Assert.Equal("60", Format.PerMinuteNumber(1000, Res.Ore));
            Assert.Equal("60/min", Format.PerMinute(1000, Res.Ore));
            Assert.Equal("12K", Format.PerMinuteNumber(200_000, Res.Ore));
        }

        [Fact]
        public void CardLinesFitOneLine()
        {
            // v0.32.0 (audit 18): every key shown by default in a card body fits one line of 44
            // characters with its longest realistic arguments; explanations live behind the (i).
            Assert.True(Strings.CardLineKeys.Length >= 100, "only " + Strings.CardLineKeys.Length + " card line keys");
            var seen = new HashSet<string>();
            var tooLong = new List<string>();
            foreach (string key in Strings.CardLineKeys)
            {
                Assert.True(seen.Add(key), key + " is listed twice");
                Assert.True(Strings.English.Has(key), key + " is not in the English table");
                Assert.False(key.EndsWith(".info", StringComparison.Ordinal), key + ": details are not card lines");
                object[] args;
                if (!Strings.CardLineSamples.TryGetValue(key, out args))
                {
                    // No samples: "999.9K" for each placeholder.
                    int placeholders = 0;
                    while (Strings.English.T(key).Contains("{" + placeholders + "}")) placeholders++;
                    args = new object[placeholders];
                    for (int i = 0; i < placeholders; i++) args[i] = "999.9K";
                }
                string text = Strings.English.F(key, args);
                Resolves(text, key);
                Assert.DoesNotContain("{", text);
                if (text.Length > 44) tooLong.Add(key + " (" + text.Length + "): " + text);
            }
            Assert.True(tooLong.Count == 0, "card lines over 44 characters:\n" + string.Join("\n", tooLong));
            // Every sample belongs to a listed key.
            foreach (string key in Strings.CardLineSamples.Keys) Assert.Contains(key, Strings.CardLineKeys);

            // The names come from the data: the longest of each kind, so no hand-picked sample hides a long one.
            var c = GameConfig.CreateDefault();
            const string world = "Quastania";   // the longest world name WorldGenerator can make: 3 + 4 + 2 letters
            string mega = "", anomaly = "", result = "", needs = "", research = "", eventName = "", step = "", status = "";
            foreach (var m in c.Megaprojects) mega = Longer(mega, Strings.MegaprojectName(m.Id));
            foreach (var a in c.Anomalies)
            {
                anomaly = Longer(anomaly, Strings.F("anomaly.title", Strings.AnomalyKindName(a.Kind), world));
                for (int choice = 1; a.OutcomeNames != null && choice <= a.OutcomeNames.Length; choice++)
                    result = Longer(result, Strings.AnomalyResultName(a.Kind, choice));
            }
            foreach (var r in c.Research)
            {
                research = Longer(research, Strings.ResearchName(r.Id));
                // The card names the first project it waits for, then how many more.
                if (r.Prereqs.Length > 0) needs = Longer(needs, Strings.ResearchName(r.Prereqs[0]));
            }
            foreach (WeeklyEventKind kind in Enum.GetValues(typeof(WeeklyEventKind)))
                if (kind != WeeklyEventKind.None) eventName = Longer(eventName, Strings.EventName(kind));
            foreach (BodyType type in Enum.GetValues(typeof(BodyType)))
                foreach (TerraformAttribute attr in Enum.GetValues(typeof(TerraformAttribute)))
                {
                    if (attr == TerraformAttribute.None) continue;
                    string name = Strings.TerraformStepName(type, attr);
                    if (!StringTable.IsMissing(name)) step = Longer(step, name);
                }
            foreach (AnomalyStatus st in Enum.GetValues(typeof(AnomalyStatus))) status = Longer(status, Strings.AnomalyStatusName(st));
            var worst = new Dictionary<string, string>
            {
                { "hud.queue.item_mega", Strings.F("hud.queue.item_mega", 6, mega, 10) },
                { "hud.queue.item_terraform", Strings.F("hud.queue.item_terraform", 6, world, 4) },
                { "hud.common.open_named", Strings.F("hud.common.open_named", anomaly) },
                { "hud.research.needs", Strings.F("hud.research.needs", needs) },
                { "hud.research.needs_more", Strings.F("hud.research.needs_more", research, 9) },
                { "hud.event.next", Strings.F("hud.event.next", eventName) },
                { "hud.event.last_text", Strings.F("hud.event.last_text", eventName) },
                { "hud.terraform.stage_step", Strings.F("hud.terraform.stage_step", 4, step) },
                { "hud.terraform.busy", Strings.F("hud.terraform.busy", world) },
                { "hud.discoveries.entry (status)", Strings.F("hud.discoveries.entry", status, world) },
                { "hud.discoveries.entry (result)", Strings.F("hud.discoveries.entry", Strings.AnomalyStatusName(AnomalyStatus.Resolved), result) },
                { "hud.fleet.route", Strings.F("hud.fleet.route", world, world, Strings.T("cargo.alloy"), 999) },
                { "hud.fleet.in_orbit", Strings.F("hud.fleet.in_orbit", world) },
                { "hud.fleet.surveying", Strings.F("hud.fleet.surveying", world, "12m 05s") },
                { "hud.route.from", Strings.F("hud.route.from", world) },
                { "hud.terraform.needs_research", Strings.F("hud.terraform.needs_research", research) },
                { "hud.body.orbital_needs", Strings.F("hud.body.orbital_needs", research) },
                { "hud.fleet.vessel_locked", Strings.F("hud.fleet.vessel_locked", research) },
            };
            var over = new List<string>();
            foreach (var kv in worst) if (kv.Value.Length > 44) over.Add(kv.Key + " (" + kv.Value.Length + "): " + kv.Value);
            Assert.True(over.Count == 0, "card lines over 44 characters with the longest names:\n" + string.Join("\n", over));
        }

        private static string Longer(string a, string b) { return b != null && b.Length > a.Length ? b : a; }

        [Fact]
        public void EveryCommissionKindAsksWithItsPlaceAndTarget()
        {
            // v0.32.0 (audit 30): a commission reads as who asks for what, a new line beside its title and goal.
            var g = Game.NewGame(GameConfig.CreateDefault(), 3, T0);
            int first = g.Config.Contracts.Count;
            var kinds = new HashSet<string>();
            for (int n = 0; n < 12; n++)
            {
                g.State.ContractIndex = first + n;
                var c = g.CurrentContract();
                Assert.True(c.IsCommission);
                string ask = Strings.CommissionAsk(c, "Ellun");
                Resolves(ask, "commission " + n + " ask");
                Assert.DoesNotContain("{", ask);
                Assert.StartsWith("Ellun ", ask);
                Assert.Contains(Format.Compact(c.Target, 1), ask);
                Assert.DoesNotContain("!", ask);
                // The Soon slot shows it on one line at a smaller size (Hud.Next): at most 37 characters,
                // the longest world name and a five-character amount included (checked below).
                Assert.True(ask.Length <= 37, ask + " is " + ask.Length + " characters");
                kinds.Add(c.TextKey);
                // The title and goal keep their pinned English.
                Assert.Equal(c.Title, Strings.ContractTitle(c));
                Assert.Equal(c.Goal, Strings.ContractGoal(c));
            }
            Assert.Equal(4, kinds.Count);
            foreach (string kind in new[] { "alloy", "ore", "credits", "data" })
                Assert.True(Strings.English.Has("commission.ask." + kind), "commission.ask." + kind);
            g.State.ContractIndex = first;
            Assert.Equal("Ellun foundry wants 150 alloy", Strings.CommissionAsk(g.CurrentContract(), "Ellun"));
            foreach (string kind in new[] { "alloy", "ore", "credits", "data" })
            {
                string worst = Strings.F("commission.ask." + kind, "Quastania", "999.9K");
                Assert.True(worst.Length <= 37, worst + " is " + worst.Length + " characters");
            }
            // An authored contract keeps its title.
            Assert.Equal("Power Up", Strings.CommissionAsk(g.Config.Contracts[2], "Ellun"));
            Assert.Equal("", Strings.CommissionAsk(null, "Ellun"));
        }

        [Fact]
        public void CleanDeckKeysKeepTheirFrozenEnglish()
        {
            // The v0.32.0 keys the other parts and the scripted checks read, with their English.
            var frozen = new Dictionary<string, string>
            {
                { "fmt.per_second", "{0}/s" }, { "hud.command.seg_station", "Station" }, { "hud.command.seg_goals", "Goals" },
                { "hud.settings.open", "Settings" }, { "hud.settings.help_title", "Help" }, { "hud.settings.game_title", "Your game" },
                { "hud.settings.smooth", "Smooth (60 fps): {0}" }, { "hud.about.version", "Version {0}" },
                { "hud.about.developer_on", "Developer details on" }, { "hud.about.developer_off", "Developer details off" },
                { "hud.card.info", "Details" }, { "hud.card.more", "..." }, { "hud.savecode.copied", "Save code copied" },
                { "hud.savecode.err.newer", "This code is from a newer version of Long Orbit." },
            };
            foreach (var kv in frozen) Assert.Equal(kv.Value, Strings.English.T(kv.Key));
            // About says only what the credits are: saves are no longer "not backed up" (save codes, device backups).
            string about = Strings.English.T("hud.about.text");
            Assert.DoesNotContain("backed up", about);
            Assert.DoesNotContain("{", about);
            // The new keys: ASCII, no exclamation marks, no apostrophes; every card details key ends in ".info".
            foreach (string key in Strings.English.Keys)
            {
                bool clean = key.StartsWith("hud.savecode.", StringComparison.Ordinal) || key.StartsWith("hud.card.", StringComparison.Ordinal)
                             || key.StartsWith("commission.ask.", StringComparison.Ordinal) || key.EndsWith(".info", StringComparison.Ordinal)
                             || key.StartsWith("hud.command.seg_", StringComparison.Ordinal) || key.StartsWith("hud.about.", StringComparison.Ordinal);
                if (!clean) continue;
                string text = Strings.English.T(key);
                foreach (char c in text) Assert.True(c >= 32 && c < 127, key + " is not plain ASCII");
                Assert.DoesNotContain("!", text);
                Assert.DoesNotContain("'", text);
            }
            foreach (string key in new[] { "hud.colony.info", "hud.fleet.info", "hud.route.info", "hud.research.info", "hud.queue.info", "hud.terraform.info", "hud.discoveries.info" })
                Resolves(Strings.English.F(key, "a"), key);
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
