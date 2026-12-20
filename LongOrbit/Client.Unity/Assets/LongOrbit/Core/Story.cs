using System;
using System.Collections.Generic;

namespace LongOrbit.Core
{
    /// <summary>Where a briefing note may appear in the HUD. A note can be allowed in several places.</summary>
    [Flags]
    public enum TipPlace
    {
        None = 0,
        /// <summary>The world drawer: a world selected in the system view.</summary>
        WorldDrawer = 1,
        /// <summary>The colony close-up (overview or site menu).</summary>
        Colony = 2,
        Fleet = 4,
        Research = 8,
        Command = 16,
    }

    /// <summary>
    /// The story and the briefing notes (v0.26.0). Pure rules over the game state; the HUD shows
    /// them. The introduction is beat 0, the story cards are beats 1 to 9 and beat 10 is one line on
    /// a welcome-back summary. Beat ids and note ids are saved by value: never renumber them, only
    /// add new ones at the end.
    ///
    /// The story promises only what the game keeps: what is built stays, the player sets the pace,
    /// work carries on for hours while the game is closed, and a quiet mystery is never explained.
    /// </summary>
    public static class Story
    {
        /// <summary>State.StoryVersion of a game that knows about the story. 0 is a save from before it.</summary>
        public const int CurrentVersion = 1;

        // Beats. The trigger of each is in BeatTriggered.
        public const int Arrival = 0;
        public const int Outpost = 1;
        public const int Supply = 2;
        public const int Jump = 3;
        public const int Charter = 4;
        public const int Relic = 5;
        public const int Works = 6;
        public const int Gate = 7;
        public const int LivingWorld = 8;
        public const int Record = 9;
        /// <summary>Not a card: one line on the first welcome-back summary where production did not pause.</summary>
        public const int Away = 10;

        public const int FirstCard = 1, LastCard = 9;

        // Briefing notes, one bit each in State.TipsSeen.
        public const int TipData = 1;
        public const int TipPower = 2;
        public const int TipFleet = 3;
        public const int TipSelling = 4;
        public const int TipAlloy = 5;
        public const int TipResearch = 6;
        public const int FirstTip = 1, LastTip = 6;

        /// <summary>Every note's bit: what an older save under way gets, since its player is past the opening.</summary>
        public const int AllTipBits = (1 << 1) | (1 << 2) | (1 << 3) | (1 << 4) | (1 << 5) | (1 << 6);

        // ------------------------------------------------------------------ the introduction

        /// <summary>
        /// True when the introduction should open: a game started with the story that has not seen it
        /// and has done nothing yet. A relaunch after closing mid-introduction shows it again, since
        /// Arrival is recorded only on Begin or Skip; Start over is a new game, so it shows it too.
        /// </summary>
        public static bool IntroDue(Game g)
        {
            if (g == null) return false;
            var s = g.State;
            return s.StoryVersion >= CurrentVersion && !g.IsStoryShown(Arrival) && !HasProgress(g);
        }

        /// <summary>Anything done at all: a claimed contract, a survey, a mission or a colony.</summary>
        public static bool HasProgress(Game g)
        {
            var s = g.State;
            return s.ContractIndex > 0 || (s.Stats != null && s.Stats.Surveys > 0)
                   || (s.Missions != null && s.Missions.Count > 0) || (s.Colonies != null && s.Colonies.Count > 0);
        }

        /// <summary>The home world the introduction's last card names: the first unsurveyed world of the home system, else the first world.</summary>
        public static int IntroWorld(Game g)
        {
            var bodies = g.GetSystem(0).Layout.Bodies;
            foreach (var b in bodies)
            {
                var body = g.FindBody(b.Id);
                if (body != null && !body.Surveyed) return b.Id;
            }
            return bodies.Count > 0 ? bodies[0].Id : -1;
        }

        // ------------------------------------------------------------------ story beats

