# Kart handling system: Unity port handoff

Snapshot: 2026-09-10. Stats schema `MODEL_VERSION = 1`; handling mapping `MAPPING_REVISION = 5`.

This document describes the working Python/OvPhysX tuner and the behavior to preserve in Unity. The Unity integration notes are a proposed port plan based on inspection of the existing project; the port itself has not been implemented or validated.

## What the user approved

The target is Mario Kart-like arcade handling with real vehicle physics and collisions. The initial problems were sluggish launches and poor control above 40 km/h. The user explicitly approved an exposed arcade assistance layer to make the game stats produce predictable, enjoyable effects.

The accepted behavior is:

- Default 100 cc: about 70 km/h and roughly two seconds from 0 to 40 km/h.
- Normalized sliders have noticeable effects. Acceleration, braking and grip become deliberately extreme near 1, while the established midpoint remains usable.
- At 100 cc, speed stat 0.5, grip 1 and assists 1, the kart can negotiate the bundled oval at full throttle while steering. Acceleration may also be 1.
- Forward/backward pedals brake before changing direction, without requiring a button release.
- Controlled drift earns an automatic mini-turbo. A separate handbrake produces a much sharper tail-out slide.
- Boost has a strong kick, higher speed allowance and obvious visual feedback.
- **Current manual boost behavior:** hold the button to spend stored boost; release it to refill from the current level. Any remaining charge is usable immediately. There is no cooldown or minimum activation threshold.
- Manual driving and repeatable automated tests share the same controller and physics.

The goal is to preserve these measured outcomes and controls. Matching only the exported USD vehicle parameters will not reproduce the accepted handling: much of it lives in the runtime controller.

## Project and source map

Tuner root: `C:/Git/PACK/ovphysx_tuner`.

| Source, relative to tuner root | Responsibility |
| --- | --- |
| [kart_tuner/model.py](kart_tuner/model.py) | Validated stats, versioned profiles, stat-to-physical-value mapping |
| [kart_tuner/controller.py](kart_tuner/controller.py) | Pedals, steering, direction, drift, boost fuel, handbrake, force/torque assists and per-step telemetry |
| [kart_tuner/scene.py](kart_tuner/scene.py) | Actual tuned USD overrides and default scene path |
| [kart_tuner/backend.py](kart_tuner/backend.py) | Native state, vehicle commands, rear tire edits, world-space wrench application and simulation step |
| [kart_tuner/experiments.py](kart_tuner/experiments.py) | Fixed input scenarios shared with the live test mode |
| [kart_tuner/telemetry.py](kart_tuner/telemetry.py) | CSV/JSON recording, summaries and interactive HTML reports |
| [kart_tuner/oval_check.py](kart_tuner/oval_check.py) | Real-track, full-throttle two-lap acceptance driver |
| [kart_tuner/ui.py](kart_tuner/ui.py) | Sliders, profile controls, keyboard input, fixed-step accumulator and HUD |
| [kart_tuner/effects.py](kart_tuner/effects.py), [kart_tuner/view3d.py](kart_tuner/view3d.py) | Visual feedback and lightweight mesh rendering |
| [tests/test_native.py](tests/test_native.py), [tests/test_controller.py](tests/test_controller.py) | Behavioral acceptance and controller edge cases |

The bundled scene is [assets/KartRoundTrack/KartRoundTrack5.usda](assets/KartRoundTrack/KartRoundTrack5.usda). It sublayers the adjacent `KartRoundTrack.usda`, which contains geometry, physics and materials. Three referenced textures are in the adjacent `Textures/` directory. Keep that folder together. The tuner no longer needs the old `UNITY_PACK/Assets/PACK/IsaacSim/KartRoundTrack` directory.

Each trial creates a USD override under `runs/`, then composes it over the bundled scene. **Read `scene.py` and the composed overrides when transferring vehicle values.** The underlying `KartRoundTrack5.usda` still contains the old sample-derived baseline, including a 1,800 kg vehicle; arcade mode overrides that to 185 kg and changes the drivetrain, suspension and tires. Baseline mode exists only for comparison.

## Architecture and simulation contract

