using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests
{
    public class GalaxyTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };
        private readonly ITestOutputHelper _out;

        public GalaxyTests(ITestOutputHelper output) { _out = output; }

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game Clone(Game g)
        {
            var copy = JsonSerializer.Deserialize<GameState>(Dump(g.State), Json);
            return Game.FromState(g.Config, copy);
        }

        private static string Signature(GalaxyMap m)
        {
            var sb = new StringBuilder();
            sb.Append('v').Append(m.Version);
            foreach (var s in m.Stars)
                sb.Append('|').Append(s.Index).Append(':').Append(s.Name).Append(':').Append(s.StarKind)
                  .Append(':').Append(s.X).Append(',').Append(s.Z).Append(',').Append(s.Y);
            sb.Append('#');
            foreach (var l in m.Lanes) sb.Append(l[0]).Append('-').Append(l[1]).Append(' ');
            return sb.ToString().TrimEnd();
        }

        /// <summary>A fresh game with the Jump Drive already researched and money to spend.</summary>
        private static Game JumpReadyGame(long seed, out long now)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            now = T0;
            g.FindResearch(GameConfig.ResearchJumpDrive).Status = ResearchStatus.Done;
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            g.Settle(now, true);
            return g;
        }

        /// <summary>Jumps to a system through public commands and returns the time afterwards.</summary>
        private static long OpenSystem(Game g, int system, long now)
        {
            Assert.Equal(Err.Ok, g.StartJump(system, now));
            var m = g.FindMissionForSystem(system);
            now = m.EndMs + 1000;
            g.Settle(now, true);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            return now;
        }

        // ------------------------------------------------------------------ generation

        [Fact]
        public void SameSeedAlwaysGivesTheSameSector()
        {
            for (int seed = 0; seed < 200; seed++)
                Assert.Equal(Signature(GalaxyGenerator.Generate(seed, 1)), Signature(GalaxyGenerator.Generate(seed, 1)));
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 200; seed++) seen.Add(Signature(GalaxyGenerator.Generate(seed, 1)));
            Assert.Equal(200, seen.Count);
        }

        [Fact]
        public void GoldenSectorIsStable()
        {
            string sig = Signature(GalaxyGenerator.Generate(12345, 1));
            _out.WriteLine(sig);
            Assert.Equal(GoldenSector, sig);
        }

        // Captured from the first verified run of galaxy version 1. A change here moves stars and
        // lanes under existing saves.
        private const string GoldenSector =
            "v1|0:Arbela:0:0,0,0|1:Elvel:1:4767,-8590,135|2:Nydorar:2:-9225,-8084,1269|3:Nyris:2:-13153,5002,-493|4:Helnoxon:1:14916,2219,70|5:Arstan:1:10046,11633,-1229|6:Quavelis:2:-4566,-16469,-344|7:Quadeye:1:-15226,-11278,-479|8:Mideyar:3:18043,7587,-1046|9:Midoros:1:-12209,15312,-378|10:Helkona:2:19615,-2663,-712|11:Quadoron:3:3683,19779,1089|12:Dratheis:1:-13180,-16718,-110|13:Drakon:3:13608,16629,-884#0-1 0-2 1-4 1-6 2-3 2-7 3-9 4-8 4-10 5-8 5-11 5-13 6-12 7-12 8-10 11-13";

        [Fact]
        public void EverySectorSatisfiesTheInvariants()
        {
            long stars = 0, twoOrThree = 0, longLanes = 0, lanes = 0;
            for (int seed = 0; seed < 2000; seed++)
            {
                long s = seed * 7919L + 13;
                var map = GalaxyGenerator.Generate(s, GalaxyGenerator.CurrentVersion);
                string problem = GalaxyGenerator.Validate(map);
                Assert.True(problem == null, "seed " + s + ": " + problem);
                Assert.True(map.AreLinked(0, 1), "seed " + s + ": lane 0-1 missing");
                Assert.Equal(1, map.Hops(0, 1));
                for (int i = 0; i < map.Stars.Count; i++)
                {
                    var layout = WorldGenerator.Generate(s, i, WorldGenerator.CurrentVersion).Layout;
                    Assert.True(map.Stars[i].Name == layout.Name || map.Stars[i].Name.StartsWith(layout.Name + " "), map.Stars[i].Name);
                    Assert.Equal(layout.StarKind, map.Stars[i].StarKind);
                    int degree = map.Neighbours(i).Count;
                    stars++;
                    if (degree == 2 || degree == 3) twoOrThree++;
                }
                foreach (var l in map.Lanes)
                {
                    lanes++;
                    if (map.LaneLengthMilli(l[0], l[1]) > GalaxyGenerator.MaxLaneMilli) longLanes++;
                }
            }
            _out.WriteLine("stars with 2-3 lanes: " + (twoOrThree * 100 / stars) + "%, lanes per sector: " + (lanes / 2000.0) + ", long lanes: " + longLanes + " of " + lanes);
            Assert.True(twoOrThree * 100 / stars >= 60, "most stars should have two or three lanes");
            Assert.True(longLanes * 100 / lanes < 5, "long lanes only where needed to connect");
        }

        [Fact]
        public void ValidateRejectsBrokenMaps()
        {
            var map = GalaxyGenerator.Generate(7, 1);
            Assert.Null(GalaxyGenerator.Validate(map));

            var noHomeLane = GalaxyGenerator.Generate(7, 1);
            noHomeLane.Lanes.RemoveAll(l => l[0] == 0 && l[1] == 1);
            Assert.NotNull(GalaxyGenerator.Validate(noHomeLane));

            var self = GalaxyGenerator.Generate(7, 1);
            self.Lanes.Add(new[] { 3, 3 });
            Assert.NotNull(GalaxyGenerator.Validate(self));

            var cut = GalaxyGenerator.Generate(7, 1);
            int last = cut.Stars.Count - 1;
            cut.Lanes.RemoveAll(l => l[0] == last || l[1] == last);
            Assert.NotNull(GalaxyGenerator.Validate(cut));

            var crowded = GalaxyGenerator.Generate(7, 1);
            crowded.Stars[2].X = crowded.Stars[1].X + 10;
            crowded.Stars[2].Z = crowded.Stars[1].Z;
            Assert.NotNull(GalaxyGenerator.Validate(crowded));

            var moved = GalaxyGenerator.Generate(7, 1);
            moved.Stars[0].X = 5;
            Assert.NotNull(GalaxyGenerator.Validate(moved));
        }

        [Fact]
        public void HopsAndLaneLengthsFollowTheLanes()
        {
            var map = GalaxyGenerator.Generate(12345, 1);
            for (int i = 0; i < map.Stars.Count; i++)
            {
                Assert.Equal(0, map.Hops(i, i));
                foreach (int n in map.Neighbours(i))
                {
                    Assert.Equal(1, map.Hops(i, n));
                    Assert.True(map.AreLinked(n, i));
                    Assert.Equal(map.LaneLengthMilli(i, n), map.LaneLengthMilli(n, i));
                    Assert.True(map.LaneLengthMilli(i, n) >= GalaxyGenerator.MinSeparationMilli);
                }
            }
            Assert.Equal(-1, map.Hops(0, 99));
            int far = -1;
            for (int i = 1; i < map.Stars.Count; i++) if (!map.AreLinked(0, i)) { far = i; break; }
            Assert.True(far > 0);
            Assert.Equal(-1, map.LaneLengthMilli(0, far));
            Assert.True(map.Hops(0, far) >= 2);
        }

        [Fact]
        public void IntegerSquareRootIsExact()
        {
            Assert.Equal(0, GalaxyGenerator.ISqrt(0));
            Assert.Equal(1, GalaxyGenerator.ISqrt(3));
            Assert.Equal(2, GalaxyGenerator.ISqrt(4));
            Assert.Equal(5000, GalaxyGenerator.ISqrt(25_000_000));
            Assert.Equal(4999, GalaxyGenerator.ISqrt(24_999_999));
            Assert.Equal(3_037_000_499L, GalaxyGenerator.ISqrt(long.MaxValue));
        }

        // ------------------------------------------------------------------ jumps

        [Fact]
        public void JumpFlowOpensTheSystemOnlyWhenClaimed()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            long now = T0;
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Err reason;
            Assert.False(g.CanJumpTo(1, out reason));
            Assert.Equal(Err.PrerequisiteMissing, reason);
            Assert.Equal(Err.PrerequisiteMissing, g.StartJump(1, now));

            // The Jump Drive enables jumps but no longer opens a system by itself.
            g.State.ResearchData = 500 * Units.Data;
            foreach (int id in new[] { 2, 3, GameConfig.ResearchJumpDrive })
            {
                Assert.Equal(Err.Ok, g.StartResearch(id, now));
                now += g.Config.FindResearch(id).Seconds * 1000L;
                g.Settle(now, true);
                Assert.True(g.IsResearched(id));
            }
            Assert.Single(g.State.Systems);
            Assert.True(g.HasJumpDrive());
            Assert.True(g.CanJumpTo(1, out reason));
            Assert.Equal(Err.Ok, reason);

            long credits = g.State.Credits, alloy = g.State.Station.Alloy, data = g.State.ResearchData;
            Assert.Equal(1200, g.JumpCostCredits());
            Assert.Equal(20, g.JumpCostAlloy());
            int seconds = g.JumpSeconds(1);
            Assert.Equal(90 + 30 * (int)(g.Galaxy.LaneLengthMilli(0, 1) / 1000), seconds);
            Assert.Equal(Err.Ok, g.StartJump(1, now));
            Assert.Equal(credits - 1200 * Units.Credits, g.State.Credits);
            Assert.Equal(alloy - 20 * Units.Alloy, g.State.Station.Alloy);

            var m = g.FindMissionForSystem(1);
            Assert.NotNull(m);
            Assert.Equal(MissionKind.Jump, m.Kind);
            Assert.Equal(-1, m.TargetBodyId);
            Assert.Equal(now + seconds * 1000L, m.EndMs);
            Assert.Null(g.FindMissionForBody(-1));
            Assert.Equal(Err.Busy, g.StartJump(1, now));                 // already on its way
            Assert.Equal(Err.Busy, g.ClaimMission(m.Id, now + 1000));    // not there yet
            Assert.Equal(credits - 1200 * Units.Credits, g.State.Credits);   // charged once

            var report = g.Settle(m.EndMs + 500, true);
            Assert.Contains("Scout arrived at " + g.Galaxy.Stars[1].Name, report.Completed);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.False(g.IsSystemUnlocked(1), "the system opens when the result is claimed");

            now = m.EndMs + 1000;
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            Assert.True(g.IsSystemUnlocked(1));
            Assert.Equal(2, g.State.Systems.Count);
            Assert.Equal(1, g.State.Stats.Jumps);
            Assert.Equal(data + 30 * Units.Data, g.State.ResearchData);
            Assert.Equal(Err.UnknownTarget, g.ClaimMission(m.Id, now));
            Assert.Equal(1, g.State.Stats.Jumps);
            Assert.Equal(Err.AlreadyDone, g.StartJump(1, now));

            // The new system's worlds can now be surveyed, and the next jump costs more.
            int far = WorldGenerator.BodyId(1, 1);
            Assert.Equal(Err.Ok, g.StartSurvey(far, now));
            Assert.Equal(2400, g.JumpCostCredits());
            Assert.Equal(40, g.JumpCostAlloy());
        }

        [Fact]
        public void JumpsFollowLanesAndNeedAnIdleScout()
        {
            long now;
            var g = JumpReadyGame(12345, out now);
            var map = g.Galaxy;
            Err reason;

            int notAdjacent = -1;
            for (int i = 2; i < map.Stars.Count; i++) if (!map.AreLinked(0, i)) { notAdjacent = i; break; }
            Assert.Equal(Err.NotAllowed, g.StartJump(notAdjacent, now));
            Assert.Equal(Err.UnknownTarget, g.StartJump(map.Stars.Count, now));
            Assert.Equal(Err.UnknownTarget, g.StartJump(-1, now));
            Assert.Equal(Err.AlreadyDone, g.StartJump(0, now));
            Assert.Equal(-1, g.JumpSeconds(notAdjacent));

            // The only scout is busy surveying: no jump.
            int rocky = WorldGenerator.BodyId(0, 1);
            Assert.Equal(Err.Ok, g.StartSurvey(rocky, now));
            Assert.False(g.CanJumpTo(1, out reason));
            Assert.Equal(Err.Busy, reason);
            Assert.Equal(Err.Busy, g.StartJump(1, now));

            // A second scout can go; the survey still has its own mission.
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(Err.Ok, g.StartJump(1, now));
            Assert.NotNull(g.FindMissionForBody(rocky));
            Assert.Equal(MissionKind.Survey, g.FindMissionForBody(rocky).Kind);
            Assert.Equal(Err.Busy, g.StartJump(1, now));

            // A jump already under way counts towards the price, so the next one costs double.
            Assert.Equal(2400, g.JumpCostCredits());

            // Once system 1 is open, its neighbours become reachable.
            now = g.FindMissionForSystem(1).EndMs + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForSystem(1).Id, now));
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(rocky).Id, now));
            foreach (int n in map.Neighbours(1))
                if (!g.IsSystemUnlocked(n)) Assert.True(g.CanJumpTo(n, out reason), "neighbour " + n + ": " + reason);
        }

        [Fact]
        public void ScoutsCanBeBoughtUpToTheLimit()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            long now = T0;
            Assert.Equal(1, g.CountScouts());
            g.State.Credits = 700 * Units.Credits;
            Assert.Equal(Err.InsufficientCredits, g.BuyScout(now));
            g.State.Credits = 10_000 * Units.Credits;
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(2, g.CountScouts());
            Assert.Equal(9200 * Units.Credits, g.State.Credits);

            Assert.Equal(Err.InsufficientAlloy, g.BuyScout(now));
            g.State.Station.Alloy = 40 * Units.Alloy;
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(6800 * Units.Credits, g.State.Credits);
            Assert.Equal(0, g.State.Station.Alloy);
            Assert.Equal(3, g.CountScouts());
            Assert.Equal(Err.LimitReached, g.BuyScout(now));
            Assert.Equal(3, g.CountScouts());
        }

        [Fact]
        public void FailedJumpCommandsChangeNothing()
        {
            long now;
            var g = JumpReadyGame(12345, out now);
            now += 5000;
            g.Settle(now, true);
            string before = Dump(g.State);
            Err reason;

            int notAdjacent = -1;
            for (int i = 2; i < g.Galaxy.Stars.Count; i++) if (!g.Galaxy.AreLinked(0, i)) { notAdjacent = i; break; }
            Assert.Equal(Err.NotAllowed, g.StartJump(notAdjacent, now));
            Assert.Equal(Err.UnknownTarget, g.StartJump(99, now));
            Assert.Equal(Err.AlreadyDone, g.StartJump(0, now));
            Assert.False(g.CanJumpTo(notAdjacent, out reason));
            Assert.Equal(before, Dump(g.State));

            g.State.Credits = 100 * Units.Credits;
            string poor = Dump(g.State);
            Assert.Equal(Err.InsufficientCredits, g.StartJump(1, now));
            Assert.Equal(Err.InsufficientCredits, g.BuyScout(now));
            Assert.Equal(poor, Dump(g.State));

            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 5 * Units.Alloy;
            string noAlloy = Dump(g.State);
            Assert.Equal(Err.InsufficientAlloy, g.StartJump(1, now));
            Assert.Equal(noAlloy, Dump(g.State));

            // Busy: the target already has a scout on its way, then no scout is left idle.
            g.State.Station.Alloy = 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.StartJump(1, now));
            string flying = Dump(g.State);
            Assert.Equal(Err.Busy, g.StartJump(1, now));
            int other = -1;
            foreach (int n in g.Galaxy.Neighbours(0)) if (n != 1) { other = n; break; }
            if (other > 0) Assert.Equal(Err.Busy, g.StartJump(other, now));
            Assert.Equal(Err.Busy, g.StartSurvey(WorldGenerator.BodyId(0, 1), now));
            Assert.Equal(flying, Dump(g.State));

            var locked = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            locked.State.Credits = 100_000 * Units.Credits;
            string fresh = Dump(locked.State);
            Assert.Equal(Err.PrerequisiteMissing, locked.StartJump(1, T0));
            Assert.Equal(fresh, Dump(locked.State));
        }

        [Fact]
        public void RoutesBetweenSystemsCostOneLegPerLane()
        {
            long now;
            var g = JumpReadyGame(12345, out now);
            var map = g.Galaxy;
            // Open a path to a system two lanes from home.
            int target = -1, via = -1;
            for (int i = 2; i < map.Stars.Count && target < 0; i++)
            {
                if (map.Hops(0, i) != 2) continue;
                foreach (int n in map.Neighbours(i)) if (map.AreLinked(0, n)) { target = i; via = n; break; }
            }
            Assert.True(target > 0);
            now = OpenSystem(g, via, now);
            now = OpenSystem(g, target, now);

            // A colony there: survey a colonizable world and settle it.
            int body = -1;
            var gen = g.GetSystem(target);
            for (int i = 0; i < gen.Traits.Count; i++) if (gen.Traits[i].Colonizable) { body = gen.Layout.Bodies[i].Id; break; }
            Assert.Equal(Err.Ok, g.StartSurvey(body, now));
            now += g.SurveySeconds(body) * 1000L + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(body).Id, now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(body, now));
            int colony = g.FindColonyOnBody(body).Id;
            Assert.Equal(1, g.CountColoniesAbroad());

            int slot = WorldGenerator.SlotOf(body);
            Assert.Equal(60 + 15 * slot + 180 * 2, g.TravelSeconds(colony, 0));
            Assert.Equal(g.TravelSeconds(colony, 0), g.TravelSeconds(0, colony));
        }

        [Fact]
        public void SettlementWithJumpsInFlightIsDeterministic()
        {
            long now;
            var g = JumpReadyGame(2026, out now);
            g.State.ContractIndex = g.Config.StarterOnlyUntilContract;
            int rocky = WorldGenerator.BodyId(0, 1);
            Assert.Equal(Err.Ok, g.StartSurvey(rocky, now));
            now += 25_000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(rocky).Id, now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            int a = g.FindColonyOnBody(rocky).Id;
            Assert.Equal(Err.Ok, g.Build(a, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(a, 1, FacilityType.Extractor, now));
            int hauler = 0;
            foreach (var s in g.State.Ships) if (s.Role == ShipRole.Hauler) hauler = s.Id;
            Assert.Equal(Err.Ok, g.AssignRoute(hauler, a, 0, Res.Ore, now));

            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(Err.Ok, g.BuyScout(now));
            var targets = g.Galaxy.Neighbours(0);
            int started = 0;
            foreach (int t in targets)
            {
                if (started == 2) break;
                Assert.Equal(Err.Ok, g.StartJump(t, now));
                started++;
            }
            Assert.Equal(Err.Ok, g.StartSurvey(WorldGenerator.BodyId(0, 2), now));

            var pieces = Clone(g);
            Assert.Equal(Dump(g.State), Dump(pieces.State));
            long end = now + 3 * 3600_000L + 4321;
            var whole = g.Settle(end, false);
            int arrivals = 0;
            foreach (var line in whole.Completed) if (line.StartsWith("Scout arrived at ")) arrivals++;
            Assert.True(started >= 1);
            Assert.Equal(started, arrivals);

            var rng = new Rng(7);
            long t2 = now;
            int settlements = 0;
            while (t2 < end)
            {
                t2 = Math.Min(end, t2 + rng.Range(1, 120_000));
                pieces.Settle(t2, false);
                settlements++;
            }
            Assert.True(settlements > 40);
            Assert.Equal(Dump(g.State), Dump(pieces.State));
            foreach (var m in g.State.Missions) Assert.Equal(MissionState.Arrived, m.State);
        }

        // ------------------------------------------------------------------ old saves

        [Fact]
        public void OldSaveWithTheNeighbourOpenKeepsItsRouteRates()
        {
            // A v0.1.x player researched the old Jump Drive, which opened system 1 directly, and
            // runs a colony there with a hauler bringing ore home. Built from the released fixture.
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            Assert.Equal(0, state.GalaxyVersion);
            var gen = WorldGenerator.Generate(state.UniverseSeed, 1, 1);
            int body = -1, slot = -1;
            for (int i = 0; i < gen.Traits.Count; i++)
                if (gen.Traits[i].Colonizable) { body = gen.Layout.Bodies[i].Id; slot = gen.Layout.Bodies[i].Slot; break; }
            var sys = new SystemState { Index = 1, GenVersion = 1 };
            foreach (var b in gen.Layout.Bodies) sys.Bodies.Add(new BodyState { Id = b.Id });
            var t = gen.Traits[slot - 1];
            var bs = sys.Bodies[slot - 1];
            bs.Surveyed = true; bs.GenVersion = 1; bs.Type = t.Type; bs.Colonizable = true; bs.OreRichness = t.OreRichness;
            bs.Solar = t.Solar; bs.RefineBonus = t.RefineBonus; bs.LabBonus = t.LabBonus; bs.PowerUpkeep = t.PowerUpkeep; bs.Slots = t.Slots;
            state.Systems.Add(sys);
            foreach (var r in state.Research) if (r.Id == GameConfig.ResearchJumpDrive) r.Status = ResearchStatus.Done;
            state.Colonies.Add(new Colony { Id = 40, BodyId = body, Facilities = new List<Facility> { new Facility { Slot = 0, Type = FacilityType.Extractor, Level = 1 } } });
            state.Ships.Add(new Ship { Id = 41, Role = ShipRole.Hauler });
            state.Routes.Add(new Route { Id = 42, ShipId = 41, FromLoc = 40, ToLoc = 0, Resource = Res.Ore, StartedMs = state.LastSettledMs });
            state.NextId = 50;

            // Round-trip through JSON in the old shape (no GalaxyVersion, no mission kind, no jump stats).
            string json = Dump(state).Replace(",\"GalaxyVersion\":0", "").Replace(",\"Jumps\":0", "");
            Assert.DoesNotContain("GalaxyVersion", json);
            var game = Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(json, Json));
            Assert.NotNull(game);

            // Rules v0.1.x: 60 + 15 per orbit + 180 per system apart.
            int oldSeconds = 60 + 15 * slot + 180 * 1;
            Assert.Equal(oldSeconds, game.TravelSeconds(40, 0));
            long capacity = game.Config.HaulerCapacity(1);
            Assert.Equal(capacity * Units.Ore / oldSeconds, game.Plan.FindRouteByShip(41).Rate);
            // The home route is unchanged too.
            var home = game.FindColony(4);
            Assert.Equal(60 + 15 * WorldGenerator.SlotOf(home.BodyId), game.TravelSeconds(4, 0));

            // The save keeps playing: system 1 is open, and the scout can jump on from either system.
            Assert.True(game.IsSystemUnlocked(1));
            Assert.True(game.HasJumpDrive());
            Assert.Equal(2400, game.JumpCostCredits());
            long later = game.State.LastSettledMs + 600_000;
            game.Settle(later, true);
            game.State.Station.Alloy = 100 * Units.Alloy;
            int next = -1;
            foreach (int n in game.Galaxy.Neighbours(1)) if (n != 0) { next = n; break; }
            if (next < 0) foreach (int n in game.Galaxy.Neighbours(0)) if (n != 1) { next = n; break; }
            Assert.Equal(Err.Ok, game.StartJump(next, later));
        }

        [Fact]
        public void OldMissionWithoutAKindIsASurvey()
        {
            string text = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            long end = 1797718146495L - 1000;
            text = text.Replace("\"Missions\":[]", "\"Missions\":[{\"Id\":9,\"ShipId\":1,\"TargetBodyId\":3,\"StartMs\":1797718000000,\"EndMs\":" + end + ",\"State\":1}]");
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            Assert.Equal(MissionKind.Survey, state.Missions[0].Kind);
            var game = Game.FromState(GameConfig.CreateDefault(), state);
            long now = state.LastSettledMs + 1000;
            var report = game.Settle(now, true);
            Assert.Contains(report.Completed, s => s.StartsWith("Scout reached"));
            var m = game.FindMissionForBody(3);
            Assert.NotNull(m);
            Assert.Null(game.FindMissionForSystem(0));
            Assert.Equal(Err.Ok, game.ClaimMission(m.Id, now));
            Assert.True(game.FindBody(3).Surveyed);
            Assert.Single(game.State.Systems);
            Assert.Equal(0, game.State.Stats.Jumps);
        }

        [Fact]
        public void OldSaveWithJumpDriveInProgressNoLongerOpensASystemByItself()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            var rs = g.FindResearch(GameConfig.ResearchJumpDrive);
            rs.Status = ResearchStatus.InProgress;
            rs.EndMs = T0 + 10_000;
            var report = g.Settle(T0 + 20_000, true);
            Assert.Contains("Research complete: Jump Drive", report.Completed);
            Assert.Single(g.State.Systems);
            Assert.True(g.HasJumpDrive());
        }
    }
}

