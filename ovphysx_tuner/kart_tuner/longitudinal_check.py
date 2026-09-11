"""Measured high-end acceleration/braking response and held-pedal direction changes."""
from dataclasses import replace
import json
from .acceleration_check import crossing
from .backend import Backend
from .experiments import run_trial
from .model import Stats
from .scene import DEFAULT_SCENE
from .telemetry import new_run, make_report


def compare(stats=Stats(),scene=DEFAULT_SCENE):
    directory=new_run('longitudinal_comparison')
    results=[]
    with Backend() as backend:
        for stat,scenario in (('acceleration','launch'),('braking','brake')):
            for value in (.5,.75,1.):
                profile=replace(stats,**{stat:value})
                result=run_trial(backend,directory,f'{stat}_{value:g}',profile,scene,scenario=scenario,duration=10)
                result['comparison']={'stat':stat,'value':value,
                    'zero_to_40_s':crossing(result['samples'],40),
                    'zero_to_69_s':crossing(result['samples'],result['targets']['top_speed_kph']-1),
                    'braking_distance_m':result['summary']['braking_distance_m'],
                    'braking_time_s':result['summary']['braking_time_s']}
                results.append(result)
        for name,profile in (('reverse_midpoint',stats),('reverse_extreme',replace(stats,acceleration=1,braking=1))):
            results.append(run_trial(backend,directory,name,profile,scene,scenario='reverse',duration=14))
    make_report(directory,results)
    path=make_comparison(directory,results)
    (directory/'comparison.json').write_text(json.dumps([{k:v for k,v in r.items() if k!='samples'} for r in results],indent=2))
    print('REPORT',path,flush=True)
    return directory,results


