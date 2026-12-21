using System.Globalization;
using System.Threading;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// v0.32.0 (audit 20): the cards show rates per second and stocks as whole units below 1000,
    /// K/M/B/T from 1000 up. Compact and Amount are unchanged (the pops and older tests rely on them).
    /// </summary>
    public class FormatTests
    {
        [Fact]
        public void PerSecondShowsAPerTickRateEverySecond()
        {
            // One tick is one second, so the per-second figure is the per-tick rate in whole units.
            Assert.Equal(1000L, Units.TickMs);
            Assert.Equal("1/s", Format.PerSecond(1000, Res.Ore));
            Assert.Equal("1.5/s", Format.PerSecond(1500, Res.Ore));
            Assert.Equal("0.8/s", Format.PerSecond(800, Res.Ore));
            Assert.Equal("3/s", Format.PerSecond(3 * Units.Credits, Res.Credits));
            Assert.Equal("0.1/s", Format.PerSecond(100_000, Res.Data));
            Assert.Equal("12.5K/s", Format.PerSecond(12_500 * Units.Ore, Res.Ore));
            Assert.Equal("3.2M/s", Format.PerSecond(3_200_000 * Units.Alloy, Res.Alloy));
            Assert.Equal("0/s", Format.PerSecond(0, Res.Ore));
            Assert.Equal("-1.5/s", Format.PerSecond(-1500, Res.Ore));
            // Below one unit a second: hundredths, so a slow rate never reads 0.
            Assert.Equal("0.05/s", Format.PerSecond(50, Res.Ore));
            Assert.Equal("0.12/s", Format.PerSecond(125, Res.Ore));
            Assert.Equal("0.08/s", Format.PerSecond(80_000, Res.Data));   // a level 1 Laboratory at 80% power
            Assert.Equal("0.5/s", Format.PerSecond(500, Res.Ore));
            Assert.Equal("<0.01/s", Format.PerSecond(5, Res.Ore));
            Assert.Equal("-0.05/s", Format.PerSecond(-50, Res.Ore));
            Assert.Equal("1/s", Format.PerSecond(1000, Res.Ore));
            Assert.Equal("1.2/s", Format.PerSecond(1_250, Res.Ore));
            // The same figure as the per-minute one, sixty times smaller.
            Assert.Equal("60/min", Format.PerMinute(1000, Res.Ore));
        }

        [Fact]
        public void PerSecondNumberIsThePerSecondFigureWithoutItsUnit()
        {
            Assert.Equal("1.5", Format.PerSecondNumber(1500, Res.Ore));
            Assert.Equal("1.5/s", Format.PerSecond(1500, Res.Ore));
            Assert.Equal("12K", Format.PerSecondNumber(12_000 * Units.Ore, Res.Ore));
            Assert.Equal("0", Format.PerSecondNumber(0, Res.Alloy));
        }

        [Fact]
        public void StockIsWholeBelowAThousandAndShortenedFromAThousand()
        {
            // Whole units, rounded down, below 1000: no tenths on a stock.
            Assert.Equal("79", Format.Stock(79_400, Res.Ore));
            Assert.Equal("600", Format.Stock(600 * Units.Ore, Res.Ore));
            Assert.Equal("0", Format.Stock(500_000, Res.Alloy));   // half an alloy
            Assert.Equal("999", Format.Stock(999_999, Res.Ore));
            Assert.Equal("600", Format.Stock(600 * Units.Alloy, Res.Alloy));
            // K/M/B/T at and above 1000, at most three digits before the suffix.
            Assert.Equal("1K", Format.Stock(1000 * Units.Ore, Res.Ore));
            Assert.Equal("1.5K", Format.Stock(1_500_400, Res.Ore));
            Assert.Equal("9.9K", Format.Stock(9_999 * Units.Ore, Res.Ore));
            Assert.Equal("12.5K", Format.Stock(12_500 * Units.Ore, Res.Ore));
            Assert.Equal("150K", Format.Stock(150_000 * Units.Alloy, Res.Alloy));
            Assert.Equal("3.2M", Format.Stock(3_200_000 * Units.Credits, Res.Credits));
            Assert.Equal("1.5B", Format.Stock(1_500_000_000L * Units.Ore, Res.Ore));
            Assert.Equal("7T", Format.Stock(7_000_000_000_000L * Units.Ore, Res.Ore));
            // Zero and negative amounts.
            Assert.Equal("0", Format.Stock(0, Res.Ore));
            Assert.Equal("-5", Format.Stock(-5_500, Res.Ore));
            Assert.Equal("-1.5K", Format.Stock(-1_500 * Units.Ore, Res.Ore));
        }

        [Fact]
        public void CompactAndAmountAreUnchanged()
        {
            // Plain numbers up to 9999 (the price chips and the pops read them this way).
            Assert.Equal("1500", Format.Compact(1500, 1));
            Assert.Equal("9999", Format.Compact(9999, 1));
            Assert.Equal("12.5K", Format.Compact(12_500, 1));
            Assert.Equal("79.4", Format.Amount(79_400, Res.Ore));
            Assert.Equal("1500", Format.Amount(1500 * Units.Ore, Res.Ore));
            Assert.Equal("-3.2M", Format.Compact(-3_200_000, 1));
        }

        [Fact]
        public void PerSecondAndStockAreCultureInvariant()
        {
            var saved = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                Assert.Equal("1.5/s", Format.PerSecond(1500, Res.Ore));
                Assert.Equal("1.5K", Format.Stock(1_500_400, Res.Ore));
                Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");
                Assert.Equal("79", Format.Stock(79_400, Res.Ore));
            }
            finally { Thread.CurrentThread.CurrentCulture = saved; }
        }
    }
}
