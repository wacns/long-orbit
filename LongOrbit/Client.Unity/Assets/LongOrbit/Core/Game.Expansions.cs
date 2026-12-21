using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// Expansions (v0.31.0): the endless sink after every megaproject. Each one takes
    /// ExpansionSeconds, one at a time on its own job (GameState.ExpansionEndMs), costs
    /// ExpansionGrowthPermille times the one before and adds ExpansionPermille to every ore and alloy
    /// sale and to gas, up to ExpansionMax. It finishes in the settlement's job loop at its exact
    /// end time (ApplyDueExpansion, in NextJobEndMs), so settling in pieces equals one piece.
    /// ExpansionBaseCredits 0 keeps them closed.
    /// </summary>
    public sealed partial class Game
    {
        /// <summary>True when Expansions can be started: they are on and every megaproject is complete.</summary>
        public bool ExpansionsOpen()
        {
            if (Config.ExpansionBaseCredits <= 0 || Config.ExpansionMax <= 0 || Config.Megaprojects.Count == 0) return false;
            foreach (var def in Config.Megaprojects) if (!MegaprojectComplete(def.Id)) return false;
            return true;
        }

        /// <summary>The next Expansion's price in whole credits: ExpansionBaseCredits grown by ExpansionGrowthPermille once per Expansion done.</summary>
        public long ExpansionCredits()
        {
            return GameConfig.GrowCeil(Config.ExpansionBaseCredits, Config.ExpansionGrowthPermille, Math.Max(0, State.ExpansionsDone));
        }

        /// <summary>The Expansions' factor on sales and gas now, in permille: 1000 plus ExpansionPermille per Expansion done (at most ExpansionMax).</summary>
        public long ExpansionPermilleNow()
        {
            int done = Math.Min(Math.Max(0, State.ExpansionsDone), Math.Max(0, Config.ExpansionMax));
            return 1000L + (long)Math.Max(0, Config.ExpansionPermille) * done;
        }

        /// <summary>True while an Expansion is under way.</summary>
        public bool ExpansionRunning() { return State.ExpansionEndMs > 0; }

        /// <summary>
        /// Starts the next Expansion (one command), paid at once and counted as invested.
        /// PrerequisiteMissing before every megaproject is complete, Busy while one runs, MaxLevel
        /// after the last, or the usual funds errors. A refused start changes nothing.
        /// </summary>
        public Err StartExpansion(long nowMs)
        {
            Begin(nowMs);
            if (!ExpansionsOpen()) return Err.PrerequisiteMissing;
            if (ExpansionRunning()) return Err.Busy;
            if (State.ExpansionsDone >= Config.ExpansionMax) return Err.MaxLevel;
            long credits = ExpansionCredits();
            var funds = CheckFunds(credits, 0, 0);
            if (funds != Err.Ok) return funds;

            Spend(credits, 0, 0);
            NoteInvested(credits);
            State.ExpansionEndMs = checked(nowMs + Math.Max(1, Config.ExpansionSeconds) * 1000L);
            return Done();
        }

        /// <summary>
        /// The Expansion job (called from ApplyDueJobs): when it is due, one more Expansion is done
        /// and every sale rises from that tick. True when rates changed.
        /// </summary>
        private bool ApplyDueExpansion(long timeMs, SettleReport report)
        {
            if (State.ExpansionEndMs <= 0 || State.ExpansionEndMs > timeMs) return false;
            State.ExpansionEndMs = 0;
            State.ExpansionsDone++;
            report.Add(Strings.F("job.expansion_done", State.ExpansionsDone, Config.ExpansionPermille / 10), CompletionKind.Megaproject);
            return true;
        }
    }
}
