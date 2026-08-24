# P.A.C.K. — UNDPWR Technical Design

## 1. Scope and evidence statement

This is a pre-production architecture, not an implementation plan disguised as completed work. It
defines the experiments required to find the right field-size ceiling while protecting the detailed
vehicle model.

The existing `C:\Git\UNDPWR2_sample` provides useful evidence:

- deterministic CPU PhysX ownership and stable-ID registration;
- rollback, snapshot history, state hashing, rebuild, and input scheduling;
- a `basic_vehicle` sample in which `PhysxVehicle` chassis, wheels, suspension, and drivetrain state
  rewind and replay;
- a `basic_rollback_perf` harness with a checked-in 512-rigid-body scenario;
- Mirror networking examples and interest-management references.

None of those facts proves a shipping player count. Simple rigid bodies are not representative
vehicles; two rollback vehicles are not a mass race; a local forced rollback is not a WAN service.
P.A.C.K. therefore treats maximum field size as a measured result.

## 2. Technical principles

1. **Vehicle fidelity is protected.** Do not replace the production vehicle with an arcade proxy
   solely to meet an arbitrary population claim.
2. **One authoritative outcome.** Server physics, race rules, tools, damage, checkpoints, and the Rift
   advance on a deterministic tick.
3. **Prediction uses the same rules.** Clients predict their control result and reconcile through
   UNDPWR inputs/canonical frames, snapshots, hashes, and rebuilds.
4. **Presentation is separable.** Visual LOD, animation, effects, nameplates, and audio do not alter
   simulation.
5. **Scale is multidimensional.** Server cost, client cost, rollback depth, contact density,
   bandwidth, memory, rendering, matchmaking, and readability are measured together.
6. **Determinism is content.** Physics settings, part tables, tire data, tool forces, damage, course
   collisions, event scripts, and quantization contribute to a versioned session manifest.

## 3. Authority model

- Dedicated server owns the complete race state.
- Simulation target: **60 deterministic ticks per second**. Network input/canonical bundles may be
  sent at a lower packet rate with redundant tick commands, but the vehicle model still advances at
  60 Hz.
- A 50 Hz experiment may be evaluated if it improves platform alignment. A 30 Hz vehicle mode is not
  the default response to scale pressure; it must independently pass handling and contact tests.
- Clients submit quantized intent only: steer, throttle, brake, clutch/handbrake, gear, tool action,
  aim, look, and recovery request.
- Server owns slot assignment, spawn, event seed, tool grants, attachments, contact result, damage,
  track graph, checkpoints, Rift progress, elimination, finish, penalties, and autopilot state.
- Clients never submit position, velocity, grip, rank, tool hit, damage, or finish.

## 4. Session topology

```text
identity / party / room configuration
                ↓
matchmaker → allocation → dedicated race server
                               ↕
                quantized inputs / canonical frames
                               ↕
                        game clients
                               ↓
       validated result + deterministic replay manifest
                               ↓
           records / ghosts / moderation evidence
```

Service concerns are kept outside the simulation process. The race can complete and issue a signed
result envelope even if records storage is temporarily unavailable.

## 5. Deterministic tick order

One orchestrator owns gameplay order. Independent Unity `Update`, `FixedUpdate`, or collision
callbacks never mutate authoritative state.

```text
1  apply authoritative events scheduled for tick
2  advance course mechanisms and Rift phase in stable ID order
3  resolve player/autopilot input for every occupied slot
4  apply vehicle controls in stable entity order
5  resolve tool launches, constraints, surface emitters, and hazards in stable action order
6  update drivetrain, tire, suspension/frame, aero, thermal, and damage actuators
7  step UNDPWR / PhysX world
8  collect and sort contacts, triggers, wheel queries, and constraint events
9  apply post-contact damage, checkpoint, boundary, tool, and elimination rules
10 update canonical progress and finish crossings
11 capture physics + managed state, hash, and network/replay frame
```

The exact pre/post-physics placement of tire and vehicle operations follows the native
`PhysxVehicle` integration contract established during the vertical slice. Any custom state must be
restored before resimulation reaches the operation that consumes it.

## 6. Vehicle implementation decision

### Baseline candidate

