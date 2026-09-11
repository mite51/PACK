# Unity arcade port validation

Work in progress as of 2026-09-10. Reference schema 1, mapping revision 5.

## Completed checks

- Current PhysX package, game runtime and Editor C# compile against the installed Unity 6000.5.6f1 references, using `tools/check_kart_port_compile.py`.
- Controller checks pass for stat endpoints, boost consumption/refill/partial charge/fractional ticks, airborne guards, simultaneous pedals, reverse selection, measured drift rewards, independent mini-turbo time, handbrake grip/recovery and assists-off behavior.
- Managed controller capture/restore reproduces output and state hashes exactly over 240 replayed ticks from a nontrivial drift/boost state.
- 4,320 synthetic body/input ticks compare against Python revision 5. These are controller vectors, not native driving measurements. Float output tolerance is 0.003 absolute plus 0.01% relative. Three grounded direction-change samples match one Python tick ahead: six C# float ticks reach the 0.05 s threshold, whereas six Python double additions lie just below it. The harness allows that single transition boundary only; fuel/timers remain compared to the original tick.
- Native `PxwUndpwrTests`: **284 checks, zero failures**, including direct/engine vehicle reset under PGS/TGS, construction and actor preservation, reset replay, and changing friction on finalized vehicles.
- The tested Windows `PhysXUnity.dll` has been copied to `C:/Git/physx5-for-unity/Plugins/Windows/x86_64`. Its supporting PhysX runtime libraries match those used by the test build.

## Still required in Unity

The attempted batch Editor run stopped with `No valid Unity Editor license found` / missing `com.unity.editor.headless`. The user has been asked to open `C:/Git/PACK/UNITY_PACK` in Unity 6000.5.6f1. Compilation outside the Editor does not establish successful asset import or Play Mode behavior.

1. Import/compile the project and run **PACK > Kart Test > Run Arcade Native Acceptance**. This uses a temporary flat pad for longitudinal and sliding trials, then the authored oval for full-throttle laps. CSV and measured pass/fail summaries go to `Logs/KartAcceptance`.
2. Inspect and adjust any failed native bands before claiming reference handling parity. Default launch expects 1.7–2.3 s to 40 km/h and 68–71 km/h at eight seconds; max acceleration expects 0.4–0.85 s. The source handoff contains the other bands.
3. Run the real keyboard/gamepad path, profile save/load, slider reset, drift, boost and handbrake. Verify steering sign and visible exhaust/smoke/sparks/skids/camera behavior.
4. Run host/client delayed-input replay and roster rebuild/reset, including active drift and partially spent boost. The controller-state checks do not establish complete multiplayer/native integration correctness.

## Intentional adapter choices

- Grounding uses the previous completed native tire load (>1 N on at least two wheels), with the reference's four-tick cache and upright gate. The completed measurement is snapshotted because native derived telemetry is not restored. Curbs, landings and airborne transitions still need comparison with the Python proximity rays.
- Native actor pose/velocity are used directly after restore; rendered transforms and cached Vehicle2 body telemetry never drive the controller.
- Profile changes rebuild the local native vehicle and settle it for 120 neutral steps. Network reset clears native integrators in place to retain deterministic entity registration.
- Native tire/friction/engine values are per vehicle. `SetVehicleTireFrictionTable` was fixed to refresh finalized vehicles' bound material pointers/count/default coefficient; otherwise runtime grip changes would not reach native tires.
- Presentation is intentionally basic and flat-track oriented. Skid placement assumes Y=0. No claim is made for ramps, banking, uneven terrain or cross-runtime bitwise equivalence.

The port is **not yet accepted as complete** until the Unity-native and interactive checks above have run.
