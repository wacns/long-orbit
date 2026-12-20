using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>One star of the sector. Positions are in thousandths of a map unit.</summary>
    public sealed class StarNode
    {
        public int Index;
        /// <summary>Position on the galactic plane. Distances and lane lengths use X and Z only.</summary>
        public int X;
        public int Z;
        /// <summary>Small vertical offset for depth on the map. Decorative; never used by the rules.</summary>
        public int Y;
        public string Name;
        /// <summary>Same meaning as SystemLayout.StarKind: 0 yellow, 1 orange, 2 blue-white, 3 red.</summary>
        public int StarKind;
    }

    /// <summary>
    /// One sector of 14 stars. Sector s holds the global system indices s*14 .. s*14+13. Its entry
    /// star (the first one) is the home system in sector 0 and the arrival end of the gate lane in
    /// every later sector; its exit star (the last one, the farthest from the entry) holds the gate
    /// lane to the next sector.
    /// </summary>
    public sealed class SectorInfo
    {
        public int Index;
        /// <summary>Centre of the sector's disc, in thousandths of a map unit.</summary>
        public int CenterX;
        public int CenterZ;
        public int EntryStar;
        public int ExitStar;
    }

    /// <summary>
    /// The star systems of every generated sector and the jump lanes between them. Generated on
    /// demand from the universe seed, never saved. Star 0 is the home system; within each sector
    /// indices grow outward from the sector's entry star. Sector 0 is exactly the single sector of
    /// v0.5; later sectors are appended one at a time by GalaxyGenerator.AddSector, linked to the
    /// sector before by one gate lane.
    /// </summary>
    public sealed class GalaxyMap
    {
        public int Version;
        /// <summary>Universe seed the map was generated from; later sectors are derived from it.</summary>
        public long Seed;
        /// <summary>Indexed by global system index: sector 0 at 0..13, sector 1 at 14..27, and so on.</summary>
        public List<StarNode> Stars = new List<StarNode>();
        /// <summary>Each lane is {a, b} with a &lt; b; the list is sorted by a, then b. Includes gate lanes.</summary>
        public List<int[]> Lanes = new List<int[]>();
        /// <summary>The gate lanes between consecutive sectors (also listed in Lanes), in sector order.</summary>
        public List<int[]> GateLanes = new List<int[]>();
        public List<SectorInfo> Sectors = new List<SectorInfo>();

        /// <summary>Number of generated sectors.</summary>
        public int SectorCount { get { return Sectors.Count; } }

        /// <summary>The sector a system index belongs to (whether or not it is generated yet); -1 for a negative index.</summary>
        public int SectorOf(int systemIndex) { return systemIndex < 0 ? -1 : systemIndex / GalaxyGenerator.SectorSize; }

        public bool IsGateLane(int a, int b)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            foreach (var l in GateLanes) if (l[0] == lo && l[1] == hi) return true;
            return false;
        }

        public bool AreLinked(int a, int b)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            foreach (var l in Lanes) if (l[0] == lo && l[1] == hi) return true;
            return false;
        }

        /// <summary>Stars one lane away, in ascending index order.</summary>
        public List<int> Neighbours(int index)
        {
            var result = new List<int>();
            foreach (var l in Lanes)
            {
                if (l[0] == index) result.Add(l[1]);
                else if (l[1] == index) result.Add(l[0]);
            }
            result.Sort();
            return result;
        }

        /// <summary>
        /// Fewest lanes between two stars, gate lanes included; 0 for the same star, -1 if unreachable
        /// or unknown. Only generated sectors are searched, so the work is bounded by the map's size.
        /// </summary>
        public int Hops(int from, int to)
        {
            int n = Stars.Count;
            if (from < 0 || to < 0 || from >= n || to >= n) return -1;
            if (from == to) return 0;
            var adjacent = new List<int>[n];
            for (int i = 0; i < n; i++) adjacent[i] = new List<int>();
            foreach (var l in Lanes)
            {
                if (l[0] < 0 || l[1] < 0 || l[0] >= n || l[1] >= n) continue;
                adjacent[l[0]].Add(l[1]);
                adjacent[l[1]].Add(l[0]);
            }
            var dist = new int[n];
            for (int i = 0; i < n; i++) dist[i] = -1;
            var queue = new Queue<int>();
            dist[from] = 0;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                foreach (int next in adjacent[cur])
                {
                    if (dist[next] >= 0) continue;
                    dist[next] = dist[cur] + 1;
                    if (next == to) return dist[next];
                    queue.Enqueue(next);
                }
            }
            return -1;
        }

        /// <summary>Straight distance on the galactic plane between two stars, rounded down.</summary>
        public long DistanceMilli(int a, int b)
        {
            return GalaxyGenerator.ISqrt(GalaxyGenerator.DistSq(Stars[a], Stars[b]));
        }

        /// <summary>Length of the lane between two stars, rounded down; -1 when they are not linked.</summary>
        public long LaneLengthMilli(int a, int b)
        {
            if (!AreLinked(a, b)) return -1;
            return DistanceMilli(a, b);
        }
    }

    /// <summary>
    /// Versioned deterministic sector generation. Uses its own hash stream, so adding the sector map
    /// did not change any system that WorldGenerator produces.
    /// Only integer arithmetic is used, so every runtime builds the same map.
    /// </summary>
    public static class GalaxyGenerator
    {
        public const int CurrentVersion = 1;
        public const int SectorSize = 14;
        public const int DiscRadiusMilli = 22000;
        public const int MinSeparationMilli = 5500;
        public const int MaxDepthMilli = 1500;
        /// <summary>Extra lanes are never longer than this; tree lanes only exceed it when needed to connect.</summary>
        public const int MaxLaneMilli = 14000;
        public const int MaxLanesPerStar = 4;
        /// <summary>An extra lane may not pass closer than this to a star it does not connect.</summary>
        public const int LaneClearanceMilli = 1800;

        /// <summary>Gap between the discs of two consecutive sectors along the chain, before any detour.</summary>
        public const int SectorGapMilli = 8000;
        /// <summary>A later sector's entry star sits this far inside its disc's rim, facing the gate.</summary>
        public const int EntryInsetMilli = 2000;

        private const long StreamGalaxy = 0x474C5859;   // "GLXY"
        private const long StreamSector = 0x53435452;   // "SCTR": sectors 1 and later
        private const int MaxAttempts = 200000;

        /// <summary>Cosines of the 24 chain directions (15 degree steps), times 10000. Integer, so every runtime agrees.</summary>
        private static readonly int[] DirCos = { 10000, 9659, 8660, 7071, 5000, 2588, 0, -2588, -5000, -7071, -8660, -9659, -10000, -9659, -8660, -7071, -5000, -2588, 0, 2588, 5000, 7071, 8660, 9659 };
        private static int Cos(int k) { return DirCos[k]; }
        private static int Sin(int k) { return DirCos[(k + 18) % 24]; }

        /// <summary>First star of a sector: the home system in sector 0, the gate's arrival star after that.</summary>
        public static int EntryStarOf(int sector) { return sector * SectorSize; }

        /// <summary>Last star of a sector, the farthest from its entry star; its gate lane leads to the next sector.</summary>
        public static int ExitStarOf(int sector) { return sector * SectorSize + SectorSize - 1; }

        /// <summary>Generates sector 0, the home sector. Later sectors are added with AddSector.</summary>
        public static GalaxyMap Generate(long seed, int version)
        {
            var rng = new Rng(Rng.Hash(seed, StreamGalaxy, 0, version));
            var map = new GalaxyMap { Version = version, Seed = seed };

            // 1. Positions: home at the origin, the rest by rejection sampling inside a disc.
            var placed = new List<StarNode> { new StarNode { X = 0, Z = 0, Y = 0 } };
            long r2 = (long)DiscRadiusMilli * DiscRadiusMilli;
            long sep2 = (long)MinSeparationMilli * MinSeparationMilli;
            int attempts = 0;
            while (placed.Count < SectorSize)
            {
                if (++attempts > MaxAttempts) throw new InvalidOperationException("galaxy placement did not converge");
                int x = rng.Range(-DiscRadiusMilli, DiscRadiusMilli + 1);
                int z = rng.Range(-DiscRadiusMilli, DiscRadiusMilli + 1);
                if ((long)x * x + (long)z * z > r2) continue;
                var cand = new StarNode { X = x, Z = z };
                bool ok = true;
                foreach (var s in placed) if (DistSq(s, cand) < sep2) { ok = false; break; }
                if (!ok) continue;
                cand.Y = rng.Range(-MaxDepthMilli, MaxDepthMilli + 1);
                placed.Add(cand);
            }

            // 2. Indices grow outward: star 1 is the nearest to home. Total order (positions are distinct).
            var home = placed[0];
            var others = placed.GetRange(1, placed.Count - 1);
            others.Sort((a, b) =>
            {
                int c = DistSq(home, a).CompareTo(DistSq(home, b));
                if (c != 0) return c;
                c = a.X.CompareTo(b.X);
                return c != 0 ? c : a.Z.CompareTo(b.Z);
            });
            map.Stars.Add(home);
            map.Stars.AddRange(others);
            for (int i = 0; i < map.Stars.Count; i++)
            {
                var star = map.Stars[i];
                star.Index = i;
                var layout = WorldGenerator.Generate(seed, i, WorldGenerator.CurrentVersion).Layout;
                star.Name = layout.Name;
                star.StarKind = layout.StarKind;
            }
            // Two stars can draw the same generated name; number the later ones ("Kepra II").
            for (int i = 1; i < map.Stars.Count; i++)
            {
                int earlier = 0;
                for (int j = 0; j < i; j++)
                    if (map.Stars[j].Name == map.Stars[i].Name || map.Stars[j].Name.StartsWith(map.Stars[i].Name + " ")) earlier++;
                if (earlier > 0) map.Stars[i].Name += " " + (earlier == 1 ? "II" : earlier == 2 ? "III" : "IV");
            }

            // 3. Lanes.
            BuildLanes(map, ref rng);
            map.Sectors.Add(new SectorInfo { Index = 0, CenterX = 0, CenterZ = 0, EntryStar = EntryStarOf(0), ExitStar = ExitStarOf(0) });
            return map;
        }

        /// <summary>
        /// Appends the next sector to the map: 14 new stars, their lanes, and the gate lane from the
        /// previous sector's exit star to the new entry star. Each sector has its own hash stream
        /// from (seed, sector, version), so earlier sectors never change. The disc is placed along a
        /// chain that always moves away from the home system and never overlaps an earlier disc.
        /// </summary>
        public static void AddSector(GalaxyMap map)
        {
            int s = map.Sectors.Count;
            if (s == 0) throw new InvalidOperationException("sector 0 comes from Generate");
            int first = s * SectorSize;
            if (map.Stars.Count != first) throw new InvalidOperationException("galaxy map is not whole sectors");
            var rng = new Rng(Rng.Hash(map.Seed, StreamSector, s, map.Version));
            var prev = map.Sectors[s - 1];
            var exit = map.Stars[prev.ExitStar];

            // 1. The disc centre: one chain step from the previous centre, in the direction of its
            //    exit star (give or take one step of 15 degrees). If that is closer to home or would
            //    overlap an earlier disc, try the neighbouring directions, then longer steps. A long
            //    enough step in any direction always clears every earlier disc, so this ends.
            long vx = exit.X - prev.CenterX, vz = exit.Z - prev.CenterZ;
            int k0 = 0;
            long bestDot = long.MinValue;
            for (int k = 0; k < 24; k++)
            {
                long dot = vx * Cos(k) + vz * Sin(k);
                if (dot > bestDot) { bestDot = dot; k0 = k; }
            }
            k0 = (k0 + rng.Range(-1, 2) + 24) % 24;
            long prevR2 = (long)prev.CenterX * prev.CenterX + (long)prev.CenterZ * prev.CenterZ;
            long apart = 2L * DiscRadiusMilli + MinSeparationMilli;
            long step = 2L * DiscRadiusMilli + SectorGapMilli;
            long cx = 0, cz = 0;
            bool found = false;
            for (int m = 1; !found; m++)
            {
                if (m > 1000) throw new InvalidOperationException("sector placement did not converge");
                for (int t = 0; t < 24 && !found; t++)
                {
                    int off = (t + 1) / 2 * (t % 2 == 1 ? 1 : -1);   // 0, +1, -1, +2, -2, ...
                    int k = ((k0 + off) % 24 + 24) % 24;
                    long x = prev.CenterX + m * step * Cos(k) / 10000;
                    long z = prev.CenterZ + m * step * Sin(k) / 10000;
                    if (x * x + z * z <= prevR2) continue;
                    bool clear = true;
                    foreach (var o in map.Sectors)
                    {
                        long dx = x - o.CenterX, dz = z - o.CenterZ;
                        if (dx * dx + dz * dz < apart * apart) { clear = false; break; }
                    }
                    if (!clear) continue;
                    cx = x; cz = z; found = true;
                }
            }

            // 2. The entry star sits just inside the rim, on the side facing the previous exit star.
            long ux = exit.X - cx, uz = exit.Z - cz;
            long len = ISqrt(ux * ux + uz * uz);
            long inset = DiscRadiusMilli - EntryInsetMilli;
            var entry = new StarNode { X = checked((int)(cx + ux * inset / len)), Z = checked((int)(cz + uz * inset / len)), Y = 0 };

            // 3. The other stars by rejection sampling inside the disc, as in sector 0.
            var placed = new List<StarNode> { entry };
            long r2 = (long)DiscRadiusMilli * DiscRadiusMilli;
            long sep2 = (long)MinSeparationMilli * MinSeparationMilli;
            int attempts = 0;
            while (placed.Count < SectorSize)
            {
                if (++attempts > MaxAttempts) throw new InvalidOperationException("sector placement did not converge");
                int dx = rng.Range(-DiscRadiusMilli, DiscRadiusMilli + 1);
                int dz = rng.Range(-DiscRadiusMilli, DiscRadiusMilli + 1);
                if ((long)dx * dx + (long)dz * dz > r2) continue;
                var cand = new StarNode { X = checked((int)(cx + dx)), Z = checked((int)(cz + dz)) };
                bool ok = true;
                foreach (var p in placed) if (DistSq(p, cand) < sep2) { ok = false; break; }
                if (!ok) continue;
                cand.Y = rng.Range(-MaxDepthMilli, MaxDepthMilli + 1);
                placed.Add(cand);
            }

            // 4. Indices grow outward from the entry star, so the last one is the exit star.
            var others = placed.GetRange(1, placed.Count - 1);
            others.Sort((a, b) =>
            {
                int c = DistSq(entry, a).CompareTo(DistSq(entry, b));
                if (c != 0) return c;
                c = a.X.CompareTo(b.X);
                return c != 0 ? c : a.Z.CompareTo(b.Z);
            });
            var local = new GalaxyMap { Version = map.Version, Seed = map.Seed };
            local.Stars.Add(entry);
            local.Stars.AddRange(others);
            for (int i = 0; i < local.Stars.Count; i++) local.Stars[i].Index = i;

            // 5. Lanes inside the sector, built exactly like sector 0's on local indices.
            BuildLanes(local, ref rng);

            // 6. Into the map, with global indices, names and star kinds from the world generator.
            for (int i = 0; i < local.Stars.Count; i++)
            {
                var star = local.Stars[i];
                star.Index = first + i;
                var layout = WorldGenerator.Generate(map.Seed, star.Index, WorldGenerator.CurrentVersion).Layout;
                star.Name = layout.Name;
                star.StarKind = layout.StarKind;
                map.Stars.Add(star);
            }
            NumberRepeatedNames(map, first);
            foreach (var l in local.Lanes) map.Lanes.Add(new[] { l[0] + first, l[1] + first });
            var gate = new[] { prev.ExitStar, first };
            map.Lanes.Add(gate);
            map.GateLanes.Add(gate);
            map.Lanes.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1].CompareTo(b[1]));
            map.Sectors.Add(new SectorInfo
            {
                Index = s,
                CenterX = checked((int)cx),
                CenterZ = checked((int)cz),
                EntryStar = EntryStarOf(s),
                ExitStar = ExitStarOf(s),
            });
        }

        /// <summary>
        /// Numbers stars from <paramref name="from"/> on whose generated name an earlier star of the
        /// map already uses ("Kepra II", "Kepra III", ...). Earlier stars are never renamed, so sector
        /// 0 keeps the names it had before sectors existed.
        /// </summary>
        private static void NumberRepeatedNames(GalaxyMap map, int from)
        {
            for (int i = from; i < map.Stars.Count; i++)
            {
                string name = map.Stars[i].Name;
                int earlier = 0;
                for (int j = 0; j < i; j++)
                {
                    string other = map.Stars[j].Name;
                    if (other == name || other.StartsWith(name + " ", StringComparison.Ordinal)) earlier++;
                }
                if (earlier > 0) map.Stars[i].Name = name + " " + Roman(earlier + 1);
            }
        }

        private static string Roman(int number)
        {
            if (number <= 0 || number > 3999) return number.ToString();
            int[] values = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
            string[] numerals = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < values.Length; i++)
                while (number >= values[i]) { sb.Append(numerals[i]); number -= values[i]; }
            return sb.ToString();
        }

        private static void BuildLanes(GalaxyMap map, ref Rng rng)
        {
            int n = map.Stars.Count;
            var degree = new int[n];
            var lanes = new List<int[]>();

            // Spanning tree (Prim) with a degree cap. Home to its nearest star comes first: saves from
            // v0.1.x may already have system 1 open, so that lane must always exist.
            var inTree = new bool[n];
            inTree[0] = true; inTree[1] = true;
            AddLane(lanes, degree, 0, 1);
            for (int added = 2; added < n; added++)
            {
                int bestU = -1, bestV = -1;
                long bestD = long.MaxValue;
                for (int u = 0; u < n; u++)
                {
                    if (!inTree[u] || degree[u] >= MaxLanesPerStar) continue;
                    for (int v = 0; v < n; v++)
                    {
                        if (inTree[v]) continue;
                        long d = DistSq(map.Stars[u], map.Stars[v]);
                        // Strict '<' with ascending u, v gives a total order on ties.
                        if (d < bestD) { bestD = d; bestU = u; bestV = v; }
                    }
                }
                inTree[bestV] = true;
                AddLane(lanes, degree, bestU, bestV);
            }

            // Extra short lanes so most stars offer a choice of route. First give every dead end a
            // second lane where a clean one exists, then occasionally a third.
            for (int u = 0; u < n; u++)
                if (degree[u] < 2) TryAddNearest(map, lanes, degree, u, MaxLanesPerStar);
            for (int u = 0; u < n; u++)
                if (degree[u] == 2 && rng.Chance(450)) TryAddNearest(map, lanes, degree, u, 3);

            lanes.Sort((a, b) => a[0] != b[0] ? a[0].CompareTo(b[0]) : a[1].CompareTo(b[1]));
            map.Lanes = lanes;
        }

        private static void AddLane(List<int[]> lanes, int[] degree, int a, int b)
        {
            lanes.Add(new[] { Math.Min(a, b), Math.Max(a, b) });
            degree[a]++;
            degree[b]++;
        }

        /// <summary>Links star u to its nearest star that can take another lane cleanly, if any.</summary>
        private static void TryAddNearest(GalaxyMap map, List<int[]> lanes, int[] degree, int u, int otherDegreeBelow)
        {
            int n = map.Stars.Count;
            long max2 = (long)MaxLaneMilli * MaxLaneMilli;
            int best = -1;
            long bestD = long.MaxValue;
            for (int v = 0; v < n; v++)
            {
                if (v == u || degree[v] >= otherDegreeBelow || degree[v] >= MaxLanesPerStar) continue;
                if (HasLane(lanes, u, v)) continue;
                long d = DistSq(map.Stars[u], map.Stars[v]);
                if (d > max2 || d >= bestD) continue;
                if (!IsClean(map, lanes, u, v)) continue;
                best = v; bestD = d;
            }
            if (best >= 0 && degree[u] < MaxLanesPerStar) AddLane(lanes, degree, u, best);
        }

        private static bool HasLane(List<int[]> lanes, int a, int b)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            foreach (var l in lanes) if (l[0] == lo && l[1] == hi) return true;
            return false;
        }

        /// <summary>A lane is clean when it crosses no other lane and passes no other star too closely.</summary>
        private static bool IsClean(GalaxyMap map, List<int[]> lanes, int u, int v)
        {
            var a = map.Stars[u];
            var b = map.Stars[v];
            foreach (var l in lanes)
            {
                if (l[0] == u || l[0] == v || l[1] == u || l[1] == v) continue;
                if (SegmentsCross(a, b, map.Stars[l[0]], map.Stars[l[1]])) return false;
            }
            long dx = b.X - a.X, dz = b.Z - a.Z;
            long len2 = dx * dx + dz * dz;
            long len = ISqrt(len2);
            foreach (var s in map.Stars)
            {
                if (s.Index == u || s.Index == v) continue;
                long sx = s.X - a.X, sz = s.Z - a.Z;
                long dot = sx * dx + sz * dz;
                if (dot <= 0 || dot >= len2) continue;
                long cross = Math.Abs(dx * sz - dz * sx);
                if (cross < (long)LaneClearanceMilli * len) return false;
            }
            return true;
        }

        private static int Orient(StarNode p, StarNode q, StarNode r)
        {
            long v = (long)(q.X - p.X) * (r.Z - p.Z) - (long)(q.Z - p.Z) * (r.X - p.X);
            return v > 0 ? 1 : v < 0 ? -1 : 0;
        }

        private static bool SegmentsCross(StarNode a, StarNode b, StarNode c, StarNode d)
        {
            int o1 = Orient(a, b, c), o2 = Orient(a, b, d), o3 = Orient(c, d, a), o4 = Orient(c, d, b);
            return o1 * o2 < 0 && o3 * o4 < 0;
        }

        internal static long DistSq(StarNode a, StarNode b)
        {
            long dx = a.X - b.X, dz = a.Z - b.Z;
            return dx * dx + dz * dz;
        }

        /// <summary>Integer square root, rounded down.</summary>
        public static long ISqrt(long n)
        {
            if (n <= 0) return 0;
            const long Max = 3_037_000_499L;   // floor(sqrt(long.MaxValue)); larger roots overflow when squared
            // The double estimate is only a starting point; the loops make the result exact.
            long x = Math.Min((long)Math.Sqrt(n), Max);
            while (x * x > n) x--;
            while (x < Max && (x + 1) * (x + 1) <= n) x++;
            return x;
        }

        /// <summary>Checks the sector invariants. Returns null when valid.</summary>
        public static string Validate(GalaxyMap map)
        {
            if (map == null || map.Stars == null || map.Lanes == null) return "missing data";
            int n = map.Stars.Count;
            if (n != SectorSize) return "wrong number of stars";
            for (int i = 0; i < n; i++)
            {
                var s = map.Stars[i];
                if (s == null || s.Index != i) return "star indices are not 0..N-1";
                if (string.IsNullOrEmpty(s.Name)) return "star without a name";
                if (s.Y < -MaxDepthMilli || s.Y > MaxDepthMilli) return "depth offset out of range";
            }
            var h = map.Stars[0];
            if (h.X != 0 || h.Z != 0 || h.Y != 0) return "home is not at the origin";
            long sep2 = (long)MinSeparationMilli * MinSeparationMilli;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (DistSq(map.Stars[i], map.Stars[j]) < sep2) return "stars " + i + " and " + j + " are too close";
            for (int i = 2; i < n; i++)
                if (DistSq(h, map.Stars[i]) < DistSq(h, map.Stars[i - 1])) return "indices do not grow outward";

            var degree = new int[n];
            for (int k = 0; k < map.Lanes.Count; k++)
            {
                var l = map.Lanes[k];
                if (l == null || l.Length != 2) return "malformed lane";
                if (l[0] == l[1]) return "self lane";
                if (l[0] > l[1]) return "lane not ordered";
                if (l[0] < 0 || l[1] >= n) return "lane to an unknown star";
                if (k > 0)
                {
                    var p = map.Lanes[k - 1];
                    if (p[0] == l[0] && p[1] == l[1]) return "duplicate lane";
                    if (p[0] > l[0] || (p[0] == l[0] && p[1] > l[1])) return "lanes not sorted";
                }
                degree[l[0]]++;
                degree[l[1]]++;
            }
            for (int i = 0; i < n; i++) if (degree[i] > MaxLanesPerStar) return "star " + i + " has too many lanes";
            if (!map.AreLinked(0, 1)) return "lane 0-1 missing";
            for (int i = 1; i < n; i++) if (map.Hops(0, i) < 0) return "star " + i + " is unreachable";
            return null;
        }

        /// <summary>
        /// Checks one sector of a multi-sector map: its stars, its place among the earlier sectors, its
        /// own lanes and its gate lane. Returns null when valid.
        /// </summary>
        public static string ValidateSector(GalaxyMap map, int sector)
        {
            if (map == null || map.Stars == null || map.Lanes == null || map.Sectors == null || map.GateLanes == null) return "missing data";
            if (sector < 0 || sector >= map.Sectors.Count) return "unknown sector";
            int first = sector * SectorSize, end = first + SectorSize;
            if (map.Stars.Count < end) return "sector stars missing";
            var info = map.Sectors[sector];
            if (info.Index != sector || info.EntryStar != first || info.ExitStar != end - 1) return "sector record is wrong";

            long r2 = (long)DiscRadiusMilli * DiscRadiusMilli;
            long sep2 = (long)MinSeparationMilli * MinSeparationMilli;
            var centre = new StarNode { X = info.CenterX, Z = info.CenterZ };
            for (int i = first; i < end; i++)
            {
                var s = map.Stars[i];
                if (s == null || s.Index != i) return "star indices are not global";
                if (string.IsNullOrEmpty(s.Name)) return "star without a name";
                if (s.Y < -MaxDepthMilli || s.Y > MaxDepthMilli) return "depth offset out of range";
                if (DistSq(centre, s) > r2) return "star " + i + " lies outside its sector";
                for (int j = 0; j < end; j++)
                    if (j != i && DistSq(map.Stars[j], s) < sep2) return "stars " + j + " and " + i + " are too close";
            }
            var entry = map.Stars[first];
            for (int i = first + 2; i < end; i++)
                if (DistSq(entry, map.Stars[i]) < DistSq(entry, map.Stars[i - 1])) return "indices do not grow outward";
            long apart = 2L * DiscRadiusMilli + MinSeparationMilli;
            for (int t = 0; t < sector; t++)
            {
                long dx = (long)info.CenterX - map.Sectors[t].CenterX, dz = (long)info.CenterZ - map.Sectors[t].CenterZ;
                if (dx * dx + dz * dz < apart * apart) return "sector overlaps sector " + t;
            }

            // Lanes inside the sector connect all of it; only gate lanes leave it.
            var degree = new int[SectorSize];
            var adjacent = new List<int>[SectorSize];
            for (int i = 0; i < SectorSize; i++) adjacent[i] = new List<int>();
            foreach (var l in map.Lanes)
            {
                bool inA = l[0] >= first && l[0] < end, inB = l[1] >= first && l[1] < end;
                if (inA && inB)
                {
                    degree[l[0] - first]++; degree[l[1] - first]++;
                    adjacent[l[0] - first].Add(l[1] - first);
                    adjacent[l[1] - first].Add(l[0] - first);
                }
                else if ((inA || inB) && !map.IsGateLane(l[0], l[1])) return "lane " + l[0] + "-" + l[1] + " leaves the sector";
            }
            for (int i = 0; i < SectorSize; i++) if (degree[i] > MaxLanesPerStar) return "star " + (first + i) + " has too many lanes";
            if (!map.AreLinked(first, first + 1)) return "entry lane missing";
            var seen = new bool[SectorSize];
            var queue = new Queue<int>();
            seen[0] = true;
            queue.Enqueue(0);
            int reached = 1;
            while (queue.Count > 0)
                foreach (int next in adjacent[queue.Dequeue()])
                    if (!seen[next]) { seen[next] = true; reached++; queue.Enqueue(next); }
            if (reached != SectorSize) return "sector is not connected";

            foreach (var g in map.GateLanes)
            {
                bool touches = (g[0] >= first && g[0] < end) || (g[1] >= first && g[1] < end);
                if (!touches) continue;
                bool fromPrevious = sector > 0 && g[0] == ExitStarOf(sector - 1) && g[1] == first;
                bool toNext = g[0] == ExitStarOf(sector) && g[1] == EntryStarOf(sector + 1);
                if (!fromPrevious && !toNext) return "gate lane " + g[0] + "-" + g[1] + " does not join consecutive sectors";
                if (!map.AreLinked(g[0], g[1])) return "gate lane missing from the lanes";
            }
            if (sector > 0 && !map.IsGateLane(ExitStarOf(sector - 1), first)) return "gate lane from the previous sector missing";
            return null;
        }
    }
}
