# P.A.C.K. — Game Design

## 1. High concept

P.A.C.K. is a physics-accurate competitive kart racer with the inviting readability of a party
game and the mechanical expression of a serious driving game. Players race as Motes—curious,
compact beings who build improbable vehicles from modular technology recovered around the Rift.

The fantasy is not “press a drift button and watch a canned move.” It is:

> I understood what the kart was doing, made a deliberate correction, and turned a chaotic
> collision into a brilliant recovery.

That sentence governs handling, camera, UI, level design, tools, sound, replay, accessibility, and
online architecture.

## 2. Audience and promise

P.A.C.K. is for players who enjoy the immediacy of kart racing but wish the vehicles had more
truth. A first-time player can accelerate, brake, steer, recover, and have fun in one lap. An
experienced player can discuss tire temperature, axle stiffness, brake bias, slip angle, gearing,
line pressure, and why the same corner behaved differently in traffic.

The game makes four promises:

- **Inputs are legible.** The kart responds promptly; filters never create mush.
- **Outcomes are explainable.** Grip loss, spins, impacts, and failures have visible causes.
- **Depth is optional, not hidden.** Quick Setup offers meaningful choices while Engineer Setup
  exposes the model.
- **Competition stays physical.** There is no invisible speed rubber-banding, teleporting hit
  resolution, or tool that ignores mass and contact.

## 3. What P.A.C.K. is—and is not

P.A.C.K. is:

- a circuit, endurance, stage, team, time-attack, and battle-royale racing game;
- a vehicle-building and setup game;
- a social game in which contact can be strategic without becoming opaque;
- a deterministic online physics game designed around UNDPWR;
- an original world with its own characters, visual grammar, terminology, and silhouette language.

P.A.C.K. is not:

- a clone of an existing mascot racer;
- a pure simulator requiring specialist hardware;
- an arcade chassis with decorative telemetry;
- a fixed-hundreds-player product promise;
- a storefront, battle pass, season calendar, or monetization loop disguised as progression.

## 4. Product pillars

### 4.1 Feel the machine

The player senses front-tire saturation through steering, audio, camera, and tire marks. A rear
impact changes yaw because of its contact point. A heavy tool changes inertia. Drafting changes
closing speed. Setup changes are small enough to remain learnable and large enough to matter.

### 4.2 Easy intent, deep consequence

The default control set is accelerate, brake/reverse, steer, tool, look back, reset/request recovery,
and optional clutch/shift. Accessibility assists translate intent into physically valid control
actions. They do not silently alter race position or grant grip outside the tire model.

### 4.3 The pack is the opponent

Opponents create wakes, blocked sightlines, moving braking points, tool hazards, and contact risk.
Track widths deliberately breathe: wide decisions compress into narrow consequences, then open into
recovery space. Large fields are organized into readable local contests without pretending the rest
of the field does not exist.

### 4.4 Tools obey the world

Every race tool uses one or more shared physical verbs:

- push or pull;
- add or remove mass;
- add drag;
- change available friction;
- create a constraint;
- place a physical obstacle;
- redirect momentum.

The tool’s animation visualizes its force and its counterplay. Nothing is a homing damage spell.

### 4.5 Player experience first

Features earn their place by improving play, expression, learning, accessibility, community, or
craft. The design has no currencies, randomized reward economy, paid track split, recurring season
obligation, or scarcity timer. Progression is a record of what a player has learned and achieved.

## 5. Moment-to-moment driving loop

Every few seconds the player cycles through:

1. **Read** the road, surface, traffic, tire state, and nearby forces.
2. **Commit** to a line, braking point, draft, pass, or controlled contact.
3. **Load** the chassis through braking, steering, throttle, elevation, or contact.
4. **Manage** grip and rotation at the limit.
5. **Act** with a tool only when its geometry and consequence are favorable.
6. **Recover** momentum and mechanical stability.
7. **Learn** from immediate feedback and post-race telemetry.

