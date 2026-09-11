"""Full-throttle path following on the original oval, through normal driver inputs.

The known export has 56 m straights, 20 m centerline radius and 10 m road width.
The driver only chooses steering: throttle is always 1, brake/drift/boost are 0.
"""
from dataclasses import replace
import html
import json
import math
from pathlib import Path
import numpy as np
from .backend import Backend
from .controller import Controller, Input, clamp
from .experiments import DT
from .model import Stats, map_stats
from .scene import DEFAULT_SCENE, make_layer
from .telemetry import new_run, metadata, save_trace, make_report

STRAIGHT = 56.
RADIUS = 20.
ARC = math.pi * RADIUS
LENGTH = 2 * (STRAIGHT + ARC)


def point_at(distance):
    s = distance % LENGTH
    if s < STRAIGHT:
        return np.array([-28 + s, 20.])
    s -= STRAIGHT
    if s < ARC:
        a = s / RADIUS
        return np.array([28 + RADIUS * math.sin(a), RADIUS * math.cos(a)])
    s -= ARC
    if s < STRAIGHT:
        return np.array([28 - s, -20.])
    a = (s - STRAIGHT) / RADIUS
    return np.array([-28 - RADIUS * math.sin(a), -RADIUS * math.cos(a)])


def project(x, z):
    """Closest centerline location and absolute cross-track error."""
    right = clamp(math.atan2(x - 28, z), 0, math.pi)
    # Points to the left of a semicircle can project to either endpoint.
    if x < 28:
        right = 0 if z >= 0 else math.pi
    left = clamp(math.atan2(-x - 28, -z), 0, math.pi)
    if x > -28:
        left = 0 if z <= 0 else math.pi
    candidates = [clamp(x + 28, 0, STRAIGHT), STRAIGHT + right * RADIUS,
                  STRAIGHT + ARC + clamp(28 - x, 0, STRAIGHT),
                  2 * STRAIGHT + ARC + left * RADIUS]
    distances = [(s % LENGTH, float(np.linalg.norm(point_at(s) - [x, z]))) for s in candidates]
    return min(distances, key=lambda item: item[1])


def run_oval(backend, directory, stats=Stats(grip=1, acceleration=1), scene=DEFAULT_SCENE,
             name='max_grip', laps=2, duration=60):
    tune = map_stats(stats)
    state = backend.load(make_layer(scene, directory / f'{name}.usda', tune))
    for _ in range(120):
        state = backend.step(DT)
    controller = Controller(stats)
    previous, _ = project(state.position[0], state.position[2])
    progress = 0.
    rows = []
    for i in range(round(duration / DT)):
        s, _ = project(state.position[0], state.position[2])
        target = point_at(s + 7 + state.speed_kph / 3.6 * .12)
        offset = target - state.position[[0, 2]]
        delta = math.atan2(2 * tune.wheelbase_m * np.dot(offset, state.right[[0, 2]]),
                           np.dot(offset, offset))
        steer = clamp(delta / tune.steering_limit(state.speed_kph), -1, 1)
        state, row = controller.update(backend, state, Input(throttle=1, steer=steer), DT)
        s, error = project(state.position[0], state.position[2])
        progress += (s - previous + LENGTH / 2) % LENGTH - LENGTH / 2
        previous = s
        corner = STRAIGHT < s < STRAIGHT + ARC or 2 * STRAIGHT + ARC < s < LENGTH
        rows.append({'time_s': (i + 1) * DT, **row, 'centerline_error_m': error,
                     'lap_progress': progress / LENGTH, 'in_corner': int(corner)})
        if progress >= laps * LENGTH or error > 3.4 or state.upright < .8:
            break
    corners = [r for r in rows if r['in_corner'] and r['lap_progress'] > 1]
    metrics = {
        'completed_laps': progress / LENGTH,
        'max_centerline_error_m': max(r['centerline_error_m'] for r in rows),
        'corner_min_kph_lap2': min((r['speed_kph'] for r in corners), default=None),
        'corner_mean_kph_lap2': float(np.mean([r['speed_kph'] for r in corners])) if corners else None,
        'full_throttle_fraction': sum(r['throttle_input'] == 1 for r in rows) / len(rows),
        'brake_frames': sum(r['brake'] > 0 for r in rows),
        'passed': bool(progress >= laps * LENGTH and corners and
                       min(r['speed_kph'] for r in corners) >= .95 * tune.top_speed_kph and
                       all(r['centerline_error_m'] < 3.4 and r['upright'] > .95 for r in rows)),
    }
    meta = metadata(stats, tune, scene, DT)
    meta.update(name=name, arena=False, baseline=False, oval=metrics,
                driver='Pure pursuit, lookahead 7 m + speed_mps * 0.12 s; full throttle; no brakes, drift or boost.',
                road='Known PACK oval: centers (+/-28, 0), radius 20 m, width 10 m. Stop at 3.4 m centerline error before barrier proximity.')
    result = save_trace(directory, name, rows, meta)
    print(name, json.dumps({'oval': metrics, 'summary': result['summary']}), flush=True)
    return result


