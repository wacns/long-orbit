# Long Orbit: progress

Status as of 2026-12-21. All work is stopped at the owner's request. Nothing below is lost: finished releases are on GitHub, and unfinished work sits on local branches and worktrees under `.claude/worktrees/` (not pushed).

## Released (public, on GitHub)

| Version | Name | What players get |
|---|---|---|
| v0.28.0 | Feel it | Next strip (Now / Soon / Horizon), income readouts, K/M/B/T numbers, peek/half/full sheet, milestone banner, Collect all, docking pops, survey reveal, calm mode |
| v0.29.0 | An opening that grabs | 5 s first survey, hold-to-launch first hauler, breakpoints (facilities Lv 5/10, haulers Lv 4/8), Buy x1 / Next / Max |
| v0.29.1 | Hands on | Upgrades list ranked by real credits gained, breakpoint banner/sound/flash/income roll, ladders on cards, Colonies badge, graphics tiering (4 GB phones stay on High) |
| v0.30.0 | Sound and touch | Music, fuller sound set, Android vibrations, hold-to-launch ring on the ship. Comets/Overdrive built but switched off |
| v0.30.1 | Something to catch | Comets, derelicts, golden catches, Drift Caches and Overdrive switched on, after fixing the three balance failures |

Each release passed the full check (`LongOrbit/verify.ps1`: rules tests, art licences, Unity build, Full / no-art / Save / Load / Recover scripted runs) before tagging. v0.30.1: 450/450 rules tests, Full 855/855.

## In progress (local only, not pushed)

| Branch | Worktree | State | Next step |
|---|---|---|---|
| `feature/v031` | `.claude/worktrees/wf_v031-int` | v0.31.0 "Climb past 10" built, reviewed and fixed (588 tests pass, 6 skipped). Built on v0.30.0, so the verbs are OFF there and it claims RulesVersion 16 | Superseded by `feature/v031m` |
| `feature/v031m` | `.claude/worktrees/v031m` | **Mid-merge** of main (v0.30.1) into v0.31. Conflicts unresolved in CHANGELOG.md, Definitions.cs, Milestones.cs, ProjectSettings.asset, VERSION, BALANCE.md, CHECKS.md and five test files | Resolve: keep verbs on + v0.30.1 tuning, v0.31 becomes RulesVersion 17, SaveVersion 4 stays; add a v0.30.1 save fixture; un-skip the verb bands and re-measure them on the v0.31 economy; then verify and release v0.31.0 |
| `feature/v032` | `.claude/worktrees/wf_v032-int` | Integration just started: main is merged in (staged, no conflicts, not committed); parts A, B and C not merged yet | Commit the merge, merge `feature/v032-seam`, `-A`, `-B`, `-C`; then rebase onto v0.31m once that lands |
| `feature/v032-seam`, `-A`, `-B`, `-C` | `wf_a80238c7-686-24..27` | v0.32.0 "Clean deck" parts, each built and committed | Merge in `feature/v032` |
| `feature/first-session` | `.claude/worktrees/first-session` | WIP commit 5414255: a scripted check of a new player's first 15 minutes with comets/Overdrive on, and one Overdrive toast instead of a stack. Not compile-checked or reviewed | Compile check, review, run in verify.ps1, fold into the next release |
| `feature/v030` | `.claude/worktrees/wf_v030-int` | Already merged and released; kept only because v0.31/v0.32 parts branched from it | Remove after v0.32 lands |

## Decisions taken (lead)

- Kept publishing after v0.29.1 even though the build plan asked to hold tags for a real-phone playtest, because the owner asked for public incremental releases.
- v0.29.1: upgrades ranked by credits actually added (supply line and power aware); Low graphics only under 3,500 MB; louder breakpoint sound; ladder text says what the breakpoint does and costs; teal cross icon cut.
- v0.30.1: Derelict alloy 90 -> 36 s of income (the design's own 40% budget); Orbital Platforms research 900 -> 340 s (fills a 48-63 min gap with no research); the month band is a 30-seed mean plus a per-seed floor (single-seed single-day ratios swing ~10% with no verbs at all); milestone 44 renamed Overdrive Ace.
- v0.31: deep-space trade ships off (it made day-29 income 10x the target); three balance-band parts ship skipped and documented (casual/daily players bank too much late in the month; 3-4 colonies short of power on days 0-3; one daily seed queues only one terraforming stage). Revisit when v0.33 adds more to buy.
- Prestige / New Expedition skipped for now.

## Known gaps and notes

- No scripted run covers a real first session with the verbs on (the WIP branch above adds it).
- Firing several Overdrive charges stacks identical toasts (fixed in the WIP branch).
- Facility card can read "level 1" with full pips "Building Twin Drills" while levels are queued; the amount chip shows "»x1«".
- Haptics are Android only; iOS would need a native plugin.
- Background tasks must never be started with their working folder inside `LongOrbit/Logs` (it locks the smoke folder and verify fails).
- After a verify run, discard the regenerated scene: `git checkout -- LongOrbit/Client.Unity/Assets/LongOrbit/Scenes/Main.unity`.

## Planned after v0.32

Designs exist (kept outside the repo, in the `LongOrbit-designs` folder next to it):
- v0.33 Worlds worth finding (traits and archetypes)
- v0.34 Star Atlas
- v0.35 Dispatcher, research queue, Survey drones
- v0.36 The Signal

## Owner decisions still open

- Music source (currently generated in-game), haptics on iOS, notifications, languages, app icon.
- A real-phone playtest; Play Console / TestFlight accounts and signing.
- Submitting Long Orbit to the catalog / approving sources.

## How to release

1. Merge the release branch into main; run `LongOrbit/verify.ps1` (all checks must pass); review the screenshots in `LongOrbit/Logs/smoke`; discard the Main.unity change.
2. `git push origin main`, then `python LongOrbit/tools/release.py --skip-local-checks`. GitHub Actions builds Windows, Android and iOS (about 20 minutes), publishes the release and updates the source feed.
3. Build codes: major*10000 + minor*100 + patch (0.31.0 -> 3100).
