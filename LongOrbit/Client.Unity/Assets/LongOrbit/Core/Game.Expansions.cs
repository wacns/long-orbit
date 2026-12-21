using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// Expansions (v0.31.0): the endless sink after every megaproject. Each one takes
    /// ExpansionSeconds, one at a time on its own job (GameState.ExpansionEndMs), costs
    /// ExpansionGrowthPermille times the one before and adds ExpansionPermille to every ore and alloy
    /// sale and to gas, up to ExpansionMax. Until the v0.31.0 rules are switched on they stay closed.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>True when Expansions can be started: every megaproject is complete and they are on.</summary>
        public bool ExpansionsOpen() { return false; }

        /// <summary>The next Expansion's price in whole credits: ExpansionBaseCredits grown by ExpansionGrowthPermille once per Expansion done.</summary>
        public long ExpansionCredits()
        {
            return GameConfig.GrowCeil(Config.ExpansionBaseCredits, Config.ExpansionGrowthPermille, Math.Max(0, State.ExpansionsDone));
        }

        /// <summary>The Expansions' factor on sales and gas now, in permille: 1000 plus ExpansionPermille per Expansion done.</summary>
        public long ExpansionPermilleNow() { return 1000; }

        /// <summary>
        /// Starts the next Expansion (one command). PrerequisiteMissing before every megaproject is
        /// complete, Busy while one runs, MaxLevel after the last, or the usual funds errors.
        /// </summary>
        public Err StartExpansion(long nowMs) { return Err.PrerequisiteMissing; }
    }
}