def make_oval_report(directory, results):
    """Compact path/speed comparison, backed by the complete native traces."""
    payload=json.dumps(results,allow_nan=False).replace('</','<\\/')
    title='100 cc / full-throttle oval' if all(r['stats']['engine_cc']==100 for r in results) else 'Full-throttle oval'
    template='''<!doctype html><html lang="en"><meta charset="utf-8"><title>PACK | Oval grip check</title>
<style>*{box-sizing:border-box}body{background:#0c111b;color:#e2e9f5;font:15px system-ui;margin:0;padding:30px;max-width:1400px;margin:auto}h1{font-size:30px;margin:4px 0 12px}p{color:#aebcd0;line-height:1.6}.eyebrow{color:#5ae2d0;letter-spacing:2px;font-size:12px}.cards{display:flex;gap:14px;flex-wrap:wrap}.card{background:#141d2c;border:1px solid #29364a;border-top:3px solid var(--color);border-radius:9px;padding:16px;flex:1;min-width:250px}.card h3{margin:0 0 10px;font-size:17px}.big{font-size:27px;color:var(--color)}.metric{display:flex;justify-content:space-between;gap:10px;padding:5px 0}.muted{font-size:12px;color:#9baac0}.plots{display:grid;grid-template-columns:1.15fr 1fr;gap:18px;margin-top:18px}.plot{background:#141d2c;border-radius:10px;padding:18px;min-width:0}.plot h3{font-size:16px;margin:0 0 12px}canvas{width:100%;height:330px;display:block}svg{width:100%;height:330px}a{color:#5ae2d0}label{margin-right:20px;cursor:pointer}input{accent-color:#5ae2d0}#cursor{min-height:25px}details{background:#141d2c;border-radius:9px;padding:16px}pre{overflow:auto;font-size:12px}@media(max-width:850px){.plots{grid-template-columns:1fr}}</style>
<div class="eyebrow">PACK / MEASURED OVPHYSX TELEMETRY</div><h1>TITLE</h1>
<p>Original oval collision scene. The automatic driver holds full throttle and adjusts only steering.
No braking, drift or boosts. Each trial starts from rest with a freshly loaded kart.</p>
<div class="cards" id="cards"></div><p id="legend"></p><div class="plots">
<div class="plot"><h3>Driven path on the actual oval · metres</h3><svg id="track" viewBox="-56 -31 112 62"></svg><div class="muted">Orange crosses mark stopped failures. Two laps overlap on successful runs.</div></div>
<div class="plot"><h3>Measured speed · km/h versus lap progress</h3><canvas id="speed"></canvas><div class="muted">Shaded areas: corners. Speed governor still applies at full throttle.</div></div></div>
<p id="cursor">Move across the speed chart to inspect measurements.</p>
<p>Pass: two complete laps; second-lap corner speed at least 95% of the configured top speed; centerline error below 3.4 m; upright value above 0.95. The error boundary keeps the kart inside the 10 m road with clearance for its body.</p>
<p><a href="report.html">Open complete telemetry and CSV downloads</a></p>
<details><summary>Settings, measurements and method</summary><pre id="meta"></pre></details>
<script>const runs=PAYLOAD, colors=['#ffbd69','#b6a2ff','#5ae2d0','#77b9ff'];
const enabled=runs.map(()=>true),esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
document.getElementById('cards').innerHTML=runs.map((r,i)=>{const m=r.oval;return `<div class="card" style="--color:${colors[i%colors.length]}"><h3>${esc(r.label||r.name)}</h3><div class="big">${m.passed?'PASS · 2 laps':'FAIL · ran wide'}</div><p class="muted">Grip ${r.stats.grip.toFixed(2)} · acceleration ${r.stats.acceleration.toFixed(2)} · assists ${r.stats.assists.toFixed(2)}</p><div class="metric"><span>Mean corner speed, lap 2</span><b>${m.corner_mean_kph_lap2==null?'Not reached':m.corner_mean_kph_lap2.toFixed(2)+' km/h'}</b></div><div class="metric"><span>Minimum corner speed, lap 2</span><b>${m.corner_min_kph_lap2==null?'Not reached':m.corner_min_kph_lap2.toFixed(2)+' km/h'}</b></div><div class="metric"><span>Maximum centerline error</span><b>${m.max_centerline_error_m.toFixed(2)} m</b></div><div class="metric"><span>Maximum chassis slip</span><b>${r.summary.max_abs_slip_deg.toFixed(2)}°</b></div><div class="metric"><span>Full throttle / brake frames</span><b>${(100*m.full_throttle_fraction).toFixed(0)}% / ${m.brake_frames}</b></div></div>`}).join('');
document.getElementById('legend').innerHTML=runs.map((r,i)=>`<label style="color:${colors[i%colors.length]}"><input type="checkbox" checked onchange="enabled[${i}]=this.checked;draw()">${esc(r.label||r.name)}</label>`).join('');
document.getElementById('meta').textContent=JSON.stringify(runs.map(({samples,...r})=>r),null,2);
const road='M -28 -20 L 28 -20 A 20 20 0 0 1 28 20 L -28 20 A 20 20 0 0 1 -28 -20';
function draw(){let paths=`<path d="${road}" fill="none" stroke="#374355" stroke-width="10"/><path d="${road}" fill="none" stroke="#6a778c" stroke-width=".15" stroke-dasharray="1 1"/><path d="M0 -15 L0 -25" stroke="#dce4ee" stroke-width=".4"/>`;
runs.forEach((r,i)=>{if(!enabled[i])return;const last=r.samples.at(-1),color=colors[i%colors.length];paths+=`<polyline points="${r.samples.filter((_,j)=>j%5===0).map(p=>p.x_m+','+(-p.z_m)).join(' ')}" fill="none" stroke="${color}" stroke-width=".42" opacity=".9"/>`;if(!r.oval.passed)paths+=`<path d="M${last.x_m-1} ${-last.z_m-1} l2 2 m-2 0 l2 -2" stroke="#ffbd69" stroke-width=".5"/>`});document.getElementById('track').innerHTML=paths;
const c=document.getElementById('speed'),d=devicePixelRatio||1,w=c.clientWidth,h=330;c.width=w*d;c.height=h*d;const ctx=c.getContext('2d');ctx.scale(d,d);const L=42,R=12,T=12,B=30,top=Math.ceil(Math.max(...runs.map(r=>r.targets.top_speed_kph+5))/10)*10;const x=v=>L+v/2*(w-L-R),y=v=>T+(1-v/top)*(h-T-B),length=112+40*Math.PI;
ctx.fillStyle='#1d2b3e';for(let lap=-1;lap<3;lap++)for(const [a,b] of [[28,28+20*Math.PI],[84+20*Math.PI,84+40*Math.PI]]){let lo=Math.max(0,lap+a/length),hi=Math.min(2,lap+b/length);if(hi>lo)ctx.fillRect(x(lo),T,x(hi)-x(lo),h-T-B)}
ctx.font='11px system-ui';for(let n=0;n<=4;n++){const v=n*top/4;ctx.strokeStyle='#334155';ctx.beginPath();ctx.moveTo(L,y(v));ctx.lineTo(w-R,y(v));ctx.stroke();ctx.fillStyle='#aebcd0';ctx.fillText(v.toFixed(0),7,y(v)+4);ctx.fillText((n/2).toFixed(1),x(n/2)-7,h-7)}
runs.forEach((r,i)=>{if(!enabled[i])return;ctx.strokeStyle=colors[i%colors.length];ctx.lineWidth=2;ctx.beginPath();r.samples.forEach((r,j)=>j?ctx.lineTo(x(r.lap_progress),y(r.speed_kph)):ctx.moveTo(x(r.lap_progress),y(r.speed_kph)));ctx.stroke()});
c.onmousemove=e=>{const lap=Math.max(0,Math.min(2,(e.offsetX-L)/(w-L-R)*2));document.getElementById('cursor').textContent='Lap '+lap.toFixed(3)+' · '+runs.flatMap((r,i)=>{if(!enabled[i])return[];if(lap>r.samples.at(-1).lap_progress)return[(r.label||r.name)+': run ended'];const s=r.samples.reduce((a,b)=>Math.abs(a.lap_progress-lap)<Math.abs(b.lap_progress-lap)?a:b);return[(r.label||r.name)+': '+s.speed_kph.toFixed(2)+' km/h, '+s.centerline_error_m.toFixed(2)+' m error']}).join(' · ')};}
window.onresize=draw;draw();</script></html>'''
    path=directory/'oval.html'
    path.write_text(template.replace('TITLE',html.escape(title)).replace('PAYLOAD',payload),encoding='utf-8')
    return path


def compare(stats=Stats(acceleration=1), scene=DEFAULT_SCENE, before=None):
    directory = new_run('oval_grip')
    results=[]
    if before:
        old=json.loads(Path(before).read_text())
        old['name']='previous_max_grip';old['label']='Previous maximum grip'
        results.append(save_trace(directory,old['name'],old['samples'],{k:v for k,v in old.items() if k not in ('samples','summary')}))
    with Backend() as backend:
        for grip in (.5,1.):
            result=run_oval(backend,directory,replace(stats,grip=grip),scene,name=f'grip_{grip:g}')
            result['label']='Current midpoint grip' if grip==.5 else 'New maximum grip'
            results.append(result)
    make_report(directory, results)
    make_oval_report(directory,results)
    (directory/'comparison.json').write_text(json.dumps([{k:v for k,v in r.items() if k!='samples'} for r in results],indent=2))
    print('REPORT', directory / 'oval.html', flush=True)
    return directory, results


if __name__ == '__main__':
    compare()
