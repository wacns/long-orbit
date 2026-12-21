# Changelog

Every release is listed here, newest first. The text under a version heading becomes that
release's notes on GitHub.

## v0.30.0 - 2026-12-21

Something to catch: things now drift through your system for you to catch, and your station can go into Overdrive.

### What's Changed

- Transients. Every 3 to 5 minutes something drifts through your home system for 20 seconds: an ice comet, a pulsar echo, a trade convoy or a derelict. Tap it, or the chip at the side of the screen, and your nearest hauler flies out to fetch it without leaving its route. It docks a few seconds later with the reward.
  - Comets bring credits, pulsar echoes bring research data, derelicts bring alloy, and a trade convoy doubles what every sale pays for a few minutes.
  - Every Transient has a hidden size. Most are ordinary, a quarter are a Rich find worth three times as much, and one in twenty is a Motherlode worth ten times as much. You see which when the hauler docks.
  - Your first catch is always a comet. The first catch after half an hour pays double.
  - Your 8th catch is a Golden Derelict, worth ten minutes of income, and then every 40th. The chip counts down to it, and the golden itself always drifts in live.
  - The true odds are in the Handbook.
- Drift caches. A Transient you miss leaves a drift cache with part of its reward. Up to three wait for you, while you play or while you are away. Open them with one tap, or, after half an hour without a catch, send a hauler for the oldest one and get all of it, doubled.
- Overdrive. From your first breakpoint, a gauge at the side of the screen fills while your haulers deliver. When it is full, hold it for a moment, or press Fire, and every sale pays five times as much for 30 seconds. Charges bank, up to three, and never run down; firing again during Overdrive adds 30 seconds, so you can spend them all at once. Inside a trade convoy's window, Overdrive pays ten times as much.
- Catch milestones: Spotter, Comet Chaser, Salvager and Long Watch. Each makes the catching better: Transients stay longer, catches pay more, Overdrive lasts longer.
- Overdrive auto-fire in Settings spends charges as soon as they are ready, and spends banked charges together when you come back.
- Music. Once Transients or Overdrive arrive, a soft synthesised music bed plays under the game: slow pad notes at changing gaps, so it never loops in a way you can hear. Overdrive plays its own 30-second phrase on top while it runs, and the bed steps back for it. Music has its own volume in Settings.
- Sound. The space ambience is now three loops of different lengths layered together, so it no longer repeats every few seconds. Buying, finished levels, research, jumps and tier-ups each have a sound of their own, and quick repeats of the same sound vary a little in pitch. When several things finish together you hear the one that matters most.
- Haptics on Android: a light tick when a hauler docks, and a firmer one on a catch, a breakpoint and a completed hold. It has its own setting, on by default, and stays off in Calm mode.
- Your first hauler can now be launched from the system view too: press and hold the ring on the ship itself. The guide points there first and names the Fleet tab as the other way. Hold to launch and Launch now on the Fleet tab work as before, and a press too short says to keep holding.
- Your income readout shows the Overdrive multiplier while it runs; the times on the Next strip stay honest and do not jump.
- Welcome back now tells you about drift caches and banked Overdrive charges, with a button to open the caches.
- Calm mode keeps Transients, but quiet and still, and lets Overdrive fire by itself without the glow; the music bed plays at half its level. Reduced motion keeps Transients still and the Overdrive glow steady. High contrast and the text sizes cover everything new, and a live Transient can be caught from the strip above the tabs when a panel is open.
- Saves from earlier versions load as before. If you already have two haulers and a breakpoint, both features are ready when you open the game, with your first drift caches waiting and a short explanation of each.

### Scripted checks

New checks in SmokeRunner.Verbs, after the closing checks of the full run: a drift cache caught on return and the rest opened; a Transient appearing with its chip, its coach mark and its object in the system view; catches by tapping the object, by the chip and from the strip with a full sheet; the hauler's detour and the reward pop; Larger text; Reduced motion holding the Transient still; Overdrive by hold and by the Fire button, multiplying sale prices by five for exactly 30 seconds with amber trails, the vignette and the music, stacking banked charges, and the scene budget with a Transient on screen; Calm mode; the Golden Derelict banner and sound; the new Settings rows; the Handbook odds; a migrated save explaining both features once; every sound played once with a clip of its own, the music bed playing after the first catch and at half its level in Calm mode. After the Start-over checks, a fresh game's first hauler is launched by holding the ring on the ship in the system view, after a short press that launches nothing. New shots 36_transient_live, 36a_catch_flight, 36b_catch_pop, 36c_launch_ring, 37_overdrive_ready, 37a_overdrive_burn, 37b_drift_caches, 37c_golden and 37d_settings_music.

Checks changed on purpose: the sound check now counts 16 sounds and also requires the three ambience loops and a mix level for every sound; shots of the Settings card show the new Music row. The full list is in `LongOrbit/docs/CHECKS.md` in the repository.

## v0.29.1 - 2026-12-21

