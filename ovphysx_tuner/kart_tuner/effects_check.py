"""Focused boost/handbrake comparison with optional historical native recordings."""
import json
from pathlib import Path
from .backend import Backend
from .experiments import run_trial
from .model import Stats
from .scene import DEFAULT_SCENE
from .telemetry import new_run, make_report


def metrics(result):
    rows=result['samples']
    start=min(rows,key=lambda r:abs(r['time_s']-4))
    early=min(rows,key=lambda r:abs(r['time_s']-4.3))
    active=[r for r in rows if 4<=r['time_s']<4.85]
    recovery=None
    for i,r in enumerate(rows):
        if r['time_s']<4.85:continue
        window=rows[i:i+36]
        if len(window)==36 and all(abs(p['slip_deg'])<3 for p in window):
            recovery=r['time_s']-4.85
            break
    return {'peak_speed_kph':result['summary']['max_speed_kph'],
            'speed_gain_first_0_3s_kph':early['speed_kph']-start['speed_kph'],
            'peak_slip_deg':max(abs(r['slip_deg']) for r in rows if 4<=r['time_s']<6.5),
            'minimum_speed_while_held_kph':min(r['speed_kph'] for r in active),
            'recovery_after_release_s':recovery,'minimum_upright':result['summary']['min_upright']}


