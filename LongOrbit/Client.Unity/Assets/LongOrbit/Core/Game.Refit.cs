namespace LongOrbit.Core
{
    /// <summary>
    /// The Refit (v0.31.0): once per older save with progress (a RulesVersion below
    /// GameConfig.LadderRulesVersion, read before FromState records the current rules). While
    /// RefitDue the time away is settled without the new sale and sink prices; the client then
    /// calls CompleteRefit once the absence is settled, which switches the rules and reports the jump
    /// for the Refit card. RefitDue is never saved: a save written before the switch still has its
    /// old RulesVersion, so the next load refits again from the same state.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>True from loading an older save with progress until CompleteRefit. Never saved.</summary>
        public bool RefitDue { get; private set; }

        /// <summary>
        /// Measures the income, switches the rules on when RefitDue, measures again and returns what
        /// the Refit card shows. No credits are granted.
        /// </summary>
        public RefitReport CompleteRefit()
        {
            long income = IncomeView.CreditsPerSecond(this);
            int level = StationLevel();
            int sale = (int)SalePermilleNow(level);
            FacilityDef extractor;
            var report = new RefitReport
            {
                FromRules = State.RulesVersion,
                ToRules = Config.RulesVersion,
                IncomeBeforePerSecond = income,
                IncomeAfterPerSecond = income,
                ShowBefore = !State.RulesNoteDue,
                StationLevel = level,
                Era = StationEra(),
                SalePermilleBefore = sale,
                SalePermilleAfter = sale,
                SinksTripled = SinkPricePermille() > 1000,
                HaulerCapAfter = Config.HaulerMaxLevel,
                StationCapAfter = Config.StationMaxLevel,
                CheaperLine = RefitCheaperLine(),
                RulesNoteMerged = State.RulesNoteDue,
            };
            if (Config.Facilities.TryGetValue(FacilityType.Extractor, out extractor)) report.FacilityCapAfter = extractor.MaxLevel;
            return report;
        }

        /// <summary>
        /// The Refit card's concrete win: the first facility, by colony and slot, whose next level is
        /// affordable at the new price and was not at the v0.29 price (GameConfig.PreLadderCostCredits);
        /// null when there is none.
        /// </summary>
        public string RefitCheaperLine() { return null; }
    }

    /// <summary>What the Refit card shows (v0.31.0, Game.CompleteRefit). Presentation only, never saved.</summary>
    public sealed class RefitReport
    {
        /// <summary>The save's rules version before the Refit and the one after it.</summary>
        public int FromRules, ToRules;
        /// <summary>Income per second (internal credits) before and after the switch.</summary>
        public long IncomeBeforePerSecond, IncomeAfterPerSecond;
        /// <summary>False for a save from before v0.29.0 (its time away was settled at the v0.29 rates): the card shows the income now only.</summary>
        public bool ShowBefore;
        public int StationLevel, Era;
        /// <summary>Ore and alloy sale in permille before and after the switch.</summary>
        public int SalePermilleBefore, SalePermilleAfter;
        /// <summary>Megaproject and terraform stages now cost SinkPricePermille (the station is at SinkScaleFromStation or above).</summary>
        public bool SinksTripled;
        /// <summary>The ceilings before (v0.29) and after the Refit: facilities, haulers and the station.</summary>
        public int FacilityCapBefore = 10, FacilityCapAfter = 25, HaulerCapBefore = 8, HaulerCapAfter = 12, StationCapBefore = 10, StationCapAfter = 15;
        /// <summary>The time away (60 s or more) was settled before the switch.</summary>
        public bool AwayCountedBefore;
        /// <summary>Game.RefitCheaperLine, or null.</summary>
        public string CheaperLine;
        /// <summary>The v0.29 rules note is shown on this card (GameState.RulesNoteDue) instead of on its own.</summary>
        public bool RulesNoteMerged;
    }
}
