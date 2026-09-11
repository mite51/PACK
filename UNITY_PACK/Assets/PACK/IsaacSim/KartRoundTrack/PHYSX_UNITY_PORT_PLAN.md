# KartRoundTrack2 PhysX Vehicle2 Unity Port Plan

Status: implementation plan; no Unity or native-plugin changes are authorized by this document.

Research baseline: 2026-08-30. The reference behavior is `KartRoundTrack2.usda` running in Isaac Sim, compared with `IsaacSimSample.usda`, the current Unity Vehicle2 wrapper, and the current native PhysX 5 plugin.

## Goal

Port the behaviorally relevant fixes from the working Isaac Sim kart back to Unity and the native plugin without copying sample-vehicle values that do not belong to the kart. Preserve the kart's low-speed character while fixing sustained high-speed sliding, fishtailing, and steer-release pull.

The working result is a bundle of changes, not one tire constant:

1. Correct the wheel and suspension reference frames all the way from Unity transforms to PhysX's center-of-mass frame.
2. Use the complete Vehicle2 standard engine-drive component sequence and its differential/command-response data.
3. Make scene-context behavior explicit: actor update mode, slip denominators, and simulation substeps.
4. Apply the small kart-specific grip tune: road/tire friction `1.1 -> 1.2` and rear lateral stiffness `7200 -> 8000`.
5. Match the sample's separation of road queries, chassis collision, and wheel collision without allowing wheel shapes to support the kart on the driving surface.

The frame corrections are the highest-priority native work. The tire tune should be applied only after those corrections, because incorrect contact/load geometry can make a plausible tire setup look fundamentally unstable.

## Reference files

| Role | File |
|---|---|
| Working Isaac stage | `C:\Git\PACK\UNITY_PACK\Assets\PACK\IsaacSim\KartRoundTrack\KartRoundTrack2.usda` |
| Base exported Isaac stage | `C:\Git\PACK\UNITY_PACK\Assets\PACK\IsaacSim\KartRoundTrack\KartRoundTrack.usda` |
| Isaac comparison sample | `C:\Git\PACK\UNITY_PACK\Assets\PACK\IsaacSimSample\IsaacSimSample.usda` |
| Unity exporter | `C:\Git\PACK\UNITY_PACK\Assets\PACK\IsaacSim\Editor\KartIsaacUsdExporter.cs` |
| Unity vehicle wrapper | `C:\Git\physx5-for-unity\Runtime\Scripts\Actors\Vehicle\PhysXVehicle.cs` |
| Unity wheel attachment | `C:\Git\physx5-for-unity\Runtime\Scripts\Actors\Vehicle\PhysXVehicleWheelAttachment.cs` |
| Unity tire asset | `C:\Git\physx5-for-unity\Runtime\Scripts\Actors\Vehicle\PhysXVehicleTire.cs` |
| Native vehicle wrapper | `C:\Git\physx5-native-plugin\src\PhysXWrapper_Vehicle.cpp` |
| Native descriptor mapping | `C:\Git\physx5-native-plugin\src\VehicleHelper.cpp` |
| Native standard drive | `C:\Git\physx5-native-plugin\src\vehicle\VehicleEngineDrive.cpp` |
| Native PhysX integration | `C:\Git\physx5-native-plugin\src\vehicle\VehiclePhysXIntegration.cpp` |
| Low-level PhysX vehicle source | `C:\Git\PhysX\physx\source\physxvehicle\src` |

## Change ledger

### A. Correctness and adapter changes

These changes should not be treated as subjective tuning.