namespace LongOrbit.Core.Tests
{
    public class JumpPricingTests
    {
        [Fact]
        public void ParallelJumpsEachPayTheNextPrice()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, 1_800_000_000_000);
            long now = 1_800_000_000_000;
            g.State.Credits = 100_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            g.State.ResearchData = 1000 * Units.Data;
            foreach (var r in g.State.Research) if (r.Id == GameConfig.ResearchJumpDrive) r.Status = ResearchStatus.Done;
            Assert.Equal(Err.Ok, g.BuyScout(now));
            Assert.Equal(Err.Ok, g.BuyScout(now));

            var targets = g.Galaxy.Neighbours(0);
            Assert.True(targets.Count >= 2);
            long before = g.State.Credits;
            Assert.Equal(Err.Ok, g.StartJump(targets[0], now));
            Assert.Equal(1200 * Units.Credits, before - g.State.Credits);
            before = g.State.Credits;
            Assert.Equal(Err.Ok, g.StartJump(targets[1], now));
            Assert.Equal(2400 * Units.Credits, before - g.State.Credits);
        }
    }
}

namespace LongOrbit.Core.Tests
{
    public class StarNameTests
    {
        [Fact]
        public void StarNamesAreUniqueWithinASector()
        {
            int numbered = 0;
            for (long seed = 0; seed < 2000; seed++)
            {
                var map = GalaxyGenerator.Generate(seed, GalaxyGenerator.CurrentVersion);
                var seen = new System.Collections.Generic.HashSet<string>();
                foreach (var star in map.Stars)
                {
                    Assert.True(seen.Add(star.Name), "seed " + seed + " repeats " + star.Name);
                    if (star.Name.Contains(" ")) numbered++;
                }
            }
            Assert.True(numbered > 0, "expected some sectors to need numbering");
        }
    }
}
