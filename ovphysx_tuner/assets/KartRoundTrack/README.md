# Bundled kart scene

The tuner starts from `KartRoundTrack5.usda`, which includes the adjacent
`KartRoundTrack.usda`. The base layer contains the track and vehicle geometry,
physics definitions and materials, with three image assets in `Textures/`.
Keep this folder together. The tuner creates tuning overrides under `runs/`.

These five assets were copied byte-for-byte on 2026-09-10 from
`UNITY_PACK/Assets/PACK/IsaacSim/KartRoundTrack/`. The original folder is not
required to run the tuner.

The USD files retain the export's historical custom metadata: `unity:sourcePrefab`
identifies the originating Unity prefab, and `omni_layer.authoring_layer` records
an older editor layer name. Neither is a scene dependency loaded by this tuner.