```mermaid
flowchart LR
    S[Normalized stats] --> M[Map to Tune]
    M --> V[Native vehicle configuration]
    M --> C[Stateful kart controller]
    I[Manual or scripted input] --> C
    P[Native body and wheel state] --> C
    C --> A[Commands, tire edits, forces and torques]
    A --> X[One native PhysX step]
    V --> X
    X --> P
    P --> T[Telemetry and presentation]
```

The reference uses Python 3.12, `ovphysx==0.5.11`, OvStage and CPU PhysX with one simulation thread. It does not require Isaac Sim or Kit. USD composition and vehicle/collision simulation are native; the top view and flat-shaded 3D view are separate presentation code.

Physics runs at **120 Hz: `dt = 1/120` seconds**. Reset constructs a fresh controller and settles the vehicle for 120 neutral steps before recording. Native operations and stage edits are serialized; OvStage writes use increasing ordinals. A Unity implementation needs the same command-before-step/read-after-step contract, rather than OvStage's particular synchronization mechanism.

Each controller tick performs these operations in order:

1. Read the previous completed native body and wheel state; refresh road proximity every fourth tick.
2. Resolve directional pedals and update the commanded gear if needed.
3. Advance mini-turbo time, update drift state and manual boost fuel, and choose the active boost source.
4. Update handbrake state, rear tire stiffness and smoothed steering.
5. Calculate native throttle/brake/steer commands and bounded world-space forces/torques.
6. Apply commands and the wrench, step native physics once, then read the resulting state.
7. Record telemetry and update visual feedback using simulation time.

Do not add another owner that independently advances the same physics scene. Rendering frame rate must not determine input smoothing, boost consumption, drift charge or recovery. The dashboard caps catch-up at 12 fixed steps per frame and records slow frames; a slow machine slows simulation rather than increasing `dt`.

## Stats contract and mappings

Profiles store this schema. Values other than `engine_cc` must be finite numbers in `[0,1]`; booleans are rejected. Engine classes are 50, 100, 150 or 200. The class is a game speed category, not simulated engine displacement.

```json
{
  "model_version": 1,
  "stats": {
    "engine_cc": 100,
    "top_speed": 0.5,
    "acceleration": 0.5,
    "braking": 0.5,
    "steering": 0.5,
    "grip": 0.5,
    "drift": 0.5,
    "boost": 0.5,
    "assists": 1.0
  }
}
```

`profiles/100cc.json` is the default. `profiles/100cc_max_grip.json` sets **acceleration 1 and grip 1**, with other handling stats at 0.5 and assists 1. `profiles/last.json`, when present, is a user save and is not the canonical default.

For the formulas below, `a`, `b`, `s`, `g`, `d`, `q` mean acceleration, braking, steering, grip, drift and boost stats. Define `H(x) = max(0, 2*x - 1)^2`. This deliberately adds extra strength only above 0.5.

| Mapped value | Current formula |
| --- | --- |
| Top speed, km/h | `{50:50, 100:70, 150:90, 200:110}[engine_cc] * (0.8 + 0.4*top_speed)` |
| Drivetrain acceleration parameter, m/s² | `(3.2 + 5*a + 6*H(a)) * (engine_cc/100)^0.18` |
| Brake design deceleration, m/s² | `5 + 8*b + 15*H(b)` |
| Lateral acceleration budget, m/s² | `6 + 9*g + 20*H(g)` |
| Steering response | `3 + 8*s` |
| Lateral recovery response | `2 + 5*g + 8*H(g)` |
| Drift target angle, degrees | `12 + 18*d` |
| Tire friction coefficient | `1.4 + 1.6*H(g)` |
| Tire lateral stiffness multiplier | `1 + H(g)` |
| Upright response | `14 * max(H(g), H(a), H(b))` |
| Extra launch assistance, m/s² | `6*H(a)` |
| Extra braking assistance, m/s² | `12*H(b)` |
| Sustained boost assistance, m/s² | `12 + 20*q` |
| Additional boost kick, m/s² | `10 + 14*q`, fading over 0.25 s |
| Full boost fuel capacity, seconds | `1.2 + 1.2*q` |
| Boost speed allowance, km/h | `20 + 30*q` |
| Handbrake slide target, degrees | `32 + 12*d` |

