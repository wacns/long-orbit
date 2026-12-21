using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The build queue (v0.24.0): megaproject and terraforming stages queued behind the stage under
    /// way, paid in full when queued at the price they will have when they start, started by the
    /// settlement the moment the stage ahead finishes, cancelled for everything they cost.
    /// </summary>
    public class BuildQueueTests
    {
        private const long T0 = 1_800_000_000_000;
        private const long Hour = 3600_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private const int Ring = MegaprojectCatalog.OrbitalRing;
        private const int Trade = MegaprojectCatalog.TradeConcourse;
        private const int Foundry = MegaprojectCatalog.StellarFoundry;

        /// <summary>
        /// Megaprojects open, Planetary Engineering and Deep Storage done, a large stockpile, and two
        /// settlements on the home system's worlds (rocky and desert, every site open), the rocky one
        /// with a working economy hauling ore to the station.
        /// </summary>
        private static Game Ready(out Colony rocky, out Colony desert)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.State.StationLevel = g.Config.MegaMinStationLevel;
            g.FindResearch(5).Status = ResearchStatus.Done;   // Deep Storage
            g.FindResearch(GameConfig.ResearchTerraforming).Status = ResearchStatus.Done;
            g.State.Credits = 5_000_000_000L * Units.Credits;
            g.State.ResearchData = 50_000_000L * Units.Data;
            // A full station (10,500 alloy at level 6 with Deep Storage): what is paid from it fits back.
            g.State.Station.Alloy = g.StationCap(Res.Alloy, g.StationLevel());
            rocky = AddColony(g, 1, BodyType.Rocky);
            rocky.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 4 });
            rocky.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Extractor, Level = 4 });
            rocky.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 2 });
            rocky.Facilities.Add(new Facility { Slot = 3, Type = FacilityType.Laboratory, Level = 1 });
            desert = AddColony(g, 2, BodyType.Desert);
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, rocky.Id, 0, Res.Ore, T0));
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Ore, 1000, T0));
            return g;
        }

        private static Colony AddColony(Game g, int slot, BodyType type)
        {
            var body = g.FindBody(WorldGenerator.BodyId(0, slot));
            body.Surveyed = true;
            body.Type = type;
            body.Colonizable = true;
            body.OreRichness = body.Solar = body.RefineBonus = body.LabBonus = body.PowerUpkeep = 1000;
            body.Slots = 4;
            var c = new Colony { Id = g.State.NextId++, BodyId = body.Id, Tier = 2 };
            g.State.Colonies.Add(c);
            return c;
        }

        private static long[] Balances(Game g) { return new[] { g.State.Credits, g.State.Station.Alloy, g.State.ResearchData }; }

        // ------------------------------------------------------------------ queueing and prices

        [Fact]
        public void AQueuedStageIsPaidAtTheStartPriceOfItsStageAndWaits()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            long invested = g.State.Stats.CreditsInvested;
            for (int stage = 2; stage <= 4; stage++)
            {
                var next = g.NextMegaToQueue(Ring);
                Assert.Equal(stage, next.Stage);
                Assert.Equal(g.MegaStageCredits(stage), next.Credits);
                Assert.Equal(g.MegaStageAlloy(stage), next.Alloy);
                Assert.Equal(g.MegaStageData(stage), next.Data);
                var before = Balances(g);
                Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));
                Assert.Equal(before[0] - next.Credits * Units.Credits, g.State.Credits);
                Assert.Equal(before[1] - next.Alloy * Units.Alloy, g.State.Station.Alloy);
                Assert.Equal(before[2] - next.Data * Units.Data, g.State.ResearchData);
                var item = g.State.BuildQueue[g.State.BuildQueue.Count - 1];
                Assert.Equal(new[] { next.Credits, next.Alloy, next.Data }, new[] { item.Credits, item.Alloy, item.Data });
            }
            // Queued, not started: still one stage under way, and nothing counted as invested yet.
            Assert.Equal(0, g.MegaStagesDone(Ring));
            Assert.Equal(3, g.MegaStagesQueued(Ring));
            Assert.Equal(invested, g.State.Stats.CreditsInvested);

            // The limit is per line: a fourth megaproject stage waits for room, terraforming does not.
            string full = Dump(g.State);
            Assert.Equal(Err.LimitReached, g.QueueMegaproject(Trade, T0));
            Assert.Equal(full, Dump(g.State));
            Assert.True(g.QueueFull(BuildKind.Megaproject));
            Assert.Equal(Err.Ok, g.StartTerraform(rocky.Id, T0));
            Assert.Equal(Err.Ok, g.QueueTerraform(desert.Id, T0));

            // Times: each starts when the one ahead finishes.
            var plan = g.PlanBuildQueue();
            Assert.Equal(4, plan.Count);
            long end = g.ActiveMegaproject().EndMs;
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(i + 1, plan[i].Position);
                Assert.Equal(end, plan[i].StartMs);
                end = plan[i].StartMs + g.MegaStageMs(i + 2);
                Assert.Equal(end, plan[i].EndMs);
            }
            Assert.Equal(g.ActiveTerraform().EndMs, plan[3].StartMs);
            Assert.Equal(desert.BodyId, plan[3].BodyId);
        }

        [Fact]
        public void NothingLeftToQueueOrNothingToPayChangesNothing()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            // With nothing under way, Queue is Start.
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));
            Assert.Equal(Ring, g.ActiveMegaproject().Id);
            Assert.Empty(g.State.BuildQueue);
            Assert.Equal(Err.Ok, g.QueueTerraform(rocky.Id, T0));
            Assert.Equal(rocky.BodyId, g.ActiveTerraform().BodyId);
            Assert.Empty(g.State.BuildQueue);

            string before = Dump(g.State);
            Assert.Equal(Err.UnknownTarget, g.QueueMegaproject(99, T0));
            Assert.Equal(Err.UnknownTarget, g.QueueTerraform(987654, T0));
            long credits = g.State.Credits;
            g.State.Credits = (g.NextMegaToQueue(Trade).Credits - 1) * Units.Credits;
            Assert.Equal(Err.InsufficientCredits, g.QueueMegaproject(Trade, T0));
            g.State.Credits = credits;
            long data = g.State.ResearchData;
            g.State.ResearchData = (g.NextTerraformToQueue(desert.Id).Data - 1) * Units.Data;
            Assert.Equal(Err.InsufficientData, g.QueueTerraform(desert.Id, T0));
            g.State.ResearchData = data;
            Assert.Equal(before, Dump(g.State));

            // A world with every stage under way or queued has nothing more to queue.
            for (int i = 0; i < 3; i++) Assert.Equal(Err.Ok, g.QueueTerraform(rocky.Id, T0));
            Assert.Null(g.NextTerraformToQueue(rocky.Id));
            g.Config.BuildQueueLimit = 9;
            Assert.Equal(Err.MaxLevel, g.QueueTerraform(rocky.Id, T0));
            Assert.Equal(3, g.TerraformStagesQueued(rocky.BodyId));

            // With the queue off, a stage under way blocks the next as it did before v0.24.0.
            g.Config.BuildQueueLimit = 0;
            Assert.Equal(Err.Busy, g.QueueMegaproject(Ring, T0));
        }

        [Fact]
        public void ACompletionInsideTheQueueMakesTheStagesBehindItDearer()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            // The Orbital Ring's last stage under way: the Trade Concourse queued behind it costs what
            // a stage costs with one project complete (+25%), and so does the stage after it.
            g.State.Megaprojects.Add(new MegaprojectState { Id = Ring, Stages = 4 });
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            Assert.Equal(1000, g.MegaPricePermille());
            var trade = g.NextMegaToQueue(Trade);
            Assert.Equal(1, trade.Stage);
            Assert.Equal(g.Config.MegaStageCredits(1) * 1250 / 1000, trade.Credits);
            Assert.Equal(g.Config.MegaStageData(1) * 1250 / 1000, trade.Data);
            Assert.Equal(Err.Ok, g.QueueMegaproject(Trade, T0));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Trade, T0));
            long paid1 = g.State.BuildQueue[0].Credits, paid2 = g.State.BuildQueue[1].Credits;

            // When it starts, it has cost exactly what a Start would have charged then.
            long end = g.ActiveMegaproject().EndMs;
            var report = g.Settle(end, true);
            Assert.True(g.MegaprojectComplete(Ring));
            Assert.Equal(Trade, g.ActiveMegaproject().Id);
            Assert.Equal(paid1, g.MegaStageCredits(1));
            Assert.Equal(paid2, g.MegaStageCredits(2));
            Assert.Contains(Strings.F("job.queue_mega_started", "Trade Concourse", 1), report.Completed);
            Assert.Equal("Trade Concourse: queued stage 1 started", Strings.F("job.queue_mega_started", "Trade Concourse", 1));

            // Terraforming: a world finished inside the queue doubles the next world's price.
            g.State.Terraforms.Add(new TerraformState { BodyId = rocky.BodyId, Stages = 3 });
            g.State.Station.Alloy = 5_000L * Units.Alloy;
            Assert.Equal(Err.Ok, g.StartTerraform(rocky.Id, end));
            var next = g.NextTerraformToQueue(desert.Id);
            Assert.Equal(1, next.Stage);
            Assert.Equal(g.Config.TerraformBaseCredits * 2, next.Credits);
            Assert.Equal(Err.Ok, g.QueueTerraform(desert.Id, end));
            g.Settle(g.ActiveTerraform().EndMs, true);
            Assert.Equal(desert.BodyId, g.ActiveTerraform().BodyId);
            Assert.Equal(next.Credits, g.TerraformStageCredits(1));
        }

        // ------------------------------------------------------------------ the hand-off

        [Fact]
        public void TheNextStageStartsTheMomentTheOneAheadFinishesAndCountsAsInvestedThen()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Foundry, T0 + 123));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0 + 456));
            long paid = g.State.BuildQueue[0].Credits;
            long invested = g.State.Stats.CreditsInvested;
            long end = g.ActiveMegaproject().EndMs;
            Assert.Equal(T0 + 123 + g.MegaStageMs(1), end);   // not on the tick grid

            var early = g.Settle(end - 1000, true);
            Assert.Equal(Foundry, g.ActiveMegaproject().Id);
            Assert.Single(g.State.BuildQueue);
            Assert.Equal(invested, g.State.Stats.CreditsInvested);

            // Finished on the first tick at or after its end; the queued stage starts from that end exactly.
            var report = g.Settle(end + 5000, true);
            Assert.Equal(1, g.MegaStagesDone(Foundry));
            var active = g.ActiveMegaproject();
            Assert.Equal(Ring, active.Id);
            Assert.Equal(end + g.MegaStageMs(1), active.EndMs);
            Assert.Empty(g.State.BuildQueue);
            Assert.Equal(invested + paid * Units.Credits, g.State.Stats.CreditsInvested);
            Assert.Contains("Stellar Foundry: stage 1 of 5 complete", report.Completed);
            Assert.Contains("Orbital Ring: queued stage 1 started", report.Completed);
        }

        [Fact]
        public void ALongAbsenceRunsTheWholeQueueAndSettlingInPiecesGivesTheSameState()
        {
            Colony rocky, desert;
            var one = Ready(out rocky, out desert);
            // Both lines full: a megaproject stage and three behind it, a terraforming stage and three behind it.
            Assert.Equal(Err.Ok, one.StartMegaproject(Foundry, T0));
            Assert.Equal(Err.Ok, one.QueueMegaproject(Foundry, T0));
            Assert.Equal(Err.Ok, one.QueueMegaproject(Ring, T0));
            Assert.Equal(Err.Ok, one.QueueMegaproject(Foundry, T0));
            Assert.Equal(Err.Ok, one.StartTerraform(rocky.Id, T0));
            Assert.Equal(Err.Ok, one.QueueTerraform(desert.Id, T0));
            Assert.Equal(Err.Ok, one.QueueTerraform(rocky.Id, T0));
            Assert.Equal(Err.Ok, one.QueueTerraform(rocky.Id, T0));
            var plan = one.PlanBuildQueue();
            long lastEnd = 0;
            foreach (var p in plan) lastEnd = Math.Max(lastEnd, p.EndMs);
            var hands = new List<long>();
            foreach (var p in plan) hands.Add(p.StartMs);

            string start = Dump(one.State);
            var pieces = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(start, Json));
            var onTicks = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(start, Json));
            Assert.Equal(start, Dump(pieces.State));

            // Two days away (well past the last stage), in one piece ...
            long end = T0 + 48 * Hour;
            Assert.True(lastEnd < end);
            var report = one.Settle(end, false);
            Assert.Empty(one.State.BuildQueue);
            Assert.Null(one.ActiveMegaproject());
            Assert.Null(one.ActiveTerraform());
            Assert.Equal(3, one.MegaStagesDone(Foundry));
            Assert.Equal(1, one.MegaStagesDone(Ring));
            Assert.Equal(3, one.TerraformStagesDone(rocky.BodyId));
            Assert.Equal(1, one.TerraformStagesDone(desert.BodyId));
            Assert.Equal(6, report.Completed.FindAll(l => l.Contains("queued")).Count);

            // ... in random pieces ...
            var rng = new Rng(24);
            for (long t = T0; t < end; ) { t = Math.Min(end, t + rng.Range(1, 7200) * 1000L + rng.Range(0, 999)); pieces.Settle(t, false); }
            Assert.Equal(Dump(one.State), Dump(pieces.State));

            // ... and in pieces that stop exactly on every hand-off and a tick either side of it.
            var stops = new List<long>();
            foreach (long h in hands) { stops.Add(h - 1000); stops.Add(h); stops.Add(h + 1); stops.Add(h + 1000); }
            stops.Sort();
            foreach (long t in stops) if (t > T0) onTicks.Settle(t, false);
            onTicks.Settle(end, false);
            Assert.Equal(Dump(one.State), Dump(onTicks.State));
        }

        [Fact]
        public void AHandOffOnTheTickAWeekEndsGivesTheSameStateInOnePieceOrMany()
        {
            Colony rocky, desert;
            var one = Ready(out rocky, out desert);
            long weekEnd = one.CurrentEvent().EndMs;
            // A stage that ends exactly when the week does, with another queued behind it.
            long stageMs = one.MegaStageMs(1);
            long startAt = weekEnd - stageMs;
            one.Settle(startAt, true);
            Assert.Equal(Err.Ok, one.StartMegaproject(Trade, startAt));
            Assert.Equal(Err.Ok, one.QueueMegaproject(Trade, startAt));
            Assert.Equal(weekEnd, one.ActiveMegaproject().EndMs);
            long paid = one.State.BuildQueue[0].Credits;
            long invested = one.State.Stats.CreditsInvested;
            var many = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(one.State), Json));

            long end = weekEnd + 2 * Hour;   // the second stage takes 3 hours
            one.Settle(end, false);
            many.Settle(weekEnd - 1000, false);
            many.Settle(weekEnd, false);
            many.Settle(weekEnd + 1000, false);
            many.Settle(end, false);
            Assert.Equal(Dump(one.State), Dump(many.State));
            // The queued stage started on that tick and counted then, once.
            Assert.Equal(Trade, one.ActiveMegaproject().Id);
            Assert.Equal(weekEnd + one.MegaStageMs(2), one.ActiveMegaproject().EndMs);
            Assert.Equal(invested + paid * Units.Credits, one.State.Stats.CreditsInvested);
            Assert.True(one.CurrentEvent().StartMs >= weekEnd);
        }

        // ------------------------------------------------------------------ cancelling

        [Fact]
        public void CancellingGivesEverythingBackAndRepricesTheStagesBehind()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            var start = Balances(g);
            long invested = g.State.Stats.CreditsInvested, earned = g.CreditsEarnedTotal();
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));   // stage 2
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));   // stage 3
            var first = g.State.BuildQueue[0];
            var second = g.State.BuildQueue[1];
            Assert.Equal(g.MegaStageCredits(3), second.Credits);

            // Cancel stage 2: the item behind becomes stage 2 and its price falls to stage 2's.
            Assert.Equal(Err.Ok, g.CancelQueuedBuild(first.Id, T0));
            Assert.Single(g.State.BuildQueue);
            Assert.Equal(g.MegaStageCredits(2), second.Credits);
            Assert.Equal(g.MegaStageAlloy(2), second.Alloy);
            Assert.Equal(g.MegaStageData(2), second.Data);
            Assert.Equal(2, g.PlanBuildQueue()[0].Stage);
            var now = Balances(g);
            Assert.Equal(start[0] - second.Credits * Units.Credits, now[0]);
            Assert.Equal(start[1] - second.Alloy * Units.Alloy, now[1]);
            Assert.Equal(start[2] - second.Data * Units.Data, now[2]);
            var refund = g.LastQueueRefund;
            Assert.Equal((first.Credits + g.MegaStageCredits(3) - g.MegaStageCredits(2)) * Units.Credits, refund.Credits);
            Assert.Equal(0, refund.AlloySold);
            // A refund is not income, a reward or an investment.
            Assert.Equal(invested, g.State.Stats.CreditsInvested);
            Assert.Equal(earned, g.CreditsEarnedTotal());

            // Cancel the last: back to where it started; a cancelled or started item cannot be cancelled again.
            Assert.Equal(Err.Ok, g.CancelQueuedBuild(second.Id, T0));
            Assert.Equal(start, Balances(g));
            Assert.Equal(Err.UnknownTarget, g.CancelQueuedBuild(second.Id, T0));
        }

        [Fact]
        public void CancellingAProjectsLastStageMakesTheNextProjectCheaperAgain()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            g.State.Megaprojects.Add(new MegaprojectState { Id = Ring, Stages = 3 });
            g.State.Station.Alloy = 20_000L * Units.Alloy;          // stages 4 and 5 take more than the station holds
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));    // stage 4
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));    // stage 5: completes the Ring
            Assert.Equal(Err.Ok, g.QueueMegaproject(Trade, T0));   // priced with the Ring complete
            var trade = g.State.BuildQueue[1];
            Assert.Equal(g.Config.MegaStageCredits(1) * 1250 / 1000, trade.Credits);
            g.State.Station.Alloy = 0;                              // room for the refunded alloy
            long credits = g.State.Credits;

            Assert.Equal(Err.Ok, g.CancelQueuedBuild(g.State.BuildQueue[0].Id, T0));
            Assert.Equal(g.Config.MegaStageCredits(1), trade.Credits);
            Assert.Equal(g.Config.MegaStageData(1), trade.Data);
            long back = g.Config.MegaStageCredits(5) + g.Config.MegaStageCredits(1) * 250 / 1000;
            Assert.Equal(credits + back * Units.Credits, g.State.Credits);

            // And it still costs what a Start would charge when it begins.
            g.Settle(g.ActiveMegaproject().EndMs, true);
            Assert.Equal(Trade, g.ActiveMegaproject().Id);
            Assert.Equal(trade.Credits, g.MegaStageCredits(1));
        }

        [Fact]
        public void AlloyTheStationCannotHoldIsSoldOnCancel()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));
            var item = g.State.BuildQueue[0];
            long cap = g.StationCap(Res.Alloy, g.StationLevel());
            g.State.Station.Alloy = cap - 100 * Units.Alloy;   // room for 100
            long credits = g.State.Credits, income = g.State.Stats.CreditsIncome, rewarded = g.State.Stats.CreditsRewarded;
            Assert.Equal(Err.Ok, g.CancelQueuedBuild(item.Id, T0));
            Assert.Equal(cap, g.State.Station.Alloy);
            long sold = (item.Alloy - 100) * Units.Alloy;
            var refund = g.LastQueueRefund;
            Assert.Equal(100 * Units.Alloy, refund.AlloyKept);
            Assert.Equal(sold, refund.AlloySold);
            Assert.Equal(sold * g.MarketPrice(Res.Alloy), refund.SaleCredits);
            Assert.Equal(credits + item.Credits * Units.Credits + refund.SaleCredits, g.State.Credits);
            Assert.Equal(income, g.State.Stats.CreditsIncome);
            Assert.Equal(rewarded, g.State.Stats.CreditsRewarded);
        }

        [Fact]
        public void QueueingAndCancellingNeverMovesColonyDevelopmentProgress()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            long invested = g.State.Stats.CreditsInvested;
            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));
                Assert.Equal(invested, g.State.Stats.CreditsInvested);
                Assert.Equal(Err.Ok, g.CancelQueuedBuild(g.State.BuildQueue[0].Id, T0));
                Assert.Equal(invested, g.State.Stats.CreditsInvested);
            }
        }

        // ------------------------------------------------------------------ saves

        [Fact]
        public void TheQueueSurvivesASaveAndAnOlderSaveLoadsWithNone()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Trade, T0));
            Assert.Equal(Err.Ok, g.StartTerraform(rocky.Id, T0));
            Assert.Equal(Err.Ok, g.QueueTerraform(desert.Id, T0));
            var copy = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
            Assert.Equal(Dump(g.State), Dump(copy.State));
            Assert.Equal(2, copy.State.BuildQueue.Count);
            Assert.Equal(BuildKind.Terraform, copy.State.BuildQueue[1].Kind);
            long end = T0 + 20 * Hour;
            g.Settle(end, false);
            copy.Settle(end, false);
            Assert.Equal(Dump(g.State), Dump(copy.State));

            var old = JsonSerializer.Deserialize<GameState>(Dump(g.State), Json);
            old.BuildQueue = null;   // as a save from before v0.24.0 reads
            var loaded = Game.FromState(GameConfig.CreateDefault(), old);
            Assert.NotNull(loaded.State.BuildQueue);
            Assert.Empty(loaded.State.BuildQueue);
            // 15 since v0.30.0 (Transients and Overdrive), 16 since v0.31.0 (Climb past 10): an older save
            // records the rules that now apply. (This state was written under rules 16 by this build, so
            // it has no Refit due and records them at once.)
            Assert.False(loaded.RefitDue);
            Assert.Equal(16, loaded.State.RulesVersion);
        }

        [Fact]
        public void AnItemARulesChangeMadeImpossibleIsRefundedOnLoad()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Trade, T0));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));
            var state = JsonSerializer.Deserialize<GameState>(Dump(g.State), Json);
            var trade = state.BuildQueue[0];
            long credits = state.Credits, data = state.ResearchData;
            var config = GameConfig.CreateDefault();
            config.Megaprojects.RemoveAll(d => d.Id == Trade);
            var loaded = Game.FromState(config, state);
            Assert.Single(loaded.State.BuildQueue);
            Assert.Equal(Ring, loaded.State.BuildQueue[0].Target);
            Assert.Equal(credits + trade.Credits * Units.Credits, loaded.State.Credits);
            Assert.Equal(data + trade.Data * Units.Data, loaded.State.ResearchData);
            // Loading again changes nothing more.
            string once = Dump(loaded.State);
            Assert.Equal(once, Dump(Game.FromState(config, JsonSerializer.Deserialize<GameState>(once, Json)).State));
        }

        // ------------------------------------------------------------------ the HUD's signature

        [Fact]
        public void TheJobSignatureChangesWhenASettlementFinishesAJob()
        {
            Colony rocky, desert;
            var g = Ready(out rocky, out desert);
            Assert.Equal(Err.Ok, g.StartMegaproject(Ring, T0));
            Assert.Equal(Err.Ok, g.QueueMegaproject(Ring, T0));
            long end = g.ActiveMegaproject().EndMs;
            g.Settle(end - 5000, true);
            long sig = g.JobSignature();
            g.Settle(end - 2000, true);
            Assert.Equal(sig, g.JobSignature());   // income alone does not change it
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Ore, 2000, end + 1000));   // the command's settle finishes the stage
            Assert.NotEqual(sig, g.JobSignature());
            Assert.Equal(1, g.MegaStagesDone(Ring));
        }
    }
}
