using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PhysX5ForUnity;
using UNDPWR.Core;
using UNDPWR.Interop;
using UNDPWR.Net;
using UNDPWR.Rollback;
using UNDPWR.Unity;

namespace PACK.Benchmarks
{
    public enum VehicleRollbackPerfLayout
    {
        DistributedLanes = 0,
        DenseStartingGrid = 1
    }

    /// <summary>
    /// Measures the complete UNDPWR restore, vehicle step, capture, and replay path while every
    /// racer is represented by an awake, four-wheel native vehicle.
    /// </summary>
    [AddComponentMenu("PACK/Benchmarks/Vehicle Rollback Performance")]
    [DefaultExecutionOrder(-1000)]
    public sealed class VehicleRollbackPerfBootstrap : MonoBehaviour, ISimStepHandler
    {
        [Header("Field size")]
        [Range(1, 320)]
        [Tooltip("One fully simulated and awake four-wheel vehicle per racer.")]
        public int racerCount = 16;

        [Range(0, 16)]
        [Tooltip("Ticks deliberately rewound and replayed on every benchmark update.")]
        public int rollbackDepth = 8;

        [Header("Pass criteria")]
        [Min(0.1f)]
        [Tooltip("PACK's p99 CPU budget for the complete forced-rollback Advance call.")]
        public float targetRollbackP99Ms = 12.0f;

        [Min(0.0f)]
        public float warmupSeconds = 4.0f;

        [Min(0.1f)]
        public float measurementSeconds = 10.0f;

        [Tooltip("Write one row per measured update to Application.persistentDataPath/PACK/VehicleRollbackPerf.")]
        public bool exportCsv = true;

        [Tooltip("Quit a built player with code 0 on pass, 2 on invalid data, or 3 on budget failure.")]
        public bool quitOnComplete = false;

        [Tooltip("Pause Play mode after an Editor run so the final report remains visible.")]
        public bool pauseEditorOnComplete = true;

        [Header("Simulation")]
        public int tickRate = 60;

        [Range(1, 32)]
        public int solverPositionIterations = 8;

        [Range(1, 16)]
        public int solverVelocityIterations = 2;

        [Range(40, 256)]
        [Tooltip("Retained native snapshots. 64 also satisfies the current network recovery policy.")]
        public int snapshotHistoryTicks = 64;

        [Header("Scenario")]
        public VehicleRollbackPerfLayout layout = VehicleRollbackPerfLayout.DistributedLanes;

        [Tooltip("Create presentation-only kart meshes, ground markings, camera, and lighting.")]
        public bool showVehicleMeshes = true;

        [Tooltip("Move the benchmark camera with the average position of the simulated pack.")]
        public bool followVehiclePack = true;

        [Min(0.8f)]
        [Tooltip("Spawn height; vehicles settle onto their four wheels during warm-up.")]
        public float spawnHeight = 2.0f;

        private const uint GroundId = 1u;
        private const uint FirstVehicleId = 100u;
        private static readonly SimAuthoritativeEvent[] NoEvents = new SimAuthoritativeEvent[0];

        private SimConfig _config;
        private DeterministicWorld _world;
        private RollbackEngine _engine;
        private PhysxScene _boundScene;
        private PhysxVehicle[] _vehicles;
        private bool[] _registered;
        private uint[] _playerIds;
        private Transform _vehicleRoot;
        private Camera _benchmarkCamera;
        private Vector3 _cameraOffset;
        private int _simulationStepBudget;
        private int _wallTick;
        private bool _tornDown;

        private long _stepStartTimestamp;
        private double _frameStepAccumMs;
        private int _frameStepCount;
        private int _lastFrameStepCount;

        private readonly RollingAverage _singleStepMs = new RollingAverage(240);
        private readonly RollingAverage _rollbackFrameMs = new RollingAverage(120);
        private readonly RollingAverage _totalRollbackMs = new RollingAverage(120);
        private readonly RollingAverage _rollbackOverheadMs = new RollingAverage(120);

