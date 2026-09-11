"""Empirical endpoint validation: change one normalized stat at a time."""
from dataclasses import replace
import json
from statistics import mean
from .backend import Backend
from .experiments import run_trial
from .model import Stats,map_stats
from .scene import DEFAULT_SCENE
from .telemetry import new_run,make_report,model_curves

def measurement(stat,result):
    summary=result['summary'];rows=result['samples']
    if stat=='top_speed':return mean(r['speed_kph'] for r in rows[-120:])
    if stat=='acceleration':return summary['zero_to_40_s']
    if stat=='braking':return summary['braking_distance_m']
    if stat=='grip':return mean(abs(r['yaw_rad_s']) for r in rows[-120:])
    if stat=='steering':
        start=result['phase'].get('start')
        if start is None:return None
        early=[r for r in rows if start<r['time_s']<=start+.25]
        return mean(r['yaw_rad_s'] for r in early)
    if stat=='drift':
        sliding=[abs(r['slip_deg']) for r in rows if r['drifting'] and 4<r['time_s']<5.9]
        return mean(sliding) if sliding else None
    if stat=='boost':return summary['max_speed_kph']

def calibrate(stats=Stats(),scene=DEFAULT_SCENE):
    directory=new_run('calibration')
    scenarios={'top_speed':'launch','acceleration':'launch','braking':'brake',
               'steering':'steer60','grip':'steer60','drift':'drift','boost':'boost'}
    units={'top_speed':'km/h','acceleration':'0-40 seconds','braking':'60-0 metres',
           'steering':'mean yaw in first 0.25s (rad/s)','grip':'steady yaw at 60 km/h (rad/s)',
           'drift':'mean measured slide angle (degrees)','boost':'peak boosted km/h'}
    results=[];mapping={}
    with Backend() as backend:
        for stat,scenario in scenarios.items():
            values=[]
            for value in (0.,1.):
                profile=replace(stats,**{stat:value})
                name=f'{stat}_{int(value*100)}'
                result=run_trial(backend,directory,name,profile,scene,duration=12,scenario=scenario)
                results.append(result)
                values.append(measurement(stat,result))
            valid=all(v is not None for v in values)
            monotonic=valid and (values[1]<values[0] if stat in ('acceleration','braking') else values[1]>values[0])
            mapping[stat]={'normalized':[0,1],'measured':values,'unit':units[stat],
                           'expected_direction_verified':monotonic,
                           'scope':f'{stats.engine_cc} cc; other stats held at the supplied profile values'}
        for cc in (50,150,200):
            profile=replace(stats,engine_cc=cc)
            result=run_trial(backend,directory,f'class_{cc}',profile,scene,duration=15,scenario='launch')
            results.append(result)
            mapping[f'class_{cc}']={'target_speed_kph':map_stats(profile).top_speed_kph,
                                   'measured_final_speed_kph':result['summary']['final_speed_kph']}
    output={'model_version':1,'method':'One stat changed at a time; measured endpoints are not an independent multidimensional fit.',
            'mapping':mapping,'all_stat_directions_verified':all(v['expected_direction_verified'] for k,v in mapping.items() if k in scenarios)}
    (directory/'calibration.json').write_text(json.dumps(output,indent=2))
    report=make_report(directory,results,model_curves(map_stats(stats)))
    print('CALIBRATION',json.dumps(output),flush=True)
    print('REPORT',report,flush=True)
    return directory,output
