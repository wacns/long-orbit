using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace Frontier.Core.Tests
{
    /// <summary>
    /// Sectors (v0.7.0): the universe grows one sector of 14 stars at a time, each joined to the one
    /// before by a gate lane that needs the Sector Gate research. Sector 0 is the v0.5 sector.
    /// </summary>
    public class SectorTests
    {
        private const long T0 = 1_800_000_000_000;
        private const int N = GalaxyGenerator.SectorSize;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };
        private readonly ITestOutputHelper _out;

        public SectorTests(ITestOutputHelper output) { _out = output; }

        // ------------------------------------------------------------------ helpers

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        /// <summary>Stars and lanes of the map, optionally only those below <paramref name="upTo"/>.</summary>
        private static string Signature(GalaxyMap m, int upTo = int.MaxValue)
        {
            var sb = new StringBuilder();
            sb.Append('v').Append(m.Version);
            foreach (var s in m.Stars)
                if (s.Index < upTo)
                    sb.Append('|').Append(s.Index).Append(':').Append(s.Name).Append(':').Append(s.StarKind)
                      .Append(':').Append(s.X).Append(',').Append(s.Z).Append(',').Append(s.Y);
            sb.Append('#');
            foreach (var l in m.Lanes) if (l[1] < upTo) sb.Append(l[0]).Append('-').Append(l[1]).Append(' ');
            return sb.ToString().TrimEnd();
        }

        private static GalaxyMap MapWithSectors(long seed, int sectors)
        {
            var map = GalaxyGenerator.Generate(seed, GalaxyGenerator.CurrentVersion);
            while (map.SectorCount < sectors) GalaxyGenerator.AddSector(map);
            return map;
        }

        /// <summary>Stars along a shortest lane path, excluding <paramref name="from"/>.</summary>
        private static List<int> PathTo(GalaxyMap map, int from, int to)
        {
            var parent = new Dictionary<int, int> { [from] = -1 };
            var queue = new Queue<int>();
            queue.Enqueue(from);
            while (queue.Count > 0 && !parent.ContainsKey(to))
            {
                int cur = queue.Dequeue();
                foreach (int n in map.Neighbours(cur))
                    if (!parent.ContainsKey(n)) { parent[n] = cur; queue.Enqueue(n); }
            }
            Assert.True(parent.ContainsKey(to), "no path from " + from + " to " + to);
            var path = new List<int>();
            for (int at = to; at != from; at = parent[at]) path.Insert(0, at);
            return path;
        }

        /// <summary>Researches a project and everything it needs through StartResearch and Settle.</summary>
        private static void Research(Game g, int id, ref long now)
        {
            if (g.IsResearched(id)) return;
            var def = g.Config.FindResearch(id);
            foreach (int p in def.Prereqs) Research(g, p, ref now);
            g.State.ResearchData += def.CostData * Units.Data;
            g.State.Station.Alloy += def.CostAlloy * Units.Alloy;
            Assert.Equal(Err.Ok, g.StartResearch(id, now));
            now += def.Seconds * 1000L;
            g.Settle(now, true);
            Assert.True(g.IsResearched(id), def.Name + " should be done");
        }

        /// <summary>Jumps to a system through public commands (topping up funds first) and returns the time afterwards.</summary>
        private static long OpenSystem(Game g, int system, long now)
        {
            g.State.Credits += g.JumpCostCredits(system) * Units.Credits;
            g.State.Station.Alloy += g.JumpCostAlloy(system) * Units.Alloy;
            Assert.Equal(Err.Ok, g.StartJump(system, now));
            var m = g.FindMissionForSystem(system);
            now = m.EndMs + 1000;
            g.Settle(now, true);
            Assert.Equal(MissionState.Arrived, m.State);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            Assert.True(g.IsSystemUnlocked(system));
            return now;
        }

        /// <summary>A game with the Jump Drive and the exit star of sector 0 open, but no Sector Gate.</summary>
        private static Game GameAtTheFirstGate(long seed, out long now)
        {
            now = T0;
            var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
            Research(g, GameConfig.ResearchJumpDrive, ref now);
            foreach (int s in PathTo(g.Galaxy, 0, GalaxyGenerator.ExitStarOf(0))) now = OpenSystem(g, s, now);
            return g;
        }

        // ------------------------------------------------------------------ generation

        [Fact]
        public void SectorZeroIsExactlyTheOldSectorAndANewGameHasOnlyIt()
        {
            for (long seed = 0; seed < 50; seed++)
            {
                var g = Game.NewGame(GameConfig.CreateDefault(), seed, T0);
                var map = g.Galaxy;
                Assert.Equal(1, map.SectorCount);
                Assert.Equal(N, map.Stars.Count);
                Assert.Empty(map.GateLanes);
                Assert.Equal(Signature(GalaxyGenerator.Generate(seed, 1)), Signature(map));

                var info = map.Sectors[0];
                Assert.Equal(0, info.EntryStar);
                Assert.Equal(N - 1, info.ExitStar);
                Assert.Equal(0, info.CenterX);
                Assert.Equal(0, info.CenterZ);
                // The exit star is the farthest from home.
                for (int i = 0; i < N; i++)
                    Assert.True(map.DistanceMilli(0, i) <= map.DistanceMilli(0, info.ExitStar));
                Assert.Null(GalaxyGenerator.ValidateSector(map, 0));
            }
        }

        [Fact]
        public void LaterSectorsAreDeterministicValidAndNeverOverlap()
        {
            const int sectors = 6;
            long gateTotal = 0, gateCount = 0, gateMax = 0;
            for (int k = 0; k < 300; k++)
            {
                long seed = k * 7919L + 13;
                var map = MapWithSectors(seed, sectors);
                Assert.Equal(sectors, map.SectorCount);
                Assert.Equal(sectors * N, map.Stars.Count);
                Assert.Equal(Signature(map), Signature(MapWithSectors(seed, sectors)));
                // Adding sectors never changes the ones before.
                Assert.Equal(Signature(GalaxyGenerator.Generate(seed, 1)), Signature(map, N));
                Assert.Equal(Signature(MapWithSectors(seed, 3)), Signature(map, 3 * N));

                var names = new HashSet<string>();
                for (int s = 0; s < sectors; s++)
                {
                    string problem = GalaxyGenerator.ValidateSector(map, s);
                    Assert.True(problem == null, "seed " + seed + " sector " + s + ": " + problem);
                    var info = map.Sectors[s];
                    Assert.Equal(s, map.SectorOf(info.EntryStar));
                    Assert.Equal(s, map.SectorOf(info.ExitStar));
                    for (int i = info.EntryStar; i <= info.ExitStar; i++)
                        Assert.True(map.DistanceMilli(info.EntryStar, i) <= map.DistanceMilli(info.EntryStar, info.ExitStar));
                    if (s > 0)
                    {
                        // Sectors move away from home, so the known map reads as a chain.
                        var prev = map.Sectors[s - 1];
                        Assert.True((long)info.CenterX * info.CenterX + (long)info.CenterZ * info.CenterZ
                                    > (long)prev.CenterX * prev.CenterX + (long)prev.CenterZ * prev.CenterZ);
                    }
                }
                foreach (var star in map.Stars)
                {
                    Assert.True(names.Add(star.Name), "seed " + seed + " repeats " + star.Name);
                    var layout = WorldGenerator.Generate(seed, star.Index, WorldGenerator.CurrentVersion).Layout;
                    Assert.True(star.Name == layout.Name || star.Name.StartsWith(layout.Name + " ", StringComparison.Ordinal), star.Name);
                    Assert.Equal(layout.StarKind, star.StarKind);
                }
                // Every star of every sector is reachable from home, through the gates.
                for (int i = 1; i < map.Stars.Count; i++) Assert.True(map.Hops(0, i) > 0);
                foreach (var gate in map.GateLanes)
                {
                    long len = map.LaneLengthMilli(gate[0], gate[1]);
                    gateTotal += len; gateCount++;
                    gateMax = Math.Max(gateMax, len);
                }
            }
            _out.WriteLine("gate lanes: average " + gateTotal / gateCount + ", longest " + gateMax + " (milli-units)");
            Assert.True(gateMax < 60_000, "gate lanes should stay short enough to read as one hop");
        }

        [Fact]
        public void GoldenSectorOneIsStable()
        {
            var map = MapWithSectors(12345, 2);
            string sig = Signature(map);
            _out.WriteLine(sig);
            Assert.Equal(GoldenTwoSectors, sig);
        }

        // Captured from the first verified run of sectors (v0.7.0). A change here moves the stars and
        // lanes of sector 1 under existing saves.
        private const string GoldenTwoSectors =
            "v1|0:Arbela:0:0,0,0|1:Elvel:1:4767,-8590,135|2:Nydorar:2:-9225,-8084,1269|3:Nyris:2:-13153,5002,-493|4:Helnoxon:1:14916,2219,70|5:Arstan:1:10046,11633,-1229|6:Quavelis:2:-4566,-16469,-344|7:Quadeye:1:-15226,-11278,-479|8:Mideyar:3:18043,7587,-1046|9:Midoros:1:-12209,15312,-378|10:Helkona:2:19615,-2663,-712|11:Quadoron:3:3683,19779,1089|12:Dratheis:1:-13180,-16718,-110|13:Drakon:3:13608,16629,-884"
            + "|14:Drashaar:3:21677,23646,0|15:Baspra:2:16698,29648,-1297|16:Runox:3:31632,30192,1207|17:Orthear:3:26315,35210,-125|18:Zandore:1:33948,19126,-446|19:Rustan:1:38913,29765,-533|20:Quarisis:1:15984,41956,651|21:Helvel:1:41691,22281,-374|22:Kepra:2:21798,44360,-1063|23:Arstania:2:45946,33043,113|24:Vopra:2:49371,26901,-914|25:Syrith:2:52301,33245,159|26:Zanrisos:3:48751,43176,937|27:Bastheon:3:51528,48911,-1236"
            + "#0-1 0-2 1-4 1-6 2-3 2-7 3-9 4-8 4-10 5-8 5-11 5-13 6-12 7-12 8-10 11-13 13-14 14-15 14-16 14-18 15-17 15-20 16-17 16-18 16-19 17-22 18-21 19-21 19-23 20-22 21-24 23-24 23-25 23-26 24-25 25-26 26-27";

        [Fact]
        public void AGateLaneJoinsEachPairOfConsecutiveSectors()
        {
            var map = MapWithSectors(2026, 4);
            Assert.Equal(3, map.GateLanes.Count);
            for (int s = 1; s < 4; s++)
            {
                int exit = GalaxyGenerator.ExitStarOf(s - 1), entry = GalaxyGenerator.EntryStarOf(s);
                Assert.Equal(new[] { exit, entry }, map.GateLanes[s - 1]);
                Assert.True(map.AreLinked(exit, entry));
                Assert.True(map.IsGateLane(entry, exit));
                Assert.Equal(1, map.Hops(exit, entry));
                Assert.Contains(entry, map.Neighbours(exit));
                // The gate is the only way between the two sectors.
                foreach (var l in map.Lanes)
                    if (map.SectorOf(l[0]) != map.SectorOf(l[1])) Assert.True(map.IsGateLane(l[0], l[1]));
                Assert.Equal(map.Hops(0, exit) + 1, map.Hops(0, entry));
            }
            Assert.False(map.IsGateLane(0, 1));
            Assert.Equal(0, map.SectorOf(13));
            Assert.Equal(1, map.SectorOf(14));
            Assert.Equal(3, map.SectorOf(55));
            Assert.Equal(-1, map.SectorOf(-1));
            Assert.Equal(-1, map.Hops(0, 4 * N));
        }

        [Fact]
        public void ValidateSectorRejectsBrokenSectors()
        {
            var noGate = MapWithSectors(7, 2);
            noGate.GateLanes.Clear();
            Assert.NotNull(GalaxyGenerator.ValidateSector(noGate, 1));

            var leak = MapWithSectors(7, 2);
            leak.Lanes.Add(new[] { 3, 20 });
            Assert.NotNull(GalaxyGenerator.ValidateSector(leak, 1));

            var cut = MapWithSectors(7, 2);
            cut.Lanes.RemoveAll(l => l[0] == 27 || l[1] == 27);
            Assert.NotNull(GalaxyGenerator.ValidateSector(cut, 1));

            var overlap = MapWithSectors(7, 2);
            overlap.Sectors[1].CenterX = 1000;
            overlap.Sectors[1].CenterZ = 0;
            Assert.NotNull(GalaxyGenerator.ValidateSector(overlap, 1));

            var crowded = MapWithSectors(7, 2);
            crowded.Stars[20].X = crowded.Stars[13].X + 10;
            crowded.Stars[20].Z = crowded.Stars[13].Z;
            Assert.NotNull(GalaxyGenerator.ValidateSector(crowded, 1));

            Assert.Null(GalaxyGenerator.ValidateSector(MapWithSectors(7, 2), 1));
            Assert.NotNull(GalaxyGenerator.ValidateSector(MapWithSectors(7, 2), 2));
        }

        [Fact]
        public void NamesStayUniqueAcrossManySectors()
        {
            // Twenty sectors is far beyond normal play; repeated generated names are numbered on.
            var map = MapWithSectors(99, 20);
            var names = new HashSet<string>();
            int numbered = 0;
            foreach (var s in map.Stars)
            {
                Assert.True(names.Add(s.Name), "repeats " + s.Name);
                if (s.Index >= N && s.Name.Contains(" ")) numbered++;
            }
            for (int s = 0; s < 20; s++) Assert.Null(GalaxyGenerator.ValidateSector(map, s));
            _out.WriteLine("numbered names beyond sector 0: " + numbered);
        }

        // ------------------------------------------------------------------ lazy expansion

        [Fact]
        public void OpeningAnExitStarGeneratesOnlyTheNextSector()
        {
            long now;
            var g = GameAtTheFirstGate(12345, out now);
            var map = g.Galaxy;
            Assert.True(g.IsSystemUnlocked(GalaxyGenerator.ExitStarOf(0)));
            Assert.Equal(2, map.SectorCount);
            Assert.Equal(2 * N, map.Stars.Count);

            Research(g, GameConfig.ResearchSectorGate, ref now);
            now = OpenSystem(g, GalaxyGenerator.EntryStarOf(1), now);
            Assert.Same(map, g.Galaxy);                       // extended in place, never replaced
            Assert.Equal(2, map.SectorCount);                 // the entry star alone does not reach sector 2
            Assert.Equal(Err.UnknownTarget, g.StartJump(GalaxyGenerator.EntryStarOf(2), now));

            foreach (int s in PathTo(map, GalaxyGenerator.EntryStarOf(1), GalaxyGenerator.ExitStarOf(1)))
            {
                Assert.Equal(2, map.SectorCount);
                now = OpenSystem(g, s, now);
            }
            Assert.Equal(3, map.SectorCount);                 // sector 2 is reachable now ...
            Assert.Equal(3 * N, map.Stars.Count);             // ... and sector 3 is not generated
            Assert.Equal(-1, g.JumpSeconds(GalaxyGenerator.EntryStarOf(3)));
            Assert.True(g.CanJumpTo(GalaxyGenerator.EntryStarOf(2), out _));
            Assert.True(g.IsGateJump(GalaxyGenerator.EntryStarOf(2)));
            for (int s = 0; s < 3; s++) Assert.Null(GalaxyGenerator.ValidateSector(map, s));

            // A reloaded save rebuilds exactly the same three sectors.
            var copy = Game.FromState(g.Config, JsonSerializer.Deserialize<GameState>(Dump(g.State), Json));
            Assert.Equal(3, copy.Galaxy.SectorCount);
            Assert.Equal(Signature(map), Signature(copy.Galaxy));
        }

        // ------------------------------------------------------------------ gate jumps

        [Fact]
        public void GateJumpsNeedTheSectorGateResearch()
        {
            long now;
            var g = GameAtTheFirstGate(12345, out now);
            int gate = GalaxyGenerator.EntryStarOf(1);
            Err reason;
            g.State.Credits = 10_000_000 * Units.Credits;
            g.State.Station.Alloy = 1000 * Units.Alloy;
            g.Settle(now, true);

            Assert.False(g.HasSectorGates());
            Assert.True(g.IsGateJump(gate));
            Assert.False(g.CanJumpTo(gate, out reason));
            Assert.Equal(Err.PrerequisiteMissing, reason);
            string before = Dump(g.State);
            Assert.Equal(Err.PrerequisiteMissing, g.StartJump(gate, now));
            Assert.Equal(before, Dump(g.State));

            // Stars inside the new sector are not linked to anything open yet.
            int inner = -1;
            for (int i = gate + 1; i < 2 * N && inner < 0; i++) if (!g.Galaxy.AreLinked(GalaxyGenerator.ExitStarOf(0), i)) inner = i;
            Assert.Equal(Err.NotAllowed, g.StartJump(inner, now));
            Assert.False(g.IsGateJump(inner));
            Assert.Equal(before, Dump(g.State));

            int id = -1;
            foreach (var def in g.Config.Research) if (def.Effect == EffectKind.SectorGates) { Assert.Equal(-1, id); id = def.Id; }
            Assert.Equal(GameConfig.ResearchSectorGate, id);
            Research(g, id, ref now);
            Assert.True(g.HasSectorGates());
            Assert.True(g.CanJumpTo(gate, out reason));
            Assert.Equal(Err.NotAllowed, g.StartJump(inner, now));
            now = OpenSystem(g, gate, now);
            Assert.True(g.IsSystemUnlocked(gate));
        }

        [Fact]
        public void GateJumpsCostThreeTimesAsMuchAndTakeFiveMinutesLonger()
        {
            long now;
            var g = GameAtTheFirstGate(12345, out now);
            Research(g, GameConfig.ResearchSectorGate, ref now);   // Lane Plotting (-35% time) and Folded Space (-30% credits) come with it
            int gate = GalaxyGenerator.EntryStarOf(1);
            int exit = GalaxyGenerator.ExitStarOf(0);
            var map = g.Galaxy;

            long normalCredits = g.JumpCostCredits(), normalAlloy = g.JumpCostAlloy();
            int open = g.SystemsOpenOrOpening();
            Assert.Equal(normalCredits, g.JumpCostCredits(1));
            Assert.Equal(g.Config.JumpCostCredits(open) * 3 * 700 / 1000, g.JumpCostCredits(gate));
            Assert.Equal(normalCredits * 3, g.JumpCostCredits(gate));
            Assert.Equal(normalAlloy * 3, g.JumpCostAlloy(gate));

            long len = map.LaneLengthMilli(exit, gate);
            Assert.True(len > 0);
            int seconds = g.JumpSeconds(gate);
            Assert.Equal((90 + 30 * (int)(len / 1000) + 300) * 650 / 1000, seconds);
            Assert.True(seconds > (90 + 30 * (int)(len / 1000)) * 650 / 1000);

            // The normal price is not enough for the gate.
            g.State.Credits = normalCredits * 2 * Units.Credits;
            g.State.Station.Alloy = g.JumpCostAlloy(gate) * Units.Alloy;
            string poor = Dump(g.State);
            Assert.Equal(Err.InsufficientCredits, g.StartJump(gate, now));
            Assert.Equal(poor, Dump(g.State));

            g.State.Credits = g.JumpCostCredits(gate) * Units.Credits + 5 * Units.Credits;
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.StartJump(gate, now));
            Assert.Equal(credits - normalCredits * 3 * Units.Credits, g.State.Credits);
            Assert.Equal(0, g.State.Station.Alloy);
            var m = g.FindMissionForSystem(gate);
            Assert.Equal(seconds * 1000L, m.EndMs - m.StartMs);
        }

        [Fact]
        public void RoutesAcrossAGateCountTheGateAsALane()
        {
            long now;
            var g = GameAtTheFirstGate(2026, out now);
            Research(g, GameConfig.ResearchSectorGate, ref now);
            int gate = GalaxyGenerator.EntryStarOf(1);
            now = OpenSystem(g, gate, now);
            var map = g.Galaxy;
            int hops = map.Hops(0, gate);
            Assert.Equal(map.Hops(0, GalaxyGenerator.ExitStarOf(0)) + 1, hops);
            Assert.Equal(hops, map.Hops(gate, 0));

            int body = -1;
            var gen = g.GetSystem(gate);
            for (int i = 0; i < gen.Traits.Count; i++) if (gen.Traits[i].Colonizable) { body = gen.Layout.Bodies[i].Id; break; }
            Assert.Equal(gate, WorldGenerator.SystemOf(body));
            Assert.Equal(36, g.SurveySeconds(body));   // a far survey (60 s), less Survey Optics (40%)
            Assert.Equal(Err.Ok, g.StartSurvey(body, now));
            now += g.SurveySeconds(body) * 1000L + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(body).Id, now));
            g.State.Credits += 10_000 * Units.Credits;
            g.State.Station.Alloy += 1000 * Units.Alloy;
            Assert.Equal(Err.Ok, g.EstablishOutpost(body, now));
            int colony = g.FindColonyOnBody(body).Id;
            Assert.Equal(1, g.CountColoniesAbroad());

            // Ion Thrusters (a prerequisite of Folded Space) takes 20% off every round trip.
            int slot = WorldGenerator.SlotOf(body);
            Assert.Equal((60 + 15 * slot + 180 * hops) * 800 / 1000, g.TravelSeconds(colony, 0));
            Assert.Equal(g.TravelSeconds(colony, 0), g.TravelSeconds(0, colony));
            var hauler = g.State.Ships.Find(s => s.Role == ShipRole.Hauler);
            Assert.Equal(Err.Ok, g.AssignRoute(hauler.Id, colony, 0, Res.Ore, now));
            Assert.Equal(g.TravelSeconds(colony, 0), g.Plan.FindRouteByShip(hauler.Id).RoundTripSeconds);
        }

        // ------------------------------------------------------------------ saves

        [Fact]
        public void ReleasedSaveLoadsWithOnlyTheHomeSector()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            var state = JsonSerializer.Deserialize<GameState>(text, Json);
            var game = Game.FromState(GameConfig.CreateDefault(), state);
            Assert.NotNull(game);
            Assert.Equal(1, game.Galaxy.SectorCount);
            Assert.Equal(Signature(GalaxyGenerator.Generate(state.UniverseSeed, 1)), Signature(game.Galaxy));
            Assert.False(game.HasSectorGates());
            Assert.Equal(ResearchStatus.NotStarted, game.FindResearch(GameConfig.ResearchSectorGate).Status);
        }

        [Fact]
        public void AV05SaveWithTheExitStarOpenKeepsItsSystemsAndGainsTheNextSector()
        {
            // A v0.5 player who opened the far edge of the home sector. Their open systems keep their
            // indices and worlds; the gate sector appears on load.
            long now;
            var g = GameAtTheFirstGate(4242, out now);
            var open = new List<int>();
            foreach (var s in g.State.Systems) open.Add(s.Index);
            string json = Dump(g.State).Replace(",\"GalaxyVersion\":1", "");
            var state = JsonSerializer.Deserialize<GameState>(json, Json);
            Assert.Equal(0, state.GalaxyVersion);
            var loaded = Game.FromState(GameConfig.CreateDefault(), state);

            var sector0 = GalaxyGenerator.Generate(4242, 1);
            Assert.Equal(2, loaded.Galaxy.SectorCount);
            Assert.Equal(Signature(sector0), Signature(loaded.Galaxy, N));
            foreach (int index in open)
            {
                Assert.True(loaded.IsSystemUnlocked(index));
                Assert.True(index < N);
                Assert.Equal(sector0.Stars[index].Name, loaded.SystemName(index));
                var expected = WorldGenerator.Generate(4242, index, 1).Layout;
                var actual = loaded.GetSystem(index).Layout;
                Assert.Equal(expected.Name, actual.Name);
                Assert.Equal(expected.Bodies.Count, actual.Bodies.Count);
                for (int b = 0; b < expected.Bodies.Count; b++) Assert.Equal(expected.Bodies[b].Name, actual.Bodies[b].Name);
            }
        }

        // ------------------------------------------------------------------ progression

        /// <summary>
        /// A player who starts with a stockpile and follows the obvious plan (research towards the
        /// Sector Gate, jump towards the exit star) opens a system in sector 1 using only the public
        /// commands, within a few hours of game time.
        /// </summary>
        [Fact]
        public void ScriptedPlayerCrossesIntoTheSecondSector()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 31337, T0);
            long now = T0;
            g.State.Credits = 1_000_000 * Units.Credits;
            g.State.ResearchData = 2500 * Units.Data;
            g.State.Station.Alloy = 3000 * Units.Alloy;
            var plan = new List<int>();
            void Plan(int id)
            {
                if (plan.Contains(id)) return;
                foreach (int p in g.Config.FindResearch(id).Prereqs) Plan(p);
                plan.Add(id);
            }
            Plan(GameConfig.ResearchSectorGate);

            long limit = T0 + 5 * 3600_000L;
            int crossedAt = -1;
            while (now < limit && crossedAt < 0)
            {
                now += 5000;
                g.Settle(now, true);
                foreach (var m in new List<Mission>(g.State.Missions)) g.ClaimMission(m.Id, now);
                foreach (var s in g.State.Systems) if (s.Index >= N) crossedAt = s.Index;

                if (g.ActiveResearch() == null)
                    foreach (int id in plan)
                        if (!g.IsResearched(id) && g.StartResearch(id, now) == Err.Ok) break;

                if (!g.HasJumpDrive()) continue;
                // Head for the home sector's exit star, then through its gate; only jumps that bring
                // the frontier closer to the goal are worth their (doubling) price.
                var map = g.Galaxy;
                int goal = map.SectorCount > 1 ? GalaxyGenerator.EntryStarOf(1) : GalaxyGenerator.ExitStarOf(0);
                int frontier = int.MaxValue;
                foreach (var s in g.State.Systems) frontier = Math.Min(frontier, map.Hops(s.Index, goal));
                int best = -1, bestHops = int.MaxValue;
                Err why;
                for (int i = 1; i < map.Stars.Count; i++)
                {
                    if (!g.CanJumpTo(i, out why)) continue;
                    int h = map.Hops(i, goal);
                    if (h >= 0 && h < frontier && h < bestHops) { best = i; bestHops = h; }
                }
                if (best > 0) Assert.Equal(Err.Ok, g.StartJump(best, now));
            }

            _out.WriteLine("crossed into system " + crossedAt + " after " + Format.Duration(now - T0) + ", systems " + g.State.Systems.Count
                + ", credits left " + Format.Amount(g.State.Credits, Res.Credits));
            Assert.True(crossedAt >= N, "no system in sector 1 opened in time");
            Assert.Equal(1, g.Galaxy.SectorOf(crossedAt));
            Assert.True(g.IsResearched(GameConfig.ResearchSectorGate));
            Assert.True(g.State.Stats.Jumps >= 2);
        }
    }
}

namespace Frontier.Core.Tests
{
    public class JumpPriceCurveTests
    {
        [Fact]
        public void JumpPricesGrowQuadraticallySoDistantSectorsStayAffordable()
        {
            var c = GameConfig.CreateDefault();
            Assert.Equal(1200, c.JumpCostCredits(1));
            Assert.Equal(2400, c.JumpCostCredits(2));
            Assert.Equal(3600, c.JumpCostCredits(3));
            Assert.Equal(6000, c.JumpCostCredits(4));
            Assert.Equal(33600, c.JumpCostCredits(10));
            Assert.Equal(279600, c.JumpCostCredits(30));
            long previous = 0;
            for (int n = 1; n <= 2000; n++)
            {
                long price = c.JumpCostCredits(n);
                Assert.True(price > previous, "price must rise with every open system (n=" + n + ")");
                previous = price;
            }
            Assert.True(c.JumpCostCredits(2000) < long.MaxValue / Units.Credits / 10);
        }
    }
}
