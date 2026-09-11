# Stat-based PhysX kart tuner

Open `Assets/PACK/KartTest/Scenes/KartRoundTrackTest.unity` in Unity 6000.5.6f1 and enter Play Mode. The kart starts with the default 100 cc profile: all seven handling stats at 0.5 and assists at 1. Allow one simulated second for suspension settling. Click the Game view for keyboard input.

| Action | Keyboard | Gamepad |
| --- | --- | --- |
| Forward / backward pedal | W/S or up/down | Right/left trigger |
| Steering | A/D or left/right | Left stick |
| Controlled drift | Space | South/A |
| Rechargeable boost | Shift | Right shoulder |
| Handbrake | Ctrl | West/X |
| Reset | R | North/Y |
| Show / hide tuner | Tab or on-screen Hide / Show button | — |
| Chase / overhead view | C | — |

Opposite pedals brake to a stable stop before reversing without a release. Both pedals together brake. Space earns a mini-turbo from measured sliding; Ctrl produces a sharper slide without a reward. Hold Shift to spend fuel and release it to refill from the current level over four seconds. Partial charge is immediately usable. The fuel bar always shows manual fuel, including during an earned mini-turbo.

Sliders apply on release; **Apply / reset** or Enter also applies staged values. Applying rebuilds and settles the native vehicle. **Default** restores the canonical preset; **Random** stages a profile. Save/load uses `kart-profile.json` under `Application.persistentDataPath`; the UI displays the save location. To load a project JSON asset at startup, assign the controller's **Initial Profile** field. `Profiles/default_100cc.json` is compatible with `ovphysx_tuner` profiles.

Resets start at the vehicle's position and rotation captured from the Editor scene when Play Mode begins. **Set reset here** replaces that point with the current simulated position and rotation for this play session; it does not move the kart or change the saved scene/profile. **Reset kart**, R, automatic fall recovery, and stat changes all use this reset point. Hiding the tuner leaves a small **KART TUNER · Show** button.

## Implementation

| File | Responsibility |
| --- | --- |
| `Scripts/KartStats.cs` | Validated version-1 profiles and revision-5 normalized-stat mapping to SI values |
| `Scripts/KartArcadeController.cs` | Pure fixed-step controller, inputs, outputs and complete managed snapshot state |
| `Scripts/KartNativeAdapter.cs` | Per-vehicle native descriptors, actor reads, tire grip and world force/torque application |
| `Scripts/KartTestController.cs` | Local input, staged sliders, profile I/O and reset requests |
| `Scripts/KartPhysxSimulationDriver.cs` | Single local step owner: commands, simulate, fetch, contact measurement |
| `Scripts/Network/KartNetworkMatch.cs` | Same controller under UNDPWR stepping, state capture and restoration |
| `Scripts/KartEffects.cs`, `Scripts/KartFollowCamera.cs` | Exhaust, smoke, sparks, flat-track skid marks and camera feedback |
| `Editor/KartControllerChecks.cs` | Controller behavior and exact managed replay checks |
| `Editor/KartNativeAcceptance.cs` | Repeatable native launch, brake, boost, slide, reverse and oval trials |

Local and network simulation use 120 Hz. Local catch-up is capped at 12 steps. Input smoothing and resource timers advance only in the controller's physics step. Native forces are world-space forces at the chassis COM and are not multiplied by dt. Rendered transforms do not feed control velocity estimates.

The native setup is the tuned 185 kg reference vehicle, not the old 1,800 kg USD baseline. It uses a 2.014 m wheelbase, 0.4750004 m wheel radius, rear drive, front steering, explicit reverse/forward gear indices 0/2 and neutral index 1. The adapter supplies the exact three-point friction table. Runtime descriptor edits are per vehicle; shared tire/engine assets are never changed by a slider or handbrake.

`VehicleTuning` assets remain the native construction templates and retain existing baseline authoring. `KartNativeAdapter` is the authoritative arcade configuration and overrides the relevant descriptors before driving. The scene builder's new-asset defaults and chassis setup follow the arcade values. Do not apply the old `KartSteeringPolicy` to arcade outputs: it remains only for the raw VehicleRollbackPerf benchmark.

The controller reads actual native chassis pose and velocity. Grounding uses at least two native tire loads above 1 N and upright > 0.55. The completed contact count is captured after simulation and stored in the managed snapshot; the controller refreshes its gate every fourth tick. This differs from the Python adapter's road-proximity rays and needs curb/landing validation. Vehicle2 diagnostic telemetry alone is unsuitable for the first restored tick because its derived buffers are not part of the native snapshot.

## Reference and validation

The source is `C:/Git/PACK/ovphysx_tuner`. `UNITY_PORT_HANDOFF.md` describes the reference measurements and is background material; `PORT_VALIDATION.md` records what has actually been verified in this port.

Run **PACK > Kart Test > Validate Controller Logic** for controller checks. **Run Arcade Native Acceptance** opens the saved oval scene temporarily, creates a flat test pad during Play Mode, runs the same local controller and writes CSV traces plus `summary.json` to `Logs/KartAcceptance`. It restores the previous scene setup when finished. Save scene edits before running it. Reference handling bands are test expectations, not assumed results.

From `C:/Git/PACK`, code checks can run without a licensed Editor:

```powershell
python tools/check_kart_port_compile.py
dotnet run --project tools/kart-controller-tests/KartControllerTests.csproj
```

The compile helper uses the project's last imported Unity assembly references and writes only to `UNITY_PACK/Temp/KartPortCompile`. It also compiles the current local PhysX package. The .NET harness uses the actual Unity math and UNDPWR serializer assemblies and compares 4,320 synthetic input/state ticks against exported Python outputs. It does not simulate physics. Regenerate the reference only when intentionally updating the Python reference:

```powershell
ovphysx_tuner/.venv/Scripts/python.exe tools/export_kart_reference.py
```

Network operation and reset API requirements are described in `NETWORK_TEST.md`. The native plugin must include `ResetVehicleState`; the rebuilt Windows DLL is installed in the local package. Other platforms must rebuild their native plugin before using network reset.

## Artwork and scope

`VehicleTuning/Kart_VehicleVisual.asset` selects the artwork. The builder recognizes front-left/right and rear-left/right wheel names and a separate steering-wheel pivot. Local axes are +Z forward, +X right, +Y up. The arcade physics dimensions above are fixed to the reference kart; a differently sized model needs deliberate rescaling and new native measurements, rather than only swapping its mesh.

The current presentation targets the flat oval. Skid marks assume ground Y=0. Ramps, banking, uneven terrain, audio, hopping and a tiered item/drift system are outside the reference's validated behavior. Particle emission and camera intensity consume simulation samples; replay suppresses effect emission and clears stale trails on restore.
