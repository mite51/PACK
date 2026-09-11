# Kart round track for Isaac Sim

`KartRoundTrack.usda` is the direct export of the Unity round-track scene and the current
`Kart_PhysX_Vehicle.prefab`. `KartRoundTrack2.usda` layers a conservative slide-recovery
tune over that export. Both use metres, Y-up, +Z vehicle-forward, and Isaac Sim's
PhysX vehicle schemas.

## Run it

1. Open `KartRoundTrack2.usda` in Isaac Sim for the stability tune, or
   `KartRoundTrack.usda` for the unmodified Unity baseline.
2. Open **Window > Script Editor** and execute:

   ```python
   exec(open(r"C:\Git\PACK\UNITY_PACK\Assets\PACK\IsaacSim\KartRoundTrack\kart_controller.py").read(), globals())
   ```

3. Press **Play**.
4. Drive with **W** (throttle), **S** (brake), **A/D** (steer), and **Space**
   (rear handbrake).

The Python controller carries over the prefab's speed-sensitive steering: full steering
through 40 km/h, smoothly reducing to 45% by 100 km/h, with the tuned steering response
and return rates.

To check the opened stage inside Isaac Sim, execute `validate_stage.py` the same way.

## Stability tune in KartRoundTrack2

The second stage is a small USD override layer, so it reuses the exact meshes, materials,
track, drivetrain, suspension, and controller from `KartRoundTrack.usda`. It changes only:

- road/tire friction from `1.1` to `1.2`, which raises the force ceiling mainly when a tire
  is already near or beyond saturation;
- rear lateral stiffness from `(1, 7200)` to `(1, 8000)`, a mild rear-biased increase that
  resists fishtail initiation without sharpening the front axle.

## Isaac sample-style vehicle structure

Both stages now use the same fundamental vehicle composition as `IsaacSimSample.usda`:

- `PhysxVehicleDriveStandardAPI` with Engine, Gears, AutoGearBox, and Clutch APIs replaces
  `PhysxVehicleDriveBasicAPI`;
- `PhysxVehicleSteeringAPI` explicitly targets front wheels `[0, 1]`, replacing the separate
  Ackermann schema;
- the sample's active/lateral/passive slip denominators `(0.1, 1, 4)` and
  `velocityChange` vehicle context are explicitly authored;
- each wheel has a mesh-matched physical collision cylinder, and the sample's four collision
  groups keep those cylinders out of ground contact and suspension self-queries while still
  allowing obstacle/barrier contact; and
- `PhysxSceneAPI` is explicitly applied to the physics scene.

The Standard Drive values come from the Unity prefab rather than the sample car: 128 Nm peak
engine torque, 720 rad/s maximum speed, the eight-point Unity torque curve, ratios
`[-2.8, 2.9, 1.9, 1.35, 1]`, 4.6 final ratio, 0.16 s shifts, 0.78/0.52 autobox thresholds,
0.3 s latency, and clutch strength 14. The differential remains rear-wheel drive `[2, 3]`.
The kart's 185 kg mass, measured inertia, 29-degree steering limit, suspension, tire curves,
brakes, and 3/3 substeps are retained. In particular, the sample's 1,800 kg mass, 0.2 m travel,
and absolute tire stiffness values are not appropriate to copy onto this much lighter kart.

Both stages now also contain two exporter correctness fixes that are not handling tunes:

- `physxVehicle:referenceFrameIsCenterOfMass` is serialized as Isaac's required nested
  custom-data dictionary and resolves to `false`, so attachment coordinates are measured
  from the kart prim rather than being shifted again by the `-0.2345362 m` center of mass;
- all 193 exported track collision meshes have their PhysX-facing winding flipped to
  `rightHanded`. Previously the road top faced downward to suspension raycasts, so the kart
  fell through the visible road and its tires caught the underside of the `0.6 m` ground slab.

The physical wheel radius is `0.47500038 m`, matching both the measured exported wheel mesh
(approximately `0.475 m`) and the value in the original Unity wheel asset. The former
`0.2375002 m` tune was half-size; it placed the visible tire below its physical contact
radius and reduced the automatically calculated wheel inertia by four times. Wheel damping
is also restored from the tuned `0.16` to the original `0.28`, close to the sample's `0.25`,
so excess wheel speed decays more readily after throttle release.

The wheel Xform and suspension frame are intentionally different. The Xform starts at the
imported wheel center at nominal ride height (`y = -0.5301321 m` in vehicle space), while
`physxVehicleWheelAttachment:suspensionFramePosition` is the Vehicle2 maximum-compression
pose. With static spring compression included, the front frames are approximately
`y = -0.5043584 m` (25.77 mm above the nominal centers) and the rear frames are approximately
`y = -0.4982391 m` (31.89 mm above). This matches the convention used by Isaac Sim's vehicle
sample and prevents the authored ride-height center from being misread as the top of travel.

The zero-radius screenshot was a useful diagnostic, but zero does not expose a separate
wheel-origin transform: it removes the tire radius below the suspension pose. On the corrected
stage the kart root settles near `y = 0.530132 m` with radius zero, which follows directly from
the authored nominal wheel-center offset of `y = -0.5301321 m`. With the real `0.4750004 m`
radius, an Isaac headless settle test places the root at `y = 1.003868 m` and all four wheel
centers at `y = 0.47506-0.47509 m` over the `y = 0` road. Before the collision-winding fix,
those same wheel centers settled at approximately `y = -0.125 m`, on the slab underside.

## What is exported

- The exact 96-segment Unity oval mesh (20 m turn radius, 56 m straight span, 10 m road width).
- The 128 × 80 m physical ground, 192 physical red/white barriers, center dashes, and start line.
- Every current kart render mesh and its Unity material/texture assignments.
- The 185 kg chassis, center of mass, box collision, wheel placements, indexed steering,
  brakes, rear-wheel differential, physical wheel collision cylinders, wheel properties,
  suspension, tire stiffness, tire
  friction-vs-slip curves, road friction table, and three vehicle substeps at both low and
  high speed.
- Unity's full engine, torque-curve, gearbox, autobox, clutch, load-filter, and controller
  values as custom data below `/World/KartVehicle/UnityVehicleData`.

The runnable USD maps the prefab's full engine drivetrain to Isaac's Standard Drive schemas.
Tire, suspension, steering, braking, mass, collision, and mesh data are mapped directly.

## Regenerate from Unity

Use **PACK > Isaac Sim > Export Kart Round Track USD**. For a batch export:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.5.6f1\Editor\Unity.exe' `
  -batchmode -nographics -quit `
  -projectPath 'C:\Git\PACK\UNITY_PACK' `
  -executeMethod PACK.IsaacSim.Editor.KartIsaacUsdExporter.ExportFromCommandLine
```

The exporter recreates both stages. `export_manifest.json` records the exact baseline and
stability-variant values plus mesh counts for auditing.
