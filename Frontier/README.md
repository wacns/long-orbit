# Project Frontier — local vertical slice

A playable first slice of the game described in
[SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md](../SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md):
stylized low-poly 3D, portrait, Unity 6 + URP, with the whole
scan → discover → colonize → produce → haul → research → unlock loop running locally.

This is the spec's "Free vertical slice" column (section 15) and milestones M1–M4. It is a
prototype for testing whether the loop is fun. It is not a release candidate.

## What is in it

- **3D diorama:** a star, orbiting worlds, a station, a scout and haulers, all built from code
  (no imported art, so there are no asset licences to track yet). Planets are smooth spheres
  shaded per pixel (palettes, banding, seas, lava, clouds, atmosphere halo) with no texture
  files. Orbit, pan and pinch/scroll zoom.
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
- **Contracts:** ten goals that walk a new player through the loop without outside instructions.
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
Frontier/
  Client.Unity/                 Unity 6000.7 project (URP)
    Assets/Frontier/Core/       Game rules. Pure C#, no UnityEngine reference.
    Assets/Frontier/Client/     3D view, camera, HUD, save file, smoke runner.
    Assets/Frontier/Editor/     Creates the scene and assets from code; builds the player.
    Assets/Frontier/Shaders/    Six small URP shaders (planet, atmosphere, lit toon, unlit/glow,
                                nebula sky, star corona). All procedural, no textures.
    Assets/Frontier/UI/         UI Toolkit stylesheet and theme.
  Tests/Frontier.Core.Tests/    xUnit tests that compile the Core sources unchanged.
  Build/Windows/                Built player (generated, not source).
  Logs/                         Unity logs and smoke-run output (generated).
```

The rules in `Core` are deterministic and use whole-number fixed-point amounts only, so the same
code can later run on a server (spec M5).

## Run, test, build

Play the built game (portrait window):

```powershell
& "Build\Windows\ProjectFrontier.exe"
```

Run the rules tests:

```powershell
dotnet test Tests\Frontier.Core.Tests
```

Rebuild everything from source (regenerates the scene, materials and UI panel, then builds):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -quit -projectPath Client.Unity -executeMethod Frontier.EditorTools.FrontierBuild.SetupAndBuildWindows -logFile Logs\build.log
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
& "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -quit -projectPath Client.Unity -buildTarget Android -executeMethod Frontier.EditorTools.FrontierBuild.SetupAndBuildAndroid -logFile Logs\build-android.log
```

The first command points Java's temp folder away from `AppData`. The build that produced the APK
was run that way; without it Gradle failed here (see "Mobile status" below).

Output: `Build/Android/ProjectFrontier.apk` (IL2CPP, ARM64, portrait, debug-signed). Install it with
`adb install -r Build\Android\ProjectFrontier.apk` or by copying it to a phone.

### iOS (no Mac needed)

Unity exports an Xcode project on Windows; a GitHub-hosted Mac compiles it without signing.

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe" -batchmode -quit -projectPath Client.Unity -buildTarget iOS -executeMethod Frontier.EditorTools.FrontierBuild.SetupAndBuildIOS -logFile Logs\build-ios.log
```

Zip `Build/iOS/Xcode` as `FrontierXcode.zip` (forward-slash paths), attach it to the `ios-export`
release of the GitHub repository, then run the **iOS unsigned IPA** workflow
(`.github/workflows/ios-unsigned.yml`). The .ipa is a workflow artifact. It is unsigned: the tool
that installs it on a device has to sign it.

After building for Android or iOS the Unity project stays on that platform; the next Windows build
switches it back and re-imports assets, which takes a few extra minutes.

In the Unity editor: open `Client.Unity`, run **Frontier > Setup Project** once, open
`Assets/Frontier/Scenes/Main.unity` and press Play.

## Releasing

```powershell
python tools\release.py
```

One command builds Windows, Android and iOS from the current commit, runs every check, and
publishes a GitHub pre-release named after `VERSION`. Before running it: bump `VERSION`, add the
matching `## vX.Y.Z` entry to `../CHANGELOG.md` (it becomes the release notes) and commit.
`--dry-run` builds and checks without publishing; `--resume` reuses files already built for the
same commit after an interrupted run. The script refuses to publish if the working tree is dirty,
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

A pacing simulator (`Tests/Frontier.Core.Tests/Pacing/PacingSim.cs`) plays 30 days of the game
through the public commands, as an engaged, a casual or a once-a-day player, and logs when each
contract, milestone, research project, station level and sector arrives. `PacingTests.cs` keeps
the pacing within broad bands as part of the normal test run.

[docs/BALANCE.md](docs/BALANCE.md) covers the v0.14.0 balance pass: the method, the timeline
before and after, every number changed and why, and the concerns still open. To regenerate the
full before/after report (about 30 seconds):

```powershell
$env:FRONTIER_PACING_REPORT = "$PWD\pacing.txt"
dotnet test Tests\Frontier.Core.Tests --filter PacingReport.WriteFullReport
```

## What has actually been run (2026-12-19)

`.\verify.ps1` runs all of this in one go and prints a summary.

| Check | Result |
|---|---|
| `dotnet test` on the rules | 33 of 33 pass |
| Unity 6000.7.0f1 headless compile and Windows x64 build | Succeeds, 104 MB |
| Scripted run, whole loop (`-smoke`) | 47 of 47 checks, no logged errors |
| Scripted run, play then quit through the real save path (`-smoke-save`) | 10 of 10 |
| Scripted run, relaunch two hours later from that save (`-smoke-load`) | 17 of 17 |
| Loop length for a scripted player | About 13m 40s of game time from new game to surveying the second system |
| Frame time during the whole-loop run | About 21 ms average at 540x960 on Intel Iris Xe (a laptop, not a phone) |

