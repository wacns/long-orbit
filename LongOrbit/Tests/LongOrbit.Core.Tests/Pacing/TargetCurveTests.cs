using System;
using System.Text;
using Xunit;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// The written target curve of v0.29.0, "the opening that grabs" (docs/BALANCE.md), asserted on
    /// the opening player (PacingSim.RunOpening, engaged from the second hour) over five seeds.
    ///
    /// The measures, fixed before tuning (BALANCE.md says how they came about):
    /// - R0, the first sale rate: Game.SalesPerTick() at the first check-in where it is above zero,
    ///   read right after the settlement. Sold-route deliveries at the market price plus gas; no relief
    ///   grants, no rewards.
    /// - The income multiple at minute M: the mean SalesPerTick of the check-ins in the half minute
    ///   ending at M (minutes 1 and 10) or the five minutes ending at M (minute 60), over R0.
    /// - The income multiple on day D: production income (Stats.CreditsIncome: sales, gas, and relief,
    ///   which is nothing once the player holds 250 credits) per second over the six hours around
    ///   24 * D hours, over R0.
    /// - A purchase: a check-in in which the player invested credits (Stats.CreditsInvested rose) or
    ///   started a research project. Seconds between purchases: the gaps between consecutive ones;
    ///   the median of the gaps ending in the window.
    /// - A big moment: a breakpoint reached, a world revealed by a survey, a star system opened, a
    ///   colony founded, a research project done, a command station level.
    /// </summary>
    public class TargetCurveTests
    {
        private static readonly long[] Seeds = { 2026, 7, 12345, 99, 31337 };

        private static readonly Lazy<PacingResult[]> Runs = new Lazy<PacingResult[]>(() =>
        {
            var runs = new PacingResult[Seeds.Length];
            System.Threading.Tasks.Parallel.For(0, Seeds.Length, i => runs[i] = PacingSim.RunOpening(Seeds[i], 8));
            return runs;
        });

        private static string All(Func<PacingResult, double> measure)
        {
            var sb = new StringBuilder();
            foreach (var r in Runs.Value) sb.Append(" seed ").Append(r.Seed).Append('=').Append(measure(r).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        private static void Band(string what, Func<PacingResult, double> measure, double low, double high)
        {
            foreach (var r in Runs.Value)
            {
                double v = measure(r);
                Assert.True(v >= low && v <= high, what + " outside " + low + "-" + high + ":" + All(measure));
            }
        }

        [Fact]
        public void TheFirstSaleComesWithinHalfAMinuteAndSetsR0()
        {
            // One level 1 hauler on its 75 s round trip: 0.8 ore a second at 2 credits.
            Band("first sale (s)", r => r.FirstSaleMs / 1000.0, 0, 30);
            Band("R0 (credits/s)", r => r.R0 / (double)Units.Credits, 1.6, 1.6);
        }

        [Fact]
        public void IncomeIsAboutR0AtOneMinute()
        {
            Band("multiple at 1 min", r => r.MultipleAt(1, 0.5), 0.8, 1.5);
        }

        [Fact]
        public void IncomeIsTenToFifteenTimesR0AtTenMinutes()
        {
            Band("multiple at 10 min", r => r.MultipleAt(10, 0.5), 10, 15);
        }

        [Fact]
        public void IncomeIsAboutAHundredTimesR0AtSixtyMinutes()
        {
            Band("multiple at 60 min", r => r.MultipleAt(60, 5), 70, 140);
        }

        [Fact]
        public void IncomeIsAboutAThousandTimesR0OnDayOne()
        {
            Band("multiple on day 1", r => r.DayMultiple(1), 700, 1400);
        }

        [Fact]
        public void IncomeKeepsGrowingInTheFirstWeek()
        {
            Band("multiple on day 7", r => r.DayMultiple(7), 2000, 5000);
        }

        [Fact]
        public void APurchaseEveryTenToTwentySecondsInMinutesThreeToTen()
        {
            Band("median seconds between purchases, minutes 3-10", r => r.MedianPurchaseGap(3, 10), 10, 20);
        }

        [Fact]
        public void APurchaseAtLeastEveryMinuteInTheFirstHour()
        {
            Band("median seconds between purchases, minutes 0-60", r => r.MedianPurchaseGap(0, 60), 0.1, 60);
        }

        [Fact]
        public void ABigMomentAtLeastEveryFiveMinutesInTheFirstHour()
        {
            double from;
            Band("longest stretch without a big moment, minutes 1-60", r => r.LongestMomentGap(1, 60, out from), 0, 5);
        }
    }
}
