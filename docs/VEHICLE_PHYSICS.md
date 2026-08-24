# P.A.C.K. — Vehicle Physics and Kart Creator

## 1. Handling thesis

P.A.C.K. should be approachable because the player’s intent is easy to express, not because the
vehicle ignores physics. The simulation is substantially more detailed than a conventional arcade
kart model, and the game deliberately teaches players to notice that difference.

The target sensation is **compressed authenticity**:

- recognizable tire, chassis, drivetrain, brake, aero, and surface behavior;
- exaggerated communication of those states through sound, animation, camera, and UI;
- event lengths and setup ranges tuned for play rather than real-world maintenance;
- forgiving assists that make legal control corrections through the same model;
- no hidden lateral glue, yaw snapping, canned drift orbit, or speed teleport.

## 2. Vehicle architecture families

The word “kart” describes compact, open vehicles, not one identical chassis. Three rule-compatible
architectures give the creator meaningful physics without turning every build into a full-size car.

### 2.1 Flex Kart

The pure racing-kart form: rigidly mounted wheels, solid rear axle, no conventional suspension, and
a tubular frame that flexes to unload the inside rear tire. It is light, direct, lively over bumps,
and sensitive to axle stiffness, seat position, tire pressure, caster, and track width.

### 2.2 Trail Kart

A compact mixed-surface chassis with short-travel independent front suspension and a simple rear
assembly. It absorbs rough terrain and lands well but carries more mass, rolls more, and responds
slower to direction changes.

### 2.3 Aero Kart

A low prototype with four-wheel suspension, controlled aero, and a small differential. It is stable
at speed and rewards precise setup but suffers when body damage disrupts aero balance.

Each event declares eligible families and a performance envelope. The families should feel
structurally different, not like skins over shared acceleration curves.

## 3. Fidelity stack

### 3.1 Chassis and mass

The simulation tracks:

- sprung chassis pose, linear velocity, angular velocity, mass, and full inertia tensor;
- unsprung wheel mass where the architecture uses suspension;
- driver, power unit, body modules, tool mount, and ballast contributions to center of mass;
- flex response for Flex Karts through a validated reduced-order chassis model;
- contact impulses at their actual application points;
- modular damage states that alter mass, drag, alignment, or stiffness only when visibly justified.

Mass cannot be a generic “handling” stat. Moving ballast forward should increase front load, change
braking stability and rotation, and produce an appropriate side effect elsewhere.

### 3.2 Tires

Each tire evaluates:

- normal load and load sensitivity;
- longitudinal slip ratio under drive and braking;
- lateral slip angle;
- combined-force saturation through a friction ellipse or equivalent model;
- camber contribution where applicable;
- pressure, temperature, wear, compound, and surface friction;
- transient relaxation so grip does not change infinitely fast;
- flat-spot or alignment consequences in damage-enabled modes.

The tire model may be tuned beyond real values for control readability, but relationships stay true:
overloading one tire yields diminishing returns, locked tires lose steering authority, and a tire
cannot provide maximum braking and cornering force simultaneously.

### 3.3 Steering geometry

Ackermann, steering ratio, steering limits, caster, camber, toe, scrub radius, and speed-sensitive
input mapping influence response. Controller steering maps stick intent to a steering target with a
rate limit based on speed and current front slip; this prevents twitch without falsifying the tire
forces.

Flex Karts use caster-induced jacking and frame twist to help free the solid rear axle. That behavior
must be visible in slow-motion garage telemetry and felt as load builds through a corner.

### 3.4 Suspension and frame compliance

Suspended families model spring force, damper force, travel, bump stops, droop, anti-roll coupling,
ride height, alignment through travel, and unsprung mass. Flex Karts replace most of that system with
frame torsion and tire compliance. Landing response is solved from velocity, geometry, travel, and
damper state; a canned “landing squash” may decorate but never determine the bounce.

### 3.5 Powertrain

The powertrain supports electric direct drive, compact combustion, and Rift-energy experimental
units as presentation themes over mechanically explicit systems:

- torque curve or motor torque/speed map;
- rotating inertia;
- clutch or torque coupling;
- gear ratios, final drive, shift time, and automatic shift logic;
- open, locked/solid, or limited-slip axle behavior by architecture;
- drivetrain losses and regenerative braking where relevant;
- wheelspin, bogging, over-rev, heat, and damage limits.

