"""Behavioral acceptance against real OvPhysX, with no substitute simulator."""
import math
import pytest
from kart_tuner.backend import Backend
from kart_tuner.controller import Controller,Input
from kart_tuner.experiments import run_trial,DT
from kart_tuner.model import Stats,map_stats
from kart_tuner.scene import DEFAULT_SCENE,make_layer

pytestmark=pytest.mark.integration

@pytest.fixture(scope='module')
def physics():
    with Backend() as backend:yield backend

def test_launch_and_top_speed(physics,tmp_path):
    result=run_trial(physics,tmp_path,'launch',Stats(),duration=8)
    summary=result['summary']
    assert 1.7<summary['zero_to_40_s']<2.3
    assert 68<summary['final_speed_kph']<71
    assert summary['road_proximity_fraction']>.98
    assert summary['min_upright']>.98

def test_turn_at_60_has_correct_direction_and_recovers(physics,tmp_path):
    result=run_trial(physics,tmp_path,'release60',Stats(),duration=9)
    start=result['phase']['start']
    turning=[r for r in result['samples'] if start+.5<r['time_s']<start+1.8]
    assert turning and all(r['yaw_rad_s']>.15 for r in turning)
    assert max(abs(r['slip_deg']) for r in turning)<8
    assert abs(result['samples'][-1]['yaw_rad_s'])<.05
    assert abs(result['samples'][-1]['slip_deg'])<1

def test_brake_stops_from_60_without_spin(physics,tmp_path):
    result=run_trial(physics,tmp_path,'brake',Stats(),duration=8)
    summary=result['summary']
    assert 12<summary['braking_distance_m']<20
    assert summary['final_speed_kph']<1
    assert summary['max_abs_slip_deg']<2

@pytest.mark.parametrize('stats',[Stats(),Stats(grip=1,acceleration=1)])
def test_drift_releases_into_earned_boost_and_recovers(physics,tmp_path,stats):
    result=run_trial(physics,tmp_path,'drift',stats,duration=11)
    rows=result['samples']
    assert any(r['drifting'] and abs(r['slip_deg'])>8 for r in rows)
    assert not any(r['boosting'] for r in rows if r['time_s']<6)
    assert any(r['boosting'] and not r['drifting'] for r in rows if r['time_s']>6)
    cap=result['targets']['top_speed_kph']+result['targets']['boost_extra_kph']
    assert cap-4<result['summary']['max_speed_kph']<cap+3
    assert abs(rows[-1]['slip_deg'])<2
    assert result['summary']['min_upright']>.95

def test_original_track_loads_wheels_grounded_and_drives(physics,tmp_path):
    path=make_layer(DEFAULT_SCENE,tmp_path/'track.usda',map_stats(Stats()))
    state=physics.load(path)
    for _ in range(120):state=physics.step(DT)
    assert len(state.wheels)==4
    assert physics.ground_contacts(state)==4
    controller=Controller()
    for _ in range(240):state,row=controller.update(physics,state,Input(throttle=1),DT)
    assert 37<state.speed_kph<44
    assert state.position[0]>8
    assert abs(state.position[2]-20)<.2

def test_cpu_repeatability(physics,tmp_path):
    first=run_trial(physics,tmp_path,'first',Stats(),duration=4,scenario='launch')
    second=run_trial(physics,tmp_path,'second',Stats(),duration=4,scenario='launch')
    for key in ('x_m','y_m','z_m','speed_kph'):
        assert math.isclose(first['samples'][-1][key],second['samples'][-1][key],abs_tol=.001)

@pytest.mark.parametrize('acceleration',[.5,1.])
def test_max_grip_holds_real_oval_at_full_throttle(physics,tmp_path,acceleration):
    from kart_tuner.oval_check import run_oval
    result=run_oval(physics,tmp_path,Stats(grip=1,acceleration=acceleration))
    metrics=result['oval']
    assert metrics['passed']
    assert metrics['completed_laps']>=2
    assert metrics['corner_min_kph_lap2']>68
    assert metrics['max_centerline_error_m']<2
    assert result['summary']['min_upright']>.98
    assert result['summary']['road_proximity_fraction']==1
    assert all(r['throttle_input']==1 and r['brake']==0 and not r['boosting'] and not r['drifting']
               for r in result['samples'])

@pytest.mark.parametrize('grip',[.5,1.])
def test_extreme_launch_and_braking_are_strong_and_stable(physics,tmp_path,grip):
    launch=run_trial(physics,tmp_path,'launch',Stats(acceleration=1,grip=grip),duration=5)
    braking=run_trial(physics,tmp_path,'brake',Stats(braking=1,grip=grip),duration=7)
    assert .4<launch['summary']['zero_to_40_s']<.85
    assert 69<launch['summary']['final_speed_kph']<71
    assert 3<braking['summary']['braking_distance_m']<6
    assert braking['summary']['braking_time_s']<.8
    assert braking['summary']['final_speed_kph']<1
    for result in (launch,braking):
        assert result['summary']['min_upright']>.98
        assert result['summary']['road_proximity_fraction']==1

