<img src="docs/media/icon.png" width="96" align="right" alt="Long Orbit app icon">

# Long Orbit

An idle space-exploration and colony game for phones, in stylized low-poly 3D. Scout unknown
worlds, settle colonies, run hauler routes back to your station, research new technology and
push out across an endless galaxy, while your empire keeps working when the game is closed.

Built with Unity 6 and URP, portrait first. Everything you see, from the planets and the sky to the
ships and the app icon, is generated in code. There are no imported textures or models.

<p>
<img src="docs/media/colony.png" width="200" alt="A rocky colony world up close, with buildings on its sites">
<img src="docs/media/gas-giant.png" width="200" alt="A teal gas giant with orbital platforms">
<img src="docs/media/galaxy.png" width="200" alt="The galaxy map with explored and reachable stars">
<img src="docs/media/megaprojects.png" width="200" alt="The home system with megaproject landmarks round the star">
</p>

## Download

Every release is on the [Releases page](https://github.com/wacns/project-frontier/releases), with
checksums. Each release has:

| Platform | File | Notes |
|---|---|---|
| Windows (x64) | `LongOrbit-<version>-win-x64.zip` | Unzip and run `LongOrbit.exe`. Checked by an automated play-through before every release. |
| Android (ARM64) | `LongOrbit-<version>-android-debug.apk` | Debug-signed; install with "unknown sources" allowed. Not yet tried on a real phone. |
| iOS | `LongOrbit-<version>-ios-unsigned.ipa` | Unsigned; it has to be signed by the tool you install it with. Not yet tried on a real iPhone. |

Releases are pre-releases while the game is in active development. Saves carry over between
versions. The game was called Project Frontier (a working title) until v0.22.0; releases before
that carry the old name.

## What is in the game

- **Explore:** scouts survey worlds of six types, each with its own trade-offs. Jump drives open
  neighbouring stars, and sector gates lead to new sectors without end.
- **Build:** colonies grow from outpost to developed world on fixed building sites. Gas giants
  carry orbital platforms. Every facility upgrades through ten levels.
- **Haul and trade:** haulers run routes between colonies and the station. The station sells what
  you don't keep and grows through ten levels.
- **Research:** a 24-project tree across propulsion, industry and development.
- **Goals:** sixteen contracts teach the game, endless commissions follow, and 40 milestones mark
  the way. Weekly events set goals scaled to your own empire.
- **Late game:** six five-stage megaprojects at the home star, and anomalies to analyse with research
  vessels. You choose each anomaly's result, with the numbers shown before you pick.
- **Terraforming:** reshape a colony world stage by stage, adding air, water, warmth and life. It
  visibly changes the planet, raises its output and opens a new building site.
- **Idle:** production, hauling and timers carry on while you are away, and a summary greets
  you on return.
- **Accessibility:** larger text, high contrast, status markers that don't rely on colour, and
  reduced motion.

## For developers

The game, its rules library, tests and build tools are in [`Frontier/`](Frontier/README.md). Start
there for how to run, test, build and release. Design documents:

- [The game design specification](SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md)
- [Balance and pacing notes](Frontier/docs/BALANCE.md)
- [Changelog](CHANGELOG.md)