| Area | Before | Working Isaac result | Unity/native disposition | Expected effect |
|---|---|---|---|---|
| Reference-frame metadata | Flat custom key was not read by Isaac | Nested `customData.physxVehicle.referenceFrameIsCenterOfMass = false` | Define and enforce the interop frame contract | Prevent COM offset from being applied in the wrong coordinate frame |
| Suspension frame position | Nominal wheel center was passed as `suspensionAttachment` | Attachment is the wheel center at maximum compression | Fix Unity descriptor construction | Correct static jounce, tire load, force application point, and visual wheel pose |
| Wheel-pose readback | COM-relative native wheel pose is treated as actor-local by C# | Adapter returns/uses actor-local pose consistently | Compose the native pose with `cmassLocalPose` before Unity consumes it | Stop systematic wheel/COM pose offset errors |
| Track collision winding | Exported road triangles faced away from the query | 193 track collision meshes use right-handed winding | Fix the USD exporter only; add a native regression test | Prevent suspension queries from hitting the underside of the visible road |
| Wheel radius | Experimental `0.2375002`, briefly `1.1` | `0.4750004`, matching the visible mesh and Unity asset | Keep `0.47500038`/`0.4750004` | Correct contact height, wheel inertia, and slip-speed calculation |
| Wheel inertia | Inertia implied by the half-radius experiment was four times too small | `0.5 * mass * radius^2 = 0.7332824` | Recompute or validate at import | Correct angular acceleration and longitudinal slip response |
| Wheel damping | `0.16` | `0.28` | Prefab-specific value | Reduce wheel-speed ringing without adding chassis stability assistance |

### B. Vehicle2 schema and component composition

| Area | Earlier kart stage | Working Isaac result | Unity/native disposition |
|---|---|---|---|
| Drive schema | `DriveBasic` | `DriveStandard` with engine, gears, autobox, clutch | Already supported by `PhysxVehicle.VehicleDriveType.Engine`; verify configuration and sequence |
| Steering schema | Ackermann helper API | Basic steering response on wheels 0 and 1 | Disable Ackermann for parity; keep per-wheel steering multipliers equal |
| Differential | Multi-wheel torque split | Multi-wheel torque split plus average-wheel-speed ratios | Already mapped by the native helper; verify RWD `[0.5, 0.5]` on wheels 2 and 3 |
| Command response | Basic drive command response | Standard engine-drive command response | Already present in standard-drive component sequence |
| Scene update mode | Previously implicit/different | `velocityChange` | Add an explicit native scene-context option; use `eAPPLY_VELOCITY` for parity |
| Substeps | Not documented as a contract | Low speed `3`, high speed `3` | Native plugin currently hard-codes `3`; expose it but retain `3/3` for this kart |
| Tire slip denominators | Implicit | Active longitudinal `0.1`, lateral `1`, passive longitudinal `4` | Native defaults already match; expose for audit and deliberate tuning |

### C. Kart-specific handling tune

| Setting | Before | Working variant | Change | Expected effect |
|---|---:|---:|---:|---|
| Road/tire friction | `1.1` | `1.2` | +9.1% | Raises the combined tire-force ceiling on the track |
| Front lateral stiffness graph | `(1.25, 6500)` | unchanged | none | Preserves initial front response and low-speed turn-in |
| Rear lateral stiffness graph | `(1, 7200)` | `(1, 8000)` | +11.1% in `latStiffY` | Builds more rear lateral force before saturation and reduces fishtail growth |
| Front friction-vs-slip | `(0,1.15), (0.2,1.28), (0.4,1.16)` | unchanged | none | Retains the existing longitudinal-slip shape |
| Rear friction-vs-slip | `(0,1.30), (0.2,1.38), (0.4,1.30)` | unchanged | none | Retains rear recovery at high longitudinal slip |
| Longitudinal stiffness | `50000` | unchanged | none | Avoids changing throttle/brake balance while diagnosing lateral behavior |
| Load filter | `(0,0), (3,3)` | unchanged | none | Identity up to 3x normalized load, then capped; it is not a soft load equalizer |
| Steering angle | 29 degrees / `0.5061455` rad | unchanged | none | Speed-sensitive steering remains the mechanism for high-speed input moderation |
| Ackermann | enabled in current Unity prefab | disabled in working Isaac stage | configuration change | Matches the sample-style steering composition and removes another yaw-response variable |

The effective friction ceiling is the road friction multiplied by the tire graph value at the current absolute longitudinal slip:

| Axle / graph point | At road friction 1.1 | At road friction 1.2 |
|---|---:|---:|
| Front, zero slip | 1.265 | 1.380 |
| Front, graph peak | 1.408 | 1.536 |
| Front, high-slip plateau | 1.276 | 1.392 |
| Rear, zero slip | 1.430 | 1.560 |
| Rear, graph peak | 1.518 | 1.656 |
| Rear, high-slip plateau | 1.430 | 1.560 |

### D. Collision/query composition added to the Isaac stage

The working stage also follows the sample's separation of collision roles:

| Group | Members | Filter relationship |
|---|---|---|
| `VehicleChassis` | Chassis collision shapes | Excludes suspension ground queries |
| `VehicleWheel` | Four massless X-axis wheel-cylinder collision children | Excludes suspension queries and `GroundSurface` |
| `VehicleGroundQuery` | Suspension road-query role | Excludes chassis and physical wheel shapes |
| `GroundSurface` | Track ground collision only | Excludes itself and physical wheel cylinders |

Each cylinder uses radius `0.4750004`, axial width `0.5000027`, contact offset `0.02`, and rest offset `0`. These shapes are for obstacle/barrier contact, not road support. They are massless children so wheel mass/inertia remains in Vehicle2's wheel parameters.

### E. Sample properties deliberately not copied

| Sample property | Decision | Reason |
|---|---|---|
| `NewtonSceneAPI` | Not copied | It is an Omniverse integration/schema concern, not required by the native PhysX Vehicle2 sequence |
| Approximately 1800 kg chassis and sample inertia | Not copied | Scale- and vehicle-specific |
| Sample wheel/suspension dimensions and spring rates | Not copied | Would change the kart rather than repair its setup |
| Sample front-wheel drive layout | Not copied | Kart remains RWD |
| Sample `3/1` low/high-speed substeps | Not copied | Kart's validated stage retains `3/3`; native plugin already runs three |
| Sample tire stiffness values | Not copied | Kart retains its front values and receives only the measured rear-stiffness adjustment |

Unchanged kart values are part of the parity contract too: brake torques remain front `650` and rear `850`, chassis mass remains `185`, and the existing front/rear suspension rates and tire slip graphs remain as listed below.

## How the changes map to low-level PhysX

### 1. Vehicle2 update sequence

PhysX Vehicle2 is component-sequence based. The native standard-drive implementation already follows the required high-level order:

```text
PhysX actor begin
  -> engine-drive command response
  -> differential state
  -> wheel actuation state
  -> suspension road query
  -> repeat for each vehicle substep:
       suspension state and compliance
       tire slip, camber, grip, and sticky state
       suspension/tire constraints
       engine drivetrain state
       rigid-body integration
  -> wheel rotation and local pose
  -> PhysX actor end
  -> PxScene::simulate()
```

This ordering matters. Tire load comes from suspension state, tire grip uses the filtered load and road friction, and drivetrain torque competes with lateral force through the combined tire model. The Unity port should configure this existing sequence, not build a parallel force model in C#.

