"""A small native driving dashboard. Physics and UI use one thread, 120 Hz sim."""
from collections import deque
from dataclasses import asdict
import math
import os
from pathlib import Path
import time
import pygame as pg
from .backend import Backend
from .controller import Controller,Input
from .experiments import DT,SCENARIOS,maneuver
from .effects import DrivingEffects
from .model import Stats,map_stats
from .scene import ROOT,DEFAULT_SCENE,make_layer,track_polygons,track_details
from .telemetry import new_run,metadata,save_trace,make_report,model_curves

BG=(12,17,27); PANEL=(20,29,44); LINE=(40,55,74); TEXT=(226,233,245)
MUTED=(144,162,185); TEAL=(90,226,208); GOLD=(255,190,100); PURPLE=(178,160,255)

class Dashboard:
    def __init__(self,stats,scene,hidden=False):
        pg.init()
        self.screen=pg.display.set_mode((1440,920),pg.HIDDEN if hidden else 0)
        pg.display.set_caption('PACK | OvPhysX Kart Handling Lab')
        self.font=pg.font.SysFont('Segoe UI',17)
        self.small=pg.font.SysFont('Segoe UI',14)
        self.title=pg.font.SysFont('Segoe UI',26,bold=True)
        self.big=pg.font.SysFont('Segoe UI',48,bold=True)
        self.scene=Path(scene)
        self.stats=stats
        self.pending=asdict(stats)
        self.polygons=track_polygons(scene)
        self.details=track_details(scene)
        self.backend=Backend()
        self.arena=False
        self.baseline=False
        self.follow=False
        self.camera_mode='top'
        self.view3d=None
        self.paused=False
        self.auto=False
        self.scenario=0
        self.seed=0
        self.sliders={}
        self.buttons=[]
        self.dragging=None
        self.history=deque(maxlen=1200)
        self.trail=deque(maxlen=900)
        self.record=[]
        self.time=0.
        self.accumulator=0.
        self.slow_frames=0
        self.clock=pg.time.Clock()
        self.message='Sliders apply on release and reset the kart. C toggles top-down / 3D.'
        self.last_report=None
        self.active=True
        self.reset(save=False)

    def label(self,text,x,y,color=TEXT,font=None):
        self.screen.blit((font or self.font).render(str(text),True,color),(x,y))

    def reset(self,save=True):
        if save and self.record:
            self.save_record()
        self.directory=new_run('manual' if not self.auto else 'live_test')
        layer=make_layer(self.scene,self.directory/'vehicle.usda',map_stats(self.stats),self.arena,self.baseline)
        self.state=self.backend.load(layer)
        for _ in range(120): self.state=self.backend.step(DT)
        self.controller=Controller(self.stats,self.baseline)
        self.effects=DrivingEffects()
        self.history.clear();self.trail.clear();self.record=[]
        self.time=0.;self.accumulator=0.;self.phase={};self.last_row={}
        self.inputs=Input()

    def save_record(self):
        if not self.record: return
        name='manual' if not self.auto else SCENARIOS[self.scenario]
        meta=metadata(self.stats,map_stats(self.stats),self.scene,DT)
        meta.update(name=name,baseline=self.baseline,arena=self.arena,slow_frames=self.slow_frames)
        result=save_trace(self.directory,name,self.record,meta)
        self.last_report=make_report(self.directory,[result],model_curves(map_stats(self.stats)))
        self.message='Telemetry saved. O opens the interactive report.'

    def apply(self):
        candidate=Stats(**self.pending)
        if self.record: self.save_record()
        self.stats=candidate
        self.baseline=False
        self.reset(save=False)
        self.message=f'Applied acceleration {self.stats.acceleration:.2f} / braking {self.stats.braking:.2f} / grip {self.stats.grip:.2f}. Kart reset.'

    def set_slider(self,key,x):
        rect=self.sliders[key]
        self.pending[key]=round(max(0,min(1,(x-rect.x)/rect.w)),3)

    def toggle_camera(self):
        self.camera_mode='3d' if self.camera_mode=='top' else 'top'
        if self.camera_mode=='3d' and self.view3d is None:
            from .view3d import View3D
            self.view3d=View3D(self.scene)

    def action(self,name):
        if name=='apply': self.apply()
        elif name=='reset':
            if self.pending!=asdict(self.stats):self.apply()
            else:self.reset()
        elif name=='pause': self.paused=not self.paused;self.accumulator=0.
        elif name=='camera': self.toggle_camera()
        elif name=='arena':
            self.save_record();self.arena=not self.arena;self.auto=False;self.reset(save=False)
        elif name=='baseline':
            self.save_record();self.baseline=not self.baseline;self.reset(save=False)
        elif name=='test':
            self.save_record();self.auto=not self.auto
            if self.auto:self.arena=True
            self.reset(save=False);self.paused=False
        elif name=='next':
            self.save_record();self.scenario=(self.scenario+1)%len(SCENARIOS)
            if self.auto:self.reset(save=False);self.paused=False
        elif name=='random':
            self.seed+=1;self.pending=asdict(Stats.randomized(self.seed,self.pending['engine_cc']))
            self.message=f'Random stats staged (seed {self.seed}). Press Enter to apply.'
        elif name=='save':
            folder=ROOT/'profiles';folder.mkdir(exist_ok=True)
            Stats(**self.pending).save(folder/'last.json')
            self.message='Saved slider values to profiles/last.json.'
        elif name=='load':
            try:self.pending=asdict(Stats.load(ROOT/'profiles/last.json'));self.message='Profile loaded into sliders. Enter applies.'
            except (OSError,ValueError,TypeError) as exc:self.message='Profile load failed: '+str(exc)
        elif name=='report':
            self.save_record()
            if self.last_report:os.startfile(self.last_report)

    def button(self,label,rect,action,on=False):
        color=(38,74,79) if on else (32,45,65)
        pg.draw.rect(self.screen,color,rect,border_radius=6)
        self.label(label,rect.x+12,rect.y+8,TEAL if on else TEXT,self.small)
        self.buttons.append((rect,action))

    def events(self):
        key_actions={pg.K_RETURN:'apply',pg.K_r:'reset',pg.K_ESCAPE:'pause',pg.K_c:'camera',
                     pg.K_TAB:'arena',pg.K_b:'baseline',pg.K_F5:'test',pg.K_F6:'next',
                     pg.K_n:'random',pg.K_p:'save',pg.K_l:'load',pg.K_o:'report'}
        for event in pg.event.get():
            if event.type==pg.QUIT:self.active=False
            elif event.type==pg.WINDOWFOCUSLOST:
                self.inputs=Input();self.paused=True;self.accumulator=0.;self.dragging=None
            elif event.type==pg.KEYDOWN and event.key in key_actions:
                self.action(key_actions[event.key])
            elif event.type==pg.MOUSEBUTTONDOWN and event.button==1:
                for key,rect in self.sliders.items():
                    if rect.inflate(10,20).collidepoint(event.pos):
                        self.dragging=key
                        self.set_slider(key,event.pos[0])
                for rect,action in self.buttons:
                    if rect.collidepoint(event.pos):
                        if action.startswith('cc:'):
                            self.pending['engine_cc']=int(action[3:]);self.apply()
                        else:self.action(action)
            elif event.type==pg.MOUSEMOTION and self.dragging:
                self.set_slider(self.dragging,event.pos[0])
            elif event.type==pg.MOUSEBUTTONUP and event.button==1 and self.dragging:
                self.set_slider(self.dragging,event.pos[0])
                self.dragging=None
                if self.pending!=asdict(self.stats):self.apply()
        keys=pg.key.get_pressed()
        if not self.auto:
            self.inputs=Input(throttle=float(keys[pg.K_w] or keys[pg.K_UP]),brake=float(keys[pg.K_s] or keys[pg.K_DOWN]),
                steer=float(keys[pg.K_d] or keys[pg.K_RIGHT])-float(keys[pg.K_a] or keys[pg.K_LEFT]),
                drift=bool(keys[pg.K_SPACE]),boost=bool(keys[pg.K_LSHIFT] or keys[pg.K_RSHIFT]),
                handbrake=float(keys[pg.K_LCTRL] or keys[pg.K_RCTRL]))

    def tick(self,elapsed):
        if self.paused:return
        # Bounded catch-up retains fixed dt. A slow machine slows simulation time
        # instead of taking unstable large physics steps.
        self.accumulator+=min(elapsed,.1)
        count=0
        while self.accumulator>=DT and count<12:
            if self.auto:self.inputs=maneuver(SCENARIOS[self.scenario],self.time,self.state,self.phase)
            self.state,row=self.controller.update(self.backend,self.state,self.inputs,DT)
            self.time+=DT;self.accumulator-=DT;count+=1
            self.last_row={'time_s':self.time,**row}
            self.effects.update(self.state,self.last_row,self.time,DT)
            self.history.append(self.last_row);self.record.append(self.last_row)
            if len(self.record)%4==0:self.trail.append((row['x_m'],row['z_m'],row['drifting'] or row.get('handbrake_sliding',0)))
        if self.accumulator>=DT:
            self.slow_frames+=1;self.accumulator=0.
        if self.auto and self.time>=12:self.paused=True;self.save_record()
        if len(self.record)>=14400:
            self.save_record();self.directory=new_run('manual_continued');self.record=[]

    def project(self,x,z,view):
        if self.follow:
            dx=x-self.state.position[0];dz=z-self.state.position[2]
            angle=self.state.yaw
            side=math.cos(angle)*dx-math.sin(angle)*dz
            forward=math.sin(angle)*dx+math.cos(angle)*dz
            return (round(view.centerx+side*12),round(view.y+view.h*.73-forward*12))
        return (round(view.centerx+x*6.4),round(view.centery-z*6.4))

    def viewport(self,view):
        if self.camera_mode=='3d':
            self.view3d.draw(self.screen,view,self.state,self.arena,self.effects)
            self.screen.set_clip(view)
            self.effects.draw(self.screen,view,self.state,self.time,self.view3d.project_point)
            self.screen.set_clip(None)
            self.viewport_labels(view)
            return
        pg.draw.rect(self.screen,(20,43,43),view,border_radius=10)
        self.screen.set_clip(view)
        if self.arena:
            for i in range(-1000,1001,10):
                if abs(i-self.state.position[0])<120 or not self.follow:
                    pg.draw.line(self.screen,(33,58,60),self.project(i,-2000,view),self.project(i,2000,view))
                if abs(i-self.state.position[2])<120 or not self.follow:
                    pg.draw.line(self.screen,(33,58,60),self.project(-2000,i,view),self.project(2000,i,view))
        else:
            for polygon in self.polygons:
                points=[self.project(x,z,view) for x,z in polygon]
                pg.draw.polygon(self.screen,(57,66,80),points)
            for polygon,color in self.details:
                pg.draw.polygon(self.screen,color,[self.project(x,z,view) for x,z in polygon])
            pg.draw.line(self.screen,TEXT,self.project(0,15,view),self.project(0,25,view),3)
        trail=list(self.trail)
        for a,b in zip(trail,trail[1:]):
            pg.draw.line(self.screen,PURPLE if b[2] else (74,118,127),self.project(*a[:2],view),self.project(*b[:2],view),2)
        def project_effect(point):
            x,y=self.project(point[0],point[2],view)
            return (x,y,12 if self.follow else 6.4)
        self.effects.draw_skids(self.screen,project_effect)
        angle=self.state.yaw
        def kartpoint(side,forward):
            x=self.state.position[0]+math.cos(angle)*side+math.sin(angle)*forward
            z=self.state.position[2]-math.sin(angle)*side+math.cos(angle)*forward
            return self.project(x,z,view)
        body=[kartpoint(-.62,-1.0),kartpoint(.62,-1.0),kartpoint(.7,.6),kartpoint(0,1.25),kartpoint(-.7,.6)]
        pg.draw.polygon(self.screen,GOLD if self.last_row.get('boosting') else TEAL,body)
        pg.draw.polygon(self.screen,TEXT,body,2)
        for side in (-.81,.81):
            for forward in (-1.08,.93):
                center=kartpoint(side,forward)
                pg.draw.circle(self.screen,(9,14,24),center,5 if self.follow else 3)
        self.effects.draw(self.screen,view,self.state,self.time,project_effect)
        self.screen.set_clip(None)
        self.viewport_labels(view)

    def viewport_labels(self,view):
        self.label('TEST PAD' if self.arena else 'KART ROUND TRACK / original collision scene',view.x+16,view.y+14,TEXT,self.small)
        self.button('Top-down [C]' if self.camera_mode=='3d' else '3D chase [C]',
                    pg.Rect(view.right-142,view.y+8,130,32),'camera',self.camera_mode=='3d')
        if self.paused:
            self.label('PAUSED',view.centerx-60,view.y+60,TEXT,self.title)
            self.label('Esc to resume',view.centerx-50,view.y+96,MUTED,self.small)

    def graph(self,rect,title,keys,limits,colors):
        pg.draw.rect(self.screen,PANEL,rect,border_radius=9)
        self.label(title,rect.x+14,rect.y+10,TEXT,self.small)
        inner=pg.Rect(rect.x+45,rect.y+38,rect.w-60,rect.h-63)
        lo,hi=limits
        for i in range(3):
            y=inner.bottom-i*inner.h/2
            pg.draw.line(self.screen,LINE,(inner.x,y),(inner.right,y))
            self.label(f'{lo+(hi-lo)*i/2:.0f}',rect.x+8,y-8,MUTED,self.small)
        rows=list(self.history)[::4]
        for key,color in zip(keys,colors):
            if len(rows)>1:
                points=[(inner.x+i/max(1,len(rows)-1)*inner.w,
                         inner.bottom-max(0,min(1,(r.get(key,0)-lo)/(hi-lo)))*inner.h) for i,r in enumerate(rows)]
                pg.draw.lines(self.screen,color,False,points,2)
        self.label('last 10 simulation seconds',inner.x,rect.bottom-21,MUTED,self.small)

    def draw(self):
        self.screen.fill(BG);self.buttons=[]
        self.label('PACK / HANDLING LAB',24,18,TEXT,self.title)
        self.label('OvPhysX   ·   120 Hz   ·   manual + repeatable tests',25,54,MUTED,self.small)
        pg.draw.rect(self.screen,PANEL,(16,91,293,807),border_radius=10)
        self.label('VEHICLE STATS',32,109,TEAL,self.small)
        self.label('Engine class',32,140)
        for i,cc in enumerate((50,100,150,200)):
            self.button(str(cc),pg.Rect(32+i*64,170,57,34),f'cc:{cc}',self.pending['engine_cc']==cc)
        labels={'top_speed':'Top speed','acceleration':'Acceleration','braking':'Braking','steering':'Steering response',
                'grip':'Cornering grip','drift':'Drift angle','boost':'Boost','assists':'Arcade assists'}
        for i,(key,label) in enumerate(labels.items()):
            y=224+i*60
            self.label(label,32,y)
            self.label(f'{self.pending[key]:.2f}',250,y,TEAL,self.small)
            rect=pg.Rect(34,y+32,248,5);self.sliders[key]=rect
            pg.draw.rect(self.screen,LINE,rect,border_radius=2)
            pg.draw.rect(self.screen,TEAL,(rect.x,rect.y,round(rect.w*self.pending[key]),5),border_radius=2)
            pg.draw.circle(self.screen,TEXT,(round(rect.x+rect.w*self.pending[key]),rect.centery),7)
        dirty=self.pending!=asdict(self.stats)
        self.button('Apply + reset [Enter]'+(' *' if dirty else ''),pg.Rect(32,718,248,36),'apply',dirty)
        self.button('Random [N]',pg.Rect(32,766,120,34),'random')
        self.button('Save [P]',pg.Rect(162,766,118,34),'save')
        tune=map_stats(Stats(**self.pending))
        self.label(f'Target {tune.top_speed_kph:.0f} km/h  /  {tune.launch_accel_mps2:.1f} m/s²',32,820,MUTED,self.small)
        self.label('Release slider to apply + reset.',32,845,MUTED,self.small)
        self.label(f'ACTIVE accel {self.stats.acceleration:.2f} / grip {self.stats.grip:.2f}',32,869,TEAL,self.small)
        self.viewport(pg.Rect(329,170,1088,450))
        self.label(f'{self.state.speed_kph:05.1f}',334,88,TEXT,self.big)
        self.label('km/h',489,126,MUTED)
        self.label(f'SLIP   {self.state.slip_deg:+.1f}°',570,101,PURPLE)
        self.label(f'YAW   {self.state.angular[1]:+.2f} rad/s',570,131,MUTED,self.small)
        status='DRIFT' if self.controller.drift_direction else 'GRIP'
        if self.last_row.get('boosting'):
            status='MINI TURBO' if self.controller.boost_source==2 else 'BOOST!'
        if self.last_row.get('handbrake_input',0)>0:status='HANDBRAKE'
        if self.controller.direction<0:status='REVERSE'
        if self.last_row.get('brake',0)>0:status='BRAKING'
        self.label(status,810,95,GOLD if self.last_row.get('boosting') else TEAL,self.title)
        meter=self.controller.boost_fraction
        if self.last_row.get('boosting') and self.controller.boost_source==2:
            text=f'Boost {meter:.0%} / turbo {self.controller.mini_turbo_left:.1f}s'
        elif self.last_row.get('boosting'):
            text=f'Boost {meter:.0%} / {self.controller.boost_fuel:.2f}s fuel'
        elif meter<=0 and self.inputs.boost:
            text='Boost empty / release Shift'
        elif self.last_row.get('boost_refilling'):
            text=f'Boost {meter:.0%} / recharging'
        else:
            text=f'Hold Shift: BOOST {meter:.0%}'
        if self.controller.direction<0:
            text='Boost: forward driving only'
        elif self.last_row.get('handbrake_input',0)>0:
            text='Release Ctrl to regain traction'
        elif self.baseline:
            text='Original baseline controls';meter=0.
        self.label(text,810,127,MUTED,self.small)
        pg.draw.rect(self.screen,LINE,(810,150,235,5),border_radius=2)
        pg.draw.rect(self.screen,GOLD,(810,150,round(235*max(0,min(1,meter))),5),border_radius=2)
        if self.controller.drift_direction:
            self.label(f'Mini-turbo charge: {self.controller.charge:.2f}s',570,151,GOLD,self.small)
        self.label(f'{self.time:06.2f}s  /  {self.clock.get_fps():.0f} fps',1180,102,MUTED)
        self.label('BASELINE 5' if self.baseline else f'ARCADE {self.stats.engine_cc} cc',1180,132,GOLD if self.baseline else TEAL,self.small)
        self.graph(pg.Rect(329,640,349,153),'Speed · km/h (reverse is negative)',['signed_speed_kph'],(-25,max(120,map_stats(self.stats).top_speed_kph+map_stats(self.stats).boost_extra_kph+5)),[TEAL])
        peak=max((max(abs(r['long_accel_mps2']),abs(r['lateral_accel_mps2'])) for r in self.history),default=0.)
        accel_range=max(40,math.ceil(peak/10)*10)
        self.graph(pg.Rect(698,640,350,153),'Acceleration: forward / lateral · m/s²',['long_accel_mps2','lateral_accel_mps2'],(-accel_range,accel_range),[TEAL,GOLD])
        self.graph(pg.Rect(1068,640,349,153),'Steering input / yaw rate · rad/s',['steer_input','yaw_rad_s'],(-3,3),[PURPLE,TEAL])
        buttons=[('Reset [R]','reset',108),('Track / pad [Tab]','arena',153),('Baseline [B]','baseline',135),
                 ('Auto test [F5]','test',140),(SCENARIOS[self.scenario]+' [F6]','next',151),('Report [O]','report',123)]
        x=329
        for label,action,width in buttons:
            self.button(label,pg.Rect(x,811,width,35),action,(action=='test' and self.auto) or (action=='baseline' and self.baseline))
            x+=width+9
        self.label('W forward / brake  ·  S reverse / brake  ·  A/D steer  ·  Space drift  ·  Hold Shift boost  ·  Ctrl handbrake  ·  Esc pause',333,863,MUTED,self.small)
        self.label(self.message[:140],333,887,TEAL,self.small)
        pg.display.flip()

    def close(self):
        try:self.save_record()
        finally:self.backend.close();pg.quit()

def run(stats=Stats(),scene=DEFAULT_SCENE):
    dashboard=Dashboard(stats,scene)
    try:
        while dashboard.active:
            elapsed=dashboard.clock.tick(60)/1000
            dashboard.events();dashboard.tick(elapsed);dashboard.draw()
    finally:dashboard.close()

def screenshot(path):
    app=Dashboard(Stats(),DEFAULT_SCENE,hidden=True)
    try:
        app.inputs=Input(throttle=1)
        for _ in range(150):app.tick(1/60)
        app.draw();pg.image.save(app.screen,str(path))
    finally:app.close()
