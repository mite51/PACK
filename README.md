# P.A.C.K.

## Physics Accurate Competitive Karting

**Design package + Unity scale harness · pre-production**

## Setup

### Third-party assets (not in this repo)

The kart prefab (`Assets/PACK/Prefabs/Kart_PhysX_Vehicle.prefab`) uses meshes and materials from a paid Asset Store pack. Its license doesn't allow sharing it here, so `Assets/ithappy/` is gitignored. Import it before opening the kart scenes, or the vehicle will show up with missing meshes:

- **Modular Racing Cars** by ithappy (`Unity_6_Racing_Cars_v1.2.unitypackage`). Get it from the Unity Asset Store (My Assets) or a local backup, then use **Assets > Import Package > Custom Package** and import everything. It installs to `Assets/ithappy/Modular_Racing_Cars`.

Import the original `.unitypackage` rather than copying loose files. The package keeps the asset GUIDs the prefab references.

Large binaries (`*.fbx`, `*.usda`) are stored with Git LFS, so run `git lfs install` before cloning.
