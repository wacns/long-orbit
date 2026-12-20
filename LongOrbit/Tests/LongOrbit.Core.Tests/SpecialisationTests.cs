using System.Text.Json;
using Xunit;

namespace LongOrbit.Core.Tests
{
    public class SpecialisationTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        [Fact]
        public void FocusRaisesOneKindOfWorkAndLowersTheOtherTwo()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 5, T0);
            Assert.Equal(1000, g.FocusFactor(Focus.None, Focus.Mining));
            Assert.Equal(1300, g.FocusFactor(Focus.Mining, Focus.Mining));
            Assert.Equal(850, g.FocusFactor(Focus.Mining, Focus.Industry));
            Assert.Equal(850, g.FocusFactor(Focus.Mining, Focus.Science));
            Assert.Equal(1300, g.FocusFactor(Focus.Science, Focus.Science));
            Assert.Equal(850, g.FocusFactor(Focus.Science, Focus.Mining));
        }

        private static Game AtEndOfContracts(out long now)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 7, T0);
            now = T0 + 1000;
            g.State.ContractIndex = g.Config.Contracts.Count - 1;
            // Make the last authored contract claimable: it asks for five colonies.
            for (int i = 0; i < 5; i++) g.State.Colonies.Add(new Colony { Id = 1000 + i, BodyId = WorldGenerator.BodyId(0, 1) });
            return g;
        }

        [Fact]
        public void CommissionsFollowTheLastContractAndNeverRunOut()
        {
            long now;
            var g = AtEndOfContracts(out now);
            Assert.False(g.InCommissions);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.True(g.InCommissions);

            var first = g.CurrentContract();
            Assert.True(first.IsCommission);
            Assert.Equal("Alloy Shipment", first.Title);
            Assert.Equal(0, first.Progress(g)[0]);
            Assert.Equal(150, first.Progress(g)[1]);
            Assert.False(g.ContractReady());
            Assert.Equal(Err.PrerequisiteMissing, g.ClaimContract(now));

            // Progress counts only what happens after the commission started.
            g.State.Stats.AlloyDelivered += 149 * Units.Alloy;
            Assert.Equal(149, g.CurrentContract().Progress(g)[0]);
            Assert.False(g.ContractReady());
            g.State.Stats.AlloyDelivered += 1 * Units.Alloy;
            Assert.True(g.ContractReady());
            long credits = g.State.Credits;
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(credits + 1200 * Units.Credits, g.State.Credits);

            // The next one is a different kind and starts from zero again.
            var second = g.CurrentContract();
            Assert.Equal("Ore Quota", second.Title);
            Assert.Equal(0, second.Progress(g)[0]);

            // Cycle through a full round: the same kinds come back larger.
            for (int i = 0; i < 3; i++)
            {
                var c = g.CurrentContract();
                Satisfy(g, c);
                Assert.Equal(Err.Ok, g.ClaimContract(now));
            }
            var again = g.CurrentContract();
            Assert.Equal("Alloy Shipment II", again.Title);
            Assert.True(again.Progress(g)[1] > 150);
            Assert.True(again.RewardCredits > 1200);
        }

        private static void Satisfy(Game g, ContractDef c)
        {
            long missing = c.Progress(g)[1] - c.Progress(g)[0];
            if (c.Title.StartsWith("Alloy")) g.State.Stats.AlloyDelivered += missing * Units.Alloy;
            else if (c.Title.StartsWith("Ore")) g.State.Stats.OreExtracted += missing * Units.Ore;
            else if (c.Title.StartsWith("Trade")) g.State.Stats.CreditsIncome += missing * Units.Credits;
            else g.State.Stats.DataProduced += missing * Units.Data;
            Assert.True(g.ContractReady(), c.Title);
        }

        [Fact]
        public void CommissionTargetsStayWithinBoundsForThousandsOfRounds()
        {
            long now;
            var g = AtEndOfContracts(out now);
            g.State.ContractIndex = g.Config.Contracts.Count + 4 * 500;
            var c = g.CurrentContract();
            Assert.True(c.Progress(g)[1] > 0);
            Assert.True(c.RewardCredits > 0);
        }

        [Fact]
        public void AnOldSavePastTheLastContractStartsCountingFromWhenItLoads()
        {
            long now;
            var g = AtEndOfContracts(out now);
            g.State.ContractIndex = g.Config.Contracts.Count;   // finished every contract
            g.State.CommissionFor = 0;                            // written before commissions existed
            g.State.Stats.AlloyDelivered = 5000 * Units.Alloy;    // lots of history
            var copy = JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(g.State, Json), Json);
            var loaded = Game.FromState(GameConfig.CreateDefault(), copy);
            Assert.True(loaded.CurrentContract().IsCommission);
            Assert.Equal(0, loaded.CurrentContract().Progress(loaded)[0]);
            Assert.False(loaded.ContractReady());
        }

        [Fact]
        public void CommissionSnapshotSurvivesSaveAndLoad()
        {
            long now;
            var g = AtEndOfContracts(out now);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            g.State.Stats.AlloyDelivered += 60 * Units.Alloy;
            var copy = JsonSerializer.Deserialize<GameState>(JsonSerializer.Serialize(g.State, Json), Json);
            var loaded = Game.FromState(GameConfig.CreateDefault(), copy);
            Assert.Equal(60, loaded.CurrentContract().Progress(loaded)[0]);
        }
    }
}