Hands on: breakpoints you feel, buying in one tap, and a steadier HUD. No change to the economy or to saves.

### What's Changed

- Breakpoints now land as a moment. Reaching one shows its own banner under the top bar ("TWIN DRILLS: x2 ore, x2 cargo", with the world it happened on), a short flash, your income under Credits rolling from the old rate to the new one, and a sound of its own. In the 3D view a gold ring goes out from the building in its colony's close-up, or round the world its haulers pick up from in the system view. The banner replaces the toast, so nothing is said twice, and the sound, flash and rolling income come with the banner, also when it waits behind another. Hauler breakpoints get the same banner and sound. In Calm mode the banner stays, with the softer reward sound and no flash or ring; with Reduced motion nothing moves.
- An Upgrades list on the Colonies tab buys anything in one tap: every building in every colony and every hauler, ranked by the income each adds for its price (a drill whose haulers are already full, or a level the colony has no power for, no longer tops the list), the ones you can afford and worth buying now lit. The tab's badge counts the upgrades that would raise your income now. The x1, Next and Max choice drives every row.
- The next breakpoint is shown at the top of each building and hauler card: a row of pips, how many levels are left to it, what it does and what those levels cost ("2 levels to TWIN DRILLS: x2 ore, x2 ore cargo for 380 cr"); once it is paid for, "Building TWIN DRILLS" until it is done. The Next button names the breakpoint it reaches ("To Twin Drills"), and each Buy button in the Upgrades list says what a tap buys ("To Lv 8", "To Twin Drills").
- Sheets keep their scroll: a price changing while you read no longer throws the list back to the top.
- The Ore slot in the top bar shows how fast you mine ("+12/s") while ore sells the moment it docks, instead of a 0. The same for alloy once a refinery runs.
- A quick tap on Hold to launch now says "Keep holding, or tap Launch now" instead of doing nothing.
- Building labels in a colony's close-up use the breakpoint's name once one is reached ("Twin Drills Lv 6").
- Phones with 3 GB of memory or less, less than 1 GB of graphics memory or an older graphics chip start on Low graphics. This is decided once, also for players who never changed the graphics setting; if that moves a game in progress to Low, a note says so once. If a phone on High still runs slowly a few seconds after you start, graphics switch to Low once and a note says so; you can switch back in Settings.

### Before release (owner)

- A release-signed Android App Bundle for the Play Console internal testing track (LongOrbit > Build Android AAB (signed); the keystore and passwords come only from environment variables).
- A TestFlight build for iPhone.
- The 15-minute device pass on one low-end Android and one iPhone (`LongOrbit/docs/DEVICE_PASS.md`), with the results recorded in these notes, before the playtest.

### Checks

The automated checks added or changed for this release are listed in `LongOrbit/docs/CHECKS.md` in the repository.

## v0.29.0 - 2026-12-21

A quicker start, and levels worth working towards.

### What's Changed

