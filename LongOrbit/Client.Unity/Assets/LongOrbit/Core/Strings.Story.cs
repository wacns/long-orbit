namespace LongOrbit.Core
{
    /// <summary>
    /// The story and the briefing (v0.26.0): the introduction card (one since v0.28.0), the story cards and the away
    /// line, the briefing notes, the Handbook, and the lines that explain a greyed-out choice in the
    /// opening. Copy rules (checked by StoryTests): titles of at most 28 characters, bodies of at most
    /// 160 with at most two sentences, ASCII only, no exclamation marks, no apostrophes, and every
    /// name follows "the star" or "the world". The mission name lives in one key, story.mission.
    /// </summary>
    public static partial class Strings
    {
        private static void AddStory(StringTable t)
        {
            t.Add("story.mission", "Long Orbit Expedition");

            // The introduction (v0.28.0): one card, the arrival and the charter together.
            t.Add("intro.arrival.title", "Arrival")
             .Add("intro.arrival.body", "Commander, your expedition has reached the star {0}. Nobody has charted it yet.")
             .Add("intro.replay.note", "From the expedition record: day one.")
             .Add("intro.charter.body", "Find worlds worth settling, put them to work and link them up. Begin by sending the scout to the world {0}.")
             .Add("intro.charter.note", "Take your time. Work carries on for hours after you close the game, and nothing you build is lost.")
             .Add("intro.skip", "Skip")
             .Add("intro.begin", "Begin")
             .Add("intro.close", "Close")
             .Add("hud.settings.replay_intro", "Replay the introduction");

            // Feedback (v0.28.0, Hud.Feel): the number that floats up from the station when a hauler
            // docks ({0} is Format.Amount: K, M, B, T), and the name plate of a world the scout has
            // just surveyed. Warmer wording is kept for this moment of discovery.
            t.Add("feel.pop.credits", "+{0}")
             .Add("feel.pop.ore", "+{0} ore")
             .Add("feel.pop.alloy", "+{0} alloy")
             .Add("feel.reveal.eyebrow", "NEW WORLD CHARTED");

            // Story cards. Each stands alone; none refers to another.
            t.Add("story.outpost.title", "The first outpost")
             .Add("story.outpost.body", "The outpost on the world {0} is the first thing anyone has built here. The Charter Office has entered it in the record.")
             .Add("story.supply.title", "A working supply line")
             .Add("story.supply.body", "Ore and alloy now reach the station without you. The expedition can pay its own way.")
             .Add("story.jump.title", "A second sun")
             .Add("story.jump.body", "The scout has crossed a jump lane to the star {0}. The home star is no longer the only one on your map.")
             .Add("story.jump.guide", "Step-by-step hints end here. The contract card still names your next goal, and the Handbook on the Command tab covers the basics.")
             .Add("story.charter.title", "Your own course")
             .Add("story.charter.body", "The founding contracts are complete. From now on the Charter Office sends commissions, and you choose where the expedition goes.")
             .Add("story.relic.title", "Not the first")
             .Add("story.relic.body", "Someone was here long before the expedition, and left. Your research vessels will record what they find.")
             .Add("story.works.title", "Built to last")
             .Add("story.works.body", "The first stage of a great work is in place at the home star. It will serve every colony from now on.")
             .Add("story.gate.title", "Through the gate")
             .Add("story.gate.body", "The gate was there long before the expedition. The scout has learned how to cross it, and beyond it the map is empty again.")
             .Add("story.world.title", "A living world")
             .Add("story.world.body", "The world {0} has air, water and life it did not have when the scout first saw it. This is what the expedition came to do.")
             .Add("story.record.title", "The record stays open")
             .Add("story.record.body", "The great works at the home star are complete. The expedition does not end here: the lanes go on, and so does the record.")
             .Add("story.away", "Everything is as you left it, and a little further on.");

            // Briefing notes in the bottom sheet.
            t.Add("tip.eyebrow", "BRIEFING")
             .Add("tip.ok", "Got it")
             .Add("tip.data", "Surveys bring back data, the Data number at the top. Research spends it, so every new world is worth a look.")
             .Add("tip.power", "Most buildings need power. A Generator makes it, and an Extractor uses it to mine ore.")
             .Add("tip.fleet", "Ore earns nothing while it sits at an outpost. A hauler on a route carries it to the station.")
             .Add("tip.selling", "Ore is sold as soon as it reaches the station, so Ore stays at 0 while your credits rise.")
             .Add("tip.alloy", "A Refinery turns 2 ore into 1 alloy. Alloy kept at the station pays for upgrades and research.")
             .Add("tip.research", "Research costs data and time, and runs one project at a time. Each finished project is a lasting improvement.");

            // The Handbook, opened from the Command tab.
            t.Add("hud.help.open", "Open the Handbook")
             .Add("hud.help.title", "Handbook")
             .Add("hud.help.intro", "How the expedition works, in short.")
             .Add("hud.help.credits", "Credits pay for outposts, buildings and ships. They come from contract rewards and from what the station sells.")
             .Add("hud.help.ore", "Ore is mined at your colonies. Haulers bring it to the station, where it is sold on arrival unless you choose to keep it.")
             .Add("hud.help.alloy", "Alloy is smelted from ore in a Refinery. Alloy kept at the station pays for upgrades and research.")
             .Add("hud.help.data", "Data comes from surveys, contracts and laboratories. Research spends it.")
             .Add("hud.help.tabs_title", "The five tabs")
             .Add("hud.help.tabs", "Map shows your worlds. Colonies lists what each one makes. Fleet sets hauler routes. Research spends data. Command holds the station and the settings.")
             .Add("hud.help.log_title", "Expedition log")
             .Add("hud.help.log_empty", "No entries yet. They are added as the expedition reaches new firsts.");

            // Why a choice is held back in the opening, and the guide's new lines.
            t.Add("hud.build.reserved", "This site is kept for {0}. Your contracts need it.")
             .Add("hud.fleet.too_early", "Establish your first outpost before buying or upgrading ships.")
             .Add("guide.build.no_site", "No free site for {0}. Settle another world, or demolish a building you can spare.")
             .Add("guide.survey.for_data", "Survey {0} for more research data while you wait")
             .Add("guide.outpost.for", "Settle {0} to make room for {1}");
        }
    }
}
