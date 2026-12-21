using System;
using System.Diagnostics;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// Writes the full pacing report behind docs/BALANCE.md: five seeds, three player profiles,
    /// 30 days, before and after the latest balance change (v0.29.0: the opening). Off by default (it takes about a
    /// minute); run it with LONGORBIT_PACING_REPORT set to an output file:
    ///   $env:LONGORBIT_PACING_REPORT = "$PWD\pacing.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter PacingReport
    /// LONGORBIT_PACING_DAYS shortens the run.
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
            if (!string.IsNullOrEmpty(d)) days = int.Parse(d);
            using (var w = new StreamWriter(path))
            {
                foreach (bool before in new[] { true, false })
                {
                    w.WriteLine(before ? "######## BEFORE (v0.27 rules)" : "######## AFTER (v0.29.0)");
                    var summaries = new System.Text.StringBuilder();
                    foreach (var profile in new[] { PlayerProfile.Engaged, PlayerProfile.Casual, PlayerProfile.Daily })
                        foreach (long seed in new long[] { 2026, 7, 12345, 99, 31337 })
                        {
                            var sw = Stopwatch.StartNew();
                            bool detail = seed == 2026 && profile != PlayerProfile.Daily;
                            var r = before ? PacingSim.Run(seed, days, profile, V027Config(), detail)
                                           : PacingSim.Run(seed, days, profile, GameConfig.CreateDefault(), detail);
                            w.WriteLine(r.Describe(detail));
                            w.WriteLine("(" + sw.ElapsedMilliseconds + " ms)");
                            w.WriteLine();
                            if (days >= 30) summaries.AppendLine(Summary(r));
                            w.Flush();
                        }
                    w.WriteLine(summaries);
                }
            }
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
