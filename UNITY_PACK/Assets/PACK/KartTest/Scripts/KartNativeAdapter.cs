using System;
using PhysX5ForUnity;
using UnityEngine;
using UNDPWR.Gameplay;

namespace PACK.KartTest
{
    /// <summary>Per-vehicle descriptor edits. Shared ScriptableObjects are never mutated.</summary>
    public sealed class KartNativeAdapter
    {
        public PhysxVehicle Vehicle { get; }
        public KartArcadeController Controller { get; }
        private readonly PxwVehicleTireDesc[] _tires = new PxwVehicleTireDesc[4];
        private readonly PxwVehicleWheelTelemetry[] _wheels = new PxwVehicleWheelTelemetry[4];
        private float _rearGrip = -1;
        public IntPtr Actor => Physx.GetVehicleActor(Vehicle.VehiclePtr);

        public static void ConfigureChassis(PhysxVehicle vehicle)
        {
            vehicle.mass = KartTune.Mass;
            vehicle.centerOfMass = new Vector3(0, -.2345362f, 0);
            vehicle.momentOfInertia = new Vector3(112.9019f, 127.4053f, 48.00573f);
            vehicle.maxSteerAngle = 29;
            vehicle.ackermannEnabled = false;
        }

        public KartNativeAdapter(PhysxVehicle vehicle, KartStats stats, KartHandling handling = null)
        {
            if (!vehicle.IsFinalized || vehicle.Wheels.Count != 4)
                throw new InvalidOperationException("Arcade controller requires a finalized four-wheel PhysX vehicle.");
            Vehicle = vehicle;
            Controller = new KartArcadeController(stats, handling);
            ConfigureNative();
        }

        private void ConfigureNative()
        {
            var t = Controller.Tune;
            IntPtr ptr = Vehicle.VehiclePtr;
            var engine = Vehicle.engine.ToDesc();
            engine.moi = .12f; engine.peakTorque = t.PeakTorque; engine.maxOmega = 720; engine.idleOmega = 0;
            engine.dampingRateFullThrottle = .02f;
            engine.dampingRateZeroThrottleClutchEngaged = engine.dampingRateZeroThrottleClutchDisengaged = .08f;
            engine.nbTorquePoints = 3;
            engine.torqueCurveX = new float[8] { 0, .8f, 1, 0, 0, 0, 0, 0 };
            engine.torqueCurveY = new float[8] { 1, 1, .7f, 0, 0, 0, 0, 0 };
            Physx.SetVehicleEngineParams(ptr, ref engine);
            var gearbox = Vehicle.gearbox.ToDesc();
            gearbox.ratios = new float[32]; gearbox.ratios[0] = -1; gearbox.ratios[2] = 1;
            gearbox.nbRatios = 3; gearbox.neutralGear = 1; gearbox.finalRatio = t.GearRatio; gearbox.switchTime = 0;
            Physx.SetVehicleGearboxParams(ptr, ref gearbox);
            var clutch = Vehicle.clutch.ToDesc(); clutch.strength = 20;
            Physx.SetVehicleClutchParams(ptr, ref clutch);
            var brake = new PxwVehicleBrakeDesc { nbWheels = 4, maxResponse = t.BrakeTorque, wheelResponseMultipliers = new float[PxVehicleLimits.MaxNbWheels] };
            for (int i = 0; i < 4; i++) brake.wheelResponseMultipliers[i] = 1;
            Physx.SetVehicleBrakeParams(ptr, 0, ref brake);
            brake.maxResponse = 1200; brake.wheelResponseMultipliers[0] = brake.wheelResponseMultipliers[1] = 0;
            Physx.SetVehicleBrakeParams(ptr, 1, ref brake);
            var steer = new PxwVehicleSteerDesc { nbWheels = 4, maxResponse = KartTune.MaxSteer, wheelResponseMultipliers = new float[PxVehicleLimits.MaxNbWheels] };
            steer.wheelResponseMultipliers[0] = steer.wheelResponseMultipliers[1] = 1;
            Physx.SetVehicleSteerParams(ptr, ref steer);
            for (int i = 0; i < 4; i++)
            {
                var wheel = Vehicle.Wheels[i].GetWheelDesc();
                wheel.radius = KartTune.WheelRadius; wheel.mass = 6.5f; wheel.moi = .7332824f; wheel.dampingRate = .15f;
                Physx.SetVehicleWheelParams(ptr, i, ref wheel);
                float sprung = i < 2 ? 49.59112f : 42.90888f;
                // Native bridge accepts actor-local maximum-compression attachment, then converts to COM-local.
                var suspension = new PxwVehicleSuspensionDesc {
                    suspensionAttachment = new PxTransformData(new Vector3(i % 2 == 0 ? -.809f : .809f,
                        i < 2 ? -.5043584f : -.4982391f, i < 2 ? .934254f : -1.079746f), Quaternion.identity),
                    wheelAttachment = new PxTransformData(Vector3.zero, Quaternion.identity), travelDir = Vector3.down,
                    travelDist = i < 2 ? .07f : .08f, stiffness = i < 2 ? 11000 : 8750,
                    damping = i < 2 ? 1200 : 1000, sprungMass = sprung };
                Physx.SetVehicleSuspensionParams(ptr, i, ref suspension);
                _tires[i] = Vehicle.Wheels[i].GetTireDesc();
                _tires[i].latStiffX = 1.25f; _tires[i].latStiffY = (i < 2 ? 6500 : 8000) * t.TireStiffness;
                _tires[i].longStiff = 12000; _tires[i].restLoad = sprung * 9.81f;
                _tires[i].frictionVsSlip = new[] { 0f, 1f, .15f, 1.05f, 1f, 1f };
                Physx.SetVehicleTireParams(ptr, i, ref _tires[i]);
            }
            // Uniform reference road friction; no material-specific overrides for this tuner.
            Physx.SetVehicleTireFrictionTable(ptr, Array.Empty<IntPtr>(), Array.Empty<float>(), 0, t.TireFriction);
            Vehicle.SetTransmissionCommand(2, 0);
        }

