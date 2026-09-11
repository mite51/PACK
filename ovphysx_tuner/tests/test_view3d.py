import numpy as np
from kart_tuner.view3d import clip_near,rotation

def test_near_clip_intersections_are_finite_and_in_front_of_camera():
    polygon=np.array([[-1.,0.,-.2],[1.,0.,2.],[0.,1.,2.]])
    result=clip_near(polygon)
    assert len(result)==4
    assert np.isfinite(result).all()
    assert np.all(result[:,2]>=.3-1e-9)

def test_quaternion_rotation_matches_native_forward_convention():
    rot=rotation([0,np.sqrt(.5),0,np.sqrt(.5)])
    assert np.allclose(rot@np.array([0,0,1]),[1,0,0])
    assert np.allclose(rot@rot.T,np.eye(3))