Boost Canisters add a defined force/torque input for a defined time. They never assign a target speed.

### 3.6 Brakes

Brakes model front/rear bias, maximum torque, temperature, fade, lockup, and ABS intervention when
enabled. Regenerative braking is part of rear-axle brake balance. The default assist helps a new
player remain near peak slip but leaves a measurable braking-distance advantage for skillful manual
threshold braking only if that advantage remains fair across devices.

### 3.7 Aerodynamics

Drag, lift/downforce, yaw response, drafting, crosswind, ride-height sensitivity, and damaged aero
surfaces are modeled where relevant. Drafting changes air-relative forces rather than adding a speed
bonus. Dirty air may reduce downforce for Aero Karts but must be mild enough to preserve close racing.

### 3.8 Surfaces and environment

Every drivable material defines dry friction, wet friction, roughness, rolling resistance, deformable
depth if any, thermal response, contamination transfer, and tool interactions. Water depth, sand,
dust, rubber, oil/slick, and Grip compound are layered states with clear visual boundaries.

Wind affects air-relative velocity. Moving platforms provide actual contact velocity. Conveyors,
rotating drums, seesaws, and loose hazards are physical bodies rather than animation-only traps.

## 4. Input and feel

### 4.1 Core controls

- steer;
- accelerate;
- brake/reverse;
- handbrake or clutch, selected by control preset;
- use/aim race tool;
- look back;
- request recovery;
- optional shift up/down.

Mouse/keyboard, controller, wheel/pedals, remapping, and one-handed layouts are first-class.

### 4.2 Intent pipeline

```text
device input
→ dead zone and calibration
→ accessibility intent shaping
→ deterministic quantization
→ control system / assist request
→ steering, brake, throttle, gear, and tool actuators
→ vehicle physics
```

No stage after quantization has private local behavior. An assist is deterministic session state and
replays exactly.

### 4.3 Default control character

- strong response around center without instant full lock;
- enough self-stability to catch a slide with visible counter-steer;
- progressive saturation rather than a sudden arcade drift state;
- mild lift-off rotation and meaningful trail braking;
- throttle steering in higher-power builds;
- curb and collision forces that move the kart without taking control away for long;
- quick recovery from small mistakes, severe consequence only after accumulated bad decisions.

## 5. Assists

Assists are tools for expressing intent through the real model.

| Assist | Physical action | Never does |
| --- | --- | --- |
| Steering guide | limits steering rate/angle near front saturation | adds lateral grip |
| Stability support | requests small counter-steer and individual braking where hardware permits | snaps yaw to the track |
| Traction control | reduces drive torque near target slip | changes tire friction |
| Brake support | modulates brake torque near lockup | shortens stopping distance artificially |
| Auto shift | selects gears from the same gearbox state | eliminates shift time |
| Recovery guide | highlights a valid correction and may soften input gain | rotates the vehicle directly |
| Track-edge warning | haptic/audio cue based on predicted trajectory | prevents leaving the track |

Competitive playlists may group assist policies, but players using accessibility assists should not
be stigmatized. The design goal is a small skill ceiling difference produced by information and
execution, not a punitive speed tax.

## 6. Contact, damage, and recovery

### 6.1 Contact philosophy

Contact is allowed, understandable, and costly enough that ramming is not always optimal. Impulses
use real mass, velocity, normal, friction, and application point. Cosmetic squash and sparks can
amplify the moment, but the resulting trajectory comes from the solver.

Online collision rules include:

- short non-colliding launch protection at dense starts;
- velocity- and angle-aware responsibility scoring for penalties in clean playlists;
- tool impulse caps and cooldowns to prevent stun locking;
- no local “I hit them” override; the authoritative deterministic result wins;
- clear ghosting only for recovery, pit exit, or unrecoverable network state.

### 6.2 Damage layers

1. **Cosmetic:** scratches, dust, bent nonfunctional panels.
2. **Alignment:** toe/camber offset, steering pull, wheel imbalance.
3. **Tire:** heat, wear, puncture/flat spot where mode allows.
4. **Aero/body:** drag or balance change after visible damage.
5. **Powertrain:** heat, reduced output, damaged gear or coupling.
6. **Structural:** terminal chassis integrity in Rift Run or hardcore rules.