        /// <summary>True when the beat's moment has come (whether or not it was shown).</summary>
        public static bool BeatTriggered(Game g, int id)
        {
            var s = g.State;
            switch (id)
            {
                case Outpost: return s.ContractIndex >= 2 && s.Colonies.Count >= 1;
                case Supply: return s.ContractIndex >= 6;
                case Jump: return s.ContractIndex >= 10 && s.Systems.Count >= 2;
                case Charter: return g.InCommissions;
                case Relic:
                    if (s.Anomalies != null)
                        foreach (var a in s.Anomalies)
                            if (a.Status == AnomalyStatus.Resolved && IsRelic(a.Kind)) return true;
                    return false;
                case Works:
                    if (s.Megaprojects != null)
                        foreach (var m in s.Megaprojects) if (m.Stages >= 1) return true;
                    return false;
                case Gate:
                    foreach (var sys in s.Systems) if (sys.Index >= GalaxyGenerator.SectorSize) return true;
                    return false;
                case LivingWorld: return TerraformedColony(g) != null;
                case Record:
                {
                    if (g.Config.Megaprojects == null || g.Config.Megaprojects.Count == 0) return false;
                    foreach (var def in g.Config.Megaprojects) if (!g.MegaprojectComplete(def.Id)) return false;
                    return true;
                }
                default: return false;
            }
        }

        /// <summary>Anomalies left by someone before the expedition. Storms, crystal fields and lenses are nature.</summary>
        public static bool IsRelic(AnomalyKind kind)
        {
            return kind == AnomalyKind.DerelictHulk || kind == AnomalyKind.AncientBeacon || kind == AnomalyKind.SignalSource;
        }

        /// <summary>The lowest story card whose moment has come and that was not shown yet, or -1.</summary>
        public static int NextBeat(Game g)
        {
            if (g == null || g.State.StoryVersion < CurrentVersion) return -1;
            for (int id = FirstCard; id <= LastCard; id++)
                if (!g.IsStoryShown(id) && BeatTriggered(g, id)) return id;
            return -1;
        }

        /// <summary>"story.outpost" and so on: the key prefix of a card's .title and .body.</summary>
        public static string BeatKey(int id)
        {
            switch (id)
            {
                case Outpost: return "story.outpost";
                case Supply: return "story.supply";
                case Jump: return "story.jump";
                case Charter: return "story.charter";
                case Relic: return "story.relic";
                case Works: return "story.works";
                case Gate: return "story.gate";
                case LivingWorld: return "story.world";
                case Record: return "story.record";
                default: return null;
            }
        }

        /// <summary>
        /// The name a card's body carries ({0}), worked out when it is shown. Colonies and open
        /// systems are only ever appended, so a beat names the same world every time it is read.
        /// </summary>
        public static string BeatName(Game g, int id)
        {
            var s = g.State;
            switch (id)
            {
                case Outpost: return s.Colonies.Count > 0 ? g.BodyName(s.Colonies[0].BodyId) : "";
                case Jump: return s.Systems.Count > 1 ? g.SystemName(s.Systems[1].Index) : "";
                case LivingWorld:
                {
                    var c = TerraformedColony(g);
                    return c != null ? g.BodyName(c.BodyId) : "";
                }
                default: return "";
            }
        }

        private static Colony TerraformedColony(Game g)
        {
            foreach (var c in g.State.Colonies) if (g.TerraformComplete(c.BodyId)) return c;
            return null;
        }

        /// <summary>True when a welcome-back summary should carry the away line (beat 10): once, and only when production did not pause.</summary>
        public static bool AwayLineDue(Game g, SettleReport report)
        {
            return g != null && report != null && !report.CapReached && g.State.StoryVersion >= CurrentVersion && !g.IsStoryShown(Away);
        }

        // ------------------------------------------------------------------ briefing notes

        /// <summary>"tip.data" and so on.</summary>
        public static string TipKey(int id)
        {
            switch (id)
            {
                case TipData: return "tip.data";
                case TipPower: return "tip.power";
                case TipFleet: return "tip.fleet";
                case TipSelling: return "tip.selling";
                case TipAlloy: return "tip.alloy";
                case TipResearch: return "tip.research";
                default: return null;
            }
        }

        /// <summary>Where a note may show.</summary>
        public static TipPlace TipPlaces(int id)
        {
            switch (id)
            {
                case TipData: return TipPlace.WorldDrawer | TipPlace.Fleet;
                case TipPower: return TipPlace.Colony;
                case TipFleet: return TipPlace.Fleet;
                case TipSelling: return TipPlace.Fleet | TipPlace.Command | TipPlace.Colony | TipPlace.WorldDrawer;
                case TipAlloy: return TipPlace.Colony | TipPlace.Fleet;
                case TipResearch: return TipPlace.Research;
                default: return TipPlace.None;
            }
        }

