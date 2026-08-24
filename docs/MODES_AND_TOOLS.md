# P.A.C.K. — Modes, Rift Run, and Race Tools

## 1. Mode philosophy

Every mode should reveal a different consequence of the same vehicle simulation. Circuit asks for
repeatability. Endurance asks for mechanical sympathy. Open Stage asks for surface adaptation. Team
Haul asks players to coordinate forces. Rift Run turns position, contact, and recovery into survival.

Field size is specified per track variant and playlist after testing. No mode assumes a particular
maximum merely because the engine can spawn it.

## 2. Mode matrix

| Mode | Win condition | Contact | Damage | Race tools | Typical structure |
| --- | --- | --- | --- | --- | --- |
| Circuit | first legal finish | on or clean-rule variant | light | off / curated | 3–8 laps |
| Rift Run | last active driver or first through final escape | on | Rift integrity + light mechanical | curated physical set | advancing point-to-point elimination |
| Endurance | most distance, then finish order | on | full | utility only or off | timed race with pits |
| Open Stage | lowest elapsed time | limited by stagger | medium | utility only | point-to-point, mixed surface |
| Team Haul | deliver payload first | on | medium | team utility | checkpoint route with shared body |
| Relay | team completes all stints first | on | light/medium | curated | driver/kart baton zones |
| Time Attack | lowest validated time | ghost only | optional wear | off | solo sectors and ghosts |
| Test & Learn | complete lesson objective | configurable | configurable | selected lesson | controlled proving ground |

## 3. Circuit

Circuit is the clearest expression of racecraft and setup.

### Flow

1. Surface/weather preview and setup selection.
2. Scrutineering.
3. Grid formation with short collision protection in dense fields.
4. Standing or rolling start.
5. Checkpoint-valid laps with optional clean-driving rules.
6. Finish line ordered by deterministic crossing time and sub-tick interpolation.
7. Result, incident review, telemetry, and rematch.

### Variants

- **Open Circuit:** contact on, physical tools optional.
- **Clean Circuit:** responsibility penalties, tools off, strict rejoins.
- **Mixed Surface:** material transitions and weather matter.
- **Reverse/Alternate:** independently authored route, cameras, barriers, and recovery anchors—not a
  blindly reversed spline.
- **Pack Circuit:** wider starts, stream sections, and controlled confluences for larger fields.

## 4. Rift Run — battle royale

### 4.1 Fantasy

The track ahead is unstable and the Rift is consuming everything behind. Drivers cannot wait out a
safe zone. They must keep moving, defend their line, use physical tools, and decide when contact is
worth the risk. A shove near an edge can end a race; the same shove on a wide straight may simply
give the target a better line.

### 4.2 Win condition

Rift Run ends when:

- only one active driver remains; or
- surviving drivers reach the final escape gate, where deterministic finish order decides the winner.

The final gate prevents a cautious stalemate when a compact group survives every narrowing.

### 4.3 Elimination conditions

A driver is eliminated in either of two primary ways:

1. **Forced off:** the kart crosses an authored fall boundary or enters an unrecoverable void. The
   final impulse may come from another kart, a tool, a hazard, or the player’s own error.
2. **Rift failure:** the advancing wall catches the kart. Exposure damages Rift integrity and then
   disables the chassis.

Ordinary collisions do not directly drain a generic combat health bar. Their value is positional:
they change trajectory, damage visible components under the event rules, and expose a driver to an
edge or the wall.

### 4.4 The Rift wall

The Rift is represented by a deterministic progress coordinate along the course graph, plus a
physical-looking presentation surface. It trails the active field and advances according to an
authored phase curve.

```text
clear air
→ proximity warning
→ interference band
→ exposure band
→ structural failure
```

- **Proximity warning:** music thins, the rear-view edge glows, and HUD shows distance and closing
  speed.
- **Interference band:** mild aerodynamic buffet, static haptics, and reduced tool targeting clarity;
  the kart is still fully controllable.
- **Exposure band:** Rift integrity drains at a published rate. Deeper exposure increases drain.
- **Structural failure:** at zero integrity, the kart safely disassembles into a protected extraction
  bubble and the player becomes a spectator.

