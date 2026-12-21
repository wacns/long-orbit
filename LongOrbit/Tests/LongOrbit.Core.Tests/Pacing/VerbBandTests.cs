using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// The bands of v0.30.0 "Something to catch" (docs/BALANCE.md, "Transients and Overdrive"): the
    /// opening player (PacingSim.RunOpening, engaged) once per VerbPlay over five seeds, and the
    /// 30-day player with and without the verbs. Active play earns a bounded edge over idle play in
    /// the first hour, measured without compounding (PacingResult.Edge); idle players still get
    /// Overdrive and caches; the verbs move the month little; and an active month keeps the 30-day
    /// bands (a faster first hour must not finish the station on day 1).
    /// </summary>
    public class VerbBandTests
    {
        internal static readonly long[] Seeds = { 2026, 7, 12345, 99, 31337 };
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        private readonly ITestOutputHelper _out;

        public VerbBandTests(ITestOutputHelper output) { _out = output; }

        /// <summary>The opening runs: [play][seed], one day each.</summary>
        private static readonly Lazy<PacingResult[][]> Openings = new Lazy<PacingResult[][]>(() =>
        {
            var plays = new[] { VerbPlay.None, VerbPlay.Idle, VerbPlay.Active, VerbPlay.Distracted };
            var runs = new PacingResult[plays.Length][];
            for (int p = 0; p < plays.Length; p++) runs[p] = new PacingResult[Seeds.Length];
            System.Threading.Tasks.Parallel.For(0, plays.Length * Seeds.Length, i =>
                runs[i / Seeds.Length][i % Seeds.Length] = PacingSim.RunOpening(Seeds[i % Seeds.Length], 1, PlayerProfile.Engaged, null, false, plays[i / Seeds.Length]));
            return runs;
        });

        /// <summary>The month runs: [play][seed] for None, Idle and Active, 30 days each.</summary>
        private static readonly Lazy<PacingResult[][]> Months = new Lazy<PacingResult[][]>(() =>
        {
            var plays = new[] { VerbPlay.None, VerbPlay.Idle, VerbPlay.Active };
            var runs = new PacingResult[plays.Length][];
            for (int p = 0; p < plays.Length; p++) runs[p] = new PacingResult[Seeds.Length];
            System.Threading.Tasks.Parallel.For(0, plays.Length * Seeds.Length, i =>
                runs[i / Seeds.Length][i % Seeds.Length] = PacingSim.Run(Seeds[i % Seeds.Length], 30, PlayerProfile.Engaged, null, false, PacingBot.Current, plays[i / Seeds.Length]));
            return runs;
        });

        private static PacingResult[] None { get { return Openings.Value[0]; } }
        private static PacingResult[] Idle { get { return Openings.Value[1]; } }
        private static PacingResult[] Active { get { return Openings.Value[2]; } }
        private static PacingResult[] Distracted { get { return Openings.Value[3]; } }

        private static string F(double v) { return v.ToString("0.000", Ci); }

        private string Line(string what, Func<int, double> measure)
        {
            var sb = new StringBuilder(what + ":");
            for (int i = 0; i < Seeds.Length; i++) sb.Append(" seed ").Append(Seeds[i]).Append('=').Append(F(measure(i)));
            _out.WriteLine(sb.ToString());
            return sb.ToString();
        }

        // ------------------------------------------------------------------ 1-9 (design 5.2)

        /// <summary>A player who leaves the verbs alone plays the v0.29 economy exactly, sample for sample.</summary>
        [Fact]
        public void UnusedVerbsLeaveTheV029EconomyExactly()
        {
            var off = GameConfig.CreateDefault();
            off.OverdriveEnabled = false;
            off.TransientsEnabled = false;
            foreach (long seed in new long[] { 2026, 31337 })
            {
                var a = PacingSim.RunOpening(seed, 1);
                var b = PacingSim.RunOpening(seed, 1, PlayerProfile.Engaged, off);
                Assert.Equal(a.Sales.Count, b.Sales.Count);
                for (int i = 0; i < a.Sales.Count; i++) Assert.Equal(a.Sales[i], b.Sales[i]);
                Assert.Equal(a.PurchaseMs, b.PurchaseMs);
                Assert.Equal(a.Moments.Count, b.Moments.Count);
                Assert.Equal(a.Game.State.Stats.CreditsIncome, b.Game.State.Stats.CreditsIncome);
                Assert.Equal(a.Game.State.Credits, b.Game.State.Credits);
                Assert.Equal(0, a.Game.State.Stats.CreditsBoostExtra + a.Game.State.Stats.CreditsCaught + a.Game.State.Stats.TransientsCaught);
                Assert.Equal(1.0, a.Edge(0, 60));
                Assert.True(a.Game.TransientsUnlocked && a.Game.OverdriveUnlocked);   // unlocked, never used
            }
        }

        [Fact]
        public void ActivePlayEarnsAFifteenToFiftyPercentEdgeInTheFirstHour()
        {
            string ratio = Line("Active/Idle edge 0-60", i => Active[i].Edge(0, 60) / Idle[i].Edge(0, 60));
            Line("Active edge 0-60", i => Active[i].Edge(0, 60));
            Line("Idle edge 0-60", i => Idle[i].Edge(0, 60));
            Line("Distracted edge 0-60", i => Distracted[i].Edge(0, 60));
            Line("compounded EarnedAt(60) Active/Idle", i => Active[i].EarnedAt(60) / (double)Idle[i].EarnedAt(60));
            Line("compounded EarnedAt(60) Idle/None", i => Idle[i].EarnedAt(60) / (double)None[i].EarnedAt(60));
            Line("compounded EarnedAt(60) Active/None", i => Active[i].EarnedAt(60) / (double)None[i].EarnedAt(60));
            for (int i = 0; i < Seeds.Length; i++)
            {
                double r = Active[i].Edge(0, 60) / Idle[i].Edge(0, 60);
                Assert.True(r >= 1.15 && r <= 1.50, ratio);
            }
        }

        [Fact]
        public void IdlePlayersGetOverdriveAndCaches()
        {
            string idle = Line("Idle edge 0-60", i => Idle[i].Edge(0, 60));
            for (int i = 0; i < Seeds.Length; i++)
            {
                double e = Idle[i].Edge(0, 60);
                Assert.True(e >= 1.05 && e <= 1.50, idle);
                Assert.True(Idle[i].OverdriveFires.Count > 0);
                Assert.True(Idle[i].Game.State.Stats.DriftCachesOpened > 0);
                Assert.Equal(0, Idle[i].Game.State.Stats.TransientsCaught);
            }
        }

        [Fact]
        public void QuietStretchesShrink()
        {
            double from;
            // The v0.29 band (TargetCurveTests), without catches, for the player who leaves the verbs alone.
            string none = Line("None longest gap 1-60 (no catches)", i => None[i].LongestMomentGap(1, 60, out from, false));
            for (int i = 0; i < Seeds.Length; i++) Assert.True(None[i].LongestMomentGap(1, 60, out from, false) <= 6, none);
            Line("Distracted longest gap 1-60 (no catches)", i => Distracted[i].LongestMomentGap(1, 60, out from, false));
            Line("Distracted longest gap 2-62 (catches)", i => Distracted[i].LongestMomentGap(2, 62, out from, true));
            for (int i = 0; i < Seeds.Length; i++)
            {
                Distracted[i].LongestMomentGap(2, 62, out from, true);
                _out.WriteLine("  seed " + Seeds[i] + " longest gap starts at minute " + from.ToString("0.0", Ci));
            }
            string mean = Line("Distracted mean gap 2-62 (catches)", i => Distracted[i].MeanMomentGap(2, 62));
            Line("None mean gap 2-62", i => None[i].MeanMomentGap(2, 62));
            for (int i = 0; i < Seeds.Length; i++) Assert.True(Distracted[i].MeanMomentGap(2, 62) <= 4.0, mean);
        }

        [Fact]
        public void TheFirstCatchIsTheTutorialComet()
        {
            Line("Transients unlock (minute)", i => Active[i].TransientsFromMs / 60_000.0);
            Line("Overdrive unlock (minute)", i => Active[i].OverdriveFromMs / 60_000.0);
            for (int i = 0; i < Seeds.Length; i++)
            {
                var r = Active[i];
                Assert.True(r.TransientsFromMs > 0);
                Assert.NotEmpty(r.Catches);
                var first = r.Catches[0];
                long due = r.TransientsFromMs + 30_000;
                // Seen at the first check-in after the 6 s flight; the bot looks every 1-15 s.
                Assert.InRange(first.AtMs, due + 6_000, due + 6_000 + 15_000);
                Assert.Equal(TransientKind.IceComet, first.Kind);
                Assert.Equal(2, first.Tier);
                Assert.True(first.Welcome);
                Assert.False(first.FromCache);
            }
        }

        [Fact]
        public void OverdriveFirstFiresInMinutesNineToTwenty()
        {
            string fires = Line("Idle first fire (minute)", i => Idle[i].OverdriveFires.Count > 0 ? Idle[i].OverdriveFires[0][0] / 60_000.0 : -1);
            Line("Idle fires in hour 1", i => { int n = 0; foreach (var f in Idle[i].OverdriveFires) if (f[0] <= 3600_000) n += (int)f[1]; return n; });
            for (int i = 0; i < Seeds.Length; i++)
            {
                Assert.NotEmpty(Idle[i].OverdriveFires);
                double m = Idle[i].OverdriveFires[0][0] / 60_000.0;
                Assert.True(m >= 9 && m <= 20, fires);
            }
        }

        [Fact]
        public void PulsarDataStaysBounded()
        {
            string data = Line("DataAt(60) Active/Idle", i => Active[i].DataAt(60) / (double)Math.Max(1, Idle[i].DataAt(60)));
            for (int i = 0; i < Seeds.Length; i++)
                Assert.True(Active[i].DataAt(60) <= 1.8 * Idle[i].DataAt(60), data);
        }

        [Fact]
        public void TheMonthMovesLittle()
        {
            var m = Months.Value;
            foreach (int play in new[] { 1, 2 })
                foreach (int day in new[] { 1, 7, 29 })
                {
                    int dd = day, pp = play;
                    Line((play == 1 ? "Idle" : "Active") + "/None production day " + day, i => m[pp][i].DayStats[dd].Produced / (double)m[0][i].DayStats[dd].Produced);
                    Line((play == 1 ? "Idle" : "Active") + "/None IncomeBetween day " + day, i => m[pp][i].IncomeBetween(24 * dd - 3, 24 * dd + 3) / (double)m[0][i].IncomeBetween(24 * dd - 3, 24 * dd + 3));
                }
            foreach (int play in new[] { 1, 2 })
            {
                double sum = 0;
                int n = 0;
                foreach (int day in new[] { 1, 7, 29 })
                {
                    int dd = day;
                    string line = Line((play == 1 ? "Idle" : "Active") + "/None production day " + day, i => m[play][i].DayStats[dd].Produced / (double)m[0][i].DayStats[dd].Produced);
                    for (int i = 0; i < Seeds.Length; i++)
                    {
                        double r = m[play][i].DayStats[day].Produced / (double)m[0][i].DayStats[day].Produced;
                        Assert.True(r >= 0.97 && r <= 1.12, line);
                        sum += r; n++;
                    }
                }
                Assert.True(sum / n >= 1.00, (play == 1 ? "Idle" : "Active") + " mean " + F(sum / n));
            }
        }

        [Fact]
        public void AnActiveMonthKeepsTheThirtyDayBands()
        {
            var active = Months.Value[2];
            Line("Active day-1 station level", i => active[i].DayStats[1].StationLevel);
            Line("Active station 10 (hours)", i => active[i].FirstHours("station", 10));
            Line("Active day-2 levels to max", i => active[i].DayStats[2].LevelsToMax);
            Line("Active catches in 30 days", i => active[i].Catches.Count);
            for (int i = 0; i < Seeds.Length; i++)
            {
                var r = active[i];
                Assert.True(r.DayStats[1].StationLevel <= 9, "seed " + r.Seed + ": station " + r.DayStats[1].StationLevel + " on day 1");
                double station10 = r.FirstHours("station", 10);
                Assert.InRange(station10, 48, 21 * 24);
                Assert.True(r.DayStats[2].LevelsToMax >= 10, "seed " + r.Seed + ": " + r.DayStats[2].LevelsToMax + " levels to max on day 2");
                Assert.True(r.Game.IsMilestoneUnlocked(41), "seed " + r.Seed + ": no Spotter");
                Assert.True(r.Game.IsMilestoneUnlocked(42), "seed " + r.Seed + ": no Comet Chaser");
            }
            // On day 7 the mean catch is worth at least a minute of that moment's base income (credits only: comets and goldens).
            string worth = Line("Active day-7 mean catch (base income minutes)", i => MeanWorth(active[i], 7));
            for (int i = 0; i < Seeds.Length; i++) Assert.True(MeanWorth(active[i], 7) >= 1.0, worth);
        }

        /// <summary>The mean catch on a day in minutes of the base income when it was seen (credits; other kinds count 0).</summary>
        private static double MeanWorth(PacingResult r, int day)
        {
            double sum = 0;
            int n = 0;
            foreach (var c in r.Catches)
            {
                if (c.AtMs < day * 24 * 3600_000L || c.AtMs >= (day + 1) * 24 * 3600_000L || c.BasePerSecond <= 0) continue;
                sum += c.Credits / (double)(c.BasePerSecond * 60);
                n++;
            }
            return n == 0 ? 0 : sum / n;
        }
    }
}
