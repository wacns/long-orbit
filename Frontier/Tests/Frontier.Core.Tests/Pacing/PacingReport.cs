using System;
using System.Diagnostics;
using System.IO;
using Xunit;
using Xunit.Abstractions;

namespace Frontier.Core.Tests.Pacing
{
    /// <summary>
    /// Writes the full pacing report (several seeds, both player profiles, 30 days) used for
    /// docs/BALANCE.md. Off by default because it takes a while; run it with
    /// FRONTIER_PACING_REPORT set to a file path:
    ///   $env:FRONTIER_PACING_REPORT = "pacing.txt"; dotnet test --filter PacingReport
    /// </summary>
    public class PacingReport
    {
        private readonly ITestOutputHelper _out;

        public PacingReport(ITestOutputHelper output) { _out = output; }

        [Fact]
        public void WriteFullReport()
        {
            string path = Environment.GetEnvironmentVariable("FRONTIER_PACING_REPORT");
            if (string.IsNullOrEmpty(path)) return;
            int days = 30;
            string d = Environment.GetEnvironmentVariable("FRONTIER_PACING_DAYS");
            if (!string.IsNullOrEmpty(d)) days = int.Parse(d);
            using (var w = new StreamWriter(path))
            {
                foreach (var profile in new[] { PlayerProfile.Engaged, PlayerProfile.Casual, PlayerProfile.Daily })
                    foreach (long seed in new long[] { 2026, 7, 12345, 99, 31337 })
                    {
                        var sw = Stopwatch.StartNew();
                        bool detail = seed == 2026 || seed == 7 && profile == PlayerProfile.Engaged;
                        var r = PacingSim.Run(seed, days, profile, null, detail);
                        w.WriteLine(r.Describe(detail));
                        w.WriteLine("(" + sw.ElapsedMilliseconds + " ms)");
                        w.WriteLine();
                        w.Flush();
                    }
            }
        }
    }
}