The wall never teleports. Phase accelerations are announced through course lighting, audio count-in,
HUD trajectory, and a visible pulse traveling forward before the speed change.

### 4.5 Phase structure

| Phase | Track character | Rift behavior | Player decision |
| --- | --- | --- | --- |
| Launch | broad lanes and several viable lines | held behind start | establish local space; tools locked briefly |
| Pressure | regular course width and safe recovery zones | steady advance | choose speed versus contact risk |
| First cut | one route closes after clear warning | short acceleration | commit early; avoid late squeeze |
| Fray | alternating wide fights and edge sections | speed reacts to authored timetable | use tools where geometry makes them valuable |
| Final narrowing | few lines, minimal recovery | high but predictable pressure | defend without sacrificing exit speed |
| Escape | short final sprint | wall caps behind finalists | finish or be last active |

The course does not pick a random safe circle. The wall and route script are deterministic for a
given event seed, making replays authoritative and allowing players to learn without eliminating
variety.

### 4.6 Rift integrity

Rift integrity is separate from detailed component damage so the cause of elimination is readable.

- first contact with the exposure band starts a short grace interval;
- integrity drains from exposure depth and time, not field position;
- escaping the wall stops drain after a brief cool-down but does not instantly refill integrity;
- rare course repair pads restore a fixed amount and create strategic conflict;
- Push can clear a path but cannot move the wall;
- Anchor Harpoon remains attached in the Rift, making rescue possible if the shooter is willing to
  tow the target—equal and opposite forces apply;
- result screens credit the final meaningful external impulse for a force-off without treating every
  scrape as an elimination.

### 4.7 Fairness rules

- launch protection prevents immediate pileup elimination;
- tools unlock only after the first spatial spread point;
- spawn/grid order uses qualification, rotating allocation, or symmetric heats—not purchase or
  account progression;
- every fall boundary is visually consistent and previewed during staging;
- no invisible kill volume inside an apparently recoverable surface;
- Push and contact impulses have mass-aware caps but preserve directional consequence;
- a driver cannot be chained by multiple Anchor Harpoons beyond the playlist’s constraint budget;
- prolonged network loss enters autopilot before removal; reconnect never rewinds other players;
- spectators receive delayed tactical information in competitive rooms to reduce coaching abuse.

### 4.8 Spectating and results

After elimination the camera first shows a two-second causal replay: wall depth or force vector,
contact point, and responsible tool/driver if any. The player can then follow party members, local
rivals, leaders, or a director camera. Result data includes survival time, furthest progress, clean
passes, successful force-offs, time in warning/exposure bands, and best recovery.

## 5. Endurance

Endurance turns the full vehicle model into strategy.

- timed events or fixed long distance;
- tire heat and wear, energy/fuel, brake heat, aero damage, and alignment matter;
- pit entry speed and line are physically enforced;
- repairs consume time based on damaged modules;
- solo driver, driver-swap team, and club relay variants;
- weather changes are event-scripted and forecast with uncertainty;
- tools are normally disabled or limited to non-targeted utility such as Grip Canister and Tow Line.

The pit UI offers three saved service plans plus live adjustments. Players never navigate a large
menu while driving.

## 6. Open Stage

A staggered-start, point-to-point test over asphalt, gravel, wet stone, sand, snow-like Rift ash, and
industrial surfaces. Players see a simplified route book before launch. Optional co-driver cues can
be visual, spoken, haptic, or combined.

Rules emphasize maintaining momentum and avoiding damage. Missing a gate adds time; a recovery adds
a fixed, visible penalty. Other drivers appear as non-colliding interval ghosts by default, though a
mass-start Trail variant can enable contact.

## 7. Team Haul

Teams move one physical payload—energy core, survey rig, water capsule, or rolling workshop—through a
route. Karts attach via tow lines or push against reinforced plates. The payload has mass, inertia,
friction, damage, and route constraints.

Roles emerge from builds rather than classes:

- high-torque tow kart;
- stable braking kart controlling descents;
- agile scout clearing hazards;
- Push-equipped defender;
- repair/support kart operating near the payload.

The mode teaches equal-and-opposite forces and makes teamwork visible.

## 8. Relay

