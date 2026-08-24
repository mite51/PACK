# PhysX Kart Oval Track

Open `Scenes/KartRoundTrackTest.unity` and enter Play mode.
Click the Game view once before using keyboard controls. The HUD shows the
live throttle, brake, handbrake, and steering values so input is easy to verify.

- W / Up or right trigger: throttle
- S / Down or left trigger: brake
- A/D or left stick: steer
- Space or gamepad A: handbrake
- R or gamepad Y: reset at the start line

The reusable assets under `VehicleTuning` expose wheel, tire, suspension,
engine, gearbox, autobox, and clutch values. Chassis mass, steering angle,
brake torque, center of mass, and Ackermann settings are on
`Kart_PhysX_Vehicle` in the scene.

The active artwork is selected by `VehicleTuning/Kart_VehicleVisual.asset`.
It starts with the modular racing-car `Car_01` prefab.

To swap cars:

1. Select a complete car prefab in the Project window.
2. Use **PACK > Kart Test > Use Selected Car Prefab and Rebuild**.

You can also change `Vehicle Prefab` on `Kart_VehicleVisual` and use
**PACK > Kart Test > Rebuild Oval Track Scene**. Engine, tire, suspension,
gearbox, autobox, and clutch tuning assets are preserved. Only the radius and
width on `Kart_Wheel` are synchronized to the selected model's wheel geometry.

## Vehicle model convention

- Vehicle local **+Z is forward**, **+Y is up**, and **+X is right**.
- Set `Forward Axis` on `Kart_VehicleVisual`. The ithappy modular cars use
  **Positive Z**. `Automatic` also supports an empty named
  `vehicle_forward_axis`, whose local **+Z** points toward the nose.
- Put each wheel mesh below a pivot at its hub. The pivot's local **+X** axis
  should follow the axle; this is the wheel spin axis.
- Wheel objects ending in `Wheel_FL`, `Wheel_FR`, `Wheel_RL`, and `Wheel_RR`
  are found automatically. Unusual prefabs can use the four name overrides on
  `Kart_VehicleVisual`.
- Put the steering-wheel mesh below an empty named `steering_wheel_axis`,
  located at the wheel hub. Its local **+Z** axis should follow the steering
  column and point out of the wheel toward the driver.
- Apply/freeze mesh transforms before export where practical. Keep the useful
  orientations on the pivots rather than baking them into mesh vertices.

For a prefab with a separate steering wheel, set its object-name override and,
when needed, `Steering Wheel Axis Local`. A zero axis auto-detects the mesh's
thinnest dimension. If a car has no separate steering-wheel mesh, the builder
adds a small low-poly wheel in front of the driver; its offset and scale are
also exposed on `Kart_VehicleVisual`.

## High-speed cornering

PhysX limits combined longitudinal and lateral tire force by tire load times
friction. More steering angle cannot make a saturated front tire turn harder.

- Keep the four suspension sprung masses close to the chassis mass in total.
  With the current 185 kg chassis, use `0` for automatic distribution or about
  46.25 kg per wheel; 200 kg per wheel represents an 800 kg supported mass.
- `Kart_Tire/Lateral Stiffness X` is the normalized load where lateral
  stiffness saturates, not a general strength multiplier. Start around 2-3.
- `Lateral Stiffness Y` is the maximum lateral stiffness. For this light car,
  start around 8,000-15,000 and tune upward in small steps.
- If it still slides while coasting, increase tire/road friction. Raise the
  friction curve's zero-slip value first, or assign a tire friction table on
  `Kart_PhysX_Vehicle`.
- If it turns while coasting but pushes straight under throttle, reduce engine
  torque or longitudinal tire stiffness; longitudinal force is consuming the
  same combined-force budget needed for cornering.
