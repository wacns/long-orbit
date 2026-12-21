using System.Collections.Generic;
using LongOrbit.Core;

namespace LongOrbit.Client
{
    /// <summary>What the guide points at.</summary>
    public enum GuideKind
    {
        /// <summary>Nothing to tap. The hint may still say what is happening (a scout on its way).</summary>
        None = 0,
        /// <summary>A HUD button, by element name.</summary>
        Button = 1,
        /// <summary>A world in the system view, by body id.</summary>
        Body = 2,
        /// <summary>A building site in the colony close-up: body id and slot.</summary>
        Site = 3,
        /// <summary>A star on the galaxy map, by star index.</summary>
        Star = 4,
    }

    /// <summary>The single next tap the guide suggests, and a one-line hint for it (from the string table).</summary>
    public sealed class GuideTarget
    {
        public static readonly GuideTarget Nothing = new GuideTarget();

        public GuideKind Kind;
        /// <summary>Element name of the HUD button (Kind Button).</summary>
        public string Button;
        /// <summary>Body id (Body, Site) or star index (Star); -1 otherwise.</summary>
        public int Id = -1;
        /// <summary>Building site (Site); -1 otherwise.</summary>
        public int Slot = -1;
        /// <summary>One line for the contract card, starting with a verb, or null.</summary>
        public string Hint;
        /// <summary>Short line shown under the world label of a world target.</summary>
        public string LabelHint;

        public bool IsWorld { get { return Kind == GuideKind.Body || Kind == GuideKind.Site || Kind == GuideKind.Star; } }

        /// <summary>Id of the world label this target belongs to (as WorldView names them), or null.</summary>
        public string LabelId
        {
            get
            {
                switch (Kind)
                {
                    case GuideKind.Body: return "body" + Id;
                    case GuideKind.Site: return "site" + Id + "_" + Slot;
                    case GuideKind.Star: return "star" + Id;
                    default: return null;
                }
            }
        }

        public bool SameAs(GuideTarget o)
        {
            return o != null && o.Kind == Kind && o.Button == Button && o.Id == Id && o.Slot == Slot && o.Hint == Hint && o.LabelHint == LabelHint;
        }

        public override string ToString()
        {
            string what = Kind == GuideKind.Button ? Button : Kind == GuideKind.Site ? Id + "/" + Slot : Kind == GuideKind.None ? "-" : Id.ToString();
            return Kind + " " + what + (Hint != null ? " \"" + Hint + "\"" : "");
        }

        public static GuideTarget Tap(string button, string hint) { return new GuideTarget { Kind = GuideKind.Button, Button = button, Hint = hint }; }

        public static GuideTarget World(GuideKind kind, int id, int slot, string hint, string labelHint)
        {
            return new GuideTarget { Kind = kind, Id = id, Slot = slot, Hint = hint, LabelHint = labelHint };
        }

        public static GuideTarget Wait(string hint) { return new GuideTarget { Kind = GuideKind.None, Hint = hint }; }
    }

    /// <summary>The HUD screen the guide reasons about. Mirrors GameApp's selection state and the HUD's route editor.</summary>
    public struct GuideUi
    {
        /// <summary>Which bottom tab is open. Kept apart from GameApp's Tab so this file needs nothing from UnityEngine.</summary>
        public GuideTab Tab;
        public int ViewSystem;
        public int SelectedBody;
        public int FocusedBody;
        public int SelectedSlot;
        public bool GalaxyOpen;
        public int SelectedStar;
        /// <summary>A modal (the welcome-back summary) covers the HUD.</summary>
        public bool ModalOpen;
        /// <summary>Ship whose route editor is open in the Fleet tab, or -1.</summary>
        public int RouteShip;
        public int RouteFrom, RouteTo;
        public Res RouteRes;
        /// <summary>
        /// The bottom tabs the HUD is not showing (v0.28.0 reveals the Research tab only once it
        /// matters), one bit per GuideTab (<see cref="TabBit"/>). 0, the default, means every tab
        /// is shown, as before v0.28.0.
        /// </summary>
        public int HiddenTabs;
        /// <summary>
        /// The scene launch ring ("launch-ring", v0.30.0) is on screen over the waiting hauler: the
        /// first launch then points at the ship itself, and names the Fleet tab as the other way.
        /// False, the default, keeps the Fleet tab's launch control as before.
        /// </summary>
        public bool LaunchRingShown;
        /// <summary>
        /// The scene launch ring can show in this app (v0.30.0 review): true in play, false in a
        /// scripted run that does not ask for it. While the first hauler waits and the player is in a
        /// colony close-up, the guide then leads back to the system view, where the ring shows, instead
        /// of to the Fleet tab. False, the default, keeps the v0.29.0 steps.
        /// </summary>
        public bool LaunchRingAvailable;

        /// <summary>True when the bottom tab is shown, so the guide may point at it.</summary>
        public bool TabShown(GuideTab tab) { return (HiddenTabs & TabBit(tab)) == 0; }

        public static int TabBit(GuideTab tab) { return 1 << (int)tab; }
    }

    public enum GuideTab { Map = 0, Colonies = 1, Fleet = 2, Research = 3, Command = 4 }

