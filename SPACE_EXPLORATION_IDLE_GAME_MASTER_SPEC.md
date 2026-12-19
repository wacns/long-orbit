# Project Frontier — Space Exploration & Civilization Idle Game
**Master game design, technical requirements and implementation brief**  
Version: 0.1.0 | Baseline: 2026-12-19 | Status: proposed concept specification for owner review  
Working title: Project Frontier (internal codename only; not a cleared commercial name)

## 1. Executive summary

Create a portrait-first mobile idle/incremental exploration and empire-management game. Start with a single scout ship and a small space station. Discover unknown star systems, establish outposts, develop planets into specialized colonies, connect them through logistics routes, research technology, and eventually extend a persistent civilization across galaxies. The game keeps producing resources and completing scheduled missions while the application is closed. Discovery introduces strategic choices rather than merely replacing one planet image with another.

**Visual direction: stylized cartoon low-poly 3D.** Real 3D planets, ships, space stations, orbital movement and miniature planetary installations, with attractive simplified geometry, sculpted silhouettes, colorful materials, soft light and polished effects. Not a flat 2D game, not photorealistic, and not a free-roaming open world. The target is the charm of a miniature science-fiction universe viewed through an interactive orbital/isometric camera.

**Commercial direction:** Free-to-play with strong paid acceleration and a meaningful free route; recurring VIP, speedups, cards, event passes and development packs inspired by live-service strategy products. No assumed revenue, guaranteed uniqueness or guaranteed free operation.

**Engineering direction:** Lightweight, data-driven game logic; server-authoritative purchases, valuable progression, economy and rankings. Visual 3D simulation runs on the device. Compare hybrid versus always-online interactions; genuine app-closed progression in either model. No expensive continuous global simulation.

## 2. Decision baseline

| ID | Requirement | Status |
|---|---|---|
| F-01 | Mobile iOS and Android eventually; portrait orientation | Confirmed earlier |
| F-02 | Explore planets and universe with endless expansion and long-term IAP/progression | Current requested direction |
| F-03 | True stylized 3D; no 2D-only visual direction, no photorealism | Current requirement |
| F-04 | Strong paid progression, meaningful free progression | Confirmed earlier |
| F-05 | Server-side verification and fulfillment; extensive anti-cheat | Confirmed earlier |
| F-06 | Solo software developer plus AI; small polished MVP followed by expansion | Confirmed earlier |
| F-07 | Cash budget below USD 100; target zero-cost development and hosting where possible | Latest confirmed budget |
| F-08 | Continuous progression, flexible sessions, recurring content | Confirmed earlier |
| F-09 | English and Arabic, primarily teens and adults globally | Confirmed earlier |
| F-10 | Reusable software platform for future products | Confirmed earlier |
| F-11 | Isometric pan/zoom; Unity C#; ASP.NET Core/MySQL/Redis | Earlier preferences; reassess implementation details against 3D, hosting and budget |
| F-12 | Leaderboards before multiplayer | Earlier preference; only verified competition may ship |
| F-13 | Offline gameplay model | Open: recommend connected authoritative actions with offline viewing/accrual; true disconnected gameplay is a separate option |
| F-14 | Ads | Undecided; test optional rewarded ads versus IAP only |
| F-15 | Theme details, game title, exact content, prices, formulas, engine minor release, hosting, launch order | Proposed/open; owner approval required |

Every section below is a design proposal unless identified as a confirmed requirement. Do not treat scope numbers or economic values as production-balanced. The previous theme-neutral research framework remains useful for evaluation, but this document specializes it for the requested direction. The earlier tower-defense concept is not the implementation baseline.

## 3. Product pillars and differentiation

1. **Discover:** journey to unexplored systems, analyze planets, choose destinations and uncover meaningful opportunities.
2. **Build:** establish orbital stations and planetary installations; develop worlds and watch an empire visibly grow.
3. **Connect:** specialize colonies and transport their output; optimize a network rather than upgrading identical isolated planets.
4. **Advance:** progress across technologies, fleets, industry and civilization milestones without mandatory resets.
5. **Return:** earn while absent, collect completed discoveries, choose your next objective and continue at your own pace.

### Reference landscape and originality

Public listings already advertise overlapping mechanics: Idle Planet Miner includes mining, crafting, research, managers, planet development and tournaments; TerraGenesis includes terraforming, settlements and generated worlds. Therefore a space setting, procedural worlds, or mining alone is not novel. Assembly Line 2 is a useful automation reference; Kingshot is an inspiration for scheduled development and recurring paid benefits, not a template to clone.

| Reference | Research purpose | Direction for differentiation |
|---|---|---|
| Idle Planet Miner | Mining/production, managers, progression and tournaments | Persistent colonies, logistics route planning, exploration choices and civilization milestones rather than relying predominantly on mining |
| TerraGenesis | Planet building, environmental changes and varied planets | More accessible stylized 3D dioramas, economic network, shorter management sessions; simplified fictional environmental model |
| Assembly Line 2 | Optimization and automated production | Interplanetary supply chains with distinct specialization |
| Kingshot | VIP, speedups, development events and recurring purchases | Same commercial principles, a distinct exploration-management experience without real-time warfare |
| Idle Lumber Empire / Idle Miner Tycoon | Visible automated processes and upgrade satisfaction | Real 3D ships, production sites and cargo flows tied to clear economic bottlenecks |
| The Tower | Low-friction incremental progression and longevity | True app-closed accumulation, permanent worlds, tangible exploration; benchmark player value, not combat |

Originality and commercial success must be tested. Use original artwork, interface, names, rules, content and code. Do not copy existing game assets or exact presentation.

## 4. Player fantasy and core loop

The player acts as founder and commander of a scientific-industrial exploration organization. Start with a small orbital base and a single scout. Their mission is to discover new worlds, connect remote colonies and develop a thriving interstellar civilization.

```text
Scan unknown system → choose expedition → launch ship
→ discover planets/anomalies → choose settlement or extraction strategy
→ establish outpost → construct production and logistics
→ generate and transport resources → complete contracts
→ upgrade HQ/fleet/research → unlock further travel range → repeat
```

### Why exploration matters

Each discovered world has a distinctive identity and at least one meaningful trade-off: available deposits, energy, habitability, environmental conditions, connectivity or research potential. A mineral-rich but isolated world might be valuable only after cargo upgrades; a low-output habitable world might grow rapidly or improve network stability. Players choose how planets contribute, rather than simply purchasing the next object in a linear list.

