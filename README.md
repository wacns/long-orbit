<img src="docs/media/icon.png" width="96" align="right" alt="Long Orbit app icon">

# Long Orbit

<!-- The opening as a GIF, made by LongOrbit/tools/store-gif.ps1 from a store-shots run; shown once docs/media/opening.gif is committed:
<p><img src="docs/media/opening.gif" width="270" alt="The first minute of Long Orbit: a world fades in from the dark, the first hauler launches and docks with a pop, and Twin Drills lands with its banner"></p>
-->

**Send a scout into the dark, watch an unknown world fade in, and grow a colony empire that keeps
working while your phone is in your pocket.**

- **No ads.** Not one, ever.
- **No purchases.** Nothing to buy, no premium currency, no timers you pay to skip.
- **Nothing lost while away.** Every timer finishes while the game is closed, and mines,
  refineries and haulers keep working for up to 12 hours (36 after research). A summary greets you
  when you come back.

<p>
<img src="docs/media/colony.png" width="200" alt="A colony up close, with buildings on a terraformed world">
<img src="docs/media/gas-giant.png" width="200" alt="A banded teal gas giant">
<img src="docs/media/galaxy.png" width="200" alt="The galaxy map with explored and reachable stars">
<img src="docs/media/megaprojects.png" width="200" alt="The home system under its nebula sky, with megaproject landmarks round the star">
</p>

## What is in the game

- **Explore:** scouts survey worlds of six types, each with its own trade-offs, and every new world
  fades in from the dark with its name. Jump drives open neighbouring stars, and sector gates lead
  to new sectors without end.
- **Build:** colonies grow from outpost to developed world on fixed building sites. Gas giants
  carry orbital platforms. Every facility upgrades through ten levels, bought one at a time, up to
  the next breakpoint, or as many as you can pay for, and levels 5 and 10 are breakpoints that each double what most buildings
  make, with a banner and a sound of their own. The Upgrades list buys the best next level in one tap.
- **Haul and trade:** your first hauler waits on the pad for you to launch it, and every docking
  pops with what it earned. Haulers run routes between colonies and the station, and levels 4 and 8
  each double what one carries. The station sells what you don't keep and grows through ten levels.
- **Research:** a tree of 24 research projects across propulsion, industry and development.
- **Goals:** sixteen contracts teach the game, endless commissions follow, and 44 milestones mark
  the way (the four for catches arrive with a later update). Weekly events set goals scaled to your
  own empire. The Command tab keeps your station on one side and everything to claim on the other.
- **Late game:** six five-stage megaprojects at the home star, and anomalies to analyse with research
  vessels. You choose each anomaly's result, with the numbers shown before you pick.
- **Terraforming:** reshape a colony world stage by stage, adding air, water, warmth and life. It
  visibly changes the planet, raises its output and opens a new building site.
- **Your save is yours:** copy your game as a save code to keep it safe or move it to another
  phone. No account, and nothing is sent anywhere.
- **Look:** every world has its own seeded terrain, palette, clouds and atmosphere, every star
  system has its own nebula sky, and ships and colonies wear their own paint. Open a colony for a
  close view of the settlement on its world's surface.
- **Accessibility and comfort:** larger text, high contrast, status markers told apart by shape as
  well as colour, reduced motion, a Calm mode, a tap alternative to every hold, and an optional
  smooth 60 frames a second while you touch the screen.

## Download

Every release is on the [Releases page](https://github.com/wacns/long-orbit/releases), with
checksums. Each release has:

| Platform | File | Notes |
|---|---|---|
| Windows (x64) | `LongOrbit-<version>-win-x64.zip` | Unzip and run `LongOrbit.exe`. Checked by an automated play-through before every release. |
| Android (ARM64) | `LongOrbit-<version>-android-debug.apk` | Debug-signed; install with "unknown sources" allowed. Not yet tried on a real phone. |
| iOS | `LongOrbit-<version>-ios-unsigned.ipa` | Unsigned; it has to be signed by the tool you install it with. Not yet tried on a real iPhone. |

Releases are pre-releases while the game is in active development. Saves carry over between
versions.

## How it is made

Built with Unity 6 and URP, portrait first. Shapes, colours and variety come from code: every
world, star system sky, ship and colony is generated from the game's seed, so no two look alike.
There are no imported models.

**Art and credits:** the fine surface grain on worlds and hulls comes from nine public-domain (CC0)
textures from Poly Haven and ambientCG, and the text is set in Chakra Petch and Noto Sans, both under
the SIL Open Font License. Each is listed with its author and licence on the in-game Credits &
licences screen (in Settings, behind the gear in the top bar) and in
[THIRD_PARTY_NOTICES.md](LongOrbit/THIRD_PARTY_NOTICES.md).

## For developers

The game, its rules library, tests and build tools are in [`LongOrbit/`](LongOrbit/README.md). Start
there for how to run, test, build and release. Design documents:

- [The game design specification](SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md)
- [Balance and pacing notes](LongOrbit/docs/BALANCE.md)
- [Scripted checks, release by release](LongOrbit/docs/CHECKS.md)
- [Changelog](CHANGELOG.md)