    /// <summary>
    /// First-session guidance (spec AC-15): for the authored contracts 1 to 10 (First Light to
    /// First Jump) it works out the single next tap that moves the current contract forward, and
    /// the navigation needed to reach it from wherever the player is. After the tenth contract is
    /// claimed it returns nothing at all. Pure logic over the game state and the HUD state.
    /// </summary>
    public static class Guide
    {
        /// <summary>Contracts with this index and above get no guidance (index 9 is "First Jump").</summary>
        public const int GuidedContracts = 10;

        public static GuideTarget Next(Game g, GuideUi ui)
        {
            if (g == null || ui.ModalOpen) return GuideTarget.Nothing;
            int index = g.State.ContractIndex;
            if (index < 0 || index >= GuidedContracts || index >= g.Config.Contracts.Count) return GuideTarget.Nothing;
            if (g.ContractReady()) return GuideTarget.Tap("contract-claim", Strings.T("guide.claim"));

            GuideTarget step;
            switch (index)
            {
                case 0: step = SurveyStep(g, ui); break;
                case 1: step = OutpostStep(g, ui, true); break;
                case 2: step = PowerUpStep(g, ui); break;
                case 3: step = SupplyLineStep(g, ui); break;
                case 4: step = RefineryStep(g, ui); break;
                case 5: step = AlloyRouteStep(g, ui); break;
                case 6: step = AnyResearchStep(g, ui); break;
                case 7: step = SecondHomeStep(g, ui); break;
                case 8: step = ResearchToward(g, ui, GameConfig.ResearchJumpDrive); break;
                case 9: step = JumpStep(g, ui); break;
                default: step = GuideTarget.Nothing; break;
            }
            return Shown(g, ui, step);
        }

        /// <summary>
        /// Never a tap on a hidden tab (v0.28.0): instead the step that makes it appear. The
        /// Research tab appears with the first laboratory or with data enough for a first project
        /// (NextGoals.ResearchShown), so the guide sets up a laboratory, or failing that sends the
        /// scout for data.
        /// </summary>
        private static GuideTarget Shown(Game g, GuideUi ui, GuideTarget step)
        {
            GuideTab tab;
            if (step == null || step.Kind != GuideKind.Button || !TabOfButton(step.Button, out tab) || ui.TabShown(tab)) return step;
            if (tab != GuideTab.Research) return GuideTarget.Nothing;
            var lab = LabStep(g, ui);
            if (!IsTabTap(lab) && (lab.Kind != GuideKind.None || lab.Hint != null)) return lab;
            if (g.IdleScout() != null)
            {
                var survey = SurveyForData(g, ui);
                if (survey != null && !IsTabTap(survey)) return survey;
            }
            return GuideTarget.Nothing;
        }

        private static bool IsTabTap(GuideTarget t)
        {
            GuideTab tab;
            return t != null && t.Kind == GuideKind.Button && TabOfButton(t.Button, out tab) && tab == GuideTab.Research;
        }