The key differentiator to validate is **persistent colony specialization plus interplanetary logistics driven by discoveries**. If that system is not enjoyable and understandable, no amount of procedural content or IAP can compensate.

### Session structure

- First 30 seconds: see the station and ship, launch a short scout mission.
- First 5 minutes: discover a world, unlock an outpost, build first extractor and observe cargo delivery.
- First session (~10–15 minutes proposed): complete a contract, improve capacity, choose a second destination.
- Typical return (2–5 minutes): collect accumulated production, check mission/research results, fix a bottleneck and schedule new tasks.
- Longer optional sessions: inspect discovered worlds, specialize colonies, configure routes, plan technology or complete challenges.
- No requirement to keep the display on while resources accrue; no hard pressure to log in every few hours.

## 5. Universe model and endless exploration

### Hierarchy

```text
Universe
  Galaxy / expansion region
    Sector (bounded navigable cluster)
      Star system
        Star
        Planet / moon / asteroid belt / anomaly
          Colony
            Facility slots, storage, population, routes
```

A player's starting galaxy is a private persistent exploration space. Ranked event sectors are separate server-generated challenges. Real-time shared ownership, hostile territory and alliance maps are deliberately excluded initially. In the future, shared cooperative regions can be added without changing private colony ownership.

### Procedural generation requirements

- Generate systems lazily when a scan or discovery is performed. Do not populate an infinite database or instantiate every object.
- Each system has a unique stable coordinate-based ID within the player's universe. Derive generation inputs using a versioned deterministic algorithm. Server-owned generation determines economically relevant world attributes and reward tiers. Use a separate public visual seed for terrain colors, clouds and decorative placement.
- Maintain a bounded frontier of accessible targets per scan, connected by travel unlock requirements; reserve at least one affordable viable path and prevent unreachable world progression.
- Generate from authored templates (star types, system layouts, planet biomes, deposits, modifiers and encounter categories). Validate invariants: bounded orbit radius, no overlapping clickable destinations, at least one feasible early resource source, valid tech tier, valid reward budget and route.
- Discovery is permanent. Persist the resolved economically relevant fields and generation/rules version once revealed, or retain a reproducible immutable definition with migrations. Updating generation must not silently change a player's existing world or rewards.
- Store only discovered systems/colonies and necessary summaries; paginate maps, archive inactive records when safe, cap active production/route slots for bounded calculation, and aggregate mature regions later.
- Progress never depends on a rare randomized roll. Guarantee key research prerequisites via authored paths; rare finds provide optional advantages.
- New galaxies use curated rule-set and content releases. Procedural combinations provide breadth, but distinct mechanics, stories and technology updates still require authored content.
- "Endless" means effectively expandable relative to expected player lifetime, with no fixed campaign end; not literally infinite storage, performance, handcrafted content or numeric values.

### Planet types (proposed starter set)

| Type | Advantage | Trade-off | Production specialty |
|---|---|---|---|
| Rocky | Accessible minerals | Low initial population support | Mining |
| Ocean | Food and habitable areas | Limited easy industrial sites | Life support / biology |
| Frozen | Water and ice | High energy requirement | Water and research |
| Desert | Strong solar availability | Water constraint | Energy/industry |
| Volcanic | Heat/mineral abundance | Environmental protection demand | Advanced materials |
| Gas giant | Atmospheric compounds | Orbital installations only | Gas harvesting |
| Artificial/ancient world (later) | Research opportunities | Advanced access requirements | Artifacts |

Star systems can contain 2–5 selectable bodies initially. Start with three distinct playable planets across two nearby systems; generation then expands the map in a constrained, tested manner.

### Exploration progression

| Era | New capability | Example gate |
|---|---|---|
| 1. Orbital | Home station, nearby asteroid, single scout | HQ tutorial |
| 2. Local system | Nearby planets, colony site construction | Basic propulsion |
| 3. Interstellar | Jump to a neighboring system | Jump research and fuel capacity |
| 4. Sector network | Specialized colonies, advanced cargo routes | Logistics milestone |
| 5. Galactic | Multiple sectors and mega-industry | Advanced fleet and technology |
| 6. Intergalactic | New galaxies with distinct rules | Major civilization projects |
| 7. Exotic frontiers (future) | Unusual physics / dimensional exploration | Authored expansion |

Avoid forced prestige resets; old regions retain some useful output, perhaps aggregated into regional contributions rather than requiring management of thousands of sites.

## 6. Exploration, fleets and missions

### Ship categories

| Role | Primary purpose | Upgrade dimensions |
|---|---|---|
| Scout | Survey, scan, identify worlds | Sensor range, expedition speed, efficiency |
| Colony ship | Establish valid settlements | Capacity, colonization efficiency |
| Hauler | Transport cargo across routes | Capacity, round-trip speed, efficiency |
| Research vessel (later) | Analyze anomalies | Research yield and specialization |
| Constructor (later) | Build advanced infrastructure | Build capacity and efficiency |
| Escort (later) | Fictional hazard mitigation | Durability and support |

MVP ships use 3–4 reusable hulls with modular components, color variants and visual tier changes. No active steering or manual combat required. Travel is represented by animated ships and server-controlled scheduled jobs, not real-time networked physics.

### Mission lifecycle

Available → reserved/queued → traveling → arrived → resolving → completed → claimed (or returned/canceled according to policy). Each mission has unique ID, eligible ship, destination, prerequisites, fuel cost, start/finish timestamps, rules version and deterministic outcome/reward computed by server. Ships cannot be assigned simultaneously to incompatible jobs. Cancellation has clear disclosed refund rules. Mission results must remain claimable after the app closes or connection drops.

For exploration missions, show a choice after arrival (e.g., establish an outpost, conduct research, extract accessible ore, or save coordinates). Costs and likely benefits are visible. The result may include discoveries but not paid random rewards. Long missions complete while absent; late claims do not duplicate or erase legitimate rewards.

## 7. Colonization and management

### Colony tiers
Unsurveyed → surveyed → outpost → settlement → colony → developed world → specialized hub. A world may have a selectable development focus. Switching focus should be possible via bounded costs or cooldowns; avoid permanent traps for new players.

### Starter facility types

