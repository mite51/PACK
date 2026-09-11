"""All native simulation calls are serialized on the caller's thread."""
from dataclasses import dataclass
import math
import numpy as np
import ovstage
from ovphysx import PhysX, PhysXConfig
from ovphysx.types import TensorType, SimObjectType, SceneQueryMode
from .scene import ROOT, VEHICLE, WHEELS

@dataclass
class State:
    position: np.ndarray
    quaternion: np.ndarray
    velocity: np.ndarray
    angular: np.ndarray
    wheels: dict

    @property
    def forward(self):
        x,y,z,w = self.quaternion
        return np.array([2*(x*z+w*y), 2*(y*z-w*x), 1-2*(x*x+y*y)])

    @property
    def right(self):
        x,y,z,w = self.quaternion
        return np.array([1-2*(y*y+z*z), 2*(x*y+w*z), 2*(x*z-w*y)])

    @property
    def speed_kph(self):
        return float(np.linalg.norm(self.velocity[[0,2]])*3.6)

    @property
    def forward_speed(self):
        return float(np.dot(self.velocity,self.forward))

    @property
    def side_speed(self):
        return float(np.dot(self.velocity,self.right))

    @property
    def slip_deg(self):
        return math.degrees(math.atan2(self.side_speed,max(abs(self.forward_speed), .5)))

    @property
    def yaw(self):
        return math.atan2(self.forward[0],self.forward[2])

    @property
    def upright(self):
        x,y,z,w = self.quaternion
        return float(1-2*(x*x+z*z))

class Backend:
    def __init__(self):
        PhysX.set_cpu_mode(True)
        cache = ROOT/'.cache/colliders'
        cache.mkdir(parents=True,exist_ok=True)
        self.physics = PhysX(config=PhysXConfig(num_threads=1, cooked_collider_cache_dir=str(cache)))
        self.stage = None
        self.bindings = []
        self.queries = {}
        self.paths = None
        self.attached = False

    def load(self, path):
        self.unload()
        self.stage = ovstage.Stage('pack-kart')
        ovstage.population.open_usd(self.stage,str(path),ordinal=1,domains=ovstage.PopulationDomain.ALL)
        self.stage.advance_write_floor(ordinal=1).wait()
        self.physics.attach_ovstage(self.stage,read_ordinal=1)
        self.attached = True
        self.physics.wait_all()
        self.paths = ovstage.PathDictionary(self.stage)
        for path in [VEHICLE,*WHEELS]:
            path_list=self.paths.create_path_list_from_strings([path])
            self.queries[path] = self.stage.query_from_path_list(path_list)
            self.paths.destroy_path_list(path_list)
        for kind in [TensorType.RIGID_BODY_POSE,TensorType.RIGID_BODY_VELOCITY,TensorType.RIGID_BODY_WRENCH]:
            self.bindings.append(self.physics.create_tensor_binding(VEHICLE,tensor_type=kind,raise_if_empty=True))
        self.pose = np.zeros((1,7),dtype=np.float32)
        self.velocity = np.zeros((1,6),dtype=np.float32)
        self.wrench = np.zeros((1,9),dtype=np.float32)
        self.ordinal = 1
        self.last_controls = None
        self.drive_direction = 1
        self.wheel_values = {}
        return self.read()

    def author(self, updates):
        self.ordinal += 1
        for path,name,value in updates:
            dtype = np.int32 if isinstance(value,int) else np.float32
            self.stage.write_attribute(self.queries[path],name,self.ordinal,
                np.array([value],dtype=dtype),is_array=False).wait()
        self.stage.advance_write_floor(ordinal=self.ordinal).wait()
        self.physics.update_from_ovstage(self.ordinal,self.ordinal)

    def set_direction(self, direction):
        if direction not in (-1,1):
            raise ValueError('Driving direction must be -1 or 1')
        if direction != self.drive_direction:
            self.author([(VEHICLE,'physxVehicleController:targetGear',int(direction))])
            self.drive_direction=direction

    def set_rear_tire_stiffness(self, stiffness):
        self.author([(path,'physxVehicleTire:lateralStiffnessGraph',(1.25,float(stiffness)))
                     for path in WHEELS[2:]])

    def step(self, dt, throttle=0., brake=0., steer=0., handbrake=0., force=None, torque=None, wheel_read=True):
        controls=tuple(float(v) for v in (throttle,brake,steer,handbrake))
        if controls != self.last_controls:
            self.author([(VEHICLE,'physxVehicleController:'+name,val) for name,val in zip(
                ('accelerator','brake0','steer','brake1'),controls)])
            self.last_controls=controls
        self.wrench.fill(0)
        if force is not None:
            self.wrench[0,:3]=force
        if torque is not None:
            self.wrench[0,3:6]=torque
        # Wrench application point is world COM, preventing unintended force torque.
        x,y,z,w=self.pose[0,3:]
        up=np.array([2*(x*y-w*z),1-2*(x*x+z*z),2*(y*z+w*x)])
        self.wrench[0,6:9]=self.pose[0,:3]+up*(-.2345362)
        self.bindings[2].write(self.wrench)
        self.physics.step_sync(dt)
        return self.read(wheel_read)

    def read(self, wheel_read=True):
        self.bindings[0].read(self.pose)
        self.bindings[1].read(self.velocity)
        self.physics.wait_all()
        if wheel_read:
            with self.physics.read(SimObjectType.VEHICLE_WHEEL,['position','orientation']) as result:
                for group in result.groups:
                    names=self.paths.get_path_strings(group.prim_list)
                    attr=self.paths.token_to_string(group.attribute)
                    if group.is_array or group.is_delete:
                        continue
                    for name,value in zip(names,group.tensors[0]):
                        self.wheel_values.setdefault(name,{})[attr]=np.asarray(value).copy()
        arrays=[self.pose[0,:3],self.pose[0,3:],self.velocity[0,:3],self.velocity[0,3:]]
        if not all(np.isfinite(a).all() for a in arrays):
            raise RuntimeError('Non-finite state from PhysX')
        return State(*(a.astype(float).copy() for a in arrays),
                     {p:{k:v.copy() for k,v in values.items()} for p,values in self.wheel_values.items()})

    def ground_contacts(self, state):
        """Road proximity from scene queries, not a claimed solver tire contact flag."""
        hits=0
        for wheel in state.wheels.values():
            pos=wheel.get('position')
            if pos is None:
                continue
            origin=[float(pos[0]),float(pos[1]-.35),float(pos[2])]
            results=self.physics.raycast(origin,[0,-1,0],.22,SceneQueryMode.ALL)
            # A ray starts inside the wheel collider, which yields a zero-distance
            # self hit. Scene-query object IDs are not ovstage path strings.
            if any(hit['distance']>.02 and hit['normal'][1]>.5 for hit in results):
                hits+=1
        return hits

    def unload(self):
        for binding in self.bindings:
            binding.destroy()
        self.bindings=[]
        if self.stage is not None:
            for query in self.queries.values():
                self.stage.release_query(query).wait()
            self.queries={}
            if self.attached:
                self.physics.detach_ovstage()
                self.attached=False
            if self.paths is not None:
                self.paths.destroy()
                self.paths=None
            self.stage.destroy()
            self.stage=None

    def close(self):
        self.unload()
        self.physics.release()

    def __enter__(self): return self
    def __exit__(self,*args): self.close()