@pytest.mark.parametrize('stats',[Stats(),Stats(acceleration=1,braking=1,grip=1)])
def test_held_pedals_stop_before_each_direction_change(physics,tmp_path,stats):
    result=run_trial(physics,tmp_path,'reverse',stats,duration=14)
    rows=result['samples']
    changes=[i for i,r in enumerate(rows) if r['direction_changed']]
    assert len(changes)==2
    assert [rows[i]['drive_direction'] for i in changes]==[-1,1]
    for i in changes:
        assert all(r['speed_kph']<=.54 for r in rows[i-5:i])
    assert 3<rows[changes[0]]['time_s']<6
    assert 8<rows[changes[1]]['time_s']<10
    assert -21<min(r['signed_speed_kph'] for r in rows)<-18
    assert rows[-1]['signed_speed_kph']>65
    assert any(r['brake_input']==1 and r['brake']==1 and r['signed_speed_kph']>5 for r in rows)
    assert any(r['throttle_input']==1 and r['brake']==1 and r['signed_speed_kph']<-5 for r in rows)
    assert not any(r['brake']>0 and r['throttle_applied']>0 for r in rows)
    assert result['summary']['min_upright']>.98

def test_reverse_from_rest_steers_and_coasts_without_changing_gear(physics,tmp_path):
    state=physics.load(make_layer(DEFAULT_SCENE,tmp_path/'reverse_start.usda',map_stats(Stats()),arena=True))
    for _ in range(120):state=physics.step(DT)
    controller=Controller()
    for i in range(360):
        state,row=controller.update(physics,state,Input(brake=1,steer=.35 if i>120 else 0),DT)
    assert controller.direction==-1 and state.forward_speed < -4
    assert state.angular[1]<-.05  # Same wheel steering angle, opposite yaw while backing.
    for _ in range(120):state,row=controller.update(physics,state,Input(),DT)
    assert controller.direction==-1 and row['throttle_applied']==0 and row['brake']==0
    assert state.forward_speed<0

@pytest.mark.parametrize('stats',[Stats(),Stats(acceleration=1,grip=1,boost=1)])
def test_boost_has_a_visible_kick_and_returns_to_normal_speed(physics,tmp_path,stats):
    result=run_trial(physics,tmp_path,'boost',stats,duration=12)
    rows=result['samples'];cap=result['targets']['top_speed_kph']+result['targets']['boost_extra_kph']
    start=next(r for r in rows if r['boosting'])
    after=next(r for r in rows if r['time_s']>=start['time_s']+.3)
    assert after['speed_kph']-start['speed_kph']>20
    assert cap-3<result['summary']['max_speed_kph']<cap+3
    assert result['summary']['min_upright']>.98
    assert 69<rows[-1]['speed_kph']<71
    assert result['summary']['road_proximity_fraction']==1
    assert all(r['boost_input'] for r in rows if r['boosting'])
    exhausted=next(r for r in rows if r['time_s']>=6.6)
    assert exhausted['boost_input'] and not exhausted['boosting']

def test_native_boost_release_refills_remaining_fuel_and_partial_charge_can_be_reused(physics,tmp_path):
    state=physics.load(make_layer(DEFAULT_SCENE,tmp_path/'boost_release.usda',map_stats(Stats()),arena=True))
    for _ in range(120):state=physics.step(DT)
    controller=Controller()
    for _ in range(480):state,row=controller.update(physics,state,Input(throttle=1),DT)
    for _ in range(72):state,row=controller.update(physics,state,Input(throttle=1,boost=True),DT)
    assert row['boosting'] and row['boost_fuel_s']==pytest.approx(1.2)
    remaining=row['boost_fuel_s']
    before_release=state.speed_kph
    for _ in range(60):
        state,row=controller.update(physics,state,Input(throttle=1),DT)
        assert not row['boosting'] and row['assist_boost_n']==0
        assert remaining<row['boost_fuel_s']<controller.tune.boost_duration_s
        remaining=row['boost_fuel_s']
    assert state.speed_kph<before_release
    assert remaining==pytest.approx(1.425)
    for _ in range(24):state,row=controller.update(physics,state,Input(throttle=1,boost=True),DT)
    assert row['boosting'] and row['assist_boost_n']>0 and not row['boost_refilling']
    assert row['boost_fuel_s']==pytest.approx(remaining-.2)

@pytest.mark.parametrize('stats',[Stats(),Stats(acceleration=1,grip=1,boost=1)])
def test_handbrake_kicks_the_tail_out_then_restores_grip(physics,tmp_path,stats):
    result=run_trial(physics,tmp_path,'handbrake',stats,duration=9)
    rows=result['samples'];held=[r for r in rows if r['handbrake_input']>0]
    assert held and all(r['throttle_applied']==0 and not r['boosting'] for r in held)
    assert max(abs(r['slip_deg']) for r in held)>30
    assert min(r['rear_grip_scale'] for r in held)<.3
    assert min(r['speed_kph'] for r in held)<55
    recovered=next(r for r in rows if r['time_s']>=6.5)
    assert recovered['rear_grip_scale']==1
    assert abs(recovered['slip_deg'])<3
    assert result['summary']['min_upright']>.98
    assert result['summary']['road_proximity_fraction']==1