| Facility | Inputs | Outputs / purpose |
|---|---|---|
| Habitat | Power and supplies | Population/support capacity |
| Generator | Build cost; optional operating fuel | Energy capacity |
| Extractor | Available deposit, energy | Ore |
| Refinery | Ore, energy | Alloy |
| Laboratory | Energy, alloy or credits | Research output |
| Cargo terminal | Build materials, power | Throughput/storage and route access |
| Command center | Credits, alloys, prerequisites | Upgrades and facility slot unlocks |

Use predefined site sockets, not unrestricted city grid construction. Players can rotate a real 3D globe and tap a site; a miniature 3D diorama shows facilities, vehicles, cargo and upgrade changes. Global planet conditions can initially be simplified to habitability and power. Full ecosystem simulation, populations with individual needs and free-build cities are later possibilities, not MVP commitments.

### Terraforming (phased)

Initially, colony environment efficiency is a single bounded percentage driven by technology/infrastructure. Later introduce a few understandable attributes (atmosphere, water, temperature and ecosystems) with visible effects on operations. Do not implement simulation-grade planetary physics. Never destroy all a player's progress due to a hidden environmental interaction. Advanced terraforming can unlock new productive sites and visual changes; it is optional specialization, not mandatory micro-management on every planet.

### Civilization progression

Population and prosperity are aggregate values. Infrastructure, logistics and technology determine development level. Civilizations contribute unlocks and contract opportunities rather than requiring individual NPC simulation. Later civilization wonders or megaprojects can give permanent, bounded empire-wide benefits and visible 3D landmarks.

## 8. Production, trade and logistics

The player should be able to identify the current bottleneck in simple language: insufficient ore, power, factory capacity, storage or hauling. Upgrade decisions must produce visible effects.

### Example chain

```text
Rocky world: extract ore
   ↓ hauler route
Industrial world: process ore into alloy
   ↓ hauler route
Home station: use alloy for ship and research upgrades
   ↓
Unlock new destinations and improve supply capacity
```

### Illustrative economy calculation

Use deterministic integer or fixed-point units on the backend. Example single input chain only:
- Extractor output = 60 ore/min.
- Hauler capacity = 400 ore per round trip, 10 min per trip → average 40 ore/min.
- Refinery capacity = 50 ore/min, recipe 2 ore → 1 alloy.
- Sustainable steady-state output = min(60, 40, 50) / 2 = 20 alloy/min.
- Upgrading extractor to 80 alone does not improve output. Upgrading route to 60 raises the bottleneck to refinery 50, yielding 25 alloy/min.

This average-rate equation is an approximation for the UI, not complete transient inventory simulation. For the initial economy, model routes as rate-limited transfers processed by an explicitly ordered bounded time-step or event-driven batching method. Handle buffer fill/empty boundaries, recipe ratios, power limits, allocation and competing routes. Do not create resources from circular routes. Avoid modeling individual boxes, ship positions or physical collisions on the server.

### Formulas for initial balancing (illustrations only)

```text
upgrade_cost(level) = round_up(base_cost * growth_factor^(level - 1))
base_output(level) = base_rate * [1 + output_growth * (level - 1)]
effective_machine_capacity = machine_capacity * approved_efficiency_modifier
effective_output = min(effective_machine_capacity, available_input_rate, storage_or_output_limit)
route_capacity_per_min = cargo_capacity * route_efficiency / round_trip_minutes
job_end = start_utc + duration_after_start-time bonuses
offline_elapsed = max(0, min(server_now - last_settled, accrued_time_cap))
```

Use exact, bounded arithmetic and checked overflow; use fixed-point plus big-integer values or tier-based bounded progression if the tested scale demands it. Avoid floats for balances. Keep cost, production, thresholds and modifiers configuration-versioned. Define additive/multiplicative stacking groups and ceilings; no unlimited multiplicative bonuses that trivialize all content. Research speed at start may be snapshotted; explicit speedups change scheduled finish time only by valid remaining duration. Resource accumulation continues according to relevant timeline boundaries rather than blindly multiplying current production by total offline duration.

### Offline settlement

- Server persists balances, production configurations, active job states, storage and last_settled_utc.
- At each authoritative command/read requiring settlement, advance the bounded economy from the last checkpoint, processing relevant job completions, boosts and expiration times.
- Apply production/transfer caps, fractional remainders, reservations and deterministic ordering. A 12-hour interval within the same accrual budget should produce equivalent outcomes to repeated settlements when rules and actions are identical, within defined rounding. Persist remaining accrual budget where needed; retries or repeated reads cannot reset it.
- An illustrative starting accrual budget is 12 hours per absence, upgradeable or test 24 hours; do not finalize a cap before player testing. Jobs with their own timers finish regardless of income-cap expiration.
- Stop excess production at full storage; do not quietly discard prior earned inventory. Show storage limits and projected rates.
- Settle only forward using trusted server time; commit the new checkpoint together with inventory changes in a transaction. No double credit from reconnect/concurrent sessions.
- Calculations must scale with a bounded number of active facilities, jobs and routes, not elapsed frames. If work exceeds per-request budget, partition or use a safe background settlement job; no partial-visible wallet updates.

## 9. Currency, items and progression

| Asset | Role | Acquisition | Spend/sink |
|---|---|---|---|
| Credits | Main earnable currency | Contracts, sales, colony output | Facilities, ordinary upgrades |
| Ore | Starter input | Extraction | Refining, construction |
| Alloy | Development material | Refining, rewards | Ships, facilities, upgrades |
| Research data | Tech progress resource | Labs, missions | Research |
| Fuel | Expedition capacity | Production or earned supplies | Launch missions | 
| Crystals (working name) | Premium wallet | Verified IAP, legitimate event rewards | Premium boosts, eligible privileges |
| Speedups | General or category-specific consumables | Earned and verified paid rewards | Reduce eligible construction/research timers |
| Rare materials | Later progression | Advanced expeditions, milestones | Specialized upgrades |

MVP should start with credits, ore, alloy and research data only, adding fuel when the mission decision requires it and crystals/speedups when secure commerce is ready. Do not make a currency just to sell it. Premium conversion and refund policy must not allow cheated local balances to become trusted currency.

### Advancement pillars

