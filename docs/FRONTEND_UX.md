# P.A.C.K. — Front-End and UX Specification

## 1. UX goals

The interface should make a deep vehicle model inviting rather than intimidating. It must support
two valid player attitudes:

- “Put me in a good kart and let me race.”
- “Show me exactly why this setup behaves this way.”

Both use the same data and rules. Quick views translate; Engineer views expose. The interface has no
store entry, premium currency, season page, rotating reward carousel, or attention trap.

### Response targets

- returning player from title to a chosen race in under 30 seconds;
- Home to Test Track in two primary actions;
- setup validation appears within 100 ms after an edit where feasible;
- every race-affecting warning has text/icon, color, sound, and haptic options;
- no required action relies on a hold longer than an accessibility-configurable threshold;
- back/cancel always returns to the last stable state without discarding edits silently.

## 2. Information architecture

```text
Title / reconnect
└── Home Garage
    ├── Race
    │   ├── Quick race
    │   ├── Browse events
    │   ├── Private room
    │   └── Test & Learn
    ├── Kart Creator
    │   ├── Builds
    │   ├── Quick Setup
    │   ├── Engineer Setup
    │   ├── Appearance
    │   ├── Scrutineering
    │   └── Test Track
    ├── Mote
    │   ├── Appearance
    │   ├── Expression / voice
    │   └── Saved looks
    ├── Records
    │   ├── Driver Record
    │   ├── Track mastery
    │   ├── Replays and ghosts
    │   └── Engineering Licenses
    ├── Social
    │   ├── Party
    │   ├── Friends
    │   ├── Clubs
    │   └── Invites / moderation
    └── Settings
        ├── Controls and calibration
        ├── Assists
        ├── Accessibility
        ├── Audio / video / camera
        ├── Network
        └── Privacy
```

Desktop and console use the same hierarchy. Navigation adapts to safe area, pointer/controller, and
screen size without moving top-level concepts between platforms.

## 3. Global shell

### Header

Left: P.A.C.K. mark and current section. Center: Race, Kart Creator, Records, and Social. Right: party
state, network state, local Mote portrait, and Settings. There is no currency counter.

### Focus behavior

- native spatial navigation uses authored neighbors rather than screen-coordinate guessing;
- a screen opens with focus on its primary content, not the global header;
- switching pointer/controller preserves current selection;
- back closes the topmost overlay, then returns one hierarchy level;
- unsaved setup edits trigger Save / Discard / Continue editing;
- destructive actions require a clear confirmation; ordinary race entry does not.

### Visual language

- deep workshop blue-green surfaces, pale diagnostic cyan, coral danger, violet Rift state;
- angled cards imply direction but text baselines remain horizontal;
- thin force-line animations show cause and path, then settle;
- state uses icon, word, shape, and color together;
- large numerical telemetry uses tabular figures;
- Mote reaction adds warmth without replacing information.

## 4. First launch

```text
Accessibility quick start
→ display safe area / brightness
→ input device + remap shortcut
→ Mote seed look (editable later)
→ 90-second driving calibration
→ recommended assist profile with explanation
→ Home Garage
```

The driving calibration is playable, skippable, and replayable. It observes steering range, braking
comfort, camera motion preference, and whether the player benefits from stability or track-edge cues.
It never assigns a “skill” label.

Three starting presets:

- **Guided:** steering, brake, traction, stability, auto shift, strong cues.
- **Balanced:** light steering/brake support, auto shift, full cues.
- **Direct:** raw actuators except hardware calibration, optional manual shift.

Each preset shows precisely which assists it enables.

## 5. Home Garage

Home is a workshop, not a dashboard of obligations.

```text
┌─────────────────────────────────────────────────────────────────────┐
│ P.A.C.K.     RACE   KART CREATOR   RECORDS   SOCIAL       Party 2/4 │
├───────────────────────────────────────────┬─────────────────────────┤
│                                           │ NEXT DRIVE              │
│          LIVE KART + MOTE                 │ Shale Ribbon · Clear    │
│       current setup physically posed      │ Technical · 3 laps      │
│                                           ├─────────────────────────┤
│ “Every force has a consequence.”          │ SETUP NOTE              │
│ [ Choose race ]  [ Tune kart ]            │ Rear tires ran hot      │
│                                           ├─────────────────────────┤
│                                           │ PARTY / INVITES         │
└───────────────────────────────────────────┴─────────────────────────┘
```

