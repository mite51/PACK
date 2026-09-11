"""Lightweight KartRoundTrack stage validation for Isaac Sim's Script Editor."""

import omni.usd
from pxr import UsdGeom


stage = omni.usd.get_context().get_stage()
if stage is None:
    raise RuntimeError("Open KartRoundTrack.usda or KartRoundTrack2.usda before validation.")

vehicle = stage.GetPrimAtPath("/World/KartVehicle")
if not vehicle.IsValid():
    raise RuntimeError("Missing /World/KartVehicle")

reference_frame_is_com = vehicle.GetCustomDataByKey(
    "physxVehicle:referenceFrameIsCenterOfMass"
)
if reference_frame_is_com is not False:
    raise RuntimeError(
        "Vehicle attachment reference metadata is missing or not false; "
        f"got {reference_frame_is_com!r}"
    )

required_vehicle_schemas = {
    "PhysicsRigidBodyAPI",
    "PhysicsMassAPI",
    "PhysxRigidBodyAPI",
    "PhysxVehicleAPI",
    "PhysxVehicleDriveStandardAPI",
    "PhysxVehicleEngineAPI",
    "PhysxVehicleGearsAPI",
    "PhysxVehicleAutoGearBoxAPI",
    "PhysxVehicleClutchAPI",
    "PhysxVehicleMultiWheelDifferentialAPI",
    "PhysxVehicleSteeringAPI",
    "PhysxVehicleBrakesAPI:brakes0",
    "PhysxVehicleBrakesAPI:brakes1",
    "PhysxVehicleControllerAPI",
}
missing = required_vehicle_schemas.difference(vehicle.GetAppliedSchemas())
if missing:
    raise RuntimeError("Vehicle is missing schemas: " + ", ".join(sorted(missing)))

for obsolete_schema in ("PhysxVehicleDriveBasicAPI", "PhysxVehicleAckermannSteeringAPI"):
    if obsolete_schema in vehicle.GetAppliedSchemas():
        raise RuntimeError(f"Vehicle still has obsolete sample-incompatible schema {obsolete_schema}")

scene = stage.GetPrimAtPath("/World/PhysicsScene")
if "PhysxSceneAPI" not in scene.GetAppliedSchemas():
    raise RuntimeError("Physics scene is missing PhysxSceneAPI")
if scene.GetAttribute("physxVehicleContext:updateMode").Get() != "velocityChange":
    raise RuntimeError("Vehicle context updateMode is not velocityChange")

expected_vehicle_scalars = {
    "physxVehicle:minActiveLongitudinalSlipDenominator": 0.1,
    "physxVehicle:minLateralSlipDenominator": 1.0,
    "physxVehicle:minPassiveLongitudinalSlipDenominator": 4.0,
    "physxVehicleEngine:moi": 0.22,
    "physxVehicleEngine:peakTorque": 128.0,
    "physxVehicleEngine:idleRotationSpeed": 2.0,
    "physxVehicleEngine:maxRotationSpeed": 720.0,
    "physxVehicleGears:ratioScale": 4.6,
    "physxVehicleGears:switchTime": 0.16,
    "physxVehicleAutoGearBox:latency": 0.3,
    "physxVehicleClutch:strength": 14.0,
}
for name, expected in expected_vehicle_scalars.items():
    actual = float(vehicle.GetAttribute(name).Get())
    if abs(actual - expected) > 1e-4:
        raise RuntimeError(f"Vehicle attribute {name} is {actual}, expected {expected}")

expected_vehicle_arrays = {
    "physxVehicleGears:ratios": (-2.8, 2.9, 1.9, 1.35, 1.0),
    "physxVehicleAutoGearBox:upRatios": (0.78, 0.78, 0.78),
    "physxVehicleAutoGearBox:downRatios": (0.52, 0.52, 0.52),
    "physxVehicleMultiWheelDifferential:torqueRatios": (0.5, 0.5),
    "physxVehicleMultiWheelDifferential:averageWheelSpeedRatios": (0.5, 0.5),
}
for name, expected in expected_vehicle_arrays.items():
    actual = tuple(float(value) for value in vehicle.GetAttribute(name).Get())
    if len(actual) != len(expected) or any(
        abs(value - target) > 1e-4 for value, target in zip(actual, expected)
    ):
        raise RuntimeError(f"Vehicle attribute {name} is {actual}, expected {expected}")

if tuple(vehicle.GetAttribute("physxVehicleMultiWheelDifferential:wheels").Get()) != (2, 3):
    raise RuntimeError("Standard Drive differential is not mapped to the kart's rear wheels")