| Pillar | Purpose | Later expansion |
|---|---|---|
| Command station | Gates tech and management features | Advanced station eras |
| Fleet | Better travel, mission and cargo capability | Modules and hull specialization |
| Colonies | Economic capacity and network specialization | Terraforming and civilization tiers |
| Research | Unlocks routes, facilities and efficiencies | Deep branch trees |
| Personnel | Assign scientists/engineers to roles | Levels, skills, equipment |
| Artifacts | Discoveries and set bonuses | Collections and story chains |
| Logistics | Flow and capacity | Automated routing, regional aggregation |

Permanent progress is retained. Overall development score for social display can be derived from server-verified improvements, not client-calculated or raw lifetime spending. Explain scoring contributions; do not rank by inflated nominal credits across different progression eras. Standardized challenge mode can provide a separate strategy-oriented ranking.

## 10. Visual design and mobile UX

### Art style specification

The requested look is **stylized low-poly / cartoon 3D**, optionally medium-poly hero assets. Low-poly refers to efficient geometry, not a requirement that every object look like a crude triangular mesh. Style details:
- Smooth, slightly exaggerated planet shapes and colorful curated biome palettes; occasional faceted terrain, soft bevels and clean readable silhouettes.
- Miniature toy-like orbital stations, compact ships, mining installations, solar arrays and domed settlements.
- Clear deep-indigo space background with restrained starfield and atmospheric rims; cyan/teal for science, warm amber for industry, white/gold for achievements.
- Stylized shading, controlled emissive accents and subtle glow. Soft baked or simple directional light; no expensive real-time global illumination or photoreal textures.
- Use reusable modular meshes, material palettes and seeded variation. Planets are mesh spheres with procedural/texture-based biome patterns and optional stylized cloud shell; ring worlds and gas giants use reusable variants.
- No skeletal crowds, individually simulated population, full planet-scale terrain, high-detail interiors, expensive weather volumetrics or massive open-world assets in MVP.
- A 2D interface overlays the 3D world; that is normal mobile UI and does not make the game 2D.

### Three views

| Screen | 3D presentation | Interactions |
|---|---|---|
| Galaxy map | 3D star points/nodes and subtle nebula backdrop, only nearby region loaded | Drag, pinch zoom, inspect known/unknown systems, open selected system |
| Star system | Orbiting stylized planets, sun, stations and ships in compact diorama; orbits are illustrative, not literal scale | Tap planet, drag orbit camera, pinch, select expedition, inspect routes |
| Planet/colony | Rotatable 3D globe and zoomed miniature 3D site/colony view; visible modular buildings | Inspect facility, upgrade, change specialty, view supply/storage, navigate back |

Camera: restrained perspective/orthographic isometric angle for sites; controlled orbital perspective for system/planet. Pan and zoom are enabled; rotation limited to avoid disorientation. Touch targets and labels remain screen-space accessible. Render only one detailed 3D scene at a time; unload/reuse views. Galaxy map should not load every planet asset.

### UI navigation

Primary tabs: **Map | Colonies | Fleet | Research | Command**. Secondary accessible entry points for inventory, missions, events, store and settings. Contextual drawer shows planet identity, discovery status, resources, throughput, tasks and cost; no cluttered always-visible shop banners.

### MVP screen list
1. Boot, language and guest/account entry; offline cache/outage message.
2. Station dashboard with credits, current jobs and collect/settle summary.
3. Galaxy region map, visible destination cards.
4. Star-system 3D view.
5. Planet + colony view and facility detail/upgrade panel.
6. Fleet/list, ship detail and mission selection.
7. Research tree and queue, clear dependencies.
8. Cargo route configuration and bottleneck display.
9. Inventory and contract/mission list.
10. Offline return summary (last settlement, credited output, completed tasks).
11. Settings (English/Arabic, accessibility, effects, account recovery, data controls).
12. Store/VIP and events only after corresponding backend systems are ready.

### Art production pipeline and performance

Use free Blender, Unity primitives/procedural geometry, legally licensed CC0 or commercial-compatible assets; maintain asset license/attribution register, original modular scene kit and source .blend files. Avoid paid art packs before a validated prototype. Pilot a single 3D star system and colony view. Initial kit: 3 planet meshes (sphere variations), 1 station modular hull, 3 ship silhouettes, 6–7 facility modules, orbit/route visuals and one effects/palette library. Variants by scale, color and modular attachments. This is not a final asset count.

Proposed device budgets: stable 30 fps on selected mid-range Android while operating normal 3D scene; optional 60 fps on capable devices; auto low-power mode, animation pause/reduced tick rate in background, limited particles, no unnecessary always-on lighting. Profile cold startup, peak RAM, battery over 15-minute session and package size; set device-specific thresholds after selecting test hardware (initial working goals: under 500 MB peak resident memory where feasible, under 200 MB first download). Use URP mobile quality tiers, shared materials, pooling, GPU instancing when beneficial, LOD, culling, compressed textures, controlled shadows and texture sizes. These are design targets, not measured guarantees.

Support Arabic text shaping and mirrored layouts, not mirrored 3D camera gestures. Localize dynamic values and time formats. Avoid color-only distinctions; allow reduced motion and adjustable audio. Save/restore camera position and navigation per screen, but server state is authoritative.

## 11. Recurring IAP and live operations

The objective is sustained repeat purchase opportunities in a genuinely valuable game. Paid progression may increase development speed, queue capacity and resource yield. Free players have reachable milestones, baseline automation, research and all necessary unlock paths. Prefer transparent fixed-content offers. Avoid paid random loot boxes, fake scarcity, misleading discounts, obscured subscription terms or purchasing pressure targeted at minors.

### Proposed product design (USD examples; not approved or actual localized prices)

| Product | Example | Type / cadence |
|---|---:|---|
| Starter supplies | $0.99 | Once |
| Permanent production benefit | $4.99 | Non-consumable |
| Research and development speedups | $0.99–19.99 | Consumable |
| Direct specialist/module pack | $4.99–19.99 | Fixed contents |
| Weekly supplies card | $4.99 | Manual renewal / fixed entitlement |
| Monthly VIP | $9.99 | Manual card or auto-renewable subscription only if store rules and clarity permit |
| Event pass | $4.99–9.99 | Per event with free tier |
| Seasonal exploration pass | $9.99 | Per season |
| Custom supply pack | $4.99–49.99 | Server-validated item selections |
| Crystals | Store price tiers | Consumables |
| Cosmetic planet/station theme | Test later | Optional non-power purchase |