        /// <summary>The bottom tab a "tab-map" style button name stands for.</summary>
        public static bool TabOfButton(string button, out GuideTab tab)
        {
            tab = GuideTab.Map;
            switch (button)
            {
                case "tab-map": tab = GuideTab.Map; return true;
                case "tab-colonies": tab = GuideTab.Colonies; return true;
                case "tab-fleet": tab = GuideTab.Fleet; return true;
                case "tab-research": tab = GuideTab.Research; return true;
                case "tab-command": tab = GuideTab.Command; return true;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ contract steps

        /// <summary>Contract 1, and the way to find a new world later: survey, wait, collect.</summary>
        private static GuideTarget SurveyStep(Game g, GuideUi ui)
        {
            foreach (var m in g.State.Missions)
                if (m.Kind == MissionKind.Survey && m.State == MissionState.Arrived) return ClaimSurvey(g, ui, m);
            foreach (var m in g.State.Missions)
                if (m.Kind == MissionKind.Survey && m.State == MissionState.Traveling)
                    return GuideTarget.Wait(Strings.F("guide.survey.en_route", g.BodyName(m.TargetBodyId)));

            int system = g.IsSystemUnlocked(ui.ViewSystem) ? ui.ViewSystem : 0;
            int body = UnsurveyedBody(g, ui, system);
            if (body < 0 && system != 0) { system = 0; body = UnsurveyedBody(g, ui, 0); }
            if (body < 0) return GuideTarget.Nothing;
            if (g.IdleScout() == null) return GuideTarget.Wait(Strings.T("guide.scouts_busy"));

            var nav = ToSystemView(g, ui, system);
            if (nav != null) return nav;
            string name = g.BodyName(body);
            if (ui.SelectedBody == body) return GuideTarget.Tap("act-survey", Strings.F("guide.survey.send", name));
            return GuideTarget.World(GuideKind.Body, body, -1, Strings.F("guide.survey.tap", name), Strings.T("guide.survey.label"));
        }

        private static GuideTarget ClaimSurvey(Game g, GuideUi ui, Mission m)
        {
            int body = m.TargetBodyId;
            string name = g.BodyName(body);
            if (ui.Tab == GuideTab.Fleet && !ui.ModalOpen)
            {
                int scout = ShipNumber(g, m.ShipId, ShipRole.Scout);
                if (scout > 0) return GuideTarget.Tap("fleet-claim-" + scout, Strings.F("guide.claim_survey.fleet", name));
            }
            var nav = ToSystemView(g, ui, WorldGenerator.SystemOf(body));
            if (nav != null) return nav;
            if (ui.SelectedBody == body) return GuideTarget.Tap("act-claim-survey", Strings.F("guide.claim_survey.button", name));
            return GuideTarget.World(GuideKind.Body, body, -1, Strings.F("guide.claim_survey.tap", name), Strings.T("guide.claim_survey.label"));
        }

        /// <summary>
        /// Contract 2 (and the second colony of contract 8): pick a surveyed world and found an outpost.
        /// <paramref name="roomFor"/> names the building the new outpost makes room for ("a Refinery"), or null.
        /// </summary>
        private static GuideTarget OutpostStep(Game g, GuideUi ui, bool first, string roomFor = null)
        {
            if (g.State.Colonies.Count >= g.MaxColonies()) return GuideTarget.Nothing;
            int body = OpenWorld(g, ui);
            if (body < 0) return SurveyStep(g, ui);

            var nav = ToSystemView(g, ui, WorldGenerator.SystemOf(body));
            if (nav != null) return nav;
            string name = g.BodyName(body);
            // Settling for room: say why, since the contract card names a building, not an outpost.
            string why = roomFor == null ? null : Strings.F("guide.outpost.for", name, roomFor);
            if (ui.SelectedBody == body)
                return GuideTarget.Tap("act-outpost", why ?? Strings.F(first ? "guide.outpost.first" : "guide.outpost.second", name));
            return GuideTarget.World(GuideKind.Body, body, -1, why ?? Strings.F("guide.outpost.tap", name), Strings.T("guide.outpost.label"));
        }

        /// <summary>Contract 3: a Generator, then an Extractor.</summary>
        private static GuideTarget PowerUpStep(Game g, GuideUi ui)
        {
            FacilityType kind;
            if (!HasFacility(g, FacilityType.Generator)) kind = FacilityType.Generator;
            else if (!HasFacility(g, FacilityType.Extractor)) kind = FacilityType.Extractor;
            else return GuideTarget.Wait(Strings.T("guide.power_up.wait"));
            return BuildStep(g, ui, kind);
        }

        /// <summary>Contract 4: a hauler route carrying ore from the outpost to the station.</summary>
        private static GuideTarget SupplyLineStep(Game g, GuideUi ui)
        {
            if (HasRouteHome(g, Res.Ore)) return BreakpointStep(g, ui, GuideTarget.Wait(Strings.T("guide.supply.wait")));
            // A new game's hauler waits for its first launch (v0.29.0): the Fleet tab's launch control,
            // or since v0.30.0 the ring over the ship in the scene while that is shown.
            var waiting = g.LaunchableHauler();
            if (waiting != null)
            {
                if (ui.LaunchRingShown) return GuideTarget.Tap("launch-ring", Strings.T("guide.launch.scene"));
                // The Extractor is built in the colony close-up, so that is where a new player is when
                // the hauler starts to wait: back to the system view, where the ring stands on the ship.
                if (ui.LaunchRingAvailable && ui.Tab == GuideTab.Map && ui.FocusedBody >= 0 && ui.ViewSystem == 0 && !ui.GalaxyOpen)
                    return GuideTarget.Tap("act-back", Strings.T("guide.launch.back"));
                if (ui.Tab != GuideTab.Fleet) return GuideTarget.Tap("tab-fleet", Strings.T("guide.launch.open_fleet"));
                return GuideTarget.Tap("hauler-launch-" + ShipNumber(g, waiting.Id, ShipRole.Hauler), Strings.T("guide.launch.hold"));
            }
            var colony = ColonyWith(g, FacilityType.Extractor);
            if (colony == null) return GuideTarget.Nothing;
            return RouteStep(g, ui, Res.Ore, colony.Id);
        }

        /// <summary>
        /// The opening's first breakpoint (v0.29.0), in place of a wait: while the Extractor feeding
        /// the first ore route home is paid up to below its first breakpoint (Twin Drills, level 5),
        /// the guide leads to its upgrade button, one level per tap, and says what the breakpoint
        /// gives and what is left to pay. While the next level cannot be paid, it says so instead of
        /// pointing at a greyed-out button. Past the breakpoint (or with no such Extractor) the wait.
        /// </summary>
        private static GuideTarget BreakpointStep(Game g, GuideUi ui, GuideTarget wait)
        {
            Colony colony = null;
            Facility extractor = null;
            foreach (var c in g.State.Colonies)
            {
                if (!HasRouteFrom(g, c.Id, Res.Ore)) continue;
                foreach (var f in c.Facilities)
                    if (f.Type == FacilityType.Extractor && f.Level > 0 && (extractor == null || f.Level > extractor.Level)) extractor = f;
                if (extractor != null) { colony = c; break; }
            }
            if (extractor == null) return wait;
            int paid = g.FacilityLevelPaid(colony.Id, extractor.Slot);
            int first = GameConfig.FirstBreakpoint(g.Config.FacilityBreakpoints);
            if (first <= 0 || paid < 1 || paid >= first || g.NextFacilityBreakpoint(FacilityType.Extractor, paid) != first) return wait;

            string name = Strings.BreakpointName(FacilityType.Extractor, first);
            var all = g.QuoteFacilityUpgrade(colony.Id, extractor.Slot, first - paid);
            string total = CostText(all.Credits, all.Alloy);
            if (!g.QuoteFacilityUpgrade(colony.Id, extractor.Slot, 1).Affordable)
                return GuideTarget.Wait(Strings.F("guide.breakpoint.save", name, first, total));
            string hint = first - paid > 1 ? Strings.F("guide.breakpoint.extractor", first, name, first - paid, total)
                                           : Strings.F("guide.breakpoint.extractor_one", first, name);
            var nav = ToColony(g, ui, colony);
            if (nav != null)
            {
                // Every hop on the way says what it is for: the highlight shows where to tap.
                nav.Hint = hint;
                return nav;
            }
            if (ui.SelectedSlot == extractor.Slot) return GuideTarget.Tap("act-upgrade", hint);
            return GuideTarget.World(GuideKind.Site, colony.BodyId, extractor.Slot, hint, Strings.T("guide.breakpoint.label"));
        }

        /// <summary>A price in the HUD's words ("610 cr", "1,685 cr + 8 alloy").</summary>
        private static string CostText(long credits, long alloy)
        {
            string c = Strings.F("hud.cost.credits", Format.Compact(credits, 1));
            return alloy > 0 ? c + Strings.T("hud.cost.join") + Strings.F("hud.cost.alloy", Format.Compact(alloy, 1)) : c;
        }

        /// <summary>True when a hauler carries this cargo from the colony to the station.</summary>
        private static bool HasRouteFrom(Game g, int colonyId, Res cargo)
        {
            foreach (var r in g.State.Routes) if (r.FromLoc == colonyId && r.ToLoc == 0 && r.Resource == cargo) return true;
            return false;
        }

        /// <summary>Contract 5: build a Refinery, then wait for the alloy.</summary>
        private static GuideTarget RefineryStep(Game g, GuideUi ui)
        {
            if (HasFacility(g, FacilityType.Refinery))
                return BreakpointStep(g, ui, GuideTarget.Wait(g.CountBuiltKinds(FacilityType.Refinery) > 0
                    ? Strings.T("guide.refinery.working")
                    : Strings.T("guide.refinery.building")));
            return BuildStep(g, ui, FacilityType.Refinery);
        }

        /// <summary>Contract 6: alloy has to reach the station, usually with a second hauler.</summary>
        private static GuideTarget AlloyRouteStep(Game g, GuideUi ui)
        {
            if (HasRouteHome(g, Res.Alloy)) return BreakpointStep(g, ui, GuideTarget.Wait(Strings.T("guide.alloy.wait")));
            var colony = ColonyWith(g, FacilityType.Refinery);
            if (colony == null) return GuideTarget.Nothing;
            return RouteStep(g, ui, Res.Alloy, colony.Id);
        }

        /// <summary>
        /// Contract 7: any research project. The first one on the way to the Jump Drive when it can
        /// be started and paid for now, so this project also counts towards contract 9; otherwise
        /// the cheapest one on offer.
        /// </summary>
        private static GuideTarget AnyResearchStep(Game g, GuideUi ui)
        {
            var active = g.ActiveResearch();
            if (active != null) return GuideTarget.Wait(Strings.F("guide.research.under_way", Strings.ResearchName(active.Id)));
            var onPath = NextOnPath(g, GameConfig.ResearchJumpDrive, new HashSet<int>());
            if (onPath != null && Payable(g, onPath)) return StartResearch(ui, onPath, g);
            ResearchDef best = null;
            foreach (var def in g.Config.Research)
            {
                if (!Startable(g, def)) continue;
                if (best == null || def.CostData < best.CostData || (def.CostData == best.CostData && def.CostAlloy < best.CostAlloy)) best = def;
            }
            if (best == null) return GuideTarget.Nothing;
            return StartResearch(ui, best, g);
        }

        /// <summary>Contract 8: a second colony, then a focus for every colony.</summary>
        private static GuideTarget SecondHomeStep(Game g, GuideUi ui)
        {
            if (g.State.Colonies.Count < 2) return OutpostStep(g, ui, false);
            Colony target = null;
            foreach (var c in g.State.Colonies)
            {
                if (c.Focus != Focus.None) continue;
                // The colony on screen first, so the player is not sent away from it.
                if (target == null || c.BodyId == ui.FocusedBody) target = c;
            }
            if (target == null) return GuideTarget.Nothing;

            var nav = ToColony(g, ui, target);
            if (nav != null) return nav;
            if (ui.SelectedSlot >= 0) return GuideTarget.Tap("act-slot-back", Strings.T("guide.focus.back"));
            // The suggestion is an element-name suffix ("science"); its caption comes from the table.
            string focus = SuggestedFocus(g, target);
            return GuideTarget.Tap("focus-" + focus, Strings.F("guide.focus.give", g.BodyName(target.BodyId), Strings.T("focus." + focus)));
        }

        /// <summary>Contract 9: research the prerequisites of a project in order, then the project.</summary>
        private static GuideTarget ResearchToward(Game g, GuideUi ui, int researchId)
        {
            if (g.IsResearched(researchId)) return GuideTarget.Nothing;
            var active = g.ActiveResearch();
            if (active != null) return GuideTarget.Wait(Strings.F("guide.research.under_way", Strings.ResearchName(active.Id)));
            var next = NextOnPath(g, researchId, new HashSet<int>());
            if (next == null) return GuideTarget.Nothing;
            // A survey that has arrived holds its data until it is collected, and keeps the scout busy.
            foreach (var m in g.State.Missions)
                if (m.Kind == MissionKind.Survey && m.State == MissionState.Arrived) return ClaimSurvey(g, ui, m);
            // Surveys and contracts alone do not pay for the Jump Drive chain: with no laboratory
            // producing data the player would wait forever on a disabled button, so set one up.
            if (g.State.ResearchData < next.CostData * Units.Data && LabRate(g) == 0)
            {
                var lab = LabStep(g, ui);
                if (lab.Kind != GuideKind.None || lab.Hint != null) return lab;
            }
            // A laboratory is running but data is still short: a survey of a home world brings data
            // sooner than waiting on the laboratory alone, and the scout is otherwise idle.
            if (g.State.ResearchData < next.CostData * Units.Data && LabRate(g) > 0)
            {
                if (g.IdleScout() != null)
                {
                    var survey = SurveyForData(g, ui);
                    if (survey != null) return survey;
                }
                // The data is on its way with the scout: say so rather than point at a button that cannot be used yet.
                foreach (var m in g.State.Missions)
                    if (m.Kind == MissionKind.Survey && m.State == MissionState.Traveling)
                        return GuideTarget.Wait(Strings.F("guide.survey.en_route", g.BodyName(m.TargetBodyId)));
            }
            return StartResearch(ui, next, g);
        }

        /// <summary>Contract 10: open the galaxy map, pick the quickest reachable star, send the expedition, collect it.</summary>
        private static GuideTarget JumpStep(Game g, GuideUi ui)
        {
            foreach (var m in g.State.Missions)
                if (m.Kind == MissionKind.Jump && m.State == MissionState.Arrived) return ClaimJump(g, ui, m);
            foreach (var m in g.State.Missions)
                if (m.Kind == MissionKind.Jump && m.State == MissionState.Traveling)
                    return GuideTarget.Wait(Strings.F("guide.jump.wait", g.SystemName(m.TargetSystem)));
            if (!g.HasJumpDrive()) return ResearchToward(g, ui, GameConfig.ResearchJumpDrive);

            int best = -1, bestSeconds = int.MaxValue;
            bool busy = false;
            for (int i = 0; i < g.Galaxy.Stars.Count; i++)
            {
                Err why;
                if (!g.CanJumpTo(i, out why)) { if (why == Err.Busy) busy = true; continue; }
                int seconds = g.JumpSeconds(i);
                if (seconds >= 0 && seconds < bestSeconds) { best = i; bestSeconds = seconds; }
            }
            if (best < 0) return busy ? GuideTarget.Wait(Strings.T("guide.scouts_busy")) : GuideTarget.Nothing;

            var nav = ToGalaxy(ui);
            if (nav != null) return nav;
            string name = g.SystemName(best);
            if (ui.SelectedStar == best) return GuideTarget.Tap("act-jump", Strings.F("guide.jump.send", name));
            return GuideTarget.World(GuideKind.Star, best, -1, Strings.F("guide.jump.tap", name), Strings.T("guide.jump.label"));
        }

        private static GuideTarget ClaimJump(Game g, GuideUi ui, Mission m)
        {
            string name = g.SystemName(m.TargetSystem);
            if (ui.Tab == GuideTab.Fleet)
            {
                int scout = ShipNumber(g, m.ShipId, ShipRole.Scout);
                if (scout > 0) return GuideTarget.Tap("fleet-claim-" + scout, Strings.F("guide.claim_jump.open", name));
            }
            var nav = ToGalaxy(ui);
            if (nav != null) return nav;
            if (ui.SelectedStar == m.TargetSystem) return GuideTarget.Tap("act-claim-jump", Strings.F("guide.claim_jump.open", name));
            return GuideTarget.World(GuideKind.Star, m.TargetSystem, -1, Strings.F("guide.claim_jump.tap", name), Strings.T("guide.claim_jump.label"));
        }

        // ------------------------------------------------------------------ shared steps

        /// <summary>
        /// A working laboratory: one that is not yet built goes where there is spare power; a colony
        /// without enough power gets a Generator first, so the lab does not stand idle.
        /// </summary>
        private static GuideTarget LabStep(Game g, GuideUi ui)
        {
            var labDef = g.Config.Facilities[FacilityType.Laboratory];
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                {
                    if (f.Type != FacilityType.Laboratory) continue;
                    if (f.Level == 0) return GuideTarget.Wait(Strings.T("guide.lab.building"));
                    // Built but idle: it has no power.
                    if (FreeSlot(g, c) >= 0) return BuildStep(g, ui, FacilityType.Generator, c, "guide.why.power_your_lab");
                    return GuideTarget.Wait(Strings.F("guide.lab.needs_power", g.BodyName(c.BodyId)));
                }

            // A generator still being built will supply the power; wait for it rather than order another.
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Type == FacilityType.Generator && f.Level == 0) return GuideTarget.Wait(Strings.T("guide.generator.building"));

            Colony powered = null, roomy = null, any = null;
            foreach (var c in g.State.Colonies)
            {
                int free = FreeSlots(g, c);
                if (free == 0) continue;
                var body = g.FindBody(c.BodyId);
                var plan = g.Plan != null ? g.Plan.FindColony(c.Id) : null;
                long spare = plan != null ? plan.PowerSupply - plan.PowerDemand : 0;
                long need = g.Config.Power(labDef, 1) * (body != null ? body.PowerUpkeep : 1000) / 1000;
                if (spare >= need && (powered == null || c.BodyId == ui.FocusedBody)) powered = c;
                if (free >= 2 && (roomy == null || c.BodyId == ui.FocusedBody)) roomy = c;
                if (any == null || c.BodyId == ui.FocusedBody) any = c;
            }
            if (powered != null) return BuildStep(g, ui, FacilityType.Laboratory, powered, "guide.why.research_data");
            if (roomy != null) return BuildStep(g, ui, FacilityType.Generator, roomy, "guide.why.power_a_lab");
            if (any != null) return BuildStep(g, ui, FacilityType.Laboratory, any, "guide.why.research_data");
            return GuideTarget.Nothing;
        }

        /// <summary>
        /// Opens the colony close-up, then a free site, then the build button for this kind.
        /// <paramref name="whyKey"/> is the string table key of the purpose ("to power your laboratory"), or null.
        /// </summary>
        private static GuideTarget BuildStep(Game g, GuideUi ui, FacilityType kind, Colony colony = null, string whyKey = null)
        {
            if (colony == null)
            {
                foreach (var c in g.State.Colonies)
                {
                    // Not every world takes every building: no Extractor on orbital platforms.
                    if (FreeSlot(g, c) < 0 || g.FacilityAllowed(c, kind) != Err.Ok) continue;
                    if (colony == null || c.BodyId == ui.FocusedBody) colony = c;
                }
                // Every site that could take it is full: never go silent.
                if (colony == null) return NoSiteStep(g, ui, kind);
            }
            if (colony == null || FreeSlot(g, colony) < 0 || g.FacilityAllowed(colony, kind) != Err.Ok) return GuideTarget.Nothing;

            var nav = ToColony(g, ui, colony);
            if (nav != null) return nav;
            string what = Strings.FacilityWithArticle(kind);
            string why = whyKey == null ? null : Strings.T(whyKey);
            if (ui.SelectedSlot >= 0 && ui.SelectedSlot < g.UnlockedSlots(colony) && g.FindFacility(colony, ui.SelectedSlot) == null)
                return GuideTarget.Tap("build-" + kind, why == null ? Strings.F("guide.build.here", what) : Strings.F("guide.build.here_for", what, why));
            int slot = FreeSlot(g, colony);
            return GuideTarget.World(GuideKind.Site, colony.BodyId, slot,
                why == null ? Strings.F("guide.build.tap", what) : Strings.F("guide.build.tap_for", what, why), Strings.T("guide.build.label"));
        }

        /// <summary>
        /// No colony has a free site for this kind: settle another world (surveying one first if
        /// none is ready), or, with no colony slot left, say so and what can be done.
        /// </summary>
        private static GuideTarget NoSiteStep(Game g, GuideUi ui, FacilityType kind)
        {
            if (g.State.Colonies.Count < g.MaxColonies())
            {
                var outpost = OutpostStep(g, ui, false, Strings.FacilityWithArticle(kind));
                if (outpost.Kind != GuideKind.None || outpost.Hint != null) return outpost;
            }
            return GuideTarget.Wait(Strings.F("guide.build.no_site", Strings.FacilityWithArticle(kind)));
        }

        /// <summary>A survey of a home world for its research data, or null when every home world is surveyed or on its way.</summary>
        private static GuideTarget SurveyForData(Game g, GuideUi ui)
        {
            int body = -1;
            if (Unsurveyed(g, ui.SelectedBody) && WorldGenerator.SystemOf(ui.SelectedBody) == 0) body = ui.SelectedBody;
            else
                foreach (var b in g.GetSystem(0).Layout.Bodies)
                    if (Unsurveyed(g, b.Id)) { body = b.Id; break; }
            if (body < 0) return null;
            var nav = ToSystemView(g, ui, 0);
            if (nav != null) return nav;
            string name = g.BodyName(body);
            if (ui.SelectedBody == body) return GuideTarget.Tap("act-survey", Strings.F("guide.survey.send", name));
            return GuideTarget.World(GuideKind.Body, body, -1, Strings.F("guide.survey.for_data", name), Strings.T("guide.survey.label"));
        }

        /// <summary>Fleet tab, the route editor of a free hauler, then the editor lines until the route is right.</summary>
        private static GuideTarget RouteStep(Game g, GuideUi ui, Res cargo, int fromColony)
        {
            Ship hauler = null, last = null;
            foreach (var s in g.State.Ships)
            {
                if (s.Role != ShipRole.Hauler) continue;
                last = s;
                if (hauler == null && g.FindRouteByShip(s.Id) == null) hauler = s;
            }
            string what = Strings.T(cargo == Res.Ore ? "cargo.ore" : "cargo.alloy");
            if (hauler == null && cargo == Res.Alloy && g.CountHaulers() < g.MaxHaulers())
            {
                // Keep the ore route running and add a hauler for the alloy.
                if (ui.Tab != GuideTab.Fleet || ui.ModalOpen) return GuideTarget.Tap("tab-fleet", Strings.T("guide.route.fleet_for_alloy"));
                return GuideTarget.Tap("hauler-buy", Strings.T("guide.route.buy_hauler"));
            }
            if (hauler == null) hauler = last;
            if (hauler == null) return GuideTarget.Nothing;

            if (ui.Tab != GuideTab.Fleet) return GuideTarget.Tap("tab-fleet", Strings.T("guide.route.open_fleet"));
            if (ui.RouteShip != hauler.Id)
                return GuideTarget.Tap("route-edit-" + ShipNumber(g, hauler.Id, ShipRole.Hauler), Strings.T("guide.route.edit"));
            if (ui.RouteRes != cargo) return GuideTarget.Tap("route-res", Strings.F("guide.route.cargo", what));
            // Pick-up first: the delivery line skips whatever the pick-up holds, so it cannot reach the station from there.
            if (ui.RouteFrom == 0) return GuideTarget.Tap("route-from", Strings.F("guide.route.from", g.LocName(fromColony)));
            if (ui.RouteTo != 0) return GuideTarget.Tap("route-to", Strings.T("guide.route.to"));
            if (ui.RouteFrom != fromColony && g.FindColony(fromColony) != null)
                return GuideTarget.Tap("route-from", Strings.F("guide.route.from", g.LocName(fromColony)));
            return GuideTarget.Tap("route-assign", Strings.F("guide.route.assign", what));
        }

        private static GuideTarget StartResearch(GuideUi ui, ResearchDef def, Game g)
        {
            if (ui.Tab != GuideTab.Research) return GuideTarget.Tap("tab-research", Strings.T("guide.research.open_tab"));
            var needs = new List<string>();
            if (g.State.ResearchData < def.CostData * Units.Data) needs.Add(Strings.F("guide.research.need_data", def.CostData));
            if (g.State.Station.Alloy < def.CostAlloy * Units.Alloy) needs.Add(Strings.F("guide.research.need_alloy", def.CostAlloy));
            string name = Strings.ResearchName(def.Id);
            return GuideTarget.Tap("research-" + def.Id, needs.Count == 0 ? Strings.F("guide.research.start", name)
                : Strings.F("guide.research.start_when", name, string.Join(Strings.T("hud.common.and"), needs)));
        }

        // ------------------------------------------------------------------ navigation

        /// <summary>The tap that brings the player to the plain system view of this system, or null when already there.</summary>
        private static GuideTarget ToSystemView(Game g, GuideUi ui, int system)
        {
            if (ui.ViewSystem != system && g.IsSystemUnlocked(system))
            {
                if (ui.Tab == GuideTab.Command) return GuideTarget.Tap("cmd-system-" + system, Strings.F("guide.nav.view_system", g.SystemName(system)));
                return GuideTarget.Tap("tab-command", Strings.T("guide.nav.command_systems"));
            }
            if (ui.Tab != GuideTab.Map) return GuideTarget.Tap("tab-map", Strings.T("guide.nav.open_map"));
            if (ui.GalaxyOpen)
                return ui.SelectedStar >= 0
                    ? GuideTarget.Tap("act-galaxy-close", Strings.F("guide.nav.back_to_system", g.SystemName(ui.ViewSystem)))
                    : GuideTarget.Tap("act-galaxy-back", Strings.F("guide.nav.back_to_system", g.SystemName(ui.ViewSystem)));
            if (ui.FocusedBody >= 0) return GuideTarget.Tap("act-back", Strings.T("guide.nav.return"));
            return null;
        }

        /// <summary>The tap that opens this colony's close-up, or null when it is open.</summary>
        private static GuideTarget ToColony(Game g, GuideUi ui, Colony colony)
        {
            int body = colony.BodyId;
            if (ui.Tab == GuideTab.Map && !ui.GalaxyOpen && ui.FocusedBody == body) return null;
            string name = g.BodyName(body);
            if (ui.Tab == GuideTab.Colonies) return GuideTarget.Tap("colony-open-" + colony.Id, Strings.F("guide.nav.open_outpost", name));
            var nav = ToSystemView(g, ui, WorldGenerator.SystemOf(body));
            if (nav != null) return nav;
            if (ui.SelectedBody == body) return GuideTarget.Tap("act-view-colony", Strings.F("guide.nav.open_outpost", name));
            return GuideTarget.World(GuideKind.Body, body, -1, Strings.F("guide.nav.tap_outpost", name), Strings.T("guide.nav.tap_outpost_label"));
        }

        /// <summary>The tap that opens the galaxy map, or null when it is showing.</summary>
        private static GuideTarget ToGalaxy(GuideUi ui)
        {
            if (ui.GalaxyOpen) return ui.Tab == GuideTab.Map ? null : GuideTarget.Tap("tab-map", Strings.T("guide.nav.open_map"));
            // The Galaxy map button sits under the system view only while nothing is selected.
            if (ui.Tab == GuideTab.Map && ui.FocusedBody < 0 && ui.SelectedBody < 0) return GuideTarget.Tap("act-galaxy", Strings.T("guide.nav.open_galaxy"));
            if (ui.Tab == GuideTab.Command) return GuideTarget.Tap("cmd-galaxy", Strings.T("guide.nav.open_galaxy"));
            return GuideTarget.Tap("tab-command", Strings.T("guide.nav.command_galaxy"));
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// The world to survey next: the selected one if it qualifies, otherwise the first in orbit
        /// order. In the home system that is the guaranteed rocky world. Hidden traits are not read.
        /// </summary>
        private static int UnsurveyedBody(Game g, GuideUi ui, int system)
        {
            if (Unsurveyed(g, ui.SelectedBody) && WorldGenerator.SystemOf(ui.SelectedBody) == system) return ui.SelectedBody;
            foreach (var b in g.GetSystem(system).Layout.Bodies)
                if (Unsurveyed(g, b.Id)) return b.Id;
            return -1;
        }

        private static bool Unsurveyed(Game g, int bodyId)
        {
            if (bodyId < 0) return false;
            var body = g.FindBody(bodyId);
            return body != null && !body.Surveyed && g.FindMissionForBody(bodyId) == null;
        }

        /// <summary>A surveyed world that can take an outpost: the selected one if it qualifies, else one in view, else any.</summary>
        private static int OpenWorld(Game g, GuideUi ui)
        {
            if (Settleable(g, ui.SelectedBody)) return ui.SelectedBody;
            int any = -1;
            foreach (var s in g.State.Systems)
                foreach (var b in s.Bodies)
                {
                    if (!Settleable(g, b.Id)) continue;
                    if (s.Index == ui.ViewSystem) return b.Id;
                    if (any < 0) any = b.Id;
                }
            return any;
        }

        private static bool Settleable(Game g, int bodyId)
        {
            if (bodyId < 0) return false;
            var body = g.FindBody(bodyId);
            return body != null && body.Surveyed && body.Colonizable && g.FindColonyOnBody(bodyId) == null;
        }

        /// <summary>True if any colony has this kind of facility, finished or still being built.</summary>
        private static bool HasFacility(Game g, FacilityType kind)
        {
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Type == kind) return true;
            return false;
        }

        private static Colony ColonyWith(Game g, FacilityType kind)
        {
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Type == kind) return c;
            return g.State.Colonies.Count > 0 ? g.State.Colonies[0] : null;
        }

