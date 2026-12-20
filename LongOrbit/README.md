# Long Orbit — the game

The game described in
[SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md](../SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md):
stylized low-poly 3D, portrait, Unity 6 + URP, with the whole
scan → discover → colonize → produce → haul → research → unlock loop and its late game running
locally on the device. It is developed as a production game and released in small increments
(see [CHANGELOG.md](../CHANGELOG.md)); the release pipeline is described under "Releasing" below.

## What is in it

- **3D diorama:** a star, orbiting worlds, a station, a scout and haulers, all built from code
  (no imported art, so there are no asset licences to track). Planets are smooth spheres
  shaded per pixel (per-type surface detail, palettes, seas, lava, clouds, atmosphere halo) with
  no texture files; the app icon is rendered from the same assets. Orbit, pan and pinch/scroll zoom.
- **Exploration:** send the scout to an unknown world; it reveals the world's type, ore richness,
  sunlight and building sites. Six world types with different trade-offs.
- **Colonies:** establish an outpost, build on fixed sites (Generator, Extractor, Refinery,
  Laboratory, Depot), upgrade them on timers, pick a colony focus, grow the colony tier.
- **Logistics:** assign haulers to routes between colonies and the station. The HUD says in plain
  words what is limiting each colony and route (storage full, hauler at capacity, short of ore,
  short of power).
- **Research:** twenty-three projects in three branches. Propulsion: hauler capacity and speed, faster
  surveys, the Jump Drive, faster and cheaper jumps, a fourth scout, the sector gate. Industry: power, extraction and
  refining in two tiers, faster and cheaper construction. Development: storage, laboratories,
  market prices, longer offline accrual, a seventh colony, orbital platforms and research
  vessels. One project runs at a time.
