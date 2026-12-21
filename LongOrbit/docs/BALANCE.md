# Balance

What the pacing simulator found when it played 30 days of Long Orbit, what was changed,
and what is still open. All numbers are prototype tuning (spec section 2).

- **v0.31.0 (rules version 16): Climb past 10.** Facility ladders to level 25 (+10% a level, x1.5 at
  15, 20 and 25), power past 10, haulers to 12, the station to 15 with sale steps and eras, Expansions,
  the commission board, milestone rewards fixed at unlock, deep-space trade, quick levels past 10, the
  multiplier budget and the Refit of older saves; save version 4. See the next section.
- **v0.30.0 (rules version 15): Transients and Overdrive, shipped switched off.** The rules of
  both verbs (Transients, Drift Caches, Overdrive, the Trade Window, catch milestones 41-44) and
  save version 3 are complete and tested, but `GameConfig.CreateDefault` sets `OverdriveEnabled`
  and `TransientsEnabled` to false: three of the design's nine bands fail with them on (the
  first-hour Active/Idle edge, the opening's moment gaps for players who have the verbs, and the
  month), and the design's rule for that case is to ship the verbs off. One unlisted lever
  (`DerelictAlloySeconds`) passes the first of them and needs the owner. See the next section.
- **v0.29.0 (rules version 14): the opening that grabs.** A 5-second first survey, the first
  hauler's launch with an Autopilot fallback, breakpoints (facility levels 5 and 10, hauler levels
  4 and 8), x1 / Next / Max buying, a written target curve that the simulator asserts, and save
  version 2. **The promise that the first hour stays unchanged is retired** (owner sign-off). See
  the next section.
- **v0.26.0 (no rules change): the opening's three stalls.** HUD and guide only; prices,
  rewards and the rules version are unchanged. See the next section.
- **v0.24.0 (rules version 13): the build queue.** Megaproject and terraforming stages can be
  queued behind the one under way, so a player who looks in once a day keeps both building. See
  the next section.
- **v0.21.0 (rules version 12): terraforming.** A long project per colony world, four
  stages, a bounded production bonus and one more building site. See "Terraforming, v0.21.0" below.
- **v0.20.0 (rules version 11): weekly events.** One event a week, four kinds in turn,
  goals and rewards from the player's own economy. See "Weekly events, v0.20.0" below.
- **v0.19.0 (rules version 10): anomalies.** Exploration finds, research vessels, a use for
  research data. See "Anomalies, v0.19.0" below.
- **v0.16.0 (rules version 9): the late game.** Megaprojects, auto-sell above a reserve, and
  Autonomous Operations moved deeper. See "The late game, v0.16.0" below.
- **v0.14.0 (rules version 8): the balance pass.** Long-term ladders priced for a built-up
  economy. See "Balance pass, v0.14.0" below.

# Climb past 10, v0.31.0 (rules version 16)

Release v0.31.0 "Climb past 10" (design `v0.31.md`, with its audit additions 7 and 8) lifts the
caps that ended the month: facilities go to level 25, haulers to 12, the command station to 15 with
sale steps, and Expansions are a sink with no end that never resets. Rewards grow with income inside
one multiplier budget (`Core/MultiplierBudget.cs`). Deep-space trade (a far sector sells for more) is
built but ships off: see "Measured" below. Rules version 16, save version 4 (`SaveMigration.V3ToV4`); an older save with progress
(rules 14 or 15) is refitted once (`Game.Refit.cs`).

**Status of the numbers in this section.** The rules and price tables below are the design's
(`Definitions.cs`, pinned by the rules tests). "Before" is measured: `PacingReport.V029Config()`
(the default rules with every v0.31.0 rule off, `UndoV031Tuning`), which plays the v0.29/v0.30 economy
exactly, on the five seeds and three profiles of the report. "Probe" is the design's 30-day prototype
on a copy of the economy (design 0.2). The bands are asserted on the real rules by `PacingTests`; the
real report on the merged rules is in "Measured on the merged rules" below; no band was widened.
Constant retunes go through `Definitions.cs` in the design's order (below).

## What changed (rules version 16, save version 4)

### Facility ladders (design 2.1; audit 8)

| Facility | v0.29 cap | v0.31 cap |
|---|---|---|
| Generator, Extractor, Refinery, Gas Harvester | 10 | **25** |
| Laboratory, Depot | 10 | 10 |

Breakpoints at 5, 10, 15, 20 and 25 (hauler 4, 8 and 12). Levels 1-10 are exactly v0.29. Past 10 each
level is x1.1 output (`LadderLevelPermille` 1100) and a breakpoint x1.5 (`LadderBreakpointPermille`
1500): a tier of five levels is x2.196. Extractor and Refinery breakpoints still double route cargo
(up to x32).

| Level | 10 | 11 | 14 | 15 | 20 | 25 |
|---|---|---|---|---|---|---|
| Extractor `Output` | 7,104 | 7,814 | 10,399 | 15,598 | 34,251 | 75,217 |
| Refinery | 5,680 | 6,248 | 8,314 | 12,471 | 27,384 | 60,136 |
| Generator | 88,500 | 97,350 | 129,572 | 194,358 | 426,835 | 937,389 |
| Gas Harvester | 25,095,000 | 27,604,500 | 36,741,589 | 55,112,383 | 121,035,058 | 265,811,139 |

Credits: levels 1-7 as v0.29; levels 8-10 x3.5 a level (`UpgradeEaseGrowthPermille`, 30-66% cheaper
than v0.29); levels 11-25 x1.4 a level from level 10 (`LadderGrowthPermille` 1400).

| Level | 7 | 8 | 9 | 10 | 11 | 15 | 20 | 25 | Sum 11-25 |
|---|---|---|---|---|---|---|---|---|---|
| Extractor v0.31 | 10,975 | 49,963 | 227,546 | 1,035,433 | 1,449,607 | 5,568,811 | 29,950,408 | 161,080,488 | 560M |
| Extractor v0.29 | 10,975 | 71,375 | 464,375 | 3,018,750 | (cap) | | | | |
| Generator | 17,175 | 90,213 | 473,771 | 2,487,828 | 3,482,960 | 13,380,141 | 71,961,616 | 387,026,848 | 1.35B |
| Refinery | 33,950 | 154,525 | 703,150 | 3,199,553 | 4,479,375 | 17,207,967 | 92,548,581 | 497,748,485 | 1.73B |
| Gas Harvester | 54,425 | 247,713 | 1,127,308 | 5,129,996 | 7,181,995 | 27,590,355 | 148,387,553 | 798,063,877 | 2.78B |

Alloy past 10: x1.25 a level (`LadderAlloyGrowthPermille`), the Gas Harvester x1.06
(`HarvesterLadderAlloyGrowthPermille`), so every level fits a level 2 station with Deep Storage (4,500):
the largest is the Gas Harvester's level 25 at 3,418.

| Facility | L10 | L11 | L15 | L20 | L25 | Sum 11-25 |
|---|---|---|---|---|---|---|
| Extractor | 55 | 69 | 172 | 528 | 1,613 | 7,765 |
| Generator | 42 | 53 | 132 | 405 | 1,240 | 5,967 |
| Refinery | 68 | 85 | 210 | 644 | 1,968 | 9,480 |
| Gas Harvester | 1,420 | 1,506 | 1,903 | 2,551 | 3,418 | 35,134 |

