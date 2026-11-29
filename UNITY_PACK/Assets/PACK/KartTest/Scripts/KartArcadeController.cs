using System;
using UnityEngine;
using UNDPWR.Core;

namespace PACK.KartTest
{
    public struct KartInput
    {
        public float Forward, Backward, Steer, Handbrake;
        public bool Drift, Boost, BrakeOnly;
    }

    public struct KartBodyState
    {
        public Vector3 Position, Velocity, Angular, Forward, Right, Up;
        public int GroundCount;
        public float Speed => new Vector2(Velocity.x, Velocity.z).magnitude * 3.6f;
        public float ForwardSpeed => Vector3.Dot(Velocity, Forward);
        public float SideSpeed => Vector3.Dot(Velocity, Right);
        public float Slip => Mathf.Atan2(SideSpeed, Mathf.Max(Mathf.Abs(ForwardSpeed), .5f)) * Mathf.Rad2Deg;
        public float Upright => Up.y;
    }

    /// <summary>Every mutable controller value that influences future physics, in snapshot order.</summary>
    [Serializable]
    public sealed class KartControllerState
    {
        public int Direction = 1, DriftDirection, HandbrakeDirection, Tick, GroundCount, CompletedContactCount;
        public float Steer, StopTime, Charge, Fuel, MiniLeft, MiniTotal, MiniAge,
            RearGrip = 1, HandbrakeRecovery;
        public void Capture(ref SimStateWriter w)
        {
            w.WriteInt(Direction); w.WriteInt(DriftDirection); w.WriteInt(HandbrakeDirection);
            w.WriteInt(Tick); w.WriteInt(GroundCount); w.WriteInt(CompletedContactCount);
            w.WriteFloat(Steer); w.WriteFloat(StopTime); w.WriteFloat(Charge); w.WriteFloat(Fuel);
            w.WriteFloat(MiniLeft); w.WriteFloat(MiniTotal); w.WriteFloat(MiniAge);
            w.WriteFloat(RearGrip); w.WriteFloat(HandbrakeRecovery);
        }
        public void Restore(ref SimStateReader r)
        {
            Direction = r.ReadInt(); DriftDirection = r.ReadInt(); HandbrakeDirection = r.ReadInt();
            Tick = r.ReadInt(); GroundCount = r.ReadInt(); CompletedContactCount = r.ReadInt();
            Steer = r.ReadFloat(); StopTime = r.ReadFloat(); Charge = r.ReadFloat(); Fuel = r.ReadFloat();
            MiniLeft = r.ReadFloat(); MiniTotal = r.ReadFloat(); MiniAge = r.ReadFloat();
            RearGrip = r.ReadFloat(); HandbrakeRecovery = r.ReadFloat();
        }
    }

    public struct KartOutput
    {
        public float Throttle, Brake, Handbrake, Steer, SteeringLimit, DesiredYaw, BoostAge;
        public float LaunchForce, BrakeForce, BoostForce;
        public Vector3 Force, Torque, LateralForce, UprightTorque, GovernorForce;
        public int Direction, BoostSource;
        public bool Grounded, Drifting, HandbrakeSliding, Refilling;
        public bool Boosting => BoostSource != 0;
    }

    /// <summary>Reference revision 5. No input polling, native calls, rendering or clock reads.</summary>
    public sealed class KartArcadeController
    {
        public KartTune Tune { get; }
        public KartControllerState State { get; private set; }
        public KartOutput Output { get; private set; }
        public float FuelFraction => Mathf.Clamp01(State.Fuel / Tune.BoostCapacity);
        /// <summary>Feel overrides; <see cref="KartHandling.Reference"/> keeps Python parity.</summary>
        public KartHandling Handling { get; set; }
        public KartArcadeController(KartStats stats, KartHandling handling = null)
        { Tune = new KartTune(stats); Handling = handling ?? KartHandling.Reference; Reset(); }
        public void Reset() { State = new KartControllerState { Fuel = Tune.BoostCapacity }; Output = default; }