- **Command station:** ten levels, upgraded from the Command tab on a timer. Each level adds 50%
  station storage, 3% shorter round trips to and from the station and a 2% higher market bonus
  (exact for ore; alloy's price is whole internal units, so it rises in 10% steps); levels 3, 6
  and 9 each add a hauler bay. The station model grows at levels 4 and 7.
- **Contracts and commissions:** sixteen contracts walk a new player through the loop without
  outside instructions; endless commissions follow.
- **Weekly events:** one event a week (UTC), rotating between Star Survey, Industrial
  Initiative, Scientific Breakthrough and Colony Development, with three tiers of goals measured
  from the player's own empire when the week starts. Unclaimed rewards are granted automatically
  after a grace week.
- **Sound and settings:** procedural sound effects and ambience, volume, reduced motion, graphics
  quality, and accessibility options (larger text, high contrast, status markers).
- **Empire and milestones:** an Empire card on the Command tab with headline figures (systems
  open, colonies, worlds surveyed, credits earned, time since founding) and 36 permanent
  milestones in three tiers (surveys, systems, sectors, colonies, facilities, the station,
  credits, ore, alloy, contracts, commissions, research, anomalies). Each is reached once, announced with a
  toast, and pays a small credits and data reward when claimed. Older saves unlock what they
  already meet when loaded.
- **Megaprojects:** six great works built at the home star from the Command tab (Orbital Ring,
  Dyson Lattice, Deep-Space Array, Trade Concourse, Stellar Foundry, Hyperlane Beacon), five
  stages each, one stage at a time. Each stage costs millions of credits plus alloy and data,
  takes 2-10 hours and adds a permanent, capped empire-wide bonus; finished stages grow a landmark
  in the home system. They open at station level 6 and are the late-game credit sink.
- **Anomalies:** star systems beyond home hold up to two anomalies each (derelict hulks, ion
  storms, ancient beacons, crystal fields, gravitational lenses, signal sources), placed from the
  seed and found by scout surveys. A research vessel (after the Anomaly Science project, bought on
  the Fleet tab) analyses one for research data over 2-12 hours; then the player picks one of the
  results shown with their numbers in advance: credits, alloy, data, a permanent bonus to the
  nearby world, or saved coordinates that make one jump in that sector cheaper. The Fleet tab's
  Discoveries card lists everything found.
- **Auto-sell above a reserve:** the station keeps ore and alloy deliveries up to a chosen amount
  (sell all, a few steps, fill the station, or keep all) and sells the rest on arrival.
- **Idle:** colonies and haulers keep working while the game is closed, up to 12 hours (24, then 36
  after research; Autonomous Operations is a mid-game project). Timers always finish. A
  "welcome back" summary shows what happened.

## Layout

```text
LongOrbit/
  Client.Unity/                 Unity 6000.7 project (URP)
    Assets/LongOrbit/Core/       Game rules. Pure C#, no UnityEngine reference.
    Assets/LongOrbit/Client/     3D view, camera, HUD, save file, smoke runner.
    Assets/LongOrbit/Editor/     Creates the scene and assets from code; builds the player.
    Assets/LongOrbit/Shaders/    Six small URP shaders (planet, atmosphere, lit toon, unlit/glow,
                                nebula sky, star corona). All procedural, no textures.
    Assets/LongOrbit/UI/         UI Toolkit stylesheet and theme.
  Tests/LongOrbit.Core.Tests/    xUnit tests that compile the Core sources unchanged.
  Build/Windows/                Built player (generated, not source).
  Logs/                         Unity logs and smoke-run output (generated).
```

The rules in `Core` are deterministic and use whole-number fixed-point amounts only, so the same
code can later run on a server (spec M5).

## Run, test, build

Play the built game (portrait window):

```powershell
& "Build\Windows\LongOrbit.exe"
```

Run the rules tests:

```powershell
dotnet test Tests\LongOrbit.Core.Tests
```

Rebuild everything from source (regenerates the scene, materials and UI panel, then builds):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -quit -projectPath Client.Unity -executeMethod LongOrbit.EditorTools.LongOrbitBuild.SetupAndBuildWindows -logFile Logs\build.log
```

Run every automated check (rules tests, build, three scripted runs of the built game). The game
window opens and closes by itself; the screen does not need to be on:

```powershell
.\verify.ps1
```

Screenshots and results land in `Logs/smoke` and `Logs/smoke-save`.

### Android

Needs Unity's Android Build Support with its SDK, NDK and OpenJDK modules (installed on this PC).

```powershell
New-Item -ItemType Directory -Force Logs\tmp | Out-Null; $env:TEMP = "$PWD\Logs\tmp"; $env:TMP = $env:TEMP
```

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -quit -projectPath Client.Unity -buildTarget Android -executeMethod LongOrbit.EditorTools.LongOrbitBuild.SetupAndBuildAndroid -logFile Logs\build-android.log
```

The first command points Java's temp folder away from `AppData`. The build that produced the APK
was run that way; without it Gradle failed here (see "Mobile status" below).

Output: `Build/Android/LongOrbit.apk` (IL2CPP, ARM64, portrait, debug-signed). Install it with
`adb install -r Build\Android\LongOrbit.apk` or by copying it to a phone.

### iOS (no Mac needed)

Unity exports an Xcode project on Windows; a GitHub-hosted Mac compiles it without signing.

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -quit -projectPath Client.Unity -buildTarget iOS -executeMethod LongOrbit.EditorTools.LongOrbitBuild.SetupAndBuildIOS -logFile Logs\build-ios.log
```

Zip `Build/iOS/Xcode` as `LongOrbitXcode.zip` (forward-slash paths), attach it to the `ios-export`
release of the GitHub repository, then run the **iOS unsigned IPA** workflow
(`.github/workflows/ios-unsigned.yml`). The .ipa is a workflow artifact. It is unsigned: the tool
that installs it on a device has to sign it.

After building for Android or iOS the Unity project stays on that platform; the next Windows build
switches it back and re-imports assets, which takes a few extra minutes.

In the Unity editor: open `Client.Unity`, run **LongOrbit > Setup Project** once, open
`Assets/LongOrbit/Scenes/Main.unity` and press Play.

## Releasing

```powershell
python tools\release.py
```

One command builds Windows, Android and iOS from the current commit, runs every check, and
publishes a GitHub pre-release named after `VERSION`. Before running it: bump `VERSION`, add the
matching `## vX.Y.Z` entry to `../CHANGELOG.md` (it becomes the release notes) and commit.
`--dry-run` builds and checks without publishing; `--resume` reuses files already built for the
same commit after an interrupted run, and the iOS cloud build started for it; `--no-ccache` builds
iOS on the Mac without its compiler cache (to throw a bad cache away for good, raise
`cache_version` in `.github/workflows/ios-unsigned.yml`). The script refuses to publish if the working tree is dirty,
if a build's version is wrong, or if the local Windows account name appears inside any file.

## How the economy is computed

- One tick is one second. Within a tick, routes move cargo first (in route order), then each
  colony extracts, refines and researches. See `Core/Economy.cs`.
- Offline time is not "rate × hours". The engine steps tick by tick, and when two consecutive
  ticks prove the flows are steady it jumps straight to the next moment a buffer fills, empties
  or a job ends. The result is identical to stepping every second; the tests check this.
- Time only moves forward on a fixed one-second grid, so settling once over a long absence
  gives exactly the same state as settling many times over its pieces.

## Balance and pacing

A pacing simulator (`Tests/LongOrbit.Core.Tests/Pacing/PacingSim.cs`) plays 30 days of the game
through the public commands, as an engaged, a casual or a once-a-day player, and logs when each
contract, milestone, research project, station level and sector arrives. `PacingTests.cs` keeps
the pacing within broad bands as part of the normal test run.

[docs/BALANCE.md](docs/BALANCE.md) covers the v0.14.0 balance pass: the method, the timeline
before and after, every number changed and why, and the concerns still open. To regenerate the
full before/after report (about 30 seconds):

```powershell
$env:LONGORBIT_PACING_REPORT = "$PWD\pacing.txt"
dotnet test Tests\LongOrbit.Core.Tests --filter PacingReport.WriteFullReport
```

## What is checked before every release

`.\verify.ps1` runs all of this in one go and prints a summary; `tools/release.py` runs it again on
the packaged build before publishing.

| Check | Result (v0.20.0) |
|---|---|
| `dotnet test` on the rules, including a 30-day pacing simulation of three kinds of player | 220 of 220 pass |
| Unity 6000.7.0f1 headless compile and Windows x64 build | Succeeds |
| Scripted run, whole game (`-smoke`): opening, contracts, every tab, galaxy and sectors, station, orbital platforms, milestones, megaprojects, anomalies, weekly events, accessibility settings | 236 of 236 checks, no logged errors |
| Scripted run, play then quit through the real save path (`-smoke-save`) | 10 of 10 |
| Scripted run, relaunch two hours later from that save (`-smoke-load`) | 17 of 17 |
| Scripted run, newest save corrupted (`-smoke-recover`) | 7 of 7, the previous save is restored |
| Frame time during the whole-game run | About 18.5 ms average at 540x960 on Intel Iris Xe (a laptop, not a phone) |

The scripted runs press HUD buttons through UI events, tap worlds and sites through the same picking
code a finger reaches, save and reload through the real save file, advance the clock to test
offline progress, check that HUD text is legible in the rendered frame and that layouts fit at
larger text sizes, and capture a screenshot of every screen (in `Logs/smoke/`).

Mobile status:

- **Android APK builds** for every release and passes static inspection (package id, ARM64, portrait
  lock, target API 36, 16 KB page alignment, adaptive icon, only the INTERNET permission). **It has
  not been run on any device or emulator yet.** Touch gestures, safe-area insets, the 30 fps cap and
  shader cost on a phone GPU are untested.
- **iOS unsigned .ipa builds** for every release on a GitHub-hosted Mac from the Windows export. **It
  has not been installed on any iPhone yet**, and being unsigned it must be signed by whatever tool
  installs it.
- When Unity is launched from inside a packaged desktop app, its bundled Java fails in Gradle with
  "Unable to establish loopback connection" because the app's `AppData\Local\Temp` is
  virtualised. `release.py` sets `TEMP` and `TMP` to an ordinary folder to avoid it.

Known gaps:

- **Drag, pinch and real pointer presses are unverified** by any test, and nobody has played a build
  by hand on a phone.
- **No-display mode.** With the screen off, locked or a remote session disconnected, Unity gives the
  HUD a 0x0 area; `SmokeRunner` then draws the HUD through a texture so `verify.ps1` still works
  unattended (reported as `fallback=True`). Real players are unaffected.
- **Arabic** needs a font with Arabic glyphs, right-to-left shaping and mirrored layouts. The text
  is already in a string table.

## Local-only by design (until there is a server)

| What | Where | Later |
|---|---|---|
| Device clock is trusted | `GameApp.NowMs` | Server time |
| Plain JSON save on the device, with a backup | `GameApp.Save` | Server-held state; local cache only |
| Commands run on the device | `Core/Game.cs` called from the HUD | Same rules behind an authoritative API |
| World traits derivable from the local seed | `Core/WorldGenerator.cs` | Server-held economic seed |
| No-display HUD fallback | `Client/SmokeRunner.cs` | Test harness only; never part of normal play |

Not started: accounts, a backend, purchases, leaderboards, device testing and device performance
profiling.