The kart reflects the last real setup: ride height, alignment, tire, body damage cosmetic state, and
installed test tool. A small setup note comes from the last telemetry session and suggests one
experiment, not an engagement chore.

If a party member is editing, their card says “In Garage”; the leader may queue an event while they
finish. Race readiness never begins a hidden countdown.

## 6. Race browser

The first level asks what kind of pressure the player wants:

- Circuit;
- Rift Run;
- Endurance;
- Open Stage;
- Team Haul / Relay;
- Time Attack;
- Test & Learn.

Each mode card states win condition, contact, damage, tools, expected duration, and the current
playlist field size. Field size is ordinary metadata, not a hero number.

### Event detail

```text
┌──────────── Course preview / animated route map ────────────┐
│ RIFT RUN · THE FRAY                                         │
│ Win: last active or first through escape                    │
│ Field: 48 configured     Contact: full     Tools: curated    │
│ Surface: dry stone / metal     Rift phases: 6     ~12 min    │
├──────────────────────┬──────────────────────────────────────┤
│ Your kart            │ Rules / hazards / fall boundaries   │
│ Flex Kart · Valid    │ [ View phase map ] [ Tool pool ]     │
│ [ Change ]           │ [ Accessibility preview ]           │
├──────────────────────┴──────────────────────────────────────┤
│ [ Practice route ]                         [ Join event ]    │
└─────────────────────────────────────────────────────────────┘
```

The route preview animates the Rift wall along time and highlights permanent fall boundaries. Tool
details show effect, counterplay, and control. “Join event” is disabled only with a written reason.

### Private room

The owner can set:

- mode and track variant;
- field size within the tested limit for the host/server profile;
- laps/time/phases;
- grid method;
- collision and responsibility rules;
- damage policy;
- tool pool and pod distribution;
- vehicle family/rule envelope;
- assists policy;
- weather and deterministic event seed;
- teams, spectators, bots/test drivers, privacy, and join permissions.

Changing a high-impact setting updates the room summary and invalidates Ready states visibly.

## 7. Matchmaking and lobby

### Queue

Queue is an unobtrusive strip over Home or Kart Creator. Players may edit appearance and non-race
setups while waiting. A selected race setup is copied into a protected queued snapshot; subsequent
edits do not secretly change it.

The queue displays region, estimated search range, party size, selected event, and Cancel. It does
not show false precision for wait time.

### Assembly lobby

Once allocated:

1. show course, surface, rules, and actual field size;
2. fetch and validate content manifest;
3. show each party member’s connection/readiness without exposing every stranger as a card;
4. offer setup change until the lock deadline;
5. run scrutineering;
6. enter staging when the server epoch is confirmed.

For large fields, the lobby visualizes the pack as grouped Mote lights along the route. It does not
attempt a wall of hundreds of portraits.

## 8. Scrutineering

Scrutineering is a short confidence screen, not paperwork.

```text
BUILD CHECK                         EVENT ENVELOPE
✓ Content and physics manifest      Flex / Trail permitted
✓ Mass: 164 kg                      Minimum: 160 kg
✓ Tires: Sprint Medium              Medium or Hard
✓ Power and energy                  Within event limit
✓ Tool mount                        Class B
! Rear pressure                     Above wet recommendation

[ Auto-fit recommended setup ] [ Open Garage ]           [ Ready ]
```

Warnings describe likely behavior but do not block entry. Errors name the rule and provide a one-
action legal fix. Auto-fit preserves appearance and saves a temporary event copy.

## 9. Staging and start

The staging view moves from an overhead route/phase explanation into the kart. The player can check
controls, view nearby party slots, and open one concise rules overlay. Dense starts use lanes or
physical streams; the presentation camera never hides the first braking point.

Countdown accessibility supports visual pulses, tones, haptics, and reduced flashing. Control input
is accepted before launch and latched to the correct deterministic tick.

## 10. Standard race HUD

The default HUD shows only immediate driving information:

- speed, gear, and compact RPM/energy band;
- position and lap/sector;
- next course call where relevant;
- carried race tool, aim state, and attachment/cooldown;
- compact grip reserve indicator;
- damage/warning icons only while actionable;
- nearby party/rival markers with collision-safe placement;
- optional map for modes where route ambiguity matters.

```text
┌ Position 12/36 · Lap 2/4 ───────────────────── Sector delta +0.18 ┐
│                                                                  │
│                         TRACK VIEW                               │
│                                                                  │
│ Grip: front loaded                                  PUSH · ready │
│ [███████░░]                                         14 m cone    │
│                        126 km/h                                  │
│                       5,840 rpm · 4                              │
└──────────────────────────────────────────────────────────────────┘
```

“Grip reserve” is derived from combined tire-force usage and shown as a directional, not merely
numeric, signal. The player can replace it with tire temperatures, a simple traction light, or no
physics widget.

## 11. Rift Run HUD

Rift Run adds only survival-critical information:

- active drivers remaining;
- current phase and upcoming narrowing;
- Rift distance and closing speed;
- proximity/interference/exposure state;
- Rift integrity while damaged;
- fall-boundary edge treatment;
- tool tether direction/tension when attached.

```text
┌ 17 / 48 ACTIVE ──── RIFT 62 m · CLOSING 4.8 m/s ─── PHASE 4/6 ┐
│                                                               │
│                          TRACK VIEW                           │
│              rear edge grades violet as wall nears           │
│                                                               │
│ Grip: rear warm        126 km/h        ANCHOR HARPOON · 28 m  │
│ [███████░░]             4th            line clear             │
└───────────────────────────────────────────────────────────────┘
```

The Rift distance widget predicts time-to-contact only when course progress and relative speed make
the estimate reliable. During alternate routes it shows a confidence range. Exposure transforms the
same widget into an integrity bar; it does not open another panel.

## 12. Tool targeting UX

- a world-space arc, cone, line, or footprint shows the physical action;
- legal surfaces/targets receive a subtle shape highlight;
- predicted line collision is shown before firing where appropriate;
- aim assist changes selection tolerance, not projectile physics after launch;
- hostile attachment shows point, force direction, tension, and removal opportunities;
- audio pitch rises with tether load and warns before break;
- look-back targeting uses a dedicated camera composition without reversing steering.

## 13. Pause, disconnect, and recovery

Online pause does not stop simulation. The overlay keeps a reduced live view and offers Resume,
Controls, Accessibility, Audio, Camera, Report, and Leave. Confirmed Leave explains result impact.

On disconnect, a banner shows reconnection state and whether deterministic autopilot owns the kart.
Successful recovery returns control at a safe tick with a short input handoff. No full-screen error
appears while reconnect attempts remain viable.

Recovery request shows the anchor position and time/position cost. In Rift Run, a crossed fall
boundary changes the message to “Eliminated: left recoverable course,” never a disabled recovery
button without explanation.

## 14. Results and learning

Results lead with outcome, then one useful story.

```text
FINISH 6 / 36                    +3 from grid
Best moment: recovered 18° slide after contact, Sector 3

Race timeline  ──● impact ─────▲ pass ─────● tire peak ─── finish

[ Watch incident ] [ Compare setup ] [ Rematch ] [ Continue ]
```

Tabs:

- **Summary:** finish, progress, team result, clean passes, tools, penalties.
- **Race story:** authored incident timeline from deterministic replay.
- **Driving:** braking, minimum speed, slip, steering corrections, grip use.
- **Machine:** tire temperatures/wear, damage, energy, aero, tool loads.
- **Comparison:** personal best, selected friend/ghost, setup A/B.

There is no reward-opening sequence. Permanent accomplishments, if earned, appear as a concise
record update with the exact completed requirement.

## 15. Kart Creator screen flow

```text
Build list
→ choose/create/duplicate
→ family + event target
→ Quick Setup or Engineer Setup
→ appearance
→ live validation
→ Test Track
→ review telemetry / compare
→ save named setup
→ select for event
```

### Main layout

