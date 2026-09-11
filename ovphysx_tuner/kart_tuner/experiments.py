"""Repeatable maneuvers with a fresh scene/vehicle for every trial."""
from dataclasses import asdict
import json
import time
from .backend import Backend
from .controller import Controller,Input,clamp
from .model import Stats,map_stats
from .scene import DEFAULT_SCENE,make_layer
from .telemetry import new_run,metadata,save_trace,make_report,model_curves

DT=1/120
SCENARIOS=['launch','brake','steer20','steer40','steer60','release60','slalom','drift','boost','handbrake','reverse']

def maneuver(name,t,state,phase):
    if name=='launch': return Input(throttle=1)
    if name=='brake':
        if state.speed_kph>=60 and 'brake_start' not in phase:
            phase['brake_start']=t
        return Input(brake=1,brake_only=True) if 'brake_start' in phase else Input(throttle=1)
    if name=='reverse':
        # A held backward pedal must brake, stop, then reverse without a release.
        return Input(throttle=1) if t<3 or t>=8 else Input(brake=1)
    if name=='boost': return Input(throttle=1,boost=4<=t<7)
    if name=='handbrake':
        active=4<=t<4.85
        return Input(throttle=1,steer=.75 if active else 0,handbrake=float(active))
    if name=='drift':
        return Input(throttle=.8 if t>3 else 1,steer=.85 if 3<t<6 else 0,drift=3<t<6)
    speed=20 if name=='steer20' else 40 if name=='steer40' else 60
    if state.speed_kph>=speed-.5 and 'start' not in phase:
        phase['start']=t
    throttle=clamp(.45+(speed-state.speed_kph)*.35,0,1)
    brake=clamp((state.speed_kph-speed)*.08,0,.4)
    elapsed=t-phase.get('start',t+1)
    if name=='slalom':
        import math
        steer=.65*math.sin(elapsed*2.2) if elapsed>=0 else 0
    elif name=='release60':
        steer=.7 if 0<=elapsed<2 else 0
    else:
        steer=.75 if elapsed>=0 else 0
    return Input(throttle=throttle,brake=brake,steer=steer,brake_only=True)

def run_trial(backend,directory,name,stats,scene=DEFAULT_SCENE,baseline=False,duration=12,scenario=None):
    tune=map_stats(stats)
    layer=make_layer(scene,directory/f'{name}.usda',tune,arena=True,baseline=baseline)
    state=backend.load(layer)
    controller=Controller(stats,baseline)
    for _ in range(120):
        state=backend.step(DT)
    rows=[]
    phase={}
    scenario=scenario or name.removeprefix('baseline_')
    start=time.perf_counter()
    for i in range(round(duration/DT)):
        t=i*DT
        inputs=maneuver(scenario,t,state,phase)
        state,row=controller.update(backend,state,inputs,DT)
        row={'time_s':(i+1)*DT,**row}
        rows.append(row)
    meta=metadata(stats,tune,scene,DT)
    maneuver_valid = not (scenario.startswith('steer') or scenario in ('release60','slalom')) or 'start' in phase
    if scenario=='brake':maneuver_valid='brake_start' in phase
    meta.update(name=name,baseline=baseline,arena=True,phase=phase,wall_seconds=time.perf_counter()-start,
                maneuver_executed=maneuver_valid,
                limitation=None if maneuver_valid else 'Requested maneuver-entry speed was not reached; this is not a valid maneuver result.')
    # These evaluations are independent observations, not an optimizer's loss.
    result=save_trace(directory,name,rows,meta)
    print(name,json.dumps(result['summary']),flush=True)
    return result

def run_suite(stats=Stats(),scene=DEFAULT_SCENE,scenarios=None,baseline=True,duration=12):
    directory=new_run('suite')
    scenarios=scenarios or SCENARIOS
    results=[]
    with Backend() as backend:
        if baseline:
            for name in ['launch','steer40','steer60']:
                results.append(run_trial(backend,directory,'baseline_'+name,stats,scene,True,duration))
        for name in scenarios:
            results.append(run_trial(backend,directory,name,stats,scene,False,duration))
    report=make_report(directory,results,model_curves(map_stats(stats)))
    (directory/'summary.json').write_text(json.dumps({r['name']:r['summary'] for r in results},indent=2))
    print('REPORT',report,flush=True)
    return directory,results
