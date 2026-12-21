using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// Writes the full pacing report behind docs/BALANCE.md: five seeds (PacingTests.Seeds), three
    /// player profiles, 30 days, before and after the latest balance change (v0.31.0: "Climb past 10";
    /// before is PacingReport.V029Config, or V027Config with LONGORBIT_PACING_BEFORE=v027), then the
    /// station-first player (PacingBot.StationFirst) on the same rules. Every run prints its day table,
    /// the v0.31.0 day fields (claims, income-raising events, the next sink, Generators, power, the
    /// deepest sector, every multiplier row) and the ladders; each section ends with the opening's
    /// target-curve numbers, the measures behind every band (min-max per profile) and which bands pass.
    /// Off by default (it takes about a minute); run it with LONGORBIT_PACING_REPORT set to an output file:
    ///   $env:LONGORBIT_PACING_REPORT = "$PWD\pacing.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter WriteFullReport
    /// LONGORBIT_PACING_DAYS shortens the run. LONGORBIT_PACING_SET changes GameConfig fields of the
    /// "after" rules for a tuning run, e.g. "ExpansionPermille=50,SectorDepthPermille=1060" (ApplySet);
    /// SweepV031 compares several such variants.
    /// </summary>
    public class PacingReport
    {
        /// <summary>
        /// The balance before the v0.14.0 pass, for comparison. The one change a config cannot
        /// undo is the Architect milestone's target (Milestones are static), which does not affect pacing.
        /// </summary>
        public static GameConfig BaselineConfig()
        {
            var c = V015Config();
            c.UpgradeSteepGrowthPermille = 1000;
            c.StationSteepGrowthPermille = 1000;
            c.CommissionMaxSteps = 60;
            return c;
        }

        /// <summary>
        /// The rules of v0.15.0, before megaprojects: no megaprojects, and Autonomous Operations and
        /// Long Watch at their old prices and place in the tree. Play it with PacingBot.V015, which
        /// also has the all-or-nothing alloy auto-sell habits.
        /// </summary>
        public static GameConfig V015Config()
        {
            var c = V020Config();
            c.Megaprojects.Clear();
            var ao = c.FindResearch(7);
            ao.CostData = 80; ao.CostAlloy = 20; ao.Seconds = 300; ao.Prereqs = new[] { 5 };
            var watch = c.FindResearch(19);
            watch.CostData = 300; watch.CostAlloy = 100; watch.Seconds = 2400;
            return c;
        }

        /// <summary>
        /// The rules of v0.27.x, before the opening that grabs (v0.29.0): no quick first survey, no
        /// wait for the first launch and no Autopilot, no breakpoints. The v0.29.0 tuning of the
        /// definitions is undone too (UndoV029Tuning), so this is the v0.27.1 balance exactly.
        /// </summary>
        public static GameConfig V027Config()
        {
            var c = GameConfig.CreateDefault();
            // First back to v0.29 (its breakpoint lists among them), then the v0.27 lines below clear them.
            UndoV031Tuning(c);
            c.FirstSurveySeconds = 0;
            c.AutopilotDelaySeconds = 0;
            c.FacilityBreakpoints = new int[0];
            c.HaulerBreakpoints = new int[0];
            UndoV029Tuning(c);
            return c;
        }

        /// <summary>Puts back the definitions' numbers the v0.29.0 tuning changed (docs/BALANCE.md).</summary>
        public static void UndoV029Tuning(GameConfig c)
        {
            SetFacility(c, FacilityType.Generator, 1500, 3, 500);   // cost growth unchanged
            SetFacility(c, FacilityType.Extractor, 1550, 3, 350);
            SetFacility(c, FacilityType.Refinery, 1600, 3, 350);
            SetFacility(c, FacilityType.Laboratory, 1600, 3, 400);
            SetFacility(c, FacilityType.Depot, 1500, 3, 0);
            SetFacility(c, FacilityType.Harvester, 1600, 1, 450);
            c.UpgradeSteepGrowthPermille = 3000;
            c.HaulerCapacityGrowthPermille = 300;
            c.HaulerUpgradeBaseCost = 200;
            c.GrowthAfterFirstBreakpointPermille = 1000;
            c.MegaBaseCredits = 4_000_000;
            c.FindResearch(11).Seconds = 600;    // Lane Plotting
            c.FindResearch(15).Seconds = 600;    // Standard Parts
            c.FindResearch(16).Seconds = 900;    // Deep-Core Drills
            c.FindResearch(18).Seconds = 600;    // Trade Exchange
            c.FindResearch(GameConfig.ResearchOrbitalPlatforms).Seconds = 1800;
        }

        /// <summary>
        /// The rules of v0.29/v0.30, before "Climb past 10" (v0.31.0): the default config with every
        /// v0.31.0 rule off (UndoV031Tuning). The report's "before" for the v0.31.0 balance.
        /// </summary>
        public static GameConfig V029Config()
        {
            var c = GameConfig.CreateDefault();
            UndoV031Tuning(c);
            return c;
        }

        /// <summary>
        /// Puts back the v0.29 rules everything v0.31.0 ("Climb past 10") changed or added
        /// (docs/BALANCE.md): caps of 10 (haulers 8, the station 10), breakpoints at 5 and 10 (haulers
        /// 4 and 8), and every new rule at its "off" value from GameConfig. An off value never makes a
        /// growth 0, so no path prices a level past 10. The station's era levels stay (presentation).
        /// Only this release's fields: whatever merged earlier keeps its value.
        /// </summary>
        public static void UndoV031Tuning(GameConfig c)
        {
            c.RulesVersion = 15;   // v0.30.0's; GameConfig.LadderRulesVersion (16) switches the v0.31.0 bands on (PacingTests.ClimbRules)
            foreach (var type in new[] { FacilityType.Generator, FacilityType.Extractor, FacilityType.Refinery, FacilityType.Harvester })
                c.Facilities[type].MaxLevel = 10;
            c.FacilityBreakpoints = new[] { 5, 10 };
            c.HaulerBreakpoints = new[] { 4, 8 };
            c.HaulerMaxLevel = 8;
            c.StationMaxLevel = 10;
            c.UpgradeEaseFromLevel = 99;
            c.LadderFromLevel = 99;
            c.LadderQuickBuildSeconds = 0;
            c.LadderBreakpointBuildCapSeconds = 0;
            c.EarlyBuildCapSeconds = 0;
            c.StationLadderFromLevel = 99;
            c.StationSaleBreakpoints = new int[0];
            c.SinkScaleFromStation = 0;
            c.ExpansionBaseCredits = 0;
            c.CommissionTargetMinutes = 0;
            c.MilestoneRewardsScale = false;
            c.SectorDepthPermille = 1000;
        }

        private static void SetFacility(GameConfig c, FacilityType type, int costGrowth, int alloyFrom, int outputGrowth)
        {
            var d = c.Facilities[type];
            d.CostGrowthPermille = costGrowth;
            d.AlloyFromLevel = alloyFrom;
            d.OutputGrowthPermille = outputGrowth;
        }

        /// <summary>
        /// The rules of v0.23.0, before the build queue: one megaproject stage and one terraforming
        /// stage at a time and nothing behind them, so the current bot plays as the v0.23.0 player did.
        /// </summary>
        public static GameConfig V023Config()
        {
            var c = GameConfig.CreateDefault();
            c.BuildQueueLimit = 0;
            return c;
        }

        /// <summary>
        /// The rules of v0.20.0, before terraforming: no Planetary Engineering project, so the
        /// current bot never terraforms and plays as the v0.20.0 player did.
        /// </summary>
        public static GameConfig V020Config()
        {
            var c = GameConfig.CreateDefault();
            c.Research.RemoveAll(r => r.Id == GameConfig.ResearchTerraforming);
            return c;
        }

        /// <summary>
        /// The rules of v0.19.0, before weekly events. The current bot finds nothing to claim there,
        /// so it plays as the v0.19.0 player did.
        /// </summary>
        public static GameConfig V019Config()
        {
            var c = V020Config();
            c.EventsEnabled = false;
            return c;
        }

        /// <summary>
        /// The rules of v0.16.0, before anomalies: no anomalies are placed and there is no Anomaly
        /// Science project. Play it with PacingBot.V016, the same player without research vessels.
        /// </summary>
        public static GameConfig V016Config()
        {
            var c = V020Config();
            c.AnomaliesPerSystem = 0;
            c.Research.RemoveAll(r => r.Id == GameConfig.ResearchAnomalyScience);
            return c;
        }

        [Fact]
        public void WriteFullReport()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_PACING_REPORT");
            if (string.IsNullOrEmpty(path)) return;
            int days = 30;
            string d = Environment.GetEnvironmentVariable("LONGORBIT_PACING_DAYS");
            if (!string.IsNullOrEmpty(d)) days = int.Parse(d, CultureInfo.InvariantCulture);
            bool v027 = Environment.GetEnvironmentVariable("LONGORBIT_PACING_BEFORE") == "v027";
            string set = Environment.GetEnvironmentVariable("LONGORBIT_PACING_SET");
            Func<GameConfig> after = () => { var c = GameConfig.CreateDefault(); ApplySet(c, set); return c; };
            var sections = new List<Tuple<string, Func<GameConfig>, PacingBot>>
            {
                Tuple.Create<string, Func<GameConfig>, PacingBot>(v027 ? "BEFORE (v0.27 rules)" : "BEFORE (v0.29/v0.30 rules: UndoV031Tuning)", v027 ? (Func<GameConfig>)V027Config : V029Config, PacingBot.Current),
                Tuple.Create<string, Func<GameConfig>, PacingBot>("AFTER (v0.31.0" + (string.IsNullOrEmpty(set) ? "" : ", " + set) + ")", after, PacingBot.Current),
                Tuple.Create<string, Func<GameConfig>, PacingBot>("STATION FIRST (v0.31.0" + (string.IsNullOrEmpty(set) ? "" : ", " + set) + ", PacingBot.StationFirst; reported, not banded)", after, PacingBot.StationFirst),
            };
            using (var w = new StreamWriter(path))
            {
                foreach (var section in sections)
                {
                    var sw = Stopwatch.StartNew();
                    w.WriteLine("######## " + section.Item1);
                    var runs = PlayAll(section.Item2, section.Item3, days, true);
                    var summaries = new StringBuilder();
                    foreach (var r in runs)
                    {
                        bool detail = r.Seed == 2026 && r.Profile != PlayerProfile.Daily;
                        w.WriteLine(r.Describe(detail));
                        w.WriteLine(ClimbDescribe(r));
                        if (days >= 30) summaries.AppendLine(Summary(r));
                        w.Flush();
                    }
                    w.WriteLine(summaries);
                    if (days >= 30)
                    {
                        var x = PacingTests.Runs.From(runs);
                        if (section.Item3 == PacingBot.Current) w.WriteLine(Openings(section.Item2));
                        w.WriteLine(Measures(x));
                        w.WriteLine(BandResults(x));
                    }
                    w.WriteLine("(" + sw.ElapsedMilliseconds + " ms)");
                    w.WriteLine();
                    w.Flush();
                }
            }
        }

        /// <summary>
        /// The v0.31.0 tuning aid (LONGORBIT_V031_SWEEP = output file): for each variant of the default
        /// rules in LONGORBIT_V031_VARIANTS (";" between variants, each an ApplySet list, "base" for the
        /// rules as they are), the opening's target-curve numbers, the band measures and which bands pass.
        /// The constants are tuned in the design's order (docs/BALANCE.md, "Climb past 10").
        /// </summary>
        [Fact]
        public void SweepV031()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_V031_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            string list = Environment.GetEnvironmentVariable("LONGORBIT_V031_VARIANTS");
            using (var w = new StreamWriter(path))
            {
                foreach (string variant in (string.IsNullOrEmpty(list) ? "base" : list).Split(';'))
                {
                    string v = variant == "base" ? "" : variant;
                    Func<GameConfig> make = () => { var c = GameConfig.CreateDefault(); ApplySet(c, v); return c; };
                    w.WriteLine("== " + variant);
                    w.WriteLine(Openings(make));
                    var x = PacingTests.Runs.From(PlayAll(make, PacingBot.Current, 30, false));
                    w.WriteLine(Measures(x));
                    w.WriteLine(BandResults(x));
                    w.Flush();
                }
            }
        }

        /// <summary>Fifteen runs in parallel: each profile (Engaged, Casual, Daily), each seed of PacingTests.Seeds, in that order (PacingTests.Runs.From).</summary>
        public static PacingResult[] PlayAll(Func<GameConfig> config, PacingBot bot, int days, bool detail)
        {
            var seeds = PacingTests.Seeds;
            var runs = new PacingResult[3 * seeds.Length];
            System.Threading.Tasks.Parallel.For(0, runs.Length, i =>
            {
                var profile = (PlayerProfile)(i / seeds.Length);
                long seed = seeds[i % seeds.Length];
                runs[i] = PacingSim.Run(seed, days, profile, config(), detail && seed == 2026 && profile != PlayerProfile.Daily, bot);
            });
            return runs;
        }

        /// <summary>
        /// Changes GameConfig fields by name for a tuning run: "Field=value" items separated by ",";
        /// int, long and bool fields, and int arrays written with "/" ("StationSaleBreakpoints=10/15").
        /// An unknown field or value throws. Empty or null changes nothing.
        /// </summary>
        public static void ApplySet(GameConfig c, string set)
        {
            if (string.IsNullOrEmpty(set)) return;
            foreach (string item in set.Split(','))
            {
                if (item.Trim().Length == 0) continue;
                var kv = item.Split('=');
                if (kv.Length != 2) throw new ArgumentException("not Field=value: " + item);
                var field = typeof(GameConfig).GetField(kv[0].Trim(), BindingFlags.Public | BindingFlags.Instance);
                if (field == null) throw new ArgumentException("no GameConfig field " + kv[0]);
                string value = kv[1].Trim();
                object parsed;
                if (field.FieldType == typeof(int)) parsed = int.Parse(value, CultureInfo.InvariantCulture);
                else if (field.FieldType == typeof(long)) parsed = long.Parse(value, CultureInfo.InvariantCulture);
                else if (field.FieldType == typeof(bool)) parsed = bool.Parse(value);
                else if (field.FieldType == typeof(int[])) parsed = value.Length == 0 ? new int[0] : Array.ConvertAll(value.Split('/'), t => int.Parse(t, CultureInfo.InvariantCulture));
                else throw new ArgumentException("cannot set " + field.FieldType.Name + " " + kv[0]);
                field.SetValue(c, parsed);
            }
        }

        /// <summary>The target curve's numbers (TargetCurveTests) of the opening player on the five seeds, eight days each.</summary>
        public static string Openings(Func<GameConfig> config)
        {
            long[] seeds = { 2026, 7, 12345, 99, 31337 };
            var runs = new PacingResult[seeds.Length];
            System.Threading.Tasks.Parallel.For(0, seeds.Length, i => runs[i] = PacingSim.RunOpening(seeds[i], 8, PlayerProfile.Engaged, config()));
            var sb = new StringBuilder("target curve (opening player, engaged, 8 days)" + Environment.NewLine);
            sb.AppendLine("seed   R0/s   first sale   x1min  x10min  x60min  day1     day7     gap3-10  gap0-60  longest quiet 1-60");
            foreach (var r in runs) sb.AppendLine(OpeningTrace.Summary(r));
            return sb.ToString();
        }

        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        /// <summary>The non-flow rows of the multiplier budget (rate, active rate, reserved): the ones Game.MultiplierNowPermille reads.</summary>
        private static List<int> RateRows()
        {
            var list = new List<int>();
            var rows = MultiplierBudget.Rows;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Kind != MultiplierKind.Flow) list.Add(i);
            return list;
        }

        /// <summary>The v0.31.0 fields of every day of a run (PacingDay), the multiplier rows, and the run's reach days and event gaps.</summary>
        public static string ClimbDescribe(PacingResult r)
        {
            var sb = new StringBuilder();
            var rows = MultiplierBudget.Rows;
            var rate = RateRows();
            sb.Append(" day  comm/prod mile/prod event/prod  inc.ev gap72(h) exp genLeft thr  nextSink  deep |");
            foreach (int i in rate) sb.Append(' ').Append(Abbrev(rows[i].Source).PadLeft(6));
            sb.AppendLine();
            foreach (var d in r.DayStats)
            {
                double prod = Math.Max(1, d.Produced);
                sb.Append(string.Format(Ci, " {0,3} {1,9:0.000} {2,9:0.000} {3,10:0.000} {4,7} {5,8:0.0} {6,3} {7,7} {8,3} {9,9} {10,5} |",
                    d.Day, d.CommissionCredits / prod, d.MilestoneCredits / prod, d.EventCredits / prod, d.IncomeEvents, d.MaxIncomeEventGapMs / 3600_000.0,
                    d.Expansions, d.GeneratorLevelsLeft, d.ThrottledColonies, PacingResult.ShortUnits(d.NextSinkPrice), d.DeepestSector));
                foreach (int i in rate) sb.Append(' ').Append((d.MultiplierPermille != null ? d.MultiplierPermille[i] : 0).ToString(Ci).PadLeft(6));
                sb.AppendLine();
            }
            sb.Append("multiplier rows (highest seen; first day it reached its window value):");
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].Kind == MultiplierKind.Flow) continue;
                sb.Append(' ').Append(rows[i].Source).Append('=').Append(r.MultiplierMax[i]);
                if (rows[i].ReachPermille > 0) sb.Append(" (").Append(rows[i].ReachPermille).Append(" on ").Append(DayOf(r.MultiplierReachMs[i])).Append(')');
                if (rows[i].LateReachPermille > 0) sb.Append(" (").Append(rows[i].LateReachPermille).Append(" on ").Append(DayOf(r.MultiplierLateReachMs[i])).Append(')');
            }
            sb.AppendLine();
            sb.AppendLine(string.Format(Ci, "income-raising events: {0}; longest gap after hour 72 {1:0.0} h (with the stretch to the end of the run {2:0.0} h)",
                r.IncomeEventMs.Count, r.LongestIncomeEventGapHours(72), r.LongestIncomeEventGapHours(72, true)));
            return sb.ToString();
        }

        private static string Abbrev(MultiplierSource s)
        {
            string n = s.ToString();
            return n.Length <= 6 ? n : n.Substring(0, 6);
        }

        private static string DayOf(long ms) { return ms < 0 ? "never" : "d" + (ms / 86_400_000.0).ToString("0.0", Ci); }

        /// <summary>"min-max" of a measure over runs, with how many have no value (negative: never).</summary>
        private static string Range(PacingResult[] runs, Func<PacingResult, double> measure, string format = "0.0")
        {
            double lo = double.MaxValue, hi = double.MinValue;
            int never = 0;
            foreach (var r in runs)
            {
                double v = measure(r);
                if (v < 0 || double.IsNaN(v)) { never++; continue; }
                lo = Math.Min(lo, v);
                hi = Math.Max(hi, v);
            }
            string range = never == runs.Length ? "never" : lo.ToString(format, Ci) + "-" + hi.ToString(format, Ci);
            return never > 0 && never < runs.Length ? range + " (" + never + " never)" : range;
        }

        private static double PerHourM(PacingResult r, int day) { return r.ProducedPerHour(day) / 1_000_000.0; }

        /// <summary>The highest of bank / (12 h of production + the next sink) from day 10 on: 1 or less passes the bank band.</summary>
        private static double BankRatio(PacingResult r, bool withSink)
        {
            double most = 0;
            for (int d = 10; d < r.DayStats.Count; d++)
            {
                var day = r.DayStats[d];
                double limit = 12.0 * day.Produced / 24 + (withSink ? (double)day.NextSinkPrice * Units.Credits : 0);
                if (limit > 0) most = Math.Max(most, day.Credits / limit);
            }
            return most;
        }

        private static double MinIncomeEventsPerDay(PacingResult r)
        {
            int least = int.MaxValue;
            for (int d = 3; d < r.DayStats.Count; d++) least = Math.Min(least, r.DayStats[d].IncomeEvents);
            return least == int.MaxValue ? -1 : least;
        }

        private static double MostThrottled(PacingResult r, int fromDay, int toDay)
        {
            int most = 0;
            foreach (var d in r.DayStats) if (d.Day >= fromDay && d.Day <= toDay) most = Math.Max(most, d.ThrottledColonies);
            return most;
        }

        private static double Claimed(PacingResult r, int id)
        {
            foreach (var e in r.Events) if (e.Kind == "milestone" && e.Value == id) return e.Hours / 24;
            return -1;
        }

        /// <summary>
        /// The measures behind every v0.31.0 band, min-max over the five seeds of each profile, for
        /// docs/BALANCE.md: what the bands assert and what the design probed. Day d is DayStats[d].
        /// </summary>
        public static string Measures(PacingTests.Runs x)
        {
            int last = x.Engaged.DayStats.Count - 1;
            var lines = new List<Tuple<string, Func<PacingResult, double>, string>>
            {
                M("station 10 (hours)", r => r.FirstHours("station", 10)),
                M("station max (days)", r => Days(r.FirstHours("station", r.Game.Config.StationMaxLevel))),
                M("station level on the last day", r => r.DayStats[last].StationLevel, "0"),
                M("levels to max day 2", r => r.DayStats[2].LevelsToMax, "0"),
                M("levels to max day 20", r => r.DayStats[Math.Min(20, last)].LevelsToMax, "0"),
                M("levels to max on the last day", r => r.DayStats[last].LevelsToMax, "0"),
                M("first level 10 (hours)", r => r.FirstHours("facility", 10)),
                M("first level 15 (days)", r => Days(r.FirstHours("facility", 15))),
                M("first level 20 (days)", r => Days(r.FirstHours("facility", 20))),
                M("first level 25 (days)", r => Days(r.FirstHours("facility", 25))),
                M("first megaproject stage (hours)", r => r.FirstHours("mega", 1)),
                M("megaproject stages on the last day", r => r.DayStats[last].MegaStages, "0"),
                M("megaprojects complete on the last day", r => r.DayStats[last].MegaComplete, "0"),
                M("bank / (12 h production + next sink), highest from day 10 (band: at most 1)", r => BankRatio(r, true), "0.00"),
                M("bank / 12 h production, highest from day 10 (as probed)", r => BankRatio(r, false), "0.00"),
                M("first terraforming stage (hours)", r => r.FirstHours("terraform")),
                M("worlds terraformed on the last day", r => r.DayStats[last].WorldsTerraformed, "0"),
                M("commissions by day 7 (DayStats[6])", r => r.DayStats[6].Commissions, "0"),
                M("commissions, second half (last day - day 14)", r => r.DayStats[last].Commissions - r.DayStats[14].Commissions, "0"),
                M("commissions on the last day", r => r.DayStats[last].Commissions, "0"),
                M("last 8 commissions, longest (hours)", r => LastCommissions(r)),
                M("production/h day 1 (M)", r => PerHourM(r, 1), "0.00"),
                M("production/h day 7 (M)", r => PerHourM(r, 7), "0.00"),
                M("production/h day 14 (M)", r => PerHourM(r, 14), "0.00"),
                M("production/h day 21 (M)", r => PerHourM(r, Math.Min(21, last)), "0.00"),
                M("production/h day 29 (M)", r => PerHourM(r, last), "0.00"),
                M("day 14 / day 7", r => PerHourM(r, 14) / PerHourM(r, 7), "0.00"),
                M("day 29 / day 7 (audit 7: the thirtieth day over day 7)", r => PerHourM(r, last) / PerHourM(r, 7), "0.00"),
                M("day 29 / day 21", r => PerHourM(r, last) / PerHourM(r, Math.Min(21, last)), "0.00"),
                M("longest gap between income-raising events after hour 72 (hours)", r => r.LongestIncomeEventGapHours(72)),
                M("... with the stretch to the end of the run (hours)", r => r.LongestIncomeEventGapHours(72, true)),
                M("fewest income-raising events in a day, days 3 on", MinIncomeEventsPerDay, "0"),
                M("commission share days 3-29 (permille)", r => PacingTests.SharePermille(r, q => q.CommissionCredits, 3, last)),
                M("commission share, highest day from day 3 (permille)", r => PacingTests.MaxDaySharePermille(r, q => q.CommissionCredits, 3)),
                M("milestone share days 3-29 (permille)", r => PacingTests.SharePermille(r, q => q.MilestoneCredits, 3, last)),
                M("milestone share, highest day from day 3 (permille)", r => PacingTests.MaxDaySharePermille(r, q => q.MilestoneCredits, 3)),
                M("weekly event share, highest seven days from day 3 (permille)", r => PacingTests.MaxWeekEventSharePermille(r, 3)),
                M("Generator levels left on the last day", r => r.DayStats[last].GeneratorLevelsLeft, "0"),
                M("most colonies short of power at a day's end, days 0-3", r => MostThrottled(r, 0, 3), "0"),
                M("most colonies short of power at a day's end, day 4 on", r => MostThrottled(r, 4, int.MaxValue), "0"),
                M("most colonies short of power at a day's end, every day (band: at most 2)", r => MostThrottled(r, 0, int.MaxValue), "0"),
                M("colonies short of power on the last day", r => r.DayStats[last].ThrottledColonies, "0"),
                M("Expansions finished on the last day", r => r.DayStats[last].Expansions, "0"),
                M("deepest sector (0-based) day 1", r => r.DayStats[1].DeepestSector, "0"),
                M("deepest sector day 7", r => r.DayStats[7].DeepestSector, "0"),
                M("deepest sector day 14", r => r.DayStats[14].DeepestSector, "0"),
                M("deepest sector on the last day", r => r.DayStats[last].DeepestSector, "0"),
                M("milestones claimed by the last day", r => r.DayStats[last].MilestonesClaimed, "0"),
                M("Summit claimed (day)", r => Claimed(r, Milestones.SummitId)),
                M("Zenith claimed (day)", r => Claimed(r, Milestones.ZenithId)),
                M("Apex claimed (day)", r => Claimed(r, Milestones.ApexId)),
                M("research data banked on the last day", r => r.DayStats[last].Data, "0"),
            };
            var rows = MultiplierBudget.Rows;
            foreach (int i in RateRows())
            {
                int k = i;
                lines.Add(M("multiplier " + rows[k].Source + " highest (max " + rows[k].MaxPermille + ")", r => r.MultiplierMax[k], "0"));
                if (rows[k].ReachPermille > 0) lines.Add(M("multiplier " + rows[k].Source + " reaches " + rows[k].ReachPermille + " (day; not before " + rows[k].NotBeforeDay.ToString(Ci) + ")", r => r.MultiplierReachMs[k] / 86_400_000.0));
                if (rows[k].LateReachPermille > 0) lines.Add(M("multiplier " + rows[k].Source + " reaches " + rows[k].LateReachPermille + " (day; not before " + rows[k].LateNotBeforeDay.ToString(Ci) + ")", r => r.MultiplierLateReachMs[k] / 86_400_000.0));
            }
            var sb = new StringBuilder("measures (min-max over the seeds " + string.Join(", ", PacingTests.Seeds) + "; day d is DayStats[d], 24 d + 15 h into the game)" + Environment.NewLine);
            foreach (var line in lines)
                sb.AppendLine("  " + line.Item1 + ": engaged " + Range(x.AllEngaged, line.Item2, line.Item3) + " | casual " + Range(x.AllCasual, line.Item2, line.Item3) + " | daily " + Range(x.AllDaily, line.Item2, line.Item3));
            sb.Append("  engaged / daily commission share, seed by seed:");
            for (int i = 0; i < PacingTests.Seeds.Length; i++)
            {
                double e = PacingTests.SharePermille(x.AllEngaged[i], q => q.CommissionCredits, 3, last), d = PacingTests.SharePermille(x.AllDaily[i], q => q.CommissionCredits, 3, last);
                sb.Append(' ').Append(PacingTests.Seeds[i]).Append('=').Append(d > 0 ? (e / d).ToString("0.00", Ci) : "-");
            }
            sb.AppendLine();
            return sb.ToString();
        }

        private static Tuple<string, Func<PacingResult, double>, string> M(string name, Func<PacingResult, double> f, string format = "0.0")
        {
            return Tuple.Create(name, f, format);
        }

        private static double Days(double hours) { return hours < 0 ? -1 : hours / 24; }

        private static double LastCommissions(PacingResult r)
        {
            double most = -1;
            for (int i = Math.Max(0, r.CommissionHours.Count - 8); i < r.CommissionHours.Count; i++) most = Math.Max(most, r.CommissionHours[i]);
            return most;
        }

        /// <summary>Which bands (PacingTests.Bands) pass on these runs; a failing band's message is cut to its end.</summary>
        public static string BandResults(PacingTests.Runs x)
        {
            var sb = new StringBuilder("bands (" + (PacingTests.ClimbRules(x.Engaged.Game.Config) ? "v0.31.0 rules" : "rules before v0.31.0") + ")" + Environment.NewLine);
            foreach (var band in PacingTests.Bands)
            {
                try { band.Item2(x); sb.AppendLine("  pass " + band.Item1); }
                catch (Exception e)
                {
                    string msg = e.Message.Replace("\r", " ").Replace("\n", " ");
                    sb.AppendLine("  FAIL " + band.Item1 + ": " + (msg.Length > 400 ? "..." + msg.Substring(msg.Length - 400) : msg));
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Compares balance variants (LONGORBIT_PACING_SWEEP = output file). A tuning aid: edit the
        /// variants, run, read the summary lines.
        /// </summary>
        [Fact]
        public void Sweep()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            var variants = new System.Collections.Generic.List<Tuple<string, Action<GameConfig>>>
            {
                Tuple.Create<string, Action<GameConfig>>("current", c => { }),
                Tuple.Create<string, Action<GameConfig>>("v0.23.0", c => c.BuildQueueLimit = 0),
                Tuple.Create<string, Action<GameConfig>>("limit 2", c => c.BuildQueueLimit = 2),
                Tuple.Create<string, Action<GameConfig>>("limit 5", c => c.BuildQueueLimit = 5),
            };
            string only = Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP_VARIANT");
            using (var w = new StreamWriter(path))
            {
                foreach (var v in variants)
                {
                    if (!string.IsNullOrEmpty(only) && only != v.Item1) continue;
                    w.WriteLine("== " + v.Item1);
                    foreach (var run in new[] { Tuple.Create(12345L, PlayerProfile.Engaged), Tuple.Create(2026L, PlayerProfile.Engaged), Tuple.Create(7L, PlayerProfile.Engaged), Tuple.Create(99L, PlayerProfile.Engaged), Tuple.Create(2026L, PlayerProfile.Casual), Tuple.Create(7L, PlayerProfile.Casual), Tuple.Create(2026L, PlayerProfile.Daily), Tuple.Create(7L, PlayerProfile.Daily), Tuple.Create(31337L, PlayerProfile.Daily) })
                    {
                        var config = GameConfig.CreateDefault();
                        v.Item2(config);
                        var r = PacingSim.Run(run.Item1, 30, run.Item2, config, false, Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP_BOT") == "V015" ? PacingBot.V015 : PacingBot.Current);
                        w.WriteLine(Summary(r));
                        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("LONGORBIT_PACING_SWEEP_DETAIL"))) w.WriteLine(r.Describe(false));
                    }
                    w.Flush();
                }
            }
        }

        /// <summary>
        /// The v0.29.0 tuning aid (LONGORBIT_V029_SWEEP = output file): for each variant, the opening
        /// player's target-curve numbers on five seeds and the 30-day bands (PacingTests.Bands) the
        /// variant breaks. LONGORBIT_V029_SWEEP_VARIANT runs one variant only.
        /// </summary>
        [Fact]
        public void SweepV029()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_V029_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            string only = Environment.GetEnvironmentVariable("LONGORBIT_V029_SWEEP_VARIANT");
            using (var w = new StreamWriter(path))
            {
                foreach (var v in V029Variants())
                {
                    if (!string.IsNullOrEmpty(only) && only != v.Item1) continue;
                    w.WriteLine("== " + v.Item1);
                    Func<GameConfig> make = () => { var c = GameConfig.CreateDefault(); v.Item2(c); return c; };
                    w.WriteLine("seed   R0/s   first sale   x1min  x10min  x60min  day1     day7     gap3-10  gap0-60  longest quiet 1-60");
                    var runs = new PacingResult[5];
                    long[] seeds = { 2026, 7, 12345, 99, 31337 };
                    bool legacy = v.Item1 == "v0.27";
                    System.Threading.Tasks.Parallel.For(0, seeds.Length, i => runs[i] = PacingSim.RunOpening(seeds[i], 8, PlayerProfile.Engaged, make(), legacy));
                    foreach (var r in runs) w.WriteLine(OpeningTrace.Summary(r));
                    var all = PacingTests.Runs.For(make);
                    foreach (var band in PacingTests.Bands)
                    {
                        try { band.Item2(all); }
                        catch (Exception e)
                        {
                            string msg = e.Message.Replace("\r", " ").Replace("\n", " ");
                            // The run's ladders head the message; what failed is at its end.
                            w.WriteLine("  FAIL " + band.Item1 + ": " + (msg.Length > 260 ? "..." + msg.Substring(msg.Length - 260) : msg));
                        }
                    }
                    foreach (var r in new[] { all.Engaged, all.EngagedOther, all.Casual, all.Daily }) w.Write(Summary(r));
                    w.WriteLine();
                    w.Flush();
                }
            }
        }

        /// <summary>The variants SweepV029 compares. Edit while tuning.</summary>
        public static System.Collections.Generic.List<Tuple<string, Action<GameConfig>>> V029Variants()
        {
            return new System.Collections.Generic.List<Tuple<string, Action<GameConfig>>>
            {
                Tuple.Create<string, Action<GameConfig>>("current", c => { }),
                Tuple.Create<string, Action<GameConfig>>("v0.29 mechanics, v0.27 numbers", c => UndoV029Tuning(c)),
                Tuple.Create<string, Action<GameConfig>>("v0.27", c => { var o = V027Config(); c.FirstSurveySeconds = o.FirstSurveySeconds; c.AutopilotDelaySeconds = 0; c.FacilityBreakpoints = new int[0]; c.HaulerBreakpoints = new int[0]; UndoV029Tuning(c); }),
            };
        }

        /// <summary>Cheaper levels 2-5 (cost growth), the same level 10 (steeper levels 6-10), alloy from a later level, cheaper hauler levels.</summary>
        public static void Cheap(GameConfig c, int costGrowth, int steep, int alloyFrom, long haulerBase)
        {
            foreach (var d in c.Facilities.Values)
            {
                d.CostGrowthPermille = costGrowth;
                if (d.Type != FacilityType.Harvester) d.AlloyFromLevel = alloyFrom;
            }
            c.UpgradeSteepGrowthPermille = steep;
            c.HaulerUpgradeBaseCost = haulerBase;
        }

        /// <summary>Sets the output growth per level of the generator, extractor, refinery, laboratory and harvester (permille).</summary>
        public static void Growth(GameConfig c, int generator, int extractor, int refinery, int laboratory, int harvester)
        {
            c.Facilities[FacilityType.Generator].OutputGrowthPermille = generator;
            c.Facilities[FacilityType.Extractor].OutputGrowthPermille = extractor;
            c.Facilities[FacilityType.Refinery].OutputGrowthPermille = refinery;
            c.Facilities[FacilityType.Laboratory].OutputGrowthPermille = laboratory;
            c.Facilities[FacilityType.Harvester].OutputGrowthPermille = harvester;
        }

        public static string Summary(PacingResult r)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("  ").Append(r.Seed).Append(' ').Append(r.Profile).Append(": ").AppendLine(r.Ladders());
            sb.Append("    income/h");
            foreach (var w in new[] { new[] { 0.5, 1 }, new[] { 1.0, 2 }, new[] { 2.0, 6 }, new[] { 6.0, 14 } }) sb.Append(" h").Append(w[0].ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('-').Append(w[1].ToString(System.Globalization.CultureInfo.InvariantCulture)).Append('=').Append(PacingResult.Short(r.IncomeBetween(w[0], w[1]) * Units.Credits));
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(PacingResult.Short(r.DayStats[d].Produced / 24));
            sb.Append(" | station");
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].StationLevel);
            sb.Append(" | sector");
            foreach (int d in new[] { 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].Sector);
            sb.Append(" | per h at d14: alloy ").Append(r.DayStats[14].AlloyDelivered / 24).Append(" ore ").Append(r.DayStats[14].OreExtracted / 24).Append(" data ").Append(r.DayStats[14].DataProduced / 24);
            sb.AppendLine();
            sb.Append("    research");
            foreach (int d in new[] { 0, 1, 3, 7 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].ResearchDone);
            sb.Append(" | commissions");
            foreach (int d in new[] { 0, 1, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].Commissions);
            sb.Append(" | levels to max");
            foreach (int d in new[] { 0, 1, 3, 7, 14 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].LevelsToMax);
            sb.Append(" | milestones d7=").Append(r.DayStats[7].MilestonesClaimed).Append(" d29=").Append(r.DayStats[29].MilestonesClaimed);
            sb.AppendLine();
            sb.Append("    credits banked");
            foreach (int d in new[] { 3, 7, 14, 21, 29 }) sb.Append(" d").Append(d).Append('=').Append(PacingResult.Short(r.DayStats[d].Credits));
            sb.Append(" | mega stages/complete");
            foreach (int d in new[] { 3, 7, 14, 21, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].MegaStages).Append('/').Append(r.DayStats[d].MegaComplete);
            double capped = 0;
            foreach (var day in r.DayStats) capped += day.CappedHours;
            sb.Append(" | capped h total ").Append(capped.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
            int empty = 0, checkins = 0;
            for (int d = 1; d < r.DayStats.Count; d++) { empty += r.DayStats[d].EmptyCheckIns; checkins += r.DayStats[d].CheckIns; }
            double from;
            double quiet = r.LongestQuietHours(24, out from);
            sb.Append(" | empty ").Append(empty).Append('/').Append(checkins).Append(" | quiet ").Append(quiet.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append("h");
            if (r.CommissionHours.Count > 0)
            {
                double max = 0;
                for (int i = r.CommissionHours.Count - 8 < 0 ? 0 : r.CommissionHours.Count - 8; i < r.CommissionHours.Count; i++) max = Math.Max(max, r.CommissionHours[i]);
                sb.Append(" | last 8 commissions max ").Append(max.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)).Append("h");
            }
            sb.AppendLine();
            sb.Append("    data banked");
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(PacingResult.ShortUnits(r.DayStats[d].Data));
            sb.Append(" | anomalies analysed/found");
            foreach (int d in new[] { 1, 3, 7, 14, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].AnomaliesAnalysed).Append('/').Append(r.DayStats[d].AnomaliesFound);
            double first = r.FirstHours("anomaly");
            sb.Append(" | first result ").Append(first < 0 ? "never" : PacingResult.Stamp((long)(first * 3600_000)));
            if (r.Weeks.Count > 0) sb.AppendLine().Append("    weekly events ").Append(r.DescribeWeeks());
            sb.AppendLine().Append("    terraforming stages/worlds");
            foreach (int d in new[] { 7, 10, 14, 21, 29 }) sb.Append(" d").Append(d).Append('=').Append(r.DayStats[d].TerraformStages).Append('/').Append(r.DayStats[d].WorldsTerraformed);
            sb.Append(" | first stage ").Append(Day(r.FirstHours("terraform"))).Append(", first world ").Append(Day(r.FirstHours("terraformed", 1)));
            sb.Append(" | first mega ").Append(Day(r.FirstHours("mega", 1))).Append(", first project ").Append(Day(r.FirstHours("megaproject", 1)));
            sb.Append(" | queued in the month: ").Append(r.MegaQueued).Append(" mega, ").Append(r.TerraformQueued).Append(" terraforming");
            return sb.ToString();
        }

        private static string Day(double hours)
        {
            return hours < 0 ? "never" : "d" + (hours / 24).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