What the scripted runs cover: that the UI input module's pointer, click and scroll actions are
live and bound to mouse and touchscreen, HUD buttons (pressed through UI events), tapping worlds, building
sites and empty space (through the same picking code a finger tap reaches), the opening guard,
the complete loop, the real save file written on quit, a field-for-field comparison of the loaded
state against what was saved, timers finishing and income accruing while "away", the return
summary, HUD layout, and whether HUD text is actually legible in the rendered frame.

Against the spec's acceptance criteria:

- **AC-01** (real 3D): met in the build. Planets, star, station, ships and buildings are meshes.
- **AC-02** (loop completes without payment or outside instructions): the scripted player completes it using only public commands, the contracts explain each step, and the opening cannot be dead-ended (tested). No human playtest has been done.
- **AC-03** (specialization and bottleneck display): tested in the rules; shown in the colony and fleet panels.
- **AC-04** (deterministic generation): tested, including a pinned golden seed and 18,000 generated systems checked against the invariants.
- **AC-05** (offline income matches a reference simulation, timers independent): tested exactly, and exercised end to end through a real save and relaunch.
- **AC-06** (no duplicate credit, nothing below zero, conservation): tested for the single-player rules. Concurrent sessions cannot exist until there is a server.
- **AC-07 to AC-09, AC-12** (anti-cheat, purchases, events, backups): not applicable yet. Everything is local and editable by design in this slice.
- **AC-10** (Arabic), **AC-11** (device performance), **AC-13 to AC-15**: not done. No art was imported, so there is nothing unlicensed; no money was spent.

Mobile status:

- **Android APK builds** and passes static inspection (package id, ARM64, portrait lock, target
  API 36, 16 KB page alignment, valid debug signature). **It has not been run on any device or
  emulator.** Touch input, the safe-area insets, the 30 fps cap and the planet shader's cost on a
  phone GPU are all untested.
- **iOS unsigned .ipa builds** on a GitHub-hosted Mac (Xcode 26.6, about 11 minutes) from the
  Windows export: 44.5 MB, ARM64, portrait only, minimum iOS 16.0, no code signature. **It has not
  been installed or run on any iPhone**, and being unsigned it must be signed by whatever tool
  installs it. xtool was looked at and not used: its documentation covers Swift packages, with
  Xcode-project builds only in a beta that lacks asset catalogs and storyboards under WSL.
- Unity re-adds default packages (In-App Purchasing, Analytics and others) to the project. The APK
  therefore declares the `com.android.vending.BILLING` permission although the game has no store.
  Remove the unused packages before any release.
- When Unity is launched from inside a packaged desktop app (as this build was), its bundled Java
  17 fails in Gradle with "Unable to establish loopback connection", because the app's
  `AppData\Local\Temp` is virtualised. Launching Unity with `TEMP` and `TMP` set to an ordinary
  folder fixes it. A normal terminal is probably not affected, but that has not been tested.

Known gaps and open issues:

- **Scrambled HUD text around display changes (open).** In 3 of roughly 30 launches every HUD
  label was drawn as scrambled glyph fragments for the whole run. All three were launched within a
  couple of minutes of the PC's remote desktop session connecting or disconnecting; launches in a
  steady state (screen on, or fully off) have all been clean, and CPU load alone did not
  reproduce it. The suspected cause is the display changing scale while Unity's text engine
  starts. That is not confirmed and there is no fix yet. The scripted runs now fail when HUD text
  is not legible and record DPI and display size, so a recurrence is caught and diagnosable.
  A pre-baked font atlas was tried and does not work: this Unity version's text engine rejects
  static font assets.
- **Drag, pinch and real pointer presses are unverified.** The scripted runs call the tap-picking
  code and press buttons through UI events. Dragging to orbit, pinch/scroll zoom and physical
  clicks have not been exercised by any test, and nobody has played the build by hand yet.
- **No-display mode.** With the screen off, locked or the remote session disconnected, Unity gives
  the HUD a 0x0 area. `SmokeRunner` then draws the HUD through a texture so `verify.ps1` still
  works unattended (reported as `fallback=True`). The final build passed every check this way;
  the build before it, identical apart from one diagnostics line, passed every check with a live
  display. Translucent panels look slightly darker in fallback screenshots. Real players are
  unaffected.
- **Planet and sky shader cost.** Planets and the full-screen nebula sky are shaded per pixel with
  procedural noise (the sky uses 4 noise octaves on High, 2 on Low). That is fine on this laptop
  and unmeasured on a phone.
- **Balance is untuned.** Eight hours away currently yields far more credits and data than the
  early game can spend, and research data has no storage cap.

## Prototype stubs (must be replaced before any release)

| Stub | Where | Replace with |
|---|---|---|
| Device clock is trusted | `GameApp.NowMs` | Server time (M5) |
| Plain JSON save on the device | `GameApp.Save` | Server-held state; local cache only (M5) |
| Commands run on the device | `Core/Game.cs` called from the HUD | Same rules behind an authoritative API (M5) |
| World traits derivable from the local seed | `Core/WorldGenerator.cs` | Server-held economic seed (M5) |
| English text only, inline strings | `Client/Hud.cs`, `Core/Definitions.cs` | String tables, Arabic shaping and mirrored layout (M7) |
| All balance numbers | `Core/Definitions.cs` | Player-tested tuning |
| No-display HUD fallback | `Client/SmokeRunner.cs` | Test harness only; never part of normal play |

Not started at all: accounts, backend, purchases, events, leaderboards, audio, device testing and
device performance profiling.