        /// <summary>True when the note's moment has come.</summary>
        public static bool TipDue(Game g, int id)
        {
            var s = g.State;
            switch (id)
            {
                case TipData: return s.Stats.Surveys >= 1 && s.ContractIndex <= 1;
                case TipPower: return s.Colonies.Count >= 1 && s.ContractIndex == 2;
                case TipFleet: return s.ContractIndex == 3 && s.Routes.Count == 0;
                // Supply Line only: it explains the first haul, and stands aside for the alloy note after it.
                case TipSelling: return s.Stats.OreDelivered > 0 && s.ContractIndex == 3 && g.SellReserve(Res.Ore) == 0;
                case TipAlloy: return HasFacility(g, FacilityType.Refinery) && s.ContractIndex <= 5;
                case TipResearch: return s.ContractIndex >= 6 && s.ContractIndex <= 9;
                default: return false;
            }
        }

        /// <summary>True when the note's job is done, so it never needs to show again.</summary>
        public static bool TipDone(Game g, int id)
        {
            var s = g.State;
            switch (id)
            {
                case TipData: return s.ContractIndex >= 2;
                case TipPower: return HasFacility(g, FacilityType.Generator) && HasFacility(g, FacilityType.Extractor);
                case TipFleet: return s.Routes.Count >= 1;
                case TipSelling: return s.ContractIndex >= 4;
                case TipAlloy: return s.Stats.AlloyDelivered > 0;
                case TipResearch: return s.Stats.ResearchCompleted >= 1;
                default: return false;
            }
        }

        /// <summary>The note to show in this place: the lowest one that is due, not yet seen and allowed here; 0 for none.</summary>
        public static int TipFor(Game g, TipPlace place)
        {
            if (g == null || place == TipPlace.None) return 0;
            for (int id = FirstTip; id <= LastTip; id++)
                if ((TipPlaces(id) & place) != 0 && !g.IsTipSeen(id) && TipDue(g, id)) return id;
            return 0;
        }

        /// <summary>Marks every note whose job is done as seen. Returns true if any changed.</summary>
        public static bool RetireTips(Game g)
        {
            bool changed = false;
            for (int id = FirstTip; id <= LastTip; id++)
                if (!g.IsTipSeen(id) && TipDone(g, id)) { g.MarkTip(id); changed = true; }
            return changed;
        }

        /// <summary>True if any colony has this kind of facility, finished or still being built.</summary>
        private static bool HasFacility(Game g, FacilityType kind)
        {
            foreach (var c in g.State.Colonies)
                foreach (var f in c.Facilities)
                    if (f.Type == kind) return true;
            return false;
        }
    }

    // The story's saved state: beats shown and notes seen.
    public sealed partial class Game
    {
        public bool IsStoryShown(int id) { return State.StoryShown != null && State.StoryShown.BinarySearch(id) >= 0; }

        /// <summary>Records a beat as shown. Kept sorted and unique, like MilestonesUnlocked.</summary>
        public void MarkStory(int id)
        {
            if (id < 0) return;
            if (State.StoryShown == null) State.StoryShown = new List<int>();
            int at = State.StoryShown.BinarySearch(id);
            if (at < 0) State.StoryShown.Insert(~at, id);
        }

        public bool IsTipSeen(int id) { return id >= 0 && id < 31 && (State.TipsSeen & (1 << id)) != 0; }

        public void MarkTip(int id)
        {
            if (id >= 0 && id < 31) State.TipsSeen |= 1 << id;
        }

        /// <summary>
        /// Called by FromState. A save from before the story (StoryVersion 0) is past whatever it has
        /// done: every beat whose moment has already come is recorded without being shown and, if
        /// the game has any progress, Arrival is recorded and every briefing note is marked seen. A
        /// save with no progress gets the introduction and the notes like a new game. The away line
        /// stays pending, so the player gets that one sentence on the next welcome-back. A save
        /// written with the story is left exactly as it is.
        /// </summary>
        private void LoadStory()
        {
            if (State.StoryVersion >= Story.CurrentVersion) return;
            if (State.StoryShown == null) State.StoryShown = new List<int>();
            for (int id = Story.FirstCard; id <= Story.LastCard; id++)
                if (Story.BeatTriggered(this, id)) MarkStory(id);
            if (Story.HasProgress(this))
            {
                MarkStory(Story.Arrival);
                State.TipsSeen |= Story.AllTipBits;
            }
            State.StoryVersion = Story.CurrentVersion;
        }
    }
}
