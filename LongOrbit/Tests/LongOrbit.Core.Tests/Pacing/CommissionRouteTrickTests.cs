using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests.Pacing
{
    /// <summary>
    /// The commission board's rate floor against the route trick (review of v0.31.0, the blocker):
    /// clearing routes is free and instant, so a player could clear them for one claim and put them
    /// back in the same second. With the floor a share of the last rate used, the Alloy target fell
    /// 25% at every Alloy claim down to the table (770K to 33,669 in five days) and the commission
    /// share reached 811 permille of production. The floor is now a share of the highest rate
    /// measured, so the trick buys one floor step at most, and the reward measured with the routes off
    /// falls with it. PacingSim's engaged player (seed 2026) to day 10, then five days of hourly
    /// visits claiming every ready commission and buying nothing.
    /// </summary>
    public class CommissionRouteTrickTests
    {
        private sealed class Outcome
        {
            public int Claims;
            public long Commission, Produced;
            public long FirstAlloyTarget = -1, LowestAlloyTarget = long.MaxValue;
            public long Permille { get { return Produced > 0 ? Commission * 1000 / Produced : 0; } }
        }

        /// <summary>trick 0: honest; 1: alloy routes to the station off around each Alloy claim; 2: every route to the station off around every claim.</summary>
        private static Outcome Play(Game start, int trick)
        {
            var g = Game.FromState(start.Config, JsonSerializer.Deserialize<GameState>(V029.Dump(start.State), V029.Json));
            var o = new Outcome();
            long t0 = g.State.LastSettledMs, income0 = g.State.Stats.CreditsIncome;
            for (int h = 1; h <= 5 * 24; h++)
            {
                long now = t0 + h * 3600_000L;
                g.Settle(now, true);
                while (g.CommissionsReady() > 0)
                {
                    bool alloy = g.CurrentContract().TextKey == "commission.alloy";
                    var saved = new List<Route>();
                    if (trick == 2 || (trick == 1 && alloy))
                        foreach (var r in g.State.Routes.ToArray())
                            if (r.ToLoc == 0 && (trick == 2 || r.Resource == Res.Alloy))
                            {
                                saved.Add(new Route { ShipId = r.ShipId, FromLoc = r.FromLoc, ToLoc = r.ToLoc, Resource = r.Resource });
                                Assert.Equal(Err.Ok, g.ClearRoute(r.ShipId, now));
                            }
                    long before = g.State.Credits;
                    Assert.Equal(Err.Ok, g.ClaimContract(now));
                    o.Commission += g.State.Credits - before;
                    o.Claims++;
                    foreach (var r in saved) Assert.Equal(Err.Ok, g.AssignRoute(r.ShipId, r.FromLoc, r.ToLoc, r.Resource, now));
                    foreach (var t in g.State.CommissionBoard)
                        if ((t.Index - g.Config.Contracts.Count) % 4 == 0)
                        {
                            if (o.FirstAlloyTarget < 0) o.FirstAlloyTarget = t.Target;
                            o.LowestAlloyTarget = Math.Min(o.LowestAlloyTarget, t.Target);
                        }
                }
            }
            o.Produced = g.State.Stats.CreditsIncome - income0;
            return o;
        }

        [Fact]
        public void ClearingRoutesAroundClaimsStaysInsideTheCommissionBudget()
        {
            var start = PacingSim.Run(2026, 10, PlayerProfile.Engaged).Game;
            var honest = Play(start, 0);
            Assert.True(honest.Claims > 20 && honest.Permille <= MultiplierBudget.CommissionMonthMaxPermille, "honest: " + honest.Claims + " claims, " + honest.Permille + " permille");
            foreach (int trick in new[] { 1, 2 })
            {
                var o = Play(start, trick);
                Assert.True(o.Produced == honest.Produced, "the trick changes no production (" + o.Produced + " against " + honest.Produced + ")");
                Assert.True(o.Permille <= MultiplierBudget.CommissionMonthMaxPermille,
                    "trick " + trick + ": " + o.Claims + " claims, commission share " + o.Permille + " permille (honest " + honest.Permille + ")");
                Assert.True(o.Permille <= honest.Permille, "trick " + trick + " pays more than honest play: " + o.Permille + " against " + honest.Permille + " permille");
                // One floor step at most: 75% of the honest target, made a nice number (rounded up).
                Assert.True(o.LowestAlloyTarget * 1000 >= honest.FirstAlloyTarget * 750L * 99 / 100,
                    "trick " + trick + ": the Alloy target fell to " + o.LowestAlloyTarget + " from " + honest.FirstAlloyTarget);
            }
        }
    }
}
