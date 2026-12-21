using System;

namespace LongOrbit.Core
{
    /// <summary>
    /// The opening that grabs (v0.29.0, rules version 14): the first launch of the starting hauler
    /// with the Autopilot as its fallback, and the breakpoints that double a facility's output (and
    /// the cargo of the routes it feeds) at levels 5 and 10, and a hauler's capacity at levels 4 and 8.
    ///
    /// The launch. A new game's starting hauler waits for the player (GameState.LaunchPending): the
    /// HUD offers a hold-to-launch control and a one-tap alternative (LaunchFirstHauler), and the
    /// route editor works as before. If the player does neither, the Autopilot launches it
    /// AutopilotDelaySeconds after the first Extractor finishes. It is a rules-side job (in
    /// NextJobEndMs), so a player who closes the app still earns while away. Any route given to
    /// any hauler ends the wait. Older saves never wait (SaveMigration).
    ///
    /// The breakpoints. GameConfig.Output and HaulerCapacity apply them, and RouteRate applies the
    /// route cargo of the source colony, so every display, the economy plan and the pacing bot see
    /// them with no other change; this file only names and finds them.
    /// </summary>
    public sealed partial class Game
    {
        // ------------------------------------------------------------------ the first launch

        /// <summary>The hauler waiting for the first launch (LaunchPending, no route, a colony has a finished Extractor); else null.</summary>
        public Ship LaunchableHauler()
        {
            if (!State.LaunchPending || FirstLaunchColony() == null) return null;
            foreach (var s in State.Ships)
                if (s.Role == ShipRole.Hauler && FindRouteByShip(s.Id) == null) return s;
            return null;
        }

        /// <summary>
        /// Launches the waiting hauler: a route from the first colony (lowest id) with a finished
        /// Extractor to the station, carrying ore. Ends the wait and cancels the Autopilot.
        /// NothingToDo when there is nothing to launch.
        /// </summary>
        public Err LaunchFirstHauler(long nowMs)
        {
            Begin(nowMs);
            var ship = LaunchableHauler();
            if (ship == null) return Err.NothingToDo;
            SetRoute(ship.Id, FirstLaunchColony().Id, 0, Res.Ore, nowMs);
            return Done();
        }

        /// <summary>When the Autopilot launches the waiting hauler (epoch ms), the same as State.AutopilotAtMs; 0 when nothing is pending.</summary>
        public long AutopilotAtMs { get { return State.AutopilotAtMs; } }

        /// <summary>The colony with the lowest id that has a finished Extractor, or null.</summary>
        private Colony FirstLaunchColony()
        {
            Colony best = null;
            foreach (var c in State.Colonies)
            {
                if (best != null && c.Id >= best.Id) continue;
                foreach (var f in c.Facilities)
                    if (f.Type == FacilityType.Extractor && f.Level > 0) { best = c; break; }
            }
            return best;
        }

        /// <summary>
        /// Called by ApplyDueJobs for every facility level that finishes, with its exact end time:
        /// the first Extractor starts the Autopilot's countdown, and a breakpoint gets its own line
        /// (in place of the routine "ready" line), also listed in report.Breakpoints.
        /// </summary>
        private void NoteOpeningFacility(Colony c, Facility f, long endMs, SettleReport report)
        {
            if (f.Type == FacilityType.Extractor && State.LaunchPending && State.AutopilotAtMs == 0 && Config.AutopilotDelaySeconds > 0)
                State.AutopilotAtMs = checked(endMs + Config.AutopilotDelaySeconds * 1000L);
            if (IsFacilityBreakpoint(f.Type, f.Level))
            {
                string line = Strings.BreakpointReached(f.Type, f.Level, BodyName(c.BodyId));
                report.Add(line, CompletionKind.Other);
                report.Breakpoints.Add(line);
                // v0.31.0: a ladder breakpoint (15, 20, 25) is also noted for the HUD's ladder banner,
                // which owns its line above; flushed into SettleReport.LadderBreakpoints by Settle.
                NoteLadderBreakpoint(c, f);
            }
        }

        // ------------------------------------------------------------------ the note for older saves

        /// <summary>True while a save brought up from before v0.29.0 still owes its player the note on the new levels.</summary>
        public bool RulesNoteDue { get { return State.RulesNoteDue; } }

        /// <summary>The player has seen the note on the new levels: it never shows again.</summary>
        public void DismissRulesNote()
        {
            if (!State.RulesNoteDue) return;
            State.RulesNoteDue = false;
            State.Revision++;
        }

        /// <summary>
        /// The Autopilot's job: when it is due, launches the waiting hauler exactly as
        /// LaunchFirstHauler would (with no settlement of its own: it runs inside one), then ends the
        /// wait whether or not there was anything left to launch. True when a route was added.
        /// </summary>
        private bool ApplyDueAutopilot(long timeMs, SettleReport report)
        {
            if (State.AutopilotAtMs <= 0 || State.AutopilotAtMs > timeMs) return false;
            long at = State.AutopilotAtMs;
            var ship = LaunchableHauler();
            var colony = FirstLaunchColony();
            bool launched = false;
            if (ship != null && colony != null)
            {
                SetRoute(ship.Id, colony.Id, 0, Res.Ore, at);
                report.Add(Strings.F("job.autopilot_launched", BodyName(colony.BodyId)), CompletionKind.Hauler);
                launched = true;
            }
            State.LaunchPending = false;
            State.AutopilotAtMs = 0;
            return launched;
        }

        // ------------------------------------------------------------------ breakpoints

