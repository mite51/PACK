"""Machine-readable telemetry plus self-contained interactive HTML charts."""
from dataclasses import asdict
from datetime import datetime, timezone
from pathlib import Path
import csv
import hashlib
import json
import math
from .model import MODEL_VERSION,MAPPING_REVISION,Tune
from .scene import ROOT

def new_run(name):
    stamp=datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S_%fZ')
    directory=ROOT/'runs'/f'{stamp}_{name}'
    directory.mkdir(parents=True)
    return directory

def metadata(stats,tune,scene,dt):
    import importlib.metadata
    source=Path(scene)
    base=source.parent/'KartRoundTrack.usda'
    return {'model_version':MODEL_VERSION,'mapping_revision':MAPPING_REVISION,'stats':asdict(stats),'targets':asdict(tune),
            'dt_s':dt,'backend':'ovphysx','ovphysx_version':importlib.metadata.version('ovphysx'),
            'scene':str(source.resolve()),'scene_sha256':hashlib.sha256(source.read_bytes()).hexdigest(),
            'base_layer_sha256':hashlib.sha256(base.read_bytes()).hexdigest() if base.exists() else None,
            'notes':['Curves labelled target/model are not measurements.',
                     'Road proximity is a ray-query estimate, not native tire contact state.',
                     'Engine RPM, actual tire force, gear state and solver slip are not exposed by this adapter.',
                     'Chassis slip is measured from body orientation and velocity.']}

def summarize(rows):
    if not rows: return {}
    start=next((r['time_s'] for r in rows if r['throttle_input']>0),0)
    first_brake=next((r['time_s'] for r in rows if r['brake']>.1),math.inf)
    def reach(speed):
        candidates=[r['time_s']-start for r in rows if r['speed_kph']>=speed and r['time_s']<first_brake]
        return min(candidates) if candidates else None
    brake_rows=[r for r in rows if r['brake']>.1]
    stop=next((r for r in brake_rows if r['speed_kph']<1),None)
    distance=None
    stop_time=None
    if stop and brake_rows:
        first=brake_rows[0]
        stop_time=stop['time_s']-first['time_s']
        distance=0.
        previous=first
        for r in brake_rows[1:]:
            if r['time_s']>stop['time_s']: break
            distance+=math.hypot(r['x_m']-previous['x_m'],r['z_m']-previous['z_m'])
            previous=r
    moving=[r for r in rows if r['speed_kph']>20]
    return {'zero_to_40_s':reach(40),'zero_to_60_s':reach(60),
            'max_speed_kph':max(r['speed_kph'] for r in rows),
            'final_speed_kph':rows[-1]['speed_kph'],
            'min_signed_speed_kph':min(r.get('signed_speed_kph',r['forward_mps']*3.6) for r in rows),
            'direction_changes':sum(r.get('direction_changed',0) for r in rows),
            'braking_distance_m':distance,'braking_time_s':stop_time,
            'max_abs_slip_deg':max(abs(r['slip_deg']) for r in moving) if moving else 0,
            'max_abs_yaw_rad_s':max(abs(r['yaw_rad_s']) for r in rows),
            'min_upright':min(r['upright'] for r in rows),
            'boost_frames':sum(r['boosting'] for r in rows),
            'handbrake_frames':sum(r.get('handbrake_input',0)>0 for r in rows),
            'max_boost_force_n':max(r.get('assist_boost_n',0) for r in rows),
            'drift_frames':sum(r['drifting'] for r in rows),
            'road_proximity_fraction':sum(r['road_proximity_wheels']>=2 for r in rows)/len(rows)}

def save_trace(directory,name,rows,meta):
    directory=Path(directory)
    directory.mkdir(parents=True,exist_ok=True)
    if rows:
        with (directory/f'{name}.csv').open('w',newline='') as output:
            writer=csv.DictWriter(output,fieldnames=list(rows[0]))
            writer.writeheader()
            writer.writerows(rows)
    payload={**meta,'summary':summarize(rows),'samples':rows}
    (directory/f'{name}.json').write_text(json.dumps(payload,indent=2,allow_nan=False))
    return payload

