"""Export pure Python revision-5 controller vectors for C# comparison (no physics step).

Run with ovphysx_tuner/.venv/Scripts/python.exe tools/export_kart_reference.py.
The recorded body states are synthetic inputs; these vectors are NOT handling measurements.
"""
from dataclasses import asdict
import json
from pathlib import Path
import sys
import numpy as np

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root / "ovphysx_tuner"))
from kart_tuner.model import Stats, map_stats, MODEL_VERSION, MAPPING_REVISION
from kart_tuner.controller import Controller, Input
from kart_tuner.backend import State

class ReadOnlyBackend:
    def ground_contacts(self, state): return self.contacts
    def set_direction(self, value): pass
    def set_rear_tire_stiffness(self, value): pass
    def step(self, dt, throttle, brake, steer, handbrake, force, torque):
        self.force, self.torque = force, torque
        return self.state

vectors = []
for stats in (Stats(), Stats(acceleration=1, braking=1, grip=1, boost=1), Stats(assists=0)):
    c, backend, samples = Controller(stats), ReadOnlyBackend(), []
    for tick in range(1440):
        t = tick / 120
        velocity = [(-4 if 3 <= t < 6 else 0), 0, (15 if t < 9 else 0)]
        controls = Input(throttle=float(t < 9), brake=float(t >= 9),
                         steer=.8 if 3 <= t < 8 else 0,
                         drift=3 <= t < 6, boost=t < .9 or 1.9 <= t < 2.35 or 6 <= t < 7,
                         handbrake=float(7 <= t < 7.85))
        backend.contacts = 0 if 8 <= t < 8.4 else 4
        backend.state = State(np.zeros(3), np.array([0., 0., 0., 1.]), np.array(velocity, dtype=float), np.zeros(3), {})
        _, row = c.update(backend, backend.state, controls, 1 / 120)
        samples.append(dict(velocity=velocity, contacts=backend.contacts, input=asdict(controls),
                            expected=[row['throttle_applied'], row['brake'], row['steer_applied'],
                                      *backend.force.tolist(), *backend.torque.tolist(), c.direction,
                                      c.boost_fuel, c.charge, c.mini_turbo_left, c.rear_grip_scale,
                                      row['boost_source']]))
    vectors.append(dict(stats=asdict(stats), samples=samples))
destination = root / "tools/kart-controller-tests/reference-vectors.json"
destination.write_text(json.dumps(dict(model_version=MODEL_VERSION, mapping_revision=MAPPING_REVISION,
                                      kind="synthetic body-state controller vectors; not native measurements", vectors=vectors),
                                  separators=(',', ':')) + '\n')
print(destination)