Teams complete ordered stints. A physical beacon must cross the exchange zone while attached to the
next kart; a clean transfer preserves momentum, while a rushed transfer can bounce or miss. Variants
use one shared kart with driver/setup changes or multiple homologated karts. Relay supports compact
competitive events without requiring every team member to be on track simultaneously.

## 9. Time Attack and Test & Learn

Time Attack records deterministic input replay, physics manifest, track manifest, build, setup, and
validation flags. Players can race a translucent pose ghost, a racing-line ribbon, or no assistance.
Sector comparison can isolate braking, minimum speed, exit speed, energy, or tire use.

Test & Learn uses the same tracks and physics for focused lessons. It can freeze, reset, visualize
forces, and compare attempts, but it never awards stat advantages.

## 10. Race-tool system

### 10.1 Rules

Race tools are compact pieces of track equipment recovered from Tool Pods. A player carries one by
default. Each tool has:

- an aim or placement problem;
- a physical effect implemented through shared simulation concepts;
- clear anticipation and active-state silhouettes;
- at least one driving counterplay;
- bounded duration, force, constraint count, and target set;
- deterministic grant and activation state.

There is no global item roulette. Tool Pods show a category before collection—force, tether, surface,
or obstacle—and grant from the event’s small published pool using a deterministic seed. Competitive
events can use fixed alternating pod contents so route planning matters.

## 11. New physics-based tool list

### 11.1 Anchor Harpoon

**Action:** fires an aimed harpoon. On a legal kart hit, a cable attaches an anchor assembly at the
contact point. The anchor drops onto the surface, adding mass, rolling/drag friction, and a yaw moment.

**Skill:** lead the target and choose which side to hit.

**Counterplay:** break line of sight before impact; scrape the tether across a cutter bollard; use
Push on the anchor; drive so the anchor lifts briefly over a crest; reach a tool-release service strip.

**Limits:** no aggressive homing; one hostile anchor per target in standard rules; tether force and
solver iterations are capped; the cable cannot pass through world geometry.

### 11.2 Push

**Action:** emits a short, directed pressure wave from the kart. It applies a mass-aware impulse to
nearby karts, loose hazards, anchors, debris, and eligible payloads.

**Skill:** angle the cone to change a rival’s trajectory or clear a hazard without pushing it into
your own exit line.

**Counterplay:** increase distance; meet the wave head-on; use a heavy/stable build; shelter behind a
physical obstacle. Push does not erase incoming momentum or provide invulnerability.

### 11.3 Tow Line

**Action:** attaches a retracting line to an authored world point, teammate, payload, or—where rules
allow—rival. Retraction applies equal and opposite force.

**Skill:** pull through a wide arc, stabilize a teammate, or trade your momentum for a rescue.

**Counterplay:** change angle to load the shooter, cross a cutter, or Push the line’s midpoint
attachment. Hostile target use has a shorter duration than cooperative use.

### 11.4 Drag Chute

**Action:** launches a compact clamp that opens a chute behind a target, adding air-relative drag at
the hit point.

**Skill:** attach before a fast section or off-center to disturb yaw.

**Counterplay:** reduce air speed, use a sheltered line, reverse-load the chute through a tight turn,
or pass beneath an overhead tear bar. The chute is weak at low speed and strong in fast clean air.

### 11.5 Slick Canister

**Action:** lays a bright, finite strip that reduces available friction and transfers a fading amount
to tires that cross it.

**Skill:** place it where braking or combined load makes reduced friction consequential.

**Counterplay:** see and avoid it, straighten the kart before crossing, reduce combined braking/
cornering demand, or cover part of it with Grip compound.

### 11.6 Grip Canister

**Action:** lays a rough, high-friction compound. It can create a faster line, stabilize a repair zone,
or make a poorly aligned kart trip into unwanted rotation if crossed sideways at high load.

**Skill:** use it as help or as a physically honest trap.

**Counterplay:** cross at a controlled attitude; stay off its visibly textured patch; use Slick to
neutralize part of the area. Grip has a lower maximum area and shorter life than Slick.

### 11.7 Ballast Clamp

**Action:** launches a magnetic ballast block that attaches to an authored hardpoint on the target,
adding mass and shifting center of mass and inertia.

**Skill:** hit the outside of a kart before a sustained corner or add central ballast to your own kart
for a contact-heavy narrowing.