Use the full PhysX 5 `PhysxVehicle` component path already proven to roll back in the sample. Extend
or configure it to represent the three vehicle families rather than replacing wheels and suspension
with a one-body arcade controller at the outset.

The `basic_vehicle` sample demonstrates critical ownership rules:

- build the vehicle in the deterministic world’s bound scene;
- enable external scene membership so the UNDPWR world steps it;
- register the native vehicle through a stable ID;
- apply `SimVehicleCommands` from the rollback input path;
- keep ordinary component `FixedUpdate` presentation-only;
- use a native library with current vehicle rollback-state support.

### Required exploration

PhysX vehicle support must be evaluated for:

- Flex Kart solid axle and frame-jacking behavior;
- Trail/Aero suspension geometry and tire queries;
- combined-slip, load sensitivity, thermal/wear extensions;
- per-wheel surface layering;
- drafting/aero and crosswind;
- component damage and alignment offsets;
- tool constraints applied to the chassis;
- snapshot size and restore cost at representative field sizes.

If a system must live outside the native vehicle, it becomes a deterministic managed-state provider
with explicit serialization and stable update order. A custom tire or flex subsystem is acceptable;
an untracked MonoBehaviour side channel is not.

### Decision gate

Compare at least:

1. configured/native `PhysxVehicle` plus managed tire/flex extensions;
2. a custom high-fidelity vehicle controller on deterministic actors;
3. a hybrid only if state ownership remains complete and testable.

Use the same handling targets, contact scenarios, rollback depth, and profiler capture. Select on
behavioral accuracy, determinism, scale cost, authoring quality, and debuggability—not raw actor count.

## 7. State model

### Native physics state

- chassis and linked body pose/velocities;
- wheel rotation/speed and tire integrator state;
- suspension/jounce and constraint state;
- drivetrain engine/motor speed, gearbox, clutch/coupling, differential/axle state;
- actor sleep/wake and contact solver state supported by UNDPWR;
- active deterministic joints/constraints for physical tools.

### Managed rollback state

- player-to-entity binding and assist configuration;
- input filters whose history affects output;
- tire temperature, wear, pressure fault, contamination, and compound state not native-owned;
- brake, powertrain, and component thermal/damage state not native-owned;
- Flex Kart reduced-order frame state;
- tool inventory, action IDs, flight, attachment, duration, break thresholds, immunity;
- course mechanism/event phase;
- surface layer emitters and finite patch life;
- checkpoint, route branch, canonical progress, lap, finish, penalty;
- recovery anchor/request/ghost phase;
- Rift phase, progress, exposure depth, grace, integrity, elimination;
- deterministic per-system random cursors where authored variation is required;
- autopilot, disconnect, reconnect, and spectator transition state.

### Presentation-only state

- interpolated render transforms;
- Mote face, ears, hands, secondary motion;
- particles, decals beyond collision-affecting surface patches, screen effects;
- camera smoothing and comfort offsets;
- non-authoritative audio emitters;
- UI tweening, local menu state, replay camera;
- cosmetic meshes/materials after their physics performance ID is resolved.

## 8. Input packing

A final bit allocation follows control playtests. A plausible command is 64 bits before protocol
framing:

| Bits | Field |
| ---: | --- |
| 10 | signed steer |
| 9 | throttle |
| 9 | brake |
| 8 | signed tool aim yaw |
| 7 | tool aim pitch/range intent |
| 1 | use tool |
| 1 | clutch/handbrake |
| 2 | gear intent |
| 1 | look back |
| 1 | recovery request |
| 4 | assist/context intent |
| 12 | reserved/version/check bits |

Ten-bit steering and nine-bit pedals are initial fidelity targets, not sacred values. Quantization is
tested against wheel hardware and low-speed control. Input sampled at render rate is mapped to a
target simulation tick and sent redundantly. Repeated values use bit masks/run encoding.

## 9. Race tools as deterministic physics

Each tool action receives a monotonic stable action ID derived from server-authored grant plus
activation tick. Registries and query results sort by stable ID before decisions.

### Anchor Harpoon / Tow Line / Drag Chute

- flight is a deterministic swept query or registered projectile body;
- attachment point is stored in target-local coordinates;
- cable length, retraction, stiffness/damping, maximum impulse, break threshold, and anchor state are
  rollback state;
