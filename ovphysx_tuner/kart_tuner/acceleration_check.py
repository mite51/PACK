"""Compare full-throttle launches at normalized acceleration 0, .5 and 1."""
from dataclasses import replace
import json
from pathlib import Path
from statistics import mean
from .backend import Backend
from .experiments import run_trial
from .model import Stats,map_stats
from .scene import DEFAULT_SCENE
from .telemetry import new_run,make_report

def crossing(rows,speed):
    # Time is measured from throttle application; samples are end-of-step.
    previous_time=0.;previous_speed=0.
    for row in rows:
        if row['speed_kph']>=speed:
            fraction=(speed-previous_speed)/max(1e-12,row['speed_kph']-previous_speed)
            return previous_time+fraction*(row['time_s']-previous_time)
        previous_time,previous_speed=row['time_s'],row['speed_kph']
    return None

def compare(stats=Stats(),scene=DEFAULT_SCENE):
    directory=new_run('acceleration_comparison')
    results=[]
    with Backend() as backend:
        for value in (0.,.5,1.):
            result=run_trial(backend,directory,f'acceleration_{value:.2f}',replace(stats,acceleration=value),scene,duration=12,scenario='launch')
            rows=result['samples'];target=result['targets']['top_speed_kph']
            result['comparison']={'acceleration':value,'engine_peak_torque_nm':result['targets']['peak_torque_nm'],
                'zero_to_40_s':crossing(rows,40),'zero_to_60_s':crossing(rows,60),
                'zero_to_95pct_top_s':crossing(rows,target*.95),'zero_to_near_top_s':crossing(rows,target-1),
                'near_top_threshold_kph':target-1,'steady_speed_kph':mean(r['speed_kph'] for r in rows[-120:])}
            results.append(result)
    summary=[r['comparison'] for r in results]
    (directory/'comparison.json').write_text(json.dumps(summary,indent=2))
    make_report(directory,results)
    path=comparison_report(directory,results)
    print('COMPARISON',json.dumps(summary),flush=True)
    print('REPORT',path,flush=True)
    return directory,results

def comparison_report(directory,results):
    target=results[0]['targets']['top_speed_kph']
    series=[{'value':r['stats']['acceleration'],'summary':r['comparison'],
             'samples':[[p['time_s'],p['speed_kph'],p['long_accel_mps2']] for p in r['samples']]} for r in results]
    data=json.dumps(series,allow_nan=False).replace('</','<\\/')
    cells=[]
    for item in series:
        s=item['summary']
        fields=['engine_peak_torque_nm','zero_to_40_s','zero_to_60_s','zero_to_near_top_s','steady_speed_kph']
        values=''.join('<td>'+('not reached' if s[k] is None else f'{s[k]:.2f}')+'</td>' for k in fields)
        cells.append(f'<tr><th>{item["value"]:.2f}</th>{values}</tr>')
    content='''<!doctype html><html><meta charset="utf-8"><title>Kart acceleration comparison</title>
<style>body{margin:32px;background:#0c111b;color:#e2e9f5;font:16px system-ui;max-width:1400px}h1{font-size:30px;margin-bottom:6px}p{color:#a4b6cc}table{width:100%;border-collapse:collapse;background:#141d2c;border-radius:8px}td,th{text-align:left;padding:14px;border-bottom:1px solid #28374b}canvas{width:100%;height:320px;background:#141d2c;border-radius:10px;display:block}#cursor{height:22px;color:#5ee3d0}a{color:#5ee3d0}.legend{display:flex;gap:32px;margin:22px 0 10px}.tag{font-size:13px;letter-spacing:2px;color:#5ee3d0}</style>
<div class="tag">PACK / MEASURED VEHICLE TELEMETRY</div>
<h1>Acceleration 0.00 vs 0.50 vs 1.00</h1>
<p>Same TARGET km/h target, same kart and test surface. Full throttle, no steering or boost. Fresh reset and one-second settle before every run.</p>
<table><tr><th>Acceleration</th><th>Engine torque (Nm)</th><th>0–40 km/h (s)</th><th>0–60 km/h (s)</th><th>0–NEAR km/h (s)</th><th>Steady km/h</th></tr>ROWS</table>
<div class="legend"><span style="color:#ffbd69">● 0.00 acceleration</span><span style="color:#b6a2ff">● 0.50 acceleration</span><span style="color:#5ee3d4">● 1.00 acceleration</span></div>
<p>Measured speed / simulation seconds</p><canvas id="speed"></canvas>
<p>Measured forward acceleration / simulation seconds</p><canvas id="accel"></canvas>
<p id="cursor">Hover either chart for measured values.</p>
<p>Near-top timing uses NEAR km/h because the governor settles slightly below TARGET km/h. This avoids reporting a missing 70 km/h crossing as “no acceleration.”</p>
<p><a href="report.html">Full traces and CSV downloads</a> · <a href="comparison.json">Machine-readable comparison</a></p>
<script>const series=DATA;const colors=['#ffbd69','#b6a2ff','#5ee3d4'];
function plot(id,column,lo,hi){const c=document.getElementById(id),scale=devicePixelRatio||1;c.width=c.clientWidth*scale;c.height=320*scale;const x=c.getContext('2d');x.scale(scale,scale);const w=c.clientWidth,h=320,L=55,T=20,R=22,B=36;const px=t=>L+t/12*(w-L-R),py=v=>T+(hi-v)/(hi-lo)*(h-T-B);x.font='13px system-ui';for(let i=0;i<=6;i++){let t=i*2;x.strokeStyle='#2a374b';x.beginPath();x.moveTo(px(t),T);x.lineTo(px(t),h-B);x.stroke();x.fillStyle='#9bacc2';x.fillText(t.toFixed(0),px(t)-4,h-10)}for(let i=0;i<=4;i++){let v=lo+(hi-lo)*i/4;x.strokeStyle='#2a374b';x.beginPath();x.moveTo(L,py(v));x.lineTo(w-R,py(v));x.stroke();x.fillStyle='#9bacc2';x.fillText(v.toFixed(1),7,py(v)+4)}series.forEach((s,i)=>{x.strokeStyle=colors[i];x.lineWidth=2.5;x.beginPath();s.samples.forEach((r,j)=>{if(j===0)x.moveTo(px(r[0]),py(r[column]));else x.lineTo(px(r[0]),py(r[column]))});x.stroke()});c.onmousemove=e=>{let t=Math.max(0,Math.min(12,(e.offsetX-L)/(w-L-R)*12));let row=series.map(s=>s.samples[Math.max(0,Math.min(s.samples.length-1,Math.round(t*120)-1))]);document.getElementById('cursor').textContent=t.toFixed(2)+'s · '+series.map((s,i)=>s.value.toFixed(2)+': '+row[i][column].toFixed(2)+(column===1?' km/h':' m/s²')).join(' · ')}}
function render(){const peak=Math.max(16,...series.flatMap(s=>s.samples.map(r=>r[2])));plot('speed',1,0,TARGET+5);plot('accel',2,-4,Math.ceil(peak/5)*5)}window.onresize=render;render();</script></html>'''
    content=content.replace('TARGET',f'{target:g}').replace('NEAR',f'{target-1:g}').replace('ROWS',''.join(cells)).replace('DATA',data)
    path=Path(directory)/'comparison.html';path.write_text(content,encoding='utf-8')
    return path
