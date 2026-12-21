using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>
    /// Where one breakpoint line of a settlement report happened (v0.29.1). Found is false when no
    /// built facility matches the line; then ColonyId, BodyId and Slot are -1 and Level is 0.
    /// </summary>
    public struct BreakpointSite
    {
        public bool Found;
        public int ColonyId;
        public int BodyId;
        public int Slot;
        public FacilityType Type;
        public int Level;
        /// <summary>The report line this site was resolved from.</summary>
        public string Line;
    }

    /// <summary>
    /// Maps the breakpoint lines of a SettleReport (text only) back to the facilities that reached
    /// them, so the client can pulse the right site in the world (v0.29.1 "Hands on"). Read-only:
    /// it reads the game's public state and changes nothing.
    ///
    /// For each line, in order, the colonies and their facilities are scanned in list order. A
    /// built facility of a type with breakpoints matches a breakpoint level b at or below its level
    /// when Strings.BreakpointReached(type, b, world) equals the line (ordinal). A facility exactly
    /// at b wins over one already past it (it went further in the same settlement); otherwise the
    /// first match wins. Each facility is used at most once per breakpoint level per call, so two
    /// identical lines from two facilities on one world map to two sites (identical lines mean the
    /// same level), and one facility that passes two breakpoints in one settlement (Twin Drills
    /// and Deep Bore after a long pause) resolves both.
    /// </summary>
    public static class BreakpointSites
    {
        /// <summary>One entry per report.Breakpoints line, in line order. Empty for a null report. Never throws.</summary>
        public static List<BreakpointSite> Resolve(Game g, SettleReport report)
        {
            var result = new List<BreakpointSite>();
            if (report == null || report.Breakpoints == null) return result;
            foreach (string line in report.Breakpoints)
            {
                var site = new BreakpointSite { Found = false, ColonyId = -1, BodyId = -1, Slot = -1, Type = FacilityType.None, Level = 0, Line = line };
                if (g != null && line != null && !Match(g, line, true, result, ref site)) Match(g, line, false, result, ref site);
                result.Add(site);
            }
            return result;
        }

        /// <summary>
        /// One scan for a line: <paramref name="exact"/> looks only at facilities whose level is the
        /// breakpoint, otherwise only at those already past it. Fills <paramref name="site"/> on the
        /// first unused match.
        /// </summary>
        private static bool Match(Game g, string line, bool exact, List<BreakpointSite> used, ref BreakpointSite site)
        {
            var breakpoints = g.Config != null ? g.Config.FacilityBreakpoints : null;
            var colonies = g.State != null ? g.State.Colonies : null;
            if (breakpoints == null || colonies == null) return false;
            foreach (var c in colonies)
            {
                if (c == null || c.Facilities == null) continue;
                foreach (var f in c.Facilities)
                {
                    if (f == null || f.Level < 1 || !GameConfig.HasBreakpoints(f.Type)) continue;
                    foreach (int b in breakpoints)
                    {
                        if (b > f.Level || (exact ? b != f.Level : b == f.Level)) continue;
                        if (Used(used, c.Id, f.Slot, b)) continue;
                        if (!g.IsFacilityBreakpoint(f.Type, b)) continue;
                        if (!string.Equals(Strings.BreakpointReached(f.Type, b, g.BodyName(c.BodyId)), line, StringComparison.Ordinal)) continue;
                        site.Found = true;
                        site.ColonyId = c.Id;
                        site.BodyId = c.BodyId;
                        site.Slot = f.Slot;
                        site.Type = f.Type;
                        site.Level = b;
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool Used(List<BreakpointSite> sites, int colonyId, int slot, int level)
        {
            foreach (var s in sites) if (s.Found && s.ColonyId == colonyId && s.Slot == slot && s.Level == level) return true;
            return false;
        }
    }
}