```text
┌ Parts ─────────┬────────────── Live kart ──────────────┬ Setup ─────┐
│ Chassis        │  rotate / isolate / load animation   │ Caster 8°  │
│ Geometry       │                                      │ Camber -1° │
│ Tires          │  click wheel → contact patch view    │ Toe .1 out │
│ Powertrain     │                                      │            │
│ Brakes         ├──────────────────────────────────────┤ Prediction │
│ Aero           │ mass · distribution · peak g · legal│ Stable...  │
│ Ballast        │                                      │            │
│ Appearance     │ [Undo] [A/B] [Telemetry]             │ [Test]     │
└────────────────┴──────────────────────────────────────┴────────────┘
```

### Interaction rules

- selecting a component animates it in place and dims unrelated bodywork;
- a setup edit can be undone/redone across panels;
- A/B stores a temporary comparison without creating duplicate files;
- every slider displays unit, legal range, current value, and default marker;
- keyboard/controller changes use fine/coarse steps;
- “Why?” opens a one-paragraph cause/effect explanation and a short animation;
- predicted changes use direction and confidence, not fabricated decimal lap time;
- the player can lock chosen values before applying Quick Setup elsewhere;
- appearance changes remain available even when performance rules are locked.

## 16. Mote Creator

The Mote Creator uses a full-body turntable plus grouped controls for Shape, Material, Pattern, Core,
Face, Ears, Hands, Voice, and Workshop Gear. Randomize operates per group and preserves locked choices.
Extreme silhouette controls remain inside gameplay-safe bounds. A small kart-seat preview checks ear
and hand visibility.

## 17. Records and replay viewer

The replay browser filters by course, mode, date, personal best, friend, club, and saved incident.
Each replay shows its physics/content manifest and whether it remains leaderboard-valid.

Replay controls:

- play/pause, frame step, speed, timeline scrub;
- driver, chase, trackside, overhead, and free cameras;
- optional input display;
- tire/load/force overlay;
- contact impulse and tool constraint visualization;
- compare ghost and split view for setup analysis;
- export a short clip through platform capture where supported.

## 18. Accessibility

### Visual

- complete UI scale and safe-area control;
- text size presets independent of HUD scale;
- high-contrast and reduced-transparency modes;
- color-vision-safe palettes with shape/pattern redundancy;
- reduced flash, particle density, camera shake, motion blur, and FOV motion;
- center reticle, horizon lock strength, and cockpit/chase comfort presets;
- subtitles and closed captions for mechanical, Rift, and tool cues.

### Motor

- full remapping and duplicate binding;
- toggle/hold options;
- one-handed controller presets;
- steering, trigger, and stick curves/dead zones;
- auto acceleration/brake, auto shift, steering guide, stability support;
- adjustable tool aim assist and recovery hold;
- menu repeat delay and rate.

### Audio/cognitive

- separate tire, drivetrain, impact, tool, Rift, speech, music, and UI buses;
- visual/haptic equivalents for essential sounds;
- simplified HUD preset;
- course-call timing and verbosity;
- persistent control hints by choice;
- practice version of every competitive mode;
- clear language mode that avoids unexplained engineering terms.

## 19. Error states

Errors say what happened, what was preserved, and the next safe action.

- **Content mismatch:** identifies required event content; returns to lobby with setup preserved.
- **Build invalid:** names component/rule and offers temporary legal fit.
- **Server allocation failed:** preserves party and queue selection; retry/change region/cancel.
- **Rebuild failed:** spectator fallback while recovery retries; no false local continuation.
- **Replay incompatible:** opens metadata and presentation-only approximation, never submits a record.
- **Storage full:** protects active build and offers manage/export; never silently overwrites.

## 20. UX validation plan

Test with new, arcade-racing, sim-racing, accessibility-dependent, and high-level competitive players.
Measure:

- time to first race and first valid custom setup;
- ability to state Rift Run elimination rules;
- correct interpretation of grip, tool, and damage cues;
- navigation errors with controller, keyboard, pointer, and one-handed presets;
- setup-change prediction before and after test driving;
- HUD glance time in compact and large fields;
- motion comfort during contact, jumps, and Rift exposure;
- whether result telemetry motivates one understandable experiment.

The front end is successful when players spend their attention on driving and learning, not on
finding systems or servicing an economy.

