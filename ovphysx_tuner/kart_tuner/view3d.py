"""Small flat-shaded perspective renderer for the baked PACK USD export.

Uses the exported meshes and native chassis/wheel poses. Drawing never changes
physics state. This intentionally does not implement a general USD renderer.
"""
import ast
import re
from pathlib import Path
import numpy as np
import pygame as pg
from .scene import WHEELS

def rotation(quaternion):
    x,y,z,w=quaternion
    return np.array([[1-2*(y*y+z*z),2*(x*y-w*z),2*(x*z+w*y)],
                     [2*(x*y+w*z),1-2*(x*x+z*z),2*(y*z-w*x)],
                     [2*(x*z-w*y),2*(y*z+w*x),1-2*(x*x+y*y)]])

def clip_near(polygon,near=.3):
    """Clip a camera-space polygon to z >= near before perspective division."""
    result=[]
    for first,second in zip(polygon,np.roll(polygon,-1,axis=0)):
        inside_a,inside_b=first[2]>=near,second[2]>=near
        if inside_a:result.append(first)
        if inside_a!=inside_b:
            fraction=(near-first[2])/(second[2]-first[2])
            result.append(first+fraction*(second-first))
    return np.asarray(result)

class View3D:
    def __init__(self,source):
        content=(Path(source).parent/'KartRoundTrack.usda').read_text(encoding='utf-8')
        self.static=[];self.kart=[];self.wheels={p:[] for p in WHEELS}
        matches=list(re.finditer(r'def Mesh "([^"]+)"',content))
        for i,match in enumerate(matches):
            name=match.group(1)
            if not name.startswith(('Track_','Kart_')):continue
            # The ground slab is drawn first as a horizon, not giant triangles
            # whose centroid depth could incorrectly cover the kart and road.
            if 'Track_Ground_' in name:continue
            block=content[match.end():matches[i+1].start() if i+1<len(matches) else len(content)]
            arrays={}
            for field in ('points','faceVertexCounts','faceVertexIndices','normals'):
                found=re.search(re.escape(field)+r' = (\[[^\n]+\])',block)
                if found:arrays[field]=ast.literal_eval(found.group(1))
            if not all(k in arrays for k in ('points','faceVertexCounts','faceVertexIndices')):continue
            points=np.asarray(arrays['points'],dtype=np.float32)
            indices=[];offset=0
            for count in arrays['faceVertexCounts']:
                face=arrays['faceVertexIndices'][offset:offset+count];offset+=count
                indices.extend((face[0],face[j],face[j+1]) for j in range(1,count-1))
            ids=np.asarray(indices,dtype=np.int32)
            vertices=points[ids]
            if len(arrays.get('normals',[]))==len(points):
                normals=np.asarray(arrays['normals'],dtype=np.float32)[ids].mean(axis=1)
            else:
                normals=np.cross(vertices[:,1]-vertices[:,0],vertices[:,2]-vertices[:,0])
            normals/=np.maximum(np.linalg.norm(normals,axis=1,keepdims=True),1e-7)
            if 'Barrier' in name:
                number=int(re.search(r'Barrier_(\d+)',name).group(1))
                color=(225,75,87) if number%2==0 else (230,235,240)
            elif 'Asphalt' in name:color=(76,87,105)
            elif 'Ground' in name:color=(47,94,80)
            elif name.startswith('Track_'):color=(232,233,221)
            elif '/Tire_' in block:color=(40,44,54)
            elif '/Metal_' in block:color=(190,200,215)
            elif '/Glass_' in block:color=(68,105,135)
            elif '/Light_Brake_' in block:color=(235,75,83)
            else:color=(71,214,195)
            item=(vertices,normals,np.asarray(color,dtype=float))
            if name.startswith('Track_'):self.static.append(item)
            elif name.startswith('Kart_Wheel_'):
                for path in WHEELS:
                    if path.split('_')[-1] in name:self.wheels[path].append(item)
            else:self.kart.append(item)
        # Pack static geometry once rather than transform each mesh every frame.
        self.static=self.combine(self.static)
        self.kart=self.combine(self.kart)
        self.wheels={p:self.combine(items) for p,items in self.wheels.items()}
        self.static_colors=self.light(self.static[1],self.static[2])

    @staticmethod
    def combine(items):
        if not items:return np.empty((0,3,3)),np.empty((0,3)),np.empty((0,3))
        return (np.concatenate([v for v,n,c in items]),np.concatenate([n for v,n,c in items]),
                np.concatenate([np.tile(c,(len(v),1)) for v,n,c in items]))

    @staticmethod
    def light(normals,colors):
        light=np.array([.3,.85,-.43]);light/=np.linalg.norm(light)
        intensity=.40+.60*np.maximum(0,normals@light)
        return np.clip(colors*intensity[:,None],0,255).astype(np.uint8)

    def project_point(self,point):
        camera,matrix,focal,center=self.projection
        p=(np.asarray(point)-camera)@matrix
        if p[2]<.3:return None
        return (center[0]+p[0]/p[2]*focal,center[1]-p[1]/p[2]*focal,focal/p[2])

    def draw(self,surface,rect,state,arena=False,effects=None):
        surface.set_clip(rect)
        pg.draw.rect(surface,(53,79,102),rect)
        forward=np.array([state.forward[0],0,state.forward[2]])
        forward/=max(np.linalg.norm(forward),.001)
        # Look partly along actual travel during a slide so the tail-out angle
        # is visible, instead of keeping the chassis square to the camera.
        if effects and state.forward_speed>3:
            motion=state.velocity.copy();motion[1]=0.
            motion/=max(np.linalg.norm(motion),.001)
            blend=.6*min(1,abs(state.slip_deg)/25)
            forward=forward*(1-blend)+motion*blend
            forward/=max(np.linalg.norm(forward),.001)
        boost=effects.boost if effects else 0.
        camera=state.position-forward*(8.5+.8*boost)+np.array([0,4.7,0])
        target=state.position+forward*5+np.array([0,.2,0])
        look=target-camera;look/=np.linalg.norm(look)
        right=np.cross([0,1,0],look);right/=np.linalg.norm(right)
        up=np.cross(look,right)
        camera_matrix=np.stack([right,up,look],axis=1)
        focal=rect.h*(.98-.16*boost)
        self.projection=(camera,camera_matrix,focal,(rect.centerx,rect.y+rect.h*.48))
        horizon=int(rect.y+rect.h*.48-focal*(up@forward)/(look@forward))
        horizon=max(rect.top,min(rect.bottom,horizon))
        pg.draw.rect(surface,(35,65,61) if arena else (36,76,62),(rect.left,horizon,rect.w,rect.bottom-horizon))
        geometry=[];colors=[]
        if not arena:
            geometry.append(self.static[0]);colors.append(self.static_colors)
        else:
            # Grid markings on the infinite physics test plane.
            x,z=state.position[[0,2]]
            tiles=[]
            for axis in (0,2):
                for coordinate in range(int(state.position[axis]//10)*10-120,int(state.position[axis]//10)*10+121,10):
                    if axis==0:corners=[[coordinate,.015,z-150],[coordinate+.035,.015,z-150],[coordinate+.035,.015,z+150],[coordinate,.015,z+150]]
                    else:corners=[[x-150,.015,coordinate],[x+150,.015,coordinate],[x+150,.015,coordinate+.035],[x-150,.015,coordinate+.035]]
                    tiles.extend([[corners[0],corners[1],corners[2]],[corners[0],corners[2],corners[3]]])
            geometry.append(np.asarray(tiles));colors.append(np.tile([69,109,109],(len(tiles),1)))
        if effects:
            vertices,paint=effects.skid_geometry()
            if len(vertices):geometry.append(vertices);colors.append(paint)
        for meshes,position,quaternion in [(self.kart,state.position,state.quaternion),
                *[(self.wheels[path],values['position'],values['orientation']) for path,values in state.wheels.items() if path in self.wheels]]:
            vertices,normals,base=meshes
            rot=rotation(quaternion)
            geometry.append(vertices@rot.T+position)
            colors.append(self.light(normals@rot.T,base))
        triangles=(np.concatenate(geometry)-camera)@camera_matrix
        colors=np.concatenate(colors)
        visible=triangles[:,:,2].max(axis=1)>.3
        triangles=triangles[visible];colors=colors[visible]
        depth=triangles[:,:,2].mean(axis=1)
        points=triangles[:,:,:2]/np.maximum(triangles[:,:,2,None],.3)*[focal,-focal]+[rect.centerx,rect.y+rect.h*.48]
        low=points.min(axis=1);high=points.max(axis=1)
        area=np.abs((points[:,1,0]-points[:,0,0])*(points[:,2,1]-points[:,0,1])-
                    (points[:,2,0]-points[:,0,0])*(points[:,1,1]-points[:,0,1]))
        keep=(high[:,0]>=rect.left)&(low[:,0]<=rect.right)&(high[:,1]>=rect.top)&(low[:,1]<=rect.bottom)&(area>.15)
        order=np.flatnonzero(keep)
        order=order[np.argsort(-depth[order])]
        polygons=points[order].tolist()
        paint=colors[order].tolist()
        for i in np.flatnonzero(triangles[order,:,2].min(axis=1)<.3):
            clipped=clip_near(triangles[order[i]])
            polygons[i]=(clipped[:,:2]/clipped[:,2,None]*[focal,-focal]+[rect.centerx,rect.y+rect.h*.48]).tolist()
        for color,polygon in zip(paint,polygons):
            if len(polygon)>=3:pg.draw.polygon(surface,color,polygon)
        surface.set_clip(None)
