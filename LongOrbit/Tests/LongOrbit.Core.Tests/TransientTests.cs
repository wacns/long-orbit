using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// Transients and Drift Caches (v0.30.0, Game.Transients.cs): a pure seeded schedule from the
    /// unlock at the second hauler, the tutorial comet, the golden countdown, rewards measured from
    /// the base economy and paid when the hauler docks, caches banked for the slots missed, and the
    /// catch milestones. Everything is checked through the commands, as a player plays.
    /// </summary>
    public class TransientTests
    {
        private const long T0 = V030.T0, Minute = V030.Minute, Hour = V030.Hour;

        /// <summary>The size roll of a slot, recomputed from the design (2.5) to check the rules against.</summary>
        private static int RolledTier(Game g, long slot)
        {
            int r = (int)(Rng.Hash(g.State.UniverseSeed, Game.TransientStream, slot, 3) % 1000);
            int[] table = g.Config.TransientTierPermille;
            return r < table[0] ? 1 : r < table[0] + table[1] ? 2 : 3;
        }

        private static bool Nice(long internalAmount, long scale)
        {
            long whole = internalAmount / scale;
            return internalAmount % scale == 0 && WeeklyEvents.RoundUpNice(whole) == whole;
        }

        // ------------------------------------------------------------------ 1-14 (design 5.1)

        [Fact]
        public void UnlockAtTheSecondHaulerAndTheTutorialComet()
        {
            long now; Colony colony;
            var g = V030.Boostable(out now, out colony);
            Assert.False(g.TransientsUnlocked);
            Assert.Equal(0, g.CatchesToGolden);
            Assert.False(g.CurrentTransient().Live);
            Assert.False(g.NextTransient().Live);
            Assert.Equal(0, g.TransientAppearMs(0));
            Assert.Equal(TransientKind.None, g.TransientKindOf(0));
            g.Settle(now + Hour, true);
            Assert.Equal(0, g.DriftCacheCount);

            now += Hour;
            g.State.Credits += 100_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.BuyHauler(now));
            Assert.True(g.TransientsUnlocked);
            Assert.Equal(now, g.State.TransientsFromMs);
            Assert.Equal(8, g.CatchesToGolden);
            Assert.Equal(now + 30_000, g.TransientAppearMs(0));
            Assert.Equal(now + 50_000, g.TransientLeaveMs(0));
            Assert.Equal(TransientKind.IceComet, g.TransientKindOf(0));
            Assert.Equal(2, g.TransientTierOf(0));
            var next = g.NextTransient();
            Assert.True(next.Live);
            Assert.Equal(0, next.Slot);
            Assert.True(next.Tutorial);
            Assert.Equal(TransientKind.IceComet, next.Kind);

            g.Settle(now + 29_000, true);
            Assert.False(g.CurrentTransient().Live);
            g.Settle(now + 30_000, true);
            var live = g.CurrentTransient();
            Assert.True(live.Live);
            Assert.False(live.FromCache);
            Assert.Equal(0, live.Slot);
            Assert.True(live.Tutorial);
            Assert.True(live.Welcome);
            Assert.Equal(TransientKind.IceComet, live.Kind);
            Assert.Equal(now + 30_000, live.AppearMs);
            Assert.Equal(now + 50_000, live.LeaveMs);
            Assert.Equal(1, g.NextTransient().Slot);
            g.Settle(now + 49_000, true);
            Assert.True(g.CurrentTransient().Live);
            // Gone: missed, it is banked, and with no catch ever made the chip offers it as a cache.
            g.Settle(now + 50_000, true);
            Assert.Equal(1, g.DriftCacheCount);
            Assert.True(g.CurrentTransient().FromCache);
            Assert.Equal(0, g.CurrentTransient().Slot);
        }

        [Fact]
        public void TheScheduleIsPureAndThreeToFiveMinutesApart()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            var h = V030.Catchable(out now, out colony);
            for (long k = 0; k < 10_000; k++)
            {
                long appear = g.TransientAppearMs(k);
                Assert.Equal(appear, h.TransientAppearMs(k));
                Assert.Equal(20_000, g.TransientLeaveMs(k) - appear);
                Assert.Equal(0, appear % 1000);
                if (k == 0) continue;
                long gap = appear - g.TransientAppearMs(k - 1);
                Assert.InRange(gap, 200_000, 280_000);
            }
            // Comet Chaser (milestone 42) makes the stay 25 s.
            g.State.Stats.TransientsCaught = 15;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, now));   // any command unlocks what is met
            Assert.True(g.IsMilestoneUnlocked(42));
            Assert.Equal(25, g.TransientStaySeconds());
            for (long k = 0; k < 100; k++) Assert.Equal(25_000, g.TransientLeaveMs(k) - g.TransientAppearMs(k));
            // Another seed, another schedule.
            var other = V030.Catchable(out now, out colony, 7);
            bool differs = false;
            for (long k = 1; k < 20; k++) differs |= other.TransientAppearMs(k) - other.State.TransientsFromMs != h.TransientAppearMs(k) - h.State.TransientsFromMs;
            Assert.True(differs);
        }

        [Fact]
        public void TheOddsShownAreTheOddsRolled()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            g.State.Stats.TransientsCaught = 1;   // past the tutorial comet
            g.State.CatchesToGolden = 7;          // no golden due
            const int n = 200_000;
            var kinds = new int[6];
            var tiers = new int[4];
            for (long k = 0; k < n; k++)
            {
                kinds[(int)g.TransientKindOf(k)]++;
                tiers[g.TransientTierOf(k)]++;
            }
            Assert.Equal(0, kinds[0] + kinds[5] + tiers[0]);
            int[] table = g.Config.TransientTablePermille;
            for (int i = 0; i < 4; i++)
            {
                Assert.Equal(table[i], g.TransientOddsPermille((TransientKind)(i + 1)));
                Assert.InRange(kinds[i + 1] * 1000.0 / n, table[i] - 4, table[i] + 4);
            }
            Assert.Equal(0, g.TransientOddsPermille(TransientKind.GoldenDerelict));
            Assert.Equal(0, g.TransientOddsPermille(TransientKind.None));
            int[] tierTable = g.Config.TransientTierPermille;
            for (int t = 1; t <= 3; t++)
            {
                Assert.Equal(tierTable[t - 1], g.TransientTierOddsPermille(t));
                Assert.InRange(tiers[t] * 1000.0 / n, tierTable[t - 1] - 4, tierTable[t - 1] + 4);
            }
            Assert.Equal(0, g.TransientTierOddsPermille(0) + g.TransientTierOddsPermille(4));
        }

        [Fact]
        public void TheEighthCatchIsGoldenAndThenEveryFortieth()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            for (int i = 1; i <= 7; i++)
            {
                Assert.NotEqual(TransientKind.GoldenDerelict, g.NextTransient().Kind);
                var r = V030.CatchNext(g, ref now);
                Assert.NotEqual(TransientKind.GoldenDerelict, r.Kind);
                Assert.Equal(8 - i, g.CatchesToGolden);
            }
            Assert.Equal(1, g.CatchesToGolden);
            var golden = g.NextTransient();
            Assert.Equal(TransientKind.GoldenDerelict, golden.Kind);
            Assert.Equal(0, g.TransientTierOf(golden.Slot));
            Assert.Equal(Strings.F("verb.transient.golden_in_one"), Strings.F(Strings.Plural("verb.transient.golden_in", g.CatchesToGolden), g.CatchesToGolden));

            // Missed: it banks a tier-1 comet, and the next live slot is the golden one.
            int caches = g.DriftCacheCount;
            now = g.TransientLeaveMs(golden.Slot);
            g.Settle(now, true);
            Assert.Equal(caches + 1, g.DriftCacheCount);
            var banked = g.State.DriftCaches[g.DriftCacheCount - 1];
            Assert.Equal(golden.Slot, banked.Slot);
            Assert.Equal(TransientKind.IceComet, banked.Kind);
            Assert.Equal(1, banked.Tier);
            Assert.Equal(1, g.CatchesToGolden);
            var next = g.NextTransient();
            Assert.Equal(golden.Slot + 1, next.Slot);
            Assert.Equal(TransientKind.GoldenDerelict, next.Kind);

            var report = V030.CatchNext(g, ref now);
            Assert.Equal(TransientKind.GoldenDerelict, report.Kind);
            Assert.Equal(0, report.Tier);
            Assert.True(report.Credits >= g.Config.GoldenFloorCredits * Units.Credits);
            Assert.Equal(1, g.State.Stats.GoldenDerelicts);
            Assert.Equal(8, g.State.Stats.TransientsCaught);
            Assert.Equal(40, g.CatchesToGolden);
            Assert.Equal(Strings.F("job.catch.5", Format.Amount(report.Credits, Res.Credits)), report.Line);

            // Cache catches count down to 1 but never use up the golden: a cache is never golden.
            g.State.CatchesToGolden = 2;
            for (int i = 0; i < 2; i++)
            {
                now = g.State.LastCatchMs + g.Config.WelcomeGapSeconds * 1000L;
                g.Settle(now, true);
                while (!g.CurrentTransient().FromCache) { now += 1000; g.Settle(now, true); }
                Assert.True(g.CacheCatchAvailable());
                var r = V030.CatchAndDock(g, ref now);
                Assert.True(r.FromCache);
                Assert.NotEqual(TransientKind.GoldenDerelict, r.Kind);
                Assert.Equal(1, g.CatchesToGolden);
            }
            Assert.Equal(TransientKind.GoldenDerelict, g.NextTransient().Kind);

            // A missed tutorial slot banks a comet of its rolled size (the fixed tier is for the live catch).
            var fresh = V030.Catchable(out now, out colony, 31337);
            Assert.Equal(2, fresh.TransientTierOf(0));
            fresh.Settle(fresh.TransientLeaveMs(0), true);
            Assert.Equal(1, fresh.DriftCacheCount);
            Assert.Equal(0, fresh.State.DriftCaches[0].Slot);
            Assert.Equal(TransientKind.IceComet, fresh.State.DriftCaches[0].Kind);
            Assert.Equal(RolledTier(fresh, 0), fresh.State.DriftCaches[0].Tier);
            // and the comet rule stays until the first catch.
            Assert.Equal(TransientKind.IceComet, fresh.NextTransient().Kind);
            Assert.True(fresh.NextTransient().Tutorial);
        }

        [Fact]
        public void ACatchPaysWhenTheHaulerDocks()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            now = V030.ToSlot(g, 0);
            CatchReward max;
            var preview = g.PreviewRange(TransientKind.IceComet, 2, true, out max);
            Assert.Equal(preview.Credits, max.Credits);
            var control = V030.Clone(g);
            var st = g.State.Stats;
            long caught = st.CreditsCaught, rewarded = st.CreditsRewarded;

            Assert.Equal(Err.Ok, g.CatchTransient(now));
            var flight = g.State.Catch;
            Assert.Equal(now + 6000, flight.ReturnMs);
            Assert.Equal(0, flight.Slot);
            Assert.Equal(TransientKind.IceComet, flight.Kind);
            Assert.Equal(2, flight.Tier);
            Assert.True(flight.Welcome);
            Assert.False(flight.FromCache);
            Assert.Equal(preview.Credits, flight.Credits);
            Assert.True(flight.Credits > 0);
            Assert.Equal(V029.Hauler(g).Id, flight.ShipId);   // the lowest-id hauler with a route
            Assert.Equal(1, g.State.Stats.CometsCaught);
            Assert.Equal(1, g.State.Stats.TransientsCaught);
            Assert.True(g.CatchInFlight);
            Assert.False(g.CurrentTransient().Live);   // caught: no longer up

            g.Settle(now + 5000, true);
            control.Settle(now + 5000, true);
            Assert.Equal(caught, g.State.Stats.CreditsCaught);
            Assert.Equal(rewarded, g.State.Stats.CreditsRewarded);
            Assert.False(g.HasCatchReports);
            Assert.Empty(g.TakeCatchReports());

            g.Settle(now + 6000, true);
            control.Settle(now + 6000, true);
            Assert.Equal(caught + flight.Credits, g.State.Stats.CreditsCaught);
            Assert.Equal(rewarded + flight.Credits, g.State.Stats.CreditsRewarded);
            Assert.Equal(control.State.Stats.CreditsIncome, g.State.Stats.CreditsIncome);
            Assert.Equal(control.State.Credits + flight.Credits, g.State.Credits);
            Assert.False(g.CatchInFlight);
            Assert.True(g.HasCatchReports);
            var reports = g.TakeCatchReports();
            Assert.Single(reports);
            Assert.Empty(g.TakeCatchReports());
            var r = reports[0];
            Assert.Equal(TransientKind.IceComet, r.Kind);
            Assert.Equal(2, r.Tier);
            Assert.True(r.Welcome);
            Assert.Equal(flight.Credits, r.Credits);
            Assert.Equal(now + 6000, r.AtMs);
            Assert.Equal(flight.ShipId, r.ShipId);
            Assert.Equal(Strings.F("job.catch.1", Format.Amount(r.Credits, Res.Credits)), r.Line);
            Assert.StartsWith("Comet hauled in: +", r.Line);
        }

        [Fact]
        public void APayoutInsideACommandIsStillReported()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            now = V030.ToSlot(g, 0);
            Assert.Equal(Err.Ok, g.CatchTransient(now));
            long credits = g.State.Catch.Credits;
            long rewarded = g.State.Stats.CreditsRewarded;
            // A refused command at +7 s still settles first: the hauler docks inside it.
            Assert.Equal(Err.NothingToDo, g.FireOverdrive(now + 7000));
            Assert.False(g.CatchInFlight);
            Assert.Equal(rewarded + credits, g.State.Stats.CreditsRewarded);
            var reports = g.TakeCatchReports();
            Assert.Single(reports);
            Assert.Equal(credits, reports[0].Credits);
            Assert.Equal(now + 6000, reports[0].AtMs);
            Assert.Empty(g.TakeCatchReports());

            // The buffer keeps at most 16, dropping the oldest.
            var h = V030.Catchable(out now, out colony);
            for (int i = 0; i < 18; i++) V030.CatchNext(h, ref now);
            for (int i = 0; i < 18; i++)
            {
                h.State.DriftCaches.Clear();
                now = V030.ToSlot(h, h.NextTransient().Slot);
                Assert.Equal(Err.Ok, h.CatchTransient(now));
                now = h.State.Catch.ReturnMs;
                h.Settle(now, true);
            }
            var many = h.TakeCatchReports();
            Assert.Equal(16, many.Count);
            Assert.Equal(now, many[15].AtMs);
        }

        [Fact]
        public void WelcomeCatchDoublesBeforeRounding()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            var first = V030.CatchNext(g, ref now);
            Assert.True(first.Welcome);
            Assert.True(Nice(first.Credits, Units.Credits));

            // The next one within half an hour: no welcome, and it pays its preview at x1.
            var next = g.NextTransient();
            Assert.False(next.Welcome);
            now = V030.ToSlot(g, next.Slot);
            var info = g.CurrentTransient();
            Assert.False(info.Welcome);
            CatchReward max;
            var plain = g.PreviewRange(info.Kind, g.TransientTierOf(info.Slot), false, out max);
            var doubled = g.PreviewRange(info.Kind, g.TransientTierOf(info.Slot), true, out max);
            var second = V030.CatchAndDock(g, ref now);
            Assert.False(second.Welcome);
            Assert.Equal(plain.Credits, second.Credits);
            Assert.Equal(plain.Data, second.Data);
            Assert.Equal(plain.Alloy, second.Alloy);
            Assert.Equal(plain.TradeSeconds, second.TradeSeconds);
            Assert.True(Nice(second.Credits, Units.Credits) && Nice(second.Data, Units.Data) && Nice(second.Alloy, Units.Alloy));
            // The welcome doubles before the nice rounding: never more than twice the plain amount, and itself nice.
            Assert.True(Nice(doubled.Credits, Units.Credits) && Nice(doubled.Data, Units.Data) && Nice(doubled.Alloy, Units.Alloy));
            Assert.True(doubled.Credits <= 2 * plain.Credits && doubled.Data <= 2 * plain.Data && doubled.Alloy <= 2 * plain.Alloy);
            Assert.Equal(plain.TradeSeconds, doubled.TradeSeconds);   // never the window

            // Judged at LastSettledMs: one tick before the gap, the chip offers no welcome; at the gap, it does.
            long gap = g.Config.WelcomeGapSeconds * 1000L;
            long last = g.State.LastCatchMs;
            g.Settle(last + gap - 1000, true);
            var before = g.CurrentTransient();
            Assert.False(before.FromCache);
            Assert.False(before.Welcome);
            var probe = V030.Clone(g);
            probe.Settle(last + gap, true);
            var at = probe.CurrentTransient();
            Assert.True(at.Live);
            Assert.True(at.Welcome);
            // A catch 999 ms past the gap settles on the gap's tick and pays what the chip said.
            Assert.Equal(Err.Ok, g.CatchTransient(last + gap + 999));
            Assert.Equal(last + gap, g.State.LastCatchMs);
            Assert.True(g.State.Catch.Welcome);
            Assert.Equal(at.Slot, g.State.Catch.Slot);
            Assert.Equal(at.FromCache, g.State.Catch.FromCache);
        }

        [Fact]
        public void FailedCatchesChangeNothing()
        {
            long now; Colony colony;
            var locked = V030.Boostable(out now, out colony);
            Assert.Equal(Err.NotAllowed, locked.CatchTransient(now));

            var g = V030.Catchable(out now, out colony);
            // Nothing up yet.
            string dump = V030.Dump(g.State);
            Assert.Equal(Err.NothingToDo, g.CatchTransient(now));
            Assert.Equal(dump, V030.Dump(g.State));

            // Liveness at the edge is judged at LastSettledMs: the last tick catches, the leave tick does not.
            long leave = g.TransientLeaveMs(0);
            var edge = V030.Clone(g);
            edge.Settle(leave - 1000, true);
            Assert.Equal(Err.Ok, edge.CatchTransient(leave - 1000 + 999));
            Assert.False(edge.State.Catch.FromCache);
            Assert.Equal(1, edge.State.TransientCaughtPlus1);
            var gone = V030.Clone(g);
            gone.Settle(leave, true);
            Assert.Equal(1, gone.State.TransientsDecided);
            Assert.Equal(Err.Ok, gone.CatchTransient(leave));   // not the slot (it left): its cache
            Assert.True(gone.State.Catch.FromCache);
            Assert.Equal(0, gone.State.TransientCaughtPlus1);

            // In flight: Busy. Docked: the caught slot cannot be caught again.
            now = V030.ToSlot(g, 0);
            Assert.Equal(Err.Ok, g.CatchTransient(now));
            dump = V030.Dump(g.State);
            Assert.Equal(Err.Busy, g.CatchTransient(now));
            Assert.Equal(dump, V030.Dump(g.State));
            g.Settle(now + 6000, true);
            g.TakeCatchReports();
            Assert.True(g.TransientLeaveMs(0) > g.State.LastSettledMs);
            dump = V030.Dump(g.State);
            Assert.Equal(Err.NothingToDo, g.CatchTransient(now + 6000));
            Assert.Equal(dump, V030.Dump(g.State));
            Assert.False(g.HasCatchReports);
            // And it never banks: it was caught.
            g.Settle(g.TransientLeaveMs(0) + 1000, true);
            Assert.Equal(0, g.DriftCacheCount);
            Assert.Equal(1, g.State.TransientsDecided);
            Assert.Equal(Err.NothingToDo, g.OpenDriftCaches(g.State.LastSettledMs));
        }

        [Fact]
        public void MissedTransientsBankUpToThreeCachesWithTheirKind()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.CatchNext(g, ref now);
            long from = g.NextTransient().Slot;
            Assert.Equal(1, from);
            var expected = new List<DriftCacheState>();
            for (long k = from; expected.Count < 3; k++)
                expected.Add(new DriftCacheState { Slot = k, Kind = g.TransientKindOf(k), Tier = g.TransientTierOf(k) });
            g.Settle(now + 2 * Hour, true);
            Assert.Equal(3, g.DriftCacheCount);
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(expected[i].Slot, g.State.DriftCaches[i].Slot);
                Assert.Equal(expected[i].Kind, g.State.DriftCaches[i].Kind);
                Assert.Equal(expected[i].Tier, g.State.DriftCaches[i].Tier);
            }
            long end = g.State.LastSettledMs;
            long decided = g.State.TransientsDecided;
            Assert.True(g.TransientLeaveMs(decided) > end);
            Assert.True(g.TransientLeaveMs(decided - 1) <= end);

            // Opening pays a share of each slot's own reward (Trade Window seconds exactly 30%).
            var preview = g.PreviewCaches();
            long credits = 0, data = 0, alloy = 0; int seconds = 0;
            foreach (var c in g.State.DriftCaches)
            {
                CatchReward max;
                var full = g.PreviewRange(c.Kind, c.Tier, false, out max);
                credits += full.Credits; data += full.Data; alloy += full.Alloy;
                seconds += (full.TradeSeconds * 300 + 999) / 1000;
            }
            Assert.InRange(preview.Credits, credits * 27 / 100 - Units.Credits, credits * 33 / 100 + Units.Credits);
            Assert.InRange(preview.Data, data * 27 / 100 - Units.Data, data * 33 / 100 + Units.Data);
            Assert.InRange(preview.Alloy, alloy * 27 / 100 - Units.Alloy, alloy * 33 / 100 + Units.Alloy);
            Assert.Equal(seconds, preview.TradeSeconds);
            var st = g.State.Stats;
            long caught = st.CreditsCaught, research = g.State.ResearchData;
            Assert.Equal(Err.Ok, g.OpenDriftCaches(end));
            Assert.Equal(caught + preview.Credits, g.State.Stats.CreditsCaught);
            Assert.Equal(research + preview.Data, g.State.ResearchData);
            Assert.Equal(3, g.State.Stats.DriftCachesOpened);
            Assert.Equal(0, g.DriftCacheCount);
            Assert.False(g.HasCatchReports);   // opening is not a catch
            Assert.Equal(Err.NothingToDo, g.OpenDriftCaches(end));
            if (preview.TradeSeconds > 0) Assert.Equal(end + preview.TradeSeconds * 1000L, g.TradeWindowEndsMs);
        }

        [Fact]
        public void ACacheCanBeCaughtAfterHalfAnHour()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.CatchNext(g, ref now);
            long last = g.State.LastCatchMs;
            long gap = g.Config.WelcomeGapSeconds * 1000L;
            g.Settle(last + gap - 60_000, true);
            Assert.Equal(3, g.DriftCacheCount);
            Assert.False(g.CacheCatchAvailable());
            Assert.False(g.CurrentTransient().FromCache);

            now = last + gap;
            g.Settle(now, true);
            while (!g.CurrentTransient().FromCache) { now += 1000; g.Settle(now, true); }
            var oldest = g.State.DriftCaches[0];
            var info = g.CurrentTransient();
            Assert.True(info.Live && info.FromCache && info.Welcome);
            Assert.Equal(oldest.Slot, info.Slot);
            Assert.Equal(oldest.Kind, info.Kind);
            Assert.Equal(0, info.AppearMs + info.LeaveMs);
            CatchReward max;
            var full = g.PreviewRange(oldest.Kind, oldest.Tier, true, out max);
            Assert.Equal(Err.Ok, g.CatchTransient(now));
            Assert.True(g.State.Catch.FromCache);
            Assert.True(g.State.Catch.Welcome);
            Assert.Equal(full.Credits, g.State.Catch.Credits);
            Assert.Equal(full.Data, g.State.Catch.Data);
            Assert.Equal(full.Alloy, g.State.Catch.Alloy);
            Assert.Equal(full.TradeSeconds, g.State.Catch.TradeSeconds);
            Assert.Equal(2, g.DriftCacheCount);
            Assert.NotEqual(oldest.Slot, g.State.DriftCaches[0].Slot);
            Assert.Equal(1, g.State.Stats.CachesCaught);
            Assert.Equal(2, g.State.Stats.TransientsCaught);
            now = g.State.Catch.ReturnMs;
            g.Settle(now, true);
            var report = g.TakeCatchReports();
            Assert.Single(report);
            Assert.True(report[0].FromCache);

            // Within half an hour of that catch it is not offered again.
            g.Settle(now + 10 * Minute, true);
            Assert.False(g.CacheCatchAvailable());
            Assert.False(g.CurrentTransient().FromCache);
        }

        [Fact]
        public void SettlingOnceOrInPiecesBanksTheSameCaches()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.CatchNext(g, ref now);
            long start = now;
            long slot = g.NextTransient().Slot + 3;
            long catchAt = g.TransientAppearMs(slot) + 4000;
            long openAt = catchAt + 50 * Minute;
            long end = start + 3 * Hour;

            var whole = V030.Clone(g);
            whole.Settle(catchAt, false);
            Assert.Equal(Err.Ok, whole.CatchTransient(catchAt));
            whole.Settle(openAt, false);
            Assert.Equal(3, whole.DriftCacheCount);
            Assert.Equal(Err.Ok, whole.OpenDriftCaches(openAt));
            whole.Settle(end, false);

            var pieces = V030.Clone(g);
            var rng = new Rng(10);
            long t = start;
            bool caught = false, opened = false;
            while (t < end)
            {
                long step = Math.Min(end, t + rng.Range(1, 40_000));
                if (!caught && step >= catchAt) { step = catchAt; }
                else if (!opened && step >= openAt) { step = openAt; }
                pieces.Settle(step, false);
                if (!caught && step == catchAt) { Assert.Equal(Err.Ok, pieces.CatchTransient(catchAt)); caught = true; }
                else if (!opened && step == openAt) { Assert.Equal(Err.Ok, pieces.OpenDriftCaches(openAt)); opened = true; }
                t = step;
            }
            Assert.True(caught && opened);
            Assert.Equal(V030.Dump(whole.State), V030.Dump(pieces.State));
            Assert.Equal(3, whole.DriftCacheCount);
        }

        [Fact]
        public void RewardsAreTheSameAfterASaveRoundTrip()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.CatchNext(g, ref now);
            g.Settle(now + Hour, true);
            now = V030.ToSlot(g, g.NextTransient().Slot);
            Assert.Equal(Err.Ok, g.CatchTransient(now));
            string text = JsonSerializer.Serialize(g.State, V029.Json);
            var copy = Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(text, V029.Json));
            Assert.Equal(text, V030.Dump(copy.State));
            Assert.Equal(g.PreviewCaches().Credits, copy.PreviewCaches().Credits);
            CatchReward a, b;
            Assert.Equal(g.PreviewRange(TransientKind.Derelict, 0, true, out a).Alloy, copy.PreviewRange(TransientKind.Derelict, 0, true, out b).Alloy);
            Assert.Equal(a.Alloy, b.Alloy);

            long later = now + 2 * Hour;
            g.Settle(later, true);
            copy.Settle(later, true);
            Assert.Equal(V030.Dump(g.State), V030.Dump(copy.State));
            var ra = g.TakeCatchReports();
            var rb = copy.TakeCatchReports();
            Assert.Single(ra);
            Assert.Single(rb);
            Assert.Equal(ra[0].Line, rb[0].Line);
            Assert.Equal(ra[0].Credits + ra[0].Data + ra[0].Alloy + ra[0].TradeSeconds, rb[0].Credits + rb[0].Data + rb[0].Alloy + rb[0].TradeSeconds);
            Assert.Equal(Err.Ok, g.OpenDriftCaches(later));
            Assert.Equal(Err.Ok, copy.OpenDriftCaches(later));
            Assert.Equal(V030.Dump(g.State), V030.Dump(copy.State));
        }

        [Fact]
        public void AMonthAwayIsCheap()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            V030.Clone(g).Settle(now + 30L * 24 * Hour, false);   // warm up
            long end = now + 30L * 24 * Hour;
            var watch = Stopwatch.StartNew();
            g.Settle(end, false);
            watch.Stop();
            Assert.True(watch.ElapsedMilliseconds < 100, "a month away took " + watch.ElapsedMilliseconds + " ms");
            Assert.Equal(3, g.DriftCacheCount);
            for (int i = 0; i < 3; i++) Assert.Equal(i, g.State.DriftCaches[i].Slot);
            long decided = g.State.TransientsDecided;
            Assert.True(g.TransientLeaveMs(decided) > end);
            Assert.True(g.TransientLeaveMs(decided - 1) <= end);
            Assert.True(decided > 10_000);
            // The same month in daily pieces decides the same slots.
            var pieces = V030.Catchable(out now, out colony);
            for (int d = 1; d <= 30; d++) pieces.Settle(now + d * 24 * Hour, false);
            Assert.Equal(V030.Dump(g.State), V030.Dump(pieces.State));
        }

        [Fact]
        public void HugeIncomesDoNotOverflow()
        {
            var c = GameConfig.CreateDefault();
            long income = 10_000_000_000L * Units.Credits;   // 1e10 credits an hour
            var comet = Game.CatchRewardFor(c, income, income, income, TransientKind.IceComet, 3, true, true, 1000);
            Assert.True(comet.Credits > 0);
            Assert.True(Nice(comet.Credits, Units.Credits));
            // 10 minutes x2 x1.5 = 30 minutes of 1e10 an hour: 5e9 credits.
            Assert.Equal(5_000_000_000L * Units.Credits, comet.Credits);
            var golden = Game.CatchRewardFor(c, income, 0, 0, TransientKind.GoldenDerelict, 0, true, true, 1000);
            Assert.Equal(5_000_000_000L * Units.Credits, golden.Credits);
            foreach (var kind in new[] { TransientKind.IceComet, TransientKind.PulsarEcho, TransientKind.Derelict, TransientKind.GoldenDerelict, TransientKind.TradeConvoy })
            {
                var r = Game.CatchRewardFor(c, long.MaxValue, long.MaxValue, long.MaxValue, kind, 3, true, true, 1000);
                Assert.True(r.Credits >= 0 && r.Data >= 0 && r.Alloy >= 0 && r.TradeSeconds >= 0);
                Assert.True(r.Credits + r.Data / 2 + r.Alloy / 2 > 0 || r.TradeSeconds > 0);
            }
        }

        /// <summary>The order of operations of design 2.6, on known rates.</summary>
        [Fact]
        public void TheRewardRuleRoundsUpNicelyAfterEveryMultiplier()
        {
            var c = GameConfig.CreateDefault();
            long income = 3600L * 7 * Units.Credits + 123;   // 7 credits a second
            // A tier-1 comet: 60 s = 420 credits, already nice.
            Assert.Equal(420 * Units.Credits, Game.CatchRewardFor(c, income, 0, 0, TransientKind.IceComet, 1, false, false, 1000).Credits);
            // A Rich find with the welcome: 3 min x2 = 2,520, nice 2,600.
            Assert.Equal(2600 * Units.Credits, Game.CatchRewardFor(c, income, 0, 0, TransientKind.IceComet, 2, true, false, 1000).Credits);
            // With mastery (x1.5) too: 3,780, nice 3,800.
            Assert.Equal(3800 * Units.Credits, Game.CatchRewardFor(c, income, 0, 0, TransientKind.IceComet, 2, true, true, 1000).Credits);
            // A cache (30%) of a Motherlode: 4,200 x 0.3 = 1,260, nice 1,300.
            Assert.Equal(1300 * Units.Credits, Game.CatchRewardFor(c, income, 0, 0, TransientKind.IceComet, 3, false, false, 300).Credits);
            // No income: the floor, x the tier, x the permille.
            Assert.Equal(30 * Units.Credits, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.IceComet, 1, true, false, 1000).Credits);
            Assert.Equal(90 * Units.Credits, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.IceComet, 2, false, false, 1000).Credits);
            Assert.Equal(9 * Units.Credits, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.IceComet, 1, false, false, 300).Credits);
            Assert.Equal(150 * Units.Data, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.PulsarEcho, 3, false, false, 1000).Data);
            Assert.Equal(30 * Units.Alloy, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.Derelict, 2, false, false, 1000).Alloy);
            Assert.Equal(500 * Units.Credits, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.GoldenDerelict, 0, false, false, 1000).Credits);
            // Trade Window seconds: the tier's window, x the permille rounded up; no welcome.
            Assert.Equal(new[] { 60, 120, 240, 18, 36, 72, 120 }, new[]
            {
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 1, true, false, 1000).TradeSeconds,
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 2, true, false, 1000).TradeSeconds,
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 3, true, false, 1000).TradeSeconds,
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 1, false, false, 300).TradeSeconds,
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 2, false, false, 300).TradeSeconds,
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 3, false, false, 300).TradeSeconds,
                Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 2, false, true, 1000).TradeSeconds,
            });
            Assert.Equal(2, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.TradeConvoy, 2, false, false, 1000).Tier);
            Assert.Equal(0, Game.CatchRewardFor(c, 0, 0, 0, TransientKind.GoldenDerelict, 3, false, false, 1000).Tier);
        }

        [Fact]
        public void CatchMilestonesUnlockAndTheirPerksApply()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            for (int i = 0; i < 2; i++) V030.CatchNext(g, ref now);
            Assert.False(g.IsMilestoneUnlocked(41));
            var next = g.NextTransient();
            now = V030.ToSlot(g, next.Slot);
            Assert.Equal(Err.Ok, g.CatchTransient(now));   // the third catch: Spotter, on the command
            Assert.True(g.IsMilestoneUnlocked(41));
            Assert.False(g.IsMilestoneUnlocked(42));
            Assert.Equal("Spotter", Strings.MilestoneName(41));
            Assert.Equal("Catch 3 Transients", Strings.MilestoneGoal(Milestones.Find(41)));
            var report = g.Settle(g.State.Catch.ReturnMs, true);
            Assert.Contains(Strings.F("job.milestone_reached", "Spotter"), report.Completed);
            Assert.Equal(CompletionKind.Other, report.KindAt(report.Completed.IndexOf(Strings.F("job.milestone_reached", "Spotter"))));
            Assert.Equal(Err.Ok, g.ClaimMilestone(41, g.State.LastSettledMs));
            g.TakeCatchReports();

            // Comet Chaser (15 catches): a slot already decided stays decided, the ones to come stay 25 s.
            long missed = g.NextTransient().Slot;
            long leave = g.TransientLeaveMs(missed);
            g.Settle(leave, true);
            Assert.Equal(missed + 1, g.State.TransientsDecided);
            g.State.Stats.TransientsCaught = 15;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, leave));
            Assert.True(g.IsMilestoneUnlocked(42));
            Assert.Equal(25, g.TransientStaySeconds());
            Assert.True(g.TransientLeaveMs(missed) > leave);   // by the new stay it would still be up
            Assert.False(g.CurrentTransient().Live && !g.CurrentTransient().FromCache);
            long upcoming = g.NextTransient().Slot;
            Assert.Equal(25_000, g.TransientLeaveMs(upcoming) - g.TransientAppearMs(upcoming));
            g.Settle(g.TransientAppearMs(upcoming) + 24_000, true);
            Assert.True(g.CurrentTransient().Live);
            Assert.Equal(upcoming, g.CurrentTransient().Slot);
            Assert.Equal("Transients stay 25 seconds", Strings.F("milestone.perk.42", g.TransientStaySeconds()));

            // Salvager (60 catches): catches and caches pay x1.5 (before the nice rounding).
            CatchReward max;
            long cometBefore = g.PreviewRange(TransientKind.IceComet, 3, false, out max).Credits;
            long cachesBefore = g.PreviewCaches().Credits;
            g.State.Stats.TransientsCaught = 60;
            Assert.Equal(Err.Ok, g.SetAutoSell(Res.Ore, true, g.State.LastSettledMs));
            Assert.True(g.IsMilestoneUnlocked(43));
            long cometAfter = g.PreviewRange(TransientKind.IceComet, 3, false, out max).Credits;
            Assert.InRange(cometAfter, cometBefore * 140 / 100, cometBefore * 152 / 100);
            if (g.DriftCacheCount > 0 && cachesBefore > 100 * Units.Credits)
                Assert.InRange(g.PreviewCaches().Credits, cachesBefore * 140 / 100, cachesBefore * 152 / 100);
            Assert.False(g.IsMilestoneUnlocked(44));
            Assert.Equal("Catches pay x1.5", Strings.F("milestone.perk.43", "1.5"));
        }

        /// <summary>
        /// Live and offline play agree: a game looked at every second while open (Settle with present)
        /// and a copy closed for the same 40 minutes (one Settle away) unlock, charge, bank and pay the
        /// same, with a catch in flight and a burn running when they part.
        /// </summary>
        [Fact]
        public void LiveAndOfflinePlayAgree()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            now = V030.ToSlot(g, 0);
            Assert.Equal(Err.Ok, g.CatchTransient(now));
            g.State.OverdriveCharge = 1200;
            Assert.Equal(Err.Ok, g.FireOverdrive(now, 2));
            var offline = V030.Clone(g);
            long end = now + 40 * Minute;
            int reports = 0;
            for (long t = now + 1000; t <= end; t += 1000)
            {
                g.Settle(t, true);
                reports += g.TakeCatchReports().Count;
            }
            offline.Settle(end, false);
            Assert.Equal(1, reports);
            Assert.Single(offline.TakeCatchReports());
            // The budget is the one thing that differs (refilled while open): look in once more on both.
            g.Settle(end, true);
            offline.Settle(end, true);
            Assert.Equal(V030.Dump(g.State), V030.Dump(offline.State));
            Assert.Equal(3, g.DriftCacheCount);
            Assert.True(g.State.Stats.CreditsBoostExtra > 0);
        }

        /// <summary>Audit 10 routing: every line of a settlement report has its kind, over a long settle.</summary>
        [Fact]
        public void EveryReportLineHasItsKind()
        {
            long now; Colony colony;
            var g = V030.Catchable(out now, out colony);
            g.State.Credits += 1_000_000L * Units.Credits;
            g.State.ResearchData += 10_000L * Units.Data;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.UpgradeStation(now));
            Assert.Equal(Err.Ok, g.Upgrade(colony.Id, 1, now));
            Assert.Equal(Err.Ok, g.StartResearch(1, now));
            var report = g.Settle(now + 3 * 24 * Hour, false);
            Assert.True(report.Completed.Count >= 3);
            Assert.Equal(report.Completed.Count, report.CompletedKinds.Count);
            Assert.Contains(CompletionKind.Station, report.CompletedKinds);
            Assert.Contains(CompletionKind.Facility, report.CompletedKinds);
            Assert.Contains(CompletionKind.Research, report.CompletedKinds);
            for (int i = 0; i < report.Completed.Count; i++)
            {
                if (report.Completed[i].StartsWith("Milestone", StringComparison.Ordinal)) Assert.Equal(CompletionKind.Other, report.KindAt(i));
                if (report.Completed[i] == Strings.F("job.station_upgraded", 2)) Assert.Equal(CompletionKind.Station, report.KindAt(i));
            }
        }
    }
}
