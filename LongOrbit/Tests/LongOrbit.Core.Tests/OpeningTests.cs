using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>Helpers shared by the v0.29.0 tests (OpeningTests, BreakpointTests, BuyTests, SaveMigrationTests).</summary>
    internal static class V029
    {
        public const long T0 = 1_800_000_000_000;
        public static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        public static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        public static Game Clone(Game g) { return Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json)); }

        public static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        public static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(bodyId).Id, now));
            return now;
        }

        public static Ship Hauler(Game g)
        {
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) return s;
            return null;
        }

        /// <summary>
        /// Plays a new game through the rules to Power Up: the first (quick) survey, an outpost on
        /// the rocky home world, a Generator and an Extractor ordered at the returned time. Nothing
        /// is launched. <paramref name="extractorEnd"/> is when the Extractor finishes.
        /// </summary>
        public static Game ToPowerUp(GameConfig config, out long now, out Colony colony, out long extractorEnd, long seed = 12345)
        {
            var g = Game.NewGame(config ?? GameConfig.CreateDefault(), seed, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            now = Survey(g, rocky, T0);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            colony = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now));
            extractorEnd = g.FindFacility(colony, 1).UpgradeEndMs;
            return g;
        }
    }

    /// <summary>
    /// The opening that grabs (v0.29.0, Game.Opening.cs): the quick first survey, the first launch
    /// of the starting hauler and the Autopilot that launches it when the player does not, which
    /// runs as a settlement job so a player who leaves early still earns while away.
    /// </summary>
    public class OpeningTests
    {
        private const long T0 = V029.T0;

        // ------------------------------------------------------------------ the interface

        /// <summary>
        /// The v0.29.0 interface the HUD part builds against: every member with its exact types, so a
        /// rename or a changed signature fails to compile here before it breaks the client.
        /// </summary>
        [Fact]
        public void TheV029InterfaceKeepsItsSignatures()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 1, T0);
            Func<GameState, bool> migrate = SaveMigration.Migrate;
            Assert.Equal(4, SaveMigration.CurrentVersion);   // 3 since v0.30.0 (Transients and Overdrive), 4 since v0.31.0 (Climb past 10)
            Assert.Equal(0, Game.BuyMax);
            Func<int, int, int, Game.BuyQuote> quoteFacility = g.QuoteFacilityUpgrade;
            Func<int, int, int, long, Err> upgradeLevels = g.UpgradeLevels;
            Func<int, int, Game.BuyQuote> quoteHauler = g.QuoteHaulerUpgrade;
            Func<int, int, long, Err> upgradeHaulerLevels = g.UpgradeHaulerLevels;
            Func<Ship> launchable = g.LaunchableHauler;
            Func<long, Err> launch = g.LaunchFirstHauler;
            long autopilotAt = g.AutopilotAtMs;
            Func<FacilityType, int, bool> isBreakpoint = g.IsFacilityBreakpoint;
            Func<FacilityType, int, int> nextBreakpoint = g.NextFacilityBreakpoint;
            Func<int, bool> isHaulerBreakpoint = g.IsHaulerBreakpoint;
            Func<int, int> nextHaulerBreakpoint = g.NextHaulerBreakpoint;
            Func<int, Res, int> routeCargo = g.RouteCargoPermille;
            Func<long> sales = g.SalesPerTick;
            Func<FacilityType, int, string> breakpointName = Strings.BreakpointName;
            Func<int, string> haulerBreakpointName = Strings.HaulerBreakpointName;

            var q = new Game.BuyQuote { Levels = 1, TargetLevel = 2, Credits = 3L, Alloy = 4L, Ms = 5L, Affordable = true };
            Assert.True(q.Affordable && q.Levels + q.TargetLevel == 3 && q.Credits + q.Alloy + q.Ms == 12);
            bool pending = g.State.LaunchPending;
            long at = g.State.AutopilotAtMs;
            int queued = new Facility().QueuedLevels;
            var c = g.Config;
            int first = c.FirstSurveySeconds, delay = c.AutopilotDelaySeconds, permille = c.BreakpointPermille;
            int[] facilityBreakpoints = c.FacilityBreakpoints, haulerBreakpoints = c.HaulerBreakpoints;
            // v0.31.0 (on purpose): the ladder adds 15, 20 and 25, and the hauler's 12 (Titan Hull).
            Assert.Equal(new[] { 5, 10, 15, 20, 25 }, facilityBreakpoints);
            Assert.Equal(new[] { 4, 8, 12 }, haulerBreakpoints);
            Assert.Equal(12, c.HaulerMaxLevel);
            Assert.Equal(5, first);
            Assert.Equal(30, delay);
            Assert.Equal(2000, permille);
            Assert.Equal(170, c.GrowthAfterFirstBreakpointPermille);   // the v0.29.0 tuning (BALANCE.md)
            Assert.True(c.RulesVersion >= 14, "rules version " + c.RulesVersion);   // 14 in v0.29.0; later releases raise it
            Assert.True(pending);
            Assert.Equal(0, at + autopilotAt + queued);
            Assert.NotNull(migrate); Assert.NotNull(quoteFacility); Assert.NotNull(upgradeLevels); Assert.NotNull(quoteHauler);
            Assert.NotNull(upgradeHaulerLevels); Assert.NotNull(launchable); Assert.NotNull(launch); Assert.NotNull(isBreakpoint);
            Assert.NotNull(nextBreakpoint); Assert.NotNull(isHaulerBreakpoint); Assert.NotNull(nextHaulerBreakpoint);
            Assert.NotNull(routeCargo); Assert.NotNull(sales); Assert.NotNull(breakpointName); Assert.NotNull(haulerBreakpointName);
        }

        /// <summary>
        /// The v0.31.0 interface the HUD, pacing and world parts build against: every member with its
        /// exact types, so a rename or a changed signature fails to compile here first.
        /// </summary>
        [Fact]
        public void TheV031InterfaceKeepsItsSignatures()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 1, T0);
            var c = g.Config;
            Func<int, bool> isLadderBreakpoint = c.IsLadderBreakpoint;
            Func<FacilityDef, int, long> preLadder = GameConfig.PreLadderCostCredits;
            Func<int, int> stationSale = g.StationSalePermille;
            Func<int, long> saleNow = g.SalePermilleNow;
            Func<int> sinkPrice = g.SinkPricePermille;
            Func<GameConfig, int, int> eraOf = Game.StationEra;
            Func<int> era = g.StationEra;
            Func<int> eraPending = g.EraPending;
            Action<int> markEra = g.MarkEraShown;
            Func<FacilityType, int, bool> ladderSeen = g.LadderSeen;
            Action<FacilityType, int> markLadder = g.MarkLadderSeen;
            Func<int> nextSale = g.NextStationSaleLevel;
            Func<int, int, Game.Ladder> facilityLadder = g.FacilityLadder;
            Func<int, Game.Ladder> haulerLadder = g.HaulerLadder;
            Func<int, int, int, int> powerAfter = g.PowerAfterPermille;
            Func<int, bool> powerShort = g.PowerShortAfterPaid;
            Func<Game.ClimbQuote> quoteClimb = g.QuoteClimbAll;
            Func<long, Err> climb = g.ClimbAll;
            Func<long, int> ramp = g.RewardRampPermille;
            Func<long> basis = g.RewardBasisPerHour;
            Func<int, long> milestoneCredits = g.MilestoneRewardCredits;
            Func<int, int> milestoneMinutes = g.MilestoneRewardMinutes;
            Func<int> ready = g.CommissionsReady;
            Func<long, long, long> satAdd = Game.SatAdd;
            Func<int> deepest = g.DeepestSector;
            Func<long> depth = g.SectorDepthPermilleNow;
            Func<MultiplierSource, int> multiplier = g.MultiplierNowPermille;
            Func<bool> open = g.ExpansionsOpen;
            Func<long> expansionCredits = g.ExpansionCredits;
            Func<long> expansionNow = g.ExpansionPermilleNow;
            Func<long, Err> expand = g.StartExpansion;
            Func<RefitReport> refit = g.CompleteRefit;
            Func<string> cheaper = g.RefitCheaperLine;
            bool due = g.RefitDue;
            Func<FacilityType, int, string> effect = Strings.BreakpointEffect;
            Func<string, int, string> shortName = Strings.ShortName;
            Func<int, string> eraName = Strings.EraName;

            var ladder = new Game.Ladder { Level = 1, Paid = 2, MaxLevel = 3, NextBreakpoint = 4, BreakpointsReached = 5, BreakpointsTotal = 6, SegmentGainPercent = 7, NextName = "x" };
            var quote = new Game.ClimbQuote { Tiers = 1, Credits = 2, Alloy = 3 };
            var report = new RefitReport();
            Assert.Equal(10, report.FacilityCapBefore);
            Assert.Equal(25, report.FacilityCapAfter);
            Assert.Equal(8, report.HaulerCapBefore);
            Assert.Equal(12, report.HaulerCapAfter);
            Assert.Equal(10, report.StationCapBefore);
            Assert.Equal(15, report.StationCapAfter);
            var notice = new BreakpointNotice { ColonyId = -1, Slot = 3, Type = FacilityType.None, Level = 12 };
            var terms = new CommissionTerms { Index = 16, Target = 1, Reward = 2, Data = 3 };
            var term = new MilestoneTerm { Id = Milestones.SummitId, Credits = 4 };
            var s = g.State;
            Assert.Empty(s.CommissionBoard);
            Assert.Equal(4, s.CommissionKindRate.Length);
            Assert.Empty(s.MilestoneTerms);
            Assert.Equal(1, s.EraShown);
            Assert.Equal(0, s.ExpansionsDone + s.ExpansionEndMs + s.LadderSeenMask);
            Assert.Empty(new SettleReport().LadderBreakpoints);
            Assert.Equal(16, GameConfig.LadderRulesVersion);
            Assert.Equal(16, c.RulesVersion);
            Assert.Equal(4, SaveMigration.CurrentVersion);
            Assert.Equal(new[] { 45, 46, 47 }, new[] { Milestones.SummitId, Milestones.ZenithId, Milestones.ApexId });
            Assert.Equal(17, (int)MultiplierSource.CharterMarks);
            Assert.Equal(18, (int)MultiplierSource.SectorDepth);
            Assert.False(due);
            Assert.True(ladder.Level + ladder.Paid + ladder.SegmentGainPercent > 0 && quote.Tiers + notice.Level + terms.Index + term.Id > 0);
            Assert.NotNull(isLadderBreakpoint); Assert.NotNull(preLadder); Assert.NotNull(stationSale); Assert.NotNull(saleNow); Assert.NotNull(sinkPrice);
            Assert.NotNull(eraOf); Assert.NotNull(era); Assert.NotNull(eraPending); Assert.NotNull(markEra); Assert.NotNull(ladderSeen); Assert.NotNull(markLadder);
            Assert.NotNull(nextSale); Assert.NotNull(facilityLadder); Assert.NotNull(haulerLadder); Assert.NotNull(powerAfter); Assert.NotNull(powerShort);
            Assert.NotNull(quoteClimb); Assert.NotNull(climb); Assert.NotNull(ramp); Assert.NotNull(basis); Assert.NotNull(milestoneCredits);
            Assert.NotNull(milestoneMinutes); Assert.NotNull(ready); Assert.NotNull(satAdd); Assert.NotNull(deepest); Assert.NotNull(depth);
            Assert.NotNull(multiplier); Assert.NotNull(open); Assert.NotNull(expansionCredits); Assert.NotNull(expansionNow); Assert.NotNull(expand);
            Assert.NotNull(refit); Assert.NotNull(cheaper); Assert.NotNull(effect); Assert.NotNull(shortName); Assert.NotNull(eraName);
        }

        /// <summary>Every string key of v0.29.0 that the HUD part uses resolves in English.</summary>
        [Fact]
        public void EveryOpeningKeyHasEnglishText()
        {
            var keys = new List<string>
            {
                "hud.buy.x1", "hud.buy.next", "hud.buy.max", "hud.buy.selected", "hud.buy.upgrade_one", "hud.buy.upgrade_levels",
                "hud.buy.upgrade_breakpoint", "hud.buy.gain", "hud.buy.queued", "hud.slot.level_gain",
                "hud.breakpoint.next", "hud.breakpoint.next_cost", "hud.breakpoint.route_bonus", "hud.breakpoint.hauler_reached",
                "hud.launch.waiting", "hud.launch.hold", "hud.launch.keep_holding", "hud.launch.tap", "hud.launch.autopilot_in", "hud.launch.done",
                "hud.survey.first_quick", "guide.launch.open_fleet", "guide.launch.hold", "guide.breakpoint.extractor", "guide.breakpoint.extractor_one",
                "guide.breakpoint.save", "guide.breakpoint.label", "next.goal.launch", "next.goal.breakpoint", "job.autopilot_launched",
                "hud.rules_note.title", "hud.rules_note.text", "hud.rules_note.ok",
                "breakpoint.hauler.4.name", "breakpoint.hauler.8.name", "breakpoint.effect.hauler",
            };
            foreach (var type in new[] { "generator", "extractor", "refinery", "laboratory", "harvester" })
            {
                foreach (int level in new[] { 5, 10 }) keys.Add("breakpoint." + type + "." + level + ".name");
                keys.Add("breakpoint.effect." + type);
                keys.Add("job.breakpoint." + type);
            }
            foreach (string key in keys)
            {
                Assert.True(Strings.English.Has(key), key + " is missing");
                Assert.False(StringTable.IsMissing(Strings.English.F(key, "a", "b", "c", "d", "e")), key);
            }
            Assert.Equal("Twin Drills", Strings.BreakpointName(FacilityType.Extractor, 5));
            Assert.Equal("Deep Bore", Strings.BreakpointName(FacilityType.Extractor, 10));
            Assert.Equal("Upgrade to Lv 7 (+3)", Strings.F("hud.buy.upgrade_levels", 7, 3));
            Assert.Equal("Upgrade to Lv 2", Strings.F("hud.buy.upgrade_one", 2));
            Assert.Equal("Upgrade to Lv 5: Twin Drills", Strings.F("hud.buy.upgrade_breakpoint", 5, Strings.BreakpointName(FacilityType.Extractor, 5)));
            Assert.Equal("Upgrade to Lv 6, +2%", Strings.F("hud.buy.gain", Strings.F("hud.buy.upgrade_one", 6), 2));
            Assert.Equal("Next: Twin Drills at Lv 5 (x2 ore, x2 ore cargo), 3 levels for 610 cr",
                         Strings.F("hud.breakpoint.next_cost", "Twin Drills", 5, Strings.BreakpointEffect(FacilityType.Extractor), 3, Strings.F("hud.cost.credits", 610)));
            Assert.Equal("Next: Twin Holds at Lv 4 (x2 cargo)", Strings.F("hud.breakpoint.next", Strings.HaulerBreakpointName(4), 4, Strings.HaulerBreakpointEffect()));
            Assert.Equal("x4 cargo from Kepra", Strings.F("hud.breakpoint.route_bonus", 4, "Kepra"));
            // An Extractor's breakpoint doubles ore cargo only, a Refinery's alloy cargo only (RouteCargoPermille).
            Assert.Contains("ore cargo", Strings.BreakpointEffect(FacilityType.Extractor));
            Assert.Contains("alloy cargo", Strings.BreakpointEffect(FacilityType.Refinery));
            Assert.Equal("Twin Drills! The Extractor on Kepra digs x2 ore, and its haulers carry x2", Strings.BreakpointReached(FacilityType.Extractor, 5, "Kepra"));
            // The Autopilot launching because nobody did is told plainly; warmth is for the player's own launch.
            Assert.Equal("Autopilot launched your hauler from Kepra.", Strings.F("job.autopilot_launched", "Kepra"));
            Assert.DoesNotContain("!", Strings.F("job.autopilot_launched", "Kepra"));
            // Supply Line's goal reads true however the hauler leaves (a launch, the Autopilot or an
            // older save's route editor); the progress rule is unchanged.
            Assert.Equal("Send your hauler out and deliver 100 ore to the station.", Strings.ContractGoal(GameConfig.CreateDefault().Contracts[3]));
        }

        // ------------------------------------------------------------------ the first survey

        [Fact]
        public void TheFirstHomeSurveyIsQuickAndOnlyTheFirst()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int a = g.State.Systems[0].Bodies[0].Id, b = g.State.Systems[0].Bodies[1].Id;
            Assert.Equal(5, g.SurveySeconds(a));
            Assert.Equal(60, g.SurveySeconds(WorldGenerator.BodyId(1, 1)));   // only home worlds
            long now = V029.Survey(g, a, T0);
            Assert.Equal(T0 + 6000, now);
            Assert.Equal(20, g.SurveySeconds(b));

            var off = GameConfig.CreateDefault();
            off.FirstSurveySeconds = 0;
            Assert.Equal(20, Game.NewGame(off, 12345, T0).SurveySeconds(a));
        }

        // ------------------------------------------------------------------ the first launch

        [Fact]
        public void ANewGameWaitsForItsFirstLaunchAndTheLaunchStartsTheSupplyLine()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            Assert.Equal(SaveMigration.CurrentVersion, g.State.SaveVersion);
            Assert.True(g.State.LaunchPending);
            Assert.Null(g.LaunchableHauler());   // no finished Extractor yet
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.Equal(Err.NothingToDo, g.LaunchFirstHauler(now));

            now = extractorEnd + 2000;
            var report = g.Settle(now, true);
            Assert.Equal(extractorEnd + 30_000, g.AutopilotAtMs);
            Assert.Equal(g.AutopilotAtMs, g.State.AutopilotAtMs);
            Assert.Same(V029.Hauler(g), g.LaunchableHauler());
            Assert.DoesNotContain(report.Completed, l => l.StartsWith("Autopilot", StringComparison.Ordinal));

            long signature = g.JobSignature();
            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            Assert.NotEqual(signature, g.JobSignature());
            var route = g.FindRouteByShip(V029.Hauler(g).Id);
            Assert.Equal(colony.Id, route.FromLoc);
            Assert.Equal(0, route.ToLoc);
            Assert.Equal(Res.Ore, route.Resource);
            Assert.Equal(now, route.StartedMs);
            Assert.False(g.State.LaunchPending);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.Null(g.LaunchableHauler());
            Assert.Equal(Err.NothingToDo, g.LaunchFirstHauler(now));

            // The launch is the Supply Line: ore reaches the station and is sold, and the contract is done.
            g.Settle(now + 3 * 60_000, true);
            Assert.True(g.State.Stats.OreDelivered > 0);
            Assert.True(g.SalesPerTick() > 0);
            Assert.Equal(Err.Ok, g.ClaimContract(now + 3 * 60_000));   // Power Up
            Assert.Equal(3, g.State.ContractIndex);
            Assert.True(g.ContractReady());                            // Supply Line: 100 ore delivered
        }

        [Fact]
        public void TheAutopilotLaunchesAHaulerNobodyLaunchedEvenWhileThePlayerIsAway()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            long credits = g.State.Credits;
            // The player closes the app right after ordering the buildings and is away for two hours.
            var report = g.Settle(now + 2 * 3600_000L, false);
            Assert.Contains(Strings.F("job.autopilot_launched", g.BodyName(colony.BodyId)), report.Completed);
            var route = g.FindRouteByShip(V029.Hauler(g).Id);
            Assert.NotNull(route);
            Assert.Equal(colony.Id, route.FromLoc);
            Assert.Equal(extractorEnd + 30_000, route.StartedMs);
            Assert.False(g.State.LaunchPending);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.True(report.OreDelivered > 0);
            Assert.True(report.CreditsEarned > 0);
            Assert.True(g.State.Credits > credits);
        }

        [Fact]
        public void AnyRouteEndsTheWaitAndTheAutopilotNeverFiresAfterIt()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.True(g.AutopilotAtMs > 0);
            // The route editor (AssignRoute) is still a valid launch.
            Assert.Equal(Err.Ok, g.AssignRoute(V029.Hauler(g).Id, colony.Id, 0, Res.Ore, now));
            Assert.False(g.State.LaunchPending);
            Assert.Equal(0, g.AutopilotAtMs);
            int routes = g.State.Routes.Count, nextId = g.State.NextId;
            var report = g.Settle(now + 600_000, true);
            Assert.Equal(routes, g.State.Routes.Count);
            Assert.Equal(nextId, g.State.NextId);
            Assert.DoesNotContain(report.Completed, l => l.StartsWith("Autopilot", StringComparison.Ordinal));
        }

        [Fact]
        public void TheAutopilotEndsTheWaitEvenWhenThereIsNothingLeftToLaunch()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.True(g.AutopilotAtMs > 0);
            Assert.Equal(Err.Ok, g.Demolish(colony.Id, 1, now));   // the Extractor is gone
            Assert.Null(g.LaunchableHauler());
            var report = g.Settle(now + 600_000, true);
            Assert.Empty(g.State.Routes);
            Assert.False(g.State.LaunchPending);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.DoesNotContain(report.Completed, l => l.StartsWith("Autopilot", StringComparison.Ordinal));
            // A new Extractor does not start a second countdown: the wait is over.
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now + 600_000));
            g.Settle(now + 700_000, true);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.Empty(g.State.Routes);
        }

        [Fact]
        public void WithTheAutopilotOffNothingWaits()
        {
            var config = GameConfig.CreateDefault();
            config.AutopilotDelaySeconds = 0;
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(config, out now, out colony, out extractorEnd);
            Assert.False(g.State.LaunchPending);
            g.Settle(extractorEnd + 3600_000L, true);
            Assert.Equal(0, g.AutopilotAtMs);
            Assert.Null(g.LaunchableHauler());
            Assert.Empty(g.State.Routes);
        }

        /// <summary>
        /// One settlement over the whole opening equals many small ones: the Autopilot, levels bought
        /// ahead finishing one after another and a breakpoint all land on the same ticks.
        /// </summary>
        [Fact]
        public void SettlingOnceOrInPiecesGivesTheSameOpening()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            g.State.Credits += 20_000L * Units.Credits;
            g.State.Station.Alloy += 1000L * Units.Alloy;
            // Four Extractor levels paid ahead (to Twin Drills at level 5), queued behind its construction.
            Assert.Equal(Err.Ok, g.UpgradeLevels(colony.Id, 1, 4, now));
            Assert.Equal(4, g.FindFacility(colony, 1).QueuedLevels);
            var whole = g;
            var pieces = V029.Clone(g);
            Assert.Equal(V029.Dump(whole.State), V029.Dump(pieces.State));

            long end = now + 3 * 3600_000L + 4321;
            var report = whole.Settle(end, false);
            var rng = new Rng(29);
            long t = now;
            var lines = new List<string>();
            while (t < end)
            {
                t = Math.Min(end, t + rng.Range(1, 40_000));
                lines.AddRange(pieces.Settle(t, false).Completed);
            }
            Assert.Equal(V029.Dump(whole.State), V029.Dump(pieces.State));
            Assert.Equal(5, whole.FindFacility(colony, 1).Level);
            Assert.False(whole.State.LaunchPending);
            Assert.Single(whole.State.Routes);
            Assert.Contains(report.Completed, l => l.StartsWith("Autopilot", StringComparison.Ordinal));
            Assert.Contains(report.Completed, l => l.StartsWith("Twin Drills", StringComparison.Ordinal));
            Assert.Equal(report.Completed.Count, lines.Count);
        }
    }
}
