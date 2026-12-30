"""Shared by build_totem.py and build_stations.py: the texture atlas, the mesh builder and the preview renders.
One 512x256 atlas for everything. Atlas u runs 0..2: 0..1 is the totem's half, 1..2 the stations' extra materials.
Blender Z up, front is -Y (Unity +Z). Needs: pip install bpy numpy"""
import bpy, bmesh, sys, math, os
import numpy as np
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
OUT=sys.argv[1]; RENDER='render' in sys.argv
rng=np.random.default_rng(7)
bpy.ops.wm.read_factory_settings(use_empty=True)

# ---------- atlas ----------
S=256
img=np.zeros((S,S,3))
def noise(h,w,ch,cw):
    g=rng.random((ch+1,cw)); g=np.concatenate([g,g[:,:1]],1)
    y=np.linspace(0,ch-1e-4,h); x=np.linspace(0,cw-1e-4,w)
    yi=y.astype(int); xi=x.astype(int); fy=(y-yi)[:,None]; fx=(x-xi)[None]
    return (g[yi][:,xi]*(1-fy)*(1-fx)+g[yi+1][:,xi]*fy*(1-fx)+g[yi][:,xi+1]*(1-fy)*fx+g[yi+1][:,xi+1]*fy*fx)
def ramp(t,cols):
    t=np.clip(t,0,1)*(len(cols)-1); i=np.minimum(t.astype(int),len(cols)-2); f=(t-i)[...,None]
    c=np.array(cols); return c[i]*(1-f)+c[i+1]*f