Launch with only a tiny approved catalog: one starter product, one consumable, one permanent benefit if justified. Add paid entitlements and repeat offers only after real-store receipts, recovery and refunds pass. Always display the current store-localized price rather than a hardcoded USD converted manually. Never use client-provided quantities as fulfillment instructions. Daily benefit card rewards that were purchased should accrue or have an explicit fair expiration policy.

### VIP / speedups
Proposed 5 initial VIP levels, expandable later. Earn VIP experience through milestones and eligible verified purchases. Distinguish permanent tier from active-duration privileges, if both used. Benefits may include moderate production acceleration, additional queue slots and storage; cap stacking; queue expiry must not cancel tasks started validly. Free activation routes are possible. General/research/construction/expedition speedups each have unit duration; reject waste or ask player confirmation for over-remaining-time use, and consume only once on server. Base upgrades start quickly; meaningful later jobs can take hours, subject to pacing tests. Do not intentionally manufacture extreme wait times to force purchases.

### Configurable event calendar (example, not launch schedule)

| Event | Rule | Cadence |
|---|---|---|
| Frontier Survey | Complete eligible expeditions and discoveries | Weekly |
| Industrial Initiative | Produce or deliver verified alloy/credits | Weekly |
| Scientific Breakthrough | Complete research upgrades or use legitimate speedups | Weekly |
| Colony Development | Increase eligible infrastructure/development | Biweekly |
| Galactic Challenge | Standardized starting conditions and time-limited goal | Monthly |
| Seasonal Expedition | New sector template, milestones, optional pass | Seasonal |
| Cooperative megaproject | Contribute verified limited outputs | Later |

Start with one repeatable mission/milestone event. Score action facts from authoritative transactions (not a client total). Version scoring, reward thresholds, time, eligibility and catalog linkage. Paid and earned resources score consistently; avoid rewarding IAP receipt counts directly. Distinguish personal milestones, power ranking and standardized skill/optimization event. Do not run excessively overlapping events. Events have preview, eligibility confirmation, start/end, grace period, finalization, claim window, archive and compensation policies. Avoid relying on huge player concurrency. Async leaderboard first after security; alliances, co-op and weekly cross-region competition later. No live combat multiplayer in MVP.

### Business analytics and responsible design

Track privacy-minimized onboarding completion, session returns, useful offline collection, time-to-milestone, bottleneck choices, D1/D7/D30 retention, IAP conversion and purchase recovery, ad impact if tested. Use aggregate outcomes to improve genuine player value, not identify vulnerable or high-spending minors for pressure. Set spending visibility, parental/store safeguards, privacy controls, clear renewal/cancellation and account deletion. Verify store requirements and local rules before launch.

Hypothetical gross IAP = monthly active users × payer conversion × average monthly payer spending. Developer proceeds subtract commissions, refunds, applicable taxes and operating costs; marketing costs may dominate. No income estimate is validated. Only introduce products whose benefits users understand and value.

## 12. Connectivity and anti-cheat architecture

### Recommended trust baseline (decision pending)

A very thin online-authoritative economy with locally rendered 3D and genuine offline accrual. Internet is needed for mutating valuable permanent state; no need for per-frame communication. The app can show cached worlds and explore/pan/zoom locally while disconnected; background-pending production and missions continue according to server rules. On reconnect it settles trusted state. An optional offline practice/sandbox can permit fully local gameplay with a strict separate economy.

| Alternative | Pros | Limitation |
|---|---|---|
| A: Online for permanent commands; cached viewing + server accrual | Strong trust, low complexity and server workload | Cannot permanently upgrade or start trusted missions without internet |
| B: Offline-first with provisional gameplay and later validation | More disconnected play | Reconciliation is hard; signed saves cannot prove honest play; needs explicit validation or separate progression |
| C: Fully offline except store verification | Lowest hosting use | Local progress/premium effects can be patched; unsuitable for trusted competitive rankings unless isolated |

Recommend A for first commerce/competition release; optional B or C-style local prototype/sandbox before secure backend. If offline queued commands are added later, they may request actions using existing state and submit upon reconnect; the server must validate costs, ordering, time and eligibility at execution, not accept backdated rewards as fact. Do not imply offline completion of unsynchronized actions is guaranteed. Define conflict UX and never use untrusted offline snapshots as authoritative state. A legitimate previously verified offline non-consumable may be displayed via signed cached entitlement with an expiry/refresh/revocation policy if appropriate.

### Threat model

| Risk | Required defense |
|---|---|
| Fake IAP, forged or stolen transaction | Apple/Google independent verification and account binding |
| Duplicate charge fulfillment or notifications | Unique platform transaction IDs/purchase tokens, idempotency and durable ledger |
| Clock changes and timer acceleration | Server timestamps and validated job completion; client clock only for UI preview |
| Save/memory editing | Cached state never trusted; authenticated local save and secure credential storage as deterrents |
| Fake discoveries or cheap manipulated upgrades | Server-owned world generation, authoritative prereqs/catalog and cost/duration evaluation |
| Duplicate offline collection | Atomic checkpoint and monotonic revision; concurrency tests |
| Inventory manipulation / circular trade | Transactional balances, nonnegative checks, exact numeric units, conservation rules |
| Replay of API command | Player-bound idempotency key, revision checks, auth, rate limits, appropriate request binding |
| Modified app / automation | Play Integrity/App Attest risk signals, server validation, release hardening, behavior analysis |
| Event score fraud | Server-derived eligible facts, config version and idempotent score records |
| Privileged administration | RBAC, MFA where available, approval for sensitive operations, append-only audit trail |
| Outage or quota exhaustion | Cached read-only UX, fail closed for purchases/mutations, durable retries, recovery monitoring |

No client-side scheme provides complete security on a device controlled by a user. No secrets or service keys in app. Configure TLS, auth token lifecycle, OS secure storage, secure backups, logging redaction, account recovery, fraud review and appeal process. Do not auto-ban solely for rooted/jailbroken detection or integrity service downtime. Require risk-appropriate controls for trusted actions.

### Purchase workflow

