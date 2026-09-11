import numpy as np
import pytest
from kart_tuner.backend import State
from kart_tuner.controller import Controller,Input
from kart_tuner.model import Stats

class Airborne:
    def ground_contacts(self,state):return 0
    def set_rear_tire_stiffness(self,value):self.rear_stiffness=value
    def step(self,dt,throttle,brake,steer,handbrake,force,torque):
        self.force,self.torque=force,torque
        return self.state

@pytest.mark.parametrize('grip',[.5,1.])
def test_airborne_boost_and_drift_do_not_apply_forces(grip):
    backend=Airborne()
    backend.state=State(np.array([0.,10.,0.]),np.array([0.,0.,0.,1.]),np.array([0.,0.,15.]),np.zeros(3),{})
    controller=Controller(Stats(grip=grip,acceleration=1,braking=1))
    _,row=controller.update(backend,backend.state,Input(throttle=1,steer=1,boost=True,drift=True),1/120)
    assert not row['drifting'] and not row['boosting']
    assert row['boost_fuel_fraction']==1  # Unusable boost does not waste fuel in the air.
    assert np.linalg.norm(backend.force)==0
    assert np.linalg.norm(backend.torque)==0

@pytest.mark.parametrize('inputs',[Input(throttle=1,steer=1,boost=True,drift=True),Input(throttle=1,brake=1),Input(throttle=1,steer=1,handbrake=1)])
def test_assists_zero_disables_high_grip_stability_torque(inputs):
    backend=Airborne()
    backend.ground_contacts=lambda state:4
    backend.state=State(np.array([0.,1.,0.]),np.array([0.,0.,.1,np.sqrt(.99)]),
                        np.array([0.,0.,15.]),np.array([.2,0.,.1]),{})
    _,row=Controller(Stats(grip=1,acceleration=1,braking=1,assists=0)).update(backend,backend.state,inputs,1/120)
    assert row['assist_upright_nm']==0
    assert row['assist_launch_n']==row['assist_brake_n']==0
    assert np.linalg.norm(backend.force)==0
    assert np.linalg.norm(backend.torque)==0

def test_both_pedals_brake_and_never_select_reverse():
    state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.zeros(3),np.zeros(3),{})
    controller=Controller()
    for _ in range(120):
        assert controller.pedals(state,Input(throttle=1,brake=1),True,1/120)==(0.,1)
    assert controller.direction==1
    assert controller.pedals(state,Input(brake=1),True,1/120)==(1,0.)
    assert controller.direction==-1

def test_direction_selection_waits_for_grounded_total_stop():
    state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([3.,0.,0.]),np.zeros(3),{})
    controller=Controller()
    for _ in range(60):controller.pedals(state,Input(brake=1),True,1/120)
    assert controller.direction==1  # A sideways slide is not a stop.
    state.velocity[:]=0
    for _ in range(60):controller.pedals(state,Input(brake=1),False,1/120)
    assert controller.direction==1
    for _ in range(7):controller.pedals(state,Input(brake=1),True,1/120)
    assert controller.direction==-1

def test_reverse_disables_boost_and_drift():
    backend=Airborne();backend.ground_contacts=lambda state:4
    backend.state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([0.,0.,-6.]),np.zeros(3),{})
    controller=Controller(Stats(grip=1));controller.direction=-1
    controller.start_mini_turbo(1.);controller.charge=1.;controller.drift_direction=1
    _,row=controller.update(backend,backend.state,Input(brake=1,steer=1,boost=True,drift=True),1/120)
    assert not row['boosting'] and not row['drifting']
    assert controller.boost_left==0 and controller.charge==0
    assert controller.mini_turbo_left==0 and controller.boost_fraction==1

def test_handbrake_cancels_boost_and_cuts_drive_power():
    backend=Airborne();backend.ground_contacts=lambda state:4
    backend.state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([0.,0.,19.]),np.zeros(3),{})
    controller=Controller(Stats(grip=1))
    controller.update(backend,backend.state,Input(throttle=1,boost=True),1/120)
    fuel=controller.boost_fuel
    _,row=controller.update(backend,backend.state,Input(throttle=1,steer=1,boost=True,handbrake=1),1/120)
    assert not row['boosting'] and row['assist_boost_n']==0
    assert row['throttle_applied']==0 and row['handbrake_sliding']
    assert row['rear_grip_scale']<1
    assert controller.boost_fuel==fuel