Gearing and torque are calculated together:

```text
gearRatio = 720 * 0.4750004 / ((topSpeedKph / 3.6) * 1.20)
peakTorqueNm = 185 * launchAccel * 0.4750004 / (gearRatio * 0.92) * 1.65
serviceBrakeTorqueNmPerWheel = 185 * brakeDecel * 0.4750004 / 4 * 1.2
```

The 1.65 torque compensation was selected from measured launch behavior. At the default 100 cc speed setting, gear ratio is about 14.6572; peak torque is about 61.29 Nm at acceleration 0.5 and 152.69 Nm at 1. Service brake torque is about 237.26 Nm per wheel at braking 0.5 and 738.15 Nm at 1.

Keep `model_version` separate from `mapping_revision`. Profile JSON currently stores the former; telemetry stores both. The random profile generator uses a seeded Python RNG, choosing each handling stat in `[0.15,0.85]` rounded to three decimals, and leaves assists at 1. Reuse exported profiles for cross-language comparisons; a C# RNG with the same seed need not produce the same profile.

## Physical vehicle setup

Use the bundled layers for complete collision geometry, wheel ordering, filtering and inherited attributes. These are the main tuned values authored by `scene.py`:

| Property | Value |
| --- | --- |
| Coordinates and gravity | Metres; Y up; local +Z forward; gravity `(0,-9.81,0)` |
| Chassis mass | 185 kg |
| Local center of mass | `(0, -0.2345362, 0)` m |
| Diagonal inertia, local X/Y/Z | `(112.9019, 127.4053, 48.00573)` kg·m² |
| Wheelbase / wheel radius | 2.014 m / 0.4750004 m |
| Maximum steering angle | 29 degrees |
| Wheel order | 0 front left, 1 front right, 2 rear left, 3 rear right |
| Drivetrain | Engine drive, rear wheels 2 and 3 driven, front steering |
| Transmission | One forward ratio and reverse; USD ratios `[-1,1]`, mapped ratio scale, zero switch time, explicit direction commands |
| Engine maximum angular speed / inertia | 720 rad/s / 0.12 kg·m² |
| Engine damping: full throttle / zero throttle engaged / disengaged | 0.02 / 0.08 / 0.08 |
| Engine normalized torque curve | `(0,1), (0.8,1), (1,0.7)` |
| Clutch strength | 20 |
| Vehicle high/low speed substep counts | 3 / 3 |
| Wheel mass / inertia / damping | 6.5 kg / 0.7332824 kg·m² / 0.15 |
| Tire longitudinal stiffness | 12,000 |
| Tire friction-versus-slip points | `(0,1), (0.15,1.05), (1,1)` |
| Rear handbrake torque | 1,200 Nm per rear wheel |

| Suspension/tire property | Front, per wheel | Rear, per wheel |
| --- | --- | --- |
| Suspension frame X | Left -0.809; right +0.809 m | Left -0.809; right +0.809 m |
| Suspension frame Y / Z | -0.5043584 / +0.934254 m | -0.4982391 / -1.079746 m |
| Spring strength / damping | 11,000 / 1,200 | 8,750 / 1,000 |
| Travel | 0.07 m | 0.08 m |
| Sprung mass | 49.59112 kg | 42.90888 kg |
| Tire rest load | `49.59112 * 9.81` N | `42.90888 * 9.81` N |
| Lateral stiffness graph | `(1.25, 6500 * stiffnessScale)` | `(1.25, 8000 * stiffnessScale)` |

These suspension-frame coordinates are the authored native values. Verify the destination plugin's body/COM frame convention before copying them into an Inspector field.

Native forces and torques use world coordinates. The reference applies the force at world COM to avoid unintended pitch/roll leverage; it applies the calculated torque separately. Use force/torque mode once per physics step, without pre-multiplying by `dt` if the native API integrates the force. Pose and velocity replacement are reserved for reset, not normal driving.

## Measurements and grounded state

The controller derives these quantities from native chassis state:

```text
speedKph       = length(worldVelocity.xz) * 3.6
forwardMps     = dot(worldVelocity, bodyForward)
sideMps        = dot(worldVelocity, bodyRight)
signedSpeedKph = forwardMps * 3.6
slipDeg        = degrees(atan2(sideMps, max(abs(forwardMps), 0.5)))
upright        = dot(bodyUp, worldUp)
yawRate        = worldAngularVelocity.y
```

The adapter uses quaternion storage XYZW. Normal steering/yaw calculations use radians; the native normalized steer command is smoothed steering angle divided by the 29-degree maximum. Test the sign explicitly: D/right at forward speed produces positive yaw in the reference; reverse motion produces the opposite yaw for the same steering input. Do not carry the old Isaac controller's sign inversion into the arcade port.

Road proximity is a practical guard, not a solver contact flag. Every fourth tick, each wheel casts down from wheel center minus 0.35 m in world Y, over 0.22 m. A hit counts if distance exceeds 0.02 m and normal Y exceeds 0.5. This rejects the zero-distance self-hit. At least two wheel hits and `upright > 0.55` enable grounded assists. Native collision response still runs when the assists are disabled. The Unity adapter may use better contact telemetry, but first check that changing this gate does not change behavior at curbs or on landing.

## Runtime behavior to preserve

### Directional pedals, launch and braking

The forward and backward inputs are pedals, not direct throttle and brake outputs. Both held together apply braking and do not request a direction change. Releasing both coasts in the current gear. A held opposite pedal brakes until total horizontal speed stays at or below **0.54 km/h for 0.05 s while grounded**, then selects the requested direction and accelerates without requiring a release. Sideways sliding and airborne motion do not qualify as stopped.

The controller also brakes if movement opposes the requested direction by more than 0.15 m/s, such as after a collision. Reverse has a 20 km/h cap and native throttle multiplier 0.45. Braking test scenarios set `brake_only=True` so a stopping trial does not subsequently reverse.

Native throttle tapers over the final 0.7 km/h before the current cap. Service braking or handbrake cuts native throttle. High-end launch assistance adds `mass * launchAssist * appliedThrottle * assists` along the commanded travel direction. High-end braking assistance opposes measured horizontal velocity and is limited to `mass * min(brakeAssist * brake * assists, speedMps/dt)` so it cannot pull the vehicle through zero.

Above the speed cap, a grounded soft governor opposes horizontal motion with acceleration `min(8, (speedKph-capKph)/3.6 * 4)` m/s². It removes overspeed through physics. **The governor is not multiplied by the assists slider.** Assists 0 also retains native tire/drivetrain tuning and throttle taper; it is not the old baseline mode.

### Steering, grip and recovery

The steering envelope decreases with the square of speed:

```text
steeringLimit = min(radians(29), atan(lateralBudget * 2.014 / max(speedMps^2, 0.25)))
targetAngle  = turnInput * steeringLimit
slewRate     = radians(29) * (steerResponse if rawSteer != 0 else 2*recoveryResponse)
steerAngle   = MoveTowards(steerAngle, targetAngle, slewRate*dt)
desiredYaw   = forwardMps * tan(steerAngle) / 2.014
yawTorqueY   = 127.4053 * clamp((desiredYaw-yawRate)*steerResponse, -7, 7) * assists
```

During normal grip driving, target lateral velocity is zero. Lateral recovery applies body-right force equal to `mass * clamp((targetSide-sideMps)*recoveryResponse, -lateralBudget, lateralBudget) * assists`. Drift and handbrake change the lateral target and use response 3 instead.

At grip 1, lateral budget is 35 m/s², recovery is 15, friction is 3 and lateral tire stiffness doubles. At 70 km/h, permitted steering grows from about 3.20 degrees at grip 0.5 to 10.56 degrees at grip 1. A 20 m radius corner at this speed requires about 18.9 m/s² of centripetal acceleration. Both native traction and the steering/force assists matter.

High grip, acceleration or braking also enables bounded upright assistance. Response is at least 14 while boosting or during the 0.5 s handbrake recovery period. With `up = cross(forward,right)` and angular velocity excluding Y:

```text
angularAccel = cross(up, worldUp)*response^2 - 2*response*tiltAngularVelocity
uprightTorque = sum over body-right/body-forward axes:
    axis * axisInertia * clamp(dot(angularAccel,axis), -50, 50) * assists
```

Axis inertias are 112.9019 and 48.00573 respectively. All these recovery torques and lateral forces require grounded state.

### Controlled drift and earned mini-turbo

Space starts drift when grounded, driving forward without braking/handbrake, above 18 km/h, with `abs(rawSteer) > 0.2`. Entry latches left/right direction. Drift turn input becomes `direction * (0.72 + 0.28*rawSteer*direction)`, allowing adjustment without immediately reversing the slide.

Target lateral speed is `-direction * abs(forwardMps) * tan(driftAngle)`. Holding Space maintains drift while grounded and above 12 km/h. Charge grows only while measured absolute slip is strictly between 5 and 55 degrees, at one second per second, up to 3 seconds.

Releasing Space with at least 0.65 s charge while grounded awards an automatic mini-turbo lasting `boostCapacity * min(1.75, 0.65 + 0.4*charge)`. Loss of grounding or speed does not award a turbo while Space remains held. Braking, reverse or handbrake clears drift/charge and cancels an active mini-turbo.

### Handbrake

Ctrl is separate from drift. It applies native rear-wheel braking, cuts throttle and blocks boost. Above 12 km/h while grounded and moving forward, steering beyond 0.1 latches a slide direction. It adds `direction * 0.9 * handbrake * clamp(speedKph/40,0,1)` to desired yaw and clamps the result to ±2.6 rad/s.

The lateral target uses the handbrake slide angle instead of drift angle; lateral budget is at least 16 m/s². While grounded, rear lateral stiffness scale approaches `1 - 0.78*handbrake*assists` at 6 units/s; when released, it returns toward 1 at 3 units/s. At full handbrake/assists the rear stiffness reaches 22% of its normal value. Preserve the entire native tire descriptor when changing this one component.

The combination of 1,200 Nm rear braking, rear grip loss, yaw and lateral assistance produces the visible tail-out behavior. Handbrake does not earn a mini-turbo. Its native braking remains active with assists 0; the added slide forces and stiffness reduction scale away.

### Rechargeable manual boost: current revision 5

Keep **manual fuel** separate from the **earned mini-turbo timer**:

| Setting at boost stat | 0 | 0.5 | 1 |
| --- | --- | --- | --- |
| Full manual fuel | 1.2 s | 1.8 s | 2.4 s |
| Sustained assistance | 12 m/s² | 22 m/s² | 32 m/s² |
| Additional initial kick | 10 m/s² | 17 m/s² | 24 m/s² |
| Extra speed allowance | 20 km/h | 35 km/h | 50 km/h |
| Empty-to-full refill | 4 s | 4 s | 4 s |

Reset starts with a full meter. Holding Shift spends fuel at one second per second while boost is eligible: grounded, forward mode, no service brake and no handbrake. Boost does not require the forward pedal to be held. Holding Shift when blocked preserves fuel but does not refill it. Holding at empty keeps it empty.

Releasing Shift stops manual boost immediately and adds `dt * capacity / 4` to fuel, clamped to capacity. Refill works from the current value, including while reversing or while an earned mini-turbo runs. Pressing again uses whatever is present. There is no rising-edge requirement, cooldown or full-meter requirement. Pause freezes fuel and all controller timers.

For example, at boost 0.5, holding for 0.9 s leaves 50%; releasing for 1 s raises it to 75%; another 0.45 s hold leaves 50% again.

Manual boost kick age is `capacity - fuelBeforeConsumption`. Mini-turbo kick age is elapsed mini-turbo time. The extra kick decays linearly to zero over 0.25 s. This avoids granting a fresh kick for every rapid tap of a depleted meter. Actual force is:

```text
cap = normalTopSpeed + boostExtraKph
punch = boostPunch * clamp(1 - boostAge/0.25, 0, 1)
force = mass * (boostAccel + punch) * clamp((cap-speedKph)/3,0,1) * assists * duty
```

The force acts along body forward. The final fractional tick uses `duty = min(dt, fuel)/dt`; it does not receive a whole tick of free force. A final active sample can therefore report zero fuel after consumption.