def bark(h,w,cols):
    n=.45*noise(h,w,h//24,w//5)+.35*noise(h,w,h//10,w//3)+.2*rng.random((h,w))
    return ramp((n-.2)/.6,cols)
BARK=[(.10,.07,.05),(.23,.165,.115),(.35,.265,.185),(.47,.385,.285)]
t=bark(256,128,BARK)
v=np.linspace(0,1,256)[:,None]; u=np.linspace(0,1,128)[None]
# moss creeping up from the ground
m=np.clip((.42-v)*3+(noise(256,128,20,10)-.5)*1.6,0,1)[...,None]*.75
t=t*(1-m)+ramp(noise(256,128,64,32),[(.13,.17,.06),(.30,.36,.13)])*m
# stripped, carved panel on the front (u=.5)
pan=np.clip((.15-np.abs(u-.5)+(noise(256,128,30,8)-.5)*.05)*30,0,1)*np.clip((.80-v)*40,0,1)*np.clip((v-.40)*40,0,1)
pale=ramp(.6*noise(256,128,12,40)+.4*rng.random((256,128)),[(.40,.28,.17),(.56,.42,.27),(.66,.52,.35)])
edge=np.clip(1-np.abs(pan-.5)*2,0,1)[...,None]
t=t*(1-pan[...,None])+pale*pan[...,None]; t*=1-.55*edge
img[:,:128]=t
img[:128,128:192]=bark(128,64,BARK)
y,x=np.mgrid[0:64,0:64]
s=.5+.5*np.sin((x+y)*2*math.pi/8); img[:64,192:]=ramp(.75*s+.25*rng.random((64,64)),[(.20,.14,.07),(.46,.36,.21),(.63,.53,.34)])
img[64:128,192:]=ramp(.6*noise(64,64,10,16)+.4*rng.random((64,64)),[(.55,.48,.35),(.76,.70,.55),(.87,.83,.70)])
# sclera, front at the middle; red veins run in from the back
sc=ramp(.7*noise(64,128,8,16)+.3*rng.random((64,128)),[(.62,.52,.25),(.80,.70,.38),(.88,.80,.50)])
for k in range(26):
    px=(rng.random()*.5+.75)%1*128; py=rng.random()*44+10; d=1 if px<64 else -1
    for _ in range(rng.integers(18,40)):
        sc[int(np.clip(py,0,63)),int(px)%128]=sc[int(np.clip(py,0,63)),int(px)%128]*.35+np.array((.55,.13,.05))*.65
        px+=d; py+=rng.normal(0,.9)
img[128:192,128:]=sc
# iris in greys, tinted by the tier colour; slit pupil painted in
dx=(x-31.5)/31.5; dy=(y-31.5)/31.5; r=np.hypot(dx,dy); a=np.arctan2(dy,dx)
rays=.5+.25*np.sin(a*17+3*np.sin(a*3))+.25*np.sin(a*29+1)
g=.42+.40*rays*np.clip(1.25-r,0,1)+.35*np.clip(.55-r,0,1)
g=np.where(r>.86,.13,g)
slit=np.hypot(dx/.17,dy/.80); g=np.where(slit<1,.015,np.where(slit<1.25,g*.55,g))
img[192:,128:192]=g[...,None]
img[192:,192:]=ramp(.6*noise(64,64,8,8)+.4*rng.random((64,64)),[(.21,.21,.20),(.36,.36,.34),(.49,.49,.46)])
img[192:200,192:200]=.62   # flat bright patch for the runes
img=np.clip(img,0,1)
# ---------- the stations' half: 4x4 tiles of 64px, the top row split into eight glowing 64x32 tiles
rng2=np.random.default_rng(11); keep=rng; rng=rng2
ext=np.zeros((S,S,3)); X={}
def tile(name,col,row,px,h=64):
    y0=int(row*64); ext[y0:y0+h,col*64:col*64+64]=px; m=1.5/256
    X[name]=(1+col/4+m,y0/256+m,1+(col+1)/4-m,(y0+h)/256-m)
def metal(cols,rust=None):
    n=.5*noise(64,64,6,8)+.3*noise(64,64,20,20)+.2*rng.random((64,64)); p=ramp((n-.15)/.7,cols)
    if rust is not None: m=np.clip((noise(64,64,9,9)-.58)*5,0,1)[...,None]; p=p*(1-m)+np.array(rust)*m
    return p
tile('copper',0,0,metal([(.32,.15,.08),(.62,.33,.18),(.80,.50,.30)],(.24,.42,.34)))
tile('iron',1,0,metal([(.13,.12,.11),(.25,.23,.21),(.38,.36,.33)],(.33,.17,.08)))
tile('silver',2,0,metal([(.42,.45,.48),(.64,.67,.70),(.86,.89,.92)]))
tile('blackmetal',3,0,metal([(.07,.09,.08),(.14,.18,.16),(.25,.31,.27)]))
tile('flametal',0,1,metal([(.24,.07,.04),(.48,.16,.07),(.74,.34,.14)],(.13,.06,.05)))
tile('gold',1,1,metal([(.42,.20,.07),(.72,.45,.15),(.93,.72,.32)],(.45,.10,.06)))
tile('troll',2,1,metal([(.12,.20,.29),(.21,.33,.44),(.33,.46,.56)]))
f=.55*noise(64,64,5,30)+.25*noise(64,64,12,16)+.2*rng.random((64,64)); tile('fur',3,1,ramp((f-.2)/.6,[(.13,.08,.05),(.30,.20,.12),(.50,.36,.22)]))
yy,xx=np.mgrid[0:64,0:64]; rr=np.hypot(xx-31.5,yy-31.5)/31.5
p=ramp(.6*noise(64,64,8,10)+.4*rng.random((64,64)),[(.58,.46,.31),(.73,.62,.45),(.82,.73,.57)])*(1-.35*np.clip((rr-.7)*3,0,1))[...,None]; tile('skin',0,2,p)
tile('ygg',1,2,bark(64,64,[(.30,.27,.21),(.50,.46,.36),(.66,.62,.50),(.78,.75,.63)]))
tile('frostwood',2,2,bark(64,64,[(.22,.27,.32),(.40,.47,.52),(.58,.65,.69),(.76,.82,.85)]))
tile('blackstone',3,2,metal([(.08,.08,.09),(.15,.15,.17),(.25,.25,.28)]))
g=np.linspace(0,1,32)[:,None]*np.ones((1,64))
for i,(n_,cols) in enumerate([('teal',[(.10,.42,.40),(.28,.85,.75),(.55,1,.90)]),('guck',[(.13,.30,.03),(.40,.80,.12),(.75,1,.35)]),
        ('ice',[(.16,.40,.66),(.42,.74,.95),(.85,.97,1)]),('gold_glow',[(.60,.28,.05),(.95,.58,.14),(1,.80,.38)]),
        ('wisp',[(.45,.62,.80),(.78,.92,1),(1,1,1)]),('flame',[(.62,.10,.02),(1,.42,.08),(1,.80,.32)]),
        ('cyan',[(.06,.36,.52),(.25,.80,.92),(.78,1,1)]),('spare',[(0,0,0),(0,0,0)])]):
    tile(n_,i%4,3+.5*(i//4),ramp(g*.75+.25*noise(32,64,6,10)+.08*(rng.random((32,64))-.5),cols),32)
rng=keep
full=np.concatenate([img,np.clip(ext,0,1)],1)
q=np.round(full*40)/40
tex=bpy.data.images.new('overseer_atlas',2*S,S); tex.pixels=np.dstack([q,np.ones((S,2*S))]).astype(np.float32).ravel().tolist()
tex.filepath_raw=os.path.join(OUT,'overseer_atlas.png'); tex.file_format='PNG'; tex.save()

# ---------- geometry ----------
MB=1.5/256
class B:
    def __init__(s): s.v=[];s.f=[];s.uv=[];s.wound=set() # wound: faces already facing the right way
    def face(s,idx,uv): s.f.append(idx); s.uv.append(uv)
    def tube(s,path,rad,n,reg,wrapv=1.,jit=0.,cap=True,up=None,phase=0.):
        """reg=(u0,v0,u1,v1); path points, radius per ring"""
        path=[Vector(p) for p in path]; L=[0]
        for a,b in zip(path,path[1:]): L.append(L[-1]+(b-a).length)
        base=len(s.v); u0,v0,u1,v1=reg; ref=Vector(up) if up else None
        for i,p in enumerate(path):
            d=(path[min(i+1,len(path)-1)]-path[max(i-1,0)]).normalized()
            if ref is None: ref=Vector((0,1,0)) if abs(d.y)<.9 else Vector((1,0,0))
            ax=(ref-d*ref.dot(d)).normalized(); ref=ax; ay=d.cross(ax)
            for k in range(n):
                t=2*math.pi*k/n+phase; rr=rad[i]*(1+jit*(rng.random()-.5)*2)
                s.v.append(p+ax*math.cos(t)*rr+ay*math.sin(t)*rr)
        for i in range(len(path)-1):
            va=v0+(v1-v0)*L[i]/L[-1]*wrapv; vb=v0+(v1-v0)*L[i+1]/L[-1]*wrapv
            for k in range(n):
                a=base+i*n+k; b=base+i*n+(k+1)%n; ua=u0+(u1-u0)*k/n; ub=u0+(u1-u0)*(k+1)/n
                s.face((a,b,b+n,a+n),((ua,va),(ub,va),(ub,vb),(ua,vb)))
        if cap:
            for ring,fl in ((0,1),(len(path)-1,0)):
                idx=[base+ring*n+k for k in range(n)]; uv=[(u0+(u1-u0)*(.5+.4*math.cos(2*math.pi*k/n)),v0+(v1-v0)*(.5+.1*math.sin(2*math.pi*k/n))) for k in range(n)]
                if fl: idx.reverse(); uv.reverse()
                s.face(tuple(idx),uv)
    def obj(s,name,mat,angle=40):
        me=bpy.data.meshes.new(name); me.from_pydata(s.v,[],s.f); l=me.uv_layers.new(name='uv')
        i=0
        for uv in s.uv:
            for c in uv: l.data[i].uv=(c[0]/2,c[1]); i+=1
        me.materials.append(mat); o=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(o)
        bm=bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table(); assert len(bm.faces)==len(s.f)
        loose=[f for i,f in enumerate(bm.faces) if i not in s.wound]; bmesh.ops.recalc_face_normals(bm,faces=loose)
        bmesh.ops.triangulate(bm,faces=[f for f in bm.faces if len(f.verts)>4]); bm.to_mesh(me); bm.free()
        for p in me.polygons: p.use_smooth=True
        me.set_sharp_from_angle(angle=math.radians(angle)); return o
def material(name,emis=0,tint=(1,1,1)):
    m=bpy.data.materials.new(name); m.use_nodes=True; n=m.node_tree.nodes; l=m.node_tree.links; b=n['Principled BSDF']
    t=n.new('ShaderNodeTexImage'); t.image=tex; t.interpolation='Closest'
    mx=n.new('ShaderNodeMix'); mx.data_type='RGBA'; mx.blend_type='MULTIPLY'; mx.inputs['Factor'].default_value=1; mx.inputs['B'].default_value=(*tint,1)
    l.new(t.outputs['Color'],mx.inputs['A']); l.new(mx.outputs['Result'],b.inputs['Base Color'])
    b.inputs['Roughness'].default_value=.85 if not emis else .35
    if emis: l.new(mx.outputs['Result'],b.inputs['Emission Color']); b.inputs['Emission Strength'].default_value=emis
    return m
TIER={'blue':(.35,.75,1),'green':(.45,.9,.2),'flame':(1,.45,.1)}
def lin(c): return tuple(x**2.2 for x in c)
mbody=material('ov_body'); meye=material('ov_eye',.25); miris=material('ov_iris',2.2,lin(TIER['blue']))
BR=(.5,0,.75,.5); ROPE=(.75,0,1,.25); BONE=(.755,.255,.995,.495); STONE=(.79,.79,1,1)
def nofix(b,name,mat): # open sheets: keep my own winding
    me=bpy.data.meshes.new(name); me.from_pydata(b.v,[],b.f); l=me.uv_layers.new(name='uv')
    for i,c in enumerate(c for uv in b.uv for c in uv): l.data[i].uv=(c[0]/2,c[1])
    me.materials.append(mat); o=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(o)
    for p in me.polygons: p.use_smooth=True
    return o
# Elder Futhark strokes in a -1..1 box
G={'algiz':[((0,-1),(0,1)),((0,.1),(-.62,.95)),((0,.1),(.62,.95))],
   'dagaz':[((-.6,-.9),(-.6,.9)),((.6,-.9),(.6,.9)),((-.6,.9),(.6,-.9)),((-.6,-.9),(.6,.9))],
   'othala':[((-.6,-1),(.52,.35)),((.6,-1),(-.52,.35)),((.52,.35),(0,1)),((-.52,.35),(0,1))]}
def rune(out,bvh,name,cx,z,scale,uv,w=.0085,off=.008):
    """Lays a rune's strokes over the front (-Y) of the mesh in bvh."""
    def proj(x,z_):
        h=bvh.ray_cast(Vector((x,-1,z_)),Vector((0,1,0)))[0]; return Vector((x,h.y-off,z_))
    for a,b in G[name]:
        a=Vector(a)*scale; b=Vector(b)*scale; d=(b-a).normalized(); nrm=Vector((-d.y,d.x))*w; a=a-d*.004; b=b+d*.004
        N=12; base=len(out.v)
        for i in range(N+1):
            p=a.lerp(b,i/N)
            for sg in (1,-1): c=p+nrm*sg; out.v.append(proj(cx+c.x,z+c.y))
        for i in range(N):
            k=base+i*2; f=(k,k+1,k+3,k+2); A,B_,C=[out.v[j] for j in f[:3]]
            if (B_-A).cross(C-A).y>0: f=f[::-1]
            out.face(f,(uv,)*4)
def export(objs,name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.ops.wm.obj_export(filepath=os.path.join(OUT,name+'.obj'),export_selected_objects=True,export_materials=False,export_normals=True,export_uv=True,export_triangulated_mesh=True)
    # Unity splits an OBJ into meshes by group, not by object
    p=os.path.join(OUT,name+'.obj'); q=open(p).read().replace('\no ','\ng '); open(p,'w').write(q)
    t=0
    for o in objs: o.data.calc_loop_triangles(); t+=len(o.data.loop_triangles)
    print(name,t,'tris'); return t
def stage(samples=20):
    global scene,cam
    sc=bpy.context.scene; sc.render.engine='CYCLES'; sc.cycles.samples=samples; sc.cycles.use_denoising=True
    sc.view_settings.view_transform='AgX'
    w=bpy.data.worlds.new('w'); sc.world=w; w.use_nodes=True; w.node_tree.nodes['Background'].inputs[0].default_value=(.42,.52,.62,1); w.node_tree.nodes['Background'].inputs[1].default_value=.55
    gm=bpy.data.materials.new('g'); gm.use_nodes=True; gb=gm.node_tree.nodes['Principled BSDF']; gb.inputs['Base Color'].default_value=(.07,.10,.03,1); gb.inputs['Roughness'].default_value=1
    bpy.ops.mesh.primitive_plane_add(size=60); bpy.context.object.data.materials.append(gm)
    def light(kind,**k):
        l=bpy.data.lights.new('l',kind); o=bpy.data.objects.new('l',l); bpy.context.collection.objects.link(o)
        for a,b in k.items(): setattr(o if a in('location','rotation_euler') else l,a,b)
        return l
    light('SUN',energy=3.0,color=(1,.86,.68),angle=.03,rotation_euler=(math.radians(50),0,math.radians(-38)))
    cam=bpy.data.objects.new('c',bpy.data.cameras.new('c')); bpy.context.collection.objects.link(cam); sc.camera=cam; scene=sc
    return light
def shoot(name,loc,target,lens,res):
    cam.location=loc; cam.data.lens=lens; cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler()
    scene.render.resolution_x,scene.render.resolution_y=res; scene.render.filepath=os.path.join(OUT,name+'.png'); bpy.ops.render.render(write_still=True)
