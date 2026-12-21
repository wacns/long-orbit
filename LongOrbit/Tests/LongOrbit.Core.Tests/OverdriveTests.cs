using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>Helpers shared by the v0.30.0 tests (OverdriveTests, TransientTests), built on V029.</summary>
    internal static class V030
    {
        public const long T0 = V029.T0;
        public const long Minute = 60_000, Hour = 3600_000;

        public static string Dump(GameState s) { return V029.Dump(s); }

        /// <summary>
        /// The default rules with both verbs switched on. v0.30.0 shipped them off and every v0.30.0 test
        /// played the verbs through this; since v0.30.1 it is the default rules (GameConfig.CreateDefault).
        /// </summary>
        public static GameConfig Config()
        {
            var c = GameConfig.CreateDefault();
            c.OverdriveEnabled = true;
            c.TransientsEnabled = true;
            return c;
        }

        public static Game Clone(Game g) { return V029.Clone(g); }

        /// <summary>
        /// A game with Overdrive unlocked and one hauler: the rocky home world surveyed, a colony made
        /// by hand with a level 5 Generator (a breakpoint: Overdrive unlocks on load), a level 3
        /// Extractor and a Gas Harvester (so sales come from a route and from gas), the starting hauler
        /// on an ore route to the station, 10,000 credits, settled 5 s.
        /// </summary>
        public static Game Boostable(out long now, out Colony colony, long seed = 12345, GameConfig config = null)
        {
            var g = Game.NewGame(config ?? Config(), seed, T0);
            int rocky = V029.BodyOfType(g, BodyType.Rocky);
            now = V029.Survey(g, rocky, T0);
            var c = new Colony { Id = g.State.NextId++, BodyId = rocky };
            c.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 5 });
            c.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 3 });
            c.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Harvester, Level = 1 });
            g.State.Colonies.Add(c);
            g.State.Credits = 10_000L * Units.Credits;
            g = Game.FromState(g.Config, g.State);
            colony = g.FindColony(c.Id);
            Assert.Equal(Err.Ok, g.AssignRoute(V029.Hauler(g).Id, colony.Id, 0, Res.Ore, now));
            now += 5_000;
            g.Settle(now, true);
            return g;
        }

        /// <summary>As Boostable, then a second hauler bought at <paramref name="now"/>: Transients unlock on that tick.</summary>
        public static Game Catchable(out long now, out Colony colony, long seed = 12345, GameConfig config = null)
        {
            var g = Boostable(out now, out colony, seed, config);
            g.State.Credits += 100_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.BuyHauler(now));
            return g;
        }

        /// <summary>Settles to the moment slot <paramref name="slot"/> appears and returns it.</summary>
        public static long ToSlot(Game g, long slot)
        {
            long at = g.TransientAppearMs(slot);
            g.Settle(at, true);
            return at;
        }

        /// <summary>Catches what is live at <paramref name="now"/>, lets the hauler dock and returns the one report.</summary>
        public static CatchReport CatchAndDock(Game g, ref long now)
        {
            Assert.Equal(Err.Ok, g.CatchTransient(now));
            now = g.State.Catch.ReturnMs;
            g.Settle(now, true);
            var reports = g.TakeCatchReports();
            Assert.Single(reports);
            return reports[0];
        }

        /// <summary>Settles to the next slot that appears, catches it and lets the hauler dock.</summary>
        public static CatchReport CatchNext(Game g, ref long now)
        {
            var next = g.NextTransient();
            Assert.True(next.Live);
            now = ToSlot(g, next.Slot);
            Assert.Equal(next.Slot, g.CurrentTransient().Slot);
            return CatchAndDock(g, ref now);
        }

        /// <summary>The first slot from <paramref name="from"/> whose kind (by the current counters) is <paramref name="kind"/>, and of this tier if above 0.</summary>
        public static long FindSlot(Game g, long from, TransientKind kind, int tier = 0)
        {
            for (long k = from; k < from + 10_000; k++)
                if (g.TransientKindOf(k) == kind && (tier == 0 || g.TransientTierOf(k) == tier)) return k;
            throw new InvalidOperationException("no slot of kind " + kind);
        }

        /// <summary>
        /// Settles a copy once and another copy (loaded from JSON, so also a mid-load) in random
        /// pieces of 1 to <paramref name="maxPieceMs"/> ms, and asserts the same state, the same number
        /// of report lines (and kinds) and the same catch reports.
        /// </summary>
        public static Game AssertSplitInvariant(Game g, long end, int rngSeed, long maxPieceMs = 40_000)
        {
            g.TakeCatchReports();
            var whole = Clone(g);
            var pieces = Clone(g);
            Assert.Equal(Dump(whole.State), Dump(pieces.State));
            var report = whole.Settle(end, false);
            Assert.Equal(report.Completed.Count, report.CompletedKinds.Count);
            var wholeCatches = whole.TakeCatchReports();
            var rng = new Rng((ulong)rngSeed);
            long t = pieces.State.LastSettledMs;
            int lines = 0, kinds = 0;
            var pieceCatches = new List<CatchReport>();
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, (int)maxPieceMs));
                var r = pieces.Settle(t, false);
                lines += r.Completed.Count;
                kinds += r.CompletedKinds.Count;
                pieceCatches.AddRange(pieces.TakeCatchReports());
            }
            Assert.Equal(Dump(whole.State), Dump(pieces.State));
            Assert.Equal(report.Completed.Count, lines);
            Assert.Equal(lines, kinds);
            Assert.Equal(wholeCatches.Count, pieceCatches.Count);
            for (int i = 0; i < wholeCatches.Count; i++)
            {
                Assert.Equal(wholeCatches[i].AtMs, pieceCatches[i].AtMs);
                Assert.Equal(wholeCatches[i].Credits, pieceCatches[i].Credits);
                Assert.Equal(wholeCatches[i].Line, pieceCatches[i].Line);
            }
            return whole;
        }
    }

    /// <summary>
    /// Overdrive and the Trade Window (v0.30.0, Game.Verbs.cs): the gauge charges over productive
    /// ticks with a route home from the first breakpoint on, firing multiplies every sale for exactly
    /// the burn, burns stack up to three, the Trade Window multiplies with it, and nothing of it
    /// depends on how a settlement is split. Rewards and measurements stay at the base economy.
    /// </summary>
    public class OverdriveTests
    {
        private const long T0 = V030.T0, Minute = V030.Minute, Hour = V030.Hour;

        // ------------------------------------------------------------------ the interface

        /// <summary>The v0.30.0 interface the client parts build against, every member with its exact types.</summary>
        [Fact]
        public void TheV030InterfaceKeepsItsSignatures()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 1, T0);
            Func<int> charges = g.OverdriveCharges;
            Func<bool> full = g.OverdriveFull;
            Func<int> notches = g.OverdriveNotchesFilled;
            Func<long> toNext = g.OverdriveSecondsToNextCharge;
            Func<int> burn = g.OverdriveBurnSeconds;
            Func<int, int> canFire = g.OverdriveCanFire;
            Func<int> boost = g.SaleBoostPermille;
            Func<long, int, Err> fire = g.FireOverdrive;
            int perCharge = g.OverdriveChargePerCharge;
            bool unlocked = g.OverdriveUnlocked, active = g.OverdriveActive, window = g.TradeWindowActive;
            long ends = g.OverdriveEndsMs + g.TradeWindowEndsMs;
            Assert.Equal(600, perCharge);
            Assert.False(unlocked || active || window);
            Assert.Equal(0, ends);
            Assert.Equal(1000, boost());
            Assert.Equal(30, burn());

            Func<int> stay = g.TransientStaySeconds;
            Func<long, long> appear = g.TransientAppearMs, leave = g.TransientLeaveMs;
            Func<long, TransientKind> kindOf = g.TransientKindOf;
            Func<long, int> tierOf = g.TransientTierOf;
            Func<TransientInfo> current = g.CurrentTransient, next = g.NextTransient;
            Func<bool> cacheCatch = g.CacheCatchAvailable;
            Func<TransientKind, int> odds = g.TransientOddsPermille;
            Func<int, int> tierOdds = g.TransientTierOddsPermille;
            Func<long, Err> catchIt = g.CatchTransient, open = g.OpenDriftCaches;
            Func<CatchReward> previewCaches = g.PreviewCaches;
            Func<List<CatchReport>> take = g.TakeCatchReports;
            CatchReward max;
            CatchReward min = g.PreviewRange(TransientKind.IceComet, 0, false, out max);
            Assert.Equal(0x54524E53, Game.TransientStream);
            Assert.False(g.TransientsUnlocked || g.CatchInFlight || g.HasCatchReports);
            Assert.Equal(0, g.CatchesToGolden + g.DriftCacheCount);
            Assert.Equal(0, min.Credits + max.Credits);
            Assert.Equal(20, stay());
            Assert.Equal(420, odds(TransientKind.IceComet));
            Assert.Equal(0, odds(TransientKind.GoldenDerelict));
            Assert.Equal(50, tierOdds(3));
            Func<long, Game, long> boosted = IncomeView.Boosted;
            Func<string, long, string> plural = Strings.Plural;
            Assert.Equal("a_one", plural("a", 1));
            Assert.Equal("a", plural("a", 2));
            Assert.Equal(22, (int)MilestoneKind.TransientsCaught);
            Assert.Equal(10, EconomyPlan.VStatCreditsBoost);
            Assert.Equal(11, EconomyPlan.VColonyBase);
            Assert.Equal(16, g.Config.RulesVersion);
            Assert.Equal(3, SaveMigration.CurrentVersion);
            Assert.Null(g.Config.ValidateVerbs());
            var report = new SettleReport();
            report.Add("x", CompletionKind.Station);
            Assert.Equal(CompletionKind.Station, report.KindAt(0));
            Assert.Equal(CompletionKind.Other, report.KindAt(1));
            Assert.NotNull(charges); Assert.NotNull(full); Assert.NotNull(notches); Assert.NotNull(toNext); Assert.NotNull(canFire);
            Assert.NotNull(fire); Assert.NotNull(appear); Assert.NotNull(leave); Assert.NotNull(kindOf); Assert.NotNull(tierOf);
            Assert.NotNull(current); Assert.NotNull(next); Assert.NotNull(cacheCatch); Assert.NotNull(catchIt); Assert.NotNull(open);
            Assert.NotNull(previewCaches); Assert.NotNull(take); Assert.NotNull(boosted);
        }

        /// <summary>
        /// v0.30.1 switches both verbs on (docs/BALANCE.md): a new game with the default rules unlocks
        /// Overdrive at its first breakpoint and Transients at its second hauler. v0.30.0 shipped them off.
        /// </summary>
        [Fact]
        public void TheVerbsShipSwitchedOn()
        {
            var c = GameConfig.CreateDefault();
            Assert.True(c.OverdriveEnabled);
            Assert.True(c.TransientsEnabled);
            Assert.Null(c.ValidateVerbs());
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony, 12345, c);
            g.Settle(now + V030.Hour, true);
            Assert.True(g.CountHaulers() >= 2);
            Assert.True(g.OverdriveUnlocked && g.TransientsUnlocked);
            // Switched off, the same game never unlocks them, whatever it reaches (the v0.29 rules).
            var off = GameConfig.CreateDefault();
            off.OverdriveEnabled = false;
            off.TransientsEnabled = false;
            var h = V030.Catchable(out now, out colony, 12345, off);
            h.Settle(now + V030.Hour, true);
            Assert.False(h.OverdriveUnlocked || h.TransientsUnlocked);
            Assert.Equal(1000, h.SaleBoostPermille());
        }

        /// <summary>
        /// Switching the verbs on for a game already running (the scripted checks do it on the live
        /// game's config): both unlock at the next settlement if earned, and play on from there.
        /// </summary>
        [Fact]
        public void SwitchingTheVerbsOnUnlocksThemAtTheNextSettlement()
        {
            var off = GameConfig.CreateDefault();
            off.OverdriveEnabled = false;
            off.TransientsEnabled = false;
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony, 12345, off);
            Assert.False(g.OverdriveUnlocked || g.TransientsUnlocked);
            g.Config.OverdriveEnabled = true;
            g.Config.TransientsEnabled = true;
            now += 1000;
            g.Settle(now, true);
            Assert.True(g.OverdriveUnlocked);
            Assert.True(g.TransientsUnlocked);
            // Unlocked on the settlement's first tick (half charged), then one productive tick charged.
            Assert.Equal(now - 1000, g.State.OverdriveFromMs);
            Assert.Equal(now - 1000, g.State.TransientsFromMs);
            Assert.Equal(301, g.State.OverdriveCharge);
            Assert.Equal(8, g.CatchesToGolden);
            V030.CatchNext(g, ref now);
            Assert.Equal(1, g.State.Stats.TransientsCaught);
        }

        /// <summary>
        /// A v0.30.0 save (the verbs off, rules version 15, save version 3) loads in v0.30.1 with no
        /// migration: the save version is the same, the rules version moves on, and the verbs unlock on
        /// load from what the game already reached. Played away for an hour, it banks
        /// what it missed as Drift Caches, and settling that hour once or in pieces gives the same state.
        /// </summary>
        [Fact]
        public void AV030SaveWithTheVerbsOffGetsThemOnLoad()
        {
            var old = GameConfig.CreateDefault();
            old.OverdriveEnabled = false;
            old.TransientsEnabled = false;
            old.RulesVersion = 15;
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony, 12345, old);
            now += V030.Hour;
            g.Settle(now, true);
            Assert.Equal(15, g.State.RulesVersion);
            Assert.Equal(3, g.State.SaveVersion);
            Assert.Equal(0, g.State.OverdriveFromMs);
            Assert.Equal(0, g.State.TransientsFromMs);
            string saved = V030.Dump(g.State);

            Func<Game> load = () => Game.FromState(GameConfig.CreateDefault(), System.Text.Json.JsonSerializer.Deserialize<GameState>(saved, V029.Json));
            var once = load();
            Assert.Equal(16, once.State.RulesVersion);
            Assert.Equal(SaveMigration.CurrentVersion, once.State.SaveVersion);
            // Unlocked on load, anchored at the save's last settlement (LoadVerbs): the schedule is a
            // pure function of the seed and that moment, so nothing new needs saving.
            Assert.True(once.OverdriveUnlocked && once.TransientsUnlocked);
            Assert.Equal(now, once.State.OverdriveFromMs);
            Assert.Equal(now, once.State.TransientsFromMs);
            long back = now + V030.Hour;
            once.Settle(back, true);
            Assert.True(once.DriftCacheCount > 0);

            var pieces = load();
            for (long t = now + 7_000; t < back; t += 7 * V030.Minute + 13_000) pieces.Settle(t, true);
            pieces.Settle(back, true);
            Assert.Equal(V030.Dump(once.State), V030.Dump(pieces.State));
        }

        /// <summary>The config checks of design 2.1 hold for the defaults and catch each broken number.</summary>
        [Fact]
        public void TheVerbNumbersAreValid()
        {
            Assert.Null(GameConfig.CreateDefault().ValidateVerbs());
            var bad = new List<Action<GameConfig>>
            {
                c => c.TransientTablePermille = new[] { 420, 250, 200, 131 },
                c => c.TransientTablePermille = new[] { 500, 500, 0 },
                c => c.TransientTierPermille = new[] { 700, 250, 49 },
                c => c.TransientTierMultiplier = new[] { 1, 3 },
                c => c.TradeWindowTierSeconds = new[] { 60, 120, 400 },
                c => c.TransientJitterSeconds = 215,
                c => c.OverdriveSalePermille = 4500,
                c => c.TradeWindowSalePermille = 1500,
                c => c.GoldenFirstCatch = 1,
            };
            foreach (var change in bad)
            {
                var c = GameConfig.CreateDefault();
                change(c);
                Assert.NotNull(c.ValidateVerbs());
            }
        }

        // ------------------------------------------------------------------ 1-10 (design 5.1)

        [Fact]
        public void LockedUntilTheFirstBreakpoint()
        {
            var fresh = Game.NewGame(V030.Config(), 12345, T0);
            Assert.False(fresh.OverdriveUnlocked);
            Assert.Equal(Err.NotAllowed, fresh.FireOverdrive(T0));
            Assert.Equal(0, fresh.OverdriveCharges() + fresh.OverdriveNotchesFilled() + fresh.OverdriveCanFire(3));
            Assert.Equal(0, fresh.OverdriveSecondsToNextCharge());

            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(V030.Config(), out now, out colony, out extractorEnd);
            g.State.Credits += 20_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 4, now));   // to Twin Drills at level 5
            var whole = V030.Clone(g);
            long t = now;
            while (g.FindFacility(colony, 1).Level < 5)
            {
                Assert.False(g.OverdriveUnlocked);
                Assert.Equal(0, g.State.OverdriveCharge);
                t += 1000;
                g.Settle(t, true);
                Assert.True(t < now + 2 * Hour);
            }
            // Unlocked on the tick the level finished, half charged (6 of 12 notches).
            Assert.True(g.OverdriveUnlocked);
            Assert.Equal(t, g.State.OverdriveFromMs);
            Assert.Equal(300, g.State.OverdriveCharge);
            Assert.Equal(6, g.OverdriveNotchesFilled());
            Assert.Equal(0, g.OverdriveCharges());
            Assert.Equal(Err.NothingToDo, g.FireOverdrive(t));
            // One settlement over the same time unlocks on the same tick.
            whole.Settle(t, true);
            Assert.Equal(V030.Dump(g.State), V030.Dump(whole.State));

            // A hauler breakpoint (level 4) unlocks it too, on the command's tick.
            var h = V029.ToPowerUp(V030.Config(), out now, out colony, out extractorEnd);
            h.State.Credits += 50_000L * Units.Credits;
            h.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.False(h.OverdriveUnlocked);
            Assert.Equal(Err.Ok, h.UpgradeHaulerLevels(V029.Hauler(h).Id, 3, now));
            Assert.Equal(4, V029.Hauler(h).Level);
            Assert.True(h.OverdriveUnlocked);
            Assert.Equal(h.State.LastSettledMs, h.State.OverdriveFromMs);

            // A config without breakpoints never unlocks it.
            var off = V030.Config();
            off.FacilityBreakpoints = new int[0];
            off.HaulerBreakpoints = new int[0];
            var o = V030.Boostable(out now, out colony, 12345, off);
            Assert.False(o.OverdriveUnlocked);
        }

        [Fact]
        public void ChargesOnlyOverProductiveTicksWithAStationRoute()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            Assert.True(g.OverdriveUnlocked);
            int hauler = V029.Hauler(g).Id;
            long c0 = g.State.OverdriveCharge;

            // No route home: nothing charges.
            Assert.Equal(Err.Ok, g.ClearRoute(hauler, now));
            now += 100_000; g.Settle(now, true);
            Assert.Equal(c0, g.State.OverdriveCharge);

            // With a route home: one per productive tick.
            Assert.Equal(Err.Ok, g.AssignRoute(hauler, colony.Id, 0, Res.Ore, now));
            now += 100_000; g.Settle(now, true);
            Assert.Equal(c0 + 100, g.State.OverdriveCharge);

            // Away past the accrual budget: the charge stops when the budget does.
            g.State.AccrualBudgetTicks = 40;
            now += 200_000;
            var report = g.Settle(now, false);
            Assert.Equal(160, report.IdleTicks);
            Assert.Equal(c0 + 140, g.State.OverdriveCharge);

            // The read-outs.
            g.State.OverdriveCharge = 349;
            Assert.Equal(0, g.OverdriveCharges());
            Assert.Equal(6, g.OverdriveNotchesFilled());
            Assert.Equal(251, g.OverdriveSecondsToNextCharge());
            Assert.False(g.OverdriveFull());
            g.State.OverdriveCharge = 650;
            Assert.Equal(1, g.OverdriveCharges());
            Assert.Equal(12, g.OverdriveNotchesFilled());
            Assert.Equal(550, g.OverdriveSecondsToNextCharge());

            // Never above three charges (back in the app: the budget refills).
            g.Settle(now, true);
            now += 2 * Hour; g.Settle(now, true);
            Assert.Equal(1800, g.State.OverdriveCharge);
            Assert.True(g.OverdriveFull());
            Assert.Equal(3, g.OverdriveCharges());
            Assert.Equal(12, g.OverdriveNotchesFilled());
            Assert.Equal(0, g.OverdriveSecondsToNextCharge());
            Assert.Equal(3, g.OverdriveCanFire(5));
        }

        [Fact]
        public void FireMultipliesEverySaleByFiveForExactlyThirtyTicks()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            g.State.OverdriveCharge = 600;
            var control = V030.Clone(g);
            long t = g.State.LastSettledMs;
            long income0 = g.State.Stats.CreditsIncome, control0 = control.State.Stats.CreditsIncome;

            Assert.Equal(Err.Ok, g.FireOverdrive(t));
            Assert.True(g.OverdriveActive);
            Assert.Equal(t + 30_000, g.OverdriveEndsMs);
            Assert.Equal(5000, g.SaleBoostPermille());
            Assert.Equal(1, g.State.Stats.OverdrivesFired);
            Assert.Equal(0, g.State.OverdriveCharge);
            var rp = g.Plan.FindRouteByShip(V029.Hauler(g).Id);
            Assert.True(rp.BasePrice > 0);
            Assert.Equal(5 * rp.BasePrice, rp.Price);
            Assert.Equal(g.MarketPrice(Res.Ore), rp.BasePrice);   // the market price itself is not boosted
            var cp = g.Plan.FindColony(colony.Id);
            Assert.True(cp.HarvestBase > 0);
            Assert.Equal(5 * cp.HarvestBase, cp.HarvestRate);

            g.Settle(t + 29_000, true);
            Assert.Equal(5000, g.SaleBoostPermille());
            g.Settle(t + 30_000, true);
            Assert.Equal(1000, g.SaleBoostPermille());
            Assert.False(g.OverdriveActive);
            Assert.Equal(0, g.OverdriveEndsMs);
            rp = g.Plan.FindRouteByShip(V029.Hauler(g).Id);
            Assert.Equal(rp.BasePrice, rp.Price);
            Assert.Equal(g.Plan.FindColony(colony.Id).HarvestBase, g.Plan.FindColony(colony.Id).HarvestRate);

            control.Settle(t + 30_000, true);
            long boosted = g.State.Stats.CreditsIncome - income0, plain = control.State.Stats.CreditsIncome - control0;
            Assert.True(plain > 0);
            Assert.Equal(5 * plain, boosted);
            Assert.Equal(boosted / 5 * 4, g.State.Stats.CreditsBoostExtra);
            Assert.Equal(0, control.State.Stats.CreditsBoostExtra);

            // The economy step with a boosted plan matches the tick-by-tick reference, boost slot included.
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(t + 30_000));
            var v = new long[g.Plan.VectorSize];
            var w = new long[g.Plan.VectorSize];
            v[EconomyPlan.VStationOre] = w[EconomyPlan.VStationOre] = 5 * Units.Ore;
            v[EconomyPlan.VCredits] = w[EconomyPlan.VCredits] = 10_000L * Units.Credits;   // above the relief floor
            foreach (var c in g.Plan.Colonies) { v[c.OreIdx] = w[c.OreIdx] = 20 * Units.Ore; }
            Economy.Simulate(v, g.Plan, 25);
            Economy.SimulateReference(w, g.Plan, 25);
            Assert.Equal(w, v);
            Assert.True(v[EconomyPlan.VStatCreditsBoost] > 0);
            Assert.Equal(v[EconomyPlan.VStatCreditsIncome] / 5 * 4, v[EconomyPlan.VStatCreditsBoost]);
        }

        [Fact]
        public void FiringWhileRunningExtendsUpToNinetySeconds()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            long t = g.State.LastSettledMs;
            g.State.OverdriveCharge = 599;
            Assert.Equal(0, g.OverdriveCanFire(1));
            Assert.Equal(Err.NothingToDo, g.FireOverdrive(t));
            Assert.False(g.OverdriveActive);

            g.State.OverdriveCharge = 1800;
            var start = V030.Clone(g);
            Assert.Equal(Err.NothingToDo, g.FireOverdrive(t, 0));
            Assert.Equal(Err.Ok, g.FireOverdrive(t));
            Assert.Equal(t + 30_000, g.OverdriveEndsMs);
            Assert.Equal(2, g.OverdriveCharges());
            Assert.Equal(Err.Ok, g.FireOverdrive(t + 10_000));
            Assert.Equal(t + 60_000, g.OverdriveEndsMs);
            Assert.Equal(Err.Ok, g.FireOverdrive(t + 20_000));
            Assert.Equal(t + 90_000, g.OverdriveEndsMs);
            Assert.Equal(0, g.OverdriveCharges());
            Assert.Equal(3, g.State.Stats.OverdrivesFired);

            // One more charge: the burn already holds the most it can (90 s), so the fire is refused and changes nothing.
            g.State.OverdriveCharge += 600;
            Assert.Equal(1, g.OverdriveCharges());
            Assert.Equal(0, g.OverdriveCanFire(1));
            string before = V030.Dump(g.State);
            Assert.Equal(Err.Busy, g.FireOverdrive(t + 20_000));
            Assert.Equal(before, V030.Dump(g.State));
            // Once 30 s have burned there is room again: 40 s left of the 90.
            Assert.Equal(Err.Ok, g.FireOverdrive(t + 50_000));
            Assert.Equal(t + 120_000, g.OverdriveEndsMs);

            // Three banked charges spent at once: one burn of 90 s.
            Assert.Equal(3, start.OverdriveCanFire(3));
            Assert.Equal(3, start.OverdriveCanFire(9));
            Assert.Equal(Err.Ok, start.FireOverdrive(t, 3));
            Assert.Equal(t + 90_000, start.OverdriveEndsMs);
            Assert.Equal(0, start.State.OverdriveCharge);
            Assert.Equal(3, start.State.Stats.OverdrivesFired);
            Assert.Equal(5000, start.SaleBoostPermille());

            // The stacked burn settles the same in one piece or many, and ends on its tick.
            var after = V030.AssertSplitInvariant(start, t + 4 * Minute, 30, 7_000);
            Assert.False(after.OverdriveActive);
        }

        [Fact]
        public void TradeWindowStacksToTenAndCapsAt360Seconds()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.CatchNext(g, ref now);   // the tutorial comet
            long k = V030.FindSlot(g, g.NextTransient().Slot, TransientKind.TradeConvoy, 3);
            now = V030.ToSlot(g, k);
            var report = V030.CatchAndDock(g, ref now);
            Assert.Equal(TransientKind.TradeConvoy, report.Kind);
            Assert.Equal(240, report.TradeSeconds);
            Assert.Equal(now, report.AtMs);
            Assert.True(g.TradeWindowActive);
            Assert.Equal(now + 240_000, g.TradeWindowEndsMs);
            Assert.Equal(2000, g.SaleBoostPermille());
            var rp = g.Plan.FindRouteByShip(V029.Hauler(g).Id);
            Assert.Equal(2 * rp.BasePrice, rp.Price);
            Assert.Equal(Strings.F("job.catch.3", 2, Format.Duration(240_000)), report.Line);

            // Overdrive inside the window: x10.
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            Assert.Equal(10_000, g.SaleBoostPermille());
            rp = g.Plan.FindRouteByShip(V029.Hauler(g).Id);
            Assert.Equal(10 * rp.BasePrice, rp.Price);

            // Three convoy caches of 72 s each on top of 240 s left: capped at 360 s from now.
            g.State.DriftCaches.Clear();
            for (int i = 0; i < 3; i++) g.State.DriftCaches.Add(new DriftCacheState { Slot = 1000 + i, Kind = TransientKind.TradeConvoy, Tier = 3 });
            Assert.Equal(216, g.PreviewCaches().TradeSeconds);
            Assert.Equal(Err.Ok, g.OpenDriftCaches(now));
            Assert.Equal(now + 360_000, g.TradeWindowEndsMs);
            Assert.Equal(3, g.State.Stats.DriftCachesOpened);

            // Overdrive ends first (x2 again), then the window (x1).
            g.Settle(now + 30_000, true);
            Assert.Equal(2000, g.SaleBoostPermille());
            g.Settle(now + 359_000, true);
            Assert.True(g.TradeWindowActive);
            g.Settle(now + 360_000, true);
            Assert.False(g.TradeWindowActive);
            Assert.Equal(1000, g.SaleBoostPermille());
        }

        /// <summary>The first retune lever (design 5.2), kept as a switch: the two boosts add (x6) instead of multiplying (x10).</summary>
        [Fact]
        public void TheAdditiveStackIsASwitch()
        {
            var c = V030.Config();
            c.TradeWindowStacksAdditive = true;
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony, 12345, c);
            g.State.TradeEndMs = now + 60_000;
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            Assert.Equal(6000, g.SaleBoostPermille());
            var rp = g.Plan.FindRouteByShip(V029.Hauler(g).Id);
            Assert.Equal(6 * rp.BasePrice, rp.Price);
            g.Settle(now + 30_000, true);
            Assert.Equal(2000, g.SaleBoostPermille());
        }

        [Fact]
        public void SettlingOnceOrInPiecesGivesTheSameVerbs()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.CatchNext(g, ref now);
            long k = V030.FindSlot(g, g.NextTransient().Slot, TransientKind.TradeConvoy);
            now = V030.ToSlot(g, k);
            Assert.Equal(Err.Ok, g.CatchTransient(now));   // in flight
            g.State.OverdriveCharge = 1800;
            Assert.Equal(Err.Ok, g.FireOverdrive(now, 2));   // mid-burn
            Assert.True(g.CatchInFlight && g.OverdriveActive);
            // Mid-flight and mid-burn, three hours with the window opening and caches banking on the way.
            var after = V030.AssertSplitInvariant(g, now + 3 * Hour, 6);
            Assert.True(after.DriftCacheCount > 0);
            Assert.True(after.State.Stats.ConvoysCaught == 1);

            // Mid-window: dock the convoy, then split again; and after opening the caches.
            g.Settle(g.State.Catch.ReturnMs, true);
            Assert.True(g.TradeWindowActive);
            V030.AssertSplitInvariant(g, g.State.LastSettledMs + 3 * Hour, 7);
            g.Settle(g.State.LastSettledMs + 2 * Hour, true);
            Assert.True(g.DriftCacheCount > 0);
            Assert.Equal(Err.Ok, g.OpenDriftCaches(g.State.LastSettledMs));
            V030.AssertSplitInvariant(g, g.State.LastSettledMs + 3 * Hour, 8);
        }

        [Fact]
        public void RewardsAndTheCurveIgnoreTheBoost()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            now += Minute; g.Settle(now, true);
            var control = V030.Clone(g);
            long sales = g.SalesPerTick();
            Assert.True(sales > 0);
            CatchReward maxBefore, maxDuring;
            var minBefore = g.PreviewRange(TransientKind.IceComet, 0, false, out maxBefore);
            var dataBefore = g.PreviewRange(TransientKind.PulsarEcho, 2, true, out maxDuring);

            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            var minDuring = g.PreviewRange(TransientKind.IceComet, 0, false, out maxDuring);
            Assert.Equal(minBefore.Credits, minDuring.Credits);
            Assert.Equal(maxBefore.Credits, maxDuring.Credits);
            Assert.True(maxBefore.Credits > minBefore.Credits);
            CatchReward ignored;
            Assert.Equal(dataBefore.Data, g.PreviewRange(TransientKind.PulsarEcho, 2, true, out ignored).Data);

            now += 10_000;
            g.Settle(now, true);
            control.Settle(now, true);
            Assert.True(g.OverdriveActive);
            Assert.Equal(control.SalesPerTick(), g.SalesPerTick());
            Assert.Equal(sales, g.SalesPerTick());

            // A weekly event that starts while a burn runs sets the same goals and rewards as without one.
            var a = V030.Clone(g);
            var b = V030.Clone(control);
            long week = WeeklyEvents.WeekStartMs(WeeklyEvents.WeekOf(now) + 1);
            a.Settle(week - 10_000, true);
            b.Settle(week - 10_000, true);
            a.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, a.FireOverdrive(week - 10_000));
            Assert.True(a.OverdriveEndsMs > week);
            a.Settle(week + 1000, true);
            b.Settle(week + 1000, true);
            var ea = a.CurrentEvent();
            var eb = b.CurrentEvent();
            Assert.NotNull(ea);
            Assert.Equal(WeeklyEvents.WeekOf(week) + 1, ea.WeekPlus1);
            Assert.Equal(eb.WeekPlus1, ea.WeekPlus1);
            Assert.Equal(new[] { eb.Goal1, eb.Goal2, eb.Goal3, eb.Credits1, eb.Credits2, eb.Credits3, eb.Alloy2, eb.Data3 },
                         new[] { ea.Goal1, ea.Goal2, ea.Goal3, ea.Credits1, ea.Credits2, ea.Credits3, ea.Alloy2, ea.Data3 });
        }

        [Fact]
        public void ConfigSwitchesLockEverything()
        {
            var off = GameConfig.CreateDefault();
            off.OverdriveEnabled = false;
            off.TransientsEnabled = false;
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony, 12345, off);
            long nowDefault; Colony c2;
            var d = V030.Catchable(out nowDefault, out c2);
            Assert.Equal(now, nowDefault);
            Assert.False(g.OverdriveUnlocked);
            Assert.False(g.TransientsUnlocked);
            Assert.Equal(Err.NotAllowed, g.FireOverdrive(now));
            Assert.Equal(Err.NotAllowed, g.CatchTransient(now));
            Assert.Equal(Err.NothingToDo, g.OpenDriftCaches(now));
            Assert.True(d.OverdriveUnlocked && d.TransientsUnlocked);

            for (int i = 1; i <= 36; i++)
            {
                g.Settle(now + i * 10 * Minute, i % 3 == 0);
                d.Settle(now + i * 10 * Minute, i % 3 == 0);
                Assert.False(g.OverdriveUnlocked || g.TransientsUnlocked);
                Assert.False(g.CurrentTransient().Live);
            }
            Assert.Equal(0, g.State.OverdriveCharge + g.DriftCacheCount + g.State.OverdriveFromMs + g.State.TransientsFromMs);
            Assert.Equal(3, d.DriftCacheCount);
            Assert.Equal(1800, d.State.OverdriveCharge);
            // The economy is the same: nothing was fired or caught in the default game either.
            var a = g.State; var b = d.State;
            Assert.Equal(b.Credits, a.Credits);
            Assert.Equal(b.ResearchData, a.ResearchData);
            Assert.Equal(b.Station.Ore, a.Station.Ore);
            Assert.Equal(b.Station.Alloy, a.Station.Alloy);
            Assert.Equal(b.Stats.CreditsIncome, a.Stats.CreditsIncome);
            Assert.Equal(b.Stats.CreditsRewarded, a.Stats.CreditsRewarded);
            Assert.Equal(b.Stats.OreDelivered, a.Stats.OreDelivered);
            Assert.Equal(0, a.Stats.CreditsBoostExtra);
            Assert.Equal(0, b.Stats.CreditsBoostExtra);
        }

        [Fact]
        public void NoStockpileDumpAtFive()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, false, now));
            now += 2 * Hour; g.Settle(now, true);
            long pile = g.State.Station.Ore;
            Assert.True(pile > 0);
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            var rp = g.Plan.FindRouteByShip(V029.Hauler(g).Id);
            long harvest = g.Plan.FindColony(colony.Id).HarvestBase;
            long most = 5 * (rp.Rate * rp.BasePrice + harvest);
            for (int i = 1; i <= 30; i++)
            {
                long income = g.State.Stats.CreditsIncome;
                g.Settle(now + i * 1000L, true);
                Assert.InRange(g.State.Stats.CreditsIncome - income, 0, most);
                Assert.Equal(pile, g.State.Station.Ore);   // the stored pile is never sold by the burn
            }
        }

        [Fact]
        public void MilestoneFortyFourLengthensTheBurn()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            Assert.Equal(30, g.OverdriveBurnSeconds());
            g.State.Stats.TransientsCaught = 250;
            now += 1000;
            g.Settle(now, true);
            Assert.True(g.IsMilestoneUnlocked(44));
            Assert.Equal(40, g.OverdriveBurnSeconds());
            g.State.OverdriveCharge = 1800;
            Assert.Equal(Err.Ok, g.FireOverdrive(now));
            Assert.Equal(now + 40_000, g.OverdriveEndsMs);
            Assert.Equal(Err.Ok, g.FireOverdrive(now, 2));
            Assert.Equal(now + 120_000, g.OverdriveEndsMs);
            g.State.OverdriveCharge = 600;
            Assert.Equal(Err.Busy, g.FireOverdrive(now));
            Assert.Equal("Overdrive lasts 40 seconds", Strings.F("milestone.perk.44", 40));
        }
    }
}
