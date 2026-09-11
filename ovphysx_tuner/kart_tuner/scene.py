"""Non-destructive USD override authoring. Original layers remain untouched."""
from pathlib import Path
import ast
import re
from .model import Tune

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_SCENE = ROOT / "assets/KartRoundTrack/KartRoundTrack5.usda"
VEHICLE = "/World/KartVehicle"
WHEELS = [f"{VEHICLE}/Wheel{i}_{name}" for i,name in enumerate(
    ("FrontLeft", "FrontRight", "RearLeft", "RearRight"))]

def make_layer(source: Path, target: Path, tune: Tune, arena=False, baseline=False):
    source = source.resolve()
    if not source.is_file():
        raise FileNotFoundError(source)
    if "@" in str(source):
        raise ValueError("USD source path may not contain @")
    lines = ['#usda 1.0', '(', '    metersPerUnit = 1', '    upAxis = "Y"',
             f'    subLayers = [@{source.as_posix()}@]', ')', 'over "World"', '{',
             '    over "PhysicsScene" {\n        token physxScene:broadphaseType = "MBP"\n    }']
    if arena:
        lines += ['    over "OvalTrack_Environment" (active = false) {}',
            '    def Plane "TestSurface" (prepend apiSchemas = ["PhysicsCollisionAPI", "MaterialBindingAPI"])',
            '    {', '        uniform token axis = "Y"',
            '        rel material:binding:physics = </World/Looks/RoadPhysicsMaterial>', '    }',
            '    over "GroundSurfaceCollisionGroup" {\n        prepend rel collection:colliders:includes = </World/TestSurface>\n    }']
    if not baseline:
        lines += ['    over "VehicleData" {\n      over "TireFrictionTable" {',
                  f'        float defaultFrictionValue = {tune.tire_friction}',
                  f'        float[] frictionValues = [{tune.tire_friction}]', '      }\n    }']
    lines += ['    over "KartVehicle" {']
    if arena:
        lines += ['        double3 xformOp:translate = (0, 1.085132, 0)',
                  '        quatf xformOp:orient = (1, 0, 0, 0)']
    if not baseline:
        attrs = {
            'float physics:mass': tune.mass_kg,
            'point3f physics:centerOfMass': '(0, -0.2345362, 0)',
            'float3 physics:diagonalInertia': '(112.9019, 127.4053, 48.00573)',
            'int physxVehicle:highForwardSpeedSubStepCount': 3,
            'int physxVehicle:lowForwardSpeedSubStepCount': 3,
            'float physxVehicleEngine:moi': .12,
            'float physxVehicleEngine:peakTorque': tune.peak_torque_nm,
            'float physxVehicleEngine:maxRotationSpeed': tune.engine_max_rad_s,
            'float physxVehicleEngine:dampingRateFullThrottle': .02,
            'float physxVehicleEngine:dampingRateZeroThrottleClutchEngaged': .08,
            'float physxVehicleEngine:dampingRateZeroThrottleClutchDisengaged': .08,
            'float2[] physxVehicleEngine:torqueCurve': '[(0, 1), (0.8, 1), (1, 0.7)]',
            'float[] physxVehicleGears:ratios': '[-1, 1]',
            'float physxVehicleGears:ratioScale': tune.gear_ratio,
            'float physxVehicleGears:switchTime': 0,
            'float physxVehicleClutch:strength': 20,
            'int physxVehicleController:targetGear': 1,
            'int[] physxVehicleMultiWheelDifferential:wheels': '[2, 3]',
            'float physxVehicleSteering:maxSteerAngle': tune.max_steer_rad,
            'float physxVehicleBrakes:brakes0:maxBrakeTorque': tune.mass_kg*tune.brake_decel_mps2*tune.wheel_radius_m/4*1.2,
            'float physxVehicleBrakes:brakes1:maxBrakeTorque': tune.handbrake_torque_nm,
        }
        lines += [f'        {name} = {value}' for name,value in attrs.items()]
        for i,path in enumerate(WHEELS):
            front = i < 2
            x = -.809 if i%2 == 0 else .809
            z = .934254 if front else -1.079746
            y = -.5043584 if front else -.4982391
            sprung = 49.59112 if front else 42.90888
            lines += [f'        over "{path.rsplit("/",1)[1]}" {{',
                f'            point3f physxVehicleWheelAttachment:suspensionFramePosition = ({x}, {y}, {z})',
                f'            float physxVehicleSuspension:springStrength = {11000 if front else 8750}',
                f'            float physxVehicleSuspension:springDamperRate = {1200 if front else 1000}',
                f'            float physxVehicleSuspension:travelDistance = {.07 if front else .08}',
                f'            float physxVehicleSuspension:sprungMass = {sprung}',
                f'            float physxVehicleTire:restLoad = {sprung*9.81}',
                f'            float2 physxVehicleTire:lateralStiffnessGraph = (1.25, {(6500 if front else 8000)*tune.tire_stiffness_scale})',
                '            float physxVehicleTire:longitudinalStiffness = 12000',
                '            float2[] physxVehicleTire:frictionVsSlipGraph = [(0, 1), (0.15, 1.05), (1, 1)]',
                '            float physxVehicleWheel:mass = 6.5',
                '            float physxVehicleWheel:moi = 0.7332824',
                '            float physxVehicleWheel:dampingRate = 0.15', '        }']
    lines += ['    }', '}']
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text('\n'.join(lines)+'\n', encoding='utf-8')
    return target