Standard Circuit uses light mechanical consequences and fast pit/reset options. Endurance uses the
full stack. Rift Run uses a separate, highly legible integrity system for Rift exposure; normal
collisions mostly create positional danger rather than hidden hit-point attrition.

### 6.3 Recovery

A player may self-recover if wheels regain a valid surface. If the kart is immobilized, a hold action
requests recovery to the latest validated anchor. Recovery has a mode-specific time and momentum
cost, displays the target before commitment, and ghosts the kart until it exits the racing line.

In Rift Run, crossing an authored fall boundary is immediate elimination; recovery cannot erase a
successful force-off. Remaining on a valid but bad surface allows self-recovery until the Rift arrives.

## 7. Readability and feedback

Physics depth succeeds only if players can read it.

### Visual

- tire marks widen and change opacity with slip and load;
- sidewalls deform subtly at the contact patch;
- suspension and frame movement are visible, not hidden by bodywork;
- brake heat, tire heat, aero flutter, alignment damage, and tool constraints have distinct cues;
- Mote ears trail acceleration, swing outward under lateral load, and pitch forward under braking;
- optional force visualization in tests shows contact patches, load bars, slip vectors, and center of
  mass without appearing in ordinary races.

### Audio

- separate rolling, scrub, saturated slide, lockup, and surface layers per tire group;
- drivetrain load, free-rev, shift, differential/axle windup, and brake noise;
- contact sound selected by material, impulse, scrape speed, and chassis location;
- low-frequency load cue for players who cannot rely on haptics;
- Rift exposure and tool tension use distinct frequency ranges so neither masks tire information.

### Haptics

Controller and wheel feedback communicate front saturation, rear slip, surface texture, brake lock,
tool tether tension, impacts, and Rift proximity. Every haptic cue has visual and audio equivalents.

### Camera

The chase camera follows velocity and chassis attitude with separate damping. It exposes body roll
and yaw rather than cancelling them. FOV responds to air speed slowly; impacts move the camera in the
impulse direction with comfort limits. Camera shake never hides the first frames of a correction.

## 8. Kart Creator

The Kart Creator has two connected jobs:

1. express a visual identity;
2. make setup consequences understandable.

It opens on a live garage model with load paths and moving components. The player can switch between
**Quick Setup** and **Engineer Setup** at any time. Both edit the same underlying vehicle definition.

### 8.1 Build structure

```text
Vehicle family
├── Chassis: frame, wheelbase, track range, stiffness/compliance
├── Geometry: steering ratio, caster, camber, toe, ride height
├── Tires: compound, pressure, diameter, width
├── Suspension/frame: springs, dampers, bars, axle stiffness
├── Powertrain: unit, torque map, gearbox, final drive, differential/solid axle
├── Brakes: hardware, bias, cooling, ABS policy
├── Aero: body shell, wing/splitter, cooling openings
├── Mass: seat position, battery/tank, ballast location
├── Tool mount: attachment geometry and capacity class
└── Appearance: panels, paint, material, decals, wear state, sound character
```

Events use a transparent rule sheet: minimum mass, power/energy limit, tire class, width envelope,
tool capacity, damage policy, and permitted architecture. A build either passes or explains exactly
what must change.

### 8.2 Quick Setup

Quick Setup presents paired intents, each with an illustrated physical tradeoff:

- stable ↔ responsive;
- curb comfort ↔ platform control;
- acceleration ↔ maximum speed;
- braking stability ↔ rotation;
- wet security ↔ dry precision;
- tire preservation ↔ immediate grip.

Moving a control selects a legal combination of Engineer values. The preview never says one end is
“better.” It predicts behavior in plain language: “quicker initial rotation; more correction needed
on corner exit.”

### 8.3 Engineer Setup panels

#### Chassis

- family and homologated frame;
- wheelbase and track within the frame’s mounts;
- torsional stiffness/axle stiffness;
- seat and core position;
- ride height and rake where supported.

#### Steering and alignment

- steering ratio and maximum angle;
- Ackermann range;
- caster, static camber, and toe;
- bump-steer curve on suspended builds;
- controller steering map preview by speed.