def make_report(directory,results,curves=None):
    directory=Path(directory)
    results=[{**r,'model_curves':[] if r.get('baseline') else model_curves(Tune(**r['targets']))} for r in results]
    payload=json.dumps({'runs':results,'curves':curves or []},allow_nan=False).replace('</','<\\/')
    template='''<!doctype html><meta charset="utf-8"><title>PACK | Kart telemetry</title>
<style>body{background:#0c111b;color:#dce5f3;font:15px system-ui;margin:32px}h1{font-size:30px}small{color:#97a7bf}select,button{background:#233048;color:white;padding:9px;border:0;border-radius:5px}canvas{display:block;background:#131d2d;border-radius:10px;width:100%;height:260px;margin:12px 0}table{border-collapse:collapse;width:100%;font-size:13px}td,th{text-align:left;padding:10px;border-bottom:1px solid #28364a}.grid{display:grid;grid-template-columns:1fr 1fr;gap:20px}a{color:#61d4d0}pre{white-space:pre-wrap}</style>
<h1>PACK / Handling lab</h1><small>Measured OvPhysX traces · fixed simulation time · original USD retained</small>
<p><select id="run"></select> <button onclick="download()">Download selected CSV</button></p>
<p id="validity"></p><div id="summary"></div><div class="grid">
<div>Speed · km/h<canvas id="speed"></canvas></div><div>Acceleration · m/s²<canvas id="accel"></canvas></div>
<div>Steering command and yaw rate<canvas id="steer"></canvas></div><div>Chassis slip · degrees<canvas id="slip"></canvas></div>
<div>Assist force · N / yaw torque · Nm<canvas id="forces"></canvas></div><div>Drift and boost<canvas id="drift"></canvas></div>
<div>Forward / backward pedals, applied brake, commanded direction<canvas id="pedals"></canvas></div>
<div>Launch / braking assistance · N<canvas id="longForces"></canvas></div>
<div>Boost assistance · N / active / initial kick<canvas id="boostForce"></canvas></div>
<div>Manual boost fuel / refill / button (0–1)<canvas id="boostFuel"></canvas></div>
<div>Handbrake input, slide assist and rear stiffness scale<canvas id="handbrake"></canvas></div>
<div>Model: steering envelope · degrees vs km/h<canvas id="curveSteer"></canvas></div>
<div>Model: acceleration / braking envelope · m/s² vs km/h<canvas id="curveAccel"></canvas></div>
<div>Model: engine torque · Nm vs normalized RPM<canvas id="curveTorque"></canvas></div>
</div><p id="cursor"></p><details><summary>Reproduction settings and telemetry limits</summary><pre id="meta"></pre></details>
<script>const data=PAYLOAD;let selected=0;const colors=['#5ee3d4','#ffbd69','#b6a2ff','#fb7e98'];
const selector=document.querySelector('#run');data.runs.forEach((r,i)=>selector.add(new Option(r.name,i)));
function chart(id,rows,keys,xkey='time_s') {const c=document.getElementById(id);const d=devicePixelRatio||1;c.width=c.clientWidth*d;c.height=260*d;const ctx=c.getContext('2d');ctx.scale(d,d);const w=c.clientWidth,h=260,L=52,R=12,T=35,B=32;const vals=rows.flatMap(r=>keys.map(k=>r[k])).filter(Number.isFinite);if(!vals.length)return;let lo=Math.min(0,...vals),hi=Math.max(...vals,1),xmin=Math.min(...rows.map(r=>r[xkey])),xmax=Math.max(...rows.map(r=>r[xkey]));let span=hi-lo||1;const x=v=>L+(v-xmin)/(xmax-xmin||1)*(w-L-R),y=v=>T+(hi-v)/span*(h-T-B);ctx.font='11px system-ui';for(let n=0;n<=4;n++){let v=lo+span*n/4;ctx.strokeStyle='#29364b';ctx.beginPath();ctx.moveTo(L,y(v));ctx.lineTo(w-R,y(v));ctx.stroke();ctx.fillStyle='#9aaac0';ctx.fillText(v.toFixed(1),4,y(v)+4);ctx.fillText((xmin+(xmax-xmin)*n/4).toFixed(1),x(xmin+(xmax-xmin)*n/4)-6,h-10)}keys.forEach((k,i)=>{ctx.strokeStyle=colors[i];ctx.fillStyle=colors[i];ctx.fillText(k,10+i*(w/keys.length),17);ctx.beginPath();let active=false;rows.forEach(r=>{if(!Number.isFinite(r[k])){active=false;return}if(active)ctx.lineTo(x(r[xkey]),y(r[k]));else ctx.moveTo(x(r[xkey]),y(r[k]));active=true});ctx.stroke()});c.onmousemove=e=>{let t=xmin+Math.max(0,Math.min(1,(e.offsetX-L)/(w-L-R)))*(xmax-xmin);let r=rows.reduce((a,b)=>Math.abs(a[xkey]-t)<Math.abs(b[xkey]-t)?a:b);document.querySelector('#cursor').textContent=xkey+' '+r[xkey].toFixed(3)+' · '+keys.map(k=>k+': '+Number(r[k]).toFixed(3)).join(' · ')}}
function render(){
  selected=+selector.value;const r=data.runs[selected];
  document.querySelector('#validity').textContent=r.limitation || (r.baseline?'Original source comparison. Model curves are omitted for the source drivetrain.':'Tuned profile: measured physics traces and separate model curves.');
  let summary='<table><tr>';
  Object.keys(r.summary).forEach(k=>summary+='<th>'+k+'</th>');summary+='</tr><tr>';
  Object.values(r.summary).forEach(v=>summary+='<td>'+(v==null?'not reached':typeof v==='number'?v.toFixed(3):v)+'</td>');
  summary+='</tr></table>';document.querySelector('#summary').innerHTML='<div style="overflow:auto">'+summary+'</div>';
  chart('speed',r.samples,['speed_kph','signed_speed_kph']);
  chart('accel',r.samples,['long_accel_mps2','lateral_accel_mps2']);
  chart('steer',r.samples,['steer_applied','yaw_rad_s','desired_yaw_rad_s']);
  chart('slip',r.samples,['slip_deg']);
  chart('forces',r.samples,['assist_forward_n','assist_side_n','assist_yaw_nm','assist_upright_nm']);
  chart('drift',r.samples,['drifting','boosting','drift_charge_s']);
  chart('pedals',r.samples,['throttle_input','brake_input','brake','drive_direction']);
  chart('longForces',r.samples,['assist_launch_n','assist_brake_n']);
  chart('boostForce',r.samples,['assist_boost_n','boost_input','boosting','boost_punch']);
  chart('boostFuel',r.samples,['boost_fuel_fraction','boost_refilling','boost_input']);
  chart('handbrake',r.samples,['handbrake_input','handbrake_sliding','rear_grip_scale']);
  chart('curveSteer',r.model_curves,['steering_limit_deg'],'speed_kph');
  chart('curveAccel',r.model_curves,['accel_target_mps2','brake_target_mps2'],'speed_kph');
  chart('curveTorque',r.model_curves,['torque_model_nm'],'normalized_rpm');
  const m={...r};delete m.samples;delete m.model_curves;
  document.querySelector('#meta').textContent=JSON.stringify(m,null,2);
}
function download(){location.href=encodeURIComponent(data.runs[selected].name)+'.csv'}selector.onchange=render;window.onresize=render;render();</script>'''
    path=directory/'report.html'
    path.write_text(template.replace('PAYLOAD',payload),encoding='utf-8')
    return path

def model_curves(tune):
    return [{'speed_kph':float(v),'steering_limit_deg':math.degrees(tune.steering_limit(v)),
             'accel_target_mps2':tune.acceleration_envelope(v),'brake_target_mps2':-tune.brake_decel_mps2,
             'normalized_rpm':v/120,'torque_model_nm':tune.peak_torque_nm*(1 if v/120<=.8 else 1-1.5*(v/120-.8))}
            for v in range(121)]
