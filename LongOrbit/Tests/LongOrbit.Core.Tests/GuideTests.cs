using System.Collections.Generic;
using LongOrbit.Client;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The first-session guide (Client/Guide.cs, pure logic over the rules) in the opening states
    /// where it used to stall (v0.26.0): every site full at Heavy Industry, the research pick at
    /// Curiosity, research data short while a laboratory runs, and the focus of an empty second outpost.
    /// </summary>
    public class GuideTests
    {
        private const long T0 = 1_800_000_000_000;

        private static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        private static GuideUi Ui(GuideTab tab = GuideTab.Map)
        {
            return new GuideUi { Tab = tab, ViewSystem = 0, SelectedBody = -1, FocusedBody = -1, SelectedSlot = -1, SelectedStar = -1, RouteShip = -1 };
        }

        private static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimMission(g.FindMissionForBody(bodyId).Id, now));
            return now;
        }

        /// <summary>Plays the opening through the rules to Heavy Industry (contract index 4).</summary>
        private static Game ToHeavyIndustry(out long now, out Colony colony)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            now = Survey(g, rocky, T0);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            colony = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now));
            // 20 s: both built, and the player launches the waiting hauler before the Autopilot would (v0.29.0).
            now += 20_000; g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            for (int i = 0; i < 60 && g.State.ContractIndex < 4; i++) { now += 30_000; g.Settle(now, true); g.ClaimContract(now); }
            Assert.Equal(4, g.State.ContractIndex);
            return g;
        }

        /// <summary>
        /// Supply Line (v0.29.0): while the starting hauler waits for its first launch, the guide
        /// opens the Fleet tab and points at the hauler's launch control; once it is launched, it waits
        /// for the ore. Without a waiting hauler (an older game) it uses the route editor as before.
        /// </summary>
        [Fact]
        public void SupplyLinePointsAtTheLaunchWhileTheHaulerWaits()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));   // Power Up
            Assert.Equal(3, g.State.ContractIndex);
            Assert.NotNull(g.LaunchableHauler());

            var t = Guide.Next(g, Ui());
            Assert.Equal("tab-fleet", t.Button);
            Assert.Equal(Strings.T("guide.launch.open_fleet"), t.Hint);
            t = Guide.Next(g, Ui(GuideTab.Fleet));
            Assert.Equal("hauler-launch-1", t.Button);
            Assert.Equal(Strings.T("guide.launch.hold"), t.Hint);

            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            // v0.29.0 review: once the hauler flies, the guide works towards Twin Drills (the Extractor
            // feeding the route at level 5) instead of only waiting. With nothing to pay, it says what to save for.
            long credits = g.State.Credits;
            g.State.Credits = 0;
            t = Guide.Next(g, Ui(GuideTab.Fleet));
            Assert.Equal(GuideKind.None, t.Kind);
            Assert.StartsWith("Save up for Twin Drills: an Extractor at Lv 5", t.Hint);
            // With the next level affordable: to the outpost, its Extractor's site, then the upgrade
            // button, every hop naming Twin Drills and what is left to pay.
            g.State.Credits = 100_000L * Units.Credits;
            string hint = Strings.F("guide.breakpoint.extractor", 5, "Twin Drills", 4, Strings.F("hud.cost.credits", Format.Compact(g.QuoteFacilityUpgrade(colony.Id, 1, 4).Credits, 1)));
            Assert.StartsWith("Upgrade your Extractor to Lv 5 for Twin Drills: x2 ore and x2 cargo on its route (4 levels, ", hint);
            t = Guide.Next(g, Ui(GuideTab.Fleet));
            Assert.Equal("tab-map", t.Button);
            Assert.Equal(hint, t.Hint);
            t = Guide.Next(g, Ui());
            Assert.Equal(GuideKind.Body, t.Kind);
            Assert.Equal(colony.BodyId, t.Id);
            Assert.Equal(hint, t.Hint);
            var close = Ui();
            close.FocusedBody = colony.BodyId;
            close.SelectedBody = colony.BodyId;
            t = Guide.Next(g, close);
            Assert.Equal(GuideKind.Site, t.Kind);
            Assert.Equal(1, t.Slot);
            Assert.Equal(hint, t.Hint);
            Assert.Equal(Strings.T("guide.breakpoint.label"), t.LabelHint);
            close.SelectedSlot = 1;
            t = Guide.Next(g, close);
            Assert.Equal("act-upgrade", t.Button);
            Assert.Equal(hint, t.Hint);
            // One level from Twin Drills, the hint drops the count.
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 1, 4, now));
            Assert.Equal(Strings.F("guide.breakpoint.extractor_one", 5, "Twin Drills"), Guide.Next(g, close).Hint);
            // Levels paid ahead count: with Twin Drills paid for, the guide waits for the ore again.
            Assert.Equal(Err.Ok, g.UpgradeFacilityTo(colony.Id, 1, 5, now));
            t = Guide.Next(g, Ui(GuideTab.Fleet));
            Assert.Equal(GuideKind.None, t.Kind);
            Assert.Equal(Strings.T("guide.supply.wait"), t.Hint);
            g.State.Credits = credits;

            // The same moment in a game with no launch to wait for: the route editor.
            var config = GameConfig.CreateDefault();
            config.AutopilotDelaySeconds = 0;
            var old = V029.ToPowerUp(config, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            old.Settle(now, true);
            Assert.Equal(Err.Ok, old.ClaimContract(now));
            Assert.Null(old.LaunchableHauler());
            Assert.Equal("tab-fleet", Guide.Next(old, Ui()).Button);
            Assert.Equal(Strings.T("guide.route.open_fleet"), Guide.Next(old, Ui()).Hint);
            Assert.Equal("route-edit-1", Guide.Next(old, Ui(GuideTab.Fleet)).Button);
        }

        /// <summary>
        /// The scene launch ring (v0.30.0, audit 17): while the HUD shows the ring over the waiting
        /// hauler (GuideUi.LaunchRingShown), the launch step points at the ship itself, from any tab,
        /// and names the Fleet tab as the other way. Without the ring, or with no hauler waiting, the
        /// steps are exactly those of v0.29.0.
        /// </summary>
        [Fact]
        public void TheFirstLaunchPointsAtTheSceneRingWhileItIsShown()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));   // Power Up
            Assert.NotNull(g.LaunchableHauler());

            var scene = Ui();
            scene.LaunchRingShown = true;
            var t = Guide.Next(g, scene);
            Assert.Equal(GuideKind.Button, t.Kind);
            Assert.Equal("launch-ring", t.Button);
            Assert.Equal(Strings.T("guide.launch.scene"), t.Hint);
            Assert.Contains("Fleet tab", t.Hint);
            scene.Tab = GuideTab.Fleet;
            Assert.Equal("launch-ring", Guide.Next(g, scene).Button);
            // A modal over the HUD still silences the guide, ring or not.
            scene.ModalOpen = true;
            Assert.Equal(GuideKind.None, Guide.Next(g, scene).Kind);
            // Without the ring: the v0.29.0 steps, unchanged.
            Assert.Equal("tab-fleet", Guide.Next(g, Ui()).Button);
            Assert.Equal("hauler-launch-1", Guide.Next(g, Ui(GuideTab.Fleet)).Button);

            // Once launched there is no launch step: a stray ring flag changes nothing.
            Assert.Equal(Err.Ok, g.LaunchFirstHauler(now));
            var after = Ui(GuideTab.Fleet);
            after.LaunchRingShown = true;
            Assert.Equal(Guide.Next(g, Ui(GuideTab.Fleet)).ToString(), Guide.Next(g, after).ToString());

            // An older game with no launch to wait for keeps the route editor, ring flag or not.
            var config = GameConfig.CreateDefault();
            config.AutopilotDelaySeconds = 0;
            var old = V029.ToPowerUp(config, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            old.Settle(now, true);
            Assert.Equal(Err.Ok, old.ClaimContract(now));
            Assert.Null(old.LaunchableHauler());
            var flagged = Ui(GuideTab.Fleet);
            flagged.LaunchRingShown = true;
            Assert.Equal("route-edit-1", Guide.Next(old, flagged).Button);
        }

        /// <summary>
        /// v0.30.0 review: the Extractor is built in the colony close-up, so a new player is still
        /// there when the hauler starts to wait, and the ring only shows in the system view. Where the
        /// ring can show, the guide leads back to the system view first; then (ring up) to the ring.
        /// Where it cannot (a scripted run that does not ask for it), the v0.29.0 Fleet steps.
        /// </summary>
        [Fact]
        public void TheFirstLaunchLeadsBackToTheSystemViewWhereTheRingShows()
        {
            long now, extractorEnd; Colony colony;
            var g = V029.ToPowerUp(null, out now, out colony, out extractorEnd);
            now = extractorEnd + 1000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));   // Power Up
            Assert.NotNull(g.LaunchableHauler());

            var close = Ui();
            close.FocusedBody = colony.BodyId;
            close.SelectedBody = colony.BodyId;
            close.LaunchRingAvailable = true;
            var t = Guide.Next(g, close);
            Assert.Equal("act-back", t.Button);
            Assert.Equal(Strings.T("guide.launch.back"), t.Hint);
            // Back in the system view the ring shows, and the guide points at it.
            var overview = Ui();
            overview.LaunchRingAvailable = true;
            overview.LaunchRingShown = true;
            Assert.Equal("launch-ring", Guide.Next(g, overview).Button);
            // In the system view with the ship off screen (no ring), the Fleet tab as before.
            overview.LaunchRingShown = false;
            Assert.Equal("tab-fleet", Guide.Next(g, overview).Button);
            // On another tab, the Fleet tab's steps as before.
            var fleet = Ui(GuideTab.Fleet);
            fleet.LaunchRingAvailable = true;
            Assert.Equal("hauler-launch-1", Guide.Next(g, fleet).Button);
            // Where the ring cannot show, the close-up keeps the v0.29.0 step.
            close.LaunchRingAvailable = false;
            Assert.Equal("tab-fleet", Guide.Next(g, close).Button);
            Assert.Equal(Strings.T("guide.launch.open_fleet"), Guide.Next(g, close).Hint);
        }

        [Fact]
        public void HeavyIndustryWithEverySiteFullStillPointsSomewhere()
        {
            long now; Colony colony;
            var g = ToHeavyIndustry(out now, out colony);
            g.State.Credits += 100_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Laboratory, now));
            var t = Guide.Next(g, Ui());
            Assert.False(t.Kind == GuideKind.None && t.Hint == null, "the guide went silent: " + t);
            // A second world: the next unsurveyed home world, to settle it.
            Assert.Equal(GuideKind.Body, t.Kind);
            Assert.False(g.FindBody(t.Id).Surveyed);

            // No colony slot left at all: say so.
            while (g.State.Colonies.Count < g.MaxColonies())
            {
                var c = new Colony { Id = g.State.NextId++, BodyId = 9000 + g.State.Colonies.Count };
                for (int s = 0; s < g.Config.TierSlots[1]; s++) c.Facilities.Add(new Facility { Slot = s, Type = FacilityType.Generator, Level = 1 });
                g.State.Colonies.Add(c);
            }
            var w = Guide.Next(g, Ui());
            Assert.Equal(GuideKind.None, w.Kind);
            Assert.Equal(Strings.F("guide.build.no_site", Strings.FacilityWithArticle(FacilityType.Refinery)), w.Hint);
        }

        [Fact]
        public void ASecondOutpostForRoomSaysWhichBuildingItMakesRoomFor()
        {
            long now; Colony colony;
            var g = ToHeavyIndustry(out now, out colony);
            g.State.Credits += 100_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Laboratory, now));
            int desert = BodyOfType(g, BodyType.Desert);
            Survey(g, desert, now);
            string why = Strings.F("guide.outpost.for", g.BodyName(desert), Strings.FacilityWithArticle(FacilityType.Refinery));

            var t = Guide.Next(g, Ui());
            Assert.Equal(GuideKind.Body, t.Kind);
            Assert.Equal(desert, t.Id);
            Assert.Equal(why, t.Hint);
            var sel = Ui(); sel.SelectedBody = desert;
            var tap = Guide.Next(g, sel);
            Assert.Equal("act-outpost", tap.Button);
            Assert.Equal(why, tap.Hint);
        }

        private static HashSet<int> PathTo(GameConfig c, int id, HashSet<int> into)
        {
            if (!into.Add(id)) return into;
            foreach (int p in c.FindResearch(id).Prereqs) PathTo(c, p, into);
            return into;
        }

        [Fact]
        public void CuriosityPicksAProjectOnTheJumpDrivePathWhenItCanBePaid()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.State.ContractIndex = 6;
            g.State.ResearchData = 10_000L * Units.Data;
            g.State.Station.Alloy = 10_000L * Units.Alloy;
            var t = Guide.Next(g, Ui(GuideTab.Research));
            Assert.Equal(GuideKind.Button, t.Kind);
            int id = int.Parse(t.Button.Substring("research-".Length));
            Assert.Contains(id, PathTo(g.Config, GameConfig.ResearchJumpDrive, new HashSet<int>()));

            // Nothing on the path payable: the cheapest, as before.
            g.State.ResearchData = 0;
            g.State.Station.Alloy = 0;
            var cheap = Guide.Next(g, Ui(GuideTab.Research));
            Assert.Equal(GuideKind.Button, cheap.Kind);
        }

        /// <summary>Contract 8 (index 8) with a powered laboratory and research data short.</summary>
        private static Game ShortOfDataWithALab(out long now)
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky);
            now = Survey(g, rocky, T0);
            var c = new Colony { Id = g.State.NextId++, BodyId = rocky };
            c.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 3 });
            c.Facilities.Add(new Facility { Slot = 1, Type = FacilityType.Laboratory, Level = 1 });
            g.State.Colonies.Add(c);
            g.State.ContractIndex = 8;
            g = Game.FromState(g.Config, g.State);   // plans the economy with the new colony
            now += 2000; g.Settle(now, true);
            g.State.ResearchData = 0;
            return g;
        }

        [Fact]
        public void ShortOfDataWithALabRunningTheGuideSendsTheScoutToSurvey()
        {
            long now;
            var g = ShortOfDataWithALab(out now);
            var t = Guide.Next(g, Ui());
            Assert.Equal(GuideKind.Body, t.Kind);
            Assert.False(g.FindBody(t.Id).Surveyed);
            Assert.Equal(0, WorldGenerator.SystemOf(t.Id));
            Assert.Equal(Strings.F("guide.survey.for_data", g.BodyName(t.Id)), t.Hint);
            var sel = Ui(); sel.SelectedBody = t.Id;
            Assert.Equal("act-survey", Guide.Next(g, sel).Button);
        }

        [Fact]
        public void ASurveyForDataIsWaitedForAndThenCollected()
        {
            long now;
            var g = ShortOfDataWithALab(out now);
            int body = Guide.Next(g, Ui()).Id;
            Assert.Equal(Err.Ok, g.StartSurvey(body, now));
            var m = g.FindMissionForBody(body);

            // On its way: the guide says so instead of pointing at a research button that cannot be used yet.
            var wait = Guide.Next(g, Ui(GuideTab.Research));
            Assert.Equal(GuideKind.None, wait.Kind);
            Assert.Equal(Strings.F("guide.survey.en_route", g.BodyName(body)), wait.Hint);

            // Arrived: collect it, wherever the player is.
            now += g.SurveySeconds(body) * 1000L + 1000;
            g.Settle(now, true);
            g.State.ResearchData = 0;
            Assert.Equal(MissionState.Arrived, m.State);
            var map = Guide.Next(g, Ui());
            Assert.Equal(GuideKind.Body, map.Kind);
            Assert.Equal(body, map.Id);
            Assert.Equal(Strings.F("guide.claim_survey.tap", g.BodyName(body)), map.Hint);
            var sel = Ui(); sel.SelectedBody = body;
            Assert.Equal("act-claim-survey", Guide.Next(g, sel).Button);
            Assert.Equal("fleet-claim-1", Guide.Next(g, Ui(GuideTab.Fleet)).Button);
            Assert.Equal("tab-map", Guide.Next(g, Ui(GuideTab.Research)).Button);

            // Collected: the data is in, and the scout is free for the next world.
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            Assert.True(g.State.ResearchData > 0);
            Assert.NotNull(g.IdleScout());
        }

        [Fact]
        public void AHiddenResearchTabIsNeverPointedAtTheGuideSetsUpALaboratoryInstead()
        {
            // Curiosity (index 6) from the map: with every tab shown, the Research tab as before.
            long now; Colony colony;
            var g = ToHeavyIndustry(out now, out colony);
            g.State.ContractIndex = 6;
            g.State.Credits += 100_000L * Units.Credits;
            Assert.Equal("tab-research", Guide.Next(g, Ui()).Button);

            // The HUD has not revealed the Research tab yet (v0.28.0): the step that reveals it, a laboratory.
            var hidden = Ui();
            hidden.HiddenTabs = GuideUi.TabBit(GuideTab.Research);
            Assert.False(hidden.TabShown(GuideTab.Research));
            Assert.True(hidden.TabShown(GuideTab.Fleet));
            var t = Guide.Next(g, hidden);
            Assert.NotEqual("tab-research", t.Button);
            Assert.False(t.Kind == GuideKind.None && t.Hint == null, "the guide went silent: " + t);
            // To the outpost, a free site, then the build button (a Laboratory, or a Generator to power one).
            Assert.Equal(GuideKind.Body, t.Kind);
            Assert.Equal(colony.BodyId, t.Id);
            var close = hidden; close.FocusedBody = colony.BodyId; close.SelectedBody = colony.BodyId;
            var s = Guide.Next(g, close);
            Assert.Equal(GuideKind.Site, s.Kind);
            Assert.Equal(colony.BodyId, s.Id);
            var site = close; site.SelectedSlot = s.Slot;
            Assert.Contains(Guide.Next(g, site).Button, new[] { "build-" + FacilityType.Laboratory, "build-" + FacilityType.Generator });
        }

        [Fact]
        public void AHiddenResearchTabWithNoColonySendsTheScoutForData()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            g.State.ContractIndex = 6;
            g.State.ResearchData = 10_000L * Units.Data;
            var hidden = Ui(GuideTab.Map);
            hidden.HiddenTabs = GuideUi.TabBit(GuideTab.Research);
            var t = Guide.Next(g, hidden);
            Assert.NotEqual("tab-research", t.Button);
            Assert.Equal(GuideKind.Body, t.Kind);
            Assert.False(g.FindBody(t.Id).Surveyed);
            // The default (nothing hidden) still opens the tab.
            Assert.Equal("tab-research", Guide.Next(g, Ui(GuideTab.Map)).Button);
        }

        [Fact]
        public void AnEmptySecondOutpostIsOfferedScienceWhileNoColonyHasALaboratory()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 12345, T0);
            int rocky = BodyOfType(g, BodyType.Rocky), desert = BodyOfType(g, BodyType.Desert);
            var a = new Colony { Id = g.State.NextId++, BodyId = rocky, Focus = Focus.Mining };
            a.Facilities.Add(new Facility { Slot = 0, Type = FacilityType.Generator, Level = 1 });
            g.State.Colonies.Add(a);
            g.State.Colonies.Add(new Colony { Id = g.State.NextId++, BodyId = desert });
            g.State.ContractIndex = 7;
            var ui = Ui(); ui.FocusedBody = desert; ui.SelectedBody = desert;
            var t = Guide.Next(g, ui);
            Assert.Equal("focus-science", t.Button);
        }
    }
}
