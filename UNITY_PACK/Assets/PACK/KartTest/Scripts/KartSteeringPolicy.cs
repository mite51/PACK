using UnityEngine;

namespace PACK.KartTest
{
    /// <summary>
    /// Legacy raw-vehicle steering retained only for the VehicleRollbackPerf baseline benchmark.
    /// Local and network arcade driving use KartArcadeController; do not apply this taper to its output.
    /// This shapes a raw steer input into the benchmark command, matching the Isaac parity baseline:
    ///
    /// <list type="bullet">
    /// <item><description>full steer authority up to <see cref="FullSteerSpeedKph"/> (40 km/h);</description></item>
    /// <item><description>a linear taper of the maximum steer to <see cref="MinSteerScale"/> (0.45) by
    /// <see cref="TaperEndSpeedKph"/> (100 km/h), held there above it;</description></item>
    /// <item><description>an overall <see cref="ResponseMultiplier"/> (0.35) applied to the command;</description></item>
    /// <item><description>input smoothing at <see cref="SteerResponse"/> (5.5) toward a lock and
    /// <see cref="SteerReturnResponse"/> (7.0) returning to centre.</description></item>
    /// </list>
    ///
    /// Stability assist is intentionally absent: parity is validated against the raw vehicle response,
    /// not a yaw-damping overlay.
    /// </summary>
    public static class KartSteeringPolicy
    {
        public const float FullSteerSpeedKph = 40.0f;
        public const float TaperEndSpeedKph = 100.0f;
        public const float MinSteerScale = 0.45f;
        public const float ResponseMultiplier = 0.35f;
        public const float SteerResponse = 5.5f;
        public const float SteerReturnResponse = 7.0f;

        /// <summary>
        /// Speed-sensitive scale on the maximum steer: 1 up to 40 km/h, tapering linearly to 0.45 at
        /// 100 km/h and clamped there beyond.
        /// </summary>
        public static float SpeedScale(float speedKph)
        {
            if (speedKph <= FullSteerSpeedKph) return 1.0f;
            if (speedKph >= TaperEndSpeedKph) return MinSteerScale;
            float t = (speedKph - FullSteerSpeedKph) / (TaperEndSpeedKph - FullSteerSpeedKph);
            return Mathf.Lerp(1.0f, MinSteerScale, t);
        }

        /// <summary>
        /// Advances a smoothed steer value toward a target, quicker to a lock than back to centre.
        /// </summary>
        public static float SmoothSteer(float current, float target, float deltaTime)
        {
            float rate = Mathf.Abs(target) > 0.001f ? SteerResponse : SteerReturnResponse;
            return Mathf.MoveTowards(current, target, rate * deltaTime);
        }

        /// <summary>
        /// Turns a smoothed steer input (-1..1) into the steer command sent to the vehicle, applying
        /// the speed taper and the overall response multiplier.
        /// </summary>
        public static float Shape(float smoothedSteer, float speedKph)
        {
            return smoothedSteer * SpeedScale(speedKph) * ResponseMultiplier;
        }
    }
}