def track_polygons(source=DEFAULT_SCENE):
    """Read baked visual geometry from this export for the lightweight top view.

    This intentionally only supports the known PACK text export; physics always
    uses NVIDIA's USD composition, never this visual-only reader.
    """
    base = Path(source).parent / 'KartRoundTrack.usda'
    content = base.read_text(encoding='utf-8')
    start = content.index('def Mesh "Track_Asphalt_Oval_')
    block = content[start:content.index('def Mesh', start+10)]
    def array(name):
        match = re.search(re.escape(name)+r' = (\[[^\n]+\])', block)
        return ast.literal_eval(match.group(1))
    points,counts,indices = array('points'),array('faceVertexCounts'),array('faceVertexIndices')
    polygons=[]
    offset=0
    for count in counts:
        polygons.append([(points[i][0],points[i][2]) for i in indices[offset:offset+count]])
        offset += count
    return polygons

def track_details(source=DEFAULT_SCENE):
    """Baked top faces of the real barriers and markings, for collision visibility."""
    content=(Path(source).parent/'KartRoundTrack.usda').read_text(encoding='utf-8')
    meshes=[]
    for match in re.finditer(r'def Mesh "(Track_[^"]+)"',content):
        name=match.group(1)
        if not any(word in name for word in ('Barrier','Centerline','Start')):continue
        next_mesh=content.find('def Mesh',match.end())
        block=content[match.end():next_mesh if next_mesh>=0 else len(content)]
        arrays=[]
        for attribute in ('points','faceVertexCounts','faceVertexIndices'):
            found=re.search(re.escape(attribute)+r' = (\[[^\n]+\])',block)
            if not found:break
            arrays.append(ast.literal_eval(found.group(1)))
        if len(arrays)!=3:continue
        points,counts,indices=arrays
        color=(222,228,231)
        if 'Barrier' in name:
            number=int(re.search(r'Barrier_(\d+)',name).group(1))
            color=(211,83,94) if number%2==0 else (221,228,233)
        offset=0
        for count in counts:
            poly=[points[i] for i in indices[offset:offset+count]];offset+=count
            if max(p[1] for p in poly)-min(p[1] for p in poly)<.02:
                meshes.append(([(p[0],p[2]) for p in poly],color))
    return meshes