        private BenchmarkPhase _phase;
        private int _warmupFramesRemaining;
        private int _measurementFrameTarget;
        private readonly List<FrameSample> _frameSamples = new List<FrameSample>();
        private readonly List<double> _stepSamples = new List<double>();
        private int _budgetExhaustedSamples;
        private int _unexpectedReplaySamples;
        private int _unexpectedStepSamples;
        private int _callbackMismatchSamples;
        private int _snapshotBytes;
        private int _managedSnapshotBytes;
        private long _snapshotHistoryBytes;
        private string _resultPath = string.Empty;
        private string _resultSummary = string.Empty;
        private MetricSummary _finalTotal;
        private MetricSummary _finalSim;
        private MetricSummary _finalOverhead;
        private MetricSummary _finalStep;
        private float _fps;

        private void Awake()
        {
            ApplyCommandLineOverrides();

            Application.runInBackground = true;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;

            racerCount = Mathf.Clamp(racerCount, 1, 320);
            rollbackDepth = Mathf.Max(0, rollbackDepth);
            tickRate = Mathf.Max(1, tickRate);
            snapshotHistoryTicks = Mathf.Max(64, snapshotHistoryTicks);
            targetRollbackP99Ms = Mathf.Max(0.1f, targetRollbackP99Ms);
            spawnHeight = Mathf.Max(0.8f, spawnHeight);

            _config = SimConfig.Deterministic;
            _config.TickRate = tickRate;
            _config.SolverPositionIterations = (uint)Mathf.Max(1, solverPositionIterations);
            _config.SolverVelocityIterations = (uint)Mathf.Max(1, solverVelocityIterations);
            _config.SleepTicks = 0u; // The benchmark contract: every vehicle remains awake.
            _config.SnapshotHistory = snapshotHistoryTicks;
            _config.Backend = SimBackendMode.Cpu;

            _world = new DeterministicWorld(_config);
            PackBenchmarkActors.EnsureInitialised();
            _boundScene = SimActorBridge.CreateWorldScene(_world);

            BuildScenario();

            _simulationStepBudget = rollbackDepth + 1;
            SimNetConfig network = SimNetConfig.Authoritative;
            network.MaxSimulationStepsPerFrame = _simulationStepBudget;
            _engine = new RollbackEngine(_world, _playerIds, network);
            _engine.AddHandler(this);
            _engine.Initialise();

            Time.fixedDeltaTime = _config.FixedDeltaTime;
            _warmupFramesRemaining = Mathf.Max(0, Mathf.CeilToInt(warmupSeconds * tickRate));
            _measurementFrameTarget = Mathf.Max(1, Mathf.CeilToInt(measurementSeconds * tickRate));
            _frameSamples.Capacity = Mathf.Max(_frameSamples.Capacity, _measurementFrameTarget);
            _stepSamples.Capacity = Mathf.Max(
                _stepSamples.Capacity, _measurementFrameTarget * _simulationStepBudget);
            _phase = BenchmarkPhase.Warmup;
            if (_warmupFramesRemaining == 0)
            {
                BeginMeasurement();
            }

            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[PACK VehicleRollbackPerf] {0} racers, {1}, depth {2}, step budget {3}, {4} Hz, " +
                "sleep disabled, target p99 {5:F2} ms, warm-up {6} frames, measure {7} frames.",
                racerCount, layout, rollbackDepth, _simulationStepBudget, tickRate,
                targetRollbackP99Ms, _warmupFramesRemaining, _measurementFrameTarget));
        }

        private void BuildScenario()
        {
            _vehicles = new PhysxVehicle[racerCount];
            _registered = new bool[racerCount];
            _playerIds = new uint[racerCount];
            _vehicleRoot = new GameObject("Simulated Racers").transform;

            int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(racerCount)));
            int rows = Mathf.CeilToInt(racerCount / (float)columns);
            float spacingX = layout == VehicleRollbackPerfLayout.DistributedLanes ? 10.0f : 2.15f;
            float spacingZ = layout == VehicleRollbackPerfLayout.DistributedLanes ? 16.0f : 4.75f;
            float halfWidth = Mathf.Max(20.0f, (columns - 1) * spacingX * 0.5f + 4.0f);
            float halfLength = Mathf.Max(20.0f, (rows - 1) * spacingZ * 0.5f + 4.0f);
            const float travelMargin = 220.0f;
            float groundHalfX = halfWidth + travelMargin;
            float groundHalfZ = halfLength + travelMargin;

            IntPtr ground = PackBenchmarkActors.CreateStaticBox(
                new Vector3(0.0f, -0.5f, 0.0f),
                new Vector3(groundHalfX, 0.5f, groundHalfZ));
            _world.Register(GroundId, ground, SimHandleKind.RigidStatic);

            if (showVehicleMeshes)
            {
                PackBenchmarkActors.CreateVisualBox(
                    "Ground",
                    new Vector3(0.0f, -0.5f, 0.0f),
                    new Vector3(groundHalfX * 2.0f, 1.0f, groundHalfZ * 2.0f),
                    new Color(0.24f, 0.27f, 0.30f));

                if (layout == VehicleRollbackPerfLayout.DistributedLanes)
                {
                    for (int column = 0; column < columns; ++column)
                    {
                        float markerX = (column - (columns - 1) * 0.5f) * spacingX;
                        PackBenchmarkActors.CreateVisualBox(
                            "Lane Marker " + (column + 1),
                            new Vector3(markerX, 0.015f, 0.0f),
                            new Vector3(0.10f, 0.03f, groundHalfZ * 2.0f),
                            new Color(0.72f, 0.75f, 0.78f));
                    }
                }
                else
                {
                    for (int row = 0; row < rows; ++row)
                    {
                        float markerZ = (row - (rows - 1) * 0.5f) * spacingZ;
                        PackBenchmarkActors.CreateVisualBox(
                            "Grid Line " + (row + 1),
                            new Vector3(0.0f, 0.015f, markerZ),
                            new Vector3(halfWidth * 2.0f, 0.03f, 0.10f),
                            new Color(0.72f, 0.75f, 0.78f));
                    }
                }

                float cameraDistance = Mathf.Max(30.0f, halfLength * 2.2f);
                float cameraHeight = Mathf.Max(18.0f, halfWidth * 1.4f);
                _cameraOffset = new Vector3(0.0f, cameraHeight, cameraDistance);
                _benchmarkCamera = PackBenchmarkActors.EnsureCameraAndLight(
                    Vector3.zero,
                    cameraDistance,
                    cameraHeight);
            }

            for (int i = 0; i < racerCount; ++i)
            {
                int row = i / columns;
                int column = i % columns;
                float x = (column - (columns - 1) * 0.5f) * spacingX;
                float z = (row - (rows - 1) * 0.5f) * spacingZ;
                Vector3 spawn = new Vector3(x, spawnHeight, z);
                Quaternion rotation = Quaternion.identity;

                PhysxVehicle vehicle = PackBenchmarkVehicleBuilder.Build(
                    _boundScene, _vehicleRoot, i, spawn, rotation, showVehicleMeshes);
                if (vehicle == null || !vehicle.IsFinalized)
                {
                    throw new InvalidOperationException(
                        "A benchmark vehicle failed to finalize. Check PhysXUnity.dll and the local package reference.");
                }

                uint stableId = FirstVehicleId + (uint)i;
                SimActorBridge.Register(_world, stableId, vehicle);
                _registered[i] = true;
                int slot = i;
                vehicle.OnBeforeDestroy += delegate { ReleaseRegistration(slot); };
                _vehicles[i] = vehicle;
                _playerIds[i] = (uint)(i + 1);
            }
        }

        private void ReleaseRegistration(int index)
        {
            if (_registered == null || index < 0 || index >= _registered.Length || !_registered[index]
                || _world == null || !_world.IsValid)
            {
                return;
            }

            _registered[index] = false;
            _world.Unregister(FirstVehicleId + (uint)index);
            _world.CommitPending();
        }

        void ISimStepHandler.OnBeforeStep(
            DeterministicWorld world,
            int tick,
            SimInputFrame inputs,
            bool isReplay)
        {
            _stepStartTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < _vehicles.Length; ++i)
            {
                PhysxVehicle vehicle = _vehicles[i];
                if (vehicle != null)
                {
                    SimVehicleCommands.Apply(vehicle, inputs[i]);
                }
            }
        }

        void ISimStepHandler.OnAfterStep(DeterministicWorld world, int tick, bool isReplay)
        {
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - _stepStartTimestamp;
            double milliseconds = elapsed * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            _singleStepMs.Add(milliseconds);
            _frameStepAccumMs += milliseconds;
            _frameStepCount += 1;
            if (_phase == BenchmarkPhase.Measuring)
            {
                _stepSamples.Add(milliseconds);
            }
        }

        private void FixedUpdate()
        {
            if (_world == null || !_world.IsValid || _phase == BenchmarkPhase.Complete)
            {
                return;
            }

            // Offset by the pending forward move. Depth D then produces exactly D replay steps
            // plus one current step, including the depth-zero control case.
            int deliverTick = _wallTick - rollbackDepth + 1;
            if (deliverTick >= 0)
            {
                SubmitCanonicalFrame(deliverTick);
            }

            _frameStepAccumMs = 0.0;
            _frameStepCount = 0;
            long advanceStart = System.Diagnostics.Stopwatch.GetTimestamp();
            _engine.Advance();
            double totalMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - advanceStart)
                * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

            _lastFrameStepCount = _frameStepCount;
            double overheadMilliseconds = Math.Max(0.0, totalMilliseconds - _frameStepAccumMs);
            _rollbackFrameMs.Add(_frameStepAccumMs);
            _totalRollbackMs.Add(totalMilliseconds);
            _rollbackOverheadMs.Add(overheadMilliseconds);
            UpdateSnapshotSizes();

            if (_phase == BenchmarkPhase.Measuring)
            {
                RecordMeasuredFrame(totalMilliseconds, overheadMilliseconds);
            }
            else if (_phase == BenchmarkPhase.Warmup)
            {
                _warmupFramesRemaining -= 1;
                if (_warmupFramesRemaining <= 0)
                {
                    BeginMeasurement();
                }
            }

            _wallTick += 1;
        }

        private void SubmitCanonicalFrame(int tick)
        {
            SimCanonicalFrame frame = new SimCanonicalFrame();
            frame.Epoch = 1;
            frame.Tick = tick;
            frame.Inputs = new SimCanonicalInput[racerCount];
            for (int i = 0; i < racerCount; ++i)
            {
                frame.Inputs[i].Sequence = (uint)(tick + 1);
                frame.Inputs[i].RequestedTick = tick;
                frame.Inputs[i].Input = MakeInput(_playerIds[i], tick, i);
            }
            frame.Events = NoEvents;
            _engine.SubmitAuthoritativeFrame(frame);
        }

        private static SimInput MakeInput(uint playerId, int tick, int slot)
        {
            SimInput input = SimInput.Neutral(playerId, tick);
            int phase = PositiveModulo(tick + slot * 11, 120);
            int triangle = phase <= 60 ? phase : 120 - phase;
            input.AxisZ = (triangle - 30) / 120.0f;
            input.AxisW = 0.68f + ((tick + slot) & 1) * 0.02f;
            return input;
        }

        private static int PositiveModulo(int value, int modulus)
        {
            int result = value % modulus;
            return result < 0 ? result + modulus : result;
        }

        private void UpdateSnapshotSizes()
        {
            Snapshot snapshot;
            if (!_engine.Snapshots.TryGet(_engine.CurrentTick, out snapshot))
            {
                return;
            }

            _snapshotBytes = snapshot.Size;
            _managedSnapshotBytes = snapshot.EntitySize + snapshot.GameSize;
            _snapshotHistoryBytes = (long)(_snapshotBytes + _managedSnapshotBytes) * snapshotHistoryTicks;
        }

        private void BeginMeasurement()
        {
            _phase = BenchmarkPhase.Measuring;
            _frameSamples.Clear();
            _stepSamples.Clear();
            _budgetExhaustedSamples = 0;
            _unexpectedReplaySamples = 0;
            _unexpectedStepSamples = 0;
            _callbackMismatchSamples = 0;
            _singleStepMs.Clear();
            _rollbackFrameMs.Clear();
            _totalRollbackMs.Clear();
            _rollbackOverheadMs.Clear();
            Debug.Log("[PACK VehicleRollbackPerf] Warm-up complete; measurement started.");
        }

        private void RecordMeasuredFrame(double totalMilliseconds, double overheadMilliseconds)
        {
            FrameSample sample = new FrameSample();
            sample.Index = _frameSamples.Count;
            sample.TotalMs = totalMilliseconds;
            sample.SimMs = _frameStepAccumMs;
            sample.OverheadMs = overheadMilliseconds;
            sample.StepCount = _engine.LastSimulationSteps;
            sample.CallbackStepCount = _frameStepCount;
            sample.ReplayLength = _engine.LastReplayLength;
            sample.BudgetExhausted = _engine.BudgetExhausted;
            _frameSamples.Add(sample);

            if (sample.BudgetExhausted) _budgetExhaustedSamples += 1;
            if (sample.ReplayLength != rollbackDepth) _unexpectedReplaySamples += 1;
            if (sample.StepCount != _simulationStepBudget) _unexpectedStepSamples += 1;
            if (sample.CallbackStepCount != sample.StepCount) _callbackMismatchSamples += 1;

            if (_frameSamples.Count >= _measurementFrameTarget)
            {
                CompleteMeasurement();
            }
        }

        private void CompleteMeasurement()
        {
            _phase = BenchmarkPhase.Complete;
            int count = _frameSamples.Count;
            double[] total = new double[count];
            double[] simulation = new double[count];
            double[] overhead = new double[count];
            for (int i = 0; i < count; ++i)
            {
                total[i] = _frameSamples[i].TotalMs;
                simulation[i] = _frameSamples[i].SimMs;
                overhead[i] = _frameSamples[i].OverheadMs;
            }

            _finalTotal = MetricSummary.From(total);
            _finalSim = MetricSummary.From(simulation);
            _finalOverhead = MetricSummary.From(overhead);
            _finalStep = MetricSummary.From(_stepSamples.ToArray());

            _resultSummary = string.Format(
                CultureInfo.InvariantCulture,
                "{0}: {1} racers, depth {2} ({3} steps), total p50/p95/p99/max " +
                "{4:F3}/{5:F3}/{6:F3}/{7:F3} ms, step p99 {8:F3} ms, snapshot {9} bytes " +
                "({10:F1} bytes/racer amortized), {11:F2} MiB for {12} ticks.",
                BenchmarkPassed ? "PASS" : (IsResultValid ? "FAIL_BUDGET" : "INVALID"),
                racerCount, rollbackDepth, _simulationStepBudget,
                _finalTotal.P50, _finalTotal.P95, _finalTotal.P99, _finalTotal.Max,
                _finalStep.P99, _snapshotBytes + _managedSnapshotBytes,
                (_snapshotBytes + _managedSnapshotBytes) / (double)racerCount,
                _snapshotHistoryBytes / (1024.0 * 1024.0), snapshotHistoryTicks);

            if (BenchmarkPassed)
            {
                Debug.Log("[PACK VehicleRollbackPerf] " + _resultSummary);
            }
            else
            {
                Debug.LogError(string.Format(
                    CultureInfo.InvariantCulture,
                    "[PACK VehicleRollbackPerf] {0} Target p99 {1:F3} ms. Invalid counts: " +
                    "budget exhausted {2}, replay mismatch {3}, step mismatch {4}, callback mismatch {5}.",
                    _resultSummary, targetRollbackP99Ms, _budgetExhaustedSamples,
                    _unexpectedReplaySamples, _unexpectedStepSamples, _callbackMismatchSamples));
            }

            if (exportCsv)
            {
                ExportCsv();
            }

            if (quitOnComplete)
            {
                Application.Quit(!IsResultValid ? 2 : (BenchmarkPassed ? 0 : 3));
            }
#if UNITY_EDITOR
            else if (pauseEditorOnComplete)
            {
                UnityEditor.EditorApplication.isPaused = true;
            }
#endif
        }

        private bool IsResultValid
        {
            get
            {
                return _budgetExhaustedSamples == 0
                    && _unexpectedReplaySamples == 0
                    && _unexpectedStepSamples == 0
                    && _callbackMismatchSamples == 0;
            }
        }

        private bool BenchmarkPassed
        {
            get { return IsResultValid && _finalTotal.P99 <= targetRollbackP99Ms; }
        }

        private void ExportCsv()
        {
            try
            {
                string directory = Path.Combine(
                    Application.persistentDataPath, "PACK", "VehicleRollbackPerf");
                Directory.CreateDirectory(directory);
                string timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string fileName = string.Format(
                    CultureInfo.InvariantCulture,
                    "vehicle_rollback_{0}_{1}_d{2}_{3}.csv",
                    layout, racerCount, rollbackDepth, timestamp);
                _resultPath = Path.Combine(directory, fileName);

                StringBuilder csv = new StringBuilder(2048 + _frameSamples.Count * 256);
                csv.AppendLine(
                    "timestamp_utc,unity_version,platform,operating_system,processor,processor_count," +
                    "system_memory_mb,graphics_device,layout,racer_count,rollback_depth,step_budget," +
                    "tick_rate,solver_position_iterations,solver_velocity_iterations,snapshot_history_ticks," +
                    "snapshot_bytes,managed_snapshot_bytes,snapshot_history_bytes,target_p99_ms," +
                    "sample_index,actual_steps,callback_steps,replay_length,budget_exhausted,total_ms," +
                    "physics_step_total_ms,rollback_overhead_ms,mean_step_ms,result_valid,result_pass");

                string unity = Csv(Application.unityVersion);
                string platform = Csv(Application.platform.ToString());
                string operatingSystem = Csv(SystemInfo.operatingSystem);
                string processor = Csv(SystemInfo.processorType);
                string graphics = Csv(SystemInfo.graphicsDeviceName);
                string layoutName = Csv(layout.ToString());
                string valid = IsResultValid ? "1" : "0";
                string pass = BenchmarkPassed ? "1" : "0";

                for (int i = 0; i < _frameSamples.Count; ++i)
                {
                    FrameSample sample = _frameSamples[i];
                    double meanStep = sample.StepCount > 0 ? sample.SimMs / sample.StepCount : 0.0;
                    csv.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13},{14},{15}," +
                        "{16},{17},{18},{19:R},{20},{21},{22},{23},{24},{25:R},{26:R},{27:R},{28:R},{29},{30}\n",
                        timestamp, unity, platform, operatingSystem, processor, SystemInfo.processorCount,
                        SystemInfo.systemMemorySize, graphics, layoutName, racerCount, rollbackDepth,
                        _simulationStepBudget, tickRate, solverPositionIterations, solverVelocityIterations,
                        snapshotHistoryTicks, _snapshotBytes, _managedSnapshotBytes, _snapshotHistoryBytes,
                        targetRollbackP99Ms, sample.Index, sample.StepCount, sample.CallbackStepCount,
                        sample.ReplayLength, sample.BudgetExhausted ? 1 : 0, sample.TotalMs, sample.SimMs,
                        sample.OverheadMs, meanStep, valid, pass);
                }

                File.WriteAllText(_resultPath, csv.ToString(), Encoding.UTF8);
                Debug.Log("[PACK VehicleRollbackPerf] CSV written to " + _resultPath);
            }
            catch (Exception exception)
            {
                _resultPath = "CSV export failed: " + exception.Message;
                Debug.LogError("[PACK VehicleRollbackPerf] " + _resultPath);
            }
        }

        private static string Csv(string value)
        {
            if (value == null) return "\"\"";
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            if (delta > 0.0f)
            {
                float instant = 1.0f / delta;
                _fps = _fps <= 0.0f ? instant : Mathf.Lerp(_fps, instant, 0.1f);
            }
        }

        private void LateUpdate()
        {
            if (!showVehicleMeshes || !followVehiclePack || _benchmarkCamera == null
                || _vehicles == null || _vehicles.Length == 0)
            {
                return;
            }

            Vector3 packCenter = Vector3.zero;
            int visibleVehicles = 0;
            for (int i = 0; i < _vehicles.Length; ++i)
            {
                PhysxVehicle vehicle = _vehicles[i];
                if (vehicle != null)
                {
                    packCenter += vehicle.transform.position;
                    visibleVehicles += 1;
                }
            }

            if (visibleVehicles == 0)
            {
                return;
            }

            packCenter /= visibleVehicles;
            Vector3 desiredPosition = packCenter + _cameraOffset;
            float blend = 1.0f - Mathf.Exp(-3.0f * Time.unscaledDeltaTime);
            _benchmarkCamera.transform.position = Vector3.Lerp(
                _benchmarkCamera.transform.position, desiredPosition, blend);
            _benchmarkCamera.transform.LookAt(packCenter + Vector3.up * 0.4f);
        }

        private void OnGUI()
        {
            if (_engine == null)
            {
                return;
            }

            Color previousColor = GUI.color;
            if (_phase == BenchmarkPhase.Complete)
            {
                GUI.color = BenchmarkPassed
                    ? new Color(0.55f, 1.0f, 0.55f)
                    : new Color(1.0f, 0.55f, 0.55f);
            }

            GUI.Box(
                new Rect(10, 10, 620, 500),
                _phase == BenchmarkPhase.Complete
                    ? (BenchmarkPassed ? "COMPLETE - PASS" : (IsResultValid ? "COMPLETE - BUDGET FAIL" : "COMPLETE - INVALID"))
                    : "PACK Awake-Vehicle Rollback Benchmark");
            GUI.color = previousColor;

            int y = 34;
            Label(ref y, string.Format("Phase:                  {0} {1}", _phase, PhaseProgress));
            Label(ref y, string.Format("Scenario:               {0}", layout));
            Label(ref y, string.Format("Awake vehicles:         {0} (sleep disabled)", racerCount));
            Label(ref y, string.Format("Rollback:               {0} ticks => {1} required steps", rollbackDepth, _simulationStepBudget));
            Label(ref y, string.Format("Actual replay / steps:  {0} / {1}", _engine.LastReplayLength, _lastFrameStepCount));
            Label(ref y, string.Format("Tick / hard interval:   {0} Hz / {1:F3} ms", tickRate, 1000.0f / tickRate));
            Label(ref y, string.Format("PACK target p99:        {0:F3} ms", targetRollbackP99Ms));
            Label(ref y, string.Format("FPS (informational):    {0:F1}", _fps));
            Label(ref y, string.Format("Avg single step:        {0:F3} ms", _singleStepMs.Average));
            Label(ref y, string.Format("Avg forced rollback:    {0:F3} ms", _totalRollbackMs.Average));
            Label(ref y, string.Format("  vehicle physics:      {0:F3} ms", _rollbackFrameMs.Average));
            Label(ref y, string.Format("  restore/capture/etc:  {0:F3} ms", _rollbackOverheadMs.Average));
            Label(ref y, string.Format("Snapshot / history:     {0:N0} B / {1:F2} MiB", _snapshotBytes + _managedSnapshotBytes, _snapshotHistoryBytes / (1024.0 * 1024.0)));
            Label(ref y, string.Format("Budget exhausted:       {0}", _engine.BudgetExhausted ? "YES" : "no"));

            if (_phase == BenchmarkPhase.Complete)
            {
                y += 4;
                Label(ref y, string.Format("Verdict:                {0}", BenchmarkPassed ? "PASS" : (IsResultValid ? "FAIL P99 BUDGET" : "INVALID RUN")));
                Label(ref y, string.Format("Total p50/p95/p99/max:  {0:F3} / {1:F3} / {2:F3} / {3:F3} ms",
                    _finalTotal.P50, _finalTotal.P95, _finalTotal.P99, _finalTotal.Max));
                Label(ref y, string.Format("Step p50/p95/p99:       {0:F3} / {1:F3} / {2:F3} ms",
                    _finalStep.P50, _finalStep.P95, _finalStep.P99));
                if (!string.IsNullOrEmpty(_resultPath))
                {
                    Label(ref y, "CSV path:");
                    GUI.TextArea(new Rect(20, y, 590, 44), _resultPath);
                }
            }
        }

        private string PhaseProgress
        {
            get
            {
                if (_phase == BenchmarkPhase.Warmup)
                {
                    return string.Format("({0} frames remaining)", Mathf.Max(0, _warmupFramesRemaining));
                }
                if (_phase == BenchmarkPhase.Measuring)
                {
                    return string.Format("({0}/{1})", _frameSamples.Count, _measurementFrameTarget);
                }
                return string.Empty;
            }
        }

        private static void Label(ref int y, string value)
        {
            GUI.Label(new Rect(20, y, 590, 20), value);
            y += 20;
        }

        private void ApplyCommandLineOverrides()
        {
            string[] arguments = Environment.GetCommandLineArgs();
            ReadInt(arguments, "-packRacers", ref racerCount);
            ReadInt(arguments, "-packRollbackDepth", ref rollbackDepth);
            ReadInt(arguments, "-packTickRate", ref tickRate);
            ReadFloat(arguments, "-packBudgetMs", ref targetRollbackP99Ms);
            ReadFloat(arguments, "-packWarmupSeconds", ref warmupSeconds);
            ReadFloat(arguments, "-packMeasurementSeconds", ref measurementSeconds);

            string layoutValue;
            if (ReadString(arguments, "-packLayout", out layoutValue))
            {
                VehicleRollbackPerfLayout parsed;
                if (Enum.TryParse(layoutValue, true, out parsed))
                {
                    layout = parsed;
                }
            }

            if (HasArgument(arguments, "-packNoVisuals")) showVehicleMeshes = false;
            if (HasArgument(arguments, "-packVisuals")) showVehicleMeshes = true;
            if (HasArgument(arguments, "-packQuit")) quitOnComplete = true;
        }

        private static void ReadInt(string[] arguments, string name, ref int value)
        {
            string text;
            int parsed;
            if (ReadString(arguments, name, out text)
                && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
            {
                value = parsed;
            }
        }

        private static void ReadFloat(string[] arguments, string name, ref float value)
        {
            string text;
            float parsed;
            if (ReadString(arguments, name, out text)
                && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                value = parsed;
            }
        }

        private static bool ReadString(string[] arguments, string name, out string value)
        {
            for (int i = 0; i + 1 < arguments.Length; ++i)
            {
                if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    value = arguments[i + 1];
                    return true;
                }
            }
            value = null;
            return false;
        }

        private static bool HasArgument(string[] arguments, string name)
        {
            for (int i = 0; i < arguments.Length; ++i)
            {
                if (string.Equals(arguments[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private void OnDestroy()
        {
            TearDown();
        }

        private void TearDown()
        {
            if (_tornDown)
            {
                return;
            }
            _tornDown = true;

            if (_engine != null)
            {
                _engine.RemoveHandler(this);
                _engine = null;
            }

            if (_world != null && _world.IsValid && _registered != null)
            {
                for (int i = 0; i < _registered.Length; ++i)
                {
                    if (_registered[i])
                    {
                        _registered[i] = false;
                        _world.Unregister(FirstVehicleId + (uint)i);
                    }
                }
                _world.CommitPending();
            }

            if (_world != null)
            {
                _world.Dispose();
                _world = null;
            }

            if (_vehicleRoot != null)
            {
                Destroy(_vehicleRoot.gameObject);
                _vehicleRoot = null;
            }
            if (_boundScene != null)
            {
                Destroy(_boundScene);
                _boundScene = null;
            }
        }

        private enum BenchmarkPhase
        {
            Warmup,
            Measuring,
            Complete
        }

        private struct FrameSample
        {
            public int Index;
            public int StepCount;
            public int CallbackStepCount;
            public int ReplayLength;
            public bool BudgetExhausted;
            public double TotalMs;
            public double SimMs;
            public double OverheadMs;
        }

        private struct MetricSummary
        {
            public double P50;
            public double P95;
            public double P99;
            public double Max;

            public static MetricSummary From(double[] samples)
            {
                MetricSummary result = new MetricSummary();
                if (samples == null || samples.Length == 0)
                {
                    return result;
                }
                Array.Sort(samples);
                result.P50 = Percentile(samples, 0.50);
                result.P95 = Percentile(samples, 0.95);
                result.P99 = Percentile(samples, 0.99);
                result.Max = samples[samples.Length - 1];
                return result;
            }

            private static double Percentile(double[] sorted, double percentile)
            {
                double position = (sorted.Length - 1) * percentile;
                int lower = (int)Math.Floor(position);
                int upper = Math.Min(sorted.Length - 1, lower + 1);
                double fraction = position - lower;
                return sorted[lower] + (sorted[upper] - sorted[lower]) * fraction;
            }
        }

        private sealed class RollingAverage
        {
            private readonly double[] _values;
            private int _count;
            private int _next;
            private double _sum;

            public double Average { get { return _count == 0 ? 0.0 : _sum / _count; } }

            public RollingAverage(int capacity)
            {
                _values = new double[Mathf.Max(1, capacity)];
            }

            public void Add(double value)
            {
                if (_count == _values.Length)
                {
                    _sum -= _values[_next];
                }
                else
                {
                    _count += 1;
                }
                _values[_next] = value;
                _sum += value;
                _next = (_next + 1) % _values.Length;
            }

            public void Clear()
            {
                Array.Clear(_values, 0, _values.Length);
                _count = 0;
                _next = 0;
                _sum = 0.0;
            }
        }
    }
}
