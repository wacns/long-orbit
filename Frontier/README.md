# Project Frontier — local vertical slice

A playable first slice of the game described in
[SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md](../SPACE_EXPLORATION_IDLE_GAME_MASTER_SPEC.md):
stylized low-poly 3D, portrait, Unity 6 + URP, with the whole
scan → discover → colonize → produce → haul → research → unlock loop running locally.

This is the spec's "Free vertical slice" column (section 15) and milestones M1–M4. It is a
prototype for testing whether the loop is fun. It is not a release candidate.

## What is in it

- **3D diorama:** a star, orbiting worlds, a station, a scout and haulers, all built from code
  (no imported art, so there are no asset licences to track yet). Orbit, pan and pinch/scroll zoom.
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
    Assets/Frontier/Shaders/    Two small URP shaders (lit toon, unlit/glow).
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

Run the scripted end-to-end check (opens a window, plays the loop, writes screenshots and
`smoke_result.json`, exits with 0 on success):

```powershell
& "Build\Windows\ProjectFrontier.exe" -smoke "$PWD\Logs\smoke" -screen-width 540 -screen-height 960 -screen-fullscreen 0
```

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

| Check | Result |
|---|---|
| `dotnet test` on the rules | 31 of 31 pass |
| Unity 6000.7.0f1 headless compile and Windows x64 build | Succeeds, 103 MB |
| Scripted smoke run of the built player | 31 of 31 checks pass, no logged errors |
| Loop length for a scripted player | About 13m 40s of game time from new game to surveying the second system |
| Frame time during the smoke run | 22.7 ms average at 540x960 on Intel Iris Xe (a laptop, not a phone) |
| Screenshots | 19 captured to `Logs/smoke/` and looked at by hand |

Against the spec's acceptance criteria:

- **AC-01** (real 3D): met in the build. Planets, star, station, ships and buildings are meshes; see the screenshots.
- **AC-02** (loop completes without payment or outside instructions): the scripted player completes it using only public commands, and the contracts explain each step. No human playtest has been done.
- **AC-03** (specialization and bottleneck display): tested in the rules; shown in the colony and fleet panels.
- **AC-04** (deterministic generation): tested, including a pinned golden seed and 18,000 generated systems checked against the invariants.
- **AC-05** (offline income matches a reference simulation, timers independent): tested exactly, not just within rounding.
- **AC-06** (no duplicate credit, nothing below zero, conservation): tested for the single-player rules. Concurrent sessions cannot exist until there is a server.
- **AC-07 to AC-09, AC-12** (anti-cheat, purchases, events, backups): not applicable yet. Everything is local and editable by design in this slice.
- **AC-10** (Arabic), **AC-11** (device performance), **AC-13 to AC-15**: not done. No art was imported, so there is nothing unlicensed; no money was spent.

Known gaps in the verification:

- **Pointer input is unverified.** The smoke run presses HUD buttons through UI events and sets the
  selected world and site directly. Dragging to orbit, pinch/scroll zoom and tapping worlds in 3D
  have not been exercised by any test, and nobody has played the build by hand yet.
- **Most smoke screenshots used a fallback.** The PC's desktop session was locked or disconnected
  for the later runs. With no display Unity gives the HUD panel a size of 0x0, so `SmokeRunner`
  draws the HUD through a texture instead (reported as `noDisplayFallback` in the result). The
  first run, made with the screen live, rendered the HUD normally. Translucent panels look
  slightly darker through the fallback than on a real display.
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

Not started at all: accounts, backend, purchases, events, leaderboards, audio, Android/iOS
builds, device performance profiling.