- world collision and cutter interaction resolve in stable order;
- equal-and-opposite forces apply to two-body tethers;
- constraint count per vehicle/session is bounded.

### Push

- uses an authored cone/volume query;
- candidates sort by distance then stable ID;
- impulse uses direction, falloff, target mass, point of application, and caps;
- hazards and vehicles share the same action, with category-specific safety limits;
- presentation reads the resolved candidate list but does not decide it.

### Surface tools

Slick and Grip create registered patches on authored surface cells or deterministic decal geometry.
Wheel queries combine base material with active layers in stable priority order. Patch bounds, start
tick, remaining amount, transfer, and decay are state. Render decals may be higher resolution than the
physics grid but must agree at boundaries.

### Ballast, Spring Jack, Ram Plate, Thrust, Roller Stack, Brake Magnet

- ballast updates a predefined mass/hardpoint configuration and restores exactly;
- spring state and trigger body are registered and snapshotted;
- Ram Plate activates authored shape/mass distribution states, not runtime mesh collision changes;
- Thrust applies force at a fixed mount from a finite charge;
- Roller Stack uses pooled deterministic bodies with bounded lifetime;
- Brake Magnet is a registered field volume applying speed-relative force to eligible material tags.

Preallocate/pool the maximum physical tool footprint for the playlist where feasible. Runtime
registration and teardown occur only at deterministic commit points.

## 10. Rift Run simulation

### Course progress

Every valid route maps to a monotonic canonical progress coordinate `s`. Branches include authored
entry/exit correspondences so rank and wall distance remain comparable. Course gates reject shortcut
progress.

### Rift state

```text
phaseId
phaseStartTick
wallProgressS
wallVelocityS
scriptSeed
per-player graceTicks
per-player exposureDepth
per-player riftIntegrity
eliminationTick / cause / creditEntity
```

The wall advances from an authored piecewise curve evaluated by tick. Presentation can build a
complex energy surface around `wallProgressS`; the damaging boundary is a simple, unambiguous course
space relation.

For racer progress `p` and wall progress `w`, exposure begins when `w` exceeds the racer’s protected
offset. Drain is a bounded function of depth and time. The function, grace, cool-down, and integrity
are event-manifest data. Alternate branches use their canonical mapping rather than Euclidean
distance to the wall visual.

### Force-off

Authored fall volumes are deterministic triggers placed beyond visibly unrecoverable edges. On
crossing, the post-contact rules store the tick, latest significant external impulse, source entity/
tool, and boundary ID. Credit affects records only; it never changes elimination truth.

## 11. Ranking and finish order

Canonical rank keys:

```text
status (finished > active > eliminated)
→ lap / phase
→ validated canonical progress
→ last checkpoint tick
→ stable racer ID
```

Finish order uses deterministic plane crossing with sub-tick interpolation from pre/post-step pose
where needed. Ties then use the published stable rule. UI rank may interpolate for visual calm but
cannot predict a finish result.

## 12. Networking

### Channels

| Channel | Delivery | Content |
| --- | --- | --- |
| Player input | unreliable sequenced + redundancy | future quantized commands |
| Canonical simulation | unreliable sequenced + redundancy | ordered slot commands, events, confirmations, hashes |
| Control | reliable ordered | join, manifest, epoch, ready, reconnect, finish ack |
| Rebuild | reliable chunked | snapshot + managed state + pending events |
| Presentation | reliable cached / interest-managed | Mote/kart cosmetic IDs, names, club marks |
| Social | separate service path | party, text, moderation; never blocks simulation |

Do not run the tick stream through a head-of-line-blocking reliable ordered channel. Redundancy and
rebuild recover packet loss.

### Prediction scopes to test

#### Full-world deterministic client

Every client simulates every gameplay body from the canonical input frame. This is the simplest
correctness model and the first baseline. It may set the practical ceiling due to client CPU,
snapshot memory, and downstream input fan-out.

#### Deterministic regional worlds

The authoritative server owns all regions, while a client predicts an overlapping physical region
and receives boundary state for distant regions. This is much harder: warm migration, cross-boundary
tools, remote contact, wall progress, and correction need explicit contracts. It is a separate R&D
branch, not an invisible optimization.

