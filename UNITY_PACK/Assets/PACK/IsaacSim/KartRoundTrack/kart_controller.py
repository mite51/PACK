"""Keyboard controller for KartRoundTrack.usda in Isaac Sim.

Open the USD stage, press Play, then execute this file from Isaac Sim's Script
Editor. Re-executing it safely replaces the previous controller instance.
"""

import math

import carb
import omni.appwindow
import omni.kit.app
import omni.usd
from pxr import Usd, UsdGeom


VEHICLE_PATH = "/World/KartVehicle"

# Values exported from Kart_PhysX_Vehicle.prefab/KartTestController.cs.
STEER_RESPONSE = 5.5
STEER_RETURN_RESPONSE = 7.0
HIGH_SPEED_STEER_START_KPH = 40.0
HIGH_SPEED_STEER_FULL_KPH = 100.0
HIGH_SPEED_STEER_MULTIPLIER = 0.45
HIGH_SPEED_RESPONSE_MULTIPLIER = 0.35


def _smoothstep(value):
    value = max(0.0, min(1.0, value))
    return value * value * (3.0 - 2.0 * value)


def _move_towards(current, target, max_delta):
    delta = target - current
    if abs(delta) <= max_delta:
        return target
    return current + math.copysign(max_delta, delta)


class KartKeyboardController:
    def __init__(self):
        self._pressed = set()
        self._steer = 0.0
        self._previous_position = None
        self._input = carb.input.acquire_input_interface()
        self._keyboard = omni.appwindow.get_default_app_window().get_keyboard()
        self._keyboard_sub = self._input.subscribe_to_keyboard_events(
            self._keyboard, self._on_keyboard
        )
        self._update_sub = (
            omni.kit.app.get_app()
            .get_update_event_stream()
            .create_subscription_to_pop(self._on_update, name="PACK Kart Controller")
        )
        print(
            "PACK kart controller installed: W throttle, S brake, A/D steer, "
            "Space handbrake."
        )

    def shutdown(self):
        self._pressed.clear()
        self._keyboard_sub = None
        self._update_sub = None
        self._write_controls(0.0, 0.0, 0.0, 0.0)
        print("PACK kart controller stopped.")

    def _on_keyboard(self, event):
        key = event.input
        if event.type in (
            carb.input.KeyboardEventType.KEY_PRESS,
            carb.input.KeyboardEventType.KEY_REPEAT,
        ):
            self._pressed.add(key)
        elif event.type == carb.input.KeyboardEventType.KEY_RELEASE:
            self._pressed.discard(key)
        return True

    def _on_update(self, event):
        stage = omni.usd.get_context().get_stage()
        if stage is None:
            return
        prim = stage.GetPrimAtPath(VEHICLE_PATH)
        if not prim.IsValid():
            return

        throttle = 1.0 if carb.input.KeyboardInput.W in self._pressed else 0.0
        brake = 1.0 if carb.input.KeyboardInput.S in self._pressed else 0.0
        handbrake = 1.0 if carb.input.KeyboardInput.SPACE in self._pressed else 0.0
        raw_steer = float(carb.input.KeyboardInput.D in self._pressed) - float(
            carb.input.KeyboardInput.A in self._pressed
        )

        payload = getattr(event, "payload", None)
        dt = float(payload.get("dt", 1.0 / 60.0)) if payload else 1.0 / 60.0

        # Prefer the rigid-body velocity. The transform delta is a fallback for Isaac
        # configurations that do not write runtime velocity attributes back to USD.
        velocity = prim.GetAttribute("physics:velocity").Get()
        velocity_speed_kph = 0.0
        if velocity is not None:
            velocity_speed_kph = (
                math.sqrt(sum(float(component) ** 2 for component in velocity)) * 3.6
            )
        position = UsdGeom.Xformable(prim).ComputeLocalToWorldTransform(
            Usd.TimeCode.Default()
        ).ExtractTranslation()
        transform_speed_kph = 0.0
        if self._previous_position is not None and dt > 1.0e-6:
            transform_speed_kph = (position - self._previous_position).GetLength() / dt * 3.6
        self._previous_position = position
        speed_kph = max(velocity_speed_kph, transform_speed_kph)

        speed_range = max(0.01, HIGH_SPEED_STEER_FULL_KPH - HIGH_SPEED_STEER_START_KPH)
        speed_blend = _smoothstep(
            (speed_kph - HIGH_SPEED_STEER_START_KPH) / speed_range
        )
        steer_limit = 1.0 + (HIGH_SPEED_STEER_MULTIPLIER - 1.0) * speed_blend
        steer_target = -raw_steer * steer_limit

        released = abs(steer_target) <= 0.001
        response = STEER_RETURN_RESPONSE if released else STEER_RESPONSE
        if not released:
            response *= 1.0 + (HIGH_SPEED_RESPONSE_MULTIPLIER - 1.0) * speed_blend
        self._steer = _move_towards(self._steer, steer_target, response * max(0.0, dt))

        self._write_controls(throttle, brake, handbrake, self._steer)

    @staticmethod
    def _write_controls(throttle, brake, handbrake, steer):
        stage = omni.usd.get_context().get_stage()
        if stage is None:
            return
        prim = stage.GetPrimAtPath(VEHICLE_PATH)
        if not prim.IsValid():
            return
        prim.GetAttribute("physxVehicleController:accelerator").Set(throttle)
        prim.GetAttribute("physxVehicleController:brake0").Set(brake)
        prim.GetAttribute("physxVehicleController:brake1").Set(handbrake)
        prim.GetAttribute("physxVehicleController:steer").Set(steer)


try:
    _PACK_KART_CONTROLLER.shutdown()
except (NameError, AttributeError):
    pass

_PACK_KART_CONTROLLER = KartKeyboardController()