Mini-turbo time advances independently, including while manual boost takes priority. The two sources do not stack their force or speed allowance. Manual fuel is not consumed by a mini-turbo. If manual boost ends while a valid mini-turbo remains, the mini-turbo can continue automatically. Leaving the ground blocks boost force; the mini-turbo timer still advances.

The HUD bar always represents manual fuel fraction, even during an earned turbo. Labels distinguish boosting, mini-turbo, refilling and empty/awaiting-release states.

## Presentation and tuning UI

Manual controls are W/S or arrows for directional pedals, A/D for steering, Space drift, Shift boost, Ctrl handbrake and R reset. C switches top/3D view. Sliders apply on mouse release and reset the kart; Enter applies staged values. Profiles can be saved/loaded, random profiles staged, and automated maneuvers run through the same controller.

Boost presentation includes exhaust flames, screen-edge streaks and a camera pullback/wider view. Flames stop immediately when the active boost stops; camera/streak intensity eases out. Drift/handbrake produce smoke and skid marks; drift charge produces sparks. The chase camera blends toward actual travel direction during a large slide so the tail-out angle is visible.

Visuals consume measured state and simulation time. They never apply physics or change controller state. The reference has no audio, hop mechanic, item system or full tiered Mario Kart drift system. Ramps, banking and uneven terrain have not been validated; the reference skid placement assumes a flat surface. The simple renderer omits texture rendering, although the original textures are bundled. Unity can replace the presentation implementation while preserving its state/event inputs.

## Unity integration notes from this checkout

The inspected target is `C:/Git/PACK/UNITY_PACK`, Unity **6000.5.6f1**. Its package manifest references **`dev.yafei.physx5-for-unity` at `C:/Git/physx5-for-unity`**. The kart already uses `PhysX5ForUnity.PhysxVehicle`. Build the adapter around that existing native vehicle path.

Relevant existing integration points:

| Local Unity/plugin source | Port implication |
| --- | --- |
| `Assets/PACK/KartTest/Scripts/KartTestController.cs` | Current local input owner; sends `SetCommands(brake, handbrake, throttle, steer)` and forces automatic gear each tick. Replace the old driving policy for the new mode. |
| `Assets/PACK/KartTest/Scripts/KartSteeringPolicy.cs` | Existing 40–100 km/h taper with overall 0.35 multiplier is the old baseline policy. Applying it after the new controller would suppress steering twice. |
| `Assets/PACK/KartTest/Scripts/KartPhysxSimulationDriver.cs` | Calls native step start at execution order -20. Audit command/force timing relative to step start and result fetch. |
| `Assets/PACK/KartTest/Scripts/Network/KartNetworkMatch.cs` | Has `OnBeforeStep` and `OnAfterStep`; currently uses the old steering policy and automatic gear. A shared stateful controller should feed both local and replayed driving. |
| `Assets/PACK/KartTest/Editor/KartTestSceneBuilder.cs` and `VehicleTuning/` | Generated vehicle and tuning assets can restore older values. Update their configuration path as part of the port. |
| Plugin `Runtime/Scripts/Actors/Vehicle/PhysxVehicle.cs` | Provides body/wheel telemetry, commands and transmission access. |
| Plugin `Runtime/UNDPWR/Gameplay/SimBody.cs` | Provides `AddForce`/`AddTorque` in force mode and native body reads. Its `SimEntity` overload resolves a vehicle to its chassis actor. |
| Plugin `Runtime/Scripts/Core/Physx.Vehicle.cs` | Exposes engine, gearbox and tire descriptor setters, including `SetVehicleTireParams`. |

The existing Unity project has `TimeManager` fixed timestep 0.02 s; the network bootstrap defaults to 60 Hz and sets its own timestep. Match the reference at **120 Hz first**, through the actual owner of that mode's native simulation. Configure a shared tick rate before attempting comparisons at lower rates.

Create equivalent responsibilities, with names chosen to suit the project: immutable `KartStats`, a pure mapper producing `KartTune`, per-vehicle `KartControllerState`, a controller step consuming native state/input/`dt`, and a native adapter that applies the outputs. Unity UI and input should supply the same normalized inputs as automated tests. Read native velocity and angular velocity for control, rather than inferring speed from rendered Transform movement.