Good play is not simply maximum speed. It is maintaining options while the pack removes them.

## 6. Session loop

```text
Home Garage
  → choose event and rules
  → choose kart + saved setup
  → scrutineering and surface preview
  → grid / staging area
  → race
  → result + replay moments + telemetry lesson
  → test, retune, rematch, or choose another event
```

The shortest loop—from Home to driving—takes fewer than 30 seconds for a returning player. The
deep loop can include setup comparison, ghost overlays, and a controlled test run.

## 7. The Motes

### 7.1 Character premise

Motes are small beings condensed from harmless remnants shed by the Rift. They are instinctive
builders: each perceives mechanical forces as color, vibration, and rhythm. Racing is their way of
mapping a changing world and proving that apparently chaotic forces can be understood.

There is no fixed hero roster. The player creates one Mote identity and can save additional looks.
This avoids character balance politics and makes the kart—not a licensed personality—the star.

### 7.2 Silhouette rules

- soft kite- or seed-shaped body, roughly one-and-a-half heads tall;
- two long ribbon ears that show speed and lateral load;
- detached, floating glove-like hands held by a subtle energy link;
- one luminous chest core that reflects vehicle state;
- short face with two eyes and a tiny mouth; no human nose;
- velvet, felt, leaf-fiber, stone-dust, or translucent finishes;
- broad range of non-human colors and patterns;
- no predominantly yellow worker-creature design, denim uniform, goggles-as-identity, or mimicry of
  an established mascot silhouette.

### 7.3 Expression system

Motes communicate without lengthy dialogue. Ear position, body squash, hand pose, eyes, core glow,
and short harmonic chirps convey anticipation, load, surprise, focus, relief, and delight. Their
animations are presentation-only and may exaggerate physics, but never conceal wheel or chassis
behavior.

### 7.4 Customization

The Mote Creator controls body geometry within one recognizable species, material, two-color pattern,
core color, eye shape, ear tips, hand style, voice timbre, driving emotes, and workshop outfit.
Cosmetic items are earned through explicit accomplishments, track discovery, engineering tests, and
community challenges with permanent requirements. Nothing affects collision, mass, camera, or stats.

## 8. World premise

The Rift is a spatial fracture that rearranges terrain and exposes strange materials. Motes built a
network of raceways to survey its movement. Courses are therefore infrastructure with a purpose:
calibration roads, mineral transport lines, airborne research bridges, flood-control channels, and
abandoned manufacturing loops.

This gives P.A.C.K. a coherent reason for impossible routes while preserving physical surfaces.
Tracks may bend through exotic geography, but wheels still need contact, ramps still launch based on
velocity, and walls still return forces.

## 9. Track themes

### 9.1 Shale Ribbon

A mountain proving ground carved into layered slate. Cambered hairpins, rockfall, dust over polished
stone, tunnel temperature shifts, and guardrails that deform visibly. It teaches braking load,
surface contamination, and off-camber patience.

### 9.2 Brassroot Works

A living factory where tree roots have grown through old conveyors and foundries. Moving belt
sections add or subtract ground speed; pendulum cranes create predictable timing hazards; hot metal
changes tire temperature. Alternate routes trade distance for surface consistency.

### 9.3 Cloudspill Aqueduct

A high-altitude water network with wet concrete, crosswind, spray, drainage grooves, and exposed
bridges. It teaches hydroplaning thresholds, aero sensitivity, and drafting risk in low visibility.

### 9.4 Glass Dunes

A desert vitrified by earlier Rift activity. Sand migrates across a hard glass line, producing abrupt
friction transitions. Solar fins create intermittent shade and thermal cycles. Long sweepers reward
tire management rather than one-frame reactions.

### 9.5 Undercoil Transit

An underground freight system built around magnetic lifts and helical descents. Metal floor plates,
service gravel, echo-based audio cues, compression zones, and banked tunnels make mechanical sound
central to racing.

### 9.6 The Fray

