using System;
using UnityEngine;
using UNDPWR.Core;

namespace PACK.KartTest.Editor
{
    /// <summary>Behavioral checks runnable in Unity or .NET using Unity's actual math assembly.</summary>
    public static class KartControllerChecks
    {
        private const float Dt = 1f / 120;
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
        private static void Near(float actual, float expected, string label, float tolerance = .0001f)
        { Check(Math.Abs(actual - expected) <= tolerance, $"{label}: expected {expected}, got {actual}"); }
        private static KartBodyState Body(float forward = 15, float side = 0, int ground = 4) => new KartBodyState {
            Forward = Vector3.forward, Right = Vector3.right, Up = Vector3.up,
            Velocity = new Vector3(side, 0, forward), GroundCount = ground };

#if UNITY_EDITOR
        [UnityEditor.MenuItem("PACK/Kart Test/Validate Controller Logic")]
#endif
        public static void Run()
        {
            foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, -.01f, 1.01f })
            {
                bool rejected = false;
                try { new KartStats { grip = invalid }.Validate(); } catch (ArgumentException) { rejected = true; }
                Check(rejected, "invalid stats rejected");
            }
#if UNITY_EDITOR
            var profile = KartStats.FromJson(new KartStats { grip = .73f }.ToJson());
            Near(profile.grip, .73f, "portable profile round trip");
            bool booleanRejected = false;
            try { KartStats.FromJson("{\"model_version\":1,\"stats\":{\"grip\":true}}"); }
            catch (ArgumentException) { booleanRejected = true; }
            Check(booleanRejected, "JSON booleans rejected");
#endif
            foreach (int cc in new[] { 50, 100, 150, 200 })
                foreach (float value in new[] { 0f, .5f, 1f })
                {
                    var tune = new KartTune(new KartStats { engine_cc = cc, top_speed = value });
                    Near(tune.TopSpeed, (30 + cc * .4f) * (.8f + value * .4f), "class speed");
                }
            Near(new KartTune(new KartStats()).PeakTorque, 61.288f, "default torque", .01f);
            var extreme = new KartTune(new KartStats { grip = 1, acceleration = 1, braking = 1 });
            Near(extreme.LateralAccel, 35, "grip endpoint"); Near(extreme.RecoveryResponse, 15, "recovery endpoint");
            Near(extreme.BrakeDecel, 28, "brake endpoint"); Near(extreme.TireFriction, 3, "friction endpoint");
            foreach (float boost in new[] { 0f, .5f, 1f })
            {
                var c = new KartArcadeController(new KartStats { boost = boost });
                int halfTicks = (int)Math.Round(c.Tune.BoostCapacity * 60);
                for (int i = 0; i < halfTicks; i++) c.Step(Body(), new KartInput { Boost = true }, Dt);
                Near(c.FuelFraction, .5f, "half fuel");
                for (int i = 0; i < 120; i++) Check(!c.Step(Body(), default, Dt).Boosting, "release stops boost");
                Near(c.FuelFraction, .75f, "25 percent refill");
                Check(c.Step(Body(), new KartInput { Boost = true }, Dt).BoostAge > .25f, "partial press does not restart kick");
                for (int i = 0; i < 600; i++) c.Step(Body(), new KartInput { Boost = true }, Dt);
                Near(c.State.Fuel, 0, "held empty"); Check(!c.Output.Boosting, "held empty inactive");
                c.Step(Body(), default, Dt);
                var fractional = c.Step(Body(), new KartInput { Boost = true }, Dt);
                Near(fractional.BoostForce, KartTune.Mass * c.Tune.BoostAccel * c.Tune.BoostCapacity / 4, "fractional tick", .003f);
                for (int i = 0; i < 600; i++) c.Step(Body(), default, Dt);
                Near(c.FuelFraction, 1, "bounded full refill");
            }
            var air = new KartArcadeController(new KartStats { acceleration = 1, grip = 1 });
            var airOut = air.Step(Body(15, 0, 0), new KartInput { Forward = 1, Boost = true, Drift = true, Steer = 1 }, Dt);
            Check(airOut.Force == Vector3.zero && airOut.Torque == Vector3.zero && !airOut.Boosting, "airborne force guard");
            Near(air.FuelFraction, 1, "blocked fuel preserved");
            var pedals = new KartArcadeController(new KartStats());
            for (int i = 0; i < 120; i++)
            {
                var both = pedals.Step(Body(0), new KartInput { Forward = 1, Backward = 1 }, Dt);
                Check(both.Throttle == 0 && both.Brake == 1 && both.Direction == 1, "both pedals brake");
            }
            Check(pedals.Step(Body(0), new KartInput { Backward = 1 }, Dt).Direction == -1, "held reverse at settled stop");
            pedals.Reset();
            for (int i = 0; i < 120; i++) pedals.Step(Body(0, 3), new KartInput { Backward = 1 }, Dt);
            Check(pedals.State.Direction == 1, "sideways is not stopped");
            for (int i = 0; i < 7; i++) pedals.Step(Body(0), new KartInput { Backward = 1 }, Dt);
            Check(pedals.State.Direction == -1, "stable stop selects reverse");
            var drift = new KartArcadeController(new KartStats());
            for (int i = 0; i < 120; i++) drift.Step(Body(15, -4), new KartInput { Drift = true, Steer = 1 }, Dt);
            Check(drift.State.Charge > .65f, "measured slide charges");
            Check(drift.Step(Body(), default, Dt).BoostSource == 2, "release earns mini turbo");
            float mini = drift.State.MiniLeft;
            Check(drift.Step(Body(), new KartInput { Boost = true }, Dt).BoostSource == 1, "manual priority");
            Near(drift.State.MiniLeft, mini - Dt, "mini timer independent");
            var hand = drift.Step(Body(), new KartInput { Forward = 1, Boost = true, Handbrake = 1, Steer = 1 }, Dt);
            Check(!hand.Boosting && hand.Throttle == 0 && hand.HandbrakeSliding && drift.State.MiniLeft == 0, "handbrake cancels turbo");
            for (int i = 0; i < 30; i++) drift.Step(Body(), new KartInput { Handbrake = 1, Steer = 1 }, Dt);
            Near(drift.State.RearGrip, .22f, "handbrake rear grip");
            for (int i = 0; i < 60; i++) drift.Step(Body(), default, Dt);
            Near(drift.State.RearGrip, 1, "grip recovery");
            var noAssist = new KartArcadeController(new KartStats { assists = 0, acceleration = 1, braking = 1, grip = 1 });
            var noForce = noAssist.Step(Body(), new KartInput { Forward = 1, Steer = 1, Boost = true }, Dt);
            Check(noForce.Force == Vector3.zero && noForce.Torque == Vector3.zero, "assists off");
            Check(noAssist.Step(Body(40), default, Dt).GovernorForce.z < 0, "governor independent of assists");
            // Snapshot a nontrivial drifting/resource state, advance, restore, and demand exact replay.
            var original = new KartArcadeController(new KartStats());
            for (int i = 0; i < 99; i++) original.Step(Body(15, -4), new KartInput { Drift = true, Steer = .8f, Boost = i < 50 }, Dt);
            original.State.CompletedContactCount = 3;
            var writer = new SimStateWriter(null); original.State.Capture(ref writer);
            var replay = new KartArcadeController(new KartStats());
            var reader = new SimStateReader(writer.Buffer, writer.Position); replay.State.Restore(ref reader);
            Check(reader.Remaining == 0, "snapshot consumed");
            for (int i = 0; i < 240; i++)
            {
                var input = new KartInput { Boost = i < 100, Handbrake = i > 150 ? 1 : 0, Steer = .8f };
                var a = original.Step(Body(15, -4), input, Dt); var b = replay.Step(Body(15, -4), input, Dt);
                Check(a.Force == b.Force && a.Torque == b.Torque && a.BoostSource == b.BoostSource, "replay output");
                var wa = new SimStateWriter(null); var wb = new SimStateWriter(null);
                original.State.Capture(ref wa); replay.State.Capture(ref wb);
                Check(wa.Hash == wb.Hash, "replay state hash");
            }
        }
    }
}
