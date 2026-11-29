using System;
using UnityEngine;

namespace PACK.KartTest
{
    /// <summary>Portable profile schema. Field names intentionally match Python JSON.</summary>
    [Serializable]
    public sealed class KartStats
    {
        public const int ModelVersion = 1;
        public const int MappingRevision = 5;
        public const int TickRate = 120;
        public int engine_cc = 100;
        [Range(0, 1)] public float top_speed = .5f, acceleration = .5f, braking = .5f,
            steering = .5f, grip = .5f, drift = .5f, boost = .5f, assists = 1;

        public KartStats Copy() => (KartStats)MemberwiseClone();
        public void Validate()
        {
            if (engine_cc != 50 && engine_cc != 100 && engine_cc != 150 && engine_cc != 200)
                throw new ArgumentException("Engine class must be 50, 100, 150 or 200.");
            foreach (float value in new[] { top_speed, acceleration, braking, steering, grip, drift, boost, assists })
                if (float.IsNaN(value) || float.IsInfinity(value) || value < 0 || value > 1)
                    throw new ArgumentException("All handling stats must be finite numbers in [0, 1].");
        }

        [Serializable] private sealed class Profile { public int model_version; public KartStats stats; }
        public string ToJson() { Validate(); return JsonUtility.ToJson(new Profile { model_version = ModelVersion, stats = Copy() }, true); }
        public static KartStats FromJson(string json)
        {
            // JsonUtility coerces some invalid JSON values; reject booleans explicitly before deserializing.
            if (System.Text.RegularExpressions.Regex.IsMatch(json, @":\s*(true|false)\b"))
                throw new ArgumentException("Profile stats must be numbers, not booleans.");
            var profile = JsonUtility.FromJson<Profile>(json);
            if (profile == null || profile.model_version != ModelVersion || profile.stats == null)
                throw new ArgumentException("Unsupported or missing profile model_version/stats.");
            profile.stats.Validate();
            return profile.stats;
        }

        public static KartStats Randomized(int seed, int engineClass = 100)
        {
            var random = new System.Random(seed);
            float Next() => (float)Math.Round(.15 + random.NextDouble() * .7, 3);
            return new KartStats { engine_cc = engineClass, top_speed = Next(), acceleration = Next(),
                braking = Next(), steering = Next(), grip = Next(), drift = Next(), boost = Next() };
        }
    }

    /// <summary>SI design values; actual handling is measured by native trials.</summary>
    public sealed class KartTune
    {
        public const float Mass = 185, Wheelbase = 2.014f, WheelRadius = .4750004f;
        public const float MaxSteer = 29 * Mathf.Deg2Rad, YawInertia = 127.4053f;
        public readonly float TopSpeed, LaunchAccel, BrakeDecel, LateralAccel, SteerResponse, RecoveryResponse,
            DriftAngle, BoostAccel, BoostCapacity, BoostExtra, BoostPunch, HandbrakeAngle,
            PeakTorque, GearRatio, TireFriction, TireStiffness, UprightResponse, LaunchAssist, BrakeAssist, Assists;
        public float BrakeTorque => Mass * BrakeDecel * WheelRadius / 4 * 1.2f;
        private static float High(float x) => Mathf.Pow(Mathf.Max(0, 2 * x - 1), 2);
        public KartTune(KartStats stats)
        {
            stats.Validate();
            float a = High(stats.acceleration), b = High(stats.braking), g = High(stats.grip);
            TopSpeed = (30 + stats.engine_cc * .4f) * (.8f + .4f * stats.top_speed);
            LaunchAccel = (3.2f + 5 * stats.acceleration + 6 * a) * Mathf.Pow(stats.engine_cc / 100f, .18f);
            BrakeDecel = 5 + 8 * stats.braking + 15 * b;
            LateralAccel = 6 + 9 * stats.grip + 20 * g;
            SteerResponse = 3 + 8 * stats.steering;
            RecoveryResponse = 2 + 5 * stats.grip + 8 * g;
            DriftAngle = (12 + 18 * stats.drift) * Mathf.Deg2Rad;
            BoostAccel = 12 + 20 * stats.boost; BoostCapacity = 1.2f + 1.2f * stats.boost;
            BoostExtra = 20 + 30 * stats.boost; BoostPunch = 10 + 14 * stats.boost;
            HandbrakeAngle = (32 + 12 * stats.drift) * Mathf.Deg2Rad;
            GearRatio = 720 * WheelRadius / ((TopSpeed / 3.6f) * 1.2f);
            PeakTorque = Mass * LaunchAccel * WheelRadius / (GearRatio * .92f) * 1.65f;
            TireFriction = 1.4f + 1.6f * g; TireStiffness = 1 + g;
            UprightResponse = 14 * Mathf.Max(g, Mathf.Max(a, b));
            LaunchAssist = 6 * a; BrakeAssist = 12 * b; Assists = stats.assists;
        }
        public float SteeringLimit(float speedKph) => SteeringLimit(speedKph, KartHandling.Reference);

        /// <summary>
        /// Grip-based wheel-angle limit: the angle whose kinematic lateral acceleration equals
        /// LateralAccel, so it falls off as 1/v². Handling can scale that grip and floor the result.
        /// </summary>
        public float SteeringLimit(float speedKph, KartHandling handling) => Mathf.Max(handling.SteerLimitFloor * MaxSteer,
            Mathf.Min(MaxSteer, Mathf.Atan(handling.SteerLimitGripScale * LateralAccel * Wheelbase / Mathf.Max(Mathf.Pow(speedKph / 3.6f, 2), .25f))));
    }

    /// <summary>
    /// Handling overrides layered on top of the stat mapping. <see cref="Reference"/> reproduces Python
    /// revision 5 exactly; anything else is a Unity-side feel adjustment. Every peer simulating a kart
    /// must use the same values, and they must not change mid-simulation if determinism matters.
    /// </summary>
    [Serializable]
    public sealed class KartHandling
    {
        [Tooltip("Minimum steer angle at any speed, as a fraction of the 29° lock. 0 = reference (limit falls off as 1/v²).")]
        [Range(0, 1)] public float SteerLimitFloor;
        [Tooltip("Multiplier on the lateral grip used to compute the speed steering limit. 1 = reference.")]
        [Range(.5f, 4)] public float SteerLimitGripScale = 1;
        [Tooltip("How strongly the yaw assist resists yaw beyond the steered rate while steering into the turn. 1 = reference (full counter-steer), 0 = lets the kart over-rotate.")]
        [Range(0, 1)] public float CounterOversteer = 1;
        [Tooltip("Scale on the force pulling sideways slip back to zero outside drift/handbrake. 1 = reference.")]
        [Range(0, 1)] public float SlipRecovery = 1;

        public static KartHandling Reference => new KartHandling();
        public static KartHandling Loose => new KartHandling { SteerLimitFloor = .35f, SteerLimitGripScale = 1.5f, CounterOversteer = .25f, SlipRecovery = .5f };
        public KartHandling Copy() => (KartHandling)MemberwiseClone();
    }
}