        private static int FreeSlot(Game g, Colony c)
        {
            int unlocked = g.UnlockedSlots(c);
            for (int s = 0; s < unlocked; s++) if (g.FindFacility(c, s) == null) return s;
            return -1;
        }

        private static int FreeSlots(Game g, Colony c)
        {
            int unlocked = g.UnlockedSlots(c), n = 0;
            for (int s = 0; s < unlocked; s++) if (g.FindFacility(c, s) == null) n++;
            return n;
        }

        /// <summary>Research data per tick from every laboratory, as the economy last planned it.</summary>
        private static long LabRate(Game g)
        {
            if (g.Plan == null) return 0;
            long rate = 0;
            foreach (var c in g.State.Colonies)
            {
                var p = g.Plan.FindColony(c.Id);
                if (p != null) rate += p.LabRate;
            }
            return rate;
        }

        private static bool HasRouteHome(Game g, Res cargo)
        {
            foreach (var r in g.State.Routes) if (r.Resource == cargo && r.ToLoc == 0 && r.FromLoc != 0) return true;
            return false;
        }

        /// <summary>1-based number of a ship among ships of its role, as the Fleet tab names its buttons.</summary>
        private static int ShipNumber(Game g, int shipId, ShipRole role)
        {
            int n = 0;
            foreach (var s in g.State.Ships)
            {
                if (s.Role != role) continue;
                n++;
                if (s.Id == shipId) return n;
            }
            return 0;
        }