#### Server-authoritative local prediction

Client predicts only its kart and nearby bodies against replicated obstacles. This sacrifices the
full-world deterministic-client model and requires robust state snapshots/interpolation. Evaluate
only if the product accepts more correction and the UNDPWR benefits still outweigh complexity.

Start with full-world simulation. Change architecture only from measurements.

## 13. Presentation interest

Simulation relevance and rendering relevance are different.

| Tier | Example | Presentation |
| --- | --- | --- |
| Near physical | potential contact/tool range | full kart, wheel/suspension, Mote, precise audio/effects |
| Near visual | visible local pack | simplified Mote, kart LOD, fewer emitters, key tool states |
| Course context | distant stream or vista | instanced silhouettes/trails, no individual audio/nameplate |
| UI only | off-route/distant | rank/party/event marker as mode permits |

LOD cannot change collision geometry, mass, tire data, or gameplay IDs. Cosmetic data arrives before
staging when possible and never blocks physics manifest validation.

## 14. Determining the player limit

### 14.1 Definition

For each platform and playlist family:

```text
Pmax = minimum of
  server simulation capacity,
  minimum-client simulation capacity,
  rollback/snapshot memory capacity,
  network capacity under loss,
  presentation capacity,
  course/race readability capacity,
  service and matchmaking capacity
```

The published maximum is below the measured failure edge and includes headroom for content variance,
operating-system noise, and worst-case contact.

### 14.2 Representative benchmark ladder

Test at 8, 16, 32, 48, 64, 96, 128, 192, 256, and 320 vehicles, stopping a branch when it clearly
fails. These are test points, not promises. Repeat near thresholds at finer increments.

For each size, run:

1. idle distributed grid;
2. rolling separated streams;
3. dense start with launch ghost ending;
4. corner compression and persistent tire contacts;
5. mixed surface with full wheel queries;
6. maximum legal tool constraints/fields/hazards;
7. Rift Run narrowing and mass elimination;
8. forced rollback depths 0, 2, 4, 8, 12, and network-derived p95/p99;
9. rebuild while race continues;
10. representative render, animation, audio, UI, and cosmetic payload.

### 14.3 Metrics

- simulation tick p50/p95/p99/max and replay step cost;
- rollback frequency/depth, correction magnitude, hard rebuild rate;
- native and managed snapshot bytes per vehicle/tool/surface;
- broadphase pairs, contacts, wheel queries, solver constraints;
- allocation, cache misses, thread utilization, and thermal throttling;
- upstream/downstream p50/p95/p99 and burst at 0/1/3/5% loss;
- client render CPU/GPU, draw/instance count, visible Motes, effects, audio voices;
- input-to-photon and steering correction quality;
- start collision density, forced-off attribution, HUD glance time, route comprehension;
- match fill time and skill/latency distribution by region.

### 14.4 Initial budgets to validate

These are targets for experiments, not claims:

- 60 Hz simulation: 16.67 ms wall interval; target server simulation p99 under 12 ms with recovery
  headroom;
- ordinary client render: target platform frame budget with simulation p99 below its assigned CPU
  slice;
- rollback: common corrections replay without visible frame hitch; worst accepted rebuild has a
  spectator/autopilot fallback;
- memory: snapshot history and pooled tool state fit the minimum client without paging;
- network: define platform/region budget after packet prototypes; test hostile high-entropy steering,
  not optimistic repeated input only;
- no content variant may consume more than the benchmark safety margin without lowering its allowed
  field size.

### 14.5 Go/no-go gates

A field size is approved for a playlist only if:

- server and minimum client pass 30-minute representative soak at p99 budgets;
- deterministic hashes match across supported hardware/build matrix;
- rollback and packet-loss tests preserve controllability and result integrity;
- tool and damage maxima remain bounded;
- staging, race, and results UI remain usable;
- multiple skill groups can identify local rivals and understand eliminations;
- course design supports the density without excessive ghosting;
- real matchmaking simulation predicts healthy fill in target regions.

## 15. Replay and validation

A replay stores:

- game, physics, course, vehicle-part, tool, and event manifest hashes;
- initial snapshot and stable roster/slot map;
- deterministic seed(s);
- ordered canonical input frames and authoritative events;
- periodic confirmation hashes;
- finish/elimination/penalty result envelope;
- presentation references that may safely fall back if unavailable.

Leaderboard validation re-simulates or audits checkpoints and hashes. Physics-affecting updates do not
rewrite history; old replays identify their original manifest and can run through compatible archived
simulation packages or be marked presentation-only.

## 16. Testing strategy

### Determinism

- record/replay hashes across repeated local runs;
- forced delayed input at varying depths;
- cross-machine CPU and supported OS matrix;
- join/rebuild/reconnect mid-contact, mid-tool, mid-shift, and during Rift exposure;
- registration churn for pooled hazards and constraints;
- alternate worker counts only where UNDPWR guarantees stable outcomes.

### Vehicle behavior

Use the acceptance suite in `VEHICLE_PHYSICS.md` with golden envelopes and human playtests. Hash
equality proves repeatability, not good handling.

### Network adversity

Latency, jitter, reorder, duplication, random loss, burst loss, bandwidth cap, pause, and clock drift.
Test asymmetric conditions and one pathological client without degrading server truth.

### Race correctness

- checkpoint and branch exploits;
- sub-tick finish ties;
- fall boundary at the same tick as recovery or tool impact;
- Rift integrity reaching zero on the same tick as escape/finish;
- disconnect/autopilot/reconnect around elimination;
- tool attachment to a body being removed;
- dense contact credit without nondeterministic event order.

## 17. Security and fairness

- signed join token and server allocation;
- manifest verification before staging;
- bounds/rate validation for every input;
- authoritative tool grant and target resolution;
- replayable evidence for results and moderation;
- no trust in client clock, transform, grip, collision, damage, or finish;
- server detects impossible input cadence and modified content hash;
- presentation cosmetics map to approved IDs and never supply collision assets.

Determinism helps reproduce suspicious behavior; it does not replace server authority or security.

## 18. Major risks and mitigations

| Risk | Why it matters | First mitigation |
| --- | --- | --- |
| Full vehicle state too expensive at large fields | threatens field ceiling | measure representative native vehicle snapshots before public commitments |
| 60 Hz plus rollback exceeds server budget | hurts fidelity or operating scale | profile contact/tool worst cases; optimize stable data flow; lower field before lowering model quality |
| Full-world client simulation exceeds minimum spec | limits audience | presentation isolation, native optimization, then explicit regional-world R&D |
| Tool constraints destabilize rollback/solver | creates divergent or explosive results | cap counts/forces, pool, golden tether tests, stable teardown |
| Flex Kart behavior is not supported directly | core vehicle identity feels false | validated reduced-order managed subsystem or custom vehicle candidate |
| Large starts are unreadable | technically works but plays badly | launch phasing, lanes/streams, course density tests, smaller playlist |
| Rift visual and damage boundary disagree | feels unfair | derive both from the same canonical progress and display uncertainty on branches |
| Detailed setup overwhelms players | blocks fun | Quick Setup translation, recommended presets, Test Track, plain-language predictions |
| Deterministic content versioning becomes heavy | replays and matching fragment | strict manifest tooling and archived replay policy from first playable |

## 19. Pre-production sequence

1. **Single-kart handling laboratory:** choose vehicle architecture, tune tires/controls/assists, and
   validate rollback at 60 Hz.
2. **Representative 8–16 race:** complete contacts, one circuit, four tools, damage-light rules, HUD,
   and reconnect.
3. **Small Rift Run:** canonical course progress, wall, exposure, fall boundaries, spectator, and
   deterministic results.
4. **Scale harness:** production vehicle state with synthetic input/contact layouts across the
   benchmark ladder.
5. **Presentation pack test:** representative Motes, cosmetics, effects, audio, UI, and tool maxima.
6. **Network/service test:** dedicated servers, packet adversity, allocation, reconnect, replay/result.
7. **Field-size decision:** approve per-platform playlist ceilings with headroom and publish no larger
   promise.
8. **Content production:** only after the vehicle, tools, Rift rules, authoring workflow, and budgets
   are stable.

This sequence intentionally discovers the player limit after the game’s defining physics are real.

