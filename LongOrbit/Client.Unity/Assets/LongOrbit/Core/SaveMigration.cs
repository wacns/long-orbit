using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Brings a loaded save up to the current save version, one step at a time (v0.29.0). A save
    /// from a later version than this build knows, or with no valid version, is refused rather than
    /// guessed at. Each step only fills in what the newer version stores; nothing the player had is
    /// changed. Game.FromState runs this first.
    ///
    /// Versions:
    ///   1: every save from v0.1.0 to v0.28.x.
    ///   2: v0.29.0. GameState.LaunchPending and AutopilotAtMs (the first launch and its Autopilot),
    ///      Facility.QueuedLevels (levels bought ahead) and GameState.RulesNoteDue (the one note on
    ///      the new levels for a game that had built something).
    ///   3: v0.30.0. Overdrive, Transients and Drift Caches (GameState.Overdrive*, TradeEndMs,
    ///      Transient*, DriftCaches, LastCatchMs, CatchesToGolden, Catch; the Stats catch counters).
    /// </summary>
    public static class SaveMigration
    {
        public const int CurrentVersion = 3;

        /// <summary>
        /// Upgrades a loaded state in place from its SaveVersion to CurrentVersion. False when the
        /// version is below 1 or above CurrentVersion (the save is unusable); the state is then left as it was.
        /// </summary>
        public static bool Migrate(GameState state)
        {
            if (state == null || state.SaveVersion < 1 || state.SaveVersion > CurrentVersion) return false;
            if (state.SaveVersion == 1) V1ToV2(state);     // sets SaveVersion = 2
            if (state.SaveVersion == 2) V2ToV3(state);     // reads the field again, so a v1 save goes 1 -> 2 -> 3
            return state.SaveVersion == CurrentVersion;
        }

        /// <summary>
        /// v1 to v2. An older game never waits for a launch and never gets an Autopilot (its opening,
        /// if any, is played the old way: the route editor), and has no levels bought ahead. A game
        /// that had built something is told once about the new levels (RulesNoteDue): its buildings
        /// keep their levels but produce at the v0.29.0 rates.
        /// </summary>
        private static void V1ToV2(GameState s)
        {
            s.LaunchPending = false;
            s.AutopilotAtMs = 0;
            bool built = false;
            if (s.Colonies != null)
                foreach (var c in s.Colonies)
                {
                    if (c == null || c.Facilities == null) continue;
                    foreach (var f in c.Facilities)
                    {
                        if (f == null) continue;
                        if (f.QueuedLevels < 0) f.QueuedLevels = 0;
                        if (f.Level > 0) built = true;
                    }
                }
            s.RulesNoteDue = built;
            s.SaveVersion = 2;
        }

        /// <summary>
        /// v2 to v3. An older game starts with every verb locked; Game.LoadVerbs unlocks what it has
        /// earned (a breakpoint, two haulers) at the moment it is loaded. Nothing is in flight. The
        /// Stats catch counters start at 0, as a file without them reads.
        /// </summary>
        private static void V2ToV3(GameState s)
        {
            s.OverdriveFromMs = 0; s.OverdriveCharge = 0; s.OverdriveEndMs = 0; s.TradeEndMs = 0;
            s.TransientsFromMs = 0; s.TransientsDecided = 0; s.TransientCaughtPlus1 = 0;
            s.DriftCaches = new List<DriftCacheState>(); s.LastCatchMs = 0; s.CatchesToGolden = 0;
            s.Catch = new TransientCatchState();
            s.SaveVersion = 3;
        }
    }
}
