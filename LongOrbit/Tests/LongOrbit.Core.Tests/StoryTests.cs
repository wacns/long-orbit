using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace LongOrbit.Core.Tests
{
    /// <summary>
    /// The story and the briefing notes (v0.26.0): when the introduction is due, when each story
    /// card and note comes and goes, how a save from before the story is brought up to date, and the
    /// copy rules every story text keeps.
    /// </summary>
    public class StoryTests
    {
        private const long T0 = 1_800_000_000_000;
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true };

        private static string Dump(GameState s) { return JsonSerializer.Serialize(s, Json); }

        private static Game RoundTrip(GameState s)
        {
            return Game.FromState(GameConfig.CreateDefault(), JsonSerializer.Deserialize<GameState>(Dump(s), Json));
        }

        private static int BodyOfType(Game g, BodyType type)
        {
            var sys = g.GetSystem(0);
            for (int i = 0; i < sys.Traits.Count; i++) if (sys.Traits[i].Type == type) return sys.Layout.Bodies[i].Id;
            return -1;
        }

        private static long Survey(Game g, int bodyId, long now)
        {
            Assert.Equal(Err.Ok, g.StartSurvey(bodyId, now));
            now += g.SurveySeconds(bodyId) * 1000L + 1000;
            g.Settle(now, true);
            var m = g.FindMissionForBody(bodyId);
            Assert.Equal(Err.Ok, g.ClaimMission(m.Id, now));
            return now;
        }

        private static Colony FakeColony(Game g, int bodyId)
        {
            var c = new Colony { Id = g.State.NextId++, BodyId = bodyId };
            g.State.Colonies.Add(c);
            return c;
        }

        // ------------------------------------------------------------------ the introduction

        [Fact]
        public void ANewGameIsDueTheIntroductionAndNothingElse()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 7, T0);
            Assert.Equal(Story.CurrentVersion, g.State.StoryVersion);
            Assert.True(Story.IntroDue(g));
            Assert.Equal(-1, Story.NextBeat(g));
            Assert.Empty(g.State.StoryShown);
            Assert.Equal(0, g.State.TipsSeen);
            foreach (TipPlace place in new[] { TipPlace.WorldDrawer, TipPlace.Colony, TipPlace.Fleet, TipPlace.Research, TipPlace.Command })
                Assert.Equal(0, Story.TipFor(g, place));
            Assert.True(Story.IntroWorld(g) >= 0);
        }

        [Fact]
        public void TheIntroductionStopsBeingDueOnceArrivalIsRecordedOrAnythingIsDone()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 7, T0);
            g.MarkStory(Story.Arrival);
            Assert.False(Story.IntroDue(g));

            // Closed mid-introduction: nothing recorded, so a relaunch shows it again.
            var h = RoundTrip(Game.NewGame(GameConfig.CreateDefault(), 8, T0).State);
            Assert.True(Story.IntroDue(h));
            // Any progress at all ends it, even without Arrival.
            Assert.Equal(Err.Ok, h.StartSurvey(BodyOfType(h, BodyType.Rocky), T0));
            Assert.False(Story.IntroDue(h));

            // Start over is a new game: the introduction is due again.
            Assert.True(Story.IntroDue(Game.NewGame(GameConfig.CreateDefault(), 9, T0 + 5000)));
        }

        // ------------------------------------------------------------------ story beats

        [Fact]
        public void EachBeatTurnsOnExactlyAtItsCondition()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 11, T0);
            var s = g.State;
            int rocky = BodyOfType(g, BodyType.Rocky);
            for (int id = Story.FirstCard; id <= Story.LastCard; id++) Assert.False(Story.BeatTriggered(g, id), "beat " + id + " at the start");

            // 1: Foothold claimed and a colony standing.
            s.ContractIndex = 2;
            Assert.False(Story.BeatTriggered(g, Story.Outpost));
            s.ContractIndex = 1;
            var colony = FakeColony(g, rocky);
            Assert.False(Story.BeatTriggered(g, Story.Outpost));
            s.ContractIndex = 2;
            Assert.True(Story.BeatTriggered(g, Story.Outpost));
            Assert.Equal(Story.Outpost, Story.NextBeat(g));
            Assert.Equal(g.BodyName(rocky), Story.BeatName(g, Story.Outpost));

            // 2: Bring It Home claimed.
            s.ContractIndex = 5;
            Assert.False(Story.BeatTriggered(g, Story.Supply));
            s.ContractIndex = 6;
            Assert.True(Story.BeatTriggered(g, Story.Supply));

            // 3: First Jump claimed and a second system open.
            s.ContractIndex = 10;
            Assert.False(Story.BeatTriggered(g, Story.Jump));
            s.Systems.Add(new SystemState { Index = 3 });
            Assert.True(Story.BeatTriggered(g, Story.Jump));
            Assert.Equal(g.SystemName(3), Story.BeatName(g, Story.Jump));
            s.ContractIndex = 9;
            Assert.False(Story.BeatTriggered(g, Story.Jump));

            // 4: every founding contract claimed.
            s.ContractIndex = g.Config.Contracts.Count - 1;
            Assert.False(Story.BeatTriggered(g, Story.Charter));
            s.ContractIndex = g.Config.Contracts.Count;
            Assert.True(Story.BeatTriggered(g, Story.Charter));

            // 6: one megaproject stage finished.
            int mega = g.Config.Megaprojects[0].Id;
            var ms = new MegaprojectState { Id = mega, Stages = 0, EndMs = T0 + 1000 };
            s.Megaprojects.Add(ms);
            Assert.False(Story.BeatTriggered(g, Story.Works));
            ms.Stages = 1;
            Assert.True(Story.BeatTriggered(g, Story.Works));

            // 7: a system beyond the first sector gate.
            s.Systems.Add(new SystemState { Index = GalaxyGenerator.SectorSize - 1 });
            Assert.False(Story.BeatTriggered(g, Story.Gate));
            s.Systems.Add(new SystemState { Index = GalaxyGenerator.SectorSize });
            Assert.True(Story.BeatTriggered(g, Story.Gate));

            // 8: a colony world fully terraformed.
            var ts = new TerraformState { BodyId = colony.BodyId, Stages = TerraformCatalog.StageCount - 1 };
            s.Terraforms.Add(ts);
            Assert.False(Story.BeatTriggered(g, Story.LivingWorld));
            ts.Stages = TerraformCatalog.StageCount;
            Assert.True(Story.BeatTriggered(g, Story.LivingWorld));
            Assert.Equal(g.BodyName(rocky), Story.BeatName(g, Story.LivingWorld));

            // 9: every megaproject at its final stage.
            s.Megaprojects.Clear();
            foreach (var def in g.Config.Megaprojects) s.Megaprojects.Add(new MegaprojectState { Id = def.Id, Stages = def.StageCount });
            Assert.True(Story.BeatTriggered(g, Story.Record));
            s.Megaprojects[s.Megaprojects.Count - 1].Stages--;
            Assert.False(Story.BeatTriggered(g, Story.Record));

            // Lowest first, each once.
            var shown = new List<int>();
            for (int guard = 0; guard < 20; guard++)
            {
                int next = Story.NextBeat(g);
                if (next < 0) break;
                Assert.DoesNotContain(next, shown);
                shown.Add(next);
                g.MarkStory(next);
            }
            Assert.Equal(new[] { 1, 2, 3, 4, 6, 7, 8 }, shown);
        }

        [Fact]
        public void TheRelicBeatFiresForTheThreeRelicKindsOnlyOnceResolved()
        {
            foreach (AnomalyKind kind in Enum.GetValues(typeof(AnomalyKind)))
            {
                if (kind == AnomalyKind.None) continue;
                var g = Game.NewGame(GameConfig.CreateDefault(), 13, T0);
                var a = new AnomalyState { Id = 1001, Kind = kind, Status = AnomalyStatus.Analysing };
                g.State.Anomalies.Add(a);
                Assert.False(Story.BeatTriggered(g, Story.Relic), kind + " while analysing");
                a.Status = AnomalyStatus.Ready;
                Assert.False(Story.BeatTriggered(g, Story.Relic), kind + " when ready");
                a.Status = AnomalyStatus.Resolved;
                bool relic = kind == AnomalyKind.DerelictHulk || kind == AnomalyKind.AncientBeacon || kind == AnomalyKind.SignalSource;
                Assert.Equal(relic, Story.BeatTriggered(g, Story.Relic));
            }
        }

        [Fact]
        public void TheAwayLineIsOfferedOnceAndOnlyWhenProductionDidNotPause()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 17, T0);
            Assert.False(Story.AwayLineDue(g, null));
            Assert.True(Story.AwayLineDue(g, new SettleReport { CapReached = false }));
            Assert.False(Story.AwayLineDue(g, new SettleReport { CapReached = true }));
            g.MarkStory(Story.Away);
            Assert.False(Story.AwayLineDue(g, new SettleReport { CapReached = false }));
        }

        // ------------------------------------------------------------------ briefing notes

        [Fact]
        public void BriefingNotesFollowTheOpeningAndRetireWhenTheirJobIsDone()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 19, T0);
            var s = g.State;
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);

            // Note 1 (data) after the first survey, in the world drawer and the Fleet tab.
            Assert.Equal(Story.TipData, Story.TipFor(g, TipPlace.WorldDrawer));
            Assert.Equal(Story.TipData, Story.TipFor(g, TipPlace.Fleet));
            Assert.Equal(0, Story.TipFor(g, TipPlace.Colony));
            Assert.False(Story.RetireTips(g));

            // "Got it" marks it seen.
            g.MarkTip(Story.TipData);
            Assert.True(g.IsTipSeen(Story.TipData));
            Assert.Equal(1 << Story.TipData, s.TipsSeen);
            Assert.Equal(0, Story.TipFor(g, TipPlace.WorldDrawer));

            // Note 2 (power) in the colony close-up during Power Up; retired by a Generator and an Extractor.
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(2, s.ContractIndex);
            Assert.Equal(Story.TipPower, Story.TipFor(g, TipPlace.Colony));
            var colony = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.False(Story.RetireTips(g));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now));
            Assert.True(Story.RetireTips(g));
            Assert.True(g.IsTipSeen(Story.TipPower));
            Assert.Equal(0, Story.TipFor(g, TipPlace.Colony));

            // Note 3 (fleet) at Supply Line with no route; retired by the first route. Only 20 s on,
            // before the Autopilot (v0.29.0) would launch the hauler by itself (38 s: the Extractor's
            // 8 s and 30 s).
            now += 20_000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(3, s.ContractIndex);
            Assert.Equal(Story.TipFleet, Story.TipFor(g, TipPlace.Fleet));
            int hauler = 0;
            foreach (var ship in s.Ships) if (ship.Role == ShipRole.Hauler) hauler = ship.Id;
            Assert.Equal(Err.Ok, g.AssignRoute(hauler, colony.Id, 0, Res.Ore, now));
            Assert.True(Story.RetireTips(g));
            Assert.True(g.IsTipSeen(Story.TipFleet));

            // Note 4 (selling) once ore has reached the station, in several places.
            Assert.Equal(0, Story.TipFor(g, TipPlace.Command));
            now += 300_000;
            g.Settle(now, true);
            Assert.True(s.Stats.OreDelivered > 0);
            Assert.Equal(Story.TipSelling, Story.TipFor(g, TipPlace.Command));
            Assert.Equal(Story.TipSelling, Story.TipFor(g, TipPlace.Fleet));
            Assert.Equal(0, Story.TipFor(g, TipPlace.Research));

            // Note 6 (research) on the Research tab from Curiosity until the first project is done.
            s.ContractIndex = 6;
            Assert.True(Story.RetireTips(g));   // the selling note is done at contract 6
            Assert.Equal(Story.TipResearch, Story.TipFor(g, TipPlace.Research));
            s.Stats.ResearchCompleted = 1;
            Assert.True(Story.RetireTips(g));
            Assert.Equal(0, Story.TipFor(g, TipPlace.Research));
        }

        [Fact]
        public void TheAlloyNoteShowsWhileARefineryWaitsForItsFirstDelivery()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 23, T0);
            var colony = FakeColony(g, BodyOfType(g, BodyType.Rocky));
            g.State.ContractIndex = 4;
            Assert.Equal(0, Story.TipFor(g, TipPlace.Colony));
            colony.Facilities.Add(new Facility { Slot = 2, Type = FacilityType.Refinery, Level = 0, UpgradeEndMs = T0 + 1000 });
            Assert.Equal(Story.TipAlloy, Story.TipFor(g, TipPlace.Colony));
            Assert.Equal(Story.TipAlloy, Story.TipFor(g, TipPlace.Fleet));
            g.State.Stats.AlloyDelivered = 1;
            Story.RetireTips(g);
            Assert.Equal(0, Story.TipFor(g, TipPlace.Colony));
        }

        [Fact]
        public void InARealGameTheSellingNoteStandsAsideForTheAlloyNoteAfterSupplyLine()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 37, T0);
            var s = g.State;
            int rocky = BodyOfType(g, BodyType.Rocky);
            long now = Survey(g, rocky, T0);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            Assert.Equal(Err.Ok, g.EstablishOutpost(rocky, now));
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            var colony = g.FindColonyOnBody(rocky);
            Assert.Equal(Err.Ok, g.Build(colony.Id, 0, FacilityType.Generator, now));
            Assert.Equal(Err.Ok, g.Build(colony.Id, 1, FacilityType.Extractor, now));
            now += 60_000;
            g.Settle(now, true);
            Assert.Equal(Err.Ok, g.ClaimContract(now));
            int hauler = 0;
            foreach (var ship in s.Ships) if (ship.Role == ShipRole.Hauler) hauler = ship.Id;
            Assert.Equal(Err.Ok, g.AssignRoute(hauler, colony.Id, 0, Res.Ore, now));
            Story.RetireTips(g);

            // Supply Line: the first ore is sold on arrival, so the selling note is due.
            for (int i = 0; i < 60 && s.Stats.OreDelivered == 0; i++) { now += 10_000; g.Settle(now, true); }
            Assert.Equal(3, s.ContractIndex);
            Assert.Equal(Story.TipSelling, Story.TipFor(g, TipPlace.Colony));
            // Ore kept at the station: the note would be wrong, so it stays away.
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Ore, -1, now));
            Assert.Equal(0, Story.TipFor(g, TipPlace.Command));
            Assert.Equal(Err.Ok, g.SetSellReserve(Res.Ore, 0, now));

            // Heavy Industry: a Refinery on the last site, and the alloy note is the one shown.
            for (int i = 0; i < 60 && s.ContractIndex < 4; i++) { now += 30_000; g.Settle(now, true); g.ClaimContract(now); }
            Assert.Equal(4, s.ContractIndex);
            Assert.True(Story.RetireTips(g));   // the selling note is done once Supply Line is claimed
            Assert.True(g.IsTipSeen(Story.TipSelling));
            s.Credits += 100_000L * Units.Credits;
            Assert.Equal(Err.Ok, g.Build(colony.Id, 2, FacilityType.Refinery, now));
            Assert.Equal(Story.TipAlloy, Story.TipFor(g, TipPlace.Colony));
            Assert.Equal(Story.TipAlloy, Story.TipFor(g, TipPlace.Fleet));
            Assert.Equal(0, Story.TipFor(g, TipPlace.Command));
        }

        // ------------------------------------------------------------------ saves

        [Fact]
        public void ASaveFromBeforeTheStoryRecordsWhatItHasAlreadyDone()
        {
            string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "save_v0.1.0.json"));
            var raw = JsonSerializer.Deserialize<GameState>(text, Json);
            Assert.Equal(0, raw.StoryVersion);
            var g = Game.FromState(GameConfig.CreateDefault(), raw);
            Assert.NotNull(g);
            var s = g.State;

            Assert.Equal(Story.CurrentVersion, s.StoryVersion);
            Assert.True(g.IsStoryShown(Story.Arrival), "the introduction is not offered to a game under way");
            Assert.False(Story.IntroDue(g));
            for (int id = Story.FirstCard; id <= Story.LastCard; id++)
                Assert.Equal(Story.BeatTriggered(g, id), g.IsStoryShown(id));
            Assert.True(g.IsStoryShown(Story.Outpost));
            Assert.Equal(Story.AllTipBits, s.TipsSeen);
            for (int id = Story.FirstTip; id <= Story.LastTip; id++) Assert.True(g.IsTipSeen(id));
            Assert.Equal(-1, Story.NextBeat(g));
            // Only the away line is left for the player.
            Assert.False(g.IsStoryShown(Story.Away));
            Assert.True(Story.AwayLineDue(g, new SettleReport()));
        }

        [Fact]
        public void AnUntouchedSaveFromBeforeTheStoryStillGetsTheIntroduction()
        {
            var old = Game.NewGame(GameConfig.CreateDefault(), 29, T0).State;
            old.StoryVersion = 0;
            var g = RoundTrip(old);
            Assert.Equal(Story.CurrentVersion, g.State.StoryVersion);
            Assert.True(Story.IntroDue(g));
            Assert.Empty(g.State.StoryShown);
            // A newcomer in all but the save version: the briefing notes are still to come.
            Assert.Equal(0, g.State.TipsSeen);
        }

        [Fact]
        public void LoadingASaveWrittenWithTheStoryChangesNothing()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 31, T0);
            g.State.ContractIndex = 6;
            FakeColony(g, BodyOfType(g, BodyType.Rocky));
            g.MarkStory(Story.Arrival);
            g.MarkTip(Story.TipData);
            string before = Dump(g.State);
            var loaded = RoundTrip(g.State);
            Assert.Equal(before, Dump(loaded.State));
            // The beats it has not seen are still to come.
            Assert.Equal(Story.Outpost, Story.NextBeat(loaded));
            Assert.Equal(1 << Story.TipData, loaded.State.TipsSeen);
        }

        [Fact]
        public void StoryShownStaysSortedAndUniqueAndRoundTrips()
        {
            var g = Game.NewGame(GameConfig.CreateDefault(), 37, T0);
            foreach (int id in new[] { 5, 1, 5, 3, 0, 10, 3 }) g.MarkStory(id);
            Assert.Equal(new[] { 0, 1, 3, 5, 10 }, g.State.StoryShown);
            g.MarkTip(Story.TipFleet);
            g.MarkTip(Story.TipResearch);
            var copy = RoundTrip(g.State);
            Assert.Equal(new[] { 0, 1, 3, 5, 10 }, copy.State.StoryShown);
            Assert.Equal(g.State.TipsSeen, copy.State.TipsSeen);
            Assert.Equal(g.State.StoryVersion, copy.State.StoryVersion);
            Assert.True(copy.IsStoryShown(10) && !copy.IsStoryShown(2));
        }

        // ------------------------------------------------------------------ copy

        private static IEnumerable<string> StoryKeys()
        {
            foreach (string key in Strings.English.Keys)
                if (key.StartsWith("story.", StringComparison.Ordinal) || key.StartsWith("intro.", StringComparison.Ordinal)
                    || key.StartsWith("tip.", StringComparison.Ordinal) || key.StartsWith("hud.help.", StringComparison.Ordinal))
                    yield return key;
        }

        private static int Sentences(string text)
        {
            return Regex.Matches(text.TrimEnd(), "[.?](\\s|$)").Count;
        }

        [Fact]
        public void StoryCopyKeepsItsLimits()
        {
            int checkedKeys = 0;
            foreach (string key in StoryKeys())
            {
                string text = Strings.English.T(key);
                checkedKeys++;
                foreach (char c in text) Assert.True(c >= 32 && c < 127, key + " is not plain ASCII");
                Assert.DoesNotContain("!", text);
                Assert.DoesNotContain("'", text);
                if (key.EndsWith(".title", StringComparison.Ordinal)) Assert.True(text.Length <= 28, key + " is " + text.Length + " characters");
                bool body = key.EndsWith(".body", StringComparison.Ordinal) || key.EndsWith(".note", StringComparison.Ordinal)
                            || key.EndsWith(".guide", StringComparison.Ordinal) || key == "story.away" || key.StartsWith("tip.", StringComparison.Ordinal);
                if (body)
                {
                    Assert.True(text.Length <= 160, key + " is " + text.Length + " characters");
                    Assert.True(Sentences(text) <= 2, key + " has more than two sentences");
                }
                // A name may only follow "the star" or "the world" (no possessives or counts on names).
                if ((key.StartsWith("intro.", StringComparison.Ordinal) || key.StartsWith("story.", StringComparison.Ordinal)) && key.EndsWith(".body", StringComparison.Ordinal))
                    foreach (Match m in Regex.Matches(text, "\\{\\d\\}"))
                    {
                        string before = text.Substring(0, m.Index);
                        Assert.True(before.EndsWith("the star ", StringComparison.OrdinalIgnoreCase) || before.EndsWith("the world ", StringComparison.OrdinalIgnoreCase),
                                    key + ": a name must follow 'the star' or 'the world'");
                    }
            }
            Assert.True(checkedKeys >= 40, "only " + checkedKeys + " story keys");

            // Every card has its title and body, and the cards and notes resolve.
            for (int id = Story.FirstCard; id <= Story.LastCard; id++)
            {
                Assert.True(Strings.English.Has(Story.BeatKey(id) + ".title"), "beat " + id + " title");
                Assert.True(Strings.English.Has(Story.BeatKey(id) + ".body"), "beat " + id + " body");
            }
            for (int id = Story.FirstTip; id <= Story.LastTip; id++) Assert.True(Strings.English.Has(Story.TipKey(id)), "note " + id);
        }

        [Fact]
        public void NoStoryTitleRepeatsAContractMilestoneOrResearchTitle()
        {
            var c = GameConfig.CreateDefault();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in c.Contracts) taken.Add(d.Title);
            foreach (var r in c.Research) taken.Add(r.Name);
            foreach (var m in Milestones.All) taken.Add(Strings.MilestoneName(m.Id));
            foreach (string key in StoryKeys())
                if (key.EndsWith(".title", StringComparison.Ordinal))
                    Assert.False(taken.Contains(Strings.English.T(key)), key + " repeats an existing title");
        }

        [Fact]
        public void TheStoryNeverPromisesAnEndingOrUsesUrgency()
        {
            var banned = new Regex("\\b(hurry|urgent|quick|danger|threat|attack|enemy|enemies|war|weapon|destroy|lose|forever|endless|never stops|the end)\\b");
            foreach (string key in StoryKeys())
            {
                string text = Strings.English.T(key).ToLowerInvariant();
                var hit = banned.Match(text);
                Assert.False(hit.Success, key + " contains '" + hit.Value + "'");
            }
        }

        /// <summary>The old working title survives only in save-migration code; it is never shown again.</summary>
        [Fact]
        public void NoStoryTextCarriesTheOldWorkingTitle()
        {
            // Kept as letters so this file does not carry the word either.
            string legacy = new string(new[] { 'f', 'r', 'o', 'n', 't', 'i', 'e', 'r' });
            foreach (string key in StoryKeys())
                Assert.DoesNotContain(legacy, Strings.English.T(key).ToLowerInvariant());
            foreach (string key in new[] { "hud.build.reserved", "hud.fleet.too_early", "guide.build.no_site", "guide.survey.for_data", "hud.settings.replay_intro" })
                Assert.DoesNotContain(legacy, Strings.English.T(key).ToLowerInvariant());
        }
    }
}
