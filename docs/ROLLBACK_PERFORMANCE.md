# Awake-vehicle rollback performance

## Purpose

The Unity scene at
`UNITY_PACK/Assets/PACK/Benchmarks/VehicleRollbackPerf/Scenes/PACK_VehicleRollbackPerf.unity`
is the first executable scale gate for P.A.C.K. It answers one deliberately narrow question:

> On this machine and build, how many representative, fully simulated and awake vehicles can
> complete an eight-tick UNDPWR correction inside the assigned CPU budget?

This is a simulation benchmark, not yet a shipping player-count claim. It does not include Motes,
tools, damage, layered surfaces, race logic, networking, audio, or representative rendering. Those
costs must be added before a playlist field size is approved.

## What the harness measures

Each racer owns one native `PhysxVehicle` with a chassis, four wheels, four tire queries, suspension,
steering, braking, and direct drive. `SimConfig.SleepTicks` is fixed at zero, which keeps every
vehicle awake through UNDPWR's deterministic sleep path. Scripted throttle and steering change every
tick and are applied from `ISimStepHandler.OnBeforeStep`, including every replayed tick.

One late canonical frame is delivered each update. At rollback depth `D`, a valid sample must run:

```text
1 current/confirmed simulation step + D replay steps
```

Eight rollback frames therefore require `MaxSimulationStepsPerFrame >= 9`. The current UNDPWR
default is 8; the harness raises it to 9 and invalidates any sample that executes less work.

The timed `RollbackEngine.Advance` region includes restore, vehicle commands, all native simulation
steps, snapshot capture, and replay bookkeeping. CSV output reports p50/p95/p99/max inputs, per-step
time, restore/capture overhead, snapshot bytes, the retained-history memory estimate, and the machine
identity. Visual creation and rendering are outside the timed region. The interactive scene enables
presentation by default so the run is readable; the ladder script passes `-packNoVisuals` for
CPU-isolated capacity measurements.

## Scenarios

| Layout | Use |
| --- | --- |
| `DistributedLanes` | Separated rolling vehicles. Establishes the per-racer awake vehicle, wheel-query, snapshot, broadphase, and rollback baseline. |
| `DenseStartingGrid` | Closely packed starting rows. Adds dense proximity and likely chassis/vehicle contact during launch. Use it as the first contact stress case. |

Neither replaces the later corner-compression, mixed-surface, maximum-tool, hazard, or Rift Run
benchmarks specified in `TECHNICAL_DESIGN.md`.

## Pass criteria

The default P.A.C.K. target is the technical-design server budget:

- 60 Hz fixed simulation;
- forced rollback depth 8 on every measured update;
- exactly 9 simulation steps and exactly 8 replay steps in every sample;
- no exhausted simulation-step budget;
- total `RollbackEngine.Advance` p99 at or below 12 ms;
- 64 retained snapshots, with their measured memory footprint reported.

At 60 Hz the hard interval is 16.67 ms, but treating that whole interval as the simulation budget
leaves no recovery, networking, scheduling, or operating-system headroom. The 12 ms p99 is the
pre-production target, not a guarantee that 4.67 ms covers every remaining server task.

For an ordinary client, change `Target Rollback P99 Ms` to the CPU slice assigned by that platform's
frame budget. Do not reuse the server target without a client frame-time decomposition.

## Editor smoke run

1. Open the performance scene.
2. Keep `Rollback Depth = 8`, `Tick Rate = 60`, and `Snapshot History Ticks = 64`. Leave the
   presentation enabled while inspecting behavior; turn it off for comparable capacity measurements.
3. Select `Distributed Lanes` and a racer count.
4. Press Play and wait for `COMPLETE`.
5. Treat `INVALID` as a harness/configuration failure, not a performance result. Treat
   `BUDGET FAIL` as a valid measurement that missed the selected p99 target.

CSV files are written beneath:

```text
Application.persistentDataPath/PACK/VehicleRollbackPerf/
```

The Editor is useful for smoke testing only. Capacity decisions should use a standalone Development
Player without the Editor, deep profiling, recording tools, or unrelated background work.

## Field-size ladder

Run both layouts at 8, 16, 32, 48, 64, 96, 128, 192, 256, and 320 racers. Stop a layout after a
clear failure, then repeat around the transition at finer increments. Perform at least three runs
per candidate count and use the worst valid p99, not the most favorable run.

For the first capacity pass, run a depth-zero `DistributedLanes` ladder to establish ordinary
one-step cost, then depth-eight ladders for `DistributedLanes` and `DenseStartingGrid`. The approved
count must pass both depth-eight layouts; the depth-zero result explains how much of the limit comes
from the vehicle step itself versus repeated restore/capture work.

The included `tools/run-vehicle-rollback-ladder.ps1` automates a built player. Example:

```powershell
.\tools\run-vehicle-rollback-ladder.ps1 `
  -PlayerPath .\build\PACK_Benchmark.exe `
  -Layout DistributedLanes `
  -RollbackDepth 8 `
  -BudgetMs 12
```

Supported player overrides are:

```text
-packRacers <int>
-packRollbackDepth <int>
-packTickRate <int>
-packBudgetMs <float>
-packWarmupSeconds <float>
-packMeasurementSeconds <float>
-packLayout DistributedLanes|DenseStartingGrid
-packNoVisuals
-packVisuals
-packQuit
```

## Reading the requirement result

For a candidate count `N`, preserve all of the following from the CSV:

- CPU model, logical processor count, OS, Unity version, and build configuration;
- total rollback p99/max and single-step p99;
- measured snapshot bytes, amortized bytes per racer, and 64-tick history bytes;
- solver iteration counts, tick rate, layout, and exact vehicle definition;
- pass/valid flags and all raw samples.

That record is the minimum demonstrated reference-machine requirement for this version of the
vehicle. It is not legitimate to turn one CPU name into a broad minimum specification without
testing the slowest supported CPU/thermal configuration. A field size passes only below the measured
failure edge and after safety margin for production gameplay and content variance.

## Required follow-up before choosing a player ceiling

1. Replace the benchmark vehicle builder whenever the production tire, drivetrain, flex, damage, or
   assist state changes. Snapshot cost and step cost must represent the shipping vehicle.
2. Add corner compression and persistent vehicle contact.
3. Add mixed-surface wheel queries and maximum legal tools/constraints.
4. Measure managed rollback state for tire heat/wear, damage, assists, race state, and tools.
5. Run 30-minute p99 soaks on minimum clients and server SKUs, including thermal throttling.
6. Add packet-loss, rebuild, presentation, readability, and service gates from `TECHNICAL_DESIGN.md`.

The approved player count remains the minimum of simulation, rollback memory, network,
presentation, readability, service, and matchmaking capacities.
