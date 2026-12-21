namespace LongOrbit.Core
{
    /// <summary>
    /// The Refit (v0.31.0): once per older save with progress (a RulesVersion below
    /// GameConfig.LadderRulesVersion, read before FromState records the current rules). While
    /// RefitDue the time away is settled without the new sale and sink prices (SalePermilleNow,
    /// SinkPricePermille and SectorDepthPermilleNow read their v0.29 values, and the levels up to 10
    /// build at their old times); nothing else of v0.31.0 can act inside an older save's settlement
    /// (no level above 10 exists, commission terms, milestone rewards, Expansions and Climb all are
    /// commands, eras are presentation). The client then calls CompleteRefit once the absence is
    /// settled, which switches the rules and reports the jump for the Refit card.
    ///
    /// RefitDue is never saved, and the state keeps its old RulesVersion until the switch: a save
    /// written before it (the app killed between load and catch-up) refits again from the same
    /// state. Settle never clears the flag.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>True from loading an older save with progress until CompleteRefit. Never saved.</summary>
        public bool RefitDue { get; private set; }

        /// <summary>When the loaded save was last settled: the Refit card says whether the time away was counted before the switch.</summary>
        private long _loadedSettledMs = -1;

        /// <summary>
        /// The Refit's condition (design 2.13), read before FromState writes the current rules: an
        /// older RulesVersion than the ladders' and some progress (a contract claimed or a colony),
        /// with rules that have the ladders.
        /// </summary>
        private static bool RefitWanted(GameConfig config, GameState state)
        {
            if (config == null || state == null || config.RulesVersion < GameConfig.LadderRulesVersion) return false;
            if (state.RulesVersion >= GameConfig.LadderRulesVersion) return false;
            return state.ContractIndex > 0 || (state.Colonies != null && state.Colonies.Count > 0);
        }

        /// <summary>
        /// Measures the income, switches the rules on when RefitDue (clears the flag, records the
        /// current RulesVersion, bumps the revision and rebuilds the plan), measures again and
        /// returns what the Refit card shows. No credits are granted. With no Refit due it changes
        /// nothing and reports the rules as they are.
        /// </summary>
        public RefitReport CompleteRefit()
        {
            bool due = RefitDue;
            int level = StationLevel();
            long before = IncomeView.CreditsPerSecond(this);
            int saleBefore = due ? 1000 : StationSalePermille(level);
            var report = new RefitReport
            {
                FromRules = State.RulesVersion,
                ToRules = Config.RulesVersion,
                IncomeBeforePerSecond = before,
                ShowBefore = !State.RulesNoteDue,
                StationLevel = level,
                SalePermilleBefore = saleBefore,
                RulesNoteMerged = State.RulesNoteDue,
                AwayCountedBefore = due && _loadedSettledMs >= 0 && State.LastSettledMs - _loadedSettledMs >= 60_000,
                HaulerCapAfter = Config.HaulerMaxLevel,
                StationCapAfter = Config.StationMaxLevel,
            };
            FacilityDef extractor;
            if (Config.Facilities.TryGetValue(FacilityType.Extractor, out extractor)) report.FacilityCapAfter = extractor.MaxLevel;
            if (due)
            {
                RefitDue = false;
                State.RulesVersion = Config.RulesVersion;
                State.Revision++;
                RebuildPlan();
                // The commissions after the one in flight were priced on load at the old sale and sink
                // prices: price them again from the basis after the switch (the one in flight keeps its terms).
                if (State.CommissionBoard != null && State.CommissionBoard.RemoveAll(t => t != null && t.Index > State.ContractIndex) > 0)
                    SetBoardTerms(false);
            }
            report.IncomeAfterPerSecond = due ? IncomeView.CreditsPerSecond(this) : before;
            report.SalePermilleAfter = StationSalePermille(level);
            report.SinksTripled = SinkPricePermille() > 1000;
            report.Era = StationEra();
            report.CheaperLine = RefitCheaperLine();
            return report;
        }

        /// <summary>
        /// The Refit card's concrete win: the first facility, by colony id and slot, whose next level
        /// (counted from the last one paid for) is affordable at the new price and was not at the
        /// v0.29 price (GameConfig.PreLadderCostCredits, with the same research discount):
        /// hud.refit.cheaper_one naming it; else the general hud.refit.cheaper line. Never null.
        /// </summary>
        public string RefitCheaperLine()
        {
            var colonies = new System.Collections.Generic.List<Colony>(State.Colonies);
            colonies.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var c in colonies)
            {
                var facilities = new System.Collections.Generic.List<Facility>(c.Facilities);
                facilities.Sort((a, b) => a.Slot.CompareTo(b.Slot));
                foreach (var f in facilities)
                {
                    FacilityDef def;
                    if (!Config.Facilities.TryGetValue(f.Type, out def)) continue;
                    int next = FacilityLevelPaid(f) + 1;
                    if (f.Level < 1 || next > def.MaxLevel || next > Config.LadderFromLevel) continue;
                    long now = FacilityCostCredits(def, next);
                    long old = Reduce(GameConfig.PreLadderCostCredits(def, next), EffectKind.FacilityCostPermille, 1);
                    if (now >= old) continue;
                    long alloy = Config.CostAlloy(def, next);
                    if (CheckFunds(now, alloy, 0) != Err.Ok || CheckFunds(old, alloy, 0) == Err.Ok) continue;
                    return Strings.F("hud.refit.cheaper_one", Strings.FacilityName(f.Type), Strings.ShortName(BodyName(c.BodyId)), next);
                }
            }
            return Strings.T("hud.refit.cheaper");
        }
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
        /// <summary>The station's ore and alloy sale in permille before (the old rules: 1000) and after the switch (Game.StationSalePermille).</summary>
        public int SalePermilleBefore, SalePermilleAfter;
        /// <summary>Megaproject and terraform stages now cost SinkPricePermille (the station is at SinkScaleFromStation or above).</summary>
        public bool SinksTripled;
        /// <summary>The ceilings before (v0.29) and after the Refit: facilities, haulers and the station.</summary>
        public int FacilityCapBefore = 10, FacilityCapAfter = 25, HaulerCapBefore = 8, HaulerCapAfter = 12, StationCapBefore = 10, StationCapAfter = 15;
        /// <summary>The time away (60 s or more since the save was last settled) was settled before the switch.</summary>
        public bool AwayCountedBefore;
        /// <summary>Game.RefitCheaperLine: a facility now affordable, or the general line. Never null.</summary>
        public string CheaperLine;
        /// <summary>The v0.29 rules note is shown on this card (GameState.RulesNoteDue) instead of on its own.</summary>
        public bool RulesNoteMerged;
    }
}
