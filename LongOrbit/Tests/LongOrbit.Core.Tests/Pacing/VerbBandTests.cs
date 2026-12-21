using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
    ///
    /// v0.30.0 shipped both verbs switched off because three of these bands failed; v0.30.1 switches
    /// them on (GameConfig.CreateDefault; V030.Config is now the default rules) after fixing what the
    /// bands found (docs/BALANCE.md, "The verbs switched on, v0.30.1"): the Derelict paid about 2.5
    /// times its budget (band 2: DerelictAlloySeconds 90 -> 36), the opening had a research silence in
    /// minutes 48-63 that a faster player reached inside the hour (band 4: Orbital Platforms 900 -> 340
    /// s), and the month band asked single days of single seeds for what only a mean over many seeds
    /// can show (band 8, restated on 30 seeds with the reasons at TheMonthMovesLittle).
    /// SweepVerbs, NoiseFloor and WideSeeds rewrite the numbers when asked:
    ///   $env:LONGORBIT_VERB_SWEEP = "$PWD\sweep.txt"; $env:LONGORBIT_VERB_VARIANTS = "base;comet=90;stack=1"
    ///   dotnet test Tests\LongOrbit.Core.Tests --filter SweepVerbs
    ///   $env:LONGORBIT_VERB_NOISE = "$PWD\noise.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter NoiseFloor
    ///   $env:LONGORBIT_VERB_WIDE = "$PWD\wide.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter WideSeeds
    /// </summary>
    public class VerbBandTests
    {
        internal static readonly long[] Seeds = { 2026, 7, 12345, 99, 31337 };

        /// <summary>
        /// The month seeds (band 8, v0.30.1): the five band seeds first (band 9 reads those), then 25
        /// more, 1000 + 7919 i. A mean over 30 seeds is what the band asserts (TheMonthMovesLittle).
        /// </summary>
        internal static readonly long[] MonthSeeds = Seeds.Concat(Enumerable.Range(0, 25).Select(i => 1000 + 7919L * i)).ToArray();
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
                runs[i / Seeds.Length][i % Seeds.Length] = PacingSim.RunOpening(Seeds[i % Seeds.Length], 1, PlayerProfile.Engaged, V030.Config(), false, plays[i / Seeds.Length]));
            return runs;
        });

        /// <summary>The month runs: [play][seed] for None, Idle and Active, 30 days each, over MonthSeeds (the band seeds first).</summary>
        private static readonly Lazy<PacingResult[][]> Months = new Lazy<PacingResult[][]>(() =>
        {
            var plays = new[] { VerbPlay.None, VerbPlay.Idle, VerbPlay.Active };
            int n = MonthSeeds.Length;
            var runs = new PacingResult[plays.Length][];
            for (int p = 0; p < plays.Length; p++) runs[p] = new PacingResult[n];
            System.Threading.Tasks.Parallel.For(0, plays.Length * n, i =>
                runs[i / n][i % n] = PacingSim.Run(MonthSeeds[i % n], 30, PlayerProfile.Engaged, V030.Config(), false, PacingBot.Current, plays[i / n]));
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

        /// <summary>
        /// A player who leaves the verbs alone plays the economy without them exactly, sample for sample
        /// (the v0.29 economy, but for Orbital Platforms at 340 s since v0.30.1).
        /// </summary>
        [Fact]
        public void UnusedVerbsLeaveTheV029EconomyExactly()
        {
            var off = GameConfig.CreateDefault();
            off.OverdriveEnabled = false;
            off.TransientsEnabled = false;
            foreach (long seed in new long[] { 2026, 31337 })
            {
                var a = PacingSim.RunOpening(seed, 1, PlayerProfile.Engaged, V030.Config());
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
            Line("Active/Idle edge 0-60, the verbs' alloy sold by hand as base sales", i => Active[i].EdgeWithHandSales(0, 60) / Idle[i].EdgeWithHandSales(0, 60));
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
            // The v0.29 band (TargetCurveTests), without catches, for the player who leaves the verbs alone:
            // a regression guard only (that player plays the economy without the verbs exactly). The band
            // as the design meant it, for the players who have the verbs, is TheVerbsKeepTheOpeningsOtherMoments.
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

        /// <summary>
        /// Band 4 as the design meant it (v0.30.0 review): the v0.29 moment-gap band (the longest gap
        /// in minutes 1-60 at most 6, TargetCurveTests), without counting catches, for every player
        /// who has the verbs: the verbs must not thin out the opening's other moments. QuietStretchesShrink
        /// checks it only for the None player, which leaves the verbs alone.
        ///
        /// v0.30.1: unchanged as a band. It failed in v0.30.0 (Idle 11.5 minutes on seed 31337) because
        /// the opening's research went quiet from Lane Plotting (minute 48) to the end of Orbital
        /// Platforms (minute 63-66): a player made a little faster by the verbs ran out of the moments
        /// that wait on credits inside that stretch, and the None player has the same stretch just after
        /// minute 60 (on 100 seeds it failed this bound on 27). Orbital Platforms at 340 s closes it:
        /// 100 seeds over 6 minutes, None 5, Idle 1, Active 2, Distracted 5 (docs/BALANCE.md, v0.30.1).
        /// </summary>
        [Fact]
        public void TheVerbsKeepTheOpeningsOtherMoments()
        {
            double from;
            var lines = new List<string>();
            foreach (var run in new[] { Tuple.Create("Idle", Idle), Tuple.Create("Active", Active), Tuple.Create("Distracted", Distracted) })
            {
                var r = run.Item2;
                lines.Add(Line(run.Item1 + " longest gap 1-60 (no catches)", i => r[i].LongestMomentGap(1, 60, out from, false)));
            }
            string all = string.Join(Environment.NewLine, lines);
            foreach (var r in new[] { Idle, Active, Distracted })
                for (int i = 0; i < Seeds.Length; i++) Assert.True(r[i].LongestMomentGap(1, 60, out from, false) <= 6, all);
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

        /// <summary>
        /// Band 8: the verbs move the month little. Idle/None and Active/None production on days 1, 7
        /// and 29, each as the mean over MonthSeeds (30 seeds), in [0.97, 1.12]; for each play the mean
        /// of its three day means at least 1.00.
        ///
        /// v0.30.1, a written change of definition (docs/BALANCE.md, v0.30.1): the design asked it per
        /// seed and per day. A single day of a single seed measures which path the simulated player
        /// took, not what the verbs do: with no verbs and no rule changed, redrawing only the times of
        /// its sessions (PacingNoise.SessionSalt) leaves [0.97, 1.12] on 7 of 30 seeds on day 1 and 11 of
        /// 30 on day 7. The verbs pay only extra, yet a seed can end below None: with every payout zeroed
        /// the verb runs are identical to None, and the Active run of seed 16838 goes from 0.829 on day
        /// 29 to 1.013 when its Transient schedule starts one second later. The mean over 30 seeds is
        /// what the verbs do to the month. Day 29 scatters more than the session redraws do (standard
        /// deviation 0.04-0.06 against 0.02), so the per-seed tail is printed and recorded.
        ///
        /// Since the v0.30.1 review, the month of each seed is gated too, loosely: days 1-29 production
        /// against None at least MonthSeedFloor (0.93) on every month seed. A seed below MonthShiftBelow
        /// (0.96) is run again with its first Transient 1 and 2 s later (TransientFirstDelaySeconds 31,
        /// 32; the None run is identical at all three, checked on seeds 7, 16838 and 183137) and the median of the three counts: that removes the
        /// schedule chaos (Active 16838: 0.842, 1.018, 1.029) and keeps a steady deficit (Active 183137:
        /// 0.942, 0.938, 0.949), so a play that costs some seeds 10-15% of a month fails here even when
        /// the 30-seed means pass.
        /// </summary>
        [Fact]
        public void TheMonthMovesLittle()
        {
            var m = Months.Value;
            int n = MonthSeeds.Length;
            var lines = new List<string>();
            foreach (int play in new[] { 1, 2 })
            {
                string who = play == 1 ? "Idle" : "Active";
                double sum = 0;
                foreach (int day in new[] { 1, 7, 29 })
                {
                    int dd = day, pp = play;
                    Line(who + "/None production day " + day + " (band seeds)", i => m[pp][i].DayStats[dd].Produced / (double)m[0][i].DayStats[dd].Produced);
                    var r = Enumerable.Range(0, n).Select(i => m[pp][i].DayStats[dd].Produced / (double)m[0][i].DayStats[dd].Produced).ToArray();
                    double mean = r.Average();
                    sum += mean;
                    string line = who + "/None day " + day + " over " + n + " seeds: mean " + F(mean) + ", min " + F(r.Min()) + ", max " + F(r.Max())
                                  + ", outside [0.97, 1.12] on " + r.Count(x => x < 0.97 || x > 1.12) + " (" + string.Join(" ", Enumerable.Range(0, n).Where(i => r[i] < 0.97 || r[i] > 1.12).Select(i => MonthSeeds[i] + "=" + F(r[i]))) + ")";
                    _out.WriteLine(line);
                    lines.Add(line);
                    Assert.True(mean >= 0.97 && mean <= 1.12, line);
                }
                var cum = Enumerable.Range(0, n).Select(i => MonthProduced(m[play][i]) / MonthProduced(m[0][i])).ToArray();
                var earned = Enumerable.Range(0, n).Select(i => MonthEarned(m[play][i]) / MonthEarned(m[0][i])).ToArray();
                _out.WriteLine(who + "/None production days 1-29 over " + n + " seeds: mean " + F(cum.Average()) + ", min " + F(cum.Min()) + ", max " + F(cum.Max()));
                _out.WriteLine(who + "/None credits earned days 1-29 (verb payouts included) over " + n + " seeds: mean " + F(earned.Average()) + ", min " + F(earned.Min()) + ", max " + F(earned.Max()));
                Assert.True(sum / 3 >= 1.00, who + " mean " + F(sum / 3) + Environment.NewLine + string.Join(Environment.NewLine, lines));

                // Per seed: a month that ends low is run again with its Transient schedule 1 and 2 s later.
                var low = Enumerable.Range(0, n).Where(i => cum[i] < MonthShiftBelow).ToArray();
                int ppl = play;
                System.Threading.Tasks.Parallel.For(0, low.Length * 2, k => ShiftedMonth(ppl, low[k / 2], 1 + k % 2));
                var fails = new List<string>();
                foreach (int i in low)
                {
                    var three = new[] { cum[i], MonthProduced(ShiftedMonth(play, i, 1)) / MonthProduced(m[0][i]), MonthProduced(ShiftedMonth(play, i, 2)) / MonthProduced(m[0][i]) };
                    var e3 = new[] { earned[i], MonthEarned(ShiftedMonth(play, i, 1)) / MonthEarned(m[0][i]), MonthEarned(ShiftedMonth(play, i, 2)) / MonthEarned(m[0][i]) };
                    double median = three.OrderBy(x => x).ElementAt(1);
                    string line = who + "/None seed " + MonthSeeds[i] + " days 1-29, first Transient +0/+1/+2 s: production " + string.Join(" / ", three.Select(F)) + " (median " + F(median) + "), earned " + string.Join(" / ", e3.Select(F));
                    _out.WriteLine(line);
                    if (median < MonthSeedFloor) fails.Add(line);
                }
                Assert.True(fails.Count == 0, string.Join(Environment.NewLine, fails));
            }
        }

        /// <summary>A month seed whose days 1-29 production against None is below this is run again with its schedule shifted (TheMonthMovesLittle).</summary>
        private const double MonthShiftBelow = 0.96;
        /// <summary>
        /// The floor on a month seed's days 1-29 production against None, as the median of its three
        /// schedules (TheMonthMovesLittle). The steady deficits are 0.94-0.96 (Active 183137 0.942, seed
        /// 7 0.951; Idle 16838 0.950, seed 7 0.958); a play that cost some seeds 7% or more fails.
        /// </summary>
        private const double MonthSeedFloor = 0.93;

        private static double MonthProduced(PacingResult r) { return Enumerable.Range(1, 29).Sum(d => (double)r.DayStats[d].Produced); }
        private static double MonthEarned(PacingResult r) { return Enumerable.Range(1, 29).Sum(d => (double)r.DayStats[d].Earned); }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, PacingResult> ShiftedMonths = new System.Collections.Concurrent.ConcurrentDictionary<string, PacingResult>();

        /// <summary>
        /// The month run of a play (1 Idle, 2 Active) on MonthSeeds[i] with the first Transient
        /// <paramref name="shift"/> seconds later (TransientFirstDelaySeconds): the same rules, another
        /// Transient schedule. The None run does not depend on it (it never catches or opens anything;
        /// identical at 30, 31 and 32 s on seeds 7, 16838 and 183137).
        /// </summary>
        private static PacingResult ShiftedMonth(int play, int i, int shift)
        {
            return ShiftedMonths.GetOrAdd(play + "/" + i + "/" + shift, _ =>
            {
                var c = V030.Config();
                c.TransientFirstDelaySeconds += shift;
                return PacingSim.Run(MonthSeeds[i], 30, PlayerProfile.Engaged, c, false, PacingBot.Current, play == 1 ? VerbPlay.Idle : VerbPlay.Active);
            });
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

        // ------------------------------------------------------------------ measuring aids (off by default)

        /// <summary>
        /// The band numbers for a list of variants of the verbs-on rules (LONGORBIT_VERB_VARIANTS, ";"
        /// between variants, "," between changes, e.g. "base;comet=90,cache=400;stack=1"), written to
        /// LONGORBIT_VERB_SWEEP. LONGORBIT_VERB_MONTH=1 adds the month runs (band 8). The retune walk in
        /// docs/BALANCE.md was measured with it.
        /// </summary>
        [Fact]
        public void SweepVerbs()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_VERB_SWEEP");
            if (string.IsNullOrEmpty(path)) return;
            string list = Environment.GetEnvironmentVariable("LONGORBIT_VERB_VARIANTS");
            bool month = Environment.GetEnvironmentVariable("LONGORBIT_VERB_MONTH") == "1";
            var sb = new StringBuilder();
            foreach (string variant in (string.IsNullOrEmpty(list) ? "base" : list).Split(';'))
            {
                string name = variant;
                Func<GameConfig> make = () => Variant(name);
                var idle = new PacingResult[5]; var act = new PacingResult[5]; var dis = new PacingResult[5];
                var mi = new PacingResult[5]; var ma = new PacingResult[5]; var none = new PacingResult[5]; var non = new PacingResult[5];
                System.Threading.Tasks.Parallel.For(0, 35, k =>
                {
                    int i = k % 5, what = k / 5;
                    if (what == 0) idle[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.Idle);
                    if (what == 1) act[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.Active);
                    if (what == 2) dis[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.Distracted);
                    if (what == 3 && month) mi[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, make(), false, PacingBot.Current, VerbPlay.Idle);
                    if (what == 4 && month) ma[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, make(), false, PacingBot.Current, VerbPlay.Active);
                    if (what == 5 && month) none[i] = PacingSim.Run(Seeds[i], 30, PlayerProfile.Engaged, make(), false, PacingBot.Current, VerbPlay.None);
                    if (what == 6) non[i] = PacingSim.RunOpening(Seeds[i], 1, PlayerProfile.Engaged, make(), false, VerbPlay.None);
                });
                Func<Func<int, double>, string> all = f => string.Join(" ", Enumerable.Range(0, 5).Select(i => f(i).ToString("0.000", Ci)));
                sb.AppendLine("== " + name);
                sb.AppendLine("  A/I edge       " + all(i => act[i].Edge(0, 60) / idle[i].Edge(0, 60)));
                sb.AppendLine("  A/I edge (raw) " + all(i => act[i].EdgeWithHandSales(0, 60) / idle[i].EdgeWithHandSales(0, 60)));
                sb.AppendLine("  Idle edge      " + all(i => idle[i].Edge(0, 60)));
                sb.AppendLine("  Active edge    " + all(i => act[i].Edge(0, 60)));
                sb.AppendLine("  data A/I       " + all(i => act[i].DataAt(60) / (double)idle[i].DataAt(60)));
                sb.AppendLine("  Distr mean gap " + all(i => dis[i].MeanMomentGap(2, 62)));
                double from;
                sb.AppendLine("  Distr longest  " + all(i => dis[i].LongestMomentGap(2, 62, out from, true)));
                sb.AppendLine("  band 4 Idle    " + all(i => idle[i].LongestMomentGap(1, 60, out from, false)));
                sb.AppendLine("  band 4 Active  " + all(i => act[i].LongestMomentGap(1, 60, out from, false)));
                sb.AppendLine("  band 4 Distr   " + all(i => dis[i].LongestMomentGap(1, 60, out from, false)));
                sb.AppendLine("  band 4 None    " + all(i => non[i].LongestMomentGap(1, 60, out from, false)));
                sb.AppendLine("  x60 None       " + all(i => non[i].MultipleAt(60, 5)));
                sb.AppendLine("  x60 Idle       " + all(i => idle[i].MultipleAt(60, 5)));
                sb.AppendLine("  x60 Active     " + all(i => act[i].MultipleAt(60, 5)));
                sb.AppendLine("  x60 Distr      " + all(i => dis[i].MultipleAt(60, 5)));
                sb.AppendLine("  EarnedAt(60) None " + all(i => non[i].EarnedAt(60)));
                if (month)
                    foreach (int d in new[] { 1, 7, 29 })
                    {
                        int dd = d;
                        sb.AppendLine("  Idle/None d" + d.ToString(Ci).PadRight(3) + "  " + all(i => mi[i].DayStats[dd].Produced / (double)none[i].DayStats[dd].Produced));
                        sb.AppendLine("  Active/None d" + d.ToString(Ci).PadRight(3) + all(i => ma[i].DayStats[dd].Produced / (double)none[i].DayStats[dd].Produced));
                    }
                if (month)
                {
                    sb.AppendLine("  band 9 station day 1  " + all(i => ma[i].DayStats[1].StationLevel));
                    sb.AppendLine("  band 9 station 10 (h) " + all(i => ma[i].FirstHours("station", 10)));
                    sb.AppendLine("  band 9 day-2 to max   " + all(i => ma[i].DayStats[2].LevelsToMax));
                    sb.AppendLine("  band 9 has 41 and 42  " + all(i => ma[i].Game.IsMilestoneUnlocked(41) && ma[i].Game.IsMilestoneUnlocked(42) ? 1 : 0));
                    sb.AppendLine("  band 9 day-7 worth    " + all(i => MeanWorth(ma[i], 7)));
                }
                File.WriteAllText(path, sb.ToString());
            }
        }

        /// <summary>The verbs-on rules with the changes a variant name lists (see SweepVerbs).</summary>
        internal static GameConfig Variant(string name)
        {
            var c = V030.Config();
            foreach (var change in name.Split(','))
            {
                if (change == "base" || change.Length == 0) continue;
                var kv = change.Split('=');
                int v = int.Parse(kv[1], Ci);
                switch (kv[0])
                {
                    case "stack": c.TradeWindowStacksAdditive = v == 1; break;
                    case "comet": c.CometIncomeSeconds = v; break;
                    case "golden": c.GoldenIncomeSeconds = v; break;
                    case "tut": c.TutorialCometTier = v; break;
                    case "tw": c.TradeWindowTierSeconds = new[] { v, 2 * v, 4 * v }; break;
                    case "cache": c.DriftCachePermille = v; break;
                    case "od": c.OverdriveSalePermille = v; break;
                    case "notch": c.OverdriveNotchSeconds = v; break;
                    case "start": c.StartCredits = v; break;
                    case "t3": c.TransientTierMultiplier = new[] { 1, 3, v }; break;
                    case "derelict": c.DerelictAlloySeconds = v; break;
                    case "op": c.FindResearch(GameConfig.ResearchOrbitalPlatforms).Seconds = v; break;
                    default: throw new ArgumentException("unknown change " + kv[0]);
                }
            }
            return c;
        }

        /// <summary>
        /// The opening bands on 100 other seeds (1000 + 7919 i; the band seeds are not among them), for
        /// each variant of LONGORBIT_VERB_VARIANTS (as SweepVerbs), written to LONGORBIT_VERB_WIDE: the
        /// share outside bands 2 (both edges), 3, 4 and 7, the income multiple at minute 60 of every
        /// player against the TargetCurve ceiling of 140, and the None player's credits earned by minute
        /// 60 against the first variant's. docs/BALANCE.md's 100-seed numbers (v0.30.1) come from it.
        /// </summary>
        [Fact]
        public void WideSeeds()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_VERB_WIDE");
            if (string.IsNullOrEmpty(path)) return;
            string list = Environment.GetEnvironmentVariable("LONGORBIT_VERB_VARIANTS");
            var variants = (string.IsNullOrEmpty(list) ? "base" : list).Split(';');
            var seeds = Enumerable.Range(0, 100).Select(i => 1000 + 7919L * i).ToArray();
            var plays = new[] { VerbPlay.None, VerbPlay.Idle, VerbPlay.Active, VerbPlay.Distracted };
            int n = seeds.Length, np = plays.Length;
            var runs = new PacingResult[variants.Length, np, n];
            System.Threading.Tasks.Parallel.For(0, variants.Length * np * n, k =>
            {
                int v = k / (np * n), p = k / n % np, i = k % n;
                runs[v, p, i] = PacingSim.RunOpening(seeds[i], 1, PlayerProfile.Engaged, Variant(variants[v]), false, plays[p]);
            });
            Func<IEnumerable<double>, string> stats = xs =>
            {
                var a = xs.OrderBy(x => x).ToArray();
                return "min " + F(a[0]) + ", median " + F(a[a.Length / 2]) + ", mean " + F(a.Average()) + ", max " + F(a[a.Length - 1]);
            };
            var sb = new StringBuilder("seeds 1000 + 7919 i, i = 0..99" + Environment.NewLine);
            for (int v = 0; v < variants.Length; v++)
            {
                int vv = v;
                Func<int, int, PacingResult> r = (p, i) => runs[vv, p, i];
                sb.AppendLine("== " + variants[v]);
                var edge = Enumerable.Range(0, n).Select(i => r(2, i).Edge(0, 60) / r(1, i).Edge(0, 60)).ToArray();
                var raw = Enumerable.Range(0, n).Select(i => r(2, i).EdgeWithHandSales(0, 60) / r(1, i).EdgeWithHandSales(0, 60)).ToArray();
                sb.AppendLine("  band 2 A/I edge: below 1.15 on " + edge.Count(x => x < 1.15) + ", above 1.50 on " + edge.Count(x => x > 1.50) + "; " + stats(edge));
                sb.AppendLine("  band 2 A/I edge, raw formula (hand sales as base): below 1.15 on " + raw.Count(x => x < 1.15) + ", above 1.50 on " + raw.Count(x => x > 1.50) + "; " + stats(raw));
                var idle = Enumerable.Range(0, n).Select(i => r(1, i).Edge(0, 60)).ToArray();
                sb.AppendLine("  band 3 Idle edge: outside [1.05, 1.50] on " + idle.Count(x => x < 1.05 || x > 1.50) + "; " + stats(idle));
                double from;
                for (int p = 0; p < np; p++)
                {
                    int pp = p;
                    var gap = Enumerable.Range(0, n).Select(i => r(pp, i).LongestMomentGap(1, 60, out from, false)).ToArray();
                    var x60 = Enumerable.Range(0, n).Select(i => r(pp, i).MultipleAt(60, 5)).ToArray();
                    sb.AppendLine("  " + plays[p].ToString().PadRight(10) + " band 4 gap over 6 on " + gap.Count(x => x > 6) + " (" + stats(gap) + "); x60 above 140 on "
                                  + x60.Count(x => x > 140) + " (" + stats(x60) + ")");
                }
                var data = Enumerable.Range(0, n).Select(i => r(2, i).DataAt(60) / (double)Math.Max(1, r(1, i).DataAt(60))).ToArray();
                sb.AppendLine("  band 7 data A/I over 1.8 on " + data.Count(x => x > 1.8) + "; " + stats(data));
                if (v > 0)
                {
                    var earned = Enumerable.Range(0, n).Select(i => r(0, i).EarnedAt(60) / (double)runs[0, 0, i].EarnedAt(60)).ToArray();
                    sb.AppendLine("  None EarnedAt(60) against " + variants[0] + ": below 1 on " + earned.Count(x => x < 1) + "; " + stats(earned));
                    // Against the first variant's None: v0.30.0 shipped the verbs off, so its players were all that one.
                    var earnedIdle = Enumerable.Range(0, n).Select(i => r(1, i).EarnedAt(60) / (double)runs[0, 0, i].EarnedAt(60)).ToArray();
                    sb.AppendLine("  Idle EarnedAt(60) against " + variants[0] + " None: below 1 on " + earnedIdle.Count(x => x < 1) + "; " + stats(earnedIdle));
                }
            }
            File.WriteAllText(path, sb.ToString());
        }

        /// <summary>
        /// The noise floor of band 8 (v0.30.1): the 30-day player that leaves the verbs alone, against
        /// itself with no rule changed: its session times redrawn (PacingNoise.SessionSalt 1), and one or
        /// five minutes of income given once at hour 30. Days 1, 7 and 29 and days 1-29 over MonthSeeds,
        /// written to LONGORBIT_VERB_NOISE. (Until v0.30.1 it changed the starting credits, which the
        /// first purchases round away: most seeds came out identical, which says nothing.)
        /// </summary>
        [Fact]
        public void NoiseFloor()
        {
            string path = Environment.GetEnvironmentVariable("LONGORBIT_VERB_NOISE");
            if (string.IsNullOrEmpty(path)) return;
            var noises = new[]
            {
                Tuple.Create("sessions redrawn", new PacingNoise { SessionSalt = 1 }),
                Tuple.Create("1 min of income at hour 30", new PacingNoise { GiftAtHour = 30, GiftMinutes = 1 }),
                Tuple.Create("5 min of income at hour 30", new PacingNoise { GiftAtHour = 30, GiftMinutes = 5 }),
            };
            int n = MonthSeeds.Length;
            var runs = new PacingResult[noises.Length + 1, n];
            System.Threading.Tasks.Parallel.For(0, (noises.Length + 1) * n, k =>
            {
                int v = k / n, i = k % n;
                runs[v, i] = PacingSim.Run(MonthSeeds[i], 30, PlayerProfile.Engaged, V030.Config(), false, PacingBot.Current, VerbPlay.None, v == 0 ? null : noises[v - 1].Item2);
            });
            var sb = new StringBuilder("seeds " + string.Join(" ", MonthSeeds) + Environment.NewLine);
            for (int v = 1; v <= noises.Length; v++)
            {
                int vv = v;
                foreach (int d in new[] { 1, 7, 29, 0 })
                {
                    int dd = d;
                    Func<PacingResult, double> produced = r => dd > 0 ? r.DayStats[dd].Produced : Enumerable.Range(1, 29).Sum(x => (double)r.DayStats[x].Produced);
                    var r = Enumerable.Range(0, n).Select(i => produced(runs[vv, i]) / produced(runs[0, i])).ToArray();
                    double mean = r.Average(), sd = Math.Sqrt(r.Select(x => (x - mean) * (x - mean)).Sum() / n);
                    sb.AppendLine(noises[v - 1].Item1 + (d > 0 ? ", day " + d : ", days 1-29") + ": mean " + F(mean) + " sd " + F(sd) + " min " + F(r.Min()) + " max " + F(r.Max())
                                  + ", outside [0.97, 1.12] on " + r.Count(x => x < 0.97 || x > 1.12) + " of " + n + "; band seeds " + string.Join(" ", r.Take(Seeds.Length).Select(F)));
                }
            }
            File.WriteAllText(path, sb.ToString());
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