        /// <summary>True when the project's data and alloy are in hand now.</summary>
        private static bool Payable(Game g, ResearchDef def)
        {
            return g.State.ResearchData >= def.CostData * Units.Data && g.State.Station.Alloy >= def.CostAlloy * Units.Alloy;
        }

        private static bool Startable(Game g, ResearchDef def)
        {
            var rs = g.FindResearch(def.Id);
            return rs != null && rs.Status == ResearchStatus.NotStarted && g.ResearchAvailable(def);
        }

        /// <summary>The first project still to start on the way to a research, prerequisites first, in list order.</summary>
        private static ResearchDef NextOnPath(Game g, int id, HashSet<int> seen)
        {
            if (!seen.Add(id) || g.IsResearched(id)) return null;
            var def = g.Config.FindResearch(id);
            if (def == null) return null;
            foreach (int p in def.Prereqs)
            {
                var found = NextOnPath(g, p, seen);
                if (found != null) return found;
            }
            return Startable(g, def) ? def : null;
        }

        /// <summary>
        /// A sensible focus from what the colony already runs: labs suit science, a refinery industry,
        /// else mining. An empty new outpost is offered Science while no colony has a laboratory,
        /// since research data is what the next contracts are short of.
        /// </summary>
        private static string SuggestedFocus(Game g, Colony c)
        {
            if (c.Facilities.Count == 0 && !HasFacility(g, FacilityType.Laboratory)) return "science";
            bool lab = false, refinery = false;
            foreach (var f in c.Facilities)
            {
                if (f.Type == FacilityType.Laboratory) lab = true;
                if (f.Type == FacilityType.Refinery) refinery = true;
            }
            return lab ? "science" : refinery ? "industry" : "mining";
        }
    }
}