- In a new game the first survey of a home world takes 5 seconds instead of 20.
- Your first hauler now waits, loaded, for you to launch it from the Fleet tab: hold the Hold to launch button for a moment, or press Launch now once. Keyboard and switch access launch it at once. While it waits, its card shows only the launch, and a press too short says to keep holding. If you do none of these, the autopilot launches it 30 seconds after your first Extractor finishes, even with the game closed, and a countdown shows how long is left. Once it has flown, the route editor works as before.
- Upgrades can be bought x1, Next or Max. Next buys every level up to the next breakpoint, and waits until you can pay for all of them. Max buys as many levels as you can pay for now, but never past the next breakpoint. The upgrade button names the breakpoint it reaches, and otherwise says how much more the level gives, in percent. A building still upgrades one level at a time: the levels you have paid for ahead wait behind the one under way and start one after another, also while you are away. Haulers take all their levels at once.
- Breakpoints: at levels 5 and 10, Generators, Extractors, Refineries, Laboratories and Gas Harvesters double their output, and each breakpoint has its own name (an Extractor's are Twin Drills and Deep Bore). An Extractor at a breakpoint also doubles the ore cargo of the routes leaving its colony, and a Refinery the alloy cargo. Hauler levels 4 and 8 double what a hauler carries. Each building and hauler shows its next breakpoint and what it costs to get there, and a hauler shows the cargo bonus it gets from where it picks up. Reaching a breakpoint gets its own message, the reward sound and a flash of the top bar.
- After your first launch, the guide leads you to Twin Drills: the Extractor feeding your first route at level 5. The Next strip offers breakpoints too.
- The levels between breakpoints add less than before. Levels 2 to 5 cost fewer credits and need no alloy (alloy is now needed from level 6, was level 3), levels 6 to 10 cost more, and hauler upgrades are cheaper.
- Lane Plotting, Standard Parts and Trade Exchange now take 5 minutes (were 10), Deep-Core Drills 7.5 minutes (was 15) and Orbital Platforms 15 minutes (was 30).
- Megaproject stages cost twice as many credits, because a built-up economy now earns about twice as much.
- In our simulated first hour, a player who works towards breakpoints makes the first sale at about 20 seconds (was about 33) and earns about twice as much by the end of the hour. A player who upgrades one level at a time without aiming for them has a slower first hour than before.
- Saves from earlier versions keep loading. Their games never hold a hauler for launch and never set an autopilot. Buildings keep their levels but produce at the new rates: at levels 2 to 4 up to 30% less (Generators; Extractors, Refineries, Laboratories and Gas Harvesters up to 29% less, and with less power a colony may run short), at level 8 up to 5% less and at level 9 up to 13% less (Generators; Gas Harvesters 11%, the others about 8%), and at levels 5 to 7 and 10 more. A game that had built something shows one note about this when it is first loaded.

### Checks

The automated checks added or changed for this release are listed in `LongOrbit/docs/CHECKS.md` in the repository.

## v0.28.0 - 2026-12-21

Feedback you can see and hear, numbers you can read, and a goal always in view. No change to the economy or to saves.

### What's Changed

- Every number the HUD shows reads K, M, B or T once it passes 9,999: contract counts, hauler loads, prices, storage, the focus change cost and the station's safety net among them. Credits are counted exactly as before.
- Your income per second sits under your credits in the top bar, and again in a new strip above the tabs. Alloy shows per minute under your alloy: what reaches the station, or what your refineries make before the first alloy route runs, so a refinery reads as the trade it is.
- The new strip is the Next strip: three goals at a glance. Now is something to do in the next minute or two, Soon is a bigger step with how long your income needs for it, and Horizon is where you are heading. When nothing is earning towards a goal yet, the strip says what is missing, such as a working Laboratory or alloy deliveries. Tap a goal to go to it. A finished goal flashes and the next one takes its place. During the first ten contracts, Now names the next thing to do for the current one, and once it is done a tap on Now claims it; when there is nothing else to do yet, Soon shows what comes after it. After the sixteen contracts, commissions live in the Soon slot: when one is done, the slot turns gold and says what it pays, a tap claims it, and the contract bar at the top steps aside. At the two larger text sizes the strip shows Now and Soon only, so they stay readable.
- The bottom panel has three heights. It starts down at the strip, so your star, station and worlds fill the screen; opening a tab or a world brings it up to half the screen, and the button on the strip (or a swipe up or down on it) moves it between down, half and full. When the guide points at a button inside a lowered panel, the panel comes up by itself, unless you lowered it yourself while the guide was pointing there.
- Full storage no longer reads as a failure. "Storage full" and "Hauler at capacity" are now plain lines that say what clears them, for example "Haulers carry 48 of 78 ore/min: buy another hauler". The fix fits your situation: a route when there is none, a faster hauler once every hauler bay is taken, or simply the next pickup. Amber is kept for real stalls: a refinery out of ore, a colony short of power, or a route with nothing to carry or nowhere to put it.
- A reached milestone arrives as a gold banner under the top bar with its reward; tap it to go to the Command tab. With Reduced motion it appears and goes without moving.
- Collect all, at the top of the Command tab, claims every milestone and weekly event reward waiting there in one press, with one sound and one line saying what came in.
- Things you cannot use yet wait until they matter: the Research tab appears once you have enough data for a first project (or a Laboratory), the Megaprojects card when your station reaches level 6, Colony focus with your second colony, and Grow to Settlement once alloy has started to arrive. The Research tab and the Megaprojects card each open with one short card, which waits until a survey's name plate has gone. Saves from earlier versions show at once everything they already use.
- Haulers docking at the station pop up what they earned: over the station in the view of your home system, and under your income everywhere else. Steady dockings play a chime that climbs a step each time and starts again after a pause.
- A survey ends with a reveal: the world fades in from dark and its name plate shows its name and type for a moment.
- The text markers in front of world labels are replaced by icons, and rich or poor ore and sunlight get an up or down arrow, so colour is never the only sign. The text markers are still there as an accessibility setting, now off by default.
- On the Fleet tab the camera pulls back so the star, the station and the worlds your routes serve fit in the space above the panel, and it goes back to where it was when you leave the tab, unless you moved it meanwhile. A colony close-up now settles into place at once after time away instead of drifting there.
- The introduction is one card instead of three. Replay the introduction is still in Settings.
- A Calm mode setting: a flat chime, and smaller, shorter pops and name plates, for players who prefer less going on. Later updates extend it.
- High contrast, the text sizes, Reduced motion and the graphics quality setting cover everything new.

### Checks

The automated checks added or changed for this release are listed in `LongOrbit/docs/CHECKS.md` in the repository.

## v0.27.1 - 2026-12-20

Built in the cloud.

### What's Changed

- Releases are now built on GitHub's machines, with Windows, Android and iOS built at the same time, so new versions come out sooner after they are ready. The game itself is unchanged from v0.27.0.
- Android updates keep installing over earlier versions: every download is still signed with the same key, and each release checks it.
- The Windows download no longer contains an empty leftover folder from earlier builds.
- Windows and Android are now built on Linux machines, which skip one optional set of engine optimisations (Burst). The game's own code does not use them.

## v0.27.0 - 2026-12-20

A new look, from orbit to the HUD.

### What's Changed

- Every world now has its own terrain, worked out the first time you see it: continents, coastlines, mountain ridges, basins, craters, dunes and polar caps, coloured from a palette seeded for that world, so no two worlds look alike. The terrain has relief that catches the light of its star, and near the line between day and night the mountains cast long shadows.
- Seen small in the system view, worlds keep their continents, clouds and polar caps instead of fading to one flat colour, and their edges are smooth.
- Up close, the ground shows fine surface grain (rock, cracked earth, sand ripples, snow, cratered dust and dark basalt), tinted to the world's own colours.
- Atmospheres scatter the light: a blue haze on the day side, a reddish sunset band along the line between day and night, and a glow round the edge when the star is behind the world.
- Clouds form bands and spiralling storms, drift slowly, cast shadows on the ground below and catch a bright edge near the line between day and night. Once a colony has grown, its city lights show through the gaps.
- Gas giants have a dozen or more bands of different widths and colours, with swirls along their edges and small oval storms, and each band drifts at its own speed.
- Oceans catch a glint of sunlight and shade from shallow to deep, volcanic worlds glow along the seams between their crust plates, and the night side of every world keeps a faint cool light so its shape still shows. Terraformed worlds turn green by latitude, with steppe and tundra toward the poles.
- Each star system has its own sky: a nebula in its own colours, with bright cores and dark dust lanes, and a band of the Milky Way at its own angle. Jumping to another star changes the view.
- The stars behind it are sharp points of light in many brightnesses and colours, denser along the Milky Way, with a few brighter stars carrying short spikes, in place of the soft blobs.
- Your star has a moving surface: slowly churning cells, sunspots, an edge darker than its centre and a softer corona with a few prominences. Its colour follows its type.
- The galaxy map sits on a galaxy: spiral arms, dust lanes and a bright core, lighter where you have explored. Stars are points of light whose spikes show whether they are open, charted or uncharted, and lanes glow, with pulses running along open ones.
- A new finish on the whole picture: deeper blue-black space, a little more contrast and colour, and a glow kept for the brightest lights (stars, engines, windows, city lights and lava). Thin lines and the edges of worlds are smoother on phones. On Low graphics quality the glow stays on, at a lower cost, instead of switching off.
- Orbit lines are brightest just behind each world and fade round the rest of the loop, and engine trails fade from white-hot to the engine's colour.
- Ships, the station and buildings are made of painted and bare metal with panel detail and glints of sunlight, instead of pale plastic. Each colony and each ship has its own paint scheme. Solar panels are dark and glossy rather than glowing.
- Hulls reflect the sky of the system they are in.
- Shapes have bevelled edges and small details. The station's ring is a smooth band with rows of small lit windows, some on and some off. Engines have a hot flare and a short plume that grows with speed, and navigation lights blink.
- Opening a colony now shows the settlement from a three-quarter angle, with the curve of the world and its sky behind it, fitted into the clear space between the top of the screen and the bottom panel. Route lines, orbit rings, the station and passing ships no longer cross the view.
- Buildings stand on bevelled foundation slabs with markings and a dusty apron, and cast soft shadows on the ground. Empty sites show a pulsing ring, locked sites a few survey stakes. A building under construction rises from the ground behind a glowing line. Rovers are larger and have headlights.
- New fonts: Chakra Petch for headings, numbers and buttons, and Noto Sans for everything else. Resource counters keep a fixed width, so they no longer shift as they change.
- Icons throughout: credits, ore, alloy and data in the resource bar and in prices, an icon on every tab, and status markers told apart by shape as well as colour. Prices show as icon chips that turn red when you can't afford them, and tabs show a badge when something there is ready to claim or finished.
- Panels are dark indigo instead of grey, with a bright top edge. Disabled buttons show a lock and stay readable. Colours keep one meaning each: teal to act, gold for rewards, amber or red with an icon for a problem. Progress bars are thicker.
- The contract card is now a slim bar at the top that opens when you tap it and shimmers when its reward is ready. Long descriptions sit behind Details, colony rows can be tapped anywhere, and the names over worlds are small plates that no longer overlap each other or the panels.
- Panels slide in, messages slide and fade, resource counts roll up to their new values, and claims and unlocks flash.
- The loading screen shows the Long Orbit wordmark and a glowing progress bar and fades into the game. The introduction and story cards have page dots and type out their text, and Welcome back shows resource icons and counts up.
- A new Credits & licences screen, opened from the Settings card, lists every texture and font in the game with its author and licence. The textures are public domain (CC0) from Poly Haven and ambientCG, and the fonts are under the SIL Open Font License, whose full text you can read there.
- Reduced motion stops every new animation: twinkling, flickering windows, blinking lights, drifting clouds and bands, shimmer, sliding panels and rolling counts. Low graphics quality uses lighter versions of the new detail, and High contrast keeps opaque panels, white icons and thick borders.
- Saves from earlier versions load as they are.

## v0.26.0 - 2026-12-20

A proper welcome.

### What's Changed

- A short introduction greets a new game: three cards over the live view of your star, your station and your first world, with the camera moving to each. You set the pace: nothing moves on until you tap, Skip is on the first two cards, and Settings has Replay the introduction. With Reduced motion each card is a still picture.
- A story to go with it: you command the Long Orbit Expedition, sent out by the Charter Office. A few short story cards mark your firsts (your first outpost, a working supply line, a second sun and more), one at a time, never over the welcome-back summary, the route editor or a confirmation.
- Briefing notes explain the opening while you wait: what surveys and data are for, why buildings need power, how haulers turn ore into credits, and what alloy and research do. They sit at the top of the bottom panel, never block anything, and go away once you have done what they describe. Guidance off hides them.
- The hints under the contract card now say why you are waiting, not only that you are.
- The Handbook, at the top of the Command tab, explains credits, ore, alloy, data and the five tabs, and keeps a log of the expedition's firsts.
- A loading screen with a real progress bar now replaces the frozen pause after the Unity logo.
- Fixed three places where a new player could get stuck: the first colony now keeps its last building site for the Refinery the next contract needs, ships can no longer be bought before the first outpost (the credits are needed for it), and the guide keeps pointing somewhere when every site is full or research data runs short.
- The weekly event, empire and megaproject cards now appear on the Command tab once the first six contracts are done, so the opening shows the station and the market first.
- Saves from earlier versions load as they are: a game already under way is not shown the introduction or the story cards it has passed, and gets one line about its time away on the next welcome back. Use Replay the introduction in Settings to see it.

## v0.25.0 - 2026-12-20

Easier to install on iPhone.

### What's Changed

- The iOS download is now ad-hoc signed, like most sideloadable apps; some installers look for a signature before they offer to install. You still install it with your own Apple ID through SideStore, LiveContainer, Sideloadly or a similar tool.
- Long Orbit has its own source feed for iOS installers: add https://raw.githubusercontent.com/wacns/long-orbit/main/LongOrbit/source/long-orbit.json once in SideStore, AltStore, LiveContainer or Feather, and new versions appear there as they are released.

## v0.24.0 - 2026-12-20

Keep building while you're away.

### What's Changed

- Build queue: while a megaproject stage is being built, the Megaprojects card offers Queue next instead of Start. Up to three more stages can wait behind it, and they start by themselves, one after another, the moment the stage ahead finishes, even while the game is closed.
- Terraforming has its own queue: queue the next stage of the world under way, or of another world, from its Terraforming card. Up to three stages wait there too.
- A queued stage is paid when you queue it, at the price it will have when it starts: the stages ahead of it count, and so does a megaproject or world that will be complete by then.
- The new Build queue card on the Command tab lists every waiting stage in order, with when it starts and is ready and what you paid. Cancel gives back everything it cost; alloy the station has no room for is sold, and the message says so.
- Credits for a queued stage count for Colony Development weeks when the stage starts.
- If you look in once a day, your credits no longer pile up into the hundreds of millions: they go into megaprojects and terraforming while you're away.
- Fixed: changing an auto-sell reserve just as a stage finished could leave the Megaprojects card showing the old stage and prices.
- Saves from earlier versions load with an empty queue.

## v0.23.0 - 2026-12-20

Long Orbit, all the way through.

### What's Changed

- The weekly exploration event is now called Star Survey, and the third sector milestone is now Far Reach.
- The working title is gone from the game, its files and the project: the save file, settings and everything else now carry the Long Orbit name. Your progress and settings come with you automatically, including a save from v0.22.0.
- The project's home on GitHub is now github.com/wacns/long-orbit. Old links still lead there.
- The Android and iOS app id is now final: com.wacns.longorbit. It changed from v0.22.0, so this version installs as a new app on phones; earlier builds were never in a store.

## v0.22.0 - 2026-12-20

Project Frontier is now Long Orbit.

### What's Changed

- The game has its name: Long Orbit. It shows under the app icon, in the window title and in Settings. "Project Frontier" was a working title.
- On Windows, your progress comes with you: the first launch copies your save from the old folder, and leaves the old one where it was.
- On Android and iOS the app has a new identity (com.longorbit.game), so it installs as a new app next to any earlier build rather than replacing it. Earlier builds were never published in a store.
- Download files are now named LongOrbit-<version>.

## v0.21.0 - 2026-12-20

Make your worlds your own.

### What's Changed

- Terraforming: research Planetary Engineering, then open a colony that has every building site of its world open and start terraforming it from the new Terraforming card. A world goes through four stages, each taking hours, and keeps working normally all the while.
- What changes depends on the world: a rocky world gains an atmosphere and seas, a desert world gains water, a frozen world warms and its ice melts into seas, a volcanic world cools and its skies clear, and an ocean world fills with life. The card shows each of these and how far it has come.
- Every stage adds 10% to ore extraction, smelting and laboratory output on that world, and the last one opens a new building site there. Nothing is ever undone.
- You can see it happen: the planet's sky thickens and turns blue, seas spread, ice recedes, lava fades and green spreads across the land, both in the system view and up close.
- One world is terraformed at a time. Each costs credits, alloy and research data, and every world you finish makes the next one dearer, so it stays a goal for weeks. The Empire card shows which world is under way, and its label in the system view says so too.
- Credits spent on terraforming count for Colony Development weeks.
- Two new milestones: First Breath and Worldshaper.
- Saves from earlier versions load with every world as it was.

## v0.20.0 - 2026-12-20

Something new every week.

### What's Changed

- Weekly events: every week, Monday to Monday (UTC), brings one of four events in turn: Star Survey (survey worlds, open star systems, analyse anomalies), Industrial Initiative (deliver alloy to the station), Scientific Breakthrough (research data, plus every research project and analysis you finish) and Colony Development (invest credits in colonies, facilities, ships, the station, megaprojects and jumps).
- Each event has three tiers. Their goals are set from your own empire when the week starts, so they fit a new colony and a sprawling one alike.
- Rewards are credits, alloy and research data worth a few hours of your empire's output. The third tier also earns a commendation, shown on the Empire card. They are a bonus, not power: nothing in them is only available that week.
- Everything counts while the game is closed too, and nothing is lost by being away: rewards stay claimable for a week after an event ends, then they are added for you.
- A This week card at the top of the Command tab shows the event, your progress on each tier, a Claim button once a tier is reached, how many days are left and which event comes next.
- Two new milestones: Regular and Decorated.
- Saves from earlier versions join the current week's event when they load.

## v0.19.0 - 2026-12-20

Anomalies: something to find out there.

### What's Changed

- Star systems beyond your home now hide anomalies: derelict hulks, ion storms, ancient beacons, crystal fields, gravitational lenses and signal sources. A scout survey of a world reveals any anomaly near it, shown as a marker in the system view.
- New research vessels study them. Research Anomaly Science, buy a vessel on the Fleet tab, then tap an anomaly and press Analyse. An analysis costs research data and takes a few hours, more the further from home it is, and it finishes even while the game is closed.
- When the analysis is done you choose one result, with every number shown before you pick: credits, alloy, research data, a permanent bonus to ore, power or laboratories on the nearby world, or saved coordinates that make your next jump in that sector a quarter cheaper. Nothing is left to chance.
- Research data finally has a steady use: anomalies further out cost more to analyse and give more back.
- A new Discoveries card on the Fleet tab lists everything your scouts have found and what came of it.
- Three new milestones: Field Scientist, Strange Skies and Xenologist.
- Saves from earlier versions load as before, and anomalies near worlds you already surveyed are waiting for you.
- Scouts and other ships now fly smoothly along their whole trip; before, their position only moved every couple of minutes.
- Detail lines on coloured buttons are easier to read.

## v0.18.0 - 2026-12-20

Worlds worth a closer look.

### What's Changed

- Planets show real surface detail up close: cratered rock, dune fields on deserts, glowing lava cracks on volcanic worlds, blue crevasses on ice and turquoise shallows along ocean coasts.
- Gas giants swirl, with turbulent bands, a great storm, and teal or rose palettes alongside the classic tan. Their haze matches their colours.
- Clear day and night sides with a crisp terminator, an atmosphere glow on the sunlit edge, sun glint on the oceans, and city lights that stand out on darker nights.
- Sharper, richer biome colours, while planets seen from afar stay clean and steady.
- The app icon's planet is redrawn with the new surface.

## v0.17.0 - 2026-12-20

A face for the home screen.

### What's Changed

- LongOrbit has its own app icon: a ringed gas giant with a scout in orbit on the deep-indigo nebula, rendered from the game's own planets and ships.
- On Android the icon is an adaptive icon, so it fits your launcher's shape and moves with it.
- The splash screen shows the same planet on the game's indigo before the game opens.

## v0.16.0 - 2026-12-20

Megaprojects: great works for the late game.

### What's Changed

- Six megaprojects to build at your home star: the Orbital Ring, Dyson Lattice, Deep-Space Array, Trade Concourse, Stellar Foundry and Hyperlane Beacon. Each has five stages, built one at a time from the new Megaprojects card on the Command tab, and every finished stage is a permanent bonus for your whole empire.
- Each finished stage appears in your home system: rings, panels, dishes and spires grow around the star and the station.
- Megaprojects open at command station level 6 and cost millions of credits, alloy from the station and research data, so late-game credits and data have something to build towards. Each project you complete makes the next one dearer.
- Auto-sell now keeps a reserve: choose how much ore or alloy the station keeps (from none up to filling the station), and deliveries beyond that are sold on arrival. Saving alloy no longer stalls your haulers at a full station.
- Autonomous Operations, which keeps colonies producing for 24 hours while you are away, is now a mid-game project after the Colonial Charter and the Sector Gate. Long Watch follows it.
- Saves from earlier versions load as before: auto-sell on means sell everything, off means keep everything.

## v0.15.0 - 2026-12-20

A balance pass for the long game.

### What's Changed

- Pacing was measured with a 30-day simulation of engaged, casual and once-a-day players, and the late game retuned so it stays worth returning to for weeks.
- Facility levels 6 to 10 now cost considerably more, so a fully upgraded colony is a long-term goal instead of a day-two certainty. Levels 1 to 5 cost the same as before.
- Command station levels 7 to 10 cost more; levels 2 to 6 are unchanged, so the first upgrades still come in your first hour.
- Commission targets and rewards stop growing after the eighteenth round, so late commissions take hours rather than days. They keep coming and keep their numbering.
- The Architect milestone now asks for 24 facilities instead of 30, which fits in the colonies you can run.
- The first-hour experience, all sixteen contracts and early prices are unchanged.

## v0.14.0 - 2026-12-20

Easier to read, easier to tap.

### What's Changed

- New Text size setting (Normal, Large, Larger) scales all text, buttons and map labels together.
- New High contrast setting: brighter secondary text, solid panels and stronger borders and outlines.
- Status no longer relies on colour alone: labels that need action are marked with », finished ones with *, worlds' ore and sunlight say high or low, and lanes to reachable stars are dashed. Status markers can be turned off in Settings.
- Every greyed-out action now says why (for example, which resource is short).
- All buttons and tabs are larger and easier to tap.
- Building sites on a colony now read "Build here".

## v0.13.0 - 2026-12-20

Your empire at a glance, and milestones to chase.

### What's Changed

- New Empire card on the Command tab: systems open, furthest sector, colonies, worlds surveyed, total credits earned and how long your empire has been running.
- 33 permanent milestones in bronze, silver and gold tiers reward exploring, building, trading and research. Claim each once for a credits and research data bonus; the card shows the next ones you are closest to.
- A toast and a fanfare announce each milestone as you reach it.
- Saves from earlier versions unlock the milestones they have already achieved, ready to claim.

## v0.12.0 - 2026-12-20

Orbital platforms: gas giants open for business.

### What's Changed

- New research, Orbital Platforms (Development), lets you settle surveyed gas giants with ring stations that orbit the planet instead of buildings on the ground.
- New facility, the Gas Harvester, built only on gas-giant platforms: it skims atmospheric gases and sells them on the spot, earning credits every second. Market bonuses from research and the station apply.
- Generators on gas giants run at 150% from atmospheric fusion. There is no ore to mine in orbit, so bring ore in by hauler if you want to refine there.
- Gas-giant colonies show four platforms circling the planet, each carrying its facility; tap a platform to build or upgrade.

## v0.11.0 - 2026-12-20

Groundwork for more languages.

### What's Changed

- Every piece of text the game shows, from buttons and hints to research names and contract goals, now comes from a single string table. English reads exactly as before; adding another language is now a matter of adding a table.
- Numbers are formatted the same way whatever language the device is set to.
- City lights on young colonies are now a small cluster around the buildings instead of a wide speckle, growing as the colony does.

## v0.10.0 - 2026-12-20

A richer universe to look at.

### What's Changed

- A new sky: layered nebula clouds in teal and violet, dark dust lanes, a faint galactic band and fine background stars, different in every universe.
- Stars burn: an animated corona of rays and a bright limb around every sun.
- Scouts and haulers leave glowing engine trails, cyan and amber; jump scouts leave a streak across the galaxy map.
- Planets glow softly along the line between day and night, and colonised worlds show city lights on their night side that spread as the colony grows.
- Low graphics quality uses a lighter sky and shorter trails; Reduced motion freezes the corona.

## v0.9.0 - 2026-12-20

The game now shows you where to tap.

### What's Changed

- Guidance for your first session: from your first survey to your first jump, a gold ring highlights the next button or world to tap, and a short hint under the contract card says what it does.
- Guidance knows where you are: if you wander to another tab or view, it points you back first. If research needs more data than you have, it suggests building a laboratory.
- It stops by itself after the First Jump contract, and you can turn it off in Settings (Guidance hints).
- With Reduced motion on, highlights stay steady instead of pulsing.

## v0.8.0 - 2026-12-20

Upgrade your command station.

### What's Changed

- The command station now has ten levels, upgraded from a new Station card at the top of the Command tab.
- Each level adds 50% more ore and alloy storage at the station, speeds up every hauler trip that docks there, and raises the price your goods sell for. Levels 3, 6 and 9 add a hauler bay.
- The station visibly grows: a second habitat ring, extra solar wings and docking arms, then antennas and brighter lights, wrapped in scaffolding while an upgrade is under way.
- Known limit: alloy prices rise only in whole credits, so the alloy price steps up at station level 6 rather than gradually. Ore prices rise every level.

## v0.7.0 - 2026-12-20

An endless universe.

### What's Changed

- Beyond your home sector lie more: once you open a sector's farthest star, a gate lane leads to a new sector of fourteen stars, and so on without end. Each new sector is placed further out on the galaxy map.
- New research, Sector Gate (Propulsion), lets scouts jump through gate lanes. Gate jumps cost three times a normal jump and take five minutes longer.
- The galaxy map shows every sector you have reached, with violet gate lanes and sector labels.
- Jump prices now grow steadily instead of doubling with every system, so distant sectors stay within reach. The first two jumps cost the same as before; later ones cost far less.
- Haulers can run routes across sector gates.

## v0.6.0 - 2026-12-20

Sound, and settings to suit your device.

### What's Changed

- The game has sound: soft taps, confirmations, completion chimes, reward flourishes, launch whooshes and a quiet ambient space backdrop. Every sound is synthesised by the game itself.
- New Settings card on the Command tab: sound on or off, effects and ambience volume, reduced motion, and graphics quality.
- Reduced motion turns off the completion pulse, the building glow and rover driving, and makes the camera move instantly.
- Low graphics quality turns off bloom and vignette, lowers the render resolution and caps the frame rate at 30 to save battery.

## v0.5.0 - 2026-12-20

A research tree worth planning around.

### What's Changed

- Research grows from 8 to 20 projects in three branches: Propulsion, Industry and Development. The Research tab groups them and shows how far along each branch you are.
- Propulsion: faster surveys, quicker hauler round trips, shorter and cheaper jumps, and a fourth scout.
- Industry: faster and cheaper construction and upgrades, and second-tier extraction and smelting.
- Development: better market prices, 36 hours of offline production, and a seventh colony.
- Every new project has a real, tested effect on the game. Saves from earlier versions keep all their research.

## v0.4.0 - 2026-12-20

Living colonies and goals that never run out.

### What's Changed

- Rovers drive between the buildings of every working colony, and park when production stops.
- A ring of light pulses across the ground when a construction or upgrade finishes, and working buildings glow gently while they produce.
- Colony focus is now a real choice: the chosen speciality works 30% faster, the other two kinds of work 15% slower.
- After the sixteenth contract, endless commissions take over: alloy shipments, ore quotas, trade drives and research pushes that grow each round, with growing rewards. Saves that had already finished every contract pick them up from the moment they load.
- Fixed: on some launches all on-screen text appeared scrambled or was missing. The game now uses Unity's standard text renderer.

## v0.3.0 - 2026-12-20

The galaxy opens up: a sector of fourteen star systems linked by jump lanes.

### What's Changed

- New galaxy map: every star of your sector in 3D, with jump lanes, open, charted and uncharted systems, and your scouts flying between them. Open it from the system view or the Command tab.
- The Jump Drive now lets scouts make jump expeditions to any star linked to a system you have opened, instead of opening a single neighbour automatically. Each opened system brings back research data. Jumps launched at the same time each pay the next price.
- You can own up to three scouts and run surveys and jumps in parallel.
- Up to six colonies, and haulers can run routes between colonies in different systems.
- Seven new contracts take you from your first jump to running five worlds across charted space.
- Saves from earlier versions keep working. If your save already reached the neighbouring system, it stays open.

## v0.2.0 - 2026-12-20

Buildings now show their progress.

### What's Changed

- Every facility has three looks as it levels up (levels 1-3, 4-6 and 7-10): taller towers, extra tanks, panels, cranes and antennas, and brighter lights. You can tell a veteran mine from a new one at a glance.
- A facility being upgraded is wrapped in scaffolding with a warning light until the work finishes.
- Buildings, ships and the station have finer surface detail: subtle panel seams and colour variation, drawn without any texture files.
- The colony close-up looks across the planet's surface instead of straight down, and buildings are larger, so their shapes read clearly.
- More reliable automated checks for the game's text when it runs unattended.

## v0.1.1 - 2026-12-20

Safer saves and a repeatable release process. No gameplay changes.

### What's Changed

- Saves are now written beside the old file and swapped in, with the previous save kept as a backup, so a crash or power loss during saving can no longer lose progress.
- If the newest save cannot be read, the game restores the previous one. An unreadable save is kept on disk instead of being overwritten by a new game.
- Saves from v0.1.0 load unchanged; an automated test now guards this for every future version.
- The app shows its version number, and Android/iOS build numbers now increase with each release.
- Removed the tester time-skip switch from released builds, the unused store and analytics packages (the Android app no longer asks for the billing permission), and leftover prototype wording.
- Releases are now produced by one script that builds Windows, Android and iOS from the same commit, checks each file, and verifies the published downloads.

## v0.1.0 - 2026-12-19

First builds for Windows, Android and iOS.

### What's Changed

- Full loop playable offline: survey worlds, found outposts, build and upgrade facilities, haul ore and alloy, research, unlock a second star system.
- Colonies keep working while the game is closed, with a welcome-back summary.
- Stylized 3D system and colony views with procedurally shaded planets, in portrait.
- Ten guiding contracts, and guards so a new player cannot run out of income.
