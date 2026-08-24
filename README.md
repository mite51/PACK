# P.A.C.K.

## Physics Accurate Competitive Karting

**Design package + Unity scale harness · pre-production**

P.A.C.K. is a competitive kart-racing game where playful characters and spectacular courses sit
on top of a vehicle simulation players can genuinely feel. Tires build and lose grip. Weight moves.
Suspension, chassis flex, gearing, braking, aero, surfaces, impacts, and attached tools change how a
kart behaves. The controls remain readable and generous, but the vehicle never fakes a result that
could be expressed as a force, constraint, mass, friction change, or mechanical failure.

The title does **not** contain a player-count promise. Field size is a playlist parameter and an
engineering outcome. P.A.C.K. should support intimate precision racing and very large packs, but its
shipping ceiling will be chosen only after representative vehicles, contacts, rollback, bandwidth,
rendering, and race readability have all been measured together.

### One-sentence pitch

Build a kart, understand its behavior, and survive the physical consequences of racing a living
pack—from clean circuits to a last-driver-standing escape from the Rift.

### Design pillars

1. **Feel the machine.** Detailed physics create decisions rather than serving as background math.
2. **Easy intent, deep consequence.** Inputs are immediate; mastery comes from managing load,
   grip, line, contact, damage, and setup.
3. **The pack is the opponent.** Air, traffic, debris, surfaces, and other drivers form a shifting
   physical puzzle.
4. **Tools obey the world.** Race tools push, pull, tether, drag, add mass, and alter friction.
5. **Player experience first.** No shop, battle pass, premium currency, season treadmill, or system
whose reason for existing is monetization.

`UNITY_PACK` now contains the first engineering harness: an awake-vehicle UNDPWR rollback benchmark.
It is deliberately a scale experiment rather than a gameplay prototype; the design and player-count
claims remain gated on representative measurements.

### Package map

| File | Purpose |
| --- | --- |
| [GAME_DESIGN.md](docs/GAME_DESIGN.md) | Product vision, world, Motes, core loop, track themes, progression, and content principles |
| [VEHICLE_PHYSICS.md](docs/VEHICLE_PHYSICS.md) | Driving model, assists, damage, setup rules, feedback, and complete Kart Creator specification |
| [MODES_AND_TOOLS.md](docs/MODES_AND_TOOLS.md) | Full mode set, detailed Rift Run battle royale, and the new physics-based tool list |
| [FRONTEND_UX.md](docs/FRONTEND_UX.md) | End-to-end front-end flow, screen layouts, HUDs, onboarding, accessibility, and controller behavior |
| [TECHNICAL_DESIGN.md](docs/TECHNICAL_DESIGN.md) | UNDPWR architecture, rollback state, networking, scale investigation, budgets, and risks |
| [ROLLBACK_PERFORMANCE.md](docs/ROLLBACK_PERFORMANCE.md) | Awake-vehicle rollback benchmark, capacity ladder, pass criteria, and hardware evidence |
| [ART_DIRECTION.md](docs/ART_DIRECTION.md) | Visual language, character rules, kart design, environments, UI motion, audio, and concept-art index |
| [PROMPTS.md](art/PROMPTS.md) | Reproducible prompts and generation mode for the concept-art set |

### Current design decisions

- Name: **P.A.C.K. — Physics Accurate Competitive Karting**.
- Original drivers: **Motes**, small Rift-born mechanics with a soft geometric silhouette.
- Flagship elimination mode: **Rift Run**.
- Vehicle model: physically expressive first; convenience assists operate through valid inputs and
  forces instead of replacing the simulation.
- Race tools: a fresh, compact set based on physical interactions.
- Player count: **TBD by evidence**, never embedded in the name, track fiction, or core flow.
- Product model and seasonal live-service planning: outside this design by intent.

### Recommended first playable

One Mote, one fully modeled kart, one short technical circuit, one mixed-surface test route, 8–16
networked drivers, clean circuit racing, and a small Rift Run. Include Anchor Harpoon, Push, Drag
Chute, and Grip Canister. This slice must prove the driving model, readable contact, UNDPWR rollback,
and the Garage-to-test-loop before any maximum-player claim is made.