1. Authenticated player requests an eligible server-owned offer. Server returns store product ID and immutable offer/selection version, records intent bound to account.
2. Invoke official native checkout. Client reports store token or signed transaction, never "success = grant".
3. Backend independently verifies platform, app/package/bundle, environment, product, purchase state, transaction identity and player binding (e.g., appAccountToken or obfuscated account identifier where supported).
4. Pending/canceled purchases grant nothing. Unique ID constraint prevents duplicate grants. Transactionally record verified purchase, ledger grants, VIP/entitlement update and finalization/retry outbox.
5. Finalize/acknowledge/consume according to store rules after durable grant. Apple finishing uses its appropriate device workflow; Google acknowledgment/consumption can be handled by backend as appropriate.
6. Return trusted balances. Allow restoration and account recovery; never invent a new token for an existing successful payment.
7. Process verified store notifications and periodic reconciliation for renewals, refunds, revocations, pending state, missed notifications and account changes. Handle refund of spent consumables under a fair documented policy. Recover if network fails after checkout; purchases must be recoverable and not charged again because an API failed.

Use official or well-reviewed verification libraries; validate cryptographic signed data correctly. Release gate includes store sandbox and actual production environment configuration validation. Development test doubles must be isolated and never reachable with production credentials.

## 13. Recommended technical stack and deployment options

| Layer | Proposed implementation |
|---|---|
| Client | Unity 6 LTS Personal + C#; exact release chosen after IAP/attestation/device SDK compatibility |
| Renderer | Universal Render Pipeline, mobile-friendly 3D |
| UI | uGUI/TextMeshPro or tested equivalent with Arabic support |
| Modeling | Blender, reusable licensed assets |
| Shared game rules | Pure C# domain types, deterministic generation/settlement, no UnityEngine dependency for rules |
| Backend | ASP.NET Core modular monolith if affordable existing host; TypeScript Worker+D1 alternative |
| DB | MySQL/InnoDB on existing server or SQLite/PostgreSQL/D1 according to chosen hosting and transactional needs |
| Cache | Redis optional only when justified; do not require it for first release |
| Client cache | Versioned local files/SQLite, no authoritative wallet or credentials in plain files |
| Payments | Unity IAP or appropriate modern native SDK + independent backend |
| API | HTTPS REST, versioned JSON; command/batch/snapshot endpoints |
| Admin | Small protected web app, basic configuration and purchase/reward audit |
| Build | GitHub, CI tests, Android builds locally; verify iOS macOS/Xcode/signing path |
| Observability | Structured logs, metrics/alerts, backup restore tests, cost/usage monitoring |

Unity is recommended for familiar C# and stylized mobile 3D development. Compare Godot 4 if licensing, export and required store integrations warrant it; do not select automatically merely because engine is free.

**Hosting choice:** The owner previously mentioned an existing free Oracle VM; if it is still available and appropriate for this game, verify CPU/RAM/storage/network/billing terms, region, public exposure, TLS, backups and reliability before using it. This would allow a C# simulation and ASP.NET API to share the exact same rule library. Do not assume free cloud resources, IP/domain or existing server capacity. If unavailable, prototype on localhost first. Cloudflare Workers/D1 free plan is an option for thin API, but TypeScript cannot directly run the same C# rules; avoid divergent implementations by using a single chosen authoritative engine or separately testing parity. Validate transactions, limits and reliability before handling real purchases.

Cloudflare published 100,000 Workers requests/day and 10 ms CPU/ordinary free invocation; D1 5 million rows read/day, 100,000 rows written/day, 5 GB total for free plan. These limits were checked on 2026-12-19; quotas and pricing can change, and excess queries may fail. A complex colony settlement or purchase verification may exceed CPU limits. Benchmark instead of promising free production deployment.

### Workload model (hypothetical)

At 1,000 daily active users, 8 API requests/user/day = 8,000 requests/day. At measured average 5 row mutations/request = 40,000 writes/day before retries, indexes, store callbacks and scheduled jobs. Actual capacity is the minimum of request, CPU, row read/write, storage and reliability constraints; test with traffic bursts and protect critical purchase handling. No polling every second. Batch actions where possible, use delta snapshots, cache definitions and settle lazily. An outage must not invalidate legit purchases or permanently erase claimed progress.

### Modular project layout

```text
Frontier/
  Client.Unity/            # 3D scenes, UI, input, audio, local cache
  Game.Domain/             # Universe, exploration, fleet, industry, progression
  Game.Simulation/         # Deterministic generation, rate/queue settlement
  Game.Contracts/          # DTOs and API/version contracts
  Server.Api/              # Auth, command handling, snapshot queries
  Server.Application/      # Economy, IAP, entitlements, event modules
  Server.Persistence/      # Migrations, transactional repositories, outbox
  Server.Worker/           # Notifications, reconciliations, bounded jobs
  Admin.Web/               # Audited operations, configurations
  Content/                 # Versioned definitions and rules; locale strings
  Assets/                  # Source meshes and license manifests
  Tests/                   # Domain, API, security, load and device
  Docs/                    # Approved specs, ADRs, roadmap, journey, tests
```

Build modules incrementally; no microservices, Kubernetes, Redis cluster or universal content platform before needed. All critical logic must be implemented and tested per milestone, with no production placeholder behavior. Keep full source files for changes and update docs after verified milestones. Choose consistent versioning, migration and rollback.

## 14. Data model and API requirements

Logical schema, independent of selected database; use foreign keys/constraints or equivalent, unique IDs, server UTC timestamps, configuration version and concurrency revision where required.

| Entity | Key data and invariants |
|---|---|
| Accounts / Sessions / Devices | Player ID, identity bindings, access/refresh lifecycle, integrity flags; minimize personal data |
| Universes / DiscoveredSystems / Bodies | Stable IDs, owner, coordinates, generation version, immutable revealed parameters; unique owner+coordinates |
| Colonies / Facilities | Body, owner, level, specialty, slot, production configuration; one facility per valid slot |
| Ships / Assignments / Missions | Ownership, role, capacity, active assignment, timeline, outcome, unique claim |
| Routes | Source, destination, resource, capacity, assigned cargo ship, priority; endpoints owned and valid |
| Balances / Inventories | Player/container + item unique, integer/fixed-point amount, nonnegative |
| SettlementCheckpoints | Player/region last settled timestamp, revision, remainders; monotonic |
| Jobs / Research | Unique job, start/end, state, prerequisites and rule version, reward/deduction reference |
| EconomyLedger | Transaction ID, correlation/idempotency, source, destination, quantity, resulting state or balance refs, UTC |
| Purchases / Intents / Entitlements | Platform unique token/transaction mapping, verification result, account, SKU/version, grant, expiry/reversal; no unredacted secrets |
| Outbox / Notifications | Durable retry, provider notification ID unique, verification and delivery state |
| Events / Scores / Claims | Immutable event instance/version, eligible facts, score, unique claim |
| Configuration / AuditLog | Versioned content, publication/rollback, actor, action, before/after, timestamp |