if tuple(vehicle.GetAttribute("physxVehicleSteering:wheels").Get()) != (0, 1):
    raise RuntimeError("Steering API is not mapped to the kart's front wheels")

wheels = [
    prim
    for prim in vehicle.GetChildren()
    if "PhysxVehicleWheelAttachmentAPI" in prim.GetAppliedSchemas()
]
if len(wheels) != 4:
    raise RuntimeError(f"Expected 4 wheel attachments, found {len(wheels)}")

indices = sorted(
    int(wheel.GetAttribute("physxVehicleWheelAttachment:index").Get()) for wheel in wheels
)
if indices != [0, 1, 2, 3]:
    raise RuntimeError(f"Wheel indices are not contiguous: {indices}")

wheels.sort(key=lambda wheel: int(wheel.GetAttribute("physxVehicleWheelAttachment:index").Get()))
for wheel in wheels:
    radius = float(wheel.GetAttribute("physxVehicleWheel:radius").Get())
    if abs(radius - 0.47500038) > 1e-5:
        raise RuntimeError(f"{wheel.GetPath()} has unexpected radius {radius}")
    damping = float(wheel.GetAttribute("physxVehicleWheel:dampingRate").Get())
    if abs(damping - 0.28) > 1e-5:
        raise RuntimeError(f"{wheel.GetPath()} has unexpected damping rate {damping}")

    collision = wheel.GetChild("Collision")
    if not collision.IsValid() or collision.GetTypeName() != "Cylinder":
        raise RuntimeError(f"{wheel.GetPath()} is missing the sample-style wheel collision cylinder")
    collision_schemas = collision.GetAppliedSchemas()
    if "PhysicsCollisionAPI" not in collision_schemas or "PhysxCollisionAPI" not in collision_schemas:
        raise RuntimeError(f"{collision.GetPath()} is missing collision schemas")
    collision_geom = UsdGeom.Cylinder(collision)
    if abs(float(collision_geom.GetRadiusAttr().Get()) - radius) > 1e-5:
        raise RuntimeError(f"{collision.GetPath()} radius does not match the tire")
    width = float(wheel.GetAttribute("physxVehicleWheel:width").Get())
    if abs(float(collision_geom.GetHeightAttr().Get()) - width) > 1e-5:
        raise RuntimeError(f"{collision.GetPath()} height does not match the tire width")

for wheel, expected_travel in zip(wheels, (0.07, 0.07, 0.08, 0.08)):
    travel = float(wheel.GetAttribute("physxVehicleSuspension:travelDistance").Get())
    if abs(travel - expected_travel) > 1e-5:
        raise RuntimeError(f"{wheel.GetPath()} has unexpected suspension travel {travel}")

    # Vehicle2 defines the suspension frame at maximum compression. The wheel Xform
    # is the nominal/live wheel center and must sit below that frame by the available
    # droop after static spring compression.
    center = wheel.GetAttribute("xformOp:translate").Get()
    frame = wheel.GetAttribute(
        "physxVehicleWheelAttachment:suspensionFramePosition"
    ).Get()
    direction = wheel.GetAttribute(
        "physxVehicleWheelAttachment:suspensionTravelDirection"
    ).Get()
    strength = float(wheel.GetAttribute("physxVehicleSuspension:springStrength").Get())
    sprung_mass = float(wheel.GetAttribute("physxVehicleSuspension:sprungMass").Get())
    static_jounce = min(max(sprung_mass * 9.81 / strength, 0.0), travel)
    expected_droop = travel - static_jounce
    center_error = sum(
        (
            float(center[axis])
            - float(frame[axis])
            - float(direction[axis]) * expected_droop
        ) ** 2
        for axis in range(3)
    ) ** 0.5
    if center_error > 1e-5:
        raise RuntimeError(
            f"{wheel.GetPath()} wheel center {center} does not match maximum-compression "
            f"frame {frame} plus nominal droop {expected_droop}"
        )
    if expected_droop <= 0.001:
        raise RuntimeError(f"{wheel.GetPath()} has no useful nominal droop ({expected_droop})")

