using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>Public, non-economic description of a body: what the player can see before a survey.</summary>
    public sealed class BodyLayout
    {
        public int Id;
        public int Slot;
        public string Name;
        public int OrbitMilli;       // orbit radius in thousandths of a view unit
        public int SizeMilli;        // body radius in thousandths of a view unit
        public int PhaseMilli;       // starting position along the orbit, 0..999
        public int OrbitPeriodSec;   // illustrative, not physical
        public long VisualSeed;      // decorative seed, separate from the economic stream
        public bool HasRing;
    }

    public sealed class BodyTraits
    {
        public BodyType Type;
        public bool Colonizable;
        public int OreRichness;
        public int Solar;
        public int RefineBonus;
        public int LabBonus;
        public int PowerUpkeep;
        public int Slots;
    }

    public sealed class SystemLayout
    {
        public int Index;
        public string Name;
        public int StarKind;         // 0 yellow, 1 orange, 2 blue-white, 3 red
        public List<BodyLayout> Bodies = new List<BodyLayout>();
    }

    public sealed class GeneratedSystem
    {
        public SystemLayout Layout;
        public List<BodyTraits> Traits = new List<BodyTraits>();
    }

    /// <summary>
    /// Versioned deterministic generation. Same seed, system index and version always produce the
    /// same system. Economic traits use a different hash stream from the decorative seed.
    /// PROTOTYPE STUB: in the authoritative release (M5) the economic stream is derived from a
    /// server-held secret, so traits cannot be predicted on the device before a survey.
    /// </summary>
    public static class WorldGenerator
    {
        public const int CurrentVersion = 1;
        public const int SlotBits = 16;
        public const int MinBodies = 3;
        public const int MaxBodies = 5;
        public const int OrbitBaseMilli = 3000;
        // Step minus jitter (1600) is at least two maximum radii, so neighbours can never overlap.
        public const int OrbitStepMilli = 1900;
        public const int OrbitJitterMilli = 300;
        public const int MaxSizeMilli = 800;

        private const long StreamEconomy = 0x45434F4E;  // "ECON"
        private const long StreamVisual = 0x56495355;   // "VISU"
        private const long StreamNames = 0x4E414D45;    // "NAME"

        private static readonly string[] SyllA = { "Ke", "Vo", "Ta", "Ly", "Or", "Zan", "Mi", "Hel", "Dra", "Sy", "Ar", "Ny", "Qua", "El", "Ru", "Bas" };
        private static readonly string[] SyllB = { "pra", "stan", "rith", "vel", "dor", "mar", "lis", "kon", "the", "ris", "nox", "bel", "tur", "sha", "lun", "dey" };
        private static readonly string[] SyllC = { "", "", "", "a", "is", "os", "ia", "on", "e", "ar" };

        public static int BodyId(int systemIndex, int slot) { return systemIndex * SlotBits + slot; }
        public static int SystemOf(int bodyId) { return bodyId / SlotBits; }
        public static int SlotOf(int bodyId) { return bodyId % SlotBits; }

        public static GeneratedSystem Generate(long seed, int systemIndex, int version)
        {
            // Only one version exists so far. A future version must keep this branch intact so
            // already-discovered systems regenerate identically.
            var econ = new Rng(Rng.Hash(seed, StreamEconomy, systemIndex, version));
            var vis = new Rng(Rng.Hash(seed, StreamVisual, systemIndex, version));
            var names = new Rng(Rng.Hash(seed, StreamNames, systemIndex, version));

            var result = new GeneratedSystem { Layout = new SystemLayout { Index = systemIndex } };
            result.Layout.Name = MakeName(ref names);
            result.Layout.StarKind = systemIndex == 0 ? 0 : vis.Range(1, 4);

            int count = systemIndex == 0 ? (econ.Chance(500) ? 4 : 3) : econ.Range(MinBodies, MaxBodies + 1);

            var types = new BodyType[count];
            for (int i = 0; i < count; i++)
            {
                if (systemIndex == 0 && i == 0) types[i] = BodyType.Rocky;        // guaranteed early ore
                else if (systemIndex == 0 && i == 1) types[i] = BodyType.Desert;  // guaranteed cheap power
                else types[i] = PickType(ref econ, systemIndex == 0);
            }

            // Invariant: every system offers at least one colonizable world with workable ore.
            bool viable = false;
            for (int i = 0; i < count; i++) if (types[i] == BodyType.Rocky || types[i] == BodyType.Volcanic || types[i] == BodyType.Frozen) viable = true;
            if (!viable) types[0] = BodyType.Rocky;

            var usedNames = new HashSet<string> { result.Layout.Name };
            for (int i = 0; i < count; i++)
            {
                int slot = i + 1;
                var traits = MakeTraits(types[i], ref econ);
                result.Traits.Add(traits);

                string name = MakeName(ref names);
                while (!usedNames.Add(name)) name = MakeName(ref names);

                var body = new BodyLayout
                {
                    Id = BodyId(systemIndex, slot),
                    Slot = slot,
                    Name = name,
                    OrbitMilli = OrbitBaseMilli + OrbitStepMilli * i + vis.Range(0, OrbitJitterMilli + 1),
                    SizeMilli = types[i] == BodyType.GasGiant ? vis.Range(700, MaxSizeMilli + 1) : vis.Range(420, 620),
                    PhaseMilli = vis.Range(0, 1000),
                    OrbitPeriodSec = 240 + 150 * i + vis.Range(0, 60),
                    VisualSeed = (long)(vis.NextU64() >> 1),
                    HasRing = types[i] == BodyType.GasGiant && vis.Chance(600),
                };
                result.Layout.Bodies.Add(body);
            }
            return result;
        }

        private static BodyType PickType(ref Rng r, bool home)
        {
            int roll = r.Range(0, 100);
            if (home)
            {
                // The two starter worlds are fixed; the rest add variety.
                if (roll < 30) return BodyType.Frozen;
                if (roll < 55) return BodyType.Ocean;
                if (roll < 80) return BodyType.Volcanic;
                return BodyType.GasGiant;
            }
            if (roll < 22) return BodyType.Rocky;
            if (roll < 40) return BodyType.Desert;
            if (roll < 58) return BodyType.Frozen;
            if (roll < 72) return BodyType.Ocean;
            if (roll < 88) return BodyType.Volcanic;
            return BodyType.GasGiant;
        }

        private static BodyTraits MakeTraits(BodyType type, ref Rng r)
        {
            var t = new BodyTraits { Type = type, Colonizable = true, RefineBonus = 1000, LabBonus = 1000, PowerUpkeep = 1000, Slots = 4 };
            switch (type)
            {
                case BodyType.Rocky: t.OreRichness = Step(ref r, 1300, 1700); t.Solar = Step(ref r, 800, 1000); break;
                case BodyType.Desert: t.OreRichness = Step(ref r, 500, 800); t.Solar = Step(ref r, 1500, 1900); break;
                case BodyType.Frozen: t.OreRichness = Step(ref r, 700, 1000); t.Solar = Step(ref r, 500, 700); t.LabBonus = 1500; break;
                case BodyType.Ocean: t.OreRichness = Step(ref r, 400, 600); t.Solar = Step(ref r, 1000, 1200); t.LabBonus = 1200; t.Slots = 5; break;
                case BodyType.Volcanic: t.OreRichness = Step(ref r, 1600, 2000); t.Solar = Step(ref r, 600, 800); t.RefineBonus = 1300; t.PowerUpkeep = 1300; break;
                default:
                    // Gas giants need orbital platforms, which are a later feature (spec section 5).
                    t.Colonizable = false; t.OreRichness = 0; t.Solar = 0; t.Slots = 0;
                    break;
            }
            return t;
        }

        /// <summary>Value in [min, max] rounded to 50 permille so traits read cleanly as percentages.</summary>
        private static int Step(ref Rng r, int min, int max) { return min + 50 * r.Range(0, (max - min) / 50 + 1); }

        private static string MakeName(ref Rng r)
        {
            return SyllA[r.Range(0, SyllA.Length)] + SyllB[r.Range(0, SyllB.Length)] + SyllC[r.Range(0, SyllC.Length)];
        }

        /// <summary>Checks the generation invariants from spec section 5. Returns null when valid.</summary>
        public static string Validate(GeneratedSystem s)
        {
            var bodies = s.Layout.Bodies;
            if (bodies.Count < MinBodies || bodies.Count > MaxBodies) return "body count out of range";
            if (bodies.Count != s.Traits.Count) return "layout and traits differ in length";
            var ids = new HashSet<int>();
            var names = new HashSet<string>();
            bool viable = false;
            int maxOrbit = OrbitBaseMilli + OrbitStepMilli * (MaxBodies - 1) + OrbitJitterMilli;
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                var t = s.Traits[i];
                if (!ids.Add(b.Id)) return "duplicate body id";
                if (!names.Add(b.Name)) return "duplicate body name";
                if (SystemOf(b.Id) != s.Layout.Index || SlotOf(b.Id) != b.Slot) return "body id does not encode its coordinates";
                if (b.OrbitMilli < OrbitBaseMilli || b.OrbitMilli > maxOrbit) return "orbit radius out of bounds";
                if (b.SizeMilli <= 0 || b.SizeMilli > MaxSizeMilli) return "size out of bounds";
                if (i > 0)
                {
                    var prev = bodies[i - 1];
                    if (b.OrbitMilli - prev.OrbitMilli < b.SizeMilli + prev.SizeMilli) return "neighbouring bodies can overlap";
                }
                if (t.Type == BodyType.Unknown) return "unknown body type";
                if (t.Colonizable)
                {
                    if (t.Slots < 3 || t.Slots > 5) return "slot count out of range";
                    if (t.OreRichness < 400 || t.OreRichness > 2000) return "ore richness out of range";
                    if (t.Solar < 500 || t.Solar > 1900) return "solar out of range";
                    if (t.OreRichness >= 700) viable = true;
                }
                else if (t.Slots != 0) return "non-colonizable body has slots";
            }
            if (!viable) return "no viable early resource source";
            return null;
        }
    }
}