Suggested API surface (v1; exact contracts follow approved vertical slice):
- POST /auth/guest, /auth/link, /auth/refresh, /auth/revoke; account recovery/delete policy.
- GET /config/version, /snapshot, /map?sector=, /systems/{id} and /colonies/{id}. Paginated authorized state; revision and server UTC included.
- POST /commands for atomic validated single/bounded-batch commands: start_expedition, claim_mission, establish_colony, build, upgrade, assign_ship, configure_route, start_research, use_speedup, settle.
- GET /jobs, /inventory and a recoverable delta since revision.
- GET /store/offers; POST /purchases/intent and /purchases/verify; GET /purchases/{id} status; webhook/provider notifications with independent authentication.
- GET /events and /events/{id}/leaderboard; POST /events/{id}/claim.
- Separate admin scope: config preview/publish, audit search, compensation, purchase reconciliation and player support.

Authoritative commands carry unique idempotency key, expected revision, typed parameters and server catalog version. Never accept cost, output, elapsed time, score, owner ID or result asserted by client as authority. Validate current ownership, permissions, prerequisites, resources, assignment, caps and config compatibility; settle state then apply mutation in one transaction. Retry with same idempotency key after network failure. Define responses such as insufficient resource, stale revision, expired offer, busy job, unknown target, temporary outage and validation failure; do not expose internal secrets.

## 15. MVP scope and development milestones

### Scope gates

| System | Free vertical slice | First polished release (proposed) | Future |
|---|---|---|---|
| 3D worlds | 1 system, 2 planets, station | 2 seeded systems + bounded frontier; 3+ visually distinct worlds | Diverse galaxies, dramatic environments |
| Exploration | 1 scout, one mission | 3 mission categories, meaningful destination choices | Anomalies, alien diplomacy, advanced expeditions |
| Colony | 1 outpost, 3 buildings | 6–7 facility types, specialization, limited active colonies | Terraforming, cities, megastructures |
| Logistics | Local ore→alloy | Cargo route between worlds, one clear bottleneck | Network automation and regional aggregation |
| Fleet | 1–2 hulls | Scout, colony ship, hauler | Specialized fleets and modules |
| Research | Few unlocks | ~12–20 nodes across propulsion, industry, development | Deep tech trees |
| Idle accrual | Local test simulation | Authoritative bounded settlement, offline return UX | Advanced policy and automation |
| Commerce | Mock/test only | 2–3 verified products when funding/QA allows | VIP, cards, passes and scheduled catalogs |
| Event | None | One milestone template if secure | Seasonal content, standardized challenge rankings |
| Competition | Personal progress | Leaderboards only after validation; otherwise defer | Alliance/cooperative events |
| Audio / localization | Simple placeholder test audio with licensed assets | Complete approved UI EN/AR, original/licensed audio | More languages |

Proposed MVP should be fully enjoyable before store implementation. Distinguish intentional prototype stubs (clearly marked, non-production) from production omissions; do not ship mock purchase flow or debug grants.

### Milestones (exit evidence, not guaranteed deadlines)
- M0: Confirm game scope, device targets, design choices; collect art references, verify license and budget.
- M1: Build playable 3D system view; orbit/pan/zoom, planet selection, ship animation; profile representative mobile device.
- M2: Scout mission, procedural reveal, stable world identities and first colony; end-to-end save/load.
- M3: Production/refinery and one logistics route, meaningful bottleneck and upgrade choices; deterministic economy tests.
- M4: Progression/research, second system, app-closed earning and return summary; validate retention and onboarding with small testers.
- M5: Authoritative backend, account linkage and safe command settlement, anti-cheat, deployment/cost benchmark and restore test.
- M6: Store sandbox adapters, verified grants and recovery, refund reconciliation, basic admin; no real money before release security gates.
- M7: Polish English/Arabic, accessible UX, licensed content, device performance, store compliance and approved initial event/catalog.
- M8: Android private/free local APK testing; official Play publishing when its applicable setup can be funded; qualify testing requirements.
- M9: Add verified leaderboard, VIP and repeatable cards/events based on actual player response.
- M10: iOS launch when membership, build/signing and testing prerequisites are funded; later ship further galaxies and automation.

## 16. Acceptance and test requirements

| ID | Acceptance criterion |
|---|---|
| AC-01 | Actual 3D geometry shown for planets, station, ships, facilities; planet rotation/zoom works; no fake 2D-only world requirement |
| AC-02 | A tester can complete scan→discover→colonize→produce→transport→upgrade→unlock loop without payment or instructions outside game |
| AC-03 | Two distinct world specializations change measurable outputs/routes; bottleneck UI identifies limit correctly |
| AC-04 | Same generation input/version produces same revealed identities/allowed attributes; no duplicate or invalid world IDs; migrated worlds remain stable |
| AC-05 | Offline income from trusted timestamps and capped production matches reference simulation within documented rounding; mission timers complete independently |
| AC-06 | Concurrent settlement/claims/upgrade retries do not duplicate output, spend below zero or create resources; property tests check conservation and bounded arithmetic |
| AC-07 | Device clock, edited save, fake client command/result or movement cannot grant trusted economic progression |
| AC-08 | Invalid, wrong-account, repeated or pending purchase proof grants nothing; valid purchase grants once; retry, network loss, refund and renewal tested |
| AC-09 | Published event scores derive only from eligible server transactions; replayed reward claims rejected; ranking deferred if tests fail |
| AC-10 | English and Arabic flows fully usable, including text shaping, dynamic values, mixed-script identifiers, touch and mirrored UI |
| AC-11 | Profile chosen device(s) against agreed frame, memory, package and battery limits; reduce effects where needed |
| AC-12 | Backup restore and configuration rollback tested, service quota failure preserves purchase recovery and balances |
| AC-13 | No unlicensed production assets or unauthorized expenses; zero-cost development path identified, final store account costs explicit |
| AC-14 | No critical placeholder business logic in released build; automated tests and reproducible builds documented |
| AC-15 | Player experience tests verify first meaningful discovery and visible upgrade within target onboarding; if not, reprioritize loop instead of adding features |

