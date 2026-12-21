<img src="docs/media/icon.png" width="96" align="right" alt="Long Orbit app icon">

# Long Orbit

An idle space-exploration and colony game for phones, in stylized 3D. Scout unknown
worlds, settle colonies, run hauler routes back to your station, research new technology and
push out across an endless galaxy, while your empire keeps working when the game is closed.

Built with Unity 6 and URP, portrait first. Shapes, colours and variety come from code: every
world, star system sky, ship and colony is generated from the game's seed, so no two look alike.
There are no imported models.

**Art and credits:** the fine surface grain on worlds and hulls comes from nine public-domain (CC0)
textures from Poly Haven and ambientCG, and the text is set in Chakra Petch and Noto Sans, both under
the SIL Open Font License. Each is listed with its author and licence on the in-game Credits &
licences screen (from the Settings card) and in [THIRD_PARTY_NOTICES.md](LongOrbit/THIRD_PARTY_NOTICES.md).

<p>
<img src="docs/media/colony.png" width="200" alt="A colony up close, with buildings on a terraformed world">
<img src="docs/media/gas-giant.png" width="200" alt="A banded teal gas giant">
<img src="docs/media/galaxy.png" width="200" alt="The galaxy map with explored and reachable stars">
<img src="docs/media/megaprojects.png" width="200" alt="The home system under its nebula sky, with megaproject landmarks round the star">
</p>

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

## What is in the game

- **Look:** every world has its own seeded terrain, palette, clouds and atmosphere, every star
  system has its own nebula sky, and ships and colonies wear their own paint. Open a colony for a
  close view of the settlement on its world's surface.
- **Explore:** scouts survey worlds of six types, each with its own trade-offs. Jump drives open
  neighbouring stars, and sector gates lead to new sectors without end.
- **Build:** colonies grow from outpost to developed world on fixed building sites. Gas giants
  carry orbital platforms. Every facility upgrades through ten levels, one, ten or as many as you
  can pay for at a time, and levels 5 and 10 each double what most buildings make.
- **Haul and trade:** your first hauler waits on the pad for you to launch it. Haulers run routes
  between colonies and the station, and levels 4 and 8 each double what one carries. The station
  sells what you don't keep and grows through ten levels.
- **Research:** a 24-project tree across propulsion, industry and development.
- **Goals:** sixteen contracts teach the game, endless commissions follow, and 40 milestones mark
  the way. Weekly events set goals scaled to your own empire.
- **Late game:** six five-stage megaprojects at the home star, and anomalies to analyse with research
  vessels. You choose each anomaly's result, with the numbers shown before you pick.
- **Terraforming:** reshape a colony world stage by stage, adding air, water, warmth and life. It
  visibly changes the planet, raises its output and opens a new building site.
- **Idle:** production, hauling and timers carry on while you are away, and a summary greets
  you on return.
- **Accessibility:** larger text, high contrast, status markers told apart by shape as well as
  colour, and reduced motion, which also stills the new animations.

## For developers

The game, its rules library, tests and build tools are in [`LongOrbit/`](LongOrbit/README.md). Start
there for how to run, test, build and release. Design documents:

- [The game design specification](SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md)
- [Balance and pacing notes](LongOrbit/docs/BALANCE.md)
- [Changelog](CHANGELOG.md)