Reference: [PhysX 5.6.1 Vehicles guide](https://nvidia-omniverse.github.io/PhysX/physx/5.6.1/docs/Vehicles.html).

### 2. Suspension frames and center-of-mass coordinates

PhysX documents wheel/suspension reference poses relative to the rigid body's center of mass. In the low-level integration:

- `PxVehicleReadRigidBodyStateFromPhysXActor` constructs vehicle pose as `actorGlobalPose * actorCMassLocalPose`.
- Suspension force application rotates `suspensionAttachment.p` by that COM pose.
- `PxVehicleComputeWheelLocalPose` returns the computed wheel pose in the vehicle/COM frame.
- PhysX shape writeback composes `cmassLocalPose * wheelLocalPose` before assigning an actor-local shape pose.

The current bridge violates that contract in two places:

1. `PhysXVehicleWheelAttachment.GetSuspensionDesc()` serializes an actor-local Unity child-transform pose and labels it `suspensionAttachment` without converting it to COM-local.
2. The raw COM-local computed wheel pose is returned to C#, where `ApplyWheelLocalPose()` treats it as actor-local.

The descriptor also uses the wheel's nominal ride-height center as the suspension attachment. [`PxVehicleSuspensionParams`](https://nvidia-omniverse.github.io/PhysX/physx/latest/_api_build/structPxVehicleSuspensionParams.html) defines that pose at maximum compression. PhysX uses jounce zero at maximum droop, so the adapter must derive the maximum-compression frame from the nominal pose.

For a transform authored at static ride height:

```text
staticJounce = clamp(sprungMass * gravity / springStiffness, 0, travelDistance)
nominalDroopFromMaxCompression = travelDistance - staticJounce
actorSuspensionFramePosition = nominalWheelCenter
                             - travelDirection * nominalDroopFromMaxCompression
comSuspensionFrame = inverse(actorCMassLocalPose) * actorSuspensionFrame
```

With the current kart values:

| Axle | Static jounce | Nominal droop from max compression | Actor-local attachment Y | COM-local attachment Y |
|---|---:|---:|---:|---:|
| Front | `0.044226266` | `0.025773734` | `-0.5043584` | `-0.2698222` |
| Rear | `0.048106983` | `0.031893015` | `-0.4982391` | `-0.2637029` |

The COM is actor-local `(0, -0.2345362, 0)`. The X and Z coordinates remain those of each wheel.

Implementation contract:

- Keep Unity-authored/serialized transforms actor-local because that is the natural editor representation.
- Convert actor-local suspension poses to COM-local once at the native boundary.
- Convert computed COM-local wheel poses back to actor-local once before C# applies them.
- Add an explicit authored-pose mode, such as `NominalRideHeight` versus `MaximumCompression`, instead of silently reinterpreting existing prefabs.

### 3. Tire stiffness, friction, load, and the apparent grip cliff

The low-level tire implementation calculates:

1. Longitudinal and lateral slip using the configured slip denominators.
2. Filtered normalized tire load from suspension load and the tire load-filter graph.
3. Tire friction as road/tire friction multiplied by the friction-vs-slip graph.
4. Longitudinal and lateral stiffness from tire parameters and normalized load.
5. Combined tire forces, capped by the friction/load envelope.

The three-point `frictionVsSlip` graph is indexed by **absolute longitudinal slip**, not lateral slip. Therefore the original “lateral friction drops off a cliff above 40” observation should not be implemented as a special lateral-speed friction curve. During a predominantly lateral slide, the graph is usually near its zero-longitudinal-slip value. The sustained slide can instead result from:

- wrong contact/load geometry;
- rear lateral stiffness that builds force too slowly;
- a combined friction ceiling that is too low;
- throttle/brake longitudinal force consuming the same combined tire budget;
- excessive or mismatched steering/yaw response.

For the working variant, raising road friction increases the combined force ceiling, while raising only rear `latStiffY` increases rear force generation before saturation. Leaving front stiffness and longitudinal stiffness unchanged helps preserve the existing low-speed turn-in and power response.

Do not increase longitudinal stiffness as part of this port. A stiffer longitudinal response can consume more of the combined force envelope under throttle or braking and obscure whether rear lateral recovery is fixed.

References: [PhysX Vehicles tire model](https://nvidia-omniverse.github.io/PhysX/physx/5.6.1/docs/Vehicles.html), [PxVehicleTireSlipParams](https://nvidia-omniverse.github.io/PhysX/physx/5.5.1/_api_build/structPxVehicleTireSlipParams.html), and [PhysxVehicleTireAPI](https://docs.omniverse.nvidia.com/kit/docs/omni_usd_schema_physics/latest/class_physx_schema_physx_vehicle_tire_a_p_i.html).

### 4. Actor update mode

The native wrapper currently forces `PxVehiclePhysXActorUpdateMode::eAPPLY_ACCELERATION`. The working Isaac scene uses `velocityChange`, which corresponds to `eAPPLY_VELOCITY`.

At low level:

- `eAPPLY_VELOCITY` writes the computed linear and angular velocity to the rigid actor immediately.
- `eAPPLY_ACCELERATION` converts the velocity delta to acceleration and queues it through `addForce`/`addTorque`; the actor velocity is not updated until the next scene simulation update.

Both modes are valid, but mixing a vehicle update, custom Unity-side stabilization/controller logic, and scene simulation can make their timing observably different. The port should expose the choice per scene and use velocity mode for the Isaac-parity test. It should not silently change the global default for every vehicle.

Reference: [PxVehiclePhysXActorUpdateMode](https://nvidia-omniverse.github.io/PhysX/physx/5.4.0/_api_build/struct_px_vehicle_phys_x_actor_update_mode.html).

### 5. Steering, differential, and drivetrain

The standard-drive schema does more than replace a torque scalar. Engine torque, clutch coupling, gear ratio, differential torque ratios, average-wheel-speed ratios, and wheel actuation are solved in the Vehicle2 drivetrain component sequence.

The current Unity/native path already supports the required pieces:

- `VehicleDriveType.Engine` selects the standard engine drive.
- The gear asset includes reverse, neutral, and four forward gears.
- The multi-wheel differential passes both torque ratios and average-wheel-speed ratios.
- RWD assigns `0.5` torque and `0.5` average-speed contribution to each rear wheel.

The working Isaac stage uses equal simple steering on the two front wheels and does not apply the Ackermann helper. Disable the prefab's Ackermann option for the parity baseline. This does not claim Ackermann is generally undesirable; it removes a structural difference while validating the port. Reintroduce it only as a measured A/B test.

Speed-sensitive steering remains necessary, but it can stay in the Unity controller initially. PhysX supports nonlinear command response tables, including response versus longitudinal speed, but the current bridge clears/does not expose that data. Moving the speed curve into native Vehicle2 can be a later consolidation step after behavioral parity.

References: [PhysX Vehicles standard drivetrain and command response](https://nvidia-omniverse.github.io/PhysX/physx/5.6.1/docs/Vehicles.html) and [PhysX schema hierarchy](https://docs.omniverse.nvidia.com/kit/docs/omni_usd_schema_physics/latest/physxschema/hierarchy.html).

### 6. Collision and suspension-query filtering

The working Isaac stage separates four concerns:

- chassis simulation shapes;
- physical wheel cylinder shapes;
- suspension ground queries;
- drivable ground surfaces.

Wheel cylinders may collide with barriers and obstacles, but they must not collide with the road used by the tire/suspension model. Otherwise the kart can receive duplicate support: rigid collision impulses from wheel geometry plus Vehicle2 suspension/tire forces.

The native bridge already supports cylinder geometry, simulation/query-shape flags, and collision groups. The port is therefore mostly prefab/scene configuration plus validation. The native suspension query currently tests static shapes and cannot self-hit dynamic chassis/wheel shapes, so the USD query group is an adapter analogue rather than a schema that must be copied literally.

Do not globally reverse triangle winding in the native cook path. The winding failure was demonstrated in the USD export adapter. Unity did not show the same road-underside failure, so the native action is a regression test that verifies which face is queryable.

Reference: [Omniverse vehicle collision filtering and materials](https://docs.omniverse.nvidia.com/kit/docs/omni_physics/108.0/extensions/ux/source/omni.physx.vehicle/docs/collision_filtering_and_materials.html).

### 7. Substeps and slip denominators

PhysX permits vehicle substeps to vary with forward speed. Its examples commonly use more substeps at low speed and fewer at high speed. The native plugin currently hard-codes three substeps for both direct and standard drive. That already matches this kart's working `3/3` setup, so changing the number is not part of the demonstrated improvement.

Expose low-speed count, high-speed count, and threshold for reproducibility. Retain `3/3` for the kart until profiling proves a different value is stable.

The working Isaac stage explicitly authors:

- active longitudinal denominator: `0.1`;
- lateral denominator: `1.0`;
- passive longitudinal denominator: `4.0`.

Those are also the current `PxVehicleSimulationContext::setToDefault()` values. Expose them for parity and diagnostics, but expect no behavior change from simply serializing the same defaults.

## Current wrapper gap matrix

| Capability | Current state | Required action | Priority |
|---|---|---|---:|
| Full standard engine drive | Implemented end to end | Add parity tests; no architecture change | P1 |
| Multi-wheel differential torque ratios | Implemented | Verify rear ratios | P1 |
| Differential average-wheel-speed ratios | Implemented | Verify rear ratios | P1 |
| Optional Ackermann | Implemented and enabled in prefab | Disable for parity baseline | P1 |
| Actor-local to COM-local suspension pose | Missing | Add explicit conversion at interop boundary | P0 |
| Maximum-compression suspension attachment | Missing for transforms authored at ride height | Add authored-pose mode and conversion | P0 |
| COM-local wheel-pose readback conversion | Missing | Return/apply actor-local pose consistently | P0 |
| Actor update mode | Hard-coded acceleration mode | Expose per scene; select velocity mode for kart parity | P1 |
| Vehicle substep policy | Hard-coded to 3 | Expose low/high/threshold; retain 3/3 | P2 |
| Tire slip denominators | Not exposed; defaults are correct | Expose in scene context | P2 |
| Tire load filter | Implemented in native Unity path | Retain `(0,0)-(3,3)` | P1 |
| USD custom load-filter data | Audit metadata only in current stage | Do not infer that Isaac consumed it | P2 |
| Wheel cylinders/filter groups | Native capability exists | Configure prefab and scene groups | P2 |
| Nonlinear steering-vs-speed in native | PhysX capability not exposed | Keep controller curve initially; consider later bridge | P3 |
| Anti-roll bars | Native wrapper returns no anti-roll data | No action; neither working kart nor sample uses it | Out of scope |

## Implementation plan

### Phase 0 — Freeze a reproducible baseline

1. Preserve all current unrelated dirty Unity work, especially the base `Kart_Tire.asset`, `Kart_Suspension.asset`, controller changes, and existing prefab edits.
2. Treat the prefab-specific high-speed tire/suspension assets as the port target; do not retune shared/global defaults.
3. Record a deterministic Unity run with:
   - fixed timestep and scene gravity;
   - vehicle mass, inertia, and COM;
   - all four initial wheel poses;
   - tire load, jounce, longitudinal/lateral slip, friction, tire forces, chassis velocity, and yaw rate per step;
   - controller steering/throttle/brake commands before Vehicle2 update.
4. Retain the successful Isaac settle and drive trace as the comparison dataset.

Exit criterion: one versioned JSON/CSV trace from each runtime with matching units, axes, wheel order, and command timing.

### Phase 1 — Fix frame semantics before tuning

#### Unity wrapper

1. Add a serialized suspension-pose interpretation enum:
   - `NominalRideHeight` for existing Unity wheel transforms;
   - `MaximumCompression` for direct Vehicle2 authoring.
2. In `GetSuspensionDesc()`, compute the actor-local maximum-compression attachment when the transform is authored at nominal ride height.
3. Include the pose-frame contract in descriptor comments and editor labels.
4. Do not move the visible wheel transforms in the prefab as a substitute for descriptor conversion.

#### Native bridge

1. Treat incoming Unity suspension descriptors as actor-local.
2. Convert the attachment pose with `inverse(cmassLocalPose) * actorLocalAttachment` before assigning `PxVehicleSuspensionParams::suspensionAttachment`.
3. On wheel-state readback, compose `cmassLocalPose * comLocalWheelPose` before returning a Unity actor-local pose.
4. If ABI compatibility prevents changing current functions safely, add versioned descriptor/readback entry points with an explicit frame enum.

#### Tests

- Unit-test identity COM, translated COM, and rotated COM.
- Unit-test nominal-ride-height and maximum-compression authoring modes.
- At static settle, assert expected front/rear jounce and symmetric left/right loads.
- Change COM Y without moving wheel transforms and verify the visible/resting wheel centers remain correct relative to the body.

Exit criterion: the Unity kart settles with wheel centers at one radius above the road, expected jounce within tolerance, and no left/right load bias on level ground.

### Phase 2 — Expose the Vehicle2 simulation context

1. Add a scene-level vehicle context descriptor containing:
   - `PxVehiclePhysXActorUpdateMode`;
   - active longitudinal, lateral, and passive longitudinal slip denominators;
   - low-speed substeps, high-speed substeps, and threshold speed.
2. Preserve existing defaults for old scenes.
3. Configure the kart scene for:
   - `eAPPLY_VELOCITY`;
   - slip denominators `0.1 / 1 / 4`;
   - substeps `3 / 3`.
4. Ensure all vehicles sharing a PhysX scene agree on context-wide values, or explicitly document/validate the ownership rule.

Exit criterion: a runtime diagnostic prints the effective context, and an A/B test can switch update mode without recompiling the plugin.

### Phase 3 — Apply prefab-specific parity settings

1. Keep mass `185`, inertia `(112.9019, 127.4053, 48.00573)`, and COM `(0, -0.2345362, 0)`.
2. Keep wheel radius `0.47500038`, half-width `0.25000137`, mass `6.5`, and set damping `0.28`.
3. Keep suspension values:
   - front: travel `0.07`, stiffness `11000`, damper `1200`, sprung mass `49.59112`;
   - rear: travel `0.08`, stiffness `8750`, damper `1000`, sprung mass `42.90888`.
4. Set the road/tire friction pair used by this track/kart to `1.2` without changing global friction defaults.
5. Keep front tire lateral stiffness `(1.25, 6500)`.
6. Set rear tire lateral stiffness `(1, 8000)`.
7. Keep longitudinal stiffness `50000`, the existing three-point slip graphs, rest loads, and load filters.
8. Disable Ackermann for the parity baseline; use equal front-wheel steering multipliers.
9. Keep the controller's speed-sensitive steering curve initially:
   - full steering through approximately 40 km/h;
   - multiplier approaching `0.45` by 100 km/h;
   - response `5.5`, return `7.0`, response multiplier `0.35`.
10. Disable any unrelated straight-line stability assist for the first physics-parity measurements. Re-enable only after the native tire/suspension behavior is verified.

Exit criterion: settings can be inspected on the prefab/assets and match the exact-value appendix below.

### Phase 4 — Match collision/query roles

1. Create or verify distinct filter groups for chassis, physical wheels, suspension queries, and drivable ground.
2. Use exact X-axis wheel cylinders only if obstacle/barrier contacts are needed.
3. Exclude wheel-cylinder versus drivable-road simulation contacts.
4. Allow wheel cylinders to contact relevant barriers/obstacles.
5. Verify the suspension ray/sweep sees the road top face and ignores the vehicle.
6. Do not change native triangle winding globally unless a focused cook/query regression proves it is wrong there too.

Exit criterion: tire/suspension support is the only support on flat road; wheel geometry still contacts a test curb/barrier as designed.

### Phase 5 — Audit standard-drive parity

Verify rather than redesign:

- engine inertia `0.22`, peak torque `128`, idle omega `2`, max omega `720`;
- engine damping: full throttle `0.12`, zero throttle/clutch engaged `1.2`, disengaged `0.25`;
- normalized torque curve:
  `(0,.58), (.1428571,.6880277), (.2857143,.8675922), (.4285714,.9244315),`
  `(.5714286,.967523), (.7142857,.9999329), (.8571429,.8642851), (1,.72)`;
- gear ratios: reverse `-2.8`, neutral `0`, forward `2.9, 1.9, 1.35, 1.0`;
- final ratio `4.6`, switch time `0.16`;
- autobox up `0.78`, down `0.52`, latency `0.3`;
- clutch strength `14`;
- RWD torque ratios `0,0,0.5,0.5`;
- RWD average-wheel-speed ratios `0,0,0.5,0.5`.

Add a component-sequence test that confirms the standard-drive path is selected and the differential/actuation components run before the substepped tire/drivetrain integration.

Exit criterion: wheel torque and average driven-wheel speed agree with the Isaac configuration for the same engine state, gear, and wheel speeds.

### Phase 6 — Handling validation

Run the same tests in Isaac and Unity at multiple fixed speeds. Do not judge only from one lap.

#### Static tests

- Wheel-center height on level road: radius within 5 mm after settle.
- Front jounce: approximately `0.0442263` m.
- Rear jounce: approximately `0.0481070` m.
- Left/right tire-load difference on level ground: under 1% after transients.
- No wheel-cylinder/road contact pairs.

#### Dynamic tests

1. Constant-radius coast turn at 20, 40, 60, and 80 km/h.
2. Same turns under steady throttle.
3. Throttle lift during a steady turn.
4. Steering step followed by exact steering release.
5. Deliberately induce a rear slide, release steering/throttle, and measure recovery.

Log and compare:

- lateral acceleration and path radius;
- body sideslip angle and lateral velocity;
- yaw rate and yaw-rate decay after steer release;
- per-wheel jounce and tire load;
- per-wheel longitudinal/lateral slip;
- friction coefficient and longitudinal/lateral tire force;
- driven-wheel angular speed;
- commanded versus effective steering.

#### Acceptance criteria

- Low-speed path radius and yaw response remain close to the current Unity baseline.
- Above 40 km/h, lateral acceleration increases without a sudden persistence of body sideslip.
- After steer release, yaw rate and lateral velocity decay toward zero without the vehicle choosing a persistent left/right pull.
- An induced slide recovers while the vehicle is still moving; recovery must not depend on stopping completely.
- Rear tires do not oscillate between large opposite slips during a steady input.
- The result remains stable with straight-line assist disabled.

Tune only after reviewing these traces. If more rear recovery is needed, adjust rear lateral stiffness or the rear high-longitudinal-slip plateau in small increments; do not add a speed-triggered friction discontinuity.

## Exact-value appendix

### Chassis and wheels

```text
mass                       185
moment of inertia          (112.9019, 127.4053, 48.00573)
center of mass             (0, -0.2345362, 0)
wheel radius               0.4750004 (USD), 0.47500038 (Unity serialization)
wheel width                0.5000027
wheel half-width           0.25000137
wheel mass                 6.5
wheel moment of inertia    0.7332824
wheel damping              0.28
```

### Suspension

```text
front travel               0.07
front stiffness            11000
front damping              1200
front sprung mass          49.59112
front static jounce        0.044226266
front attachment Y actor   -0.5043584
front attachment Y COM     -0.2698222

rear travel                0.08
rear stiffness             8750
rear damping               1000
rear sprung mass           42.90888
rear static jounce         0.048106983
rear attachment Y actor    -0.4982391
rear attachment Y COM      -0.2637029
```

### Tires and friction

```text
road/tire friction         1.2
front latStiffX/Y          1.25 / 6500
rear latStiffX/Y           1.0 / 8000
longitudinal stiffness     50000
front friction-vs-slip     (0,1.15), (0.2,1.28), (0.4,1.16)
rear friction-vs-slip      (0,1.30), (0.2,1.38), (0.4,1.30)
load filter                (0,0), (3,3)
active long denominator    0.1
lateral denominator        1.0
passive long denominator   4.0
```

### Controls and integration

```text
maximum steer angle        0.5061455 rad / 29 degrees
Ackermann                  disabled for parity baseline
drive                      standard engine drive, RWD
substeps                   low 3 / high 3
actor update mode          eAPPLY_VELOCITY
```

## Explicit non-goals

- Do not copy the sample's vehicle mass, wheel radius, spring rates, FWD layout, or other scale-dependent values.
- Do not globally change wrapper defaults merely to tune this prefab.
- Do not globally reverse native triangle-mesh winding based only on the USD adapter defect.
- Do not add anti-roll bars as part of this parity port; they were not responsible for the demonstrated improvement.
- Do not add a lateral-speed friction cliff or an artificial “stop sliding above 40 km/h” force.
- Do not rely on a straight-line/yaw stability assist to conceal bad suspension frames or tire loads.
- Do not overwrite the user's unrelated dirty assets or controller work.

## Recommended delivery order

```text
frame contract + tests
  -> maximum-compression attachment conversion
  -> wheel-pose readback conversion
  -> scene-context exposure and velocity update mode
  -> prefab-specific tire/friction/Ackermann settings
  -> collision/query group parity
  -> drivetrain audit
  -> instrumented Isaac/Unity A/B handling runs
  -> only then, small follow-up tire tuning
```

## Primary references

- NVIDIA, [PhysX 5.6.1 Vehicles](https://nvidia-omniverse.github.io/PhysX/physx/5.6.1/docs/Vehicles.html)
- NVIDIA, [PxVehiclePhysXActorUpdateMode](https://nvidia-omniverse.github.io/PhysX/physx/5.4.0/_api_build/struct_px_vehicle_phys_x_actor_update_mode.html)
- NVIDIA, [PxVehicleTireSlipParams](https://nvidia-omniverse.github.io/PhysX/physx/5.5.1/_api_build/structPxVehicleTireSlipParams.html)
- NVIDIA, [PxVehicleSuspensionParams](https://nvidia-omniverse.github.io/PhysX/physx/latest/_api_build/structPxVehicleSuspensionParams.html)
- NVIDIA, [PxVehicleComputeWheelLocalPose](https://nvidia-omniverse.github.io/PhysX/physx/5.5.1/_api_build/function_PxVehicleWheelHelpers_8h_1a032142e71a5f1efde6a1ec7d64e92f1b.html)
- NVIDIA Omniverse, [Vehicle collision filtering and materials](https://docs.omniverse.nvidia.com/kit/docs/omni_physics/108.0/extensions/ux/source/omni.physx.vehicle/docs/collision_filtering_and_materials.html)
- NVIDIA Omniverse, [PhysxVehicleTireAPI](https://docs.omniverse.nvidia.com/kit/docs/omni_usd_schema_physics/latest/class_physx_schema_physx_vehicle_tire_a_p_i.html)
- NVIDIA Omniverse, [PhysX schema hierarchy](https://docs.omniverse.nvidia.com/kit/docs/omni_usd_schema_physics/latest/physxschema/hierarchy.html)