def make_comparison(directory,results):
    for r in results:r['effects_metrics']=metrics(r)
    make_report(directory,results)
    (directory/'comparison.json').write_text(json.dumps([{k:v for k,v in r.items() if k!='samples'} for r in results],indent=2))
    payload=json.dumps(results,allow_nan=False).replace('</','<\\/')
    page='''<!doctype html><html lang="en"><meta charset="utf-8"><title>PACK | Boost and handbrake</title>
<style>*{box-sizing:border-box}body{margin:30px auto;max-width:1400px;padding:0 30px;background:#0c111b;color:#e2e9f5;font:15px system-ui}h1{font-size:32px;margin:8px 0}p{color:#a5b6cc;line-height:1.6}.tag,a{color:#5ae2d0}select{background:#24344b;color:#e2e9f5;border:0;border-radius:6px;padding:10px}.stats{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;margin:20px 0}.stat,.plot{background:#141d2c;border-radius:10px;padding:20px}.stat small{display:block;color:#a5b6cc}.value{font-size:30px;color:#5ae2d0;margin:8px 0}.grid{display:grid;grid-template-columns:1fr 1fr;gap:18px}.plot h2{font-size:17px;margin:0 0 12px}canvas{width:100%;height:280px;display:block}#cursor{min-height:25px}@media(max-width:850px){.stats,.grid{grid-template-columns:1fr}}</style>
<div class="tag">PACK / MEASURED OVPHYSX TELEMETRY</div><h1>A harder boost hit. A proper handbrake slide.</h1>
<p>100 cc, 70 km/h cruising target. Current boost trials hold Shift from 4–7 s so boost can run to exhaustion. Historical recordings may use the earlier tap-to-boost control. The handbrake test holds Ctrl and 75% steering from 4–4.85 s, then releases both while holding forward.</p>
<select id="profile"><option value="midpoint">Midpoint stats</option><option value="maximum">Maximum acceleration, braking, grip and boost</option></select>
<p><span style="color:#ffbd69">● Before</span> &nbsp; <span style="color:#5ae2d0">● After</span></p>
<div class="stats"><div class="stat"><small>Measured boost peak</small><div class="value" id="peak"></div><small id="peakBefore"></small></div><div class="stat"><small>Speed gained in the first 0.3 s</small><div class="value" id="kick"></div><small id="kickBefore"></small></div><div class="stat"><small>Measured handbrake slide angle</small><div class="value" id="slide"></div><small id="slideBefore"></small></div></div>
<div class="grid"><div class="plot"><h2>Boost speed · km/h</h2><canvas id="boost"></canvas></div><div class="plot"><h2>Handbrake chassis slip · degrees</h2><canvas id="handbrake"></canvas></div><div class="plot"><h2>Handbrake speed loss and recovery · km/h</h2><canvas id="brakeSpeed"></canvas></div><div class="plot"><h2>Handbrake yaw rate · degrees/s</h2><canvas id="yaw"></canvas></div></div>
<p id="recovery"></p><p id="cursor">Hover a chart for native measurements. Time axes show seconds after the button press.</p><p><a href="report.html">Complete traces, applied forces, rear stiffness and CSV downloads</a> · <a href="comparison.json">Measurements and settings</a></p>
<script>const runs=PAYLOAD,colors=['#ffbd69','#5ae2d0'];
function pick(kind,version){return runs.find(r=>r.name===version+'_'+kind+'_'+document.getElementById('profile').value)}
function chart(id,series,key,lo,hi){const c=document.getElementById(id),d=devicePixelRatio||1,w=c.clientWidth,h=280;c.width=w*d;c.height=h*d;const ctx=c.getContext('2d');ctx.scale(d,d);const L=43,R=12,T=15,B=30,x=v=>L+v/4*(w-L-R),y=v=>T+(hi-v)/(hi-lo)*(h-T-B);ctx.font='11px system-ui';for(let n=0;n<=4;n++){let v=lo+(hi-lo)*n/4;ctx.strokeStyle='#2c394e';ctx.beginPath();ctx.moveTo(L,y(v));ctx.lineTo(w-R,y(v));ctx.stroke();ctx.fillStyle='#a5b6cc';ctx.fillText(v.toFixed(0),4,y(v)+4);ctx.fillText(n.toFixed(0),x(n)-4,h-8)}ctx.save();ctx.beginPath();ctx.rect(L,T,w-L-R,h-T-B);ctx.clip();series.forEach((r,i)=>{if(!r)return;const samples=r.samples.filter(p=>p.time_s>=4&&p.time_s<=8);ctx.strokeStyle=colors[i];ctx.lineWidth=2.4;ctx.beginPath();samples.forEach((p,j)=>{const v=key==='yaw_rad_s'?p[key]*180/Math.PI:Math.abs(p[key]);if(j)ctx.lineTo(x(p.time_s-4),y(v));else ctx.moveTo(x(p.time_s-4),y(v))});ctx.stroke()});ctx.restore();c.onmousemove=e=>{const t=4+Math.max(0,Math.min(4,(e.offsetX-L)/(w-L-R)*4));document.getElementById('cursor').textContent=(t-4).toFixed(2)+' s after press · '+series.filter(Boolean).map(r=>{const p=r.samples.reduce((a,b)=>Math.abs(a.time_s-t)<Math.abs(b.time_s-t)?a:b);return (r.name.startsWith('before')?'Before: ':'After: ')+(key==='yaw_rad_s'?p[key]*180/Math.PI:Math.abs(p[key])).toFixed(2)}).join(' · ')}}
function render(){const b=[pick('boost','before'),pick('boost','after')],h=[pick('handbrake','before'),pick('handbrake','after')];if(!b[1]||!h[1])return;const boost=b[1].effects_metrics,hand=h[1].effects_metrics;document.getElementById('peak').textContent=boost.peak_speed_kph.toFixed(1)+' km/h';document.getElementById('kick').textContent='+'+boost.speed_gain_first_0_3s_kph.toFixed(1)+' km/h';document.getElementById('slide').textContent=hand.peak_slip_deg.toFixed(1)+'°';document.getElementById('peakBefore').textContent=b[0]?'Previously '+b[0].effects_metrics.peak_speed_kph.toFixed(1)+' km/h':'No historical recording supplied';document.getElementById('kickBefore').textContent=b[0]?'Previously +'+b[0].effects_metrics.speed_gain_first_0_3s_kph.toFixed(1)+' km/h':'';document.getElementById('slideBefore').textContent=h[0]?'Previously '+h[0].effects_metrics.peak_slip_deg.toFixed(1)+'°':'';chart('boost',b,'speed_kph',60,125);chart('handbrake',h,'slip_deg',0,65);chart('brakeSpeed',h,'speed_kph',0,80);chart('yaw',h,'yaw_rad_s',-20,140);document.getElementById('recovery').textContent='After releasing Ctrl: slip settles below 3° in '+(hand.recovery_after_release_s==null?'not reached':hand.recovery_after_release_s.toFixed(2)+' s')+'. The kart stays upright (minimum up alignment '+hand.minimum_upright.toFixed(3)+').'}document.getElementById('profile').onchange=render;window.onresize=render;render();</script></html>'''
    path=directory/'comparison.html';path.write_text(page.replace('PAYLOAD',payload),encoding='utf-8')
    return path


def compare(scene=DEFAULT_SCENE,before=None):
    directory=new_run('boost_handbrake_comparison')
    results=[]
    if before:
        for name in ('boost_midpoint','handbrake_midpoint','boost_maximum','handbrake_maximum'):
            path=Path(before)/f'{name}.json'
            r=json.loads(path.read_text());r['name']='before_'+name
            # Keep the source CSV byte-for-byte alongside the comparison.
            (directory/(r['name']+'.csv')).write_bytes(path.with_suffix('.csv').read_bytes())
            results.append(r)
    with Backend() as backend:
        for label,stats in (('midpoint',Stats()),('maximum',Stats(acceleration=1,braking=1,grip=1,boost=1))):
            for scenario in ('boost','handbrake'):
                results.append(run_trial(backend,directory,f'after_{scenario}_{label}',stats,scene,scenario=scenario,duration=12))
    path=make_comparison(directory,results)
    print('REPORT',path,flush=True)
    return directory,results
