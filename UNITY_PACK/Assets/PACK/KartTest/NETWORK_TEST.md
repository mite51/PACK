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

Controls are W/S or the gamepad triggers for throttle/brake, A/D or the left stick for steering,
Space/gamepad A for the handbrake, and R/gamepad Y to reset the local kart.

## Vehicle swapping and tuning

The scene builder still reads `VehicleTuning/Kart_VehicleVisual.asset`. Use
**PACK > Kart Test > Use Selected Car Prefab and Rebuild** for the standalone scene, then
**PACK > Kart Test > Rebuild Network Track Scene** for the network scene. Every network player
slot is cloned from that one generated PhysX vehicle at runtime, so art, wheel layout, drivetrain,
and tire tuning stay identical across peers.

The fixed pool currently supports eight players. Mirror handles the lobby and connections;
UNDPWR carries authoritative input, prediction, rollback, and synchronized roster rebuilds.
