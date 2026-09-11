# PACK / OvPhysX kart handling lab

For implementation context and a Unity migration checklist, see
[UNITY_PORT_HANDOFF.md](UNITY_PORT_HANDOFF.md).

A standalone Python app running the actual PhysX kart and collision scene from
the bundled `assets/KartRoundTrack/KartRoundTrack5.usda`.
Isaac Sim and Kit are not required. **C** or the viewport button toggles a fixed
**top-down overview** and a **3D chase camera**. The 3D view draws the exported kart,
wheel, track, barrier and marking meshes with native chassis and wheel poses.
It uses flat shading and a lightweight CPU renderer, without textures or Isaac's
lighting. Rendering is independent of the original 3D PhysX vehicle and collisions.

The scene, its `KartRoundTrack.usda` base layer and all three referenced textures
are copied into `assets/KartRoundTrack/`. Runtime loading, both camera views and
new telemetry use this local copy; the original Unity asset folder is no longer
required. Tuning still uses separate override layers in `runs/`.

## Start

Double-click **Launch Tuner.bat**, or run from this directory:

```powershell
.\launch.ps1
```

Python 3.12 and Windows x64 are the tested configuration. A project-local `.venv`
is already installed. On a fresh checkout, the launcher creates it and installs
the pinned dependencies. To install explicitly:

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -e '.[test]'
```

Controls:

| Input | Action |
| --- | --- |
| W / Up | Drive forward; while reversing, brake to a stop first |
| S / Down | Brake while moving forward; keep holding to reverse after stopping |
| W + S | Brake without selecting a new direction |
| A / D | Steer left / right |
| Space + steering | Hold drift above 18 km/h; release to spend charged mini-turbo |
| Hold Shift | Drain the boost meter; release to refill from its current level; any remaining charge is usable |
| Ctrl + steering | Lock the rear brakes and kick the tail out; release to regain traction |
| Slider release | Apply the normalized value immediately and reset the kart |
| Enter | Apply a staged/random/loaded profile and reset vehicle |
| R | Reset vehicle; also apply any remaining staged changes |
| C | Top-down overview / 3D chase camera |
| Tab | Original track / infinite test pad |
| B | Original Track5 + original controller / tuned arcade profile |
| F5 / F6 | Start/stop automated maneuver / select next maneuver |
| Esc | Pause / resume; focus loss also pauses |
| N | Stage a reproducible random profile (seed shown) |
| P / L | Save / load `profiles/last.json` |
| O | Save and open an interactive telemetry report |

The keyboard steering direction is verified against native chassis yaw. The old
controller's inversion is retained only in baseline mode for faithful comparison.
Applying sliders exits baseline mode and enables the tuned arcade profile. The
active acceleration is shown below the sliders. A restart is required to load
code changes into an already-running application.

Ctrl without steering is a strong rear brake. It cuts engine power and cancels
boost while held. Space remains the controlled drift that can earn a mini-turbo;
Ctrl is the sharper handbrake maneuver and does not earn a release boost.

Reverse uses the native gearbox, with a 20 km/h cap and reduced power. Direction
changes require road proximity and at least 0.05 s below 0.54 km/h, including
sideways speed. No pedal release is needed. Releasing both pedals coasts in the
current gear. Drift and boost are disabled while reversing or braking. Baseline
mode retains the original forward/brake controls. The HUD shows REVERSE or
BRAKING, and the live speed chart is negative when backing up.

## First measured tune

The default 100 cc profile has all behavior stats at 0.5 and arcade assists at 1.
Measurements from native CPU simulation at 120 Hz, after one second of settling:

| Measurement | Default profile |
| --- | --- |
| 0–40 km/h | about 2.01 seconds |
| 0–60 km/h | about 3.13 seconds |
| Cruise speed | about 69.6 km/h, 70 km/h target |
| 60–1 km/h braking | about 16.2 metres / 1.97 seconds |
| Chassis slip in the 60 km/h step-steer test | less than 1 degree |
| Scripted drift peak slip | about 15 degrees |
| Drift-release boost peak, current revision | about 104 km/h |

This establishes a measured starting point. Human driving is still needed to
judge how enjoyable it feels. It implements held drift, slip-based charge,
release mini-turbo, manual boost, and recovery. Hops, tiered spark effects, items,
air tricks and gamepad support are not implemented.

The initial source layer assigns 1,800 kg mass and sample-car values to the kart.
The tuned override restores 185 kg, kart inertia and suspension, rear drive,
single-speed gearing, calibrated torque/brakes, and speed-sensitive steering.
**All generated overrides live under `runs/`; source USD and Unity assets are
never modified.** Each recording stores its profile and source layer hashes.

## Repeatable tests

Double-click **Run Tests.bat** for the experiment suite, or:

```powershell
.\.venv\Scripts\python.exe -m kart_tuner test
.\.venv\Scripts\python.exe -m kart_tuner test --scenario drift --no-baseline
.\.venv\Scripts\python.exe -m kart_tuner acceleration-check
.\.venv\Scripts\python.exe -m kart_tuner longitudinal-check
.\.venv\Scripts\python.exe -m kart_tuner effects-check
.\.venv\Scripts\python.exe -m kart_tuner test --scenario reverse --no-baseline --duration 14
.\.venv\Scripts\python.exe -m kart_tuner oval-check
.\.venv\Scripts\python.exe -m kart_tuner --profile profiles/100cc.json calibrate
.\.venv\Scripts\python.exe -m pytest -q
```

Experiments include launch/top speed, braking, steering at 20/40/60 km/h, steering
release, slalom, drift/release boost, manual boost, handbrake slides, and held-pedal reverse. Native simulation runs on
an infinite test plane for clean measurements; manual mode and `oval-check` load
the real oval. `oval-check` holds full throttle for two laps, with acceleration
at 1 by default, comparing grip 0.5 and 1. An optional `--profile` supplies the
other stats. Its `oval.html` adds driven-path and corner-speed comparisons.
Every trial reloads a fresh USD override and settles before starting the clock.
An unreachable turn-entry speed is explicitly marked `maneuver_executed: false`.
In particular, baseline Track5 cannot reach the 60 km/h entry threshold within
the default run, so its trace must not be interpreted as a successful turn test.

Each run writes:

- `.usda`: the exact physical override for that run;
- `.csv`: one row per simulation tick, in SI units except labeled km/h and degrees;
- `.json`: samples, settings, hashes, runtime version, and measured summary;
- `report.html`: offline interactive charts, run selection, and CSV links;
- `summary.json` or `calibration.json`: aggregate experiment results.

The physical USD override alone does **not** reproduce the arcade behavior: use
the recorded stats with the Python controller as well. That controller is the
portable logic to implement in Unity or an Isaac controller later.

## Stats and calibration

`model.py` defines version 1 of the stats contract. UI sliders display 0.00–1.00;
profiles also store 0–1. Engine cc selects a game speed class (50/100/150/200), not a
literal combustion simulation. Classes target 50/70/90/110 km/h at midpoint speed.

| Stat | Main mapping | Measured 0 → 1 endpoints at 100 cc |
| --- | --- | --- |
| Top speed | Engine gearing and soft governor | 55.6 → 83.7 km/h |
| Acceleration | Engine peak torque and high-end launch assistance | 3.76 → about 0.75 s to 40 km/h |
| Braking | Four-wheel brake torque and high-end braking assistance | 23.6 → about 5.2 m from 60 km/h |
| Steering | Input slew and yaw response | 0.279 → 0.357 rad/s mean yaw in first 0.25 s |
| Grip | Steering envelope, lateral recovery, tire friction/stiffness and stability | Maximum now holds the oval at about 70 km/h; see below |
| Drift | Target slide angle | 7.4 → 22.1 degrees measured slide |
| Boost | Initial kick, sustained boost acceleration, duration and speed allowance | Revision 4: about 104 km/h at 0.5 and 119 km/h at 1 |
| Assists | Force/torque strength for recovery, drift, boosts, launch, braking and stability | 0 disables added assist forces and torques |

The calibration command changes one stat at a time and verifies the direction
of its measured effect. It also checks other engine classes. This is not a fit
for every possible stat combination. The torque compensation factor was selected
from measured launch tests; `reference_calibration.json` preserves the endpoint
validation for the initial mapping. Its grip endpoint was superseded by
mapping revision 2; acceleration/braking endpoints are superseded by revision 3;
boost endpoints are superseded by revision 4.
New telemetry records `mapping_revision` separately from the profile schema version.

### Exaggerated boost and handbrake

Revision 4 makes boost and Ctrl visibly stronger at both midpoint and maximum
stats. The Boost slider controls all three parts of the surge:

| Boost setting | 0 | 0.5 | 1 |
| --- | --- | --- | --- |
| Sustained acceleration assistance | 12 m/s² | 22 m/s² | 32 m/s² |
| Additional initial kick, fading over 0.25 s | 10 m/s² | 17 m/s² | 24 m/s² |
| Manual boost capacity (seconds of use) | 1.2 s | 1.8 s | 2.4 s |
| Extra speed allowance | 20 km/h | 35 km/h | 50 km/h |

The boost force tapers near its speed cap. At the default 100 cc / 70 km/h target,
the measured midpoint peak rose from about 90 to 104 km/h and the maximum from
100 to 119 km/h. Earned Space-drift mini-turbos use the same stronger force and
speed allowance, with duration still scaled by measured slide charge. Braking,
reversing or pulling the handbrake cancels the active boost effect.

Revision 5 gives manual boost a persistent, rechargeable meter. Holding Shift
drains it at one second of fuel per second of use; releasing Shift stops manual
boost immediately and refills from the remaining level. There is no cooldown or
minimum charge: any partial refill can be used immediately. Empty-to-full recharge
takes four seconds (`boost_refill_s`), so one released second restores 25% of the
meter. Holding Shift at empty keeps it empty until released. Reset starts it full.
The initial kick follows charge spent, so repeated taps do not create free kicks.
Fuel is preserved while boost is blocked by braking, reversing, handbraking or
being airborne. Refill still requires releasing Shift.

Earned drift-release mini-turbos remain automatic and use a separate timer; they
do not drain the manual meter, which can refill while a mini-turbo is running.
The HUD always shows manual fuel level, plus active use or recharge status.
Exhaust flames stop with boost; the camera eases back and
the kart sheds its remaining speed through physics.

The rear handbrake torque is now 1,200 Nm per rear wheel, up from 110 Nm. Holding
Ctrl cuts engine power. With steering, forward motion above 12 km/h and road
proximity, the arcade layer lets the rear move outward and adds bounded yaw
assistance. Rear lateral stiffness drops toward 22% of its normal value at full
Arcade assists, then returns progressively after release. The Drift slider also
sets the handbrake's target slide angle (32–44 degrees); measured slip can exceed
that target during the transient. Bounded stability assistance keeps the maneuver
upright. All added forces, torques and rear-stiffness reduction scale with Arcade
assists; the physical rear brake and power cut remain when assists are zero.

In the repeatable 70 km/h test, a 0.85 s Ctrl + 75% steering input produces about
52–55 degrees of peak chassis slip, compared with roughly 1 degree previously,
including at maximum grip. Releasing Ctrl restores grip and normal steering.
Holding Ctrl straight brakes without inventing a turn direction.

Both cameras show procedural exhaust flames, speed streaks, tire smoke, skid
marks and drift-charge sparks. The chase camera widens slightly during boost
and follows part of the measured travel direction during slides to show the
tail-out angle. Effects use simulation time, freeze on pause and clear on reset;
rendering never changes physics. Smoke is a lightweight overlay and the existing
renderer remains flat shaded. The speed and acceleration charts accommodate the
stronger effects; the HUD shows BOOST / MINI TURBO / HANDBRAKE and a boost meter.

`effects-check` compares fixed 100 cc midpoint and maximum-performance profiles
(maximum acceleration, braking, grip and boost, with other stats at midpoint).
Its `comparison.html` overlays speed, chassis slip, handbrake speed loss and yaw;
`reference_effects.json` preserves the measured settings and summary. To include
older recordings, pass `--before path/to/boost_handbrake_trial_folder` containing
the four `boost_midpoint`, `handbrake_midpoint`, `boost_maximum` and
`handbrake_maximum` JSON/CSV pairs. The stronger boosted speed is not a promise
that the unboosted full-throttle oval test will also work while boosting.

### Extreme acceleration and braking

Revision 3 preserves acceleration and braking through slider 0.5. Above 0.5,
the extra strength follows `max(0, 2*value-1)^2`, just like the high-grip extension.
The existing top-speed target is unchanged.

| Mapping at 100 cc | Slider 0.5 | Slider 1 |
| --- | --- | --- |
| Drivetrain acceleration parameter | 5.7 m/s² | 14.2 m/s² |
| Engine peak torque | 61.29 Nm | 152.69 Nm |
| Additional launch acceleration | 0 | up to 6 m/s² |
| Brake torque design deceleration | 9 m/s² | 28 m/s² |
| Additional braking deceleration | 0 | up to 12 m/s² |

Native engine/brake torque provides the physical response. Bounded forces at the
center of mass extend the high end beyond tire-limited behavior. These added
forces scale with Arcade assists and switch off when airborne; high acceleration
or braking also enables the same bounded stability support used by maximum grip.
Reducing Arcade assists therefore changes the achievable extreme endpoints.
The launch assist tapers with applied throttle at the speed cap, and the braking
assist opposes measured motion, with a low-speed bound to avoid pulling backward.

`longitudinal-check` measures sliders 0.5, 0.75 and 1, changing one stat at a time.
Its `comparison.html` overlays launch speed, braking speed versus distance, and
signed speed during forward/reverse transitions. `reference_longitudinal.json`
preserves these measurements. Braking and speed-control experiments set
`Input.brake_only=True` so a stopping test stays stopped; manual driving uses the
new directional pedal behavior by default. The reverse scenario holds W for
three seconds, S for five seconds, then W again, with no pedal release between
braking and selecting the opposite direction.

### Maximum grip and full-throttle oval

Set **100 cc, top speed 0.5, grip 1, arcade assists 1** and hold W through the
corners while steering. Acceleration may be set to 1. The supplied
`profiles/100cc_max_grip.json` contains these settings. Double-click **Launch Max
Grip.bat**, or:

```powershell
.\.venv\Scripts\python.exe -m kart_tuner --profile profiles/100cc_max_grip.json drive
```

Grip 0 through 0.5 retains the established handling. Above 0.5, the additional
strength follows `max(0, 2*grip-1)^2`, reaching these values at 1:

| Mapping | Grip 0.5 | Grip 1 |
| --- | --- | --- |
| Tire friction coefficient | 1.4 | 3.0 |
| Lateral tire stiffness multiplier | 1 | 2 |
| Lateral acceleration / steering budget | 10.5 m/s² | 35 m/s² |
| Lateral recovery response | 4.5 /s | 15 /s |
| Upright assist response, other stats at midpoint | disabled | 14 /s |

The old maximum only allowed 15 m/s², below the approximately 18.9 m/s² needed
for a 20 m radius at 70 km/h, and did not increase tire friction. The new budget
includes response headroom. Bounded, damped roll/pitch torque supports the higher
traction during aggressive steering and drift entry. It scales with Arcade
assists, switches off when airborne, and is recorded as `assist_upright_nm`.
It does not lock orientation or overwrite velocity. Physical tire friction
continues to follow Grip when Arcade assists is zero.

The automated oval driver uses only the normal steering input and constant full
throttle, with no brakes, drift or boost. It follows the known export's centerline
(20 m radius, 56 m straights, 10 m road width). A pass requires two full laps,
second-lap corner speeds at least 95% of the top-speed target, less than 3.4 m
centerline error and an upright value above 0.95. Failed runs stop before reaching
the barriers. These acceptance targets apply to the unboosted 70 km/h profile;
higher speed classes, speed-slider maxima and boost corners need separate checks.

`reference_oval_grip.json` records the revision-2 comparison before the stronger
acceleration endpoint. Current regression tests repeat the full-throttle laps
with revision 3. `oval-check --before
path/to/old_trial.json` can include a previously recorded oval trace. Regression
tests cover the real oval at both midpoint and maximum acceleration, high-grip
drift/release boost, and disabling stability assistance.

### Acceleration interaction fix and focused comparison

Recorded manual runs on September 9 all used acceleration 0.5. Previously,
slider movement was only staged until Enter; R reused the old active profile.
Fast clicks could also be discarded when mouse down/up arrived in one event
poll. Slider position now updates directly from each event, release applies it,
and R applies any remaining staged profile. Native mouse-event tests cover this.
The engine torque mapping did not need to change for that interaction fix;
revision 3 subsequently extended its high end at the user's request.

`acceleration-check` overlays fresh launches at acceleration 0, .5, and 1. All
other settings are held at the supplied profile, with a fresh scene and settling
for every run. The historical revision-1/2 results at 100 cc were:

| Acceleration | Engine torque | 0–40 km/h | 0–60 km/h | 0–69 km/h | Steady speed |
| --- | --- | --- | --- | --- | --- |
| 0.00 | 34.41 Nm | 3.76 s | 6.08 s | 7.27 s | 69.50 km/h |
| 0.50 | 61.29 Nm | 2.02 s | 3.13 s | 3.68 s | 69.63 km/h |
| 1.00 | 88.17 Nm | 1.39 s | 2.14 s | 2.50 s | 69.71 km/h |

These historical values remain in `reference_acceleration.json`. Run the command
again for the current mapping, or use `longitudinal-check` for the new high end.

The near-top threshold is 69 km/h rather than exactly 70, because the soft
governor may settle slightly below its target. Crossings in this focused check
are interpolated between native samples. `comparison.html` overlays the traces;
`comparison.json` contains the exact numbers. The full traces remain in CSV/JSON.

The controller uses bounded physical forces and yaw torque for arcade assists.
It does not overwrite chassis velocity every tick. The governor is always active
in tuned mode so top-speed stats still apply when the assist slider is zero.
For a pure source comparison, use baseline mode.

## Telemetry interpretation

Speed, world position, body velocity, yaw rate, chassis slip, and wheel positions
come from native physics output. Acceleration is a finite difference of velocity.
Assist force/torque fields record what the controller applies. Road proximity
counts come from downward ray queries; they are **not native tire contact flags**.
Torque and steering-envelope charts are explicitly model/target curves. This
adapter does not expose native engine RPM, actual gear state, per-tire contact
force, or solver tire slip, so it does not fabricate those measurements.
`drive_direction` is the controller's commanded gear direction, not a solver
gear readback. `signed_speed_kph` is measured body-forward speed. Raw W/S inputs,
resolved drive input, applied brake/throttle, direction changes and separate
launch/braking assist forces are recorded so a reverse transition can be audited.
Boost telemetry also records its source, initial-kick phase, active effect time,
manual fuel in seconds and as a fraction, refill state, mini-turbo time and applied
force. The report charts fuel level against Shift input and refill state.
Handbrake telemetry records input, slide-assist state
and the authored rear lateral-stiffness scale; this is not a native tire-slip or
tire-force readback.

Native tensor calls and stage edits are serialized on one thread. Writes use
monotonically increasing sealed ovstage ordinals; physics output is never fed
back as authored control state. A slow UI retains fixed dt and reports slow
frames rather than increasing the integration step. Recording closes on reset,
profile application, app exit, or every two minutes to bound memory use.

## Runtime notes

OvPhysX 0.5.11 and its exact OVStage dependency are pinned. Current upstream
documentation describes both as standalone APIs; see the
[NVIDIA guide](https://nvidia-omniverse.github.io/PhysX/ovphysx/latest/ovstage_integration.html).
Do not import Isaac/Kit's physics stack into this process or substitute a separate
`usd-core` runtime.

On this machine the runtime prints a Visual C++ version warning: installed
14.42.34226.3 versus build 14.44.35221.0. Native trials and acceptance tests pass,
but updating Microsoft's x64 Visual C++ Redistributable is recommended for a
supported runtime. It also prints upstream default-time/CUDA-skipped messages
and a Carbonite dependency message during shutdown; exit codes and saved results
are checked independently. No system runtime was changed by this application.

## Code map

`scene.py` authors USD overrides; `backend.py` owns native resources and state;
`model.py` maps stats; `controller.py` applies driving behavior; `experiments.py`
runs maneuvers; `calibrate.py` validates endpoints; `telemetry.py` saves reports;
`ui.py` provides the driving and slider modes; `view3d.py` provides the camera and
mesh renderer. `acceleration_check.py` compares launches; `oval_check.py` measures
full-throttle laps on the real track; `longitudinal_check.py` compares acceleration,
braking and reverse; `effects_check.py` compares boost and handbrake behavior.
`effects.py` draws procedural driving feedback. `tests/` checks actual
handling, reset repeatability, source track loading, slider mouse events, camera
switching, profile validation and airborne assists.
