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
- **Research:** eight projects, including the Jump Drive that opens a second star system.
- **Contracts:** ten goals that walk a new player through the loop without outside instructions.
- **Idle:** colonies and haulers keep working while the game is closed, up to 12 hours (24 after
  research). Timers always finish. A "welcome back" summary shows what happened.

## Layout

```text
Frontier/
  Client.Unity/                 Unity 6000.7 project (URP)
    Assets/Frontier/Core/       Game rules. Pure C#, no UnityEngine reference.
    Assets/Frontier/Client/     3D view, camera, HUD, save file, smoke runner.
    Assets/Frontier/Editor/     Creates the scene and assets from code; builds the player.
    Assets/Frontier/Shaders/    Four small URP shaders (planet, atmosphere, lit toon, unlit/glow).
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

Add `-debugtools` to get "pretend I was away" buttons on the Command tab for testing idle income.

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

In the Unity editor: open `Client.Unity`, run **Frontier > Setup Project** once, open
`Assets/Frontier/Scenes/Main.unity` and press Play.

## How the economy is computed

- One tick is one second. Within a tick, routes move cargo first (in route order), then each
  colony extracts, refines and researches. See `Core/Economy.cs`.
- Offline time is not "rate × hours". The engine steps tick by tick, and when two consecutive
  ticks prove the flows are steady it jumps straight to the next moment a buffer fills, empties
  or a job ends. The result is identical to stepping every second; the tests check this.
- Time only moves forward on a fixed one-second grid, so settling once over a long absence
  gives exactly the same state as settling many times over its pieces.

## What has actually been run (2026-12-19)

`.\verify.ps1` runs all of this in one go and prints a summary.

| Check | Result |
|---|---|
| `dotnet test` on the rules | 33 of 33 pass |
| Unity 6000.7.0f1 headless compile and Windows x64 build | Succeeds, 104 MB |
| Scripted run, whole loop (`-smoke`) | 40 of 40 checks, no logged errors |
| Scripted run, play then quit through the real save path (`-smoke-save`) | 10 of 10 |
| Scripted run, relaunch two hours later from that save (`-smoke-load`) | 17 of 17 |
| Loop length for a scripted player | About 13m 40s of game time from new game to surveying the second system |
| Frame time during the whole-loop run | About 21 ms average at 540x960 on Intel Iris Xe (a laptop, not a phone) |

What the scripted runs cover: HUD buttons (pressed through UI events), tapping worlds, building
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
- **Planet shader cost.** Planets are shaded per pixel with procedural noise. That is fine on this
  laptop and unmeasured on a phone.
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
| "Pretend I was away" buttons | Command tab, only with `-debugtools` or in the editor | Remove from release builds |
| All balance numbers | `Core/Definitions.cs` | Player-tested tuning |
| No-display HUD fallback | `Client/SmokeRunner.cs` | Test harness only; never part of normal play |

Not started at all: accounts, backend, purchases, events, leaderboards, audio, Android/iOS
builds, device performance profiling.
