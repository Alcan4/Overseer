"""Builds the guild's ledger and its own four adventurers: python3 build_ledger.py <outdir> [preview] [icon]
Writes guild_models (all meshes in one small file, read by Guild/Meshes.cs), guild_atlas and guild_icon. Needs: pip install bpy numpy pillow"""
import shutil
from build_minion import *
PREVIEW='preview' in sys.argv
def obox(b,c,h,reg,r): # a box turned by r: centre, half sizes
    k=len(b.v); u0,v0,u1,v1=reg; c=Vector(c)
    for z in (-1,1):
        for x,y in ((-1,-1),(1,-1),(1,1),(-1,1)): b.v.append(c+r@Vector((x*h[0],y*h[1],z*h[2])))
    for f in ((3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)): b.face(tuple(k+i for i in f),((u0,v0),(u1,v0),(u1,v1),(u0,v1)))
b=B(); g=B()
# a knotty post on its roots
b.tube([(0,0,0),(0,0,.10),(.012,.0,.35),(-.008,.01,.62),(0,.0,.86)],[.155,.125,.100,.092,.125],10,TRUNK,jit=.06,up=(0,1,0))
bvh=BVHTree.FromPolygons([tuple(v) for v in b.v],b.f)
for a in (-140,-75,-20,40,100,165): p=pol(.10,a,.09); q=pol(.24,a+8,.005); b.tube([p,p.lerp(q,.55)+Vector((0,0,.015)),q],[.055,.040,.008],6,BR,jit=.1)
for z in (.70,.727): loop(b,(0,.003,z),.106,.106,.014,ROPE,12)
rune(g,bvh,'othala',0,.47,.062,(.765,.765),.0085,.006)
# the desk's top, leaning towards the reader
T=Matrix.Rotation(math.radians(24),3,'X'); O=Vector((0,-.01,.925)); at=lambda x,y,z: O+T@Vector((x,y,z))
for i in range(4): obox(b,at(0,-.195+.13*i,0),(.36+.012*(i%2),.062,.022),X['ygg'],T)
obox(b,at(0,-.268,.034),(.355,.014,.034),BR,T) # the ledge that holds the book
for s in (1,-1): b.tube([(s*.06,.0,.74),(s*.17,-.02,.82),at(s*.25,-.02,-.02)],[.030,.026,.030],6,BR,jit=.08)
# the book, open
obox(b,at(0,.0,.030),(.285,.205,.008),X['flametal'],T)
for s in (1,-1):
    n=6; k=len(b.v); prof=[(.004,.020),(.035,.052),(.08,.060),(.15,.054),(.215,.046),(.268,.038)]
    for x,z in prof:
        for y in (-.19,.19): b.v.append(at(s*x,y,.038+z*.62)); b.v.append(at(s*x,y,.036))
    u0,v0,u1,v1=BONE
    for i in range(n-1):
        a=k+i*4; c=a+4; w=lambda j: u0+(u1-u0)*j/(n-1)
        b.face((a,c,c+2,a+2),((w(i),v0),(w(i+1),v0),(w(i+1),v1),(w(i),v1))); b.face((a,c,c+1,a+1),((w(i),v0),(w(i+1),v0),(w(i+1),v0+.02),(w(i),v0+.02))); b.face((a+2,c+2,c+3,a+3),((w(i),v1),(w(i+1),v1),(w(i+1),v1-.02),(w(i),v1-.02)))
    a=k+(n-1)*4; b.face((a,a+1,a+3,a+2),((u1,v0),(u1,v0+.02),(u1,v1),(u1,v1)))
    for r in range(8): # what is written in it
        y=.145-r*.041; x0=.075; l=(.15,.12,.16,.09,.15,.13,.05,.0)[(r+(s>0)*3)%8]
        if l: obox(b,at(s*(.15) if s>0 else -(.15),y,.0735)+T@Vector((-(.16-l)/2,0,0)),(l/2,.0065,.0012),X['blackmetal'],T@Matrix.Rotation(s*math.radians(3.2),3,'Y'))
b.tube([at(.012,.20,.066),at(.012,.0,.054),at(.014,-.19,.062),at(.016,-.235,.03),at(.03,-.30,-.05)],[.010]*5,4,X['troll'])
# ink and a feather, on the right; a candle stub on the left
P0=at(.325,.17,.02); b.tube([P0,P0+Vector((0,0,.012)),P0+Vector((0,0,.055)),P0+Vector((0,0,.072))],[.034,.040,.036,.020],8,X['blackmetal'])
q=[P0+Vector((0,0,.05)),P0+Vector((.02,.02,.17)),P0+Vector((.065,.04,.30)),P0+Vector((.13,.05,.40))]; b.tube(q,[.005,.005,.004,.002],4,BONE)
for i in range(7): t=i/7; p=q[1].lerp(q[2],t*2) if t<.5 else q[2].lerp(q[3],t*2-1); w=.045*math.sin(math.pi*(.25+.7*t)); b.tube([p,p+Vector((-w*.5,0,w+.02))],[.011,.002],4,BONE); b.tube([p,p+Vector((w,0,w*.4+.02))],[.011,.002],4,BONE)
C=at(-.325,.17,.02); b.tube([C,C+Vector((0,0,.010))],[.050,.054],9,X['copper']); b.tube([C+Vector((0,0,.01)),C+Vector((0,0,.10)),C+Vector((0,0,.108))],[.030,.027,.018],8,BONE,jit=.05)
crystal(g,C+Vector((0,0,.108)),(0,0,1),.055,.013,X['flame'])
ledger=[b.obj('ledger',mbody),nofix(B(),'x',mhat)]
gl=B(); gl.v=g.v; gl.f=g.f; gl.uv=g.uv; ledger[1]=nofix(gl,'ledger_glow',mhat)
# ---------- the adventurers, sitting and standing; the head turns by itself and has its hat on
SIT={'leg_l':(-84,0,9),'leg_r':(-84,0,-9),'arm_l':(-34,0,-8),'arm_r':(-34,0,8)}; STAND={'arm_l':(-4,-7,0),'arm_r':(-4,7,0)}
def posed(name,o,rot,at_):
    m=Matrix.Translation(at_)@(Matrix.Rotation(math.radians(rot[2]),4,'Z')@Matrix.Rotation(math.radians(rot[1]),4,'Y')@Matrix.Rotation(math.radians(rot[0]),4,'X'))
    c=o.copy(); c.data=o.data.copy(); c.data.transform(m); c.location=(0,0,0); c.name=name; bpy.context.collection.objects.link(c); return c
