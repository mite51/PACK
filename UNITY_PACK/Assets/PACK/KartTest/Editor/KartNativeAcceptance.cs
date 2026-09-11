using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PhysX5ForUnity;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PACK.KartTest.Editor
{
    /// <summary>Native acceptance on an isolated flat pad and the authored oval. Uses the live controller.</summary>
    [InitializeOnLoad]
    public static class KartNativeAcceptance
    {
        private const float Dt = 1f / KartStats.TickRate;
        private const string Request = "Logs/KartPortValidate.request";
        private const string ScenePath = "Assets/PACK/KartTest/Scenes/KartRoundTrackTest.unity";
        private static bool _running;
        private static SceneSetup[] _previousScenes;
        private static double _started;
        private static readonly List<Result> Results = new List<Result>();
        [Serializable] private sealed class Result
        {
            public string name;
            public KartStats stats;
            public bool passed;
            public float zeroTo40, finalSpeed, peakSpeed, peakSlip, minRearGrip, stoppingDistance,
                stoppingTime, minUpright, laps, maxTrackError, cornerMinSpeed, boostGain,
                halfFuel, refilledFuel, resumedFuel;
            public int directionChanges;
        }
        [Serializable] private sealed class Report
        {
            public int model_version = KartStats.ModelVersion, mapping_revision = KartStats.MappingRevision;
            public string unity_version, scene, grounding = "native tire load > 1 N on at least two wheels; cached every fourth tick";
            public float dt = Dt;
            public Result[] trials;
        }
        static KartNativeAcceptance() { EditorApplication.update += CheckRequest; }
        private static void CheckRequest()
        {
            if (_running || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlaying) return;
            if (!File.Exists(Request)) return;
            File.Delete(Request);
            Run();
        }
        [MenuItem("PACK/Kart Test/Run Arcade Native Acceptance")]
        public static void Run()
        {
            if (_running || EditorApplication.isPlaying) throw new InvalidOperationException("Run from Edit Mode.");
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
                if (UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save scene edits before running native acceptance.");
            KartControllerChecks.Run();
            _previousScenes = EditorSceneManager.GetSceneManagerSetup();
            EditorSceneManager.OpenScene(ScenePath);
            _running = true; _started = EditorApplication.timeSinceStartup; Results.Clear();
            EditorApplication.update += WaitForPlay;
            EditorApplication.EnterPlaymode();
        }
        private static void WaitForPlay()
        {
            if (!EditorApplication.isPlaying)
            {
                if (EditorApplication.timeSinceStartup - _started > 120) Finish("Timed out entering Play Mode.");
                return;
            }
            var controller = UnityEngine.Object.FindAnyObjectByType<KartTestController>();
            if (controller == null || controller.vehicle == null || !controller.vehicle.IsFinalized) return;
            EditorApplication.update -= WaitForPlay;
            try
            {
                var driver = UnityEngine.Object.FindAnyObjectByType<KartPhysxSimulationDriver>();
                driver.enabled = false; // This synchronous test loop now owns all native steps.
                Vector3 ovalStart = controller.resetPosition;
                Vector3 ovalRotation = controller.resetEulerAngles;
                var pad = new GameObject("Acceptance_Flat_Pad"); pad.SetActive(false);
                pad.transform.position = new Vector3(0, -.5f, 2000);
                pad.AddComponent<PhysxBoxGeometry>().Size = new Vector3(3000, 1, 3000);
                var shape = pad.AddComponent<PhysxShape>(); shape.Material = controller.vehicle.chassisMaterial; shape.CollisionGroup = 1;
                pad.AddComponent<PhysxStaticRigidActor>().Scene = controller.vehicle.Scene;
                pad.SetActive(true);
                controller.UseScriptedInput = true;
                controller.resetPosition = new Vector3(0, 1.2f, 2000); controller.resetEulerAngles = Vector3.zero;
                Directory.CreateDirectory("Logs/KartAcceptance");
                foreach (string name in new[] { "launch", "acceleration_max", "brake", "braking_max", "release60", "boost", "boost_max", "boost_partial", "handbrake", "drift", "reverse" })
                {
                    var stats = new KartStats();
                    if (name == "acceleration_max") stats.acceleration = 1;
                    if (name == "braking_max") stats.braking = 1;
                    if (name == "boost_max") stats.boost = 1;
                    RunTrial(controller, name, stats);
                }
                controller.resetPosition = ovalStart; controller.resetEulerAngles = ovalRotation;
                RunOval(controller, new KartStats { grip = 1 }, "oval_grip_max");
                RunOval(controller, new KartStats { grip = 1, acceleration = 1 }, "oval_grip_acceleration_max");
                File.WriteAllText("Logs/KartAcceptance/summary.json", JsonUtility.ToJson(new Report {
                    unity_version = Application.unityVersion, scene = ScenePath, trials = Results.ToArray() }, true));
                Finish(Results.All(r => r.passed) ? null : "One or more native acceptance bands failed; inspect Logs/KartAcceptance.");
            }
            catch (Exception e) { Finish(e.ToString()); }
        }
        private static void Settle(KartTestController c, KartStats stats)
        {
            c.ApplyStats(stats); c.ScriptedInput = default;
            for (int i = 0; i < KartStats.TickRate; i++) { c.BeforePhysicsStep(Dt); Physx.StepPhysics(Dt); c.Adapter.AfterStep(); }
        }
        private static void RunTrial(KartTestController c, string name, KartStats stats)
        {
            Settle(c, stats);
            var result = new Result { name = name, stats = stats.Copy(), zeroTo40 = -1, minRearGrip = 1, minUpright = 1, stoppingTime = -1 };
            float brakeAt = -1, turnAt = -1, boostStartSpeed = 0; Vector3 stopStart = default;
            int previousDirection = 1;
            using var csv = new StreamWriter($"Logs/KartAcceptance/{name}.csv");
            WriteHeader(csv);
            int ticks = (name == "launch" || name == "acceleration_max" ? 8 : 12) * KartStats.TickRate;
            for (int i = 0; i < ticks; i++)
            {
                float time = i * Dt;
                var before = c.Adapter.ReadBody();
                var input = new KartInput { Forward = 1 };
                if (name == "brake" || name == "braking_max")
                {
                    if (brakeAt < 0 && before.Speed >= 60) { brakeAt = time; stopStart = before.Position; }
                    if (brakeAt >= 0) input = new KartInput { Backward = 1, BrakeOnly = true };
                }
                if (name.StartsWith("boost")) input.Boost = time >= 4 && time < 7;
                if (name == "boost_partial") input.Boost = i >= 480 && i < 588 || i >= 708 && i < 762;
                if (name == "release60")
                {
                    if (turnAt < 0 && before.Speed >= 59.5f) turnAt = time;
                    input = new KartInput { Forward = Mathf.Clamp01(.45f + (60 - before.Speed) * .35f),
                        Backward = Mathf.Clamp((before.Speed - 60) * .08f, 0, .4f), BrakeOnly = true,
                        Steer = turnAt >= 0 && time - turnAt < 2 ? .7f : 0 };
                }
                if (name == "handbrake" && time >= 4 && time < 4.85f) { input.Handbrake = 1; input.Steer = .75f; }
                if (name == "drift") { input.Forward = time > 3 ? .8f : 1; input.Drift = time > 3 && time < 6; input.Steer = input.Drift ? .85f : 0; }
                if (name == "reverse") input = time < 3 || time >= 8 ? new KartInput { Forward = 1 } : new KartInput { Backward = 1 };
                c.ScriptedInput = input; c.BeforePhysicsStep(Dt); Physx.StepPhysics(Dt); c.Adapter.AfterStep();
                var after = c.Adapter.ReadBody(); var state = c.Adapter.Controller.State;
                if (i == 480) boostStartSpeed = before.Speed;
                if (i + 1 == 516) result.boostGain = after.Speed - boostStartSpeed;
                if (i + 1 == 588) result.halfFuel = c.Adapter.Controller.FuelFraction;
                if (i + 1 == 708) result.refilledFuel = c.Adapter.Controller.FuelFraction;
                if (i + 1 == 762) result.resumedFuel = c.Adapter.Controller.FuelFraction;
                if (state.Direction != previousDirection) result.directionChanges++;
                previousDirection = state.Direction;
                if (result.zeroTo40 < 0 && after.Speed >= 40) result.zeroTo40 = time + Dt;
                result.finalSpeed = after.Speed; result.peakSpeed = Mathf.Max(result.peakSpeed, after.Speed);
                result.peakSlip = Mathf.Max(result.peakSlip, Mathf.Abs(after.Slip));
                result.minRearGrip = Mathf.Min(result.minRearGrip, state.RearGrip); result.minUpright = Mathf.Min(result.minUpright, after.Upright);
                if (brakeAt >= 0 && result.stoppingTime < 0 && after.Speed < 1)
                { result.stoppingTime = time + Dt - brakeAt; result.stoppingDistance = Vector3.Distance(after.Position, stopStart); }
                WriteRow(csv, time + Dt, c, before, after);
            }
            result.passed = name switch {
                "launch" => result.zeroTo40 >= 1.7f && result.zeroTo40 <= 2.3f && result.finalSpeed >= 68 && result.finalSpeed <= 71,
                "acceleration_max" => result.zeroTo40 >= .4f && result.zeroTo40 <= .85f && result.finalSpeed >= 68 && result.finalSpeed <= 71,
                "brake" => result.stoppingDistance >= 12 && result.stoppingDistance <= 20 && result.finalSpeed < 1,
                "braking_max" => result.stoppingDistance >= 3 && result.stoppingDistance <= 6 && result.stoppingTime > 0 && result.stoppingTime < .8f && result.finalSpeed < 1,
                "boost" => Mathf.Abs(result.peakSpeed - 105) < 3 && result.finalSpeed < 72 && result.boostGain > 20,
                "boost_max" => Mathf.Abs(result.peakSpeed - 120) < 3 && result.finalSpeed < 72 && result.boostGain > 20,
                "boost_partial" => Mathf.Abs(result.halfFuel - .5f) < .001f && Mathf.Abs(result.refilledFuel - .75f) < .001f
                    && Mathf.Abs(result.resumedFuel - .5f) < .001f && result.boostGain > 20,
                "release60" => turnAt >= 0 && result.peakSlip < 8 && Mathf.Abs(c.Adapter.ReadBody().Angular.y) < .05f && Mathf.Abs(c.Adapter.ReadBody().Slip) < 1,
                "handbrake" => result.peakSlip > 30 && result.minRearGrip < .3f && Mathf.Abs(c.Adapter.ReadBody().Slip) < 3,
                "drift" => result.peakSlip > 5 && result.peakSpeed > 85 && Mathf.Abs(c.Adapter.ReadBody().Slip) < 3,
                "reverse" => result.directionChanges == 2,
                _ => false };
            Results.Add(result);
            Debug.Log("[KartAcceptance] " + JsonUtility.ToJson(result));
        }
        private const float Straight = 56, Radius = 20;
        private static float Length => 2 * Straight + 2 * Mathf.PI * Radius;
        private static Vector3 Point(float distance)
        {
            float s = Mathf.Repeat(distance, Length), arc = Mathf.PI * Radius;
            if (s < Straight) return new Vector3(-28 + s, 0, 20);
            s -= Straight;
            if (s < arc) return new Vector3(28 + Radius * Mathf.Sin(s / Radius), 0, Radius * Mathf.Cos(s / Radius));
            s -= arc;
            if (s < Straight) return new Vector3(28 - s, 0, -20);
            s -= Straight;
            return new Vector3(-28 - Radius * Mathf.Sin(s / Radius), 0, -Radius * Mathf.Cos(s / Radius));
        }
        private static float Project(Vector3 position, out float error)
        {
            float right = position.x < 28 ? (position.z >= 0 ? 0 : Mathf.PI) : Mathf.Clamp(Mathf.Atan2(position.x - 28, position.z), 0, Mathf.PI);
            float left = position.x > -28 ? (position.z <= 0 ? 0 : Mathf.PI) : Mathf.Clamp(Mathf.Atan2(-position.x - 28, -position.z), 0, Mathf.PI);
            float arc = Mathf.PI * Radius;
            float[] candidates = { Mathf.Clamp(position.x + 28, 0, Straight), Straight + right * Radius,
                Straight + arc + Mathf.Clamp(28 - position.x, 0, Straight), 2 * Straight + arc + left * Radius };
            error = float.MaxValue; float nearest = 0; position.y = 0;
            foreach (float candidate in candidates)
            { float e = Vector3.Distance(Point(candidate), position); if (e < error) { error = e; nearest = Mathf.Repeat(candidate, Length); } }
            return nearest;
        }
        private static void RunOval(KartTestController c, KartStats stats, string name)
        {
            Settle(c, stats);
            var result = new Result { name = name, stats = stats.Copy(), minUpright = 1, cornerMinSpeed = 999 };
            float previous = Project(c.Adapter.ReadBody().Position, out _), progress = 0;
            using var csv = new StreamWriter($"Logs/KartAcceptance/{name}.csv"); WriteHeader(csv);
            for (int i = 0; i < 60 * KartStats.TickRate; i++)
            {
                var before = c.Adapter.ReadBody();
                float s = Project(before.Position, out _);
                Vector3 offset = Point(s + 7 + before.Speed / 3.6f * .12f) - before.Position; offset.y = 0;
                float angle = Mathf.Atan2(2 * KartTune.Wheelbase * Vector3.Dot(offset, before.Right), offset.sqrMagnitude);
                c.ScriptedInput = new KartInput { Forward = 1, Steer = Mathf.Clamp(angle / c.Adapter.Controller.Tune.SteeringLimit(before.Speed), -1, 1) };
                c.BeforePhysicsStep(Dt); Physx.StepPhysics(Dt); c.Adapter.AfterStep();
                var after = c.Adapter.ReadBody();
                s = Project(after.Position, out float error);
                progress += Mathf.Repeat(s - previous + Length / 2, Length) - Length / 2; previous = s;
                result.laps = progress / Length; result.maxTrackError = Mathf.Max(result.maxTrackError, error);
                result.minUpright = Mathf.Min(result.minUpright, after.Upright);
                bool corner = s > Straight && s < Straight + Mathf.PI * Radius || s > 2 * Straight + Mathf.PI * Radius;
                if (result.laps > 1 && corner) result.cornerMinSpeed = Mathf.Min(result.cornerMinSpeed, after.Speed);
                WriteRow(csv, (i + 1) * Dt, c, before, after);
                if (result.laps >= 2 || error > 3.4f || after.Upright < .8f) break;
            }
            result.passed = result.laps >= 2 && result.maxTrackError < 2 && result.minUpright > .98f && result.cornerMinSpeed > 68 && result.cornerMinSpeed < 999;
            Results.Add(result); Debug.Log("[KartAcceptance] " + JsonUtility.ToJson(result));
        }
        private static void WriteHeader(StreamWriter csv) => csv.WriteLine("time_s,x_m,y_m,z_m,speed_kph,signed_speed_kph,side_mps,slip_deg,yaw_rad_s,desired_yaw_rad_s,upright,long_accel_mps2,forward_input,backward_input,steer_input,throttle,brake,handbrake,steer,steer_limit_deg,direction,native_contact_wheels,drift_charge_s,rear_grip_scale,boost_source,boost_fuel_s,boost_fuel_fraction,mini_left_s,launch_n,brake_n,boost_n,lateral_n,yaw_nm,upright_nm,native_engine_rad_s,native_gear");
        private static void WriteRow(StreamWriter csv, float time, KartTestController c, KartBodyState before, KartBodyState after)
        {
            var controller = c.Adapter.Controller; var s = controller.State; var o = controller.Output;
            var drive = c.vehicle.GetDriveState(); var input = c.ScriptedInput;
            float[] values = { time, after.Position.x, after.Position.y, after.Position.z, after.Speed, after.ForwardSpeed * 3.6f,
                after.SideSpeed, after.Slip, after.Angular.y, o.DesiredYaw, after.Upright, Vector3.Dot((after.Velocity - before.Velocity) / Dt, before.Forward),
                input.Forward, input.Backward, input.Steer, o.Throttle, o.Brake, o.Handbrake, o.Steer, o.SteeringLimit * Mathf.Rad2Deg,
                s.Direction, s.GroundCount, s.Charge, s.RearGrip, o.BoostSource, s.Fuel, controller.FuelFraction, s.MiniLeft,
                o.LaunchForce, o.BrakeForce, o.BoostForce, Vector3.Dot(o.LateralForce, before.Right), o.Torque.y, o.UprightTorque.magnitude,
                drive.engineRotationSpeed, drive.currentGear };
            csv.WriteLine(string.Join(",", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
        }
        private static void Finish(string error)
        {
            EditorApplication.update -= WaitForPlay;
            File.WriteAllText("Logs/KartAcceptance-result.txt", error ?? "PASS: all native arcade acceptance bands.");
            if (error != null) Debug.LogError("[KartAcceptance] " + error);
            else Debug.Log("[KartAcceptance] PASS");
            EditorApplication.playModeStateChanged += RestoreScenes;
            EditorApplication.ExitPlaymode();
        }
        private static void RestoreScenes(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= RestoreScenes;
            if (_previousScenes != null) EditorSceneManager.RestoreSceneManagerSetup(_previousScenes);
            _running = false;
        }
    }
}
