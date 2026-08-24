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