**Quick levels (audit 8).** A level past 10 that is not a breakpoint builds in
`LadderQuickBuildSeconds` (2 s), so queued levels land 2 s apart. Breakpoint levels keep the design's
curve (x1.15 a level from level 10, `LadderBuildGrowthPermille`) up to `LadderBreakpointBuildCapSeconds`
(3,600 s). Levels 1-10 keep theirs, each capped at `EarlyBuildCapSeconds` (600 s: only the Gas
Harvester's level 10, 632 s, changes; it is outside the first hour).

| Facility | L10 | L15 | L20 | L25 |
|---|---|---|---|---|
| Extractor | 189 s | 383 s | 774 s | 26 min |
| Generator | 111 s | 227 s | 462 s | 932 s |
| Refinery | 322 s | 651 s | 22 min | 44 min |
| Gas Harvester | 600 s (was 632 s) | 21 min | 43 min | 60 min (cap; the curve gives 86) |

### Power past 10 (design 2.2)

A consumer's draw grows x1.1 a level past 10 and doubles at each of its breakpoints
(`PowerLevelPermille` 1100, `PowerBreakpointPermille` 2000); Generators draw nothing.

| Level | 10 | 15 | 20 | 25 |
|---|---|---|---|---|
| Extractor draw | 13,000 | 38,066 | 111,460 | 326,374 |
| Refinery draw | 19,500 | 57,098 | 167,188 | 489,554 |
| Gas Harvester draw | 26,000 | 76,132 | 222,926 | 652,766 |
| Generator supply | 88,500 | 194,358 | 426,835 | 937,389 |

The bot buys a Generator level only when its colony is short of power, so the Generator levels left
on day 29 show whether they were needed (`GeneratorsAreBoughtBecauseTheyAreNeeded`).

### Haulers to 12 (design 2.3)

`HaulerMaxLevel` 12, breakpoints 4, 8, 12 (Titan Hull, x2 cargo). The v0.29 price formula continues:
level 9 4,932, 10 8,385, 11 14,255, 12 24,234 credits; alloy 141, 226, 362, 580. Capacity 460 at level
8, 1,000 at 12. Titan Hull stays in hours 1-2 on purpose (design 9.9).

### The station to 15, and the sale (design 2.4, 2.5)

| Station level | 10 | 11 | 12 | 13 | 14 | 15 |
|---|---|---|---|---|---|---|
| Credits | 22,090,861 | 44,181,722 | 88,363,444 | 176,726,888 | 353,453,776 | 706,907,552 |
| Alloy | 1,735 | 2,776 | 4,442 | 7,108 | 11,373 | 18,197 |
| Time | 2.0 h | 2.6 h | 3.4 h | 4.5 h | 5.8 h | 7.6 h |
| Ore and alloy sale (permille) | 2,000 | 2,200 | 2,400 | 2,600 | 2,800 | 4,000 |

Below 10 the sale is 1,000. `MarketPriceAt` multiplies before it divides (ore at station 10: 4,720;
alloy at 15: 51). Gas is not raised by the station's sale. Eras at station 6 (Harbour), 10 (Citadel)
and 15 (Beacon); `GameState.EraShown` is presentation only.

### Sinks priced with the sale, and Expansions (design 2.6, 2.7)

From station 10, megaproject and terraforming stages cost x3 credits (`SinkPricePermille` 3000);
queued stages keep the price they paid. Once all six megaprojects are complete, Expansions open: each
takes 6 hours, one at a time, costs 2.0B grown x1.3 per Expansion done (2.0B, 2.6B, 3.4B, 4.4B, 5.7B;
the 10th 21.2B, the 25th 1.6T) and adds 4% (`ExpansionPermille` 40) to every ore and alloy sale and to
gas, up to 25 (x2.0). Review: fewer, bigger steps (`ExpansionPermille` 100, `ExpansionMax` 10,
`ExpansionGrowthPermille` 1600, the same x2.0 ceiling) fail `IncomeRaisingEventsKeepComing` (casual
seed 99: 71.9 h between income-raising events after hour 72, band 60 h), so 40/25/1300 stay and the
toast of a finished Expansion says the income it added ("Expansion 2 complete: every sale +4%, income
+4.8M/h", the readout before against the rules after).

### Deep-space trade (audit 7)

**Shipped off in v0.31.0** (`SectorDepthPermille` 1000; the design value is 1080, which the
`SectorDepthTests` set themselves). Measured below: no value in the tuning order passes day 7 and day 29.
As designed, every sector opened past the free ones sells x1.08 more, compounded:
`SectorDepthPermilleNow() = GrowCeil(1000, SectorDepthPermille, n)` with `n` the deepest 0-based
sector minus `SectorDepthFreeSectors` (3) plus 1, at most `SectorDepthGuardSectors` (120, an overflow
guard). Sectors 0-2 add nothing, so day 1 and the first hour are untouched. It multiplies the sale
(station x Expansions x sector depth) and gas, and reads 1,000 while a Refit is due. The bot jumps when
its jump goal is affordable, as before; `PacingDay.DeepestSector` records the deepest sector each day.

### Commissions and milestones that grow with income (design 2.8, 2.9)

The commission board holds the terms of the current commission and the next three, fixed by the
command that opened each. Targets are 180 minutes of the kind's output (`CommissionTargetMinutes`),
never under the table's, nor under 75% of the highest rate measured for that kind (review: a floor
of 75% of the last rate compounded when the alloy routes were cleared around each Alloy claim, down to
the table target; the high-water mark is what is kept, so the floor is one step at most); rewards are 25-35 minutes
of income (ceiling 250M), data half the table. Progress carries into the next commission from hour 6,
so up to four can be ready. Milestone rewards are fixed at the first command after the unlock: 30
minutes of income for tier 2, 90 for tier 3, never under the table (ceiling 500M); the ramp starts at
hour 2 and is full at hour 6. The catch milestones 41-44 (v0.30.0) use their tier's default. New
milestones 45 Summit (a facility at level 15, tier 2, 30 minutes), 46 Zenith (level 20, tier 3, 90)
and 47 Apex (level 25, tier 3, 120).

### Climb all (design 2.10)

One command buys every affordable Next segment (to the next breakpoint), cheapest first, Generators
only where power is short; then, where those buys would leave a colony short (the draw doubles at a
breakpoint), that colony's cheapest Generator segment if it can still be paid. It opens once a
producer is paid to Lv 10 (`Game.ClimbAllOpen`), so the opening never shows it, and it leaves the
hauler waiting for its first launch alone. The bot does not use it: it buys level by level, a lower
bound on the pace.

## The multiplier budget (design 2.11, `MultiplierBudget.Rows`)

| # | Source | Kind | Max (permille) | Reach window asserted |
|---|---|---|---|---|
| 0 | FacilityLadder | rate | 89,000 | 15,000 not before day 2.5 |
| 1 | RouteCargo | rate | 32,000 | |
| 2 | HaulerLadder | rate | 16,700 | |
| 3 | StationSale | rate | 4,000 | 2,000 not before day 1.5; 4,000 not before day 14 |
| 4 | Expansions | rate | 2,000 | the first Expansion not before day 14 |
| 5-8 | Market, Extract, Refine, Haul groups | rate | 4,000 each | |
| 9 | WorldBonus | rate | 1,650 | |
| 10 | Commissions | flow | 220 over days 3-29; 250 any day from day 3 | |
| 11 | Milestones (catch milestones included) | flow | 30 over days 3-29; 200 any engaged day, 400 any other | |
| 12 | WeeklyEvents | flow | 100 over any seven days from day 3 | |
| 13 | Overdrive (v0.30.0) | active rate | `OverdriveSalePermille` (5,000) | |
| 14 | TradeWindow (v0.30.0) | active rate | Overdrive x Trade Window from the constants (10,000; 6,000 if stacked additively) | |
| 15 | Transients (v0.30.0) | flow | `TransientDayMaxPermille` (120: VerbBandTests' 1.12 a day) | |
| 16 | AtlasSets | reserved | 1,000 | |
| 17 | CharterMarks | reserved | 1,000 | |
| 18 | SectorDepth | rate | no cap (0) | not above 1,500 before day 7 |

`MultipliersStayInsideTheBudget` reads every rate, active-rate and reserved row
(`Game.MultiplierNowPermille`) at every check-in and day end and asserts the maxima and the reach
windows straight from the table. Reach times are exact for the station's sale, Expansions and the
facility ladder (the end of the job that raised them) and at most one look late for the others.
`RewardsStayInsideTheirBudget` asserts the flow rows. The v0.30.0 verbs ship switched off, so rows
13-15 read 1,000 and nothing in default play. The cadence band next to the table: after hour 72, the
longest gap between two income-raising events (a producer level past 10, a station level of 10 or
more, an Expansion, each at its exact end) is at most 48 hours for engaged players and 60 for the
others (`MultiplierBudget.CadenceMaxGapHoursEngaged`, `CadenceMaxGapHoursOther`).

## The bot (`PacingSim`)

1. `StationSettledLevel = 10` replaces the station's maximum in `KeepsAlloyAhead`, the terraforming
   queue loop, `TerraformGoal`, `TerraformStageWanted` and the `Upgrades` top-off: the player turns to
   the late game at station 10, not 15.
2. `MegaGoal`: from station 10 a megaproject stage is a goal even while a station level is saved for.
3. `Reserve`: from station 10 a megaproject stage being saved for comes before station levels 11-15.
   `PacingBot.StationFirst` skips this one habit; it is reported, not banded
   (`TheStationFirstPlayerIsTheCurrentOneWhileTheStationStopsAt10` checks it changes nothing while the
   station stops at 10).
4. `Expansions(now)` after `Upgrades`: start one when they are open, none runs, and it is affordable
   after the reserve (it does not save for one).
5. `PacingDay` gains `CommissionCredits`, `MilestoneCredits` and `EventCredits` (the claims wrapped),
   `IncomeEvents`, `MaxIncomeEventGapMs`, `Expansions`, `GeneratorLevelsLeft`, `ThrottledColonies`,
   `NextSinkPrice` (the cheapest next Expansion, megaproject stage, terraforming stage or station level),
   `MultiplierPermille` (every row) and `DeepestSector`; `PacingResult` gains `IncomeEventMs` and each
   row's highest value and reach times.
6. `Ladders()` adds "station max", levels 15, 20 and 25 and the first Expansion once the rules have them.

With the station capped at 10 every habit plays exactly as before: the 15 runs of the v0.29, v0.27 and
default rules, an opening and an Active verb month were byte-identical before and after the bot edits.

## Before and after (five seeds, 30 days)

Day d is `DayStats[d]`, the snapshot 24 d + 15 hours into the game. "Before" was measured with
`PacingReport.V029Config()`; the probe is the design's (section 1.2 and 5.2).

| Measure | Before (v0.29/v0.30 rules) | Probe (v0.31 design) |
|---|---|---|
| Engaged production per hour, day 1 | 0.92-1.09M | 1.22-1.57M |
| Engaged day 7 | 1.66-2.68M | 8.4-15.3M |
| Engaged day 14 | 2.57-3.66M | 22.1-46.8M |
| Engaged day 29 | 3.24-4.45M | 67.4-152.3M |
| Engaged day 29 / day 21 | 1.00-1.19 | 1.48-2.58 |
| Casual and daily day 29 / day 21 | 1.00-1.02 | 1.21-2.33 |
| Station 10, engaged / casual / daily | 101-250 h / 96-110 h / 156-180 h | 48-53 h / day 2.6-3.6 / day 4.5-5.5 |
| Station 15 | (cap 10) | day 16.2-28.3 |
| Engaged levels to max, day 2 / day 29 | 29-36 / 0 (all bought by day 20) | 352-376 / 64-98 |
| First level 15 / 25, engaged | (cap 10) | day 3.6-4.6 / day 27.0-27.6 (3 of 5 seeds; the others in month two) |
| Engaged megaproject stages by day 29 | 13-19 | 24-30 |
| Engaged commissions by day 7 / second half | 68-71 / +102-104 | 67-71 / +117-121 |
| Daily commissions by day 29 | 55-63 | 125-127 |
| Commission credits / production, days 3-29 | 7-11 permille engaged (table rewards) | 186-191 engaged, 164-167 casual, 86-89 daily |
| Milestone credits / production, days 3-29 | 0.2-0.3 permille | 4-18 |
| Weekly event credits / production, highest seven days from day 3 | 49-68 permille | not probed |
| Generator levels left on day 29 | 0 (all bought) | 23-38 engaged, 34-48 casual, 39-57 daily |
| Colonies short of power at a day's end | 3-4 on days 0-3 (12 of 15 runs), at most 2 from day 4 | 0-1 on day 29 |
| Longest gap between income-raising events after hour 72 | none after station 10 | 36-43 h engaged, 28-53 h others |
| Deepest sector (0-based), engaged day 7 / day 29 | 7-9 / 22-26 | not probed (sector depth is audit 7) |
| Target curve day-7 multiple (opening player) | 280-383x | 1,351-1,808x |

The deepest sector matters for deep-space trade: at x1.08 a sector from sector 3, an engaged player
in sector 7-9 on day 7 sells about x1.47-1.71 more, and in sector 22-26 on day 29 about x4.7-6.3 more, if the v0.31
economy explores as fast as the v0.29 one. That is the first thing the real report checks against
`TargetCurveTests`' day-7 ceiling, the day-29 ceiling of `IncomeClimbsAllMonth` and the reward budget.

## Measured on the merged rules (integration, five seeds x three profiles, 30 days)

The real report (`WriteFullReport`) on the merged release, deep-space trade off. Min-max over the
five seeds; day d is `DayStats[d]`.

| Measure | Engaged | Casual | Daily |
|---|---|---|---|
| Production per hour, day 1 | 1.23-1.56M | 0.58-0.80M | 0.24-0.34M |
| Day 7 | 8.50-16.08M | 7.09-9.73M | 3.13-5.24M |
| Day 14 | 24.08-45.60M | 19.53-37.87M | 11.43-17.42M |
| Day 29 | 55.36-155.97M | 66.72-110.92M | 71.37-119.37M |
| Day 14 / day 7 | 2.55-2.89 | 2.64-3.94 | 2.77-3.74 |
| Day 29 / day 21 | 1.54-2.17 | 1.18-1.99 | 1.50-2.05 |
| Day 29 / day 7 (audit 7) | 6.51-9.70 | 8.92-12.22 | 17.28-24.86 |
| Station 10 | 47.9-53.3 h | 62.4-86.9 h | 108.4-132.6 h |
| Station 15 | day 18.2-26.4 (1 never) | day 16.2-23.8 | day 16.7-20.7 |
| Levels to max, day 2 / day 20 / day 29 | 347-376 / 104-156 / 49-97 | 410-419 / 97-151 / 91-118 | 348-374 / 118-199 / 42-95 |
| First level 15 / 20 / 25 | day 3.5-4.6 / 10.0-13.3 / 23.9-29.0 (3 never) | 6.0-8.0 / 13.0-15.0 / 29.6 (4 never) | 9.5-11.5 / 16.5-19.5 / 25.5-29.5 |
| Megaproject stages by day 29 | 30 | 30 | 24-30 |
| Commissions by day 7 / second half / day 29 | 67-71 / +118-122 / 251-259 | 53-56 / +105-106 / 214-218 | 33-35 / +60 / 125-127 |
| Commission share, days 3-29 (permille) | 188.7-191.4 | 165.1-167.2 | 87.5-88.7 |
| Commission share, highest day | 209.3-221.8 | 173.3-182.2 | 126.3-170.1 |
| Milestone share, days 3-29 / highest day | 3.7-11.8 / 89.8-156.8 | 5.5-11.7 / 170.6-252.4 | 17.3-20.6 / 147.3-279.4 |
| Weekly events, highest seven days | 56.4-75.2 | 44.9-51.5 | 46.2-53.3 |
| Longest gap between income-raising events after hour 72 | 29.4-46.4 h | 37.8-52.7 h | 29.3-48.0 h |
| Generator levels left on day 29 | 14-43 | 36-48 | 24-66 |
| Most colonies short of power at a day's end: days 0-3 / day 4 on / last day | 0-3 / 1-2 / 0 | 1-4 / 0-2 / 0 | 2-4 / 1-3 / 0-1 |
| Bank / (12 h production + next sink), highest from day 10 | 0.42-0.78 | 0.59-2.48 | 0.80-3.69 |
| Expansions done by day 29 | 0-6 | 2-6 | 0-3 |
| Deepest sector (0-based), day 7 / day 29 | 9 / 34-36 | 2-3 / 9-11 | 1 / 5-6 |

Target curve (opening player, 8 days): first sale 17-21 s, x1.0-1.3 at 1 minute, x11.6-15.4 at 10,
x97.5-118.9 at 60, day 1 x190-215, day 7 x1,289-1,780 (band 1,100-2,300); every first-hour and day-1
band passes unchanged.

**Deep-space trade, measured, and why it ships off.** Engaged players open sector 34-36 by day 29, not
the 22-26 of the v0.29 pace, so the factor compounds 30 times or more:

| `SectorDepthPermille`, free sectors | Day 7 multiple (band 1,100-2,300) | Engaged day 29 (band 40-300M/h) | Other bands failing |
|---|---|---|---|
| 1080, 3 (design) | 2,502-3,675x | 1,973-2,972M | station 15 before day 14, every level bought by day 20, data above 2M, bank band |
| 1040, 3 | 1,803-2,723x | 435-809M | as above |
| 1040, 5 | 1,470-2,250x | 424-779M | as above |
| 1040, 5, `LadderGrowthPermille` 1450 | 1,593-2,489x | 385-631M | as above |
| 1000 (off) | 1,289-1,780x | 55-156M | none of the designed ones except the three below |

`ExpansionPermille` 50 changes nothing in the month (the first Expansion comes on day 19-28). With the
factor off `TheMonthKeepsGrowing` (engaged day 29 at least 3x day 7) still passes at 6.5-9.7x.

**Three designed band parts the shipped rules miss, and two v0.29 limits dropped with them.** Each
missed part is its own test, asserted as designed and skipped with these numbers; the rest of each band
runs, and since the review every part that passes is asserted. These are rules that ship on, so
whether to ship with them skipped is the lead's decision (an explicit sign-off, or a hold):
- `TheBankStaysUnderTwelveHoursOfProductionPlusTheNextSink` (the bank band of
  `MegaprojectsAreTheLateGameCreditSink` and the build queue's), now casual and daily runs only: the
  engaged runs pass it (0.42-0.78) and are asserted in `MegaprojectsAreTheLateGameCreditSink`. Casual
  up to 2.48, daily up to 3.69. The worst cases are no-sink windows: with the last megaproject running
  and every stage paid, the station at 15 and Expansions not yet open (they need every project
  complete), `NextSinkPrice` is 0, so the design's premise "Expansions mean NextSinkPrice always
  exists" (5.2) is false there: casual seed 7 day 21 (2.4B, 2.48), daily seed 99 day 25 (4.2B, 3.69),
  casual seed 12345 day 23 (794M, 1.02). Counting the first Expansion (2.0B) as the sink on those days
  gives 0.89, 2.64 and 0.56. Failing with a sink: casual seed 99 day 15 (647M, 1.32), daily seed 2026
  day 19 (747M, 2.44, saving 2.2 hours for station 15 at 706M with a 4.5M stage the cheapest sink), daily
  seed 31337 day 10 (182M, 2.48) and daily seed 7 day 27 (1.8B, 1.62). The probe never measured the
  sink term. Design call for the lead: open Expansions once every megaproject stage is paid (started
  or queued), or let `NextSinkPrice` count the first Expansion while the last project runs.
- **Dropped with it (v0.29 absolute limits, switched off for the v0.31.0 rules):** engaged at most 50M
  after day 10 (`MegaprojectsV029`), daily at most 100M on day 29 and after day 10, casual at most 100M
  on day 29 (`BuildQueue`) and casual at most 250M on day 29 (`MegaprojectsV029`). With incomes of
  50-150M an hour by day 29 they cannot hold; the bank band replaces them, and for casual and daily
  runs it is the skipped part above. Measured on day 29: casual 0.84-4.4B, daily 0.58-4.2B.
- `NoRunEndsADayWithMoreThanTwoColoniesShortOfPower` (the every-day half of
  `GeneratorsAreBoughtBecauseTheyAreNeeded`), now the opening (days 0-3) and the daily profile only:
  3-4 colonies end some of days 0-3 short of power, where levels 1-10 are the v0.29 rules (as before
  v0.31.0); from day 4 on daily runs reach 3 (seed 7, day 15). Engaged and casual runs from day 4
  (0-2) are asserted in `GeneratorsAreBoughtBecauseTheyAreNeeded`, so power past 10 stays checked.
- `ADailyPlayerQueuesTerraformingStagesToo` (the terraforming half of the build queue's queue-use
  check, v0.24.0): one seed. Terraforming stages queued in the month by the daily player: seed 2026: 1
  (fails), 99: 8, 7: 2, 12345: 6, 31337: 3; the four passing seeds are asserted in
  `TheBuildQueueStopsADailyPlayerBankingHundredsOfMillions`. Seed 2026 queues 9 megaproject stages; on
  most visits the bot's queue note is "terraforming waits for it" (a megaproject stage it cannot yet
  afford comes first), and its fourth terraforming stage costs 761M on day 19 (x3 from station 10);
  which of the two holds it back was not separated. It still terraforms 5 worlds by day 29, starting
  stages directly. Tried: `LadderGrowthPermille` 1450 (2 and 0), 1500 (1 and 2, fails the ladder and
  income bands), `SinkScaleFromStation` 0 (7 and 1), `SinkPricePermille` 2000 (passes it, fails
  `IncomeClimbsAllMonth` at 1.36 day 29 / day 21 on seed 7).

**The late-month numbers come from a bot that sells the alloy of its levels (review).** `PacingSim`'s
alloy reserve adds research, station, jump, megaproject and terraform alloy, never the alloy of the
facility levels it buys. Once the station is settled and the stages are covered, the reserve falls to
the 500 step and auto-sell sells the rest, so levels that cost alloy (Gas Harvester 1,420+ from Lv 10,
Refinery Lv 18+, Extractor Lv 19+) are seldom affordable and credits pile up instead. The fix is in the
bot as `PacingSim.KeepLevelAlloy` (`LONGORBIT_PACING_LEVEL_ALLOY=1`: once settled, also keep the largest
next-level alloy over its producers and Generators), off by default, because with it:
- `TheLadderLastsTheMonth` fails: engaged seed 99 buys out the ladder on day 26 (0 levels left on day
  29, band 30-150) and reaches its first Lv 25 on day 19.0 (band from day 20). Every other band passes.
- The tuning order's lever does not rescue it: `LadderGrowthPermille` 1450 fails five bands (the day-1
  multiple, seed 99 at 243 against 140-240; `TheLadderLastsTheMonth`; day 29 / day 21 at 1.38 on seed
  2026; the daily player's queue use; the engaged cadence at 50-58 h), and 1500 fails five
  (`TheLadderLastsTheMonth`, seed 31337 with 153 levels left; Generators, 82 left on a daily run; day
  14 / day 7 at 2.09; the queue use; the engaged cadence at 55 h).
- Measured with it (1400): engaged levels left on day 29 0-89, first Lv 25 day 19.0-29.0 (one never),
  day 29 at 48-202M/h; casual levels left 9-65; bank / (12 h + sink) highest engaged 0.19-0.69, casual
  0.26-1.32, daily 0.53-2.48.
So the skipped bank numbers above, `TheLadderLastsTheMonth`'s pass and the day-29 ceiling describe a
player who cannot spend alloy on levels. A lead decision: ship on these bands with the bot as it is
(stated here), or hold the release for a ladder retune measured with the corrected bot.

Station first (reported): engaged first level 25 on day 18.1-28.9, bank / (12 h + sink) 0.29-0.79.

## The bands (`PacingTests`, `TargetCurveTests`)

Changed bands keep their v0.29 form for a config without the v0.31.0 rules (`PacingTests.ClimbRules`:
RulesVersion below 16, as `V029Config`), so a sweep of the older rules still reads them; the new bands
check nothing there. The v0.31.0 forms read all five seeds of each profile.

| Band | Asserted (v0.31.0 rules) | Probe |
|---|---|---|
| TheStationIsALongTermGoal | station 10: engaged 36 h to 8 days, casual from day 2, daily from day 3.5; level 14+ on day 29; level 15 not before day 14; kept: level 5 by day 13, at most 9 on day 1 | 48-53 h; 2.6-3.6 d; 4.5-5.5 d; 14-15; 16.2+ |
| TheLadderLastsTheMonth (was FacilityLevelsLastDaysNotHours) | engaged: 300+ levels left on day 2, 30-150 on day 29, some left on day 20 (audit 8), first level 15 from day 2.5; first level 25 from day 20; kept: first level 10 from hour 6, casual 10+ left on day 6 | 352-376; 64-98; 3.6-4.6 d; 25.5+ d |
| MegaprojectsAreTheLateGameCreditSink | engaged first stage at 12 h to 7 days, 20+ stages by day 29; casual 3+ projects, daily 1+; the bank band on every engaged run (casual and daily: the skipped part) | 24-30 stages |
| Bank band (both bands above and the build queue's) | from day 10, credits at most 12 h of production plus the next sink's price; no `EverythingBuilt()` escape | bank / 12 h: 1.1-3.6 engaged, 2.5-5.9 casual, 0.6-5.8 daily (sink not probed) |
| TheBuildQueueStopsADailyPlayerBankingHundredsOfMillions | the bank band instead of 100M (casual 100M and 250M dropped too); queue use and stage counts kept; 2+ terraforming stages queued on the four daily seeds other than 2026 | |
| TerraformingIsALongProjectFromTheThirdDay (was ...ForTheSecondWeekOn) | first stage from day 2 (was 3); the rest kept | 53-80 h |
| CommissionsKeepComingWithoutOutgrowingIncome | engaged 50+ by day 7, +80 in the second half, last 8 within 12 h; casual 40+ by day 7; daily 100+ by day 29, last 8 within 30 h | 67-71; +117-121; 9.3 h; 53-56; 125-127; 24.5 h |
| EveryMilestoneIsReachableByAnEngagedPlayer | Apex (47, `MilestonesBeyondTheMonth`) skipped | |
| IncomeClimbsAllMonth (new) | engaged day 1 0.9-2.0M, day 7 5-25M, day 14 at least 2.2x day 7, day 29 at least 5x day 7 and 40-300M, day 29 at least 1.4x day 21 on every seed; casual and daily day 29 at least 1.15x day 21 | 1.22-1.57; 8.4-15.3; 2.64-3.05; 8.0-10.1; 67.4-152.3; 1.48-2.58; 1.21-2.33 |
| TheMonthKeepsGrowing (new, audit 7) | engaged DayStats[29] at least 3x DayStats[7] on every seed; casual and daily reported | |
| IncomeRaisingEventsKeepComing (new) | after hour 72, longest gap at most 48 h engaged, 60 h others | 36-43; 28-53 |
| RewardsStayInsideTheirBudget (new) | rows 10-12 as in the table; engaged commission share at most 3x the daily one, seed by seed | 2.2 |
| MultipliersStayInsideTheBudget (new) | every rate row at most its maximum, every reach window | |
| GeneratorsAreBoughtBecauseTheyAreNeeded (new) | at most 80 Generator levels left on day 29; at most 2 colonies short of power at the end of every day from day 4, engaged and casual (days 0-3 and daily: the skipped part) | 23-57; 0-1 (day 29 only) |
| TargetCurveTests.IncomeKeepsGrowingInTheFirstWeek | day-7 multiple 1,100-2,300x (was 250-450x); at least 1.4x day 1 kept | 1,351-1,808x |

Every first-hour and day-1 band of `TargetCurveTests` is unchanged.

## Tuning order if a band fails on the real report

Bands are never widened. Constants change only in `Definitions.cs` (Part A's file), in this order:
- the day-29 / day-21 band: `ExpansionPermille` 40 -> 50;
- deep-space trade: `SectorDepthPermille` within 1,040-1,120 (lower it if day 7 or a ceiling fails, raise
  it if the 3x band fails), then `SectorDepthFreeSectors` 3-5, then `ExpansionPermille` 50; if nothing
  passes, deep-space trade ships off (`SectorDepthPermille` 1000);
- audit 8: if an engaged seed buys the ladder out before day 21, `LadderGrowthPermille` 1400 -> 1450 ->
  1500.

A candidate is measured without editing Core: `LONGORBIT_PACING_SET="ExpansionPermille=50"` on the
report, or `SweepV031` with `LONGORBIT_V031_VARIANTS="base;SectorDepthPermille=1040;SectorDepthFreeSectors=4"`.

## The report

    $env:LONGORBIT_PACING_REPORT = "$PWD\pacing.txt"; dotnet test Tests\LongOrbit.Core.Tests --filter WriteFullReport
    $env:LONGORBIT_V031_SWEEP = "$PWD\sweep.txt"; $env:LONGORBIT_V031_VARIANTS = "base;ExpansionPermille=50"
    dotnet test Tests\LongOrbit.Core.Tests --filter SweepV031

Three sections, each fifteen runs (seeds 2026, 99, 7, 12345 and 31337, engaged, casual and daily):
before (`V029Config`, or `V027Config` with `LONGORBIT_PACING_BEFORE=v027`), after, and the
station-first player on the after rules. Every run prints the day table, the v0.31.0 day fields with
every multiplier row, the ladders and the summary; each section ends with the opening's target-curve
numbers, every band's measures (min-max per profile) and which bands pass.

## Pacing tests changed

- `TheStationIsALongTermGoal`, `CommissionsKeepComingWithoutOutgrowingIncome`,
  `MegaprojectsAreTheLateGameCreditSink`, `TheBuildQueueStopsADailyPlayerBankingHundredsOfMillions`:
  the v0.31.0 forms above.
- `FacilityLevelsLastDaysNotHours` is `TheLadderLastsTheMonth`; its "every level bought by day 20" is gone.
- `TerraformingIsALongProjectForTheSecondWeekOn` is `TerraformingIsALongProjectFromTheThirdDay`.
- `EveryMilestoneIsReachableByAnEngagedPlayer` skips `MilestonesBeyondTheMonth` (Apex, 47).
- New: `IncomeClimbsAllMonth`, `TheMonthKeepsGrowing`, `IncomeRaisingEventsKeepComing`,
  `RewardsStayInsideTheirBudget`, `MultipliersStayInsideTheBudget`,
  `GeneratorsAreBoughtBecauseTheyAreNeeded`, all in `PacingTests.Bands`, so sweeps report them.
- `PacingTests.Runs` plays five seeds of each profile (`AllEngaged`, `AllCasual`, `AllDaily`); the
  bands v0.31.0 left alone read the same four runs as before. `TheClimbBandsFailOnTheV029Economy`
  checks that the v0.31.0 forms check something: on the v0.29 economy with rules version 16 the
  ladder, income and growth bands fail, and no band fails with anything but an assertion.
- `TargetCurveTests.IncomeKeepsGrowingInTheFirstWeek`: 1,100-2,300x with the v0.31.0 rules.
  `PacingReport.V027Config()` calls `UndoV031Tuning` before `UndoV029Tuning`, so
  `TheBeforeRulesAreTheV0271Balance` still holds. New: `TheV031BeforeRulesAreTheV029Balance` (the
  v0.29 prices, rates and caps of `V029Config`) and
  `TheStationFirstPlayerIsTheCurrentOneWhileTheStationStopsAt10`.
- `VerbBandTests.AnActiveMonthKeepsTheThirtyDayBands` reads the station and day-2 levels bands from
  `PacingTests.StationTenHours` and `DayTwoLevelsLeft`, so it follows them (36 h to 8 days and 300 with
  the v0.31.0 rules).
- `UndoV031Tuning` also puts `RulesVersion` back to 15.

## Remaining concerns (v0.31.0)

- **The probe is a prototype.** Not measured by it: the milestone freeze, the commission rate floor,
  Climb all (the bot buys level by level), the bank band with the sink term, weekly event shares, Apex
  at 120 minutes, quick levels (audit 8) and deep-space trade (audit 7). The real report measures all
  of them except Climb all and the rate floor, which the bot never uses.
- **Deep-space trade ships off.** Engaged players reach sector 34-36 by day 29; at 1040-1080 the day-7
  multiple and the day-29 ceiling fail (measured above). An uncapped axis that fits these bands needs a
  different shape (a smaller step, a later start or a taper), which is a design decision, not a lever.
- **Three skipped band parts** (measured above): the bank band for casual and daily runs (with the
  v0.29 casual 100M and 250M limits dropped), colonies short of power in the opening and for daily
  runs, and the daily player's terraforming queue on seed 2026. The lead decides whether to ship with
  them reported (an explicit sign-off) or hold.
- **The bot sells the alloy of its levels** (measured above): with the corrected bot the ladder is
  bought out on one engaged seed by day 26, which `TheLadderLastsTheMonth` refuses, and neither
  `LadderGrowthPermille` 1450 nor 1500 passes every band. A lead decision.
- **Past day 30 only Expansions grow income** (deep-space trade is off). 60-day runs on the shipped
  rules with the bot as it is: engaged production per hour on days 29 / 45 / 59 is 55 / 131 / 163M
  (seed 2026), 155 / 245 / 267M (99), 91 / 148 / 203M (7), 79 / 133 / 184M (12345) and 69 / 118 / 163M
  (31337); every engaged run has bought out the ladder by day 59 (0 levels left) with 5.1-16.4B banked
  and 9-13 Expansions done. The longest gap between income-raising events after hour 72 grows from
  29-46 h by day 29 to 79-144 h by day 59 (casual seed 7: 111 h; daily seed 2026: 138 h), against the
  in-month 48 / 60 h band. No exception or overflow. This is the baseline for a later shape of
  deep-space trade (a smaller step, a later start or a taper); no band covers past day 30.
- **Little slack in day 29 / day 21** (probe minimum 1.48 against 1.4): the first lever is
  `ExpansionPermille` 50.
- **Two engaged seeds reach level 25 only in month two** (probe), intended; Apex is outside the
  30-day band. If playtesters find the last tier slow, `LadderGrowthPermille` 1380 (and rerun).
- **The casual bot banks when its haulers are the limit** (probe casual seed 99: 84 levels left and 2.2B
  banked on day 29): it does not level a Refinery whose routes are full, where a player would buy the
  next breakpoint (x2 cargo). A bot gap, not a rule; Climb all covers the player. The bank band's sink
  term is what keeps it inside the band.
- **Colonies short of power in the opening.** The "at most two at the end of any day" bound was probed
  on day 29 only. With the rules before v0.31.0, 3-4 colonies end some of days 0-3 short of power on
  12 of the 15 runs (a new colony's buildings finish before its Generator), and levels 1-10 are
  unchanged. If the real report fails the band there, no listed lever moves it: it is reported, not
  rescoped.
- **Power warnings could feel like nagging**: they show only when a quote would throttle the colony.
- **MeasureRates cost** of the reward basis on a low-end phone during Collect all with ten rewards
  waiting: a phone pass.
- **The v0.30.0 verbs stay off**, so budget rows 13-15 are not exercised by default play; the Active
  verb month of `VerbBandTests` plays them.


# Transients and Overdrive, v0.30.0 (rules version 15)

Release v0.30.0 "Something to catch" adds the game's first active verbs (design `v0.30.md`):
Transients that drift through the home system every 3 to 5 minutes for a hauler to catch, Drift
Caches for the ones missed, and Overdrive, a gauge that charges while haulers deliver and fires
x5 sales for 30 seconds. Everything is seeded and integer, and offline settlement gives exactly
what live play gives (TransientTests, OverdriveTests: split, mid-load and live-versus-offline).

**Shipped switched off.** The rules are complete, but `GameConfig.CreateDefault` sets
`OverdriveEnabled = false` and `TransientsEnabled = false`. Measured with both on, three of the nine
bands of design 5.2 fail:
- The per-seed Active/Idle edge of the first hour (band 2) fails at every value tried of the listed
  retune levers that keeps the other bands (with the design's own Edge formula one setting passes it,
  but that setting fails bands 8 and 9; see the walk). `DerelictAlloySeconds` 36 (the design has 90)
  passes it on every seed with Edge as implemented, and keeps bands 3, 7 and 9; it is not a listed
  lever, so it needs the owner's approval, and on the design's raw formula band 2 still fails there.
- The opening's longest gap between big moments without catches (band 4, the v0.29 bound of 6
  minutes) fails for the players who have the verbs: up to 11.5 minutes (Idle, seed 31337). Before
  this review the band was asserted only on the player who leaves the verbs alone, so it could not fail.
- "The month moves little" (band 8) fails on single days of several seeds. Part of that is the
  simulated player's own noise (seeds 31337 and 99), but seeds 7 and 12345 do not move at all when the
  starting credits change, so their failures are real verb effects (see below).

The design's rule for a band no listed lever can pass is to ship the verb off, and never to widen a
band (the 1.50 ceiling is the owner's). Turning both
switches to true in `CreateDefault` is the whole change to switch them on; every v0.30.0 test
already plays them on (`V030.Config`), and the three failing bands are skipped with the reason.
With the switches off a game plays exactly as v0.29.0 (VerbBandTests 1, ConfigSwitchesLockEverything),
and the pacing report is byte-identical to the one before this release apart from its timings.

## What is in the rules (rules version 15, save version 3)

- `Core/Game.Verbs.cs`: Overdrive unlocks at the first breakpoint (a facility at level 5 or a hauler
  at level 4) half charged (6 of 12 notches); it charges one per productive tick with a route home,
  600 to a charge, 3 charges at most, never decays. Firing spends up to 3 charges at once and adds
  30 s each to a burn of at most 90 s. The Trade Window (from a Trade convoy) is x2 and multiplies
  with Overdrive (x10). `SaleBoostPermille` reaches the economy through `RebuildPlan` only: route
  `Price` and colony `HarvestRate` are boosted, `BasePrice` and `HarvestBase` keep the base.
- `Core/Game.Transients.cs`: the schedule (unlock at the second hauler, slot 0 thirty seconds
  later, then one slot every 240 s with 0-40 s of seeded jitter, 20 s stay), the tutorial comet, the
  golden countdown (catch 8, then every 40th), the reward rule `Game.CatchRewardFor` (design 2.6),
  Drift Caches with the full-bank fast path (a month away settles in a few milliseconds), the catch
  payout as a settlement job, and the client-pulled catch reports.
- `EconomyPlan.VStatCreditsBoost = 10` (`VColonyBase` 11): the boost's share of every sale, in
  `Stats.CreditsBoostExtra`. Plans built by hand leave `BasePrice`/`HarvestBase` at 0, which reads as
  unboosted.
- **Every measurement reads the base economy** (design 3.5): `MeasureRates` (rewards, weekly goals),
  `IncomeView` (the readout's rate and every ETA), `NextGoals` gains (both Harvester reads, lines
  997 and 1045), and `Game.SalesPerTick` (the target curve). Only `IncomeView.Boosted` shows the x5.
- Catch milestones 41 Spotter (3), 42 Comet Chaser (15: stay 25 s), 43 Salvager (60: x1.5), 44 Long
  Watch (250: Overdrive 40 s a charge). `SaveMigration.V2ToV3`; the fixture
  `migration/v2_v029_breakpoint.json` was written by the v0.29.0 Core (main 68afa8d).
- `GameConfig.ValidateVerbs` checks the numbers of design 2.1; `TradeWindowStacksAdditive` (default
  false) is retune lever 1 kept as a switch.

## The numbers (`Definitions.cs`, unchanged from the design)

No retune was adopted (see the walk below), so every constant is the design's: Overdrive 12 notches
of 50 s, 3 charges, first fill 6, 30 s per charge at x5; Trade Window x2, cap 360 s, tiers 60/120/240 s;
Transients 30 s after the unlock, slots of 240 s, jitter 40 s, stay 20 s, flight 6 s; kind odds
420/250/200/130, tier odds 700/250/50, tier multipliers 1/3/10, tutorial tier 2; comet 60 s of income
(floor 30), pulsar 150 s of lab output (floor 15), derelict 90 s of alloy deliveries (floor 10), golden
600 s of income (floor 500) at catch 8 then every 40th; welcome x2 after 30 minutes; mastery x1.5;
stay bonus 5 s; Overdrive bonus 10 s; Drift Caches 3 at 30%.

## The bands, measured with both verbs on (seeds 2026, 7, 12345, 99, 31337)

The opening player (`PacingSim.RunOpening`, engaged) plays each `VerbPlay`: None (leaves the verbs
alone), Idle (opens caches, fires every charge), Active (catches everything, fires all but one charge
outside a Trade Window, everything inside one) and Distracted (Active, but looks away from 30% of the
live Transients, a seeded choice per slot).

| Band (design 5.2) | Measured | Result |
|---|---|---|
| 1. Unused verbs leave the v0.29 economy exactly | identical sample for sample | pass |
| 2. Active/Idle edge, minutes 0-60, per seed, in [1.15, 1.50] | 1.27, 1.35, 1.42, **1.80**, 1.43 | **fail** (seed 99) |
| 3. Idle edge in [1.05, 1.50] | 1.14, 1.37, 1.28, 1.31, 1.14 | pass |
| 4. Quiet stretches: the v0.29 bound (longest gap in minutes 1-60 at most 6, without catches) for the players who have the verbs; Distracted mean gap, minutes 2-62, at most 4.0 | longest gap Idle 7.1, 5.0, 6.7, 4.4, **11.5**; Active **7.7**, 5.0, 4.5, 4.2, 5.6; Distracted **9.4**, 5.0, 6.1, 5.3, 5.3 (None 4.5-5.7); mean gap 0.64-0.74 min | **fail** (gaps; the mean gap passes) |
| 5. First catch is the tutorial comet | every seed: tier 2, welcome, 6-21 s after it appeared | pass |
| 6. Idle first fire in minutes 9-20 | 11.0, 12.0, 14.1, 12.1, 11.6 | pass |
| 7. DataAt(60) Active/Idle at most 1.8 | 1.33, 1.42, 1.59, 1.27, 1.14 (with claim rewards counted; 1.19-1.87 with only the verbs' data) | pass |
| 8. Month: production on days 1, 7, 29 vs None in [0.97, 1.12] per seed | 0.94 to 1.18 | **fail** (verb effects on seeds 7 and 12345; noise on 31337 and 99) |
| 9. Active month keeps the 30-day bands, reaches 41 and 42 | station day 1: 9; station 10 at 123-192 h; day-2 levels to max 28-32; 229-232 catches; day-7 mean catch 1.1-7.2 min of base income | pass |

Unlocks: Transients at minute 1.95-2.17 (design 2:10), Overdrive at 3.4-3.75 (the design guessed 7:00;
Twin Drills now comes earlier). The Idle player fires 5 charges in the first hour, as the design's
budget assumed.

**Compounded (reported, not asserted).** Credits earned in total by minute 60: Active/Idle 1.22-1.68,
Idle/None 1.14-1.34, Active/None 1.40-2.10.

**The budget of design 2.9, measured.** Idle edge 1.14-1.37 (design about 1.31); Active edge 1.44-2.37
(design about 1.78); Active/Idle 1.27-1.80 (design about 1.36). The design expected the measured edge
to come out below its estimate because early rewards weigh little against the hour's sales; Idle does,
Active does not on every seed: a Golden Derelict at minute 31 is 10 minutes of the income of that
moment, and two tier-3 Derelicts late in the hour (seed 99) are worth more than a third of the hour's
sales. A Derelict is worth far more than the design's "about 40% of income": its alloy is measured from
every alloy delivery to the station, and the opening player sells its spare alloy. `DerelictAlloySeconds`
is not a listed lever, so it was not adopted. Measured after the review (`SweepVerbs`, variant
`derelict=36`): band 2 passes on every seed (1.27, 1.31, 1.23, 1.34, 1.27; raw formula 1.27, 1.28,
1.05, 1.01, 1.16, so it still fails there on seeds 12345 and 99), the Idle edge is unchanged (1.14-1.37),
band 7 still passes (1.11-1.61), and band 9 still passes (station 9 on day 1, station 10 at 96-216 h,
29-31 levels to max on day 2, milestones 41 and 42 on every seed). It does not help band 4 (Active on
seed 31337 goes to 11.9 minutes) or band 8 (the Idle player never catches, so a Derelict changes nothing
for it). Adopting it is the owner's decision.

**How the edge is measured (a change from design 5.2).** `PacingResult.Edge` is (sales + catch credits) /
(sales - the boost's extra), as designed, except that the base also leaves out the market value of the
alloy the verbs paid (Derelicts and their caches), up to what the player sold by hand in the window. The
opening player sells its spare station alloy by hand, so without this a Derelict's alloy counted as base
economy on both sides of the ratio. `EdgeWithHandSales` is the uncorrected measure (the design's
formula as written): Active/Idle 1.27, 1.28, 0.99, 0.95, 1.15 with the design numbers, so band 2 fails
either way, low on the raw formula and high on the corrected one. Bands 2 and 7 are therefore stated on
changed measures: Edge leaves the verbs' alloy out of the base (on the raw formula band 2 is at
0.95-1.28), and DataAt counts the claim rewards too (counting only the verbs' data, band 7 reaches 1.87,
above its 1.8 ceiling). Alloy a reward cannot fit in the station is paid as credits (`RewardAlloy`, counted in
CreditsRewarded, not CreditsCaught), so the corrected Edge still leaves that part of a Derelict out.

**DataAt** is data produced plus data rewards: what the verbs paid and what the claims paid (missions,
contracts, milestones, events, anomaly results).

## The retune walk (design 5.2 order, one lever at a time from the design numbers)

Pass counts out of 5 seeds (band 8: out of 30 seed-day pairs); "comet=90" means CometIncomeSeconds 90.
Band 2 is given with the corrected Edge and, after "raw", with the design's formula as written.
Measured with `VerbBandTests.SweepVerbs` (LONGORBIT_VERB_SWEEP; LONGORBIT_VERB_MONTH=1 for band 8).

| Variant | Band 2 (Active/Idle) | Band 3 (Idle) | Band 7 | Band 8 (range) |
|---|---|---|---|---|
| design numbers | 4/5 (1.27-1.80); raw 2/5 (0.95-1.28) | 5/5 | 5/5 | 23/30 (0.94-1.18) |
| 1. additive stack (x6) | 4/5 (1.24-1.80); raw 2/5 | 5/5 | 5/5 | 22/30 (0.94-1.18) |
| 2. comet 30 / 90 / 120 | 3/5 / 4/5 / 4/5; raw 2/5 each | 5/5 / 5/5 / 2/5 | 5/5 | 22 / 20 / 17 of 30 |
| 3. golden 300 / 900 | 4/5 (1.17-1.75) / 2/5; raw 2/5 / 3/5 | 5/5 | 5/5 | 22/30 |
| 3. tutorial tier 1 / 3 | 4/5 / 3/5; raw 2/5 each | 5/5 | 5/5 | 22/30 |
| 4. Trade Window 30-60-120 / 90-180-360 | 4/5 / 4/5; raw 2/5 each | 5/5 | 5/5 | 22/30 |
| 5. caches 15% / 40% / 50% | 2/5 / 4/5 / 4/5; raw 3/5 / 2/5 / 2/5 | 5/5 / 5/5 / 4/5 | 5/5 | 23 / 19 / 17 of 30 |
| 6. Overdrive x3 / x4, notch 75 s | 4/5 each; raw 2/5 each | 5/5 | 5/5 | 24 / 26 / 26 of 30 |
| comet 90 + caches 40% | 5/5 (1.18-1.46); raw 2/5 | 2/5 (Idle up to 1.59) | 5/5 | 17/30 |
| comet 30 + golden 1200 + caches 20% | 1/5 (1.38-2.32); raw 5/5 (1.19-1.50) | 5/5 (1.05-1.15) | 5/5 | 23/30 (0.85-1.16) |

With the design's formula as written, comet 30 s, golden 1200 s and caches at 20% pass bands 2, 3 and 7
(at their edges: 1.498 against the 1.50 ceiling, 1.052 against the 1.05 floor), but fail band 8 and band
9 (seed 31337's mean day-7 catch is 0.57 minutes of income, under 1). With the corrected Edge the only
setting that passes band 2 on every seed breaks band 3, and nothing passes band 8. The spread between
seeds is the problem, not the level: with about 15 catches in the hour, the variable sizes (5%
Motherlodes at x10, a golden at catch 8) and the kind rolls move one seed's edge by more than the band
is wide.

**Band 8: part noise, part real verb effects.** The 30-day player that leaves the verbs alone, against
itself with 1% more starting credits (404 instead of 400), leaves the band on one seed: seed 31337
produces x1.129 on day 1 and x1.071 on day 7; with 5% more (420), seed 99 produces x0.949 on day 7
(`VerbBandTests.NoiseFloor`, LONGORBIT_VERB_NOISE). Seeds 2026, 7 and 12345 produce exactly x1.000 on
every day at +1% and at +5%. So the noise floor explains the failures on seeds 31337 and 99 only. The
failures on seeds 7 and 12345 (Idle/None x1.129 on day 7 for seed 12345; x0.944 Idle and x0.943 Active on
day 29 for seed 7) are real effects of the verbs, and since the Idle player never catches, they come from
Overdrive and the caches alone, so no Derelict lever changes them. This band should not be widened or
dropped as noise. The means across seeds are as the design hoped: Idle +4.5%, Active +6.6% over the month.

## Quiet stretches (the minutes 43-60 problem), measured

The Distracted player (missing 30% of the live Transients): longest gap between big moments in minutes
2-62, catches counted: 4.4, 3.2, 6.1, 4.5 and 7.3 minutes, starting at minutes 50.6, 39.7, 48.1, 31.2 and
54.7. Without the catches its longest gap in minutes 1-60 is 9.4, 5.0, 6.1, 5.3, 5.3 (the None player:
4.5-5.7), and the Idle player, who never catches, reaches 11.5 on seed 31337. So with the verbs on, the
opening's other moments get sparser for players who leave the Transients alone (band 4, skipped as
`TheVerbsKeepTheOpeningsOtherMoments`). Catches shorten most quiet stretches; the late-hour one is still
there on two seeds, and a distracted player can buy its way into a longer one. Reported as measured, not
declared fixed.

## What every ETA and the target curve read

The target curve (`Game.SalesPerTick`), every ETA and gain on the Next strip, the income readout's
rate, weekly goals and catch rewards all read the base price (`RoutePlan.BasePrice`) and base harvest
(`ColonyPlan.HarvestBase`): a running Overdrive or Trade Window never makes a goal jump back or a
reward grow. `MeasureRates` counts every station delivery as sold, including alloy kept for upgrades,
so "1 minute of income" can exceed a minute of the per-second readout while a reserve fills (design 2.6,
intended: it values the economy's output).

## Remaining concerns (v0.30.0)

- **The switches.** Turning the verbs on needs an owner decision on bands 2, 4 and 8 as written:
  per-seed bands on a one-hour variable-reward schedule and on single days of a 30-day run. Band 2
  passes 4 of 5 seeds with the design numbers and 5 of 5 with `DerelictAlloySeconds` 36 (an unlisted
  lever); band 4 needs the opening's non-catch moments looked at for players who leave the Transients
  alone; band 8's means pass, but its failures on seeds 7 and 12345 are real verb effects.
- A tier-3 Derelict pays far more than the design's estimate (above). If the verbs go on, the Derelict
  is the first thing to look at (not a listed lever).
- The client parts (HUD, world view, scripted checks) need the switches on to show anything; the
  scripted run has to play with a config that turns them on.

# The opening that grabs, v0.29.0

The owner and colleagues found the game "simple and bad, nothing grabs attention". The research
behind this release (roadmap release v0.29, proposal 4) traced most of it to the economy's shape:
a flat first hour (one level 1 hauler moving 48 ore a minute, the first upgrades often adding
nothing because the hauler was the limit, alloy needed from level 3) and growth that levels off
on purpose. This release rebuilds the opening around breakpoints and writes down the curve it
must follow, as tests.

**The first hour is no longer unchanged.** Every balance pass since v0.14.0 promised that the
first hour plays as it did, and the first-hour pacing bands held it. The owner signed off on
retiring that promise for v0.29.0; the written target curve below replaces it.

## What changed (rules version 14)

- **The first survey takes 5 seconds** (`FirstSurveySeconds`, before research): the very first
  survey of a home world, while `Stats.Surveys` is 0. Later home surveys take 20 s as before.
- **The first launch, with an Autopilot.** A new game's starting hauler waits for the player
  (`GameState.LaunchPending`): the Fleet tab offers a hold-to-launch control and a one-tap
  alternative (`Game.LaunchFirstHauler`); the route editor works once it has flown. If the player does
  neither, the Autopilot launches it `AutopilotDelaySeconds` (30) after the first Extractor
  finishes (`GameState.AutopilotAtMs`). It is a settlement job like a finished facility, so a
  player who closes the app right after building still earns while away. Any route given to any
  hauler ends the wait. Supply Line's goal reads "Send your hauler out and deliver 100 ore to the
  station." (true for a launch, the Autopilot and an older save's route editor); its progress rule
  is unchanged.
- **Breakpoints.** At facility levels 5 and 10 every producer's output doubles (Generator,
  Extractor, Refinery, Laboratory, Gas Harvester; never the Depot), and an Extractor (ore) or
  Refinery (alloy) there also doubles the cargo of the routes from its colony carrying that resource
  (`Game.RouteCargoPermille`: 1000, 2000 or 4000), so both links of the supply line grow together.
  Hauler levels 4 and 8 double a hauler's capacity. All inside the existing caps (levels 10 and 8).
  They live in `GameConfig.Output`, `HaulerCapacity` and `Game.RouteRate`, so every display, the
  economy plan and the simulator see them with no other change. Names: Twin Drills and Deep Bore
  (Extractor), Twin Cores and Star Furnace, Twin Crucibles and Blast Forge, Twin Arrays and Quantum
  Stack, Twin Scoops and Storm Siphon, Twin Holds and Bulk Freighter (haulers).
- **x1 / Next / Max.** `Game.UpgradeLevels` and `UpgradeHaulerLevels` buy several levels at once
  (a count, all or nothing, or `BuyMax`: as many as the credits and alloy pay for); the simulator
  uses these. The HUD quotes by `BuyAmount` (`QuoteFacilityBuy`, `QuoteHaulerBuy`): Next is every
  level to the next breakpoint, all or nothing, and Max as many as can be paid but never past the
  next breakpoint, so a tap never spends on levels 6-9 that the player did not see coming; it buys
  exactly the level it showed (`UpgradeFacilityTo`, `UpgradeHaulerTo`). A facility still builds one
  level at a time: levels paid ahead wait in `Facility.QueuedLevels` and each starts at the exact
  end of the one before, so `Level` and `UpgradeEndMs` mean what they always did. Hauler levels
  apply at once.
- **Save version 2.** The loader accepts versions 1 to `SaveMigration.CurrentVersion` and migrates
  up step by step; anything else is refused. The v1 -> v2 step sets `LaunchPending` false and
  `AutopilotAtMs` 0 (an older game never waits and never gets an Autopilot), clamps
  `QueuedLevels` to 0 or more, and sets `RulesNoteDue` when the game had built something. Fixtures: `save_v0.27.1.json` (written by the unchanged v0.27.1
  rules) and `migration/v1_opening_no_route.json` (mid-opening, no route).

## The numbers (`Definitions.cs`; `PacingReport.UndoV029Tuning` lists the v0.27.1 values)

| | v0.27.1 | v0.29.0 | Why |
|---|---|---|---|
| Output growth per level: Generator, Extractor, Refinery, Laboratory, Harvester | 500, 350, 350, 400, 450 | 250, 160, 160, 200, 225 | the breakpoints carry the growth |
| Share of that growth kept past the first breakpoint (`GrowthAfterFirstBreakpointPermille`, new) | (all) | 170 (17%) | levels 6-9 are steps towards Deep Bore; level 10 is 7.1x level 1, not 10x |
| Facility cost growth (Generator) | 1550-1600 (1500) | 1300 (1500) | levels 2-5 cheap: the first breakpoint in minutes |
| First level that costs alloy | 3 | 6 | the first breakpoint needs no refinery |
| `UpgradeSteepGrowthPermille` (levels 6-10) | 3000 | 5000 | the last breakpoint stays a goal for days |
| Hauler capacity growth, upgrade base price | 300, 200 | 250, 120 | Twin Holds in the first ten minutes |
| Megaproject stage 1 (`MegaBaseCredits`) | 4M | 8M | a built-up economy earns about twice as much |
| Lane Plotting, Standard Parts, Trade Exchange; Deep-Core Drills; Orbital Platforms | 10, 10, 10; 15; 30 min | 5, 5, 5; 7.5; 15 min | the first hour's longest stretches without news |

- **Output against v0.27, per level** (Extractor, from the formula): level 2 1.16x (was 1.35x),
  4 1.48x (2.05x), 5 3.28x (2.4x), 6 3.33x (2.75x), 8 3.44x (3.45x), 9 3.50x (3.8x), 10 7.10x
  (4.15x). Haulers: level 3 1.5x (1.6x), 4 3.5x (1.9x), 8 7.7x (3.1x). Old saves keep their levels
  and get these rates: a facility at level 2-4 produces up to 30% less (Generator 30%, Harvester
  29%, Extractor and Refinery 28%, Laboratory 27% at level 4); at level 8 the Generator 5% and the
  Harvester 3% less (the others the same); at level 9 the Generator 13%, the Harvester 11% and the
  others 8% less; at 5-7 and 10 more. A colony at levels 2-4 (or a Generator at 8-9) may also run
  short of power. Such a save is told once
  (`GameState.RulesNoteDue`, set by the v1 -> v2 step when it had built something). Not measured on a real mid-game save. The `save_v0.27.1.json` colony is held back by its
  hauler, so its income does not change. Queued megaproject stages keep the price they were paid
  (a reprice only ever lowers it).
- **The Generator keeps its cost growth (1500).** Its level 2 costs 90 as before, which keeps the
  v0.1.0 golden save playing exactly as before (`OrbitalTests.OldSaveLoadsAndPlaysExactlyAsBefore`).
- **Why not more.** Every sweep that took the first hour past these numbers sent the 30-day
  economy to 7-10M an hour by day 29 (v0.27: 1.5-2.1M), finished the station on day 1, banked
  2.4-4.7B and broke five 30-day bands. One growth rate sets both ends (level 5 is 2(1 + 4g), level
  10 is 4(1 + 9g)), which is why the growth past the first breakpoint has its own knob.

## The written target curve

R0 is the first sale rate. Measures, fixed in `TargetCurveTests` before the tuning:

- **R0**: `Game.SalesPerTick()` at the first check-in where it is above zero, read right after the
  settlement: sold-route deliveries at the market price plus gas; no relief, no rewards.
- **The multiple at minute M**: the mean `SalesPerTick` of the check-ins in the half minute (minutes
  1 and 10) or five minutes (minute 60) ending at M, over R0. **On day D**: production income
  (`Stats.CreditsIncome`) per second over the six hours around 24 * D hours, over R0.
- **A purchase**: a check-in in which the player invested credits or started a research project;
  the median of the gaps between them, for gaps ending in the window.
- **A big moment**: a breakpoint, a world revealed, a star system opened, a colony founded, a
  research project done, a command station level.

Two definitions changed after the first numbers were seen, both recorded here: `SalesPerTick` at
first counted a delivery kept to fill the sell reserve as nothing (10-minute multiple 2.4x, the
60-minute one 0-22x, noise), now at its market value (6.7x on the untuned rules); and the opening
player first saved for goals up to three hours of income away, as the 30-day player does.

| Target | Written | v0.27 rules | v0.29 rules, v0.27 numbers | v0.29.0 | Asserted |
|---|---|---|---|---|---|
| First sale | | 31-35 s | 17-21 s | **17-21 s** | within 30 s, R0 = 1.6/s |
| 1 minute | about 1x | 1.0x | 1.0x | **1.0-1.3x** | 0.8-1.5x |
| 10 minutes | 10-15x | 7.0-12.1x | 6.7-12.0x | **11.6-15.4x** | 10-16x (missed by 0.4x on two seeds) |
| 60 minutes | about 100x | 47-73x | 152-195x | **96-122x** | 70-140x |
| Day 1 | about 1,000x | 128-173x | 374-586x | **161-195x** | 140-240x (not reachable, below) |
| Day 7 | 2,000-5,000x before tuning; replaced by the measured band | 174-239x | 1,286-1,599x | **280-383x** | 250-450x, and at least 1.4x day 1 |
| Seconds between purchases, minutes 3-10 | 10-20 s | 24-34 s | 27.5-33.5 s | **18-22 s** | 10-25 s (missed by 2 s on two seeds) |
| ... in hour 1 | under 60 s | 19-27.5 s | 20-24 s | **17.5-23 s** | under 60 s |
| Longest stretch without a big moment, minutes 1-60 | 5 min | 5.4-13.4 min | 5.3-10.4 min | **4.5-5.7 min** | 6 min (missed by up to 0.7 min) |
| First breakpoint | | | | **minute 7-10** | within 10 minutes |

Five seeds (2026, 7, 12345, 99, 31337), the opening player throughout (below). The 30-day runs of
the v0.29 rules with the v0.27 numbers fail five bands (station 10 on day 1, 2.4-4.7B banked).

- **Day 1 at about 1,000x is not reachable without breaking the 30-day design.** 1,000x is 5.8M
  credits an hour, more than any v0.27 economy earns on day 29 (1.5-2.1M), and the station,
  megaprojects, terraforming and commissions are priced for that (currency values stay as they
  are). Every variant that came near it finished the station on day 1 and every megaproject in the
  first week. The day-1 test asserts the measured 161-195x; the research's 1,000x assumed a
  relaunch loop, which this release does not have.
- **The three near misses** (10 minutes, the purchase gap, the moment gap) are listed as misses,
  not as new targets. The quiet stretches all fall between minutes 43 and 60, when research
  projects take 10-90 minutes and the player saves for station level 6 or 7; Transients (v0.30+)
  are meant to fill that part.

## The opening player (`PacingSim.RunOpening`)

The 30-day player with a new player's first hour, for the target curve. Its first-hour habits
apply to the "before" runs too (with one level per command and nothing queued there, as v0.27 had
no multi-level buys), so both columns are the same person:

- Looks every 1-5 seconds for ten minutes, then every 5-15 seconds to the hour, then every ten
  minutes to two hours, then as an engaged player.
- Holds Launch the moment the hauler is ready, and buys upgrades several levels at a time, queued
  behind a level under construction.
- Reads the facility card: while a route is held back by its hauler, it levels the Extractor or
  Refinery there towards its next breakpoint ("Next: Twin Drills at Lv 5 (x2 ore, x2 ore cargo)"),
  as the guide's breakpoint step after the launch also asks. It buys with a level count or
  `BuyMax` (which may pass a breakpoint), not the HUD's Max (which stops at one); the bands were
  tuned with this player and are unchanged.
- Keeps 50 alloy for upgrades and sells the rest (with 150 the smallest reserve on the button was
  500, and alloy worth over half its income piled up unsold through minutes 3-10: credits came in
  at 4/s against 10/s of deliveries), saves only for goals within five minutes of income, and
  takes a side jump when it costs at most half its credits.

The 30-day runs use the unchanged player (a look every 15 seconds for 20 minutes, one level per
command), so their first hour earns 38-88K an hour (v0.27: 47-134K): the v0.29 opening only pays
a player who follows its breakpoints.

## Minutes 0-60, from the trace

`OpeningTrace` (`LONGORBIT_OPENING_TRACE`, seed 2026, the opening player). Times are real.

- **0:00-0:20.** The 5-second first survey reveals a world before 0:10, and its outpost, Generator
  and Extractor are bought at once. By 0:20 the Extractor is done and the hauler launched (hold to
  launch), and a Refinery is building: the first sale, 1.6 credits a second (R0), shows at 0:21
  (v0.27: 0:31-0:35, through the route editor).
- **0:30-2:30.** Two more home worlds revealed by 0:50; Efficient Drills done at 1:20, Cargo Pods at
  2:20. A second hauler takes alloy home from 2:10, contracts 3-8 pay out by 2:30, and the second
  colony (science) is founded at 2:30.
- **3:00-10:00.** A purchase every 22 seconds (median). **Twin Drills at 7:00** (the Extractor at
  level 5: x2 ore and x2 cargo on its route; 4.4x -> 8.6x within 20 seconds), the Jump Drive under
  way at 7:50, Twin Cores (Generator 5) at 8:20 and 9:20, **Twin Holds** (hauler level 4) at 9:20.
  **14.8x R0 at 10:00** (23.6 a second).
- **10:00-20:00.** The first jump at 12:00, station level 2 at 12:10 and 3 at 16:30, the second
  system and the third colony at 18:30, four more worlds revealed and colonies 4 and 5 by 20:00.
  12-14x, then rising as the new colonies reach their breakpoints.
- **20:00-35:00.** Breakpoints in every colony: Twin Crucibles at 20:30, Twin Drills at 20:50 and
  25:20, more Twin Holds at 24:50, station level 4 at 27:00, a third and fourth system by 33:40,
  a Bulk Freighter (hauler level 8) at 33:30 and station level 5 at 33:50. 24x at 21:00, 38x at
  27:00, **89x at 32:50**.
- **35:00-60:00.** Twin Arrays (Laboratory 5) at 35:40, the fifth system at 37:40, research 13 at
  43:00, station level 6 at 44:10, research 14 at 48:00, systems six to eight at 49:00, 52:50 and
  58:00. Income settles at 135-155 a second: **96x at minute 60**. The longest quiet stretch, 4.5
  minutes, comes at 53:30.

## Pacing before and after (30 days)

Five seeds × three profiles × 30 days, the unchanged 30-day player. Before is `PacingReport.V027Config`.

| | Engaged | Casual | Daily |
|---|---|---|---|
| All 16 contracts | 60-70 → 60-80 min | 60-70 → 60-80 min | 60-70 → 60-80 min |
| Production per hour, day 1 | 0.84-1.1M → 0.92-1.1M | 0.34-0.63M → 0.57-0.79M | 0.17-0.31M → 0.24-0.34M |
| Production per hour, day 7 | 1.0-1.4M → **1.7-2.7M** | 1.1-1.4M → **1.6-2.2M** | 1.0-1.3M → 1.3-1.5M |
| Production per hour, day 29 | 1.5-1.9M → **3.2-4.4M** | 1.5-2.1M → **3.2-4.5M** | 1.5-2.1M → **3.3-4.4M** |
| Station 10 | day 5.6-11.4 → 4.2-10.4 | day 3.6-6.6 → 4.0-4.6 | day 5.5-6.5 → 6.5-7.5 |
| First level 10 | day 0.3-2.0 → 0.9-1.9 | day 2.0-3.5 → 2.0-2.5 | day 3.5-5.5 → 3.5-4.5 |
| **First megaproject stage** | **day 1.0-1.1 → 4.6-10.6** | day 1.0-2.0 → 1.6-5.0 | day 1.5-3.5 → 2.5-2.6 |
| Megaproject stages by day 29 | 14-24 → 13-19 | 20-30 → 27-30 | 27-30 → 27-30 |
| First project complete | day 11.6-19.6 → 15.0-23.4 | day 8.4-11.4 → 10.4-13.0 | day 8.9-9.9 → 10.9-13.9 |
| First terraforming stage | day 6.1-11.6 → 4.4-10.6 | day 4.7-7.1 → 4.7-5.1 | day 8.6 → 8.6-9.6 |
| First world terraformed | day 9.6-15.1 → 7.1-12.6 | day 7.2-9.6 → 7.2 | day 12.1-12.2 → 12.1-13.2 |
| Every milestone | day 17-21 → 17 | day 17-18 → 17-18 | day 23-28 → 21-26 |
| Credits banked, day 29 | 3-16M → 11-15M | 10-279M → 22-753M | 26-242M → 14-554M |

- The breakpoints about double a built-up economy (day 29). Megaproject stages cost twice as
  much, so the projects last the month for an engaged player again (13-19 stages, v0.27 14-24);
  without that the four test runs finished all 30 stages by day 14-20 and banked 0.7-4.7B.
- An engaged player now finishes the station before its first megaproject stage (day 4.6-10.6;
  it was day 1, while the station was still building): the station's later levels cost what they
  did, the first stage twice as much.
- Casual and daily players who build everything bank again at the end (casual seed 99 753M, daily
  seed 99 554M): with all six projects and every world done there is nothing left to buy.

## Pacing tests changed

- `TheFirstDiscoveryAndContractComeInTheFirstMinutes`: the first world surveyed within half a
  minute (was a minute): the first survey takes 5 s. Its other lines are unchanged; they did not
  get tighter, because the 30-day player (one level per command, a look every 15 s) does not chase
  breakpoints: its minutes 30-60 earn 38-88K an hour (v0.27: 47-134K) and station 5 comes up to 20
  minutes later in three seeds. The opening pays a player who follows the facility card.
- `MegaprojectsAreTheLateGameCreditSink`: the first stage within twelve days (was seven): with
  stages at twice the price the engaged player finishes the station first (day 4.6-10.6 across five
  seeds, was 1.0-1.1).
- `MegaprojectsAreTheLateGameCreditSink`: the casual player's 250M on day 29 holds unless everything
  is built, as the build queue band already allowed: casual players now finish all six projects.
- New: `TargetCurveTests` (the curve above, 11 tests on five opening runs), `OpeningTests`,
  `BreakpointTests`, `BuyTests`, `SaveMigrationTests`.
- Not a band but a pinned number, each with its reason in the test: `BalanceTests` (renamed: levels
  2-5 cheap, each level after five times dearer again), the harvester's level 2 (+22.5%, was
  +45%), Orbital Platforms' 15 minutes, megaproject prices, the first survey's 5 s
  (`MegaprojectTests`, `ResearchTreeTests`), rules version 14.
- **Test time:** the suite took 7-8 s before and after (the opening runs take about a second, in parallel).

## Remaining concerns (v0.29.0)

- **The playtest gate.** These are a simulated player's numbers. The roadmap's gate stands: the
  owner and 3-5 colleagues or idle-game players each play a fresh save for 15 minutes on a real
  phone, once on v0.27.1 and once on v0.29.0, before any store promotion.
- **Minutes 43-60 are still the quietest** (up to 5.7 minutes without news). No Transients,
  Overdrive or Long sweep yet (v0.30+); they are meant to fill exactly this part.
- **Day 1 and day 7 grow less than the research asked** (161-195x and 280-383x against 1,000x and
  the 2,000-5,000x first written for day 7): without a relaunch loop the finite sinks set the ceiling.
- **The 30-day player's first hour is slower than v0.27's** (above): the curve depends on the
  facility card's "next breakpoint" line (`hud.breakpoint.next`) reaching the player.
- **Old saves lose some output** at levels 2-4 and 6-9 (up to 30% at level 4) and gain at 5 and
  10. A game in the middle of its first week may earn less for a while after updating.
- **The late game runs out sooner for players who look in rarely**: casual and daily players
  finish the megaprojects and every world by day 21-29 (v0.24.0 already listed "the ladders end").

# The opening's stalls, v0.26.0

Three places where a new player could stop with nothing to do, found by reading the contract
order against the HUD. Nothing in `Core` changed price, reward or timing, so the pacing tests
and the simulator's numbers are unchanged; the bots call the rules directly and never meet these.

- **The Refinery site.** A first colony has three sites. Generator and Extractor take two, and
  Heavy Industry (contract 5) needs a Refinery. A player who put a Laboratory or Depot on the
  third site after Power Up had no site left, and the guide went silent. Now, until Heavy Industry
  is claimed, the first colony's build menu holds back every other building while its free sites
  are no more than the opening buildings still missing, and says why. If every site is full
  anyway, the guide points at settling another world (surveying one first), or says there is no
  free site.
- **Ships before the first outpost.** The start's 400 credits buy exactly a second hauler (400),
  which left nothing for the 150-credit outpost and its 60- and 90-credit first buildings.
  Buying and upgrading ships is disabled until the first outpost stands. The rules still allow it.
- **The data wall before the Jump Drive.** The Jump Drive path (Cargo Pods 25, Fusion Cells 30,
  Jump Drive 90: 145 data) is paid mostly by laboratories, and one level-1 laboratory makes
  6 data a minute. Three guide changes, estimated from the definitions and not measured in play:
  Curiosity (contract 7) now suggests the first project on the Jump Drive path when it can be
  paid, so that project also counts towards contract 9; an empty second outpost is offered
  Science while no colony has a laboratory; and while data is short with a laboratory running,
  the guide sends the idle scout to survey a home world. Each home survey brings 15 data in
  20 seconds, which is 2.5 minutes of one laboratory, so the two or three home worlds usually
  left unsurveyed cut the wait from about 9 to 15 minutes to a few minutes.

# The build queue, v0.24.0

v0.23.0's daily players banked 227-411M credits by day 29 (casual 17-304M, engaged 3-39M).
Megaproject stages (2-10 hours) and terraforming stages (4-16 hours) were built one at a time,
so a player who looks in once a day could start at most one of each per visit, and the credits
the late game is about had nowhere to go.

## What changed (`Core/BuildQueue.cs`)

- **Two lines, three waiting in each.** While a megaproject stage is under way, the next stages
  of any project can be queued behind it; the same for terraforming, on any world. Up to
  `BuildQueueLimit` (3) wait in each line, six in all. Three is what a daily player needs at most:
  the stage under way and three behind it cover a day for every megaproject stage after the second
  and a whole world of terraforming (37 hours). In the pacing runs the limit hardly binds: with
  2, 3 or 5 the eight sweep runs (three engaged, two casual, three daily) end the same, but for
  daily seed 2026 banking 9M on day 29 with 5 instead of 72M, a difference of when the last
  stage was paid. Alloy, not the limit, holds a daily player back (below); a small limit keeps
  the queue short enough to read.
- **Paid when queued, at the price it will have.** A queued stage costs what a Start would charge
  the moment it begins: the stages ahead of it in its line are counted (a project's fourth stage
  costs a fourth stage's price), and so is a project or world that will be complete by then (+25%
  per megaproject, +100% per world). Alloy comes from the station when it is queued.
- **It starts by itself.** When the stage ahead finishes, the first queued item of that line starts
  at that exact moment, through the settlement job loop, like a finished stage. After a long
  absence a whole line runs through; settling in one piece or in many gives the same state
  (`BuildQueueTests`, including a hand-off on the tick a week ends).
- **Cancel gives everything back.** Credits, data, and alloy to the station; alloy the station
  cannot hold is sold at the market price, and the HUD says so. The items behind it in its line
  move up and are repriced (a later stage of the same project becomes the cancelled one; a project
  no longer completed ahead of them no longer makes them dearer), and the difference is refunded
  too. A refund is not income or a reward.
- **Colony Development weeks count a stage when it starts,** queued or not, never when it is
  queued: a queue, a tier reached and a cancel would otherwise earn a tier for nothing.
- **Nothing can go invalid while the game runs:** colonies are never lost, research and tiers
  never undone. Loading a save whose queue a rules change made impossible refunds those items.
- **State:** `GameState.BuildQueue` (kind, target, what was paid, an id). Older saves load empty.

## The bot (`PacingSim.QueueStages`)

- On leaving, it queues megaproject stages, then terraforming stages, while its lines would run dry
  before it is back, as far as the limit allows and while it keeps its usual reserve plus four
  hours of income. Megaproject stages wait while the next station level is being saved for, and
  terraforming stages for a megaproject stage it cannot pay yet, as at a Start.
- A casual or daily player with the station finished keeps alloy at the station for the stages it
  will queue, not only the next one. Without that the queue changed little: the bot arrived with
  the alloy for one stage and banked the credits (daily day 29: 127-193M).
- Engaged players look in every few hours and seldom need the queue. Keeping more alloy or less
  income in hand made them slower (seed 2026: 14 megaproject stages by day 29 instead of 19), so
  they keep their v0.23.0 habits and queue only terraforming, now and then.

## Pacing before and after

Five seeds × three profiles × 30 days. Before is v0.23.0 (`PacingReport.V023Config`: no queue).

| | Engaged | Casual | Daily |
|---|---|---|---|
| **Credits banked, day 29** | **3-39M → 3-16M** | **17-59M (304M) → 10-43M (279M)** | **227-411M → 26-72M (242M)** |
| **Megaproject stages by day 29** | 14-24 → 14-24 | 22-30 → 20-30 | **17-23 → 27-30** |
| Megaprojects complete by day 29 | 2-4 → 2-4 | 4-6 → 4-6 | **3-4 → 5-6** |
| Worlds terraformed by day 29 | 2-3 → 2-3 | 4-5 → 5 | 5 → 5 |
| First terraforming stage | day 6.1-11.6, unchanged | day 4.7-7.1, unchanged | day 8.6, unchanged |
| First world complete | day 9.6-15.9 → 9.6-15.1 | day 7.2-9.2 → 7.2-9.6 | day 12.1-12.2, unchanged |
| First project complete | day 11.6-18.7 → 11.6-19.6 | day 6.4-11.0 → 8.4-11.4 | day 8.9-9.9, unchanged |
| Every milestone | day 17-21 → 17-20 | day 16-17 | **day 25-29 → 23-28** |
| Production per hour, day 29 | 1.51-1.93M, unchanged | 1.54-2.08M, unchanged | 1.53-2.08M, unchanged |
| Stages queued in the month | 0-3 (terraforming) | 4-11 | 7-15 |

- In brackets: seed 12345, which by day 29 has every megaproject complete and every world it can
  terraform done (casual and daily alike). With nothing left to buy it banks again.
- A daily player now builds 5-6 projects in the month instead of 3-4 and is within one or two
  stages of the end by day 29, which is why its credits climb in the last days (seed 2026: 16M on
  day 21, 72M on day 29).
- The first week is unchanged for every profile: no megaproject stage is queued while a station
  level is being saved for, and terraforming starts on day 4.7 at the earliest, as before.
- Casual players spend more on terraforming earlier (five worlds by day 29 in every seed) and
  build up to three fewer megaproject stages; where the credits run short first stays chaotic,
  as in earlier releases (seed 99 banks 43M, was 24M; seed 2026 19M, was 59M).

## Pacing tests changed

- **New:** `TheBuildQueueStopsADailyPlayerBankingHundredsOfMillions`: daily credits at most 100M on
  day 29 and on every day from day 10 (unless everything is built), at least 25 megaproject stages
  by day 29, the queue used, the sixth project not complete in the first two weeks; casual credits
  at most 100M on day 29; engaged players queue at most 20 megaproject stages.
- No other band moved. **Test time:** the same four 30-day runs; the suite took 7-8 s before and
  after (the new `BuildQueueTests` take well under a second).

## Remaining concerns (v0.24.0)

- **The ladders end.** A daily player now finishes the megaprojects and every world at the end of
  the month, a casual one by day 21-29. After that credits pile up again: the next late-game sink
  (more projects, a second ring of terraforming, or something new) is the open question.
- **Alloy is the late-game limit for players who look in rarely.** The dearest stages need 4-6.5K
  alloy each, paid when queued; a station that holds 16-25K cannot pay a whole day's queue at once.

# Terraforming, v0.21.0

The spec (section 7, "Terraforming (phased)") asks for a few understandable attributes with
visible effects, never simulation-grade physics, never progress lost through hidden
interactions, and an optional specialisation rather than micro-management. This is that, kept
small: one long project per world.

## What changed (`Core/Terraforming.cs`)

- **Research.** Planetary Engineering (id 24, Industry): 1,800 data, 700 alloy, 90 minutes,
  after Arc Furnaces and Autonomous Operations. The last project of the tree. Industry was the
  only branch with room (the others have 8 projects); the tree now has 24.
- **Which worlds.** Any colony world with a surface. Gas giants (orbital platforms) have none.
  The colony must have grown far enough to use every site of its world (`TerraformTierNeeded`):
  a settlement on a world of four sites, a colony on an ocean world of five. No world is special:
  the home system's worlds are ordinary colony worlds.
- **Stages.** Four per world. Each changes one attribute, and the list follows from the world
  type (`TerraformCatalog`). Saves keep only the number of stages done, so a released list never
  changes.

| World | Stage 1 | Stage 2 | Stage 3 | Stage 4 |
|---|---|---|---|---|
| Rocky | Atmosphere | Atmosphere | Water | Biosphere |
| Desert | Water | Water | Atmosphere | Biosphere |
| Frozen | Temperature (warm) | Temperature | Water (melt) | Biosphere |
| Volcanic | Temperature (cool) | Temperature | Atmosphere (clear the ash) | Biosphere |
| Ocean | Temperature | Biosphere | Biosphere | Biosphere |

- **Prices and times.** Stage s costs the base grown by the factor s - 1 times:

| Stage | Credits | Alloy | Data | Time |
|---|---|---|---|---|
| 1 | 500K | 200 | 4K | 4 h |
| 2 | 1.15M | 400 | 8K | 6.4 h |
| 3 | 2.65M | 800 | 16K | 10.2 h |
| 4 | 6.08M | 1,600 | 32K | 16.4 h |
| A world | 10.4M | 3,000 | 60K | 37 h |

  - Every world already complete adds 100% to the credits and data of later stages: the second
    world costs 20.8M, the fifth 52M. Alloy stays as it is, so every stage fits the station.
  - Times are not shortened by research, like megaproject stages.
- **One at a time.** One stage is under way across the empire. Stages finish through the
  settlement job loop, like megaproject stages, so settling in one piece or in many gives the
  same state (`TerraformingTests`).
- **Effects.**
  - Each finished stage adds 10% (`TerraformStageBonusPermille`) to that world's ore
    extraction, refining and laboratory groups: +40% when complete. It adds to the research
    groups, so the bonus ceiling (300%) applies to the sum.
  - The last stage opens one more building site, after the world's own: site 5 on a world of
    four, site 6 on an ocean world. The client draws it on the planet.
  - Nothing is ever undone, and nothing outside that world changes.
- **Credits paid count as invested** for Colony Development weeks.
- **State.** `GameState.Terraforms`, sorted by world: stages done and the start and end of a stage
  under way. Two counters in `Stats`. An older save has no list and every world untouched.
- **Two milestones:** First Breath (finish a terraforming stage) and Worldshaper (terraform 2
  worlds completely).

## Why these numbers

- **A mid-game option, a late-game goal.** A first world costs 6-10 hours of a built-up
  economy's income (1-1.7M an hour), well under one megaproject (63M). Each finished world adds
  the base price again to the next, so the fourth and fifth worlds (41.5M and 52M) are a goal
  for the end of the month.
- **The bonus is felt, not decisive.** +40% to one world's groups is about a fifth more of that
  world's output once research is done (the groups already stand at +60-115%). The extra site is
  worth more than the bonus.
- **Hours, not minutes.** 37 hours a world, one world at a time: five worlds take a week of
  building at the least, whatever the credits.

## The bot (`PacingSim`)

- It researches Planetary Engineering last.
- Once the station is at level 10, it terraforms its most productive world first.
- It starts a stage whenever one is within eight hours of income and none is under way. While
  saving for a megaproject stage, it only starts one costing at most a quarter of its credits,
  so megaprojects stay the main sink.
- It keeps the next stage's alloy and data, and builds on the new site like any other.
- Jumps do not wait for terraforming. When they did, engaged players opened 16 sectors by day
  29 instead of 18-21.

## Pacing before and after

Five seeds × three profiles × 30 days. Before is v0.20.0 (`PacingReport.V020Config`: no
Planetary Engineering, so the same bot never terraforms).

| | Engaged | Casual | Daily |
|---|---|---|---|
| **First stage done** | **day 6.1-11.6** | **day 4.7-7.1** | **day 8.6** |
| **First world complete** | **day 9.6-15.9** | **day 7.2-9.2** | **day 12.1-12.2** |
| **Worlds complete by day 29** | **2-3** | **4-5** | **5** |
| Production per hour, day 29 | 1.41-1.65M → 1.50-1.93M | 1.48-1.79M → 1.54-2.07M | 1.49-1.67M → 1.54-2.07M |
| Megaproject stages by day 29 | 13-24 → 14-24 | 24-30 → 22-30 | 16-18 → 17-23 |
| Credits banked, day 29 | 2-18M → 3-39M | 80-296M → 17-304M | 386-593M → 227-411M |
| Sectors by day 29 | 18-21 → 17-22 | 10-11 → 10-12 | 6-7 → 6-7 |
| Whole research tree | day 1 (+4 h) | day 3.5 → day 4.0 | day 6.5 → day 7.5 |
| Station 10 | d5.6-d11.4, unchanged range (seeds move up to 1.4 days both ways) | unchanged | unchanged |
| First hour, contracts | unchanged | unchanged | unchanged |
| Milestones by day 29 | 38 of 38 → 40 of 40 (day 17-22) | 38 → 40 | 38 → 40 |

- Industrialist (every Industry project) now waits for Planetary Engineering, so its reward
  comes hours later: engaged seed 2026 ends day 0 with 3 more facility levels to buy (67, was
  64). Casual and daily players are unchanged on day 0.
- An engaged player starts once the station is finished (day 5.6-11.4), so seed 7, which
  finishes it last, completes its first world on day 15.9.
- Engaged players terraform fewer worlds than daily ones: they put their credits into
  megaprojects, while the daily bot banks hundreds of millions between visits.
- Megaprojects keep their pace: terraforming raises income, which pays for more stages (casual
  seed 31337 builds 3 fewer, daily seeds up to 6 more).
- Production on day 29 is up to 24% higher, but seed 31337 ends 6-9% lower in every profile.
  Where credits run short first is chaotic and goes both ways across seeds, as in earlier
  releases.

## Pacing tests changed

- **New:** `TerraformingIsALongProjectForTheSecondWeekOn`:
  - no stage before day 3;
  - at least 2 worlds by day 30 for every profile;
  - Engaged: a world complete by day 17;
  - Casual: a stage done by day 10;
  - Daily: a world complete by day 16.
- `FacilityLevelsLastDaysNotHours`: "every level bought by day 20" no longer counts the sites
  terraforming opens (`PacingDay.NewSiteLevelsToMax`). A facility built on a site that opened on
  day 18 is not maxed by day 20, and the band is about the facility ladder the worlds came with.
- `EveryMilestoneIsReachableByAnEngagedPlayer` now covers 40 milestones.
- No other band moved.
- **Test time:** the same four 30-day games run. The new `TerraformingTests` take about 0.4 s;
  the suite took 18-19 s before this release and 19 s after it.

## Remaining concerns (v0.21.0)

- **Engaged players terraform slowly.** The bot's quarter-of-credits rule keeps megaprojects
  first; a player who prefers worlds will finish all five sooner.
- **The ladder ends.** Casual and daily players finish four or five worlds by day 29 (a colony
  limit of seven, gas giants excluded). After the last world there is nothing more to terraform.
- **The extra site re-opens the facility ladder** late in the month (a new facility from level 1),
  which is intended but makes "all facilities maxed" a moving target.

# Weekly events, v0.20.0

The spec (section 11, "Configurable event calendar") asks for one repeatable milestone event
first. The game has no server, so the events are local: the week comes from the clock the rules
are given, progress from counters the rules keep, and nothing is paid for.

## What changed (`Core/Events.cs`)

- **The calendar.** Weeks are UTC weeks from Monday 00:00 (`WeeklyEvents.WeekOf`). The four
  kinds take turns in a fixed order (Star Survey, Industrial Initiative, Scientific
  Breakthrough, Colony Development); the universe seed only picks where a world starts in the
  cycle. The HUD names next week's event.
- **What each kind counts**, as lifetime counters minus their value when the week started:

| Event | Counter | Goals (tier 1 / 2 / 3) | Floors |
|---|---|---|---|
| Star Survey | worlds surveyed (1 point), star systems opened (3), anomalies analysed (2) | 15 / 40 / 80 points | 8 / 20 / 40 |
| Industrial Initiative | alloy delivered to the station, kept or sold | 24 / 60 / 120 hours of deliveries | 1K / 4K / 15K alloy |
| Scientific Breakthrough | laboratory data, plus the data cost of every research project and analysis that finishes (new `Stats.BreakthroughData`) | 24 / 60 / 120 hours of laboratory output | 2K / 8K / 30K data |
| Colony Development | credits paid for colonies, facilities, tiers, ships, station levels, megaproject stages and jumps (new `Stats.CreditsInvested`) | 6 / 30 / 90 hours of income | 50K / 200K / 800K credits |

- **Scaling.** When a week starts for a player, `Game.MeasureRates` runs the economy for four
  hours on a copy of the state and plan, with every station delivery sold (so a full station or
  a reserve being filled does not hide what the colonies can do) and without the accrual limit.
  That gives income, alloy deliveries and laboratory data per hour. Goals and rewards are worked
  out then and stored in the event, so nothing in flight changes. They are rounded up to two
  significant figures.
- **Joining mid-week** (a new game, or an older save loading) shortens the goals to the share of
  the week left (rounded up), a seventh at least. The floors are not shortened, and neither are
  the rewards.
- **Rewards**, a few hours of the economy's own output:
  - tier 1: 1 hour of income in credits (at least 100);
  - tier 2: 2 hours of income (at least 200) and an hour of alloy deliveries (at least 10);
  - tier 3: 3 hours of income (at least 300), 4 hours of laboratory data (at least 20) and a
    commendation.
  - A full week of all three tiers is about 6 hours of income, 3-5% of a week's.
  - Alloy goes to the station; what it cannot store is sold, as with anomalies. Credits count as
    rewards, not sales. No reward moves a scored counter.
  - A commendation is a count on the Empire card. It gives no bonus.
- **Claiming.** `ClaimEventReward(week, tier)` pays a reached tier once. Last week's rewards can
  be claimed until the end of the following week. Then the settlement grants whatever is left,
  with a line in its report, so nothing is lost by being away.
- **Time.** A week's end is handled like a finished job: the settlement stops on the first tick
  at or after Monday 00:00 UTC and, in this order:
  1. grants last week's unclaimed rewards;
  2. freezes this week's progress;
  3. starts the event of the week that tick falls in.
  - Settling across a week in one piece or in many gives the same state (`EventTests`).
  - After a long absence every week end is passed in turn. Weeks with the economy idle reuse
    the last measurement, so 60 weeks settle in milliseconds.
  - A clock that goes backwards settles nothing, so nothing restarts.
- **State.** Two slots, `GameState.EventNow` and `EventLast` (an empty slot has week 0), plus five
  counters in `Stats`. A save from before v0.20.0 joins the event of the week it was last
  settled in, from that moment; the settlement then carries it to today.
- **Two milestones:** Regular (reach the first tier of 4 weekly events) and Decorated (earn 3
  commendations).
- `GameConfig.EventsEnabled = false` turns events off (the v0.19.0 rules, `PacingReport.V019Config`).

## Why these numbers

- **Production runs all week for everyone.** Since v0.16.0 a once-a-day player has 24 hours of
  accrual, so deliveries and laboratories run as long for them as for an engaged player. Goals
  in hours of output therefore separate players only by growth and by idle stretches. 120 hours
  is five days of a week: missing a day or two still reaches the third tier.
- **Colony Development and Star Survey need decisions.** The daily bot banks 350-600M credits
  late in the month (one megaproject stage a visit), so its Colony Development weeks reach the
  first or second tier while engaged and casual players reach the third. Tier 1 at 6 hours of
  income is what a daily player invests even then.
- **The floors protect the onboarding.** With floors of minutes (the first trial), a new game's
  opening event paid its first tier three minutes in. Ten research data that early moved Deep
  Storage and the Jump Drive forward, and the whole first day with them: casual seed 7 ended day
  0 with 106 facility levels left to buy instead of 151. Floors of the first hours, and no data
  in tier 1, leave the first day as it was (151 → 150).
- **Rewards stay modest.** Six hours of income a week cannot replace anything a player buys;
  megaproject stages cost 4-142M and the economy earns 1-1.6M an hour.

## The bot (`PacingSim`)

It claims every reached tier, this week's and last week's, at each check-in. It does not play
for the events: what it does anyway decides how far it gets.

## Pacing before and after

Five seeds × three profiles × 30 days. Before is v0.19.0 (`V019Config`, events off).

| | Engaged | Casual | Daily |
|---|---|---|---|
| **Weeks with all three tiers (of the 4 that end in 30 days)** | **4 of 4, every seed** | 4 of 4 (seed 31337: 3) | 3 of 4 (seeds 7 and 31337: 4) |
| Weeks with tier 1 or more | 4 of 4 | 4 of 4 | 4 of 4 |
| First hour, contracts, day-0 facility levels | unchanged | unchanged (± 2 levels) | unchanged |
| Megaproject stages by day 29 | 14-22 → 13-24 | 23-29 → 24-30 | 13-18 → 16-18 |
| Credits banked, day 29 | 7-21M → 2-18M | 59-247M → 80-296M | 348-526M → 386-593M |
| Sectors by day 29 | 17-21 → 18-21 | 10-12 → 10-11 | 6 → 6-7 |
| Station 10 | d6.0-d11.6 → d5.6-d11.4 | d3.6-d6.6 (seeds move both ways) | unchanged |
| Milestones by day 29 | 36 of 36 → 38 of 38 | 36 → 38 | 36 → 38 |

- The game starts on a Friday at 08:00 UTC, so a 64-hour opener and three whole weeks end within
  30 days. The opener's goals are the floors; a new player reaches them on the first day.
- The daily player's missing third tiers are all Colony Development weeks.
- Everything else moves by the order in which credits run short, which is chaotic and goes both
  ways across seeds, as in v0.19.0.

## Pacing tests changed

- **New:** `WeeklyEventsRewardTakingPartWithoutDemandingIt`:
  - four weeks end in 30 days, the first starting with the game, all four kinds;
  - Engaged: all three tiers in at least 3 of the 4 weeks;
  - Casual and Daily: at least tier 1 every week.
- `EveryMilestoneIsReachableByAnEngagedPlayer` now covers 38 milestones.
- No band moved. Casual seed 7 keeps 10 facility levels to buy after day 6 (the band is 10).
- **Test time:** the same four 30-day games run. The new `EventTests` take about 0.4 s; the
  suite as a whole took as long before this release as after it when timed side by side.

## Remaining concerns (v0.20.0)

- **Passive weeks are easy.** Industrial Initiative and Scientific Breakthrough reach the third
  tier for every profile, because production never stops. A goal that asked for more would
  ask players to check in more, which the spec rules out.
- **The bot does not play for events.** A player who invests or explores on purpose in a Colony
  Development or Star Survey week will do better than the daily bot.
- **A harvest-only empire** delivers no alloy, so Industrial Initiative weeks would stay at the
  floors for it; every real empire refines.
- **Coming back mid-week.** A week starts on Monday whether or not the game is open, with goals
  for the whole week. A player who returns on Thursday finds three days gone; what the colonies
  produced while they were away (up to the away limit) counts. Only a new game, or a save from
  before v0.20.0 last played earlier that week, starts with shortened goals.
- **Local time.** Weeks follow the device clock, which the player can change. The M5 backend
  should pass server time, as for everything else.

# Anomalies, v0.19.0

The v0.16.0 report left two problems this release takes on (its "Remaining concerns", below):

- **Data piles up.** An engaged player banked 5.8-8.6M data by day 29 with nothing to spend it on.
- **Dead air.** Engaged players had check-ins with nothing to do: a megaproject stage was under
  way and the next jump waited for credits.

## What changed (`Core/Anomalies.cs`)

- **Where they are.** Every star system beyond home has 0-2 anomalies, placed from the universe
  seed on their own hash stream (`AnomalyGenerator`), so nothing else the seed makes changed.
  - Home-sector systems have 1-2, so the first jumps find something. Further out a system has
    0 (20%), 1 (50%) or 2 (30%).
  - Each sits by a different world. A crystal field never sits by a gas giant.
  - Six kinds: derelict hulk, ion storm, ancient beacon, crystal field, gravitational lens and
    signal source.
- **Finding them.** A scout survey of the world an anomaly is by reveals it. Found anomalies are
  not saved; they follow from the seed and the surveys. So old saves show the anomalies near
  worlds they had already surveyed, and loading changes nothing that was generated.
- **Research vessels.** Anomaly Science (Development, 150 data, 40 alloy, 15 min, needs the Jump
  Drive and Data Lattice) allows two vessels: 3,000 cr + 60 alloy, then 40,000 cr + 300 alloy.
- **Analysis.** Sending a vessel costs data at once. It finishes through the settlement job loop,
  like a survey, so it completes while the game is closed and one long settlement equals many
  short ones. Then the player picks one result; the choice is a command, so the economy only
  changes through commands. Saved state: `GameState.Anomalies` (analysed ones, sorted by id) and
  two new counters in `Stats`.

| Sector (from home) | 1 | 2 | 4 | 7 | 10 | 13 and beyond |
|---|---|---|---|---|---|---|
| Analysis cost (data) | 800 | 1,280 | 3,277 | 13.4K | 55K | 225K |
| Analysis time | 2 h | 3 h | 5 h | 8 h | 11 h | 12 h |
| Credits result | 20K | 29K | 61K | 186K | 567K | 1.73M |
| Alloy result | 40 | 58 | 124 | 379 | 1,158 | 3,533 |

Costs grow 60% per sector, rewards 45%, both for twelve sectors (like commissions). Rewards vary
±10% per anomaly; crystals sell for 1.5x and the signal cache holds 1.5x alloy.

**The results, all shown with their numbers before the choice:**

| Kind | Results |
|---|---|
| Derelict hulk | credits / alloy / data |
| Ion storm | +25% generator output on its world, for good / data |
| Ancient beacon | data / saved coordinates |
| Crystal field | +20% ore extraction on its world, for good / 1.5x credits |
| Gravitational lens | +25% laboratory output on its world, for good / saved coordinates |
| Signal source | 1.5x alloy / data / saved coordinates |

- **Data results** return 1.5x the analysis cost. That is worth it while research still needs
  data, and never a data fountain.
- **Alloy** goes to the station; what it cannot store is sold at the market price.
- **Credits** count as rewards, not sales, so commissions that measure sales do not move.
- **World bonuses** multiply that world's traits. They apply whenever a colony is there, now or
  later. A world has at most one anomaly, so a bonus never stacks.
- **Saved coordinates** take 25% off one jump into a system of that sector, or through the gate
  out of it. They are used up by that jump.

**Three new milestones:** Field Scientist (analyse 1), Strange Skies (find 25) and Xenologist
(analyse 25).

## Why these numbers

- **Credits stay bounded.** An engaged player's income levels off at 1-1.5M an hour. Data
  production levels off at 220-330K a day, which pays for about 1.5 analyses a day at the far
  end. A credits result there is about an hour of income, so anomalies add well under a tenth to
  income. They do not trivialise megaprojects (4-50M a stage) or jumps (millions late).
- **Lump rewards grow more slowly than the cost.** Income levels off while the sectors go on. With
  the cost's 60% the twelfth sector would pay 5.6M; the reward's 45% gives 1.73M.
- **Coordinates are a quarter, not a half.** When the bot took coordinates for every beacon and
  lens in its outermost sector, cheaper jumps looked "comfortable" and it jumped more. The jumps
  took the alloy and credits its megaprojects needed: in one trial engaged seed 99 built 9 stages
  instead of 14. So coordinates take 25% off, and the bot takes them only when nothing but data is
  left.

## The bot (`PacingSim`)

- **Research.** It researches Anomaly Science last. Research runs one project at a time and most
  projects finish between check-ins, so an extra project anywhere earlier pushes every later one
  back a check-in. Placed after Data Lattice or Orbital Platforms, it moved Autonomous Operations
  from hour 15 to hour 24 and the seventh colony from hour 11 to hour 13.
- **Vessels.** It buys the first vessel at once and the second once it costs at most a quarter of
  its credits.
- **Which anomaly.** It sends an idle vessel to the furthest found anomaly its data allows. It
  keeps back the data for the next research project in its order and the next megaproject stage.
- **Which result.** A world bonus where it has a colony; alloy while its next megaproject stage
  is short of alloy; then credits, alloy, a world bonus for later, coordinates, and data last.
- `PacingBot.V016` and `PacingReport.V016Config` (no anomalies, no Anomaly Science) are the
  "before".

## Pacing before and after

Five seeds × three profiles × 30 days. Before is v0.16.0; after is v0.19.0.

| | Engaged before → after | Casual before → after | Daily before → after |
|---|---|---|---|
| **Data banked, day 29** | **5.8-8.6M → 136-410K** | 3.7-7.0M → 3.0-6.0M | 4.6-7.1M → 4.2-7.2M |
| First result chosen | - → d1.3-d1.4 | - → d4.5-d5.0 | - → d8.4-d8.5 |
| Anomalies analysed / found by day 29 | - → 121-143 / 187-220 | - → 97-102 / 119-142 | - → 44-45 / 58-70 |
| Check-ins with nothing to do (after day 1) | 1-49 of 203 → 0-40 | 0 → 0 | 0 → 0 |
| Megaproject stages by day 29 | 14-19 → 14-22 | 26-30 → 23-29 | 13-18 → 13-18 |
| Credits banked, day 29 | 3-20M → 7-21M | 37-218M → 59-247M | 412-525M → 348-526M |
| Whole research tree | 23:40-d1 00:17 → d1 00:57-01:23 | d3 00:17-00:43 → d3 13:09-13:35 | d5 12:17-12:32 → d6 10:57-11:30 |
| Autonomous Operations, sector 2 | unchanged | unchanged | unchanged |
| Station 10 | d6.0-d11.0 → d6.0-d11.6 | unchanged | d6.5 → d5.5-d6.5 |
| Sectors by day 29 | 18-22 → 17-21 | 10-11 → 10-12 | 6 → 6 |
| Milestones reached by day 29 | 33 of 33 → 36 of 36 | 33 → 36 | 32-33 → 36 |

What it shows:

- **The data pile-up is gone for engaged players.** Analyses further out cost tens to hundreds of
  thousands of data, and they use what the laboratories make. The banked data on day 29 falls to
  2-5% of before.
  - Casual players reach fewer sectors, so their analyses stay cheap: they bank 4-28% less.
  - Daily players explore six sectors and analyse about 45 anomalies; their data is barely
    touched.
- **Something to check in for.** Engaged players have analyses finishing and results to choose
  through the day. Their empty check-ins after day 1 drop (seed 99: 49 → 40 of 203; seed 2026:
  23 → 9).
- **Nothing else moved by more than noise.** The first day, Autonomous Operations and sector 2 are
  the same to the minute. The research tree finishes one check-in later, with one more project:
  an hour for engaged players, half a day for casual ones, a day for daily ones.
  - Megaproject stages, station 10 and banked credits move with the order in which credits and
    alloy run short. That order is chaotic and goes both ways across seeds.

## Pacing tests changed

- **New:** `AnomaliesGiveExplorationSomethingToDoAndUseUpData`.
  - Engaged: the first result within 48 hours, 25+ analyses by day 30, at most 2M data banked on
    day 29 (v0.16.0: 5.8M and 8.6M for these seeds), and Anomaly Science within two days.
  - Casual: the first result within 7 days. Daily: within 12.
- **Moved:** the casual credits band on day 29 is now 250M (was 150M).
  - Casual megaprojects wait on alloy, and which stage runs short is chaotic. Across five seeds,
    casual players banked 37-218M in v0.16.0 and 59-247M now.
  - Seed 7 alone moved from 58M to 159M with every anomaly action switched off, leaving only the
    extra research project. The band was one seed's draw, not the distribution.
- **Test time:** the suite still runs the same four 30-day games. It takes about 8 seconds.

## Remaining concerns (v0.19.0)

- **Daily players barely use anomalies.** They find about 70 and analyse 45 in a month, and their
  data still piles up (4-7M). Their research tree ends on day 6, so Anomaly Science comes late
  for them. A cheaper, earlier vessel for players with few check-ins would need the research
  order effect above handled first.
- **The bot never takes coordinates.** At 25% they are rarely worth a beacon's data or a lens's
  laboratory bonus to it. A player saving for a gate jump will take them; the bot's priorities
  cannot show that.
- **Anomalies are finite per sector.** An engaged player analyses about as many as they find.
  Once the edge of the map stops moving (it never does in 30 days), the sink would end.

# The late game, v0.16.0

The v0.14.0 pass left three problems open (its "Remaining concerns", below):

1. Engaged players banked 50-240M credits from week 2 with nothing to spend them on.
2. Alloy auto-sell was all-or-nothing. Saving alloy for a jump or the station meant switching
   it off, and then a full station stalled every alloy route for whole absences.
3. Autonomous Operations (24-hour accrual) finished 45 minutes into the first session, so the
   12-hour away limit never mattered.

## What changed

### Megaprojects (`Core/Megaprojects.cs`)

Six great works built at the home system, five stages each, one stage at a time across the
empire. A stage is paid at once (credits, station alloy, research data) and finishes through the
settlement job loop like a station upgrade, so settling in one piece or many gives the same
state. Each finished stage is a permanent bonus added to the research effect groups, so the
existing ceilings apply (`Game.Bonus` sums research and stages). They open at command station
level 6.

| Project | Stages 1 / 2 / 3 / 4 / 5 | Complete |
|---|---|---|
| Orbital Ring | +25% storage / +1 hauler bay / +25% storage / +1 hauler bay / +50% storage | +100% storage at colonies and the station, 2 more haulers |
| Dyson Lattice | +15% generator output each | +75% generator output |
| Deep-Space Array | +15% lab / surveys 10% faster / +15% lab / 10% faster / +15% lab | +45% laboratory output, surveys 20% faster |
| Trade Concourse | +10% market / +10% hauler capacity / +10% / +10% / +10% market | ore and alloy sell for +30%, +20% hauler capacity |
| Stellar Foundry | +15% refining / +10% extraction / +15% / +10% / +15% refining | +45% refinery throughput, +20% extraction |
| Hyperlane Beacon | jumps 10% cheaper / 10% quicker / 10% cheaper / 10% quicker / 10% cheaper | jumps cost 30% fewer credits and take 20% less time (gate jumps too) |

Every project prices its stages from the same table, so the order is the player's choice:

| Stage | 1 | 2 | 3 | 4 | 5 | Project |
|---|---|---|---|---|---|---|
| Credits | 4M | 6.4M | 10.2M | 16.4M | 26.2M | 63M |
| Alloy | 1,000 | 1,600 | 2,560 | 4,096 | 6,554 | 15,810 |
| Data | 20K | 32K | 51K | 82K | 131K | 316K |
| Time | 2 h | 3 h | 4.5 h | 6.8 h | 10.1 h | 26 h |

- **Credits and data rise with each project already complete:** +25% each, so the sixth
  project costs 2.25 times the first (142M). All six cost about 615M. Alloy does not rise.
- **Why these prices:** a built-up economy earns about 1M credits an hour, so one project is two
  to five days of income, depending on what else the player buys. Data has had no use after the
  research tree (a few days in); stages give it one.
- **Alloy fits the station:** stage 5 (6,554) fits the level 10 station without research,
  the level 6 station with Deep Storage, and the largest reserve option.
- **Bounded:** with every research project and every stage, each reduction group stays at least
  10 points under the 75% ceiling, and each bonus group far under the 300% one
  (`MegaprojectTests.EveryBonusStaysUnderItsCeilingWithAllResearchAndEveryStage`).
- **State:** `GameState.Megaprojects`, a list of {Id, Stages, EndMs} sorted by id; an entry
  appears with its first stage. Older saves load with an empty list.

### Auto-sell above a reserve

Ore and alloy deliveries to the station are now kept until the station holds the reserve and
sold beyond it. The Command tab's button cycles through the options:

- **Alloy:** sell all, 100, 500, 2,000, 5,000, 10,000, 50,000, keep all.
- **Ore:** sell all, 1,000, 5,000, 20,000, 100,000, keep all.

A reserve works as the station's storage at most. So the largest option fills the station and
sells only what no longer fits; unlike "keep all", the routes never stall.

**Old saves:** the reserve fields are new (`OreReserve`, `AlloyReserve`, default 0) and the
auto-sell switches keep their meaning. `AutoSellAlloy = true` reads as reserve 0 (sell
everything) and `false` as keep everything, exactly as before (`ReserveTests.OldSavesKeepTheirAutoSellBehaviour`).

**Exactness under the fast-forward.** `Economy.Tick` is piecewise affine: every quantity is a
min of affine terms of the state, and each min is recorded in the `ClampLog` so the fast-forward
can prove two ticks repeat and skip ahead until a recorded gap would close. A sold route with a
reserve now does:

```
moved = min(rate, source)                    (recorded, as before)
kept  = min(moved, max(0, reserve - stock))  (two more recorded clamps)
stock += kept;  credits += (moved - kept) * price
```

There is no branch on the state outside the log: the `if (Reserve > 0)` reads the plan, which
is constant between jobs. The reserve is clamped to the station's storage when the plan is
built, and a route with reserve 0 runs exactly the old code (same clamps, same results). The
route's limit (shown in the HUD, read by the bot) still comes from the haul clamp. New tests
compare the fast-forward with tick-by-tick on 1,500 random plans with reserves and check that
splitting an interval never changes the result (`ReserveTests`).

### Autonomous Operations moved deeper

| | Before | After |
|---|---|---|
| Autonomous Operations (24 h) | 80 data, 20 alloy, 5 min, needs Deep Storage | 1,200 data, 400 alloy, 90 min, needs Colonial Charter and Sector Gate |
| Long Watch (36 h) | 300 data, 100 alloy, 40 min | 1,500 data, 600 alloy, 90 min |

- **Why the time could not grow:** `ResearchTreeTests` pins every project at 90 minutes at most,
  and at least as long and as dear as its prerequisites. That rules out a longer project, and
  Long Watch has to follow.
- **Why prerequisites alone were not enough:** an engaged player finishes the whole tree on day
  1, so the latest prerequisites (Sector Gate, Colonial Charter) still left it 15 hours in.
- **Why the price stays in scale:** a sweep from 1,500 to 300K data showed that only a price of
  150K or so would push an engaged player past the first day (day 1.0-1.2), because data piles
  up with nothing to spend it on. That price would be out of scale with the rest of the tree
  (at most 800) and would look broken in the Research tab, for a gain of about 10 hours for one
  profile. Casual and daily players are held back by the prerequisites and their visits, not by
  the price: they lose the same hours to the cap either way. So the price is 1,200 data, just
  above the tree's other late projects, and the prerequisites do the work.

## Pacing before and after

Five seeds × three profiles × 30 days. "Before" is v0.15.0: its rules (`PacingReport.V015Config`)
played by the v0.15.0 bot (`PacingBot.V015`: all-or-nothing auto-sell, no megaprojects, the old
research order). It reproduces the v0.15.0 report exactly. "After" is v0.16.0 with the new bot:

- it sets the alloy reserve to the smallest option covering the next research, station level,
  jump and megaproject stage;
- from station level 8 it builds megaprojects in a fixed order (Trade Concourse, Stellar
  Foundry, Orbital Ring, Deep-Space Array, Hyperlane Beacon, Dyson Lattice);
- it saves for a stage once it is within 8 hours of income, holding jumps back as it does for
  the station;
- once the station is finished, it also buys facility levels costing up to 8 hours of income.

| | Engaged before → after | Casual before → after | Daily before → after |
|---|---|---|---|
| **Credits banked, day 14** | **67-133M → 2-13M** | 144-243M → 39-107M | 170-263M → 96-137M |
| **Credits banked, day 29** | **109-236M → 6-16M** | 421-611M → 37-218M | 400-585M → 412-525M |
| First megaproject stage | - → d1.0-d1.2 | - → d1.0-d2.0 | - → d1.5-d3.5 |
| Megaproject stages / projects done by day 29 | - → 13-19 / 2-3 | - → 24-30 / 4-6 | - → 13-18 / 2-3 |
| First project complete | - → d13.7-d19.9 | - → d6.9-d10.4 | - → d8.9-d9.9 |
| Autonomous Operations | 45 min → about 15 h | 45 min → d2.6 | 45 min → d4.5 |
| Production lost to the away limit (30 days) | 0 → 0 h | 0 → 4 h | 0-1 → 60 h |
| Production income, day 1 / 29 (per hour) | 0.6-1.0M / 0.9-1.1M → 0.8-1.1M / 1.4-1.7M | 0.3-0.6M / 1.0-1.2M → 0.3-0.6M / 1.5-1.8M | 0.3-0.6M / 0.9-1.2M → 0.2-0.3M / 1.4-1.6M |
| All 16 contracts, station 5 | unchanged (50m-1.3h, 44m-1.1h) | unchanged | unchanged |
| 7 colonies | 22-23h → 11h | d3.0 → d2.0 | d5.5-d6.5 → d3.5 |
| Sector 2 / sector 3 | d1.1-d1.2 / d1.9-d2.3 → 22-23h / d1.4-d1.6 | d3.9-d4.0 / d6.9-d8.0 → d2.9-d3.0 / d4.9-d5.5 | d7.4-d7.5 / d13.5-d16.5 → d5.5 / d9.5-d10.5 |
| Station level 10 | d3.2-d7.6 → d6.0-d9.4 | d3.6-d14.0 → d3.6-d6.6 | d4.5-d21.5 → d6.5 |
| First facility at level 10 | 22h-d3.2 → 8h-d2.0 | d6.9-d10.0 → d2.0-d3.0 | d4.5-d15.5 → d3.5-d5.5 |
| Every facility maxed | d9-d15 → d9-d11 | d16-d20 → d8-d9 | never → d19-d23 |
| Sectors by day 29 | 17-21 → 18-22 | 6-7 → 10-12 | 3-4 → 6 |
| Commissions by day 29 | 155-183 → 164-189 | 71-80 → 80-82 | 44-49 → 49-53 |
| Check-ins with nothing to do (after day 1) | 0-11 of 203 → 1-52 of 203 | 0-2 of 58 → 0 | 0 → 0 |

What it shows:

- **The pile-up is gone for engaged players:** they hold 2-16M at the end of each sampled day after day 10
  (the test allows at most 50M). Megaprojects (13-19 stages) and jumps take every credit. Casual players build four to six
  projects and end the month with a tenth to a third of what they banked before.
- **The first hour is unchanged, the rest of the first day is faster.** Contracts and station 5
  land when they did, but without alloy stalls the seventh colony comes at about 11 hours instead
  of 22 for an engaged player, and the first sector gate half a day sooner. The v0.14.0 claim
  that the first day is unchanged no longer holds past the first hour.
- **The reserve removes the alloy wall.** Casual and daily players no longer lose whole absences
  of alloy production while saving for the station or a jump. Their station 10 comes days to
  weeks earlier, every facility gets maxed (daily players never managed it), and they open
  roughly twice as many sectors. An engaged player's credits now set the pace of jumps rather
  than alloy, which is why their station 10 comes a few days later: jumps compete for it.
- **The away limit matters again.** A once-a-day player loses half of each of the first four
  days to the 12-hour limit (60 hours of production), then has 24 hours. Engaged players never
  meet it (their nights are 9 hours).
- **Income is higher late** (+40-50% by day 29) from Trade Concourse and Stellar Foundry: a
  reward for the 63M+ a project costs.

## Pacing tests changed

`PacingTests` still runs four 30-day games (about 5 seconds; the suite takes about 8).

**New tests:**

- `MegaprojectsAreTheLateGameCreditSink`:
  - Engaged: the first stage between hour 12 and day 7, at least one project complete and ten
    stages by day 30, never more than 50M banked after day 10.
  - Casual: three projects by day 30 and at most 150M banked.
  - Daily: one project by day 30.
- `TheAwayLimitMattersUntilTheSecondDay`:
  - Autonomous Operations from hour 8 (Engaged), 12 (Casual) or 20 (Daily), and by day 3, 5 or 8;
  - a daily player loses 6-120 hours to the limit.

**Bands moved**, each because alloy is now sold above a reserve (the bands had been set by alloy
stalls):

- **Casual station 10:** not before day 3 (was day 4). Seed 7 now reaches it on day 3.6.
- **Daily station 10:** not before day 5 (was day 7). It now comes on day 6.5.
- **First level-10 facility (Engaged):** not before hour 6 (was 18). It is usually a generator
  at 564K, bought at 8-14 hours now that alloy for upgrades is always at hand.
- **Check-ins with nothing to do (Engaged):** at most a third (was a quarter). Saving for 4-50M
  stages means some check-ins only find the stage under way. Seed 99 has 52 of 203. The quarter
  was met before only because credits piled up.

## Remaining concerns (v0.16.0)

- **Daily players still bank 400-500M.** One check-in a day starts at most one stage, so they
  build 13-18 stages a month. A queue, or stages that take a day and cost more, would fix it;
  both change the "one stage at a time" design.
- **Engaged players build fewer stages than casual ones** (13-19 against 24-30). Their first
  project completes on day 14-20, not two to five days after it starts, because the bot spends
  most credits on jumps (18-22 sectors) and only saves for a stage once it is within eight hours
  of income. At their income a project is still 2-5 days of credits, so a player who prefers
  wonders to sectors finishes one in that time. The bot's priorities, not the prices, set this.
- **Engaged dead air.** Up to a quarter of late check-ins of an engaged player find nothing to
  buy: a stage is under way and the next jump waits for a scout or credits. Smaller things to
  buy late (for example a scout or hauler upgrade line) would fill them.
- **Data piles up.** Data has no sink until megaprojects, so data prices in the research tree
  barely slow anyone. A later pass could rescale data across the board, after which Autonomous
  Operations could again be held back by price.
- **Faster mid-game for casual and daily players.** Without the alloy wall, station 10 and
  maxed facilities come one to two weeks earlier for them. That is the point of the reserve,
  but those ladders are now shorter than the v0.14.0 pass intended.

# Balance pass, v0.14.0

## Summary

- **The first hour plays the same.** The 16 contracts still take about an hour. No price the
  onboarding pays changed: facility levels 1-5, station levels 2-6, outposts, ships, jumps,
  research and contracts are all as before.
- **After that, the economy outran every price.** A built-up empire earns about 1M credits an
  hour by day 1-3 and then levels off. Before this pass, the finite ladders priced in credits
  ran out almost at once for a player who checks in every few hours:
  - command station 10: 10 hours to 2 days;
  - every facility at level 10: day 5-6.
- **The one endless goal broke later.** Commissions kept growing 35% a round against that flat
  income, so by day 30 each one took 50-75 hours.
- **Three prices changed**, plus one milestone target:
  - facility levels 6-10 cost 3x more per level;
  - station levels 7-10 cost 3.4x more per level;
  - commission targets stop growing after round 18;
  - the Architect milestone needs 24 facilities (was 30, more than seven colonies can hold).
- **Effect for an engaged player:**
  - station 10: day 3-8;
  - every facility maxed: day 9-15;
  - each late commission: 9-14 hours.
  - Casual and once-a-day players get the same ladders over two to three weeks or more.

## Method

### The simulator

`Tests/LongOrbit.Core.Tests/Pacing/PacingSim.cs` plays a new game through the public commands
only: `Settle`, `StartSurvey`, `ClaimMission`, `Build`, `Upgrade`, `AssignRoute`, `BuyHauler`,
`StartResearch`, `StartJump`, `UpgradeStation`, `ClaimContract`, `ClaimMilestone` and the rest.
It is deterministic for a seed: the seed picks the universe and the jitter on check-in times.
A 30-day run takes 0.1-2.5 seconds. The economy's fast-forward makes long absences cheap, so
the cost is the bot's decisions.

**When the player looks** (game starts 09:00 on day 0):

- **First session (2 hours):** a check-in every 15 seconds for 20 minutes (a new player tapping
  through the opening), then every 10 minutes.
- **After that, one of three profiles:**

| Profile | Check-ins a day | Times (±20 min) | Each check-in |
|---|---|---|---|
| Engaged | 7 | 07:30, 10:00, 12:30, 15:00, 17:30, 20:00, 22:30 | 2-5 min, acting every 2 min |
| Casual | 2 | 08:00, 22:00 (a 14-hour day gap) | same |
| Daily | 1 | 20:00 (24 hours apart) | same |

Between check-ins the game is closed: production runs only on the accrual budget.

**What the player does at each check-in**, repeated until nothing more can be done:

1. **Claims:** arrived scouts, the contract or commission, and milestones.
2. **Research:** starts the next project in a fixed sensible order (onboarding projects, cheap
   bonuses, then the long ones).
3. **Alloy:**
   - keeps enough station alloy for the next research, station level and jump, and sells the
     rest;
   - leaves auto-sell on when leaving unless it is saving for a large alloy purchase (see
     Remaining concerns).
4. **Colonies:**
   - founds one on the best surveyed world: ore-rich worlds become industry colonies, the first
     desert, frozen or ocean world a science colony, and gas giants harvest once Orbital
     Platforms is done;
   - builds each colony's template (generator, extractor, refineries / labs / harvesters) and
     buys colony tiers.
5. **Haulers:** keeps a hauler on every industry colony's alloy route (plus ore routes when ore
   piles up), buying haulers as needed.
6. **Exploration:**
   - buys scouts;
   - jumps along the shortest lane path to the current sector's exit star, then through its gate;
   - surveys every unsurveyed world.
7. **Station:** upgrades it. A station level that is at most a day of income away is saved for
   before further jumps.
8. **Upgrades:** fixes each colony's bottleneck: power first, then extraction or refining, then
   hauler capacity. It also does any upgrade costing under 5% of spare credits. Credits for a
   jump or station level within three hours of income are kept back.

**What it records:**

- an event log (contracts, commissions, milestones, research, station levels, systems, sectors,
  colonies, ships, colony tiers, the highest facility level);
- a snapshot at the end of every day (credits, income, ladder positions, commissions, capped
  offline hours, empty check-ins, what the player is saving for);
- bottleneck dumps (each colony's and route's limit) at 2 h, 6 h and days 1, 3 and 10.

**Caveat:** the bot is a tireless optimiser. The Engaged profile is an upper bound on speed.
A typical person is slower, so read Engaged as "how fast it can go" and Casual or Daily as
"what most players see".

### Running it

- **Tests:** `dotnet test Tests\LongOrbit.Core.Tests` runs the pacing tests (`PacingTests.cs`,
  about 5 s) with everything else.
- **Full report** (five seeds × three profiles × 30 days, before and after this pass, about 30 s):

  ```powershell
  $env:LONGORBIT_PACING_REPORT = "$PWD\pacing.txt"
  dotnet test Tests\LongOrbit.Core.Tests --filter PacingReport.WriteFullReport
  ```

  Since v0.16.0 "before" is v0.15.0 (`PacingReport.V015Config` played by `PacingBot.V015`); the
  v0.14.0 baseline is still `PacingReport.BaselineConfig`.
  "Before" is the old balance rebuilt from config (`PacingReport.BaselineConfig`). The one
  exception is the Architect milestone target: milestones are static, and the target does not
  affect pacing.
- **Comparing variants:** `PacingReport.Sweep` (set `LONGORBIT_PACING_SWEEP`) runs balance
  variants side by side. It is how the numbers below were chosen.

## Before: what the simulator found

Each entry is the range over five seeds (2026, 7, 12345, 99, 31337). "d3.2" means 3.2 days
after the game started; "h" and "m" are hours and minutes.

| Ladder | Engaged | Casual | Daily |
|---|---|---|---|
| All 16 contracts | 50m-1.3h | 50m-1.3h | 50m-1.3h |
| All 22 research projects | 24h-d1.0 | d3.0 | d5.5 |
| Station level 5 | 44m-1.1h | 44m-1.1h | 44m-1.1h |
| **Station level 10** | **9.8h-d2.4** | d1.6-d10.6 | d3.5-d20.5 |
| First facility at level 10 | 6.1h-13.7h | 23h-d3.0 | 11h-d4.5 |
| **Every facility maxed** | **d5-d6** | d16-d22 (one seed: never) | never |
| 7 colonies | 22-24h | d3.0-d3.6 | d5.5-d6.5 |
| Sector 2 / sector 3 | d1.1-d1.3 / d2.0-d3.6 | d3.9-d4.0 / d7.5-d10 | d7.4-d7.5 / d13.5-d15.5 |
| Commissions by day 7 / day 30 | 68-73 / 105-110 | 27-35 / 71-80 | 18-24 / 46-50 |
| **Longest of the last 8 commissions** | **53-74 h** | 14-24 h | 24 h |
| All 33 milestones | d4.2-d5.6 | d14.6-d18.6 | never (no 50 commissions) |
| Income, day 1 / 3 / 7 / 29 (per hour) | 0.6-1.0M / 0.8-1.1M / 1.0-1.2M / 0.8-1.1M | 0.3-0.6M / 0.5-0.9M / 0.6-1.1M / 0.9-1.2M | 0.4-0.6M / 0.5-0.8M / 0.6-1.0M / 0.9-1.2M |

### 1. The economy reaches its ceiling on day 1-3

Income climbs from 25-75K an hour in the first half hour to 100-250K in the second hour and
0.6-1M by day 1. It then levels off at about 1M an hour: seven colonies, every facility
maxed, every research bonus.

The climb is fast because upgrades at levels 1-5 pay for themselves in seconds to minutes. One
extractor level is about 0.35 ore a second before bonuses, worth roughly 27K credits an hour
once refined and sold, and costs 140-520 credits.

The top levels add surprisingly little. Levels 6-10 are only about 40% of a colony's final
output; most of the ceiling comes from the number of colonies, research bonuses and levels 1-5.
In the sweeps, making level 10 51 times dearer (an extra 2.2x a level from level 6) barely
moved the income curve; the 243x finally chosen slows only the last stretch. So the ceiling
cannot be lowered without touching the onboarding. Instead, the long-term prices have to be set
against it.

### 2. The finite ladders were gone in a day or two

Against 1M an hour, almost every long-term price was small:

- **Station:** level 10 cost 165K, under ten minutes of income. On the days the bot reached
  level 9 but not 10, it had 6-25M banked; what held it back was saving the 1,735 alloy (see
  Remaining concerns), not credits.
- **Facilities:** a level-10 refinery cost 19K.
- **Credits pile up:** an engaged player ended day 0 with 6M unspent and day 7 with 150M, with
  nothing left to buy but jumps.

The station is meant to be the long-term goal: the existing test is called "upgrade costs
rise to a long-term goal".

### 3. Commissions outgrew income

Each kind's target grows 35% a round, every four commissions, without limit. Income stops
growing, so each round takes 35% longer than the last.

- **Early:** the first rounds finish within the same check-in (0-0.2 h), and an engaged player
  claims 15-18 commissions on day 0.
- **Late:** by day 25-30 an ore commission takes 50-75 hours.

Measured rates at a full economy (day 14): about 45K alloy delivered, 100K ore extracted,
10-13K data and 1M credits an hour. The ore commission is the slowest kind, about seven times
an alloy one.

### 4. Offline caps never bind

Autonomous Operations (24-hour accrual) is the eleventh project in the bot's order. It
finishes about 45 minutes into the first session.

- **Effect:** no run lost more than 25 minutes of production to the cap in any day.
  That includes the once-a-day player, whose 24-hour gaps match the 24-hour cap.
- **Coming back:** every return is fully rewarded. For an engaged player that is 2.5 hours of
  production, about 2.5M credits at the ceiling.
- **The 12-hour base cap** only matters in the first hour.
- **Long Watch (36 h)** only helps a player who skips a day.

This is generous rather than broken. See Remaining concerns.

### 5. One milestone could not be reached normally

Architect asked for 30 facilities built. Seven colonies of four sites hold 28 (29 with an ocean
world). The bot reached 32 of 33 milestones in every run. Before the fix, Architect needed an
ocean world or demolishing and rebuilding.

### 6. What was fine

- **Opening:**
  - first discovery at about 30 seconds;
  - contracts 1-8 within 5 minutes;
  - second colony at 3 minutes;
  - all 16 contracts in 40-80 minutes;
  - first commission in the first session.
- **Sectors** slow down quadratically: about 18-20 sectors in 30 days for Engaged, 6 for
  Casual, 4 for Daily. Jump and gate prices keep the endless map paced, and the late pace is
  set as much by scout flight time and alloy as by credits.
- **Gas Harvester income** (3 credits a second at level 1, about 21 at level 10 with bonuses) is
  in line with an industry colony at the same level, without needing a hauler.

## The changes

All are in `GameConfig` (`Definitions.cs`) except the milestone target (`Milestones.cs`).
`RulesVersion` is 8. Saves need nothing new: no state changed, and an old save simply sees the
new prices for its next purchase.

### 1. Facility levels 6-10 cost 3x more per level (new `UpgradeSteepFromLevel = 5`, `UpgradeSteepGrowthPermille = 3000`)

`GameConfig.CostCredits` now grows a facility's price by its own factor per level as before,
and from level 6 also by 3x a level: ×3, ×9, ×27, ×81 and ×243 at levels 6-10.

| Facility | L5 (unchanged) | L6 | L7 | L8 | L9 | L10 |
|---|---|---|---|---|---|---|
| Generator | 305 | 458 → 1,374 | 687 → 6,183 | 1,031 → 27,837 | 1,547 → 125,307 | 2,321 → 564,003 |
| Extractor | 523 | 811 → 2,433 | 1,258 → 11,322 | 1,950 → 52,650 | 3,023 → 244,863 | 4,686 → 1,138,698 |
| Refinery | 1,837 | 2,940 → 8,820 | 4,704 → 42,336 | 7,527 → 203,229 | 12,044 → 975,564 | 19,271 → 4,682,853 |
| Laboratory | 1,445 | 2,312 → 6,936 | 3,700 → 33,300 | 5,920 → 159,840 | 9,472 → 767,232 | 15,156 → 3,682,908 |
| Depot | 608 | 912 → 2,736 | 1,368 → 12,312 | 2,052 → 55,404 | 3,078 → 249,318 | 4,617 → 1,121,931 |
| Gas Harvester | 2,951 | 4,722 → 14,166 | 7,556 → 68,004 | 12,090 → 326,430 | 19,344 → 1,566,864 | 30,951 → 7,521,093 |

**Why:** output grows linearly (+35-50% of level 1 per level) while costs grew only 1.5-1.6x.
Level 10 repaid itself in under an hour, so every facility was maxed by day 5-6 and the
Pinnacle and Overhaul milestones came on day 0.

- **Payback now:** level 6 still repays within hours, level 10 in about a day at full income.
- **The ladder:** fully maxing the empire takes the second week for an engaged player and three
  weeks or more for casual and daily players.
- **Onboarding:** nothing at level 5 or below changed, so it is untouched. Alloy costs and build
  times are also unchanged.

**Values swept:** 1.8, 2.2, 2.5, 2.7, 2.8, 3.0 and 3.2, from levels 4 and 5.

- 2.2 and below changed nothing visible.
- 2.8-3.2 all gave a one-to-two-week ladder.
- 3.0 is the round choice.

### 2. Station levels 7-10 cost 3.4x more per level (new `StationSteepFromLevel = 6`, `StationSteepGrowthPermille = 3400`)

Levels 2-6 keep the 1.8x growth (`StationCreditGrowthPermille` is unchanged). From level 7
the price grows by a further 3.4x a level.

| Level | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 |
|---|---|---|---|---|---|---|---|---|---|
| Before | 1,500 | 2,700 | 4,860 | 8,748 | 15,747 | 28,345 | 51,021 | 91,838 | 165,309 |
| After | 1,500 | 2,700 | 4,860 | 8,748 | 15,747 | 96,373 | 589,805 | 3,609,610 | 22,090,861 |

**Why:** the station is the game's stated long-term goal, but level 10 cost under ten minutes
of a built-up economy and was reached on the first evening (Engaged) or within days. Now:

- **Levels 2-6** are still first-session purchases: Harbourmaster (level 5) still comes at
  45-65 minutes.
- **Level 10 (Citadel)** costs about 22 hours of full income.

Alloy prices, upgrade times and every station bonus are unchanged; alloy still fits the storage
of the level before.

**Values swept:**

- **A uniform 3.0, 3.3 or 3.5 a level** from level 3 also worked for level 10, but it raised
  the prices of levels 3-5, which the first session buys, by up to seven times.
- **Steepening only from level 7:** 3.0 (13.4M) let one engaged seed reach level 10 on day 2;
  3.8 (34.5M) pushed it to day 15-22 and left facilities unmaxed at day 30, because the player
  put jumps first.

**How the date depends on the bot:** level 10 lands on day 3-8 for Engaged partly because 22M
is just inside the bot's rule of saving for the station when it is at most a day of income away;
a 34M station falls outside that rule. For Casual and Daily players the date barely moved
between 3.0 and 3.8: saving 1,735 alloy under all-or-nothing auto-sell sets it, not credits.

### 3. Commission targets stop growing after round 18 (`CommissionMaxSteps` 60 → 18)

The cap already existed as an overflow guard at 60 rounds, which nobody reaches. At 18 rounds
(about 70 commissions, around day 7 for an engaged player), targets settle at about 220 times
the first one:

| Kind | Target at the cap |
|---|---|
| Alloy | 33K |
| Ore | 555K |
| Credits | 1.3M |
| Data | 33K |

At a full economy that is roughly 1, 6, 1.5 and 3 hours of production. Claims only happen at
check-ins, so an engaged player sees 2-14 hours per commission. Rewards grow until the same
round and then stay fixed: 135K credits for an alloy commission.

**Why:** income stops growing on day 1-3, so any target that grows exponentially for ever
eventually takes days. Capping the growth turns commissions into a steady stream: about one
per check-in for Casual and Daily players and four to six a day for Engaged, through the whole
month.

**Alternatives considered:**

- *Slower growth* (1.2-1.25) only postpones the problem.
- *Sizing each commission from the player's current rates* is the principled fix, but needs new
  saved state.

**Not changed:** growth per round (1.35) and the round-0 targets, so the first commissions play
as before.

**Titles keep counting:** the round still numbers the title ("Alloy Shipment XXVI"); only the
growth stops. Previously the round itself was capped, which would have left every later
commission called "... XIX".

### 4. Architect needs 24 facilities (was 30)

Six colonies of four sites: reachable with the base colony limit and tier 2, without
demolishing anything.

### Tests edited

**`StationTests.UpgradeCostsAndTimesRiseToALongTermGoal`:** the expected credit prices for
levels 7-10 are the new ones above.

- **Unchanged in that test:** its alloy and time rows and its other assertions (level 10 takes
  about two hours; each level's alloy fits the storage before it).
- **Why the edit:** this test exists to pin the station prices, which change 2 deliberately.

**Not edited:**

- golden generator tests;
- save-compatibility tests;
- `ScriptedPlayerCompletesTheWholeLoop`.

The scripted player now finishes its 16 contracts in 41 minutes instead of 65. Contracts 1-9
land at the same times.

The facility change alone accounts for the difference: with only that change undone the run
takes 65 minutes again. The scripted player upgrades its first generator whenever it can
afford to. Generator levels 6+ now cost more, so it buys fewer of them and has the credits for
the Charted Space jumps sooner.

**New:** `BalanceTests.cs` checks four things:

- facility prices at levels 1-5 are unchanged and triple at each level after;
- station levels 2-6 keep their prices;
- commission targets level off at the cap while their titles keep counting ("Alloy Shipment
  XXVI");
- Architect fits six four-site colonies.

## After

Same five seeds, same bot:

| Ladder | Engaged | Casual | Daily |
|---|---|---|---|
| All 16 contracts | 50m-1.3h | 50m-1.3h | 50m-1.3h |
| All 22 research projects | 24h-d1.0 | d3.0 | d5.5 |
| Station level 5 | 44m-1.1h | 44m-1.1h | 44m-1.1h |
| **Station level 10** | **d3.2-d7.6** | d3.6-d14.0 | d4.5-d21.5 |
| First facility at level 10 | 22h-d3.2 | d6.9-d10.0 | d4.5-d15.5 |
| **Every facility maxed** | **d9-d15** | d16-d20 | not within 30 days |
| 7 colonies | 22-23h | d3.0 | d5.5-d6.5 |
| Sector 2 / sector 3 | d1.1-d1.2 / d1.9-d2.3 | d3.9-d4.0 / d6.9-d8.0 | d7.4-d7.5 / d13.5-d16.5 |
| Commissions by day 7 / day 30 | 67-73 / **155-183** | 25-34 / 71-80 | 17-23 / 44-49 |
| **Longest of the last 8 commissions** | **9-14 h** | 14 h | 24 h |
| All 33 milestones | d5.0-d7.9 | d14.6-d19.0 | never (no 50 commissions) |
| Income, day 1 / 3 / 7 / 29 (per hour) | 0.6-1.0M / 0.8-1.2M / 1.0-1.2M / 0.9-1.1M | 0.3-0.6M / 0.5-0.9M / 0.5-1.0M / 1.0-1.2M | 0.3-0.6M / 0.4-0.8M / 0.6-0.9M / 0.9-1.2M |

The first day is unchanged where it should be: contracts, station 5, research, colonies and
sector 2 all land when they did. What moved is the second week onwards.

- **Engaged:** the station and facility ladders now run into the second week, and commissions
  keep a steady 4-6 a day to the end of the month instead of slowing to one every two to three
  days.
- **Casual and Daily:** they claim at most one commission per visit, and their commissions were
  already shorter than the time between visits, so those counts barely move.
- **Daily station 10:** day 4.5 is one fast seed; the others land on day 14-21.

### One engaged player, day by day (seed 2026)

| Day | Station before / after | Facility levels still to buy, before / after | Commissions before / after | Credits banked before / after | Production income/h before / after |
|---|---|---|---|---|---|
| 0 | 9 / 8 | 38 / 93 | 17 / 13 | 6.2M / 4.0M | 286K / 211K |
| 1 | 9 / 9 | 18 / 53 | 26 / 25 | 25M / 12M | 836K / 703K |
| 3 | 10 / 9 | 2 / 12 | 43 / 41 | 68M / 1.2M | 1.03M / 1.03M |
| 7 | 10 / 9 | 0 / 6 | 69 / 68 | 153M / 7.1M | 1.07M / 1.04M |
| 10 | 10 / 10 | 0 / 5 | 82 / 81 | 205M / 41M | 1.06M / 1.10M |
| 14 | 10 / 10 | 0 / 2 | 92 / 99 | 269M / 67M | 1.06M / 1.06M |
| 21 | 10 / 10 | 0 / 0 | 101 / 129 | 336M / 108M | 1.01M / 1.04M |
| 29 | 10 / 10 | 0 / 0 | 108 / 166 | 365M / 109M | 1.10M / 1.06M |

Commission durations for this seed, last round before → after:

- before: alloy 9.6 h, ore 70 h, credits 19 h, data 28.5 h;
- after: alloy 1.8-2.7 h, ore 5-14 h, credits 2-3 h, data 3-12 h.

## Pacing tests

`Tests/LongOrbit.Core.Tests/Pacing/PacingTests.cs` runs four 30-day games once and shares them:

- Engaged, seeds 2026 and 99;
- Casual, seed 7;
- Daily, seed 2026.

The suite takes about 5 seconds. Bands come from all five seeds, with margin:

| Test | Band |
|---|---|
| First discovery and contract | First Light within 1 minute, Foothold within 2, a second colony within 15 minutes, at least 5 contracts in the first 15 minutes |
| All 16 contracts | within 3 hours; first commission on day 0 |
| Station | level ≤ 9 at the end of day 1, ≥ 5 by day 14, 10 by day 30. Engaged reaches level 10 between day 2 and day 21, Casual not before day 4, Daily not before day 7 |
| Facilities | Engaged has ≥ 10 levels left to buy after day 2, everything maxed by day 21, and no level 10 before hour 18. Casual has ≥ 10 levels left after day 6 |
| Research and colonies | all 22 projects within a week (10 days for Daily) but not in the first 12 hours; 5 colonies within 3 hours |
| Commissions | Engaged: ≥ 30 by day 7, ≥ 40 more in the second half of the month, each of the last 8 at most 18 hours. Casual ≥ 15 by day 7; Daily ≥ 30 by day 30 |
| Sectors | Engaged: sector 2 by day 4, sector 3 by day 10, ≥ 6 sectors by day 30. Casual: sector 2 by day 10. Daily: sector 2 by day 14 |
| No dead air | Engaged and Casual: no 24-hour window after day 1 without a meaningful event (anything but a plain facility upgrade). Engaged: at most a quarter of check-ins find nothing to do |
| Milestones | Engaged reaches all 33, but not within 3 days |
| Determinism | a 3-day rerun logs the same events at the same times |

Run against the old balance, three of these tests fail, one for each change:

- `TheStationIsALongTermGoal`;
- `FacilityLevelsLastDaysNotHours`;
- `CommissionsKeepComingWithoutOutgrowingIncome`.

## Remaining concerns

### Credits pile up late (addressed in v0.16.0: megaprojects)

An engaged player banks 50-100M from week 2. Once the station and facilities are done, jumps
are the only credit sink, and their pace is set by scout flight time and alloy as much as by
credits. A late-game sink is needed if credits should keep meaning something:

- an eighth or ninth colony;
- colony tier 4;
- a credit price on research;
- more station levels.

### Auto-sell is all-or-nothing (addressed in v0.16.0: sell above a reserve)

With alloy auto-sell on, nothing reaches station storage. With it off, the station fills in
minutes at mid-game rates and every alloy route stalls.

Saving alloy therefore costs whole absences of production. A once-a-day player loses about a
day of alloy income whenever they save for a big purchase: station 9-10 (1,084 and 1,735 alloy),
or a late jump (20 alloy per open system, 3x through a gate: 3,000 alloy at 150 systems). The
bot accepts that stall only for large needs; real players will notice it.

**Suggestion:** auto-sell above a reserve the player sets. This is a Core and HUD change, so it
was not made here.

### Offline caps are generous (addressed in v0.16.0: Autonomous Operations moved deeper)

Autonomous Operations (24 h) is cheap and early, so the 12-hour base cap is felt only in the
first hour, and a player returning once a day loses nothing.

That matches the spec ("no hard pressure to log in every few hours"). If the caps are meant to
be felt, the option is to move Autonomous Operations deeper in the Development branch.

### Research is a first-days ladder

All 22 projects are done on day 1 (Engaged), day 3 (Casual) or day 5 (Daily). Their durations
are pinned at 90 minutes or less by a design test, and the spec does not ask research to last
weeks, so they were left alone. Sector Gate is what holds sector 2 back to day 1.

### Early commissions are trivial

Rounds 0-6 finish within the check-in that starts them, because the round-0 targets (150 alloy,
2,500 ore) were set for a much smaller economy. An engaged player claims about 15 on day 0.

This is harmless: it is a burst of rewards right after the contracts. It could be tidied by
raising the round-0 targets, which a SpecialisationTests check pins.

### The kinds are uneven

At the cap an ore commission takes 4-6 times as long as an alloy one, and a data commission
depends on how far the science colony was upgraded. Lowering the ore base, or measuring
delivered ore rather than extracted ore, would even them out.

### Milestone rewards stop mattering

Late milestone rewards are fixed: Tycoon pays 200K for earning 100M. Against 1M an hour they
are symbolic. That is harmless, but they could scale with the tier if they should matter.

### The bot is one player

It never demolishes, never re-focuses a colony and settles greedily. It also values jumps and
the station by fixed rules.

Real players will be slower in the first days. They may also prefer the station over jumps,
or the reverse. The Casual and Daily profiles bracket this, but a playtest should confirm two
things:

- the first-evening experience (station 5 and facility levels 6-7 within the first session);
- that saving almost a day of income for station 10 feels like a goal rather than a wall.
