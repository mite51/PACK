"""Input smoothing, speed-sensitive steering, and bounded arcade force assists."""
from dataclasses import dataclass
import math
import numpy as np
from .model import Stats,map_stats

def clamp(value, low, high): return max(low,min(high,value))
def approach(value,target,rate,dt): return value+clamp(target-value,-rate*dt,rate*dt)

@dataclass
class Input:
    throttle: float = 0.  # Forward pedal: brakes first when reversing.
    brake: float = 0.  # Backward pedal: brakes first when moving forward.
    steer: float = 0.  # Positive is right, matching D.
    drift: bool = False
    boost: bool = False
    handbrake: float = 0.
    brake_only: bool = False  # Stopping/servo experiments must not enter reverse.

class Controller:
    def __init__(self,stats=Stats(),baseline=False):
        self.stats,self.tune,self.baseline=stats,map_stats(stats),baseline
        self.steer=0.
        self.drift_direction=0
        self.charge=0.
        self.boost_left=0.
        self.boost_fuel=self.tune.boost_duration_s
        self.mini_turbo_left=0.
        self.mini_turbo_total=0.
        self.mini_turbo_age=0.
        self.ground_count=0
        self.tick=0
        self.direction=1
        self.stop_time=0.
        self.boost_total=0.
        self.boost_age=0.
        self.boost_source=0  # 1 = Shift, 2 = earned drift release.
        self.handbrake_direction=0
        self.rear_grip_scale=1.
        self.handbrake_recovery=0.

    @property
    def boost_fraction(self):
        return clamp(self.boost_fuel/self.tune.boost_duration_s,0.,1.)

    def start_mini_turbo(self,duration):
        self.mini_turbo_left=self.mini_turbo_total=duration
        self.mini_turbo_age=0.

    def pedals(self,state,inputs,grounded,dt):
        forward=clamp(inputs.throttle,0,1)
        backward=clamp(inputs.brake,0,1)
        self.stop_time=self.stop_time+dt if grounded and state.speed_kph<=.54 else 0.
        if self.baseline or inputs.brake_only:
            return (0. if backward else forward),backward
        if forward and backward:
            return 0.,max(forward,backward)
        requested=1 if forward else -1 if backward else 0
        pedal=forward or backward
        if not requested:
            return 0.,0.
        if requested!=self.direction:
            if self.stop_time>=.05:
                self.direction=requested
                self.stop_time=0.
            else:
                return 0.,pedal
        # Also brake before accelerating against motion caused by a collision/slope.
        if state.forward_speed*requested < -.15:
            return 0.,pedal
        return pedal,0.

    def update(self,backend,state,inputs,dt):
        t=self.tune
        speed=state.speed_kph
        raw=clamp(inputs.steer,-1,1)
        handbrake=clamp(inputs.handbrake,0,1)
        if self.tick%4 == 0:
            self.ground_count=backend.ground_contacts(state)
        self.tick+=1
        grounded=self.ground_count>=2 and state.upright>.55
        previous_direction=self.direction
        throttle,brake=self.pedals(state,inputs,grounded,dt)
        drive_input=throttle
        if self.direction!=previous_direction:
            backend.set_direction(self.direction)
        forward_mode=self.direction==1 and state.forward_speed>=-.15 and brake==0
        if self.mini_turbo_left>0:self.mini_turbo_age+=dt
        self.mini_turbo_left=max(0.,self.mini_turbo_left-dt)
        if not self.baseline:
            if not forward_mode or handbrake>0:
                self.mini_turbo_left=0.;self.drift_direction=0;self.charge=0.
            if inputs.drift and grounded and forward_mode and handbrake==0 and speed>18 and abs(raw)>.2 and self.drift_direction==0:
                self.drift_direction=1 if raw>0 else -1
            if self.drift_direction:
                if inputs.drift and grounded and speed>12:
                    # Charge requires an actual measured slide, never just holding a button.
                    if 5<abs(state.slip_deg)<55:
                        self.charge=min(3.,self.charge+dt)
                else:
                    if not inputs.drift and self.charge>=.65 and grounded:
                        self.start_mini_turbo(t.boost_duration_s*min(1.75,.65+self.charge*.4))
                    self.drift_direction=0
                    self.charge=0.
        # Manual boost is a persistent fuel reservoir, separate from earned turbos.
        # Releasing Shift adds charge from its current level, with no cooldown.
        refilling=not self.baseline and not inputs.boost and self.boost_fraction<1.
        if refilling:
            self.boost_fuel=min(t.boost_duration_s,self.boost_fuel+dt*t.boost_duration_s/t.boost_refill_s)
        can_boost=not self.baseline and grounded and forward_mode and handbrake==0
        manual_boost=can_boost and inputs.boost and self.boost_fuel>1e-9
        mini_boost=can_boost and self.mini_turbo_left>0
        boost_active=manual_boost or mini_boost
        boost_duty=1.
        self.boost_left=0.;self.boost_source=0
        if manual_boost:
            # Derive the punch from charge spent, so tapping cannot restart a free kick.
            self.boost_age=t.boost_duration_s-self.boost_fuel
            used=min(dt,self.boost_fuel)
            self.boost_fuel=max(0.,self.boost_fuel-used)
            if self.boost_fuel<1e-9:self.boost_fuel=0.
            boost_duty=used/dt
            self.boost_left=self.boost_fuel
            self.boost_total=t.boost_duration_s
            self.boost_source=1
        elif mini_boost:
            self.boost_left=self.mini_turbo_left
            self.boost_total=self.mini_turbo_total
            self.boost_age=self.mini_turbo_age
            self.boost_source=2
        drifting=self.drift_direction!=0
        pivoting=False
        if not self.baseline:
            self.handbrake_recovery=max(0.,self.handbrake_recovery-dt)
            if handbrake>0 and grounded:
                self.handbrake_recovery=.5
            if handbrake>0 and grounded and forward_mode and speed>12:
                if self.handbrake_direction==0 and abs(raw)>.1:
                    self.handbrake_direction=1 if raw>0 else -1
                pivoting=self.handbrake_direction!=0
            else:
                self.handbrake_direction=0
            target_grip=1-.78*handbrake*self.stats.assists if handbrake>0 and grounded else 1.
            rear_grip=approach(self.rear_grip_scale,target_grip,6 if handbrake else 3,dt)
            if abs(rear_grip-self.rear_grip_scale)>1e-8:
                backend.set_rear_tire_stiffness(8000*t.tire_stiffness_scale*rear_grip)
                self.rear_grip_scale=rear_grip
        limit=t.steering_limit(speed)
        if self.baseline:
            blend=clamp((speed-40)/60,0,1)
            blend=blend*blend*(3-2*blend)
            target=-raw*(1-.55*blend)
            self.steer=approach(self.steer,target,7 if raw==0 else 5.5*(1-.65*blend),dt)
            native_steer=self.steer
            desired_yaw=0.
        else:
            turn=raw if not drifting else self.drift_direction*(.72+.28*raw*self.drift_direction)
            target=turn*limit
            self.steer=approach(self.steer,target,t.max_steer_rad*(t.steer_response if raw else t.recovery_response*2),dt)
            # Verified with positive-yaw turn trials: native positive steers right
            # for this Y-up / +Z-forward scene. The old controller inverted it.
            native_steer=self.steer/t.max_steer_rad
            desired_yaw=state.forward_speed*math.tan(self.steer)/t.wheelbase_m
            if pivoting:
                desired_yaw+=self.handbrake_direction*t.handbrake_yaw_rad_s*handbrake*clamp(speed/40,0,1)
                desired_yaw=clamp(desired_yaw,-2.6,2.6)
        force=np.zeros(3)
        torque=np.zeros(3)
        upright_torque=np.zeros(3)
        launch_force=0.
        brake_force=0.
        boost_force=0.
        if not self.baseline:
            cap=t.reverse_speed_kph if self.direction<0 else t.top_speed_kph+(t.boost_extra_kph if boost_active else 0)
            power_scale=t.reverse_power_scale if self.direction<0 else 1.
            # Native throttle taper controls the authored engine; a soft force limiter
            # removes excess speed without teleporting or clamping collision velocity.
            throttle*=clamp((cap-speed)/.7,0.,1.)*power_scale
            if brake>0 or handbrake>0:
                throttle=0.
            if grounded:
                assist=self.stats.assists
                if speed>cap:
                    motion=state.velocity.copy();motion[1]=0.
                    force-=motion/max(speed/3.6,.01)*t.mass_kg*min(8.,(speed-cap)/3.6*4)
                if throttle>0 and inputs.handbrake==0:
                    launch_force=t.mass_kg*t.launch_assist_mps2*throttle*assist
                    force+=state.forward*self.direction*launch_force
                if brake>0 and speed>0:
                    motion=state.velocity.copy();motion[1]=0.
                    # Limit the added force at low speed so it cannot pull through zero.
                    brake_force=t.mass_kg*min(t.brake_assist_mps2*brake*assist,speed/3.6/dt)
                    force-=motion/(speed/3.6)*brake_force
                if boost_active and speed<cap and brake==0:
                    punch=t.boost_punch_mps2*clamp(1-self.boost_age/t.boost_punch_s,0,1)
                    taper=clamp((cap-speed)/3.,0,1)
                    boost_force=t.mass_kg*(t.boost_accel_mps2+punch)*taper*assist*boost_duty
                    force+=state.forward*boost_force
                # Yaw torque supplies predictable response and spin recovery.
                yaw_accel=clamp((desired_yaw-state.angular[1])*t.steer_response,-7.,7.)
                torque[1]=t.yaw_inertia*yaw_accel*assist
                target_side=(-self.drift_direction*abs(state.forward_speed)*math.tan(math.radians(t.drift_angle_deg))) if drifting else 0.
                if pivoting:
                    target_side=-self.handbrake_direction*abs(state.forward_speed)*math.tan(math.radians(t.handbrake_slide_deg))*handbrake
                side_limit=max(t.lateral_accel_mps2,16.) if pivoting else t.lateral_accel_mps2
                side_accel=clamp((target_side-state.side_speed)*(3. if drifting or pivoting else t.recovery_response),
                                 -side_limit,side_limit)
                force+=state.right*t.mass_kg*side_accel*assist
                # Extreme arcade traction also needs roll/pitch support, especially
                # on drift entry. A damped, bounded torque retains native contacts
                # and collisions; assists=0 or leaving the road disables it.
                upright_response=max(t.upright_response,14. if boost_active or self.handbrake_recovery>0 else 0.)
                if upright_response>0:
                    up=np.cross(state.forward,state.right)
                    tilt_error=np.cross(up,np.array([0.,1.,0.]))
                    tilt_rate=state.angular.copy();tilt_rate[1]=0.
                    angular_accel=tilt_error*upright_response**2-2*upright_response*tilt_rate
                    for axis,inertia in ((state.right,112.9019),(state.forward,48.00573)):
                        upright_torque+=axis*inertia*clamp(float(np.dot(angular_accel,axis)),-50.,50.)*assist
                    torque+=upright_torque
        next_state=backend.step(dt,throttle,brake,native_steer,handbrake,force,torque)
        acceleration=(next_state.velocity-state.velocity)/dt
        row={
            'speed_kph':next_state.speed_kph,'forward_mps':next_state.forward_speed,
            'signed_speed_kph':next_state.forward_speed*3.6,
            'side_mps':next_state.side_speed,'slip_deg':next_state.slip_deg,
            'yaw_rad_s':float(next_state.angular[1]),'desired_yaw_rad_s':desired_yaw,
            'long_accel_mps2':float(np.dot(acceleration,state.forward)),
            'lateral_accel_mps2':float(np.dot(acceleration,state.right)),
            'throttle_input':inputs.throttle,'throttle_applied':throttle,'brake':brake,
            'brake_input':inputs.brake,'drive_input':drive_input,
            'drive_direction':self.direction,'direction_changed':int(self.direction!=previous_direction),
            'steer_input':raw,'steer_applied':native_steer,
            'steer_limit_deg':math.degrees(limit),
            'x_m':float(next_state.position[0]),'y_m':float(next_state.position[1]),'z_m':float(next_state.position[2]),
            'heading_rad':next_state.yaw,'upright':next_state.upright,
            'road_proximity_wheels':self.ground_count,
            'drifting':int(drifting),'drift_charge_s':self.charge,
            'boosting':int(boost_active),'boost_remaining_s':self.boost_left,
            'boost_input':int(inputs.boost),
            'boost_source':self.boost_source if boost_active else 0,'boost_punch':int(boost_active and self.boost_age<t.boost_punch_s),
            'boost_fuel_s':self.boost_fuel,'boost_fuel_fraction':self.boost_fraction,
            'boost_refilling':int(refilling),'mini_turbo_remaining_s':self.mini_turbo_left,
            'assist_boost_n':boost_force,
            'handbrake_input':handbrake,'handbrake_sliding':int(pivoting),
            'rear_grip_scale':self.rear_grip_scale,
            'assist_forward_n':float(np.dot(force,state.forward)),
            'assist_side_n':float(np.dot(force,state.right)),'assist_yaw_nm':float(torque[1]),
            'assist_upright_nm':float(np.linalg.norm(upright_torque)),
            'assist_launch_n':launch_force,'assist_brake_n':brake_force,
        }
        for i,(path,wheel) in enumerate(sorted(next_state.wheels.items())):
            position=wheel.get('position')
            if position is not None:
                row[f'wheel{i}_center_y_m']=float(position[1])
        return next_state,row