        public KartBodyState ReadBody()
        {
            var pose = SimBody.GetPose(Actor);
            // Vehicle2 diagnostic body telemetry is derived and not restored by rollback.
            // Read the actual restored actor for every control decision.
            return new KartBodyState { Position = pose.Position, Velocity = SimBody.GetLinearVelocity(Actor), Angular = SimBody.GetAngularVelocity(Actor),
                Forward = pose.Rotation * Vector3.forward, Right = pose.Rotation * Vector3.right,
                Up = pose.Rotation * Vector3.up, GroundCount = Controller.State.CompletedContactCount };
        }

        /// <summary>Capture derived contact telemetry after physics, before the rollback snapshot.</summary>
        public void AfterStep()
        {
            Physx.GetVehicleWheelTelemetry(Vehicle.VehiclePtr, _wheels, 4);
            int contacts = 0;
            for (int i = 0; i < 4; i++) if (_wheels[i].tireLoad > 1) contacts++;
            Controller.State.CompletedContactCount = contacts;
        }

        /// <summary>Call exactly once before the owning local or rollback physics step.</summary>
        public KartOutput BeforeStep(KartInput input, float dt)
        {
            KartOutput output = Controller.Step(ReadBody(), input, dt);
            ApplyRearGrip();
            Vehicle.SetTransmissionCommand(output.Direction < 0 ? 0 : 2, 0);
            Vehicle.SetCommands(output.Brake, output.Handbrake, output.Throttle, output.Steer);
            SimBody.AddForce(Actor, output.Force);
            SimBody.AddTorque(Actor, output.Torque);
            return output;
        }

        public void ApplyRearGrip(bool force = false)
        {
            float grip = Controller.State.RearGrip;
            if (!force && grip == _rearGrip) return;
            _rearGrip = grip;
            for (int i = 2; i < 4; i++)
            {
                var tire = _tires[i]; // Keep the complete descriptor; only this stiffness changes.
                tire.latStiffY *= grip;
                Physx.SetVehicleTireParams(Vehicle.VehiclePtr, i, ref tire);
            }
        }
    }
}