Specific integration details to resolve:

1. **Gear indices:** USD direction commands are -1/+1, but the Unity plugin gearbox explicitly includes a neutral ratio and native gear indices. For example, a plugin ratio list `[-1,0,1]` with neutral index 1 implies reverse/forward selections 0/2, with the mapped final ratio. Confirm native behavior; do not send the logical direction directly as a native gear index. Disable the old automatic-gear writer for this mode.
2. **Force target and timing:** use the native chassis actor or vehicle `SimEntity`, not an unrelated Unity Rigidbody or the vehicle wrapper handle. Apply the world wrench exactly once before its physics step. The UNDPWR `SimBody` contract requires replayable gameplay forces in `OnBeforeStep`. Avoid duplicate command writers or one-frame-late force injection through ordinary rendering callbacks.
3. **Tire curve conversion:** the inspected `PhysxVehicleTire.ToDesc()` samples its curve at 0, `0.5*maxSlip` and `maxSlip`. Merely adding an Inspector key at slip 0.15 will not reproduce the reference's exact three-point table. Supply equivalent descriptor points or deliberately change that conversion and validate it. Preserve tire rest load and other descriptor fields when animating rear stiffness.
4. **Per-vehicle tuning:** changing a shared tire/engine ScriptableObject for one kart must not change all karts. Apply per-vehicle descriptors or instances, and verify whether each native setter updates a finalized vehicle or needs recreation. The tuner avoids this ambiguity by rebuilding on slider apply.
5. **Native conventions:** verify units, COM frame, steering sign, wheel index ordering and command argument order with small forward/reverse trials before tuning. Treat `scene.py` as the current setup, including the 185 kg mass and rear drive.
6. **Replay state:** the current network match's game-state capture writes only its active-vehicle mask. Extend snapshots for each kart's smoothed steering, direction, stop timer, drift direction/charge, manual fuel, mini-turbo remaining time/total/age, handbrake direction/recovery/rear grip, and ground-query tick phase/cached count. Restore or reapply dynamic tire state consistently. Physics pose alone is insufficient to replay the new controller.

Effects should be rebuilt from restored state or emitted with replay-aware event handling, so replay does not duplicate exhaust/smoke/audio events. If profile changes are allowed during a match, they also need a defined authoritative tick and replayable tune revision.

These are identified integration tasks, not a claim that all plugin APIs or cross-runtime determinism already match. The reference's same-runtime CPU repeatability test does not establish bitwise equivalence with Unity's native build.

## Telemetry and acceptance

Use the same scripted input schedules, starting pose, stats, settled state and `dt` in both implementations. Record actual values alongside mapped targets. `Tune.acceleration_envelope()` and the report's torque/steering curves are **design/model curves**, not native measurements; the controller does not follow the plotted acceleration envelope as a commanded trajectory.

At minimum retain per-tick time, position/orientation or heading, horizontal and signed speed, forward/side velocity, measured acceleration, yaw rate/target, chassis slip, raw pedals/steer, resolved throttle/brake/direction, steering limit/applied angle, ground estimate and upright value. Also retain drift charge/state, handbrake/rear grip, boost input/source/active state/fuel/refilling/mini time and the separate launch/brake/boost/lateral/yaw/upright assist contributions.

The Python adapter does not expose native engine RPM, actual gear, per-tire force or solver tire slip. Its chassis slip and road proximity must remain labeled accordingly. The inspected Unity plugin does offer body, wheel and drive telemetry; add those as separately named native measurements. Record stats, schema/mapping revision, timestep, scene identity/hashes and runtime version with each trial.

These are current executable acceptance bands from `tests/test_native.py`, not universal performance guarantees:

