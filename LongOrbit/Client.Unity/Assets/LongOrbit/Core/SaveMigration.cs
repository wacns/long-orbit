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
    ///   2: v0.29.0. GameState.LaunchPending and AutopilotAtMs (the first launch and its Autopilot)
    ///      and Facility.QueuedLevels (levels bought ahead).
    /// </summary>
    public static class SaveMigration
    {
        public const int CurrentVersion = 2;

        /// <summary>
        /// Upgrades a loaded state in place from its SaveVersion to CurrentVersion. False when the
        /// version is below 1 or above CurrentVersion (the save is unusable); the state is then left as it was.
        /// </summary>
        public static bool Migrate(GameState state)
        {
            if (state == null || state.SaveVersion < 1 || state.SaveVersion > CurrentVersion) return false;
            if (state.SaveVersion == 1) V1ToV2(state);
            return state.SaveVersion == CurrentVersion;
        }

        /// <summary>
        /// v1 to v2. An older game never waits for a launch and never gets an Autopilot (its opening,
        /// if any, is played the old way: the route editor), and has no levels bought ahead.
        /// </summary>
        private static void V1ToV2(GameState s)
        {
            s.LaunchPending = false;
            s.AutopilotAtMs = 0;
            if (s.Colonies != null)
                foreach (var c in s.Colonies)
                {
                    if (c == null || c.Facilities == null) continue;
                    foreach (var f in c.Facilities)
                        if (f != null && f.QueuedLevels < 0) f.QueuedLevels = 0;
                }
            s.SaveVersion = 2;
        }
    }
}