Test plans include deterministic golden-seed snapshots, randomly generated worlds invariant tests, long-running progression/overflow simulations, time jumps, all reward/mission state transitions, stale revision and duplicate commands, concurrent race tests, malicious auth, outbox retries, sandbox purchase and revocation, network loss/restart, low-memory background resume, locale/accessibility, thermal/battery tests and free-tier quota/load tests. Use privacy-minimized telemetry; test data isolated from production.

## 17. Cost and release feasibility

| Item | Cash target / known constraint |
|---|---|
| Unity Personal, Blender, editors, Git, local builds and assets | $0 if eligible and properly licensed |
| Local backend/testing | $0 with existing hardware |
| Existing/free cloud service | $0 target; conditional on actual usage, terms and security |
| Android local APK tests | $0 target with existing devices |
| Standard Google Play developer account | $25 one-time, recheck local requirements |
| Standard Apple Developer Program | $99 per membership year, possible local charges |
| Both standard accounts | $124 before taxes, iOS build/signing access, hosting and other costs |
| Paid art, sound, marketing, domain, store fees | No spending without owner approval |

The budget is under $100, possibly near zero: both standard store accounts exceed it. Develop locally first, and prefer Android-first official publishing only when $25 is affordable; iOS remains eventual target. Check Apple's macOS/Xcode signing and build workflow early. Verify applicable closed testing, identity, privacy disclosures and account requirements before an actual store release. Free tools do not guarantee free distribution or ongoing operation.

## 18. Owner decisions remaining

| Priority | Decision | Recommendation for first prototype |
|---|---|---|
| 1 | Visual flavor | Stylized, polished cartoon low-poly 3D with orbital planet views and isometric colony dioramas |
| 2 | Primary gameplay | Exploration plus colony specialization and logistics; no combat at first |
| 3 | Main location scale | Small systems, select planets and facility sockets; not an open-world roam |
| 4 | Connectivity | True offline accrual; online trusted economic mutations; optional offline sandbox |
| 5 | Engine | Unity 6 LTS after SDK verification |
| 6 | Hosting | Existing eligible free VM if verified; local first, free serverless alternative after benchmark |
| 7 | Civilization depth | Aggregate resource-based simulation initially; deeper terraforming later |
| 8 | Monetization | Earned and paid acceleration, few transparent initial products, expand to VIP/cards/events later |
| 9 | Ads | Decide after user testing; optional rewarded ads if valuable |
| 10 | Competition | Personal scores then verified asynchronous competition; no real-time multiplayer yet |
| 11 | Distribution | $0 private prototype, Android first when affordable, iOS later |
| 12 | Final title, palette, detailed 3D asset design and exact economy | Review before production |

## 19. Source register and research limitations

References checked for this specification on 2026-12-19; game listings describe advertised features, not verified hands-on behavior, private metrics or architecture. Technical limits and terms can change. No production prototype, security verification or market viability test has yet been performed.

- Idle Planet Miner (Bahrain store): https://apps.apple.com/bh/app/idle-planet-miner/id1441880123 — advertised production, managers, mining/crafting progression, terraforming and tournaments.
- TerraGenesis: https://apps.apple.com/us/app/terragenesis-space-settlers/id1039841501 — advertised settlement, terraforming, environmental parameters and generated worlds.
- Assembly Line 2: https://apps.apple.com/us/app/assembly-line-2/id1669722484 — production layout and optimization, idle earnings (reference from preceding research).
- The Tower: https://apps.apple.com/bh/app/the-tower-idle-tower-defense/id1575590830 ; Kingshot: https://kingshot.centurygames.com/ — earlier benchmark/inspiration, detailed monetization mechanics still need current in-game verification.
- Unity Personal: https://unity.com/products/unity-personal — check license eligibility and supported release at selection.
- Unity 6 manual (URP): https://docs.unity3d.com/6000.0/Documentation/Manual/urp/urp-introduction.html — rendering documentation to consult before implementation.
- Google Play Billing security: https://developer.android.com/google/play/billing/security — independent verification and backend-controlled entitlements.
- Apple App Store Server API: https://developer.apple.com/documentation/appstoreserverapi — transaction and subscription information from backend; also review StoreKit/notification workflow docs.
- Google Play Integrity: https://developer.android.com/google/play/integrity/overview ; Apple App Attest: https://developer.apple.com/documentation/devicecheck — platform-specific risk/attestation references to verify during integration.
- Cloudflare Workers limits: https://developers.cloudflare.com/workers/platform/limits/ ; D1 pricing: https://developers.cloudflare.com/d1/platform/pricing/ ; quota enforcement: https://developers.cloudflare.com/changelog/post/2026-09-01-d1-free-tier-limit-enforcement/ — checked free-plan limits; no guarantee workload fits.
- Google Play registration: https://support.google.com/googleplay/android-developer/answer/6112435 ; Apple enrollment: https://developer.apple.com/help/account/membership/program-enrollment/ — standard base fees, recheck actual storefront and requirements.
- Related owner's earlier requirements: GAME_IDEA_REQUIREMENTS_AND_RESEARCH_FRAMEWORK.md (v1.0.0) and MASTER_SPEC_v0.1.0.md. This file specializes the game direction and records conflicts rather than silently rewriting those earlier documents.

## 20. Handoff instructions for another LLM

This is a standalone proposed design, not final acceptance. Treat confirmed owner requirements as binding; challenge proposed mechanics, scope and cost. Preserve the stylized genuine 3D direction and exploration/colonization vision. Research the closest space idle competitors, verify actual originality and prioritize the simplest fun version of the exploration–colony–logistics loop. Do not build a clone or substitute 2D art without approval. Validate mobile performance and legal asset use before buying anything. Resolve precise offline trust and hosting choices; ensure authoritative store fulfillment and economy transactions. Start with a playable test project and clear milestone acceptance tests. Maintain full source and reproducible implementation documentation; do not introduce production placeholders or claim unexecuted tests passed. Defer all non-essential complexity, particularly multiplayer, broad art content, deep civilization simulation and large monetization catalogs. Ask the owner for material unresolved decisions before committing to implementation, spending or a final branded name.

**End goal:** A polished, expandable mobile universe that feels exciting to explore, satisfying to develop and genuinely idle, with transparent recurring commercial value and a credible path to zero-cost prototyping.
