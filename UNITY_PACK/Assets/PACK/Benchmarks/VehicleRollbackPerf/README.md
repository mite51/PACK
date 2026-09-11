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

`VehicleRollbackPerfBootstrap` requires its `Vehicle Prefab` field to be set to the one canonical kart
prefab, `Assets/PACK/Prefabs/Kart_PhysX_Vehicle.prefab` (Standard Engine Drive, RWD, filtered cylinder
wheels). There is no separate procedural benchmark rig any more: the benchmark measures the same
vehicle physics the game ships. Each racer is an instance of that prefab; on spawn the bootstrap
rebinds each instance to the world's bound scene, marks it `externalSceneMembership`, and strips the
`KartTestController` and gameplay `Camera` so only the benchmark drives the vehicles. Only presentation
is optional (`showVehicleMeshes`); the physics is never changed for the benchmark.

If the field is left empty the bootstrap throws with a clear message rather than silently building a
different vehicle.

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