#### Tires

- compound, construction, width, and diameter;
- cold pressure per axle or corner where rules allow;
- temperature window, expected warm-up, and wear estimate;
- contact-patch preview under representative loads.

#### Springs, dampers, frame, and bars

- spring rate, preload, travel, bump stop;
- bump and rebound damping;
- anti-roll distribution;
- Flex Kart frame/axle compliance equivalents;
- natural-frequency and travel warnings, described without demanding engineering knowledge.

#### Powertrain

- torque delivery preset or map points within event limits;
- gear ratios, final drive, auto-shift thresholds;
- clutch/coupling response;
- differential preload and locking or solid axle choice;
- thermal and energy prediction for the selected event.

#### Brakes

- bias, maximum pressure, pedal/input curve;
- cooling and regen blend;
- ABS target if allowed;
- predicted lock sequence on current tires and surface.

#### Aero and cooling

- downforce/drag trim;
- front/rear balance;
- cooling openings and their drag effect;
- ride-height sensitivity and damaged-state preview.

#### Ballast and tool mount

- ballast blocks placed on authored hardpoints;
- resulting mass, center of mass, and inertia change shown live;
- tool mount class and attachment point, which can affect tether moments and damage exposure.

### 8.4 Live prediction

Every edit updates:

- total mass and distribution;
- inertia visualization;
- steering geometry animation;
- tire load at static and selected dynamic scenarios;
- estimated acceleration, braking, maximum speed, and energy use;
- handling tendency at entry, steady corner, exit, curb, landing, and crosswind;
- event legality;
- confidence band based on the limits of the simplified prediction.

Predictions are educational approximations, not fake precision. The Test Track remains the final
answer.

### 8.5 Test Track

One button loads a compact loop containing:

- acceleration and brake markers;
- constant-radius skid pad;
- slalom;
- loaded sweeper;
- curb and bump lane;
- wet pad;
- jump/landing lane for eligible families;
- drafting drone and pushable hazard;
- tool test zone.

Changes can be applied from the pit without returning Home. The player can compare A/B setups using
a delta ghost and synchronized telemetry.

### 8.6 Appearance editor

Appearance never changes hidden performance. Functional body parts expose their aero/cooling effect
before color editing; visual variants within that part share identical physics. Controls include:

- panel set and fairing silhouette;
- primary/secondary/accent materials;
- authored decal shapes and placement zones;
- number/symbol mark with moderation-safe templates;
- wheel cover and hub appearance;
- tool casing style;
- clean, used, repaired, or patina presentation;
- engine/motor tone within an audibly equivalent class.

## 9. Scrutineering

Before a race, P.A.C.K. validates content version, event rules, mass properties, geometry limits,
energy/power, tire class, assists, and tool mount. The result is immediate:

- **Ready:** passes all rules;
- **Adjusted:** a permitted event preset will temporarily normalize named values;
- **Invalid:** specific issues and one-action fixes are shown.

Ranked competition uses homologated envelopes and may lock high-impact components while preserving
setup depth. Private rooms can allow experimental builds but receive unranked replay labels.

## 10. Balance doctrine

- balance the cost of a strength through the same physical system;
- keep tuning ranges narrow enough that a poor setup remains drivable;
- standardize parts in ranked play before adding opaque performance ratings;
- publish numeric rule sheets and patch notes for any physics-affecting change;
- preserve old deterministic replays with their original physics manifest;
- never use invisible per-player grip, power, or mass changes to compress the field.

## 11. Vehicle-model acceptance tests

The model is ready for production scaling only when it passes:

1. deterministic replay and rollback across supported CPU targets;
2. steady-state skid-pad curves across loads, compounds, and temperatures;
3. combined braking/cornering tests showing believable saturation;
4. weight-transfer and load-sensitivity validation;
5. curb, bump, landing, and frame-flex energy checks;
6. drivetrain acceleration, shift, wheelspin, and thermal tests;
7. draft, crosswind, and damaged-aero tests;
8. contact-at-offset tests with explainable yaw and damage;
9. assist tests proving every intervention stays within available actuator and tire limits;
10. blind playtests where players correctly identify meaningful setup changes.