| Trial/profile | Expected behavior |
| --- | --- |
| Default 100 cc launch | 0–40 in 1.7–2.3 s; 68–71 km/h at the end of the 8 s launch |
| Acceleration 1, grip 0.5 or 1 | 0–40 in 0.4–0.85 s; eventual speed still about 70 km/h |
| Default brake from 60 | 12–20 m stopping distance, final speed below 1 km/h, no spin |
| Braking 1, grip 0.5 or 1 | 3–6 m, stopping time below 0.8 s, final speed below 1 km/h |
| Grip 1, acceleration 0.5 or 1, 100 cc speed 0.5 | Two complete oval laps, full throttle throughout, no brake/drift/boost; second-lap corner minimum above 68 km/h, centerline error below 2 m, upright above 0.98 |
| Steering release at 60 | Correct yaw sign, turning slip below 8 degrees; eventual yaw magnitude below 0.05 rad/s and slip below 1 degree |
| Drift/release | Measured slide, earned boost after release, recovery; peak near configured boosted cap |
| Manual boost, midpoint or maximum profile | More than 20 km/h gain in about 0.3 s; peak within 3 km/h of boosted cap; eventual normal speed; no active manual boost after held fuel exhaustion |
| Handbrake, midpoint or maximum profile | Slip exceeds 30 degrees, rear grip falls below 0.3, speed falls below 55 km/h; restored grip and slip below 3 degrees by the recovery checkpoint |
| Held W 3 s, S 5 s, then W | Two direction changes, each after a stable stop; reverse reaches roughly 20 km/h; no applied throttle while braking |

The oval has 56 m straights, 20 m centerline corner radius and 10 m road width. `oval_check.py` uses pure pursuit with lookahead `7 m + speedMps*0.12 s`; it controls only steering. This establishes that the kart can follow the corner at full throttle; it does not mean full steering lock is the correct input. Boosted corners and higher classes require separate validation.

Use `tests/test_controller.py` for the important boost resource checks: half-meter consumption, 25% refill per released second, immediate use of partial charge, held-empty behavior, fractional-tick force, full refill clamping, airborne/handbrake guards and independent mini-turbo time. Include the native partial-refill test so the visual meter, recorded resource and actual force remain consistent.

Reference commands, from the tuner root:

```powershell
.\.venv\Scripts\python.exe -m kart_tuner --profile profiles/100cc_max_grip.json drive
.\.venv\Scripts\python.exe -m kart_tuner test --no-baseline
.\.venv\Scripts\python.exe -m kart_tuner acceleration-check
.\.venv\Scripts\python.exe -m kart_tuner longitudinal-check
.\.venv\Scripts\python.exe -m kart_tuner oval-check
.\.venv\Scripts\python.exe -m kart_tuner effects-check
.\.venv\Scripts\python.exe -m pytest -q
```

Each run produces CSV/JSON plus interactive reports under `runs/`. `calibrate` also checks stat endpoints, but it is a measurement/validation routine, not an automatic optimizer. It does not fit every possible stat combination.

Historical `reference_*.json` files retain earlier evidence: grip revision 2, stronger acceleration/braking revision 3, boost/handbrake strength revision 4. Revision 5 changes manual boost resource behavior. Read each trace's settings/revision and rerun current code for Unity comparisons rather than assuming an old report reflects every current behavior. Historical metadata can retain the original source path as provenance; runtime scene loading uses the bundled copy.

At this snapshot, the full revision-5 suite passed 51 tests. After asset bundling, seven targeted native track/camera checks passed using the local scene. These are reference-app results; Unity acceptance remains to be performed.

## Suggested implementation sequence

1. Port and compare the pure stat mapper at 0, 0.5 and 1 across engine classes; retain versioned JSON profiles.
2. Configure the existing native Unity vehicle from the tuned overrides, then reproduce launch, braking and forward/reverse on a flat test surface.
3. Port the shared fixed-step controller's steering, lateral recovery and upright support; pass the full-throttle oval test.
4. Add drift, handbrake and revision-5 boost resource behavior; reproduce the corresponding native traces.
5. Add slider apply/reset, fuel HUD and visible feedback. Check input through the real UI as well as automated commands.
6. Connect the same controller to network stepping and snapshot its state; validate rollback/replay before calling the network mode complete.

Preserve the accepted midpoint and deliberately strong endpoints while making backend-specific corrections. Any intentional change in tick rate, physical scale, tire model, force application or controller behavior should receive a new mapping revision and fresh comparison traces.
