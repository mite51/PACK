import math
import pytest
from kart_tuner.model import Stats,map_stats

@pytest.mark.parametrize('value',[-.01,1.01,float('nan'),float('inf'),True])
def test_reject_invalid_normalized_stats(value):
    with pytest.raises(ValueError):Stats(grip=value)

def test_profile_roundtrip_and_seed(tmp_path):
    profile=Stats.randomized(42,150)
    path=tmp_path/'profile.json';profile.save(path)
    assert Stats.load(path)==profile==Stats.randomized(42,150)
    assert profile!=Stats.randomized(43,150)

def test_steering_envelope_obeys_lateral_acceleration_limit():
    tune=map_stats(Stats());previous=math.inf
    for speed in range(1,151):
        angle=tune.steering_limit(speed)
        assert angle<=previous
        assert (speed/3.6)**2*math.tan(angle)/tune.wheelbase_m<=tune.lateral_accel_mps2+1e-8
        previous=angle

def test_speed_and_acceleration_are_independent_design_controls():
    low=map_stats(Stats(top_speed=0));high=map_stats(Stats(top_speed=1))
    assert low.top_speed_kph<high.top_speed_kph
    assert low.launch_accel_mps2==high.launch_accel_mps2
    assert math.isclose(low.peak_torque_nm*low.gear_ratio,high.peak_torque_nm*high.gear_ratio)

def test_high_grip_has_oval_headroom_without_changing_default_tires():
    normal=map_stats(Stats());high=map_stats(Stats(grip=1))
    assert normal.tire_friction==1.4 and normal.tire_stiffness_scale==1
    assert normal.lateral_accel_mps2==10.5 and normal.upright_response==0
    assert high.tire_friction>normal.tire_friction*2
    assert high.lateral_accel_mps2>(70/3.6)**2/20*1.5
    assert high.top_speed_kph==normal.top_speed_kph
    assert high.peak_torque_nm==normal.peak_torque_nm

def test_high_longitudinal_stats_preserve_midpoint_and_top_speed():
    normal=map_stats(Stats())
    high=map_stats(Stats(acceleration=1,braking=1))
    assert normal.launch_accel_mps2==5.7 and normal.brake_decel_mps2==9
    assert normal.launch_assist_mps2==normal.brake_assist_mps2==0
    assert high.launch_accel_mps2>normal.launch_accel_mps2*2
    assert high.brake_decel_mps2>normal.brake_decel_mps2*3
    assert high.top_speed_kph==normal.top_speed_kph
