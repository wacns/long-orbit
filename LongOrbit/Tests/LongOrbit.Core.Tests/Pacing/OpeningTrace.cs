using System;
using System.Globalization;
using System.IO;
using System.Text;
using Xunit;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// Writes the opening trace behind docs/BALANCE.md ("The opening that grabs, v0.29.0"): the
    /// opening player (PacingSim.RunOpening) every 10 seconds of minutes 0-60, with credits, the sales
    /// rate, the income multiple over the first sale rate, purchases and big moments, for the current
    /// rules and for the v0.27 rules (PacingReport.V027Config), then the target curve's numbers for
    /// five seeds. Since v0.30.0 it also traces the Active verb player (Transients and Overdrive switched
    /// on, V030.Config), with every catch (kind, tier, reward) and Overdrive fire of minutes 0-60.
    /// Off by default; run it with LONGORBIT_OPENING_TRACE set to an output file:
    ///   $env:LONGORBIT_OPENING_TRACE = "$PWD\opening.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter OpeningTrace
    /// LONGORBIT_OPENING_DAYS (default 8) sets how long each run goes on for the day 1 and day 7 multiples.
    /// </summary>
    public class OpeningTrace
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        [Fact]
        public void WriteOpeningTrace()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_OPENING_TRACE");
            if (string.IsNullOrEmpty(path)) return;
            int days = 8;
            string d = Environment.GetEnvironmentVariable("LONGORBIT_OPENING_DAYS");
            if (!string.IsNullOrEmpty(d)) days = int.Parse(d, Ci);
            using (var w = new StreamWriter(path))
            {
                foreach (bool before in new[] { true, false })
                {
                    var config = before ? PacingReport.V027Config() : GameConfig.CreateDefault();
                    // A tuning aid: LONGORBIT_OPENING_VARIANT traces one of PacingReport.V029Variants as "after".
                    string variant = Environment.GetEnvironmentVariable("LONGORBIT_OPENING_VARIANT");
                    if (!before && !string.IsNullOrEmpty(variant))
                        foreach (var v in PacingReport.V029Variants()) if (v.Item1 == variant) v.Item2(config);
                    w.WriteLine(before ? "######## BEFORE (v0.27 rules)" : "######## AFTER (v0.29.0)");
                    string traceSeed = Environment.GetEnvironmentVariable("LONGORBIT_OPENING_SEED");
                    var r = PacingSim.RunOpening(string.IsNullOrEmpty(traceSeed) ? 2026 : long.Parse(traceSeed, Ci), Math.Min(days, 1), PlayerProfile.Engaged, config, before);
                    w.WriteLine(Trace(r));
                    w.WriteLine("seed   R0/s   first sale   x1min  x10min  x60min  day1     day7     gap3-10  gap0-60  longest quiet 1-60");
                    foreach (long seed in new long[] { 2026, 7, 12345, 99, 31337 })
                    {
                        var run = PacingSim.RunOpening(seed, days, PlayerProfile.Engaged, before ? PacingReport.V027Config() : config, before);
                        w.WriteLine(Summary(run));
                        w.Flush();
                    }
                    w.WriteLine();
                }

                // v0.30.0: the Active player with the verbs on (on by default since v0.30.1, docs/BALANCE.md).
                w.WriteLine("######## AFTER (v0.30.0, Transients and Overdrive switched on, Active player)");
                string activeSeed = Environment.GetEnvironmentVariable("LONGORBIT_OPENING_SEED");
                var active = PacingSim.RunOpening(string.IsNullOrEmpty(activeSeed) ? 2026 : long.Parse(activeSeed, Ci), 1, PlayerProfile.Engaged, V030.Config(), false, VerbPlay.Active);
                w.WriteLine(Trace(active));
                w.WriteLine(Verbs(active, 60));
            }
        }

        /// <summary>The catches (kind, tier, reward) and Overdrive fires of a verb run, up to a minute.</summary>
        public static string Verbs(PacingResult r, double toMinutes)
        {
            var sb = new StringBuilder();
            sb.AppendLine("catches (seen at the check-in after the hauler docked):");
            foreach (var c in r.Catches)
            {
                if (c.AtMs > toMinutes * 60_000) break;
                string reward = c.Credits > 0 ? Format.Amount(c.Credits, Res.Credits) + " credits"
                              : c.Data > 0 ? Format.Amount(c.Data, Res.Data) + " data"
                              : c.Alloy > 0 ? Format.Amount(c.Alloy, Res.Alloy) + " alloy"
                              : "sales x2 for " + c.TradeSeconds + " s";
                double minutes = c.BasePerSecond > 0 && c.Credits > 0 ? c.Credits / (double)(c.BasePerSecond * 60) : 0;
                sb.AppendLine(string.Format(Ci, "  {0,2}:{1:00}  {2,-15} tier {3}{4}{5}  {6}{7}",
                    c.AtMs / 60_000, c.AtMs / 1000 % 60, c.Kind, c.Tier, c.FromCache ? " cache" : "", c.Welcome ? " welcome" : "", reward,
                    minutes > 0 ? string.Format(Ci, " ({0:0.0} min of base income)", minutes) : ""));
            }
            sb.Append("Overdrive fires:");
            foreach (var f in r.OverdriveFires)
                if (f[0] <= toMinutes * 60_000) sb.Append(string.Format(Ci, " {0}:{1:00} x{2}", f[0] / 60_000, f[0] / 1000 % 60, f[1]));
            sb.AppendLine();
            sb.AppendLine(string.Format(Ci, "edge 0-60 {0:0.000}, unlocks: Transients {1:0.0} min, Overdrive {2:0.0} min",
                r.Edge(0, 60), r.TransientsFromMs / 60_000.0, r.OverdriveFromMs / 60_000.0));
            return sb.ToString();
        }

        public static string Summary(PacingResult r)
        {
            double from;
            double quiet = r.LongestMomentGap(1, 60, out from);
            return string.Format(Ci, "{0,-6} {1,5:0.0}  {2,10}  {3,6:0.0}  {4,6:0.0}  {5,6:0.0}  {6,7:0}  {7,7:0}  {8,7:0.0}  {9,7:0.0}  {10:0.0} min from {11:0.0}",
                r.Seed, r.R0 / (double)Units.Credits, PacingResult.Stamp(r.FirstSaleMs) + ":" + (r.FirstSaleMs / 1000 % 60).ToString("00", Ci),
                r.MultipleAt(1, 0.5), r.MultipleAt(10, 0.5), r.MultipleAt(60, 5),
                r.Days >= 2 ? r.DayMultiple(1) : 0, r.Days >= 8 ? r.DayMultiple(7) : 0,
                r.MedianPurchaseGap(3, 10), r.MedianPurchaseGap(0, 60), quiet, from);
        }

        /// <summary>Minutes 0-60 every 10 seconds: what the player sees, from the samples taken at its check-ins.</summary>
        public static string Trace(PacingResult r)
        {
            var sb = new StringBuilder();
            sb.AppendLine("seed " + r.Seed + ": R0 " + (r.R0 / (double)Units.Credits).ToString("0.00", Ci) + "/s at " + (r.FirstSaleMs / 1000) + " s");
            sb.AppendLine("  time   credits   sales/s  multiple  received/s  alloy (keep)  purchases  moments | actions");
            int sample = 0, purchase = 0, moment = 0, action = 0;
            long[] last = null, prev = null;
            for (long t = 10_000; t <= 3600_000; t += 10_000)
            {
                long[] windowStart = last;
                while (sample < r.Sales.Count && r.Sales[sample][0] <= t) last = r.Sales[sample++];
                prev = windowStart;
                int bought = 0;
                while (purchase < r.PurchaseMs.Count && r.PurchaseMs[purchase] <= t) { bought++; purchase++; }
                var moments = new StringBuilder();
                while (moment < r.Moments.Count && r.Moments[moment].AtMs <= t)
                {
                    if (moments.Length > 0) moments.Append("; ");
                    moments.Append(r.Moments[moment].Label);
                    moment++;
                }
                var actions = new StringBuilder();
                while (action < r.Actions.Count && r.Actions[action].AtMs <= t)
                {
                    if (actions.Length > 0) actions.Append(", ");
                    actions.Append(r.Actions[action].Label);
                    action++;
                }
                if (actions.Length > 0) moments.Append(moments.Length > 0 ? " | " : "| ").Append(actions);
                double sales = last != null ? last[1] / (double)Units.Credits : 0;
                double credits = last != null ? last[2] / (double)Units.Credits : 0;
                double multiple = r.R0 > 0 && last != null ? last[1] / (double)r.R0 : 0;
                // Credits actually received (sales, gas and relief; no rewards) per second since the previous row.
                double received = prev != null && last != null && last[0] > prev[0] ? (last[5] - prev[5]) / (double)Units.Credits * 1000.0 / (last[0] - prev[0]) : 0;
                string alloy = last != null ? (last[3] / Units.Alloy).ToString(Ci) + " (" + (last[4] < 0 ? "all" : last[4].ToString(Ci)) + ")" : "";
                sb.AppendLine(string.Format(Ci, "  {0,2}:{1:00}  {2,8:0}  {3,8:0.0}  {4,7:0.0}x  {5,10:0.0}  {6,12}  {7,9}  {8}",
                    t / 60_000, t / 1000 % 60, credits, sales, multiple, received, alloy, bought == 0 ? "" : bought.ToString(Ci), moments));
            }
            return sb.ToString();
        }
    }
}