profile = vehicle.GetAttribute("pack:tuningProfile").Get()
if profile:
    inertia = tuple(float(value) for value in vehicle.GetAttribute("physics:diagonalInertia").Get())
    if any(abs(actual - expected) > 1e-4 for actual, expected in zip(
        inertia, (112.901947, 127.405334, 48.005726)
    )):
        raise RuntimeError(f"Unexpected stability-variant inertia {inertia}")

    friction = float(stage.GetPrimAtPath(
        "/World/VehicleData/TireFrictionTable"
    ).GetAttribute("defaultFrictionValue").Get())
    if abs(friction - 1.2) > 1e-4:
        raise RuntimeError(f"Unexpected stability-variant tire friction {friction}")

    expected_stiffness = ((1.25, 6500), (1.25, 6500), (1, 8000), (1, 8000))
    expected_group = "/World/VehicleGroundQueryGroup"
    for wheel, expected in zip(wheels, expected_stiffness):
        stiffness = tuple(
            float(value)
            for value in wheel.GetAttribute("physxVehicleTire:lateralStiffnessGraph").Get()
        )
        if any(abs(actual - target) > 1e-4 for actual, target in zip(stiffness, expected)):
            raise RuntimeError(f"{wheel.GetPath()} has unexpected lateral stiffness {stiffness}")
        targets = [str(path) for path in wheel.GetRelationship(
            "physxVehicleWheelAttachment:collisionGroup"
        ).GetTargets()]
        if targets != [expected_group]:
            raise RuntimeError(f"{wheel.GetPath()} has unexpected query group {targets}")

    for path in (
        "/World/VehicleChassisCollisionGroup",
        "/World/VehicleWheelCollisionGroup",
        "/World/VehicleGroundQueryGroup",
        "/World/GroundSurfaceCollisionGroup",
    ):
        if not stage.GetPrimAtPath(path).IsValid():
            raise RuntimeError(f"Missing sample-style collision group {path}")

track = stage.GetPrimAtPath("/World/OvalTrack_Environment")
if not track.IsValid():
    raise RuntimeError("Missing /World/OvalTrack_Environment")

group_expectations = {
    "/World/VehicleWheelCollisionGroup": {
        "collection:colliders:includes": {
            "/World/KartVehicle/Wheel0_FrontLeft/Collision",
            "/World/KartVehicle/Wheel1_FrontRight/Collision",
            "/World/KartVehicle/Wheel2_RearLeft/Collision",
            "/World/KartVehicle/Wheel3_RearRight/Collision",
        },
        "physics:filteredGroups": {
            "/World/VehicleGroundQueryGroup",
            "/World/GroundSurfaceCollisionGroup",
        },
    },
    "/World/VehicleGroundQueryGroup": {
        "physics:filteredGroups": {
            "/World/VehicleChassisCollisionGroup",
            "/World/VehicleWheelCollisionGroup",
        },
    },
    "/World/GroundSurfaceCollisionGroup": {
        "collection:colliders:includes": {
            "/World/OvalTrack_Environment/Track_Ground_PhysicsMesh_049_s0",
        },
        "physics:filteredGroups": {
            "/World/GroundSurfaceCollisionGroup",
            "/World/VehicleWheelCollisionGroup",
        },
    },
}
for group_path, relationships in group_expectations.items():
    group = stage.GetPrimAtPath(group_path)
    if not group.IsValid():
        raise RuntimeError(f"Missing sample-style collision group {group_path}")
    for relationship_name, expected_targets in relationships.items():
        actual_targets = {
            str(path) for path in group.GetRelationship(relationship_name).GetTargets()
        }
        if actual_targets != expected_targets:
            raise RuntimeError(
                f"{group_path}.{relationship_name} is {actual_targets}, expected {expected_targets}"
            )

collision_meshes = [
    prim
    for prim in stage.Traverse()
    if "PhysicsCollisionAPI" in prim.GetAppliedSchemas()
]
if len(collision_meshes) < 198:
    raise RuntimeError(
        f"Expected at least 198 collision prims (ground, barriers, chassis, wheels); found {len(collision_meshes)}"
    )

triangle_collision_meshes = [
    prim for prim in collision_meshes if prim.IsA(UsdGeom.Mesh)
]
wrong_orientation = [
    str(prim.GetPath())
    for prim in triangle_collision_meshes
    if UsdGeom.Mesh(prim).GetOrientationAttr().Get() != UsdGeom.Tokens.rightHanded
]
if wrong_orientation:
    preview = ", ".join(wrong_orientation[:4])
    raise RuntimeError(
        f"Found {len(wrong_orientation)} collision meshes with inward/reversed winding: {preview}"
    )

print(
    f"KartRoundTrack validation passed ({profile or 'Unity baseline'}): 4 vehicle wheels, "
    f"{len(collision_meshes)} collision prims, sample-style Standard Drive/steering/wheel "
    f"colliders, queryable outward faces, vehicle-prim attachment reference, distinct "
    f"maximum-compression frames and nominal wheel centers, mesh-matched radius, metre scale, Y-up."
)