        public KartOutput Step(KartBodyState body, KartInput input, float dt)
        {
            if (!(dt > 0) || float.IsInfinity(dt)) throw new ArgumentOutOfRangeException(nameof(dt));
            var s = State; var t = Tune; var h = Handling;
            var o = new KartOutput();
            float speed = body.Speed, forwardSpeed = body.ForwardSpeed;
            float raw = Mathf.Clamp(input.Steer, -1, 1), handbrake = Mathf.Clamp01(input.Handbrake);
            if (s.Tick % 4 == 0) s.GroundCount = body.GroundCount;
            s.Tick++;
            bool grounded = s.GroundCount >= 2 && body.Upright > .55f;
            float forward = Mathf.Clamp01(input.Forward), backward = Mathf.Clamp01(input.Backward);
            s.StopTime = grounded && speed <= .54f ? s.StopTime + dt : 0;
            float throttle = 0, brake = 0;
            if (input.BrakeOnly) { throttle = backward > 0 ? 0 : forward; brake = backward; }
            else if (forward > 0 && backward > 0) brake = Mathf.Max(forward, backward);
            else
            {
                int requested = forward > 0 ? 1 : backward > 0 ? -1 : 0;
                float pedal = Mathf.Max(forward, backward);
                if (requested != 0)
                {
                    if (requested != s.Direction && s.StopTime >= .05f)
                    { s.Direction = requested; s.StopTime = 0; }
                    if (requested != s.Direction || forwardSpeed * requested < -.15f) brake = pedal;
                    else throttle = pedal;
                }
            }
            bool forwardMode = s.Direction == 1 && forwardSpeed >= -.15f && brake == 0;
            if (s.MiniLeft > 0) s.MiniAge += dt;
            s.MiniLeft = Mathf.Max(0, s.MiniLeft - dt);
            if (!forwardMode || handbrake > 0) { s.MiniLeft = 0; s.DriftDirection = 0; s.Charge = 0; }
            if (input.Drift && grounded && forwardMode && handbrake == 0 && speed > 18 && Mathf.Abs(raw) > .2f && s.DriftDirection == 0)
                s.DriftDirection = raw > 0 ? 1 : -1;
            if (s.DriftDirection != 0)
            {
                if (input.Drift && grounded && speed > 12)
                {
                    if (Mathf.Abs(body.Slip) > 5 && Mathf.Abs(body.Slip) < 55) s.Charge = Mathf.Min(3, s.Charge + dt);
                }
                else
                {
                    if (!input.Drift && s.Charge >= .65f && grounded)
                    { s.MiniLeft = s.MiniTotal = t.BoostCapacity * Mathf.Min(1.75f, .65f + s.Charge * .4f); s.MiniAge = 0; }
                    s.DriftDirection = 0; s.Charge = 0;
                }
            }
            o.Refilling = !input.Boost && FuelFraction < 1;
            if (o.Refilling) s.Fuel = Mathf.Min(t.BoostCapacity, s.Fuel + dt * t.BoostCapacity / 4);
            bool canBoost = grounded && forwardMode && handbrake == 0;
            float duty = 1;
            if (canBoost && input.Boost && s.Fuel > 1e-9f)
            {
                o.BoostSource = 1; o.BoostAge = t.BoostCapacity - s.Fuel;
                float used = Mathf.Min(dt, s.Fuel); s.Fuel = Mathf.Max(0, s.Fuel - used); duty = used / dt;
            }
            else if (canBoost && s.MiniLeft > 0) { o.BoostSource = 2; o.BoostAge = s.MiniAge; }
            s.HandbrakeRecovery = Mathf.Max(0, s.HandbrakeRecovery - dt);
            if (handbrake > 0 && grounded) s.HandbrakeRecovery = .5f;
            if (handbrake > 0 && grounded && forwardMode && speed > 12)
            {
                if (s.HandbrakeDirection == 0 && Mathf.Abs(raw) > .1f) s.HandbrakeDirection = raw > 0 ? 1 : -1;
                o.HandbrakeSliding = s.HandbrakeDirection != 0;
            }
            else s.HandbrakeDirection = 0;
            s.RearGrip = Mathf.MoveTowards(s.RearGrip, handbrake > 0 && grounded ? 1 - .78f * handbrake * t.Assists : 1,
                (handbrake > 0 ? 6 : 3) * dt);
            o.Drifting = s.DriftDirection != 0;
            o.SteeringLimit = t.SteeringLimit(speed, h);
            float turn = o.Drifting ? s.DriftDirection * (.72f + .28f * raw * s.DriftDirection) : raw;
            s.Steer = Mathf.MoveTowards(s.Steer, turn * o.SteeringLimit,
                KartTune.MaxSteer * (raw != 0 ? t.SteerResponse : 2 * t.RecoveryResponse) * dt);
            o.Steer = s.Steer / KartTune.MaxSteer;
            o.DesiredYaw = forwardSpeed * Mathf.Tan(s.Steer) / KartTune.Wheelbase;
            if (o.HandbrakeSliding) o.DesiredYaw = Mathf.Clamp(o.DesiredYaw + s.HandbrakeDirection * .9f * handbrake * Mathf.Clamp01(speed / 40), -2.6f, 2.6f);
            float cap = s.Direction < 0 ? 20 : t.TopSpeed + (o.Boosting ? t.BoostExtra : 0);
            throttle *= Mathf.Clamp01((cap - speed) / .7f) * (s.Direction < 0 ? .45f : 1);
            if (brake > 0 || handbrake > 0) throttle = 0;
            if (grounded)
            {
                Vector3 motion = new Vector3(body.Velocity.x, 0, body.Velocity.z);
                if (speed > cap) o.GovernorForce = -motion / Mathf.Max(speed / 3.6f, .01f) * KartTune.Mass * Mathf.Min(8, (speed - cap) / 3.6f * 4);
                if (throttle > 0 && handbrake == 0) o.LaunchForce = KartTune.Mass * t.LaunchAssist * throttle * t.Assists;
                if (brake > 0 && speed > 0) o.BrakeForce = KartTune.Mass * Mathf.Min(t.BrakeAssist * brake * t.Assists, speed / 3.6f / dt);
                if (o.Boosting && speed < cap && brake == 0)
                    o.BoostForce = KartTune.Mass * (t.BoostAccel + t.BoostPunch * Mathf.Clamp01(1 - o.BoostAge / .25f)) * Mathf.Clamp01((cap - speed) / 3) * t.Assists * duty;
                float yawError = o.DesiredYaw - body.Angular.y;
                // Over-rotating in the steered direction: optionally let the kart keep rotating instead of
                // pulling it back to the kinematic yaw rate. Recovery with the stick centred is unchanged.
                if (h.CounterOversteer != 1 && Mathf.Abs(raw) > .1f && body.Angular.y * raw > 0 && yawError * raw < 0)
                    yawError *= h.CounterOversteer;
                o.Torque = Vector3.up * KartTune.YawInertia * Mathf.Clamp(yawError * t.SteerResponse, -7, 7) * t.Assists;
                float targetSide = o.Drifting ? -s.DriftDirection * Mathf.Abs(forwardSpeed) * Mathf.Tan(t.DriftAngle) : 0;
                if (o.HandbrakeSliding) targetSide = -s.HandbrakeDirection * Mathf.Abs(forwardSpeed) * Mathf.Tan(t.HandbrakeAngle) * handbrake;
                float sideLimit = o.HandbrakeSliding ? Mathf.Max(t.LateralAccel, 16) : t.LateralAccel;
                float sideAccel = Mathf.Clamp((targetSide - body.SideSpeed) * (o.Drifting || o.HandbrakeSliding ? 3 : t.RecoveryResponse), -sideLimit, sideLimit);
                if (!o.Drifting && !o.HandbrakeSliding) sideAccel *= h.SlipRecovery;
                o.LateralForce = body.Right * KartTune.Mass * sideAccel * t.Assists;
                float response = Mathf.Max(t.UprightResponse, o.Boosting || s.HandbrakeRecovery > 0 ? 14 : 0);
                if (response > 0)
                {
                    Vector3 angularAccel = Vector3.Cross(Vector3.Cross(body.Forward, body.Right), Vector3.up) * response * response
                        - 2 * response * new Vector3(body.Angular.x, 0, body.Angular.z);
                    o.UprightTorque = (body.Right * 112.9019f * Mathf.Clamp(Vector3.Dot(angularAccel, body.Right), -50, 50)
                        + body.Forward * 48.00573f * Mathf.Clamp(Vector3.Dot(angularAccel, body.Forward), -50, 50)) * t.Assists;
                }
                o.Torque += o.UprightTorque;
                o.Force = o.GovernorForce + body.Forward * (s.Direction * o.LaunchForce + o.BoostForce) + o.LateralForce;
                if (speed > 0) o.Force -= motion / (speed / 3.6f) * o.BrakeForce;
            }
            o.Throttle = throttle; o.Brake = brake; o.Handbrake = handbrake; o.Direction = s.Direction; o.Grounded = grounded;
            Output = o;
            return o;
        }
    }
}