def join(name,objs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0]; bpy.ops.object.join(); o=bpy.context.view_layer.objects.active; o.name=name; return o
def figure(name,pose,drop):
    parts=[(n_,o) for n_ in ('body','arm_l','arm_r','leg_l','leg_r') for o in obs[n_]]; made=[[],[]]
    for n_,o in parts: made['glow' in o.name].append(posed('p',o,pose.get(n_,(0,0,0)),Vector(JOINTS[n_])-Vector((0,0,drop))))
    return [join(name,made[0]),join(name+'_glow',made[1])]
DROP=.20
OUTM={'ledger':ledger,'sit':figure('sit',SIT,DROP),'stand':figure('stand',STAND,0)}
HATS=('horn','bucket','drum','nest') # Bo, Pip, Nubbe, Tott
for h in HATS:
    l=[posed('p',o,(0,0,0),Vector((0,0,0))) for o in obs['head']+hats[h]]
    glow=[o for o in l if o.data.materials[0]!=mbody]; plain=[o for o in l if o.data.materials[0]==mbody]
    OUTM['head_'+h]=[join('head_'+h,plain),join('head_'+h+'_glow',glow)]
hats.update(OUTM); pack_hats(os.path.join(OUT,'guild_models'),list(OUTM))
if PREVIEW or 'icon' in sys.argv:
    for o in bpy.data.objects: o.hide_render=True
    light=stage(32)
    def show(name,loc,yaw=0):
        for o in OUTM[name]:
            c=o.copy(); c.hide_render=False; bpy.context.collection.objects.link(c); c.location=loc; c.rotation_euler=(0,0,math.radians(yaw)); yield c
    if PREVIEW:
        list(show('ledger',(0,0,0),20)); shoot('ledger',(0,-2.3,1.75),(0,0,.62),50,(1200,1200))
        for o in bpy.data.objects:
            if o.name.startswith('ledger') and not o.hide_render: o.hide_render=True
        list(show('ledger',(1.25,.55,0),-20))
        seat=B()
        fire=B(); fg=B()
        for i in range(4):
            a=(-155,-115,-65,-25)[i]; p=pol(1.0,a+180,0); y=a+180+90 # sits around the fire, facing it
            yaw=a+180-90+180-180
            for z in (0,): seat.tube([p,p+Vector((0,0,.40))],[.20,.18],9,BR,jit=.04)
            f=math.degrees(math.atan2(-p.x,p.y)) # front is -Y; turned to the fire
            f=math.degrees(math.atan2(p.x*-1,p.y*1))
            h=HATS[i]; list(show('sit',p+Vector((0,0,.40)),f)); list(show('head_'+h,p+Vector((0,0,.40-DROP))+Vector(JOINTS['head']),f+(i-1.5)*14))
        for a in range(0,360,45): p=pol(.32,a,.05); ball(fire,p,.085,STONE)
        for a in (10,75,140): fire.tube([pol(.24,a,.05),pol(.24,a+180,.10)],[.045,.04],6,BR)
        for a,l in ((0,.34),(90,.26),(200,.24),(300,.2)): crystal(fg,pol(.05,a,.1),pol(.2,a,1),l,.07,X['flame'])
        seat.obj('seat',mbody); fire.obj('fire',mbody); nofix(fg,'fglow',mhat)
        light('POINT',energy=45,color=(1,.55,.2),shadow_soft_size=.2,location=(0,-.05,.5))
        shoot('guild',(.35,-4.6,1.75),(.2,.2,.55),46,(1600,1000))
    # the icon
    for o in list(bpy.data.objects):
        if o.type=='MESH': o.hide_render=True
    list(show('ledger',(0,0,0),24)); bpy.context.scene.render.film_transparent=True; shoot('icon',(0,-3.2,2.1),(0,0,.66),112,(128,128))
# the pictures as the mod reads them: width, height, then the pixels from the bottom up, packed (Meshes.cs, Picture)
import struct, zlib
from PIL import Image
def pack_picture(src,to,mode):
    im=Image.open(src).convert(mode).transpose(Image.Transpose.FLIP_TOP_BOTTOM); z=zlib.compressobj(9,zlib.DEFLATED,-15)
    open(to,'wb').write(struct.pack('<HHB',im.width,im.height,len(mode))+z.compress(im.tobytes())+z.flush())
pack_picture(os.path.join(OUT,'overseer_atlas.png'),os.path.join(OUT,'guild_atlas'),'RGB')
if os.path.exists(os.path.join(OUT,'icon.png')): pack_picture(os.path.join(OUT,'icon.png'),os.path.join(OUT,'guild_icon'),'RGBA')
