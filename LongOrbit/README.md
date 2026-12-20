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

Before releasing: bump `VERSION`, add the matching `## vX.Y.Z` entry to `../CHANGELOG.md` (it
becomes the release notes), commit and push `main`. Then:

```powershell
python tools\release.py
```

1. It checks the tree is clean, on `main` and pushed, that the changelog entry exists and that the
   tag and release are free.
2. It runs `verify.ps1 -NoSetup` here: rules tests, art check, a Windows build and every scripted
   run of the game. These need a graphics card, which GitHub's machines do not have.
3. It tags the commit `vX.Y.Z` and pushes the tag. That starts the **Release** workflow
   (`../.github/workflows/release.yml`). It builds Windows, Android and the iOS Xcode project at
   the same time on GitHub's Linux machines with GameCI, then compiles the iOS app on a GitHub Mac.
   It checks every file and publishes one pre-release with `SHA256SUMS.txt`. Finally it downloads
   each file anonymously to confirm its checksum, and commits the refreshed iOS source feed to
   `main`.
4. It follows the run (`gh run watch`) and prints the release URL. It also pulls the source-feed
   commit.

Options:

| Option | What it does |
|---|---|
| `--dry-run` | Runs a full GitHub build of `main` that publishes nothing. The files stay as workflow artifacts for a week. |
| `--no-watch` | Stops once the run has started. |
| `--skip-local-checks` | Leaves out step 2. Only for emergencies. |
| `--local` | The old way: builds all three platforms on this PC and publishes from here. It needs Unity's Android and iOS modules. With it, `--dry-run`, `--skip-ios`, `--skip-android` and `--resume` work as before. |

In the browser, **Actions > Release > Run workflow** starts a dry run of any branch. Publishing by
hand needs the `vX.Y.Z` tag as the ref and *dry run* unticked. That is how a release whose run
failed (say, a Unity licence hiccup) is finished: fix the cause, then use **Re-run failed jobs**
on that run, or run the workflow on the tag. The tag stays.

The workflow refuses to publish in these cases:
- the tag does not match `VERSION`;
- the changelog entry is missing;
- the tagged commit is not on `main`;
- the release is already published;
- any file has the wrong package id, version or build number, or is too big;
- the APK is signed with any key other than the one earlier releases used;
- a file contains one of the private strings.

### One-time setup (the repository owner only)

Only the owner enters these: nobody else ever sees the Unity password or the signing key. Use
*github.com/wacns/long-orbit > Settings > Secrets and variables > Actions > New repository secret*,
or `gh secret set NAME --repo wacns/long-orbit`, which asks for the value without showing it.

| Secret | Value |
|---|---|
| `UNITY_EMAIL` | The Unity ID e-mail the builds sign in with. |
| `UNITY_PASSWORD` | Its password. See the notes after this table. |
| `UNITY_SERIAL` | Optional. Only for a paid Unity Plus/Pro seat; leave it out for Unity Personal. |
| `ANDROID_KEYSTORE_BASE64` | The key every APK so far is signed with, base64-encoded (command below). |
| `ANDROID_KEYSTORE_PASS` | `android` (the Android debug keystore's standard password) |
| `ANDROID_KEY_ALIAS` | `androiddebugkey` |
| `ANDROID_KEY_PASS` | `android` |
| `PRIVATE_STRINGS` | Text that must never appear inside a published file, one per line, for example the Windows account name (command below). Dry runs only warn when it is missing; real releases refuse to publish without it. |

Notes on the Unity account:
- It needs a real Unity ID password; a Google, Apple or Facebook sign-in does not work.
- It must not ask for two-factor or new-device codes, because a build machine cannot answer them.
  A separate Unity ID just for builds avoids turning that off on the main account.
- A Unity Personal licence is enough. A `UNITY_LICENSE` (.ulf) secret is not needed: Unity no
  longer issues those for Personal.

Encode the Android key from PowerShell on the PC that made the earlier releases. Each command
pipes the value straight into the secret, so it is never shown or saved anywhere:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("$env:USERPROFILE\.android\debug.keystore")) | gh secret set ANDROID_KEYSTORE_BASE64 --repo wacns/long-orbit
$env:USERNAME | gh secret set PRIVATE_STRINGS --repo wacns/long-orbit
```

To confirm it is the right key, run
`keytool -list -v -keystore $env:USERPROFILE\.android\debug.keystore -storepass android`. It must
show SHA-256 `1F:91:2C:89:BE:EE:A2:53:E2:2B:41:E2:6D:91:EF:7B:CC:3E:23:E2:C3:E9:14:4C:91:73:5B:C2:01:FC:B0:68`.
The workflow re-signs each APK with this key and checks that digest, which
`tools/artifact_checks.py` fixes. Keep a backup of the file: without it, no future APK can update
an installed copy.

Optional repository variables (*Variables* tab):

| Variable | Effect |
|---|---|
| `UNITY_SERIAL_BUILDS` = `true` | Runs the three Unity builds one after another instead of together. Use it if runs fail with "no available Personal seats". |
| `WINDOWS_SMOKE` = `true` | Also runs the packaged Windows build on a GitHub Windows machine (`-smoke-save`). The release notes then say the exact packaged build was run. It is off until a dry run shows the game starts there without a graphics card. |

Unity, GameCI and the editor images are set in one place, the `env:` block at the top of
`release.yml`.

### When a release run fails

- **"No available Personal seats"** (licence): a cancelled or killed run can keep its seat. Sign
  in at https://id.unity.com and release the stale activations, then re-run the failed jobs. If
  it keeps happening, set `UNITY_SERIAL_BUILDS=true`, or untick *parallel* in a manual run.
- **Credentials rejected or a verification code asked for**: see the Unity account notes above.
- **APK signed with the wrong key**: `ANDROID_KEYSTORE_BASE64` is not the original
  `debug.keystore`, or the passwords or alias are wrong.
- **Source feed job failed**: the release itself is out. Refresh the feed by hand with
  `python tools\source_feed.py --write`, then commit and push.
- **Slow first builds**: each Unity build starts from an empty project cache unless a run on
  `main` saved one. Caches made on a tag cannot be read by the next tag. A dry run on `main`
  (`python tools\release.py --dry-run`) refreshes them; unused caches expire after a week.

Differences from the PC builds:
- Windows and Android are built by Unity on Linux, which cannot compile those two targets with
  Burst. Only URP's internal jobs use Burst (the game code does not); the release notes say so.
- The iOS export keeps Burst.
- The Windows zip comes from a fresh build folder, so it no longer carries stale files from
  earlier local builds.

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

`.\verify.ps1` runs all of this in one go and prints a summary. `tools/release.py` runs it before
tagging a release; `--local` also runs the packaged build. The Release workflow repeats the rules
tests and the art check (`tools/check_art.py`, a copy of verify.ps1's art check for machines
without Unity).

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