def make_comparison(directory,results):
    data=json.dumps(results,allow_nan=False).replace('</','<\\/')
    page='''<!doctype html><html lang="en"><meta charset="utf-8"><title>PACK | Acceleration, braking and reverse</title>
<style>*{box-sizing:border-box}body{margin:28px auto;padding:0 28px;max-width:1400px;background:#0c111b;color:#e2e9f5;font:15px system-ui}h1{font-size:30px;margin:8px 0}h2{font-size:18px;margin:0 0 12px}.tag,a{color:#5ae2d0}p{color:#aebdd2;line-height:1.6}.grid{display:grid;grid-template-columns:1fr 1fr;gap:18px}.card{background:#141d2c;border-radius:10px;padding:20px;min-width:0}.wide{grid-column:1/-1}canvas{width:100%;height:240px;display:block}table{border-collapse:collapse;width:100%;font-size:13px;margin-bottom:16px}th,td{padding:8px;text-align:left;border-bottom:1px solid #29374b}.legend{font-size:13px}#cursor{min-height:25px}select{color:#e2e9f5;background:#27374e;padding:8px;border:0;border-radius:5px}@media(max-width:850px){.grid{grid-template-columns:1fr}}</style>
<div class="tag">PACK / MEASURED OVPHYSX TELEMETRY</div><h1>Stronger acceleration, stronger brakes, natural reverse</h1>
<p id="settings"></p><p class="legend"><span style="color:#b6a2ff">● Slider 0.50</span> &nbsp; <span style="color:#ffbd69">● Slider 0.75</span> &nbsp; <span style="color:#5ae2d0">● Slider 1.00</span></p>
<div class="grid"><div class="card"><h2>Full-throttle launch · km/h versus seconds</h2><div id="launchTable"></div><canvas id="launch"></canvas></div>
<div class="card"><h2>Braking from 60 km/h · km/h versus metres</h2><div id="brakeTable"></div><canvas id="braking"></canvas></div>
<div class="card wide"><h2>Hold S: brake → reverse. Hold W: brake → forward.</h2><select id="reverseRun"><option value="reverse_midpoint">Midpoint acceleration / braking</option><option value="reverse_extreme">Maximum acceleration / braking</option></select>
<p class="legend">W held from 0–3 s; S held from 3–8 s; W held from 8 s onward. Negative speed means reverse. Dotted lines mark commanded gear changes.</p><canvas id="reverse"></canvas><p id="reverseMetrics"></p></div></div>
<p id="cursor">Hover a chart to inspect measured values.</p><p><a href="report.html">Complete traces, inputs, applied brakes, assists and CSV downloads</a> · <a href="comparison.json">Settings and measurements</a></p>
<script>const runs=PAYLOAD,colors=['#b6a2ff','#ffbd69','#5ae2d0'];
const launch=runs.filter(r=>r.comparison?.stat==='acceleration'),braking=runs.filter(r=>r.comparison?.stat==='braking');
const fixed=runs[0];document.getElementById('settings').textContent=`${fixed.stats.engine_cc} cc · ${fixed.targets.top_speed_kph.toFixed(0)} km/h target · grip ${fixed.stats.grip.toFixed(2)} · assists ${fixed.stats.assists.toFixed(2)}. Each comparison changes one slider, starting from a fresh scene. Braking measurements use a brake-only experiment so the kart stays stopped.`;
const table=(head,rows)=>'<table><tr>'+head.map(h=>'<th>'+h+'</th>').join('')+'</tr>'+rows.map(r=>'<tr>'+r.map(v=>'<td>'+v+'</td>').join('')+'</tr>').join('')+'</table>',fmt=(v,u='')=>v==null?'Not reached':v.toFixed(2)+u;
document.getElementById('launchTable').innerHTML=table(['Slider','0–40 km/h','Near top'],launch.map(r=>[fmt(r.comparison.value),fmt(r.comparison.zero_to_40_s,' s'),fmt(r.comparison.zero_to_69_s,' s')]));
document.getElementById('brakeTable').innerHTML=table(['Slider','60–1 km/h','Time'],braking.map(r=>[fmt(r.comparison.value),fmt(r.comparison.braking_distance_m,' m'),fmt(r.comparison.braking_time_s,' s')]));
function plot(id,series,xmax,ymin,ymax,markers=[]){const c=document.getElementById(id),d=devicePixelRatio||1,w=c.clientWidth,h=240;c.width=w*d;c.height=h*d;const ctx=c.getContext('2d');ctx.scale(d,d);const L=42,R=15,T=15,B=28,x=v=>L+v/xmax*(w-L-R),y=v=>T+(ymax-v)/(ymax-ymin)*(h-T-B);ctx.font='11px system-ui';for(let n=0;n<=4;n++){let v=ymin+(ymax-ymin)*n/4;ctx.strokeStyle='#2a384c';ctx.beginPath();ctx.moveTo(L,y(v));ctx.lineTo(w-R,y(v));ctx.stroke();ctx.fillStyle='#a9b8ce';ctx.fillText(v.toFixed(0),5,y(v)+4);ctx.fillText((xmax*n/4).toFixed(1),x(xmax*n/4)-7,h-6)}ctx.save();ctx.beginPath();ctx.rect(L,T,w-L-R,h-T-B);ctx.clip();markers.forEach(m=>{ctx.setLineDash([4,4]);ctx.strokeStyle='#ffbd69';ctx.beginPath();ctx.moveTo(x(m),T);ctx.lineTo(x(m),h-B);ctx.stroke()});ctx.setLineDash([]);series.forEach((s,i)=>{ctx.strokeStyle=colors[i%colors.length];ctx.lineWidth=2;ctx.beginPath();s.rows.forEach((p,j)=>j?ctx.lineTo(x(p[0]),y(p[1])):ctx.moveTo(x(p[0]),y(p[1])));ctx.stroke()});ctx.restore();c.onmousemove=e=>{const v=Math.max(0,Math.min(xmax,(e.offsetX-L)/(w-L-R)*xmax));document.getElementById('cursor').textContent=series.map(s=>{const r=s.rows.reduce((a,b)=>Math.abs(a[0]-v)<Math.abs(b[0]-v)?a:b);return s.name+': '+r[1].toFixed(2)+' km/h at '+r[0].toFixed(2)+(id==='braking'?' m':' s')}).join(' · ')}}
function brakeRows(run){const start=run.samples.findIndex(p=>p.brake>.1),rows=[];if(start<0)return rows;let distance=0;for(let i=start;i<run.samples.length;i++){const p=run.samples[i];if(i>start)distance+=Math.hypot(p.x_m-run.samples[i-1].x_m,p.z_m-run.samples[i-1].z_m);rows.push([distance,p.speed_kph]);if(p.speed_kph<1)break}return rows}
function render(){plot('launch',launch.map(r=>({name:'Acceleration '+r.comparison.value,rows:r.samples.map(p=>[p.time_s,p.speed_kph])})),5,0,fixed.targets.top_speed_kph+5);const b=braking.map(r=>({name:'Braking '+r.comparison.value,rows:brakeRows(r)})).filter(s=>s.rows.length);plot('braking',b,Math.ceil(Math.max(5,...b.map(s=>s.rows.at(-1)[0]))/5)*5,0,65);const r=runs.find(r=>r.name===document.getElementById('reverseRun').value),changes=r.samples.filter(p=>p.direction_changed);plot('reverse',[{name:r.name,rows:r.samples.map(p=>[p.time_s,p.signed_speed_kph])}],14,-25,r.targets.top_speed_kph+5,changes.map(p=>p.time_s));document.getElementById('reverseMetrics').textContent='Measured reverse peak: '+Math.abs(r.summary.min_signed_speed_kph).toFixed(2)+' km/h · Gear changes: '+changes.map(p=>(p.drive_direction<0?'R':'D')+' at '+p.time_s.toFixed(2)+' s').join(', ')+' · No pedal release needed.'}
document.getElementById('reverseRun').onchange=render;window.onresize=render;render();</script></html>'''
    path=directory/'comparison.html';path.write_text(page.replace('PAYLOAD',data),encoding='utf-8')
    return path