@pytest.mark.parametrize('boost',[0.,.5,1.])
def test_empty_boost_stays_empty_while_held_and_uses_partial_refill(boost):
    backend=Airborne();backend.ground_contacts=lambda state:4
    backend.state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([0.,0.,15.]),np.zeros(3),{})
    controller=Controller(Stats(boost=boost))
    active_ticks=0
    for _ in range(600):
        _,row=controller.update(backend,backend.state,Input(throttle=1,boost=True),1/120)
        active_ticks+=row['boosting']
    assert active_ticks/120==pytest.approx(controller.tune.boost_duration_s)
    assert controller.boost_fuel==0 and not row['boosting'] and not row['boost_refilling']
    # Even one released tick is enough to recover usable fuel, with no cooldown.
    controller.update(backend,backend.state,Input(throttle=1),1/120)
    _,row=controller.update(backend,backend.state,Input(throttle=1,boost=True),1/120)
    assert row['boosting'] and row['boost_source']==1 and row['assist_boost_n']>0
    assert controller.boost_fuel==0 and not row['boost_punch']
    # A fraction of a tick's fuel gives that fraction of force, not a free full tick.
    assert row['assist_boost_n']==pytest.approx(controller.tune.mass_kg*controller.tune.boost_accel_mps2*
                                              controller.tune.boost_duration_s/controller.tune.boost_refill_s)
    _,row=controller.update(backend,backend.state,Input(throttle=1,boost=True),1/120)
    assert not row['boosting'] and row['assist_boost_n']==0

@pytest.mark.parametrize('boost',[0.,.5,1.])
def test_boost_release_refills_from_remaining_charge_and_resumes_immediately(boost):
    backend=Airborne();backend.ground_contacts=lambda state:4
    backend.state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([0.,0.,15.]),np.zeros(3),{})
    controller=Controller(Stats(boost=boost))
    capacity=controller.tune.boost_duration_s
    for _ in range(round(capacity*.5*120)):
        _,row=controller.update(backend,backend.state,Input(throttle=1,boost=True),1/120)
    assert row['boosting'] and row['assist_boost_n']>0
    assert controller.boost_fraction==pytest.approx(.5)
    for _ in range(120):
        _,row=controller.update(backend,backend.state,Input(throttle=1),1/120)
        assert not row['boosting'] and row['boost_remaining_s']==0 and row['assist_boost_n']==0
        assert row['boost_refilling']
    assert controller.boost_fraction==pytest.approx(.75)  # One second restores 25%.
    _,row=controller.update(backend,backend.state,Input(throttle=1,boost=True),1/120)
    assert row['boosting'] and row['assist_boost_n']>0 and not row['boost_refilling']
    assert controller.boost_fuel==pytest.approx(capacity*.75-1/120)
    assert not row['boost_punch']  # Re-pressing cannot reset the initial kick for free.

def test_boost_refill_is_bounded_and_takes_four_seconds_from_empty():
    backend=Airborne();backend.ground_contacts=lambda state:4
    backend.state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([0.,0.,15.]),np.zeros(3),{})
    controller=Controller();controller.boost_fuel=0.
    for _ in range(240):controller.update(backend,backend.state,Input(),1/120)
    assert controller.boost_fraction==pytest.approx(.5)
    for _ in range(240):controller.update(backend,backend.state,Input(),1/120)
    assert controller.boost_fraction==pytest.approx(1.)
    for _ in range(120):_,row=controller.update(backend,backend.state,Input(),1/120)
    assert controller.boost_fraction==1 and not row['boost_refilling']

def test_earned_mini_turbo_runs_without_holding_shift():
    backend=Airborne();backend.ground_contacts=lambda state:4
    backend.state=State(np.zeros(3),np.array([0.,0.,0.,1.]),np.array([0.,0.,15.]),np.zeros(3),{})
    controller=Controller();controller.start_mini_turbo(1)
    controller.boost_fuel=0.
    _,row=controller.update(backend,backend.state,Input(throttle=1),1/120)
    assert row['boosting'] and row['boost_source']==2 and row['assist_boost_n']>0
    assert controller.mini_turbo_left==pytest.approx(1-1/120)
    assert row['boost_refilling'] and controller.boost_fuel>0
    for _ in range(120):_,row=controller.update(backend,backend.state,Input(throttle=1),1/120)
    assert not row['boosting'] and row['mini_turbo_remaining_s']==0
    assert controller.boost_fraction==pytest.approx(121/120/4)

def test_airborne_handbrake_does_not_apply_slide_forces_or_reduce_grip():
    backend=Airborne()
    backend.state=State(np.array([0.,10.,0.]),np.array([0.,0.,0.,1.]),np.array([0.,0.,19.]),np.zeros(3),{})
    _,row=Controller(Stats(grip=1)).update(backend,backend.state,Input(throttle=1,steer=1,handbrake=1),1/120)
    assert not row['handbrake_sliding'] and row['rear_grip_scale']==1
    assert np.linalg.norm(backend.force)==0 and np.linalg.norm(backend.torque)==0
