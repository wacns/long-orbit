using System;
using System.Collections.Generic;

namespace Frontier.Core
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
    /// The star systems of one sector and the jump lanes between them. Generated on demand from the
    /// universe seed, never saved. Star 0 is the home system; indices grow outward from it.
    /// </summary>
    public sealed class GalaxyMap
    {
        public int Version;
        public List<StarNode> Stars = new List<StarNode>();
        /// <summary>Each lane is {a, b} with a &lt; b; the list is sorted by a, then b.</summary>
        public List<int[]> Lanes = new List<int[]>();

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

        /// <summary>Fewest lanes between two stars; 0 for the same star, -1 if unreachable or unknown.</summary>
        public int Hops(int from, int to)
        {
            int n = Stars.Count;
            if (from < 0 || to < 0 || from >= n || to >= n) return -1;
            if (from == to) return 0;
            var dist = new int[n];
            for (int i = 0; i < n; i++) dist[i] = -1;
            var queue = new Queue<int>();
            dist[from] = 0;
            queue.Enqueue(from);
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                foreach (int next in Neighbours(cur))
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

        private const long StreamGalaxy = 0x474C5859;   // "GLXY"
        private const int MaxAttempts = 200000;

        public static GalaxyMap Generate(long seed, int version)
        {
            var rng = new Rng(Rng.Hash(seed, StreamGalaxy, 0, version));
            var map = new GalaxyMap { Version = version };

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
            return map;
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
    }
}
