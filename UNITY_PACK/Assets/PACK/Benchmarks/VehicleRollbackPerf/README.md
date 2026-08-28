# PACK awake-vehicle rollback benchmark

Open `Scenes/PACK_VehicleRollbackPerf.unity` and press Play. The default run measures 16 fully
simulated, awake four-wheel vehicles at 60 Hz while forcing an eight-tick correction on every
benchmark update.

The authoritative input delivered each update changes continuously, so the rollback engine cannot
accept its held prediction. Every valid depth-eight sample must therefore execute nine steps: one
current step plus eight replay steps. The run is marked invalid if the engine truncates that work,
reports another replay depth, or misses a simulation callback.

See the repository document `docs/ROLLBACK_PERFORMANCE.md` for the benchmark ladder, command-line
automation, pass criteria, and interpretation.

## Vehicle source

`VehicleRollbackPerfBootstrap` has an optional `Vehicle Prefab` field.

- When set, each racer is an instance of that authored prefab (a `PhysxVehicle` with
  `PhysxVehicleWheelAttachment` children). The scene ships with
  `Assets/PACK/Prefabs/Kart_PhysX_Vehicle_MeshBody_CylinderWheels.prefab`, which uses a convex-mesh
  chassis shape and simulating cylinder wheel shapes. On spawn the bootstrap rebinds each instance to
  the world's bound scene, marks it `externalSceneMembership`, and strips the `KartTestController`
  and gameplay `Camera` so only the benchmark drives the vehicles.
- When empty, the bootstrap falls back to the procedural `PackBenchmarkVehicleBuilder` (box chassis,
  cooked-prism wheels). Clear the field to A/B the authored prefab against that baseline.

## Comparing prefab and procedural runs

The prefab and the procedural rig are **different vehicles**, so their numbers are not a controlled
comparison and a prefab run must not be read as a regression against the historical procedural p99
baseline. The startup log, the on-screen overlay, and every CSV row now carry the scenario
provenance (`vehicle_source`, `vehicle_prefab`, `drive_type`, `base_throttle`, `ground_group`) so a
result is always self-describing, and a prefab run logs an explicit warning to that effect.

The two rigs differ in three ways, in rough order of how much they move the measured rollback cost:

- **Drivetrain.** The procedural rig is direct drive; the prefab is engine drive with a clutch and
  autobox. Engine drive integrates more per-wheel and drivetrain state each step, which is the
  largest single contributor to the per-step difference and is replayed on every rollback tick.
- **Collision topology.** The prefab's wheels are simulating cylinder shapes filtered off the road;
  the procedural wheels are non-colliding cooked prisms. The extra narrowphase and contacts add
  per-step cost that, again, is paid on every replayed tick.
- **Base throttle.** `0.68` procedural vs `0.98` prefab. Throttle changes how hard the tires and
  solver work, so it does modestly affect the dynamic per-step cost — but it is the smallest of the
  three effects, and it does not change the rollback *structure*: the rollback time cost is
  dominated by `steps replayed × per-step physics cost`, and the step count is fixed by the forced
  correction depth, not by throttle. The throttle split alone will not materially move the p99; the
  drivetrain and collision differences dominate the prefab-vs-procedural gap.

In short: the throttle split matters far less than the fact that the two runs are different
vehicles. To A/B a single change, hold the vehicle source fixed and vary only the change under test.

## Wheel/road collision group contract

Simulating wheels must not collide with the drivable surface, or the suspension raycast and the
rigid contact resolve the road twice. The benchmark puts the ground shape in collision group
`RoadCollisionGroup` (1) and, for a prefab whose wheels are simulation shapes, reads each wheel's
authored `collisionGroup` off the prefab and calls
`PhysxCollisionGroups.SetPairCollides(wheelGroup, roadGroup, false)` before the engine is
initialised (the group table is process-global and folded into the construction hash). The table is
restored with `PhysxCollisionGroups.ResetToDefault()` on teardown. The shipped prefab authors its
wheels into group `2`.