**Counterplay:** land a jump hard enough to exceed the clamp threshold, scrape the block on a removal
rail, or use Push at close range. Attachment point is visible and mechanically meaningful.

### 11.8 Spring Jack

**Action:** drops a compressed mechanical pad. The first eligible body loads its spring and receives
the stored impulse along the pad normal.

**Skill:** create a shortcut launch, upset a loaded rival, flip a loose obstacle, or recover a payload.

**Counterplay:** avoid the marked plate, cross slowly, hit it square with landing room, or trigger it
with a loose hazard first.

### 11.9 Ram Plate

**Action:** unfolds a reinforced front plate and temporarily shifts secured ballast forward. It
changes mass distribution, contact shape, and structural tolerance; it does not add phantom damage.

**Skill:** time a controlled push while preserving steering and braking room.

**Counterplay:** evade laterally, brake so the user overshoots, contact the unprotected side, or Push
before impact. The forward ballast makes the user less agile and can overload front tires.

### 11.10 Thrust Canister

**Action:** applies a finite, directional thrust through the kart’s mounted nozzle while consuming a
visible pressure charge.

**Skill:** manage wheel load and steering during thrust; feather it on exit rather than wasting force
in wheelspin.

**Counterplay:** force the user to turn, draft the accelerated kart, or make them deploy on a poor
surface. It adds force, not a fixed speed, and can destabilize a damaged or badly balanced build.

### 11.11 Roller Stack

**Action:** releases a strapped stack of deformable tires that rolls from the kart with inherited
velocity and angular momentum.

**Skill:** place a moving obstacle whose path can be predicted from road camber and contact.

**Counterplay:** Push it, strike it square at low relative speed, use it as temporary protection, or
choose another line. It never pops into existence under a target.

### 11.12 Brake Magnet

**Action:** throws a magnetic puck onto metal track infrastructure. Passing karts experience a short
eddy-current-like drag force proportional to speed; the puck also affects loose metal hazards.

**Skill:** place on a fast metal line where drag changes braking or jump distance.

**Counterplay:** use a non-metal route, approach slower, Push the puck, or exploit its effect to settle
the kart before a corner.

## 12. Tool balance categories

| Category | Tools | Primary physical verb |
| --- | --- | --- |
| Tether | Anchor Harpoon, Tow Line, Drag Chute | constraint / pull / drag |
| Force | Push, Spring Jack, Thrust Canister | impulse / sustained force |
| Surface | Slick Canister, Grip Canister, Brake Magnet | friction / speed-relative drag |
| Mass/contact | Ballast Clamp, Ram Plate, Roller Stack | mass / inertia / physical obstacle |

An event should use four to six tools, not all twelve. Rift Run’s initial pool is Anchor Harpoon,
Push, Ballast Clamp, Spring Jack, Ram Plate, and Roller Stack. Clean Circuit uses none. Open Circuit’s
recommended pool is Push, Drag Chute, Slick, Grip, and Thrust. Team Haul favors Tow Line, Push, Grip,
Spring Jack, and Ram Plate.

## 13. Distribution and anti-frustration

- Pod contents are never weighted by purchases, account age, or hidden engagement logic.
- Position-aware distribution, if used, selects tool **category** within a narrow published rule; it
  does not grant an unstoppable catch-up effect.
- Leading players receive tools with defensive but skillful uses rather than automatic shields.
- Targeted constraints show direction, tension, duration, and removal options.
- Repeated hostile effects use diminishing attachment duration and a short immunity window.
- A tool cannot activate unless all required physics bodies and deterministic IDs are registered.
- Replay and result views name the force and contact that changed the outcome.

## 14. Mode acceptance tests

Rift Run is ready when:

- players understand both elimination conditions before their first match;
- the wall is threatening without surprising teleportation;
- falling always matches visible geometry;
- players ahead of the wall cannot safely stop and grief indefinitely;
- a force-off feels attributable to contact, tool, track, and player decisions;
- field-size changes preserve density, phase timing, and route choices;
- spectators can explain why the elimination happened.

The tool system is ready when players can predict rough direction and severity from the scene alone,
and when every tool remains useful without functioning as a disguised stun or damage projectile.

