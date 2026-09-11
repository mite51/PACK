"""Versioned, dimensionless game stats -> explicit SI targets and physical values.

These are design targets. Only the measured test report establishes achieved behavior.
"""
from dataclasses import asdict, dataclass, fields
import json
import math
from pathlib import Path
import random

MODEL_VERSION = 1
MAPPING_REVISION = 5

@dataclass(frozen=True)
class Stats:
    engine_cc: int = 100
    top_speed: float = 0.5
    acceleration: float = 0.5
    braking: float = 0.5
    steering: float = 0.5
    grip: float = 0.5
    drift: float = 0.5
    boost: float = 0.5
    assists: float = 1.0

    def __post_init__(self):
        if self.engine_cc not in (50, 100, 150, 200):
            raise ValueError("engine_cc must be 50, 100, 150, or 200")
        for f in fields(self):
            if f.name != "engine_cc":
                value = getattr(self, f.name)
                if isinstance(value, bool) or not math.isfinite(value) or not 0 <= value <= 1:
                    raise ValueError(f"{f.name} must be finite and within [0, 1]")

    @classmethod
    def randomized(cls, seed=0, engine_cc=100):
        rng = random.Random(seed)
        return cls(engine_cc=engine_cc, **{f.name: round(rng.uniform(.15, .85), 3)
                   for f in fields(cls) if f.name not in ("engine_cc", "assists")})

    def save(self, path):
        Path(path).write_text(json.dumps({"model_version": MODEL_VERSION, "stats": asdict(self)}, indent=2)+"\n")

    @classmethod
    def load(cls, path):
        data = json.loads(Path(path).read_text())
        if data.get("model_version") != MODEL_VERSION:
            raise ValueError("Unsupported stats model version")
        return cls(**data["stats"])

@dataclass(frozen=True)
class Tune:
    top_speed_kph: float
    launch_accel_mps2: float
    brake_decel_mps2: float
    lateral_accel_mps2: float
    steer_response: float
    recovery_response: float
    drift_angle_deg: float
    boost_accel_mps2: float
    boost_duration_s: float
    boost_extra_kph: float
    mass_kg: float = 185.0
    wheelbase_m: float = 2.014
    wheel_radius_m: float = .4750004
    max_steer_rad: float = math.radians(29)
    yaw_inertia: float = 127.4053
    engine_max_rad_s: float = 720.0
    peak_torque_nm: float = 0.0
    gear_ratio: float = 0.0
    tire_friction: float = 1.4
    tire_stiffness_scale: float = 1.0
    upright_response: float = 0.0
    launch_assist_mps2: float = 0.0
    brake_assist_mps2: float = 0.0
    reverse_speed_kph: float = 20.0
    reverse_power_scale: float = .45
    boost_punch_mps2: float = 0.0
    boost_punch_s: float = .25
    boost_refill_s: float = 4.0
    handbrake_torque_nm: float = 1200.0
    handbrake_slide_deg: float = 38.0
    handbrake_yaw_rad_s: float = .9

    def steering_limit(self, speed_kph):
        speed = abs(speed_kph) / 3.6
        return min(self.max_steer_rad, math.atan(self.lateral_accel_mps2*self.wheelbase_m/max(speed*speed, .25)))

    def acceleration_envelope(self, speed_kph):
        # Flat launch, progressive taper near the class speed ceiling.
        ratio = abs(speed_kph)/self.top_speed_kph
        return self.launch_accel_mps2 * max(0.0, min(1.0, (1-ratio)/.25))

def map_stats(stats: Stats) -> Tune:
    base_speed = {50: 50., 100: 70., 150: 90., 200: 110.}[stats.engine_cc]
    top = base_speed * (.8 + .4*stats.top_speed)
    high_accel = max(0., 2*stats.acceleration-1)**2
    high_brake = max(0., 2*stats.braking-1)**2
    acceleration = (3.2 + 5.0*stats.acceleration + 6*high_accel) * (stats.engine_cc/100)**.18
    ratio = 720*.4750004 / ((top/3.6)*1.20)
    # Measured 0.5 launch was 3.45 s before compensating drivetrain inertia.
    torque = 185*acceleration*.4750004 / (ratio*.92) * 1.65
    # Preserve the established 0..0.5 range, then open up arcade cornering.
    # The 20 m oval needs 18.9 m/s² at 70 km/h, before response headroom.
    high_grip = max(0., 2*stats.grip-1)**2
    return Tune(top_speed_kph=top, launch_accel_mps2=acceleration,
                brake_decel_mps2=5+8*stats.braking+15*high_brake,
                lateral_accel_mps2=6+9*stats.grip+20*high_grip,
                steer_response=3+8*stats.steering,
                recovery_response=2+5*stats.grip+8*high_grip,
                drift_angle_deg=12+18*stats.drift,
                boost_accel_mps2=12+20*stats.boost,
                boost_duration_s=1.2+1.2*stats.boost,
                boost_extra_kph=20+30*stats.boost,
                boost_punch_mps2=10+14*stats.boost,
                handbrake_slide_deg=32+12*stats.drift,
                peak_torque_nm=torque, gear_ratio=ratio,
                tire_friction=1.4+1.6*high_grip,
                tire_stiffness_scale=1+high_grip,
                upright_response=14*max(high_grip,high_accel,high_brake),
                launch_assist_mps2=6*high_accel,
                brake_assist_mps2=12*high_brake)
