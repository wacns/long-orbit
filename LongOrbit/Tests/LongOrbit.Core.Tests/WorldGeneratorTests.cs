using System.Collections.Generic;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace LongOrbit.Core.Tests
{
    public class WorldGeneratorTests
    {
        private readonly ITestOutputHelper _out;

        public WorldGeneratorTests(ITestOutputHelper output) { _out = output; }

        private static string Signature(GeneratedSystem s)
        {
            var sb = new StringBuilder();
            sb.Append(s.Layout.Name).Append('/').Append(s.Layout.StarKind);
            for (int i = 0; i < s.Layout.Bodies.Count; i++)
            {
                var b = s.Layout.Bodies[i];
                var t = s.Traits[i];
                sb.Append('|').Append(b.Id).Append(':').Append(b.Name).Append(':').Append(t.Type)
                  .Append(':').Append(t.OreRichness).Append(':').Append(t.Solar).Append(':').Append(t.Slots)
                  .Append(':').Append(b.OrbitMilli).Append(':').Append(b.SizeMilli).Append(':').Append(b.VisualSeed);
            }
            return sb.ToString();
        }

        [Fact]
        public void RngSequenceIsPinned()
        {
            // SplitMix64 reference values for seed 0. If these change, every existing world changes.
            var r = new Rng(0);
            Assert.Equal(0xE220A8397B1DCDAFUL, r.NextU64());
            Assert.Equal(0x6E789E6AA1B965F4UL, r.NextU64());
            Assert.Equal(0x06C45D188009454FUL, r.NextU64());
        }

        [Fact]
        public void SameInputsAlwaysGiveTheSameSystem()
        {
            for (int seed = 0; seed < 200; seed++)
                for (int index = 0; index < 4; index++)
                    Assert.Equal(Signature(WorldGenerator.Generate(seed, index, 1)), Signature(WorldGenerator.Generate(seed, index, 1)));
        }

        [Fact]
        public void GoldenSeedSnapshotIsStable()
        {
            string home = Signature(WorldGenerator.Generate(12345, 0, 1));
            string next = Signature(WorldGenerator.Generate(12345, 1, 1));
            _out.WriteLine(home);
            _out.WriteLine(next);
            Assert.Equal(GoldenHome, home);
            Assert.Equal(GoldenNeighbour, next);
        }

        // Captured from the first verified run of generation version 1. A change here means
        // already-discovered worlds would change, which the spec forbids without a migration.
        private const string GoldenHome = "Arbela/0|1:Ellun:Rocky:1300:900:4:3204:516:2003907624576215774|2:Orthee:Desert:750:1550:4:5016:569:4157820168183531970|3:Heldor:Frozen:700:600:4:6961:544:3947554404405812518|4:Basdor:Volcanic:2000:800:4:8947:564:651565795741182705";
        private const string GoldenNeighbour = "Elvel/1|17:Lyvela:Frozen:750:500:4:3157:487:4099813490713754965|18:Orlis:GasGiant:0:0:0:5194:726:1917360251759038519|19:Tastana:Frozen:850:650:4:6943:534:3699863341726679489|20:Rudeyia:Frozen:700:500:4:8714:504:5220674667218272481";

        [Fact]
        public void EveryGeneratedSystemSatisfiesTheInvariants()
        {
            var seenTypes = new HashSet<BodyType>();
            for (int seed = 0; seed < 3000; seed++)
            {
                for (int index = 0; index < 6; index++)
                {
                    var s = WorldGenerator.Generate(seed * 7919L + 13, index, 1);
                    string problem = WorldGenerator.Validate(s);
                    Assert.True(problem == null, "seed " + seed + " system " + index + ": " + problem);
                    foreach (var t in s.Traits) seenTypes.Add(t.Type);
                }
            }
            // All six starter types actually occur.
            Assert.Equal(6, seenTypes.Count);
        }

        [Fact]
        public void HomeSystemAlwaysOffersOreAndCheapPower()
        {
            for (int seed = 0; seed < 2000; seed++)
            {
                var s = WorldGenerator.Generate(seed, 0, 1);
                Assert.Equal(BodyType.Rocky, s.Traits[0].Type);
                Assert.Equal(BodyType.Desert, s.Traits[1].Type);
                Assert.True(s.Traits[0].OreRichness >= 1300);
                Assert.True(s.Traits[1].Solar >= 1500);
            }
        }

        [Fact]
        public void DifferentSeedsAndSystemsDiffer()
        {
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 300; seed++)
                for (int index = 0; index < 3; index++)
                    seen.Add(Signature(WorldGenerator.Generate(seed, index, 1)));
            Assert.Equal(900, seen.Count);
        }

        [Fact]
        public void BodyIdsEncodeTheirCoordinates()
        {
            var ids = new HashSet<int>();
            for (int index = 0; index < 50; index++)
            {
                var s = WorldGenerator.Generate(9, index, 1);
                foreach (var b in s.Layout.Bodies)
                {
                    Assert.True(ids.Add(b.Id), "duplicate id " + b.Id);
                    Assert.Equal(index, WorldGenerator.SystemOf(b.Id));
                    Assert.Equal(b.Slot, WorldGenerator.SlotOf(b.Id));
                }
            }
        }
    }
}