A shifting network on the Rift perimeter, used primarily for Rift Run. The energy wall consumes
route pieces behind the field while ahead-facing mechanisms open, fold, and reconnect based on a
deterministic event script. The track never changes without warning; lights, sound, and geometry
telegraph each transition.

## 10. Track design grammar

Every course uses five spatial beats:

1. **Spread:** width and multiple lines establish local rivals.
2. **Read:** a long view exposes the next physical problem.
3. **Commit:** braking, surface, elevation, or a narrowing removes easy options.
4. **Consequence:** contact and line choices resolve without arbitrary track traps.
5. **Recover:** space exists to catch a slide, rejoin, or change strategy.

Large-field layouts can use parallel physical streams that rejoin at controlled confluences. These
streams are a course feature, not a way to advertise a particular count. A playlist chooses a field
size whose density keeps each beat readable.

## 11. Player-count philosophy

The design uses **field size**, not a branded number.

| Experience band | Provisional field | Design purpose |
| --- | ---: | --- |
| Focus | 2–16 | setup learning, close racecraft, time comparison |
| Pack | 16–64 | the intended social/competitive core |
| Mass field | 64+ | spectacle and emergent traffic, enabled only where validated |

These are design bands, not platform commitments. The final maximum is the largest count that passes
all of the following at once:

- stable deterministic simulation and rollback on target server hardware;
- responsive prediction on the minimum client specification;
- acceptable bandwidth under hostile input and correction patterns;
- readable racing, usable starts, and meaningful local decisions;
- presentation frame time with representative Motes, karts, tools, debris, and effects;
- matchmaking health for the required regions and skill bands.

If any gate fails, the field is reduced or the playlist is redesigned. Vehicle fidelity is not
quietly removed to preserve a marketing number.

## 12. Progression without an economy

P.A.C.K. tracks mastery rather than spending power.

### Driver Record

A permanent record of circuit finishes, clean passes, recovery quality, Rift Run placements,
endurance stints, personal records, accessibility settings, and favorite setups.

### Engineering Licenses

Short, replayable tests teach braking, weight transfer, tire temperature, mixed surfaces, recovery,
drafting, and each race tool. Passing a license unlocks deeper setup panels and optional cosmetic
workshop items. Competitive mechanical choices become available early; licenses teach them rather
than gate power behind grind.

### Track mastery

Each course has authored accomplishments: a clean lap, a target sector, a mixed-surface control test,
a no-reset finish, and a route discovery. Requirements are visible before play and never expire.

### Community records

Friends, clubs, platform, and global boards support validated deterministic replays. Players can
inspect setup categories when the creator permits it. There are no recurring chores or fear-of-
missing-out schedules.

## 13. Social play

- parties persist across Garage, matchmaking, result, and rematch;
- private rooms expose field size, collision rules, tool pool, damage, assists, weather, and track
  variants;
- clubs share time-attack ghosts, setup notes, and curated event presets;
- local split-screen is a target for compact modes subject to platform performance;
- quick communication uses route, pit, danger, draft, and tool-intent pings;
- voice and text are optional, separately controlled, and never required to understand rules.

## 14. Tone

The world is joyful, tactile, and a little dangerous. Impacts can be dramatic but are never cruel.
Karts bend, scrape, shed safe modular panels, and recover. Eliminated Motes emerge in a protected
observation bubble, annoyed for a beat and then fascinated by the remaining race.

Humor comes from mechanical cause and character reaction: an anchor skips twice before biting, a
Mote’s ears point straight forward under braking, or a ballast block makes a kart lean absurdly but
correctly. The game never mocks a player for using assists or finishing last.

## 15. Success tests

The design is working when players can:

- describe why they lost grip without opening a debug screen;
- feel a setup change within three representative corners;
- recover from contact through skill rather than a canned animation;
- predict what a tool will do before it lands;
- enter a race quickly without understanding setup theory;
- enjoy both a focused 12-driver circuit and a much larger field without the title promising either;
- finish a session talking about a physical incident they caused, survived, or understood.

