"""Procedural driving feedback, driven by measured simulation state and time."""
from collections import deque
import math
import numpy as np
import pygame as pg
from .scene import WHEELS


class DrivingEffects:
    def __init__(self):
        self.smoke=deque(maxlen=100)
        self.skids=deque(maxlen=500)
        self.previous={}
        self.boost=0.
        self.boost_active=False
        self.counter=0

    def update(self,state,row,time,dt):
        target=float(row['boosting'])
        self.boost_active=bool(row['boosting'])
        self.boost+=(target-self.boost)*min(1,dt*(12 if target else 5))
        self.counter+=1
        while self.smoke and time-self.smoke[0][1]>1.05:self.smoke.popleft()
        sliding=(row.get('handbrake_input',0)>0 or row['drifting']) and state.speed_kph>8 and row['road_proximity_wheels']>=2
        if not sliding:
            self.previous.clear()
            return
        if self.counter%4:return
        for index,path in enumerate(WHEELS[2:]):
            wheel=state.wheels.get(path,{}).get('position')
            if wheel is None:continue
            point=np.array([wheel[0],.04,wheel[2]])
            if path in self.previous:
                previous=self.previous[path]
                delta=point-previous
                distance=np.linalg.norm(delta)
                if .05<distance<3:
                    side=np.array([delta[2],0,-delta[0]])*.10/distance
                    self.skids.append(np.array([previous-side,previous+side,point+side,point-side]))
            self.previous[path]=point
            self.smoke.append((point,time,index+self.counter, row['drift_charge_s']>.5 and bool(row['drifting'])))

    def skid_geometry(self):
        if not self.skids:return np.empty((0,3,3)),np.empty((0,3))
        quads=np.asarray(self.skids)
        triangles=np.concatenate([quads[:,[0,1,2]],quads[:,[0,2,3]]])
        return triangles,np.tile([22,28,36],(len(triangles),1))

    def draw_skids(self,surface,project):
        for quad in self.skids:
            points=[project(p) for p in quad]
            if all(p is not None for p in points):
                pg.draw.polygon(surface,(22,28,36),[p[:2] for p in points])

    def draw(self,surface,rect,state,time,project):
        """Project returns screen x/y and pixels per metre, or None behind camera."""
        overlay=pg.Surface(rect.size,pg.SRCALPHA)
        def local(point):
            p=project(point)
            return None if p is None else (p[0]-rect.x,p[1]-rect.y,p[2])
        for point,birth,seed,sparks in self.smoke:
            age=time-birth
            drift=np.array([math.sin(seed)*age*.4,age*.9,math.cos(seed)*age*.4])
            p=local(point+drift)
            if p is None:continue
            radius=max(2,min(70,int((.22+age*.7)*p[2])))
            alpha=int(125*max(0,1-age/1.05))
            pg.draw.circle(overlay,(207,216,223,alpha),(round(p[0]),round(p[1])),radius)
            if sparks and age<.3:
                pg.draw.circle(overlay,(255,199,81,230),(round(p[0]+radius),round(p[1]-radius)),max(2,radius//4))
        if self.boost>.03:
            forward=state.forward.copy();forward[1]=0.
            forward/=max(np.linalg.norm(forward),.01)
            right=state.right
            # Two exhaust plumes; deterministic motion freezes when physics pauses.
            for side in ((-.35,.35) if self.boost_active else ()):
                root=state.position-forward*1.4+right*side
                root[1]=max(.4,root[1]-.45)
                length=(2.5+.3*math.sin(time*34+side))*self.boost
                for width,fraction,color in ((.45,1.,(255,122,37,205)),(.25,.75,(255,218,94,240)),(.13,.4,(190,249,255,255))):
                    points=[local(root+right*width),local(root-forward*length*fraction),local(root-right*width)]
                    if all(p is not None for p in points):pg.draw.polygon(overlay,color,[p[:2] for p in points])
            # Keep speed streaks around the edges so the road remains readable.
            cx,cy=rect.w*.5,rect.h*.43
            for i in range(22):
                angle=2*math.pi*i/22
                phase=(time*2+i*.381)%1
                radius=.68+phase*.28
                start=(cx+math.cos(angle)*rect.w*.55*radius,cy+math.sin(angle)*rect.h*.62*radius)
                end=(cx+math.cos(angle)*rect.w*.55*(radius+.10*self.boost),cy+math.sin(angle)*rect.h*.62*(radius+.10*self.boost))
                pg.draw.line(overlay,(255,218,135,int(130*self.boost)),start,end,2)
            pg.draw.rect(overlay,(255,183,76,int(90*self.boost)),overlay.get_rect(),3,border_radius=10)
        surface.blit(overlay,rect.topleft)
