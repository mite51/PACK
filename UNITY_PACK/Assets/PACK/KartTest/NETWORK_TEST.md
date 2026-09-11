# Kart Track Network Test

`KartTrackNetworkTest.unity` is the multiplayer counterpart to the standalone oval tuning scene.
It uses the same generated environment, the selected modular-car prefab, and the existing
`Kart_*` PhysX tuning assets.

## Run it

1. Open `Assets/PACK/KartTest/Scenes/KartTrackNetworkTest.unity`.
2. Run one copy and choose **Host**.
3. Run another editor/build, enter the host address, and choose **Join**.
4. On the host, choose **Start Match**. Players may also join or reconnect after the match starts.

For a local two-player test, use the editor as host and a standalone build as the joining client.
The network test scene is already enabled in Build Settings. Mirror KCP uses its normal default
port (7777), so that UDP port must be reachable for players on another machine.

Controls are W/S or the gamepad triggers for directional pedals, A/D or the left stick for steering,
Space/gamepad A for drift, Shift/right shoulder for boost, Ctrl/gamepad X for handbrake,
and R/gamepad Y to reset. Opposite pedals brake before changing direction.

## Arcade controller and replay

Matches use the default 100 cc stats and 120 Hz physics. The local tuning panel is disabled in a
match; live profile changes are intentionally not supported because they would need an authoritative
tick and a replicated profile revision. All peers must run the same project and native plugin build.

`KartNetworkMatch` owns one `KartNativeAdapter` / `KartArcadeController` per slot. `OnBeforeStep`
reads the restored chassis actor, resolves input and applies commands, tire stiffness, forces and
torques. `OnAfterStep` captures the completed native contact count before the managed snapshot.
The snapshot contains direction, stop timer, steering, drift direction/charge, fuel, mini-turbo
timers, handbrake direction/recovery, rear grip, contact measurements and query phase.
Restoration reapplies rear tire stiffness and clears presentation particles/trails. Replay never
emits new effect particles.

Forward/backward pedals use independent axes with `SeparatePedalsButton`; the older signed AxisW
encoding remains accepted for existing scripted inputs. Drift and boost use separate button bits.
The previous automatic gear writer and baseline steering taper are not used by this mode.

Reset uses the new native `ResetVehicleState` export alongside chassis teleport. This clears wheel,
suspension, sticky-tire and drivetrain integrators while preserving the registered native actor.
It is replayed in `OnBeforeStep`, so reset does not require unregistering a pooled vehicle.

Controller snapshot replay and native reset tests pass independently. Full multiplayer delayed-input,
roster rebuild and interactive driving validation for this port is tracked in `PORT_VALIDATION.md`;
do not infer it from the older network smoke test.

## Vehicle swapping and tuning

The scene builder still reads `VehicleTuning/Kart_VehicleVisual.asset`. Use
**PACK > Kart Test > Use Selected Car Prefab and Rebuild** for the standalone scene, then
**PACK > Kart Test > Rebuild Network Track Scene** for the network scene. Every network player
slot is cloned from that one generated PhysX vehicle at runtime, so art, wheel layout, drivetrain,
and tire tuning stay identical across peers.

The fixed pool currently supports eight players. Mirror handles the lobby and connections;
UNDPWR carries authoritative input, prediction, rollback, and synchronized roster rebuilds.