        /// <summary>True when <paramref name="level"/> is a breakpoint of this facility type (never for a Depot).</summary>
        public bool IsFacilityBreakpoint(FacilityType type, int level)
        {
            if (!GameConfig.HasBreakpoints(type) || level <= 0) return false;
            FacilityDef def;
            if (Config.Facilities.TryGetValue(type, out def) && level > def.MaxLevel) return false;
            if (Config.FacilityBreakpoints == null) return false;
            foreach (int b in Config.FacilityBreakpoints) if (b == level) return true;
            return false;
        }

        /// <summary>The first breakpoint level above <paramref name="level"/> for a type that has breakpoints; 0 when none.</summary>
        public int NextFacilityBreakpoint(FacilityType type, int level)
        {
            if (!GameConfig.HasBreakpoints(type)) return 0;
            FacilityDef def;
            int max = Config.Facilities.TryGetValue(type, out def) ? def.MaxLevel : int.MaxValue;
            return NextBreakpoint(Config.FacilityBreakpoints, level, max);
        }

        /// <summary>True when <paramref name="level"/> is a hauler breakpoint.</summary>
        public bool IsHaulerBreakpoint(int level)
        {
            if (level <= 0 || level > Config.HaulerMaxLevel || Config.HaulerBreakpoints == null) return false;
            foreach (int b in Config.HaulerBreakpoints) if (b == level) return true;
            return false;
        }

        /// <summary>The first hauler breakpoint above <paramref name="level"/>; 0 when none.</summary>
        public int NextHaulerBreakpoint(int level) { return NextBreakpoint(Config.HaulerBreakpoints, level, Config.HaulerMaxLevel); }

        private static int NextBreakpoint(int[] breakpoints, int level, int maxLevel)
        {
            if (breakpoints == null) return 0;
            int next = 0;
            foreach (int b in breakpoints)
                if (b > level && b <= maxLevel && (next == 0 || b < next)) next = b;
            return next;
        }

        /// <summary>
        /// Route cargo from a location, in permille of the haulers' capacity: 1000 times
        /// BreakpointPermille for every breakpoint the source colony's highest finished Extractor
        /// (ore) or Refinery (alloy) has reached, so 1000, 2000 or 4000. From the station (loc 0) 1000.
        /// </summary>
        public int RouteCargoPermille(int fromLoc, Res res)
        {
            if (fromLoc == 0) return 1000;
            var c = FindColony(fromLoc);
            if (c == null) return 1000;
            FacilityType type = res == Res.Ore ? FacilityType.Extractor : res == Res.Alloy ? FacilityType.Refinery : FacilityType.None;
            if (type == FacilityType.None) return 1000;
            int highest = 0;
            foreach (var f in c.Facilities) if (f.Type == type && f.Level > highest) highest = f.Level;
            return (int)Math.Min(int.MaxValue, Config.ApplyBreakpoints(1000, Config.FacilityBreakpoints, highest));
        }

        /// <summary>
        /// How much more a facility makes at <paramref name="toLevel"/> than at <paramref name="fromLevel"/>,
        /// in whole percent (rounded); 0 when it makes nothing at the lower level. The output only:
        /// the route cargo an Extractor or Refinery breakpoint also doubles is not counted.
        /// </summary>
        public int FacilityGainPercent(FacilityType type, int fromLevel, int toLevel)
        {
            FacilityDef def;
            if (fromLevel <= 0 || toLevel <= fromLevel || !Config.Facilities.TryGetValue(type, out def)) return 0;
            return GainPercent(Config.Output(def, fromLevel), Config.Output(def, Math.Min(toLevel, def.MaxLevel)));
        }

        /// <summary>How much more a hauler carries at <paramref name="toLevel"/> than at <paramref name="fromLevel"/>, in whole percent (rounded).</summary>
        public int HaulerGainPercent(int fromLevel, int toLevel)
        {
            if (fromLevel <= 0 || toLevel <= fromLevel) return 0;
            return GainPercent(Config.HaulerCapacity(fromLevel), Config.HaulerCapacity(Math.Min(toLevel, Config.HaulerMaxLevel)));
        }

        private static int GainPercent(long before, long after)
        {
            if (before <= 0 || after <= before) return 0;
            return (int)Math.Min(int.MaxValue, checked(((after - before) * 100 + before / 2) / before));
        }

        // ------------------------------------------------------------------ measuring

        /// <summary>
        /// Internal credits per tick the economy earns from market sales and gas harvests, as of the
        /// last tick settled: what the sold routes (auto-sell on) delivered to the station, at the
        /// market price, plus every Gas Harvester. No relief grants and no rewards. A delivery kept at
        /// the station to fill its sell reserve counts at its market value too: it was earned, and
        /// counting it as nothing would make the rate drop to zero whenever the player keeps alloy
        /// for a purchase. Read it right after a Settle: a command rebuilds the plan, and a route
        /// assigned since has moved nothing yet. Used by the pacing simulator (PacingSim).
        /// Since v0.30.0 at the base price and harvest: the target curve measures the economy, not
        /// an Overdrive or a Trade Window the player fired.
        /// </summary>
        public long SalesPerTick()
        {
            if (Plan == null) return 0;
            long total = 0;
            checked
            {
                foreach (var rp in Plan.Routes)
                    if (rp.Sold && rp.LastMoved > 0) total += rp.LastMoved * rp.BasePrice;
                foreach (var cp in Plan.Colonies) total += cp.HarvestBase;
            }
            return total;
        }
    }
}
