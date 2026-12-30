"""Builds the Overseer totem: python3 build_totem.py <outdir> [render [shots]]
Meshes: body and runes (static), eye + iris (centred on the eye's pivot, turn together). Iris and runes take the level's colour."""
from common import *
EYE_Z=1.88; R=.23
body=B()
# trunk: a leaning, twisted post that flares into the cup under the eye
zs=[-.12,.06,.22,.42,.64,.86,1.08,1.28,1.44,1.56,1.675]
rs=[.235,.215,.165,.138,.128,.125,.118,.112,.122,.150,.158]
def ctr(z): return Vector((.035*math.sin(z*3.1),.028*math.sin(z*2.3+.6)-.01,z))
top=ctr(1.675)
path=[ctr(z)-Vector((top.x*max(0,z)/1.675,top.y*max(0,z)/1.675,0)) for z in zs]
body.tube(path,rs,9,(0,0,.5,1),jit=.075,up=(0,1,0),phase=0)
trunk=BVHTree.FromPolygons([tuple(v_) for v_ in body.v],body.f)
def at(z):
    for i in range(len(zs)-1):
        if zs[i]<=z<=zs[i+1]:
            f=(z-zs[i])/(zs[i+1]-zs[i]); return path[i].lerp(path[i+1],f),rs[i]*(1-f)+rs[i+1]*f
# roots gripping the ground
for k,(a,ln) in enumerate([(-62,.44),(8,.40),(78,.47),(150,.42),(222,.45)]):
    a=math.radians(a); d=Vector((math.cos(a),math.sin(a),0)); s=Vector((-d.y,d.x,0))*(.05 if k%2 else -.06)
    body.tube([d*.09+Vector((0,0,.36)),d*.17+Vector((0,0,.20)),d*.27+s*.5+Vector((0,0,.075)),d*(ln-.05)+s+Vector((0,0,.035)),d*(ln+.10)+s*2+Vector((0,0,-.05))],[.06,.078,.064,.045,.018],6,BR,jit=.12)
# claws holding the eye, open at the front (-Y)
for a,h,w in [(-28,2.13,.052),(38,2.30,.060),(97,2.20,.056),(152,2.34,.062),(211,2.11,.050)]:
    t=math.radians(a); d=Vector((math.cos(t),math.sin(t),0)); s=Vector((-d.y,d.x,0))
    P=[d*.075+Vector((0,0,1.47)),d*.20+Vector((0,0,1.60)),d*.292+s*.02+Vector((0,0,1.745)),d*.312+s*.035+Vector((0,0,1.92)),d*.275+s*.02+Vector((0,0,h-.10)),d*.19-s*.01+Vector((0,0,h))]
    body.tube(P,[w*1.05,w*1.1,w*.92,w*.74,w*.5,w*.13],6,BR,jit=.12)
    if h>2.25: # a broken twig on the tall ones
        body.tube([P[3],P[3]+d*.09+Vector((0,0,.07)),P[3]+d*.12+s*.03+Vector((0,0,.17))],[w*.5,w*.36,w*.1],5,BR,jit=.1)
# rope bindings: a few turns, then two cords with fangs
def wrap(z0,turns,pitch,th):
    n=11; pts=[]
    for i in range(int(n*turns)+1):
        t=2*math.pi*i/n; z=z0+pitch*i/n; c,r=at(z); pts.append(c+Vector((math.cos(t),math.sin(t),0))*(r+th*.55))
    body.tube(pts,[th]*len(pts),4,ROPE,phase=.78)
wrap(1.335,3,.036,.021); wrap(.505,2,.038,.021)
for a,z,l in [(-128,1.36,.17),(-14,1.35,.25),(172,1.36,.21)]:
    t=math.radians(a); c,r=at(z); d=Vector((math.cos(t),math.sin(t),0)); p=c+d*(r+.036)
    body.tube([p,p+Vector((0,0,-l))+d*.012],[.009,.009],4,ROPE)
    q0=p+Vector((0,0,-l+.01))+d*.012
    body.tube([q0,q0+Vector((0,0,-.035)),q0+Vector((0,0,-.085))+d*.006,q0+Vector((0,0,-.135))+d*.028],[.012,.024,.018,.002],5,BONE)
# stones packed around the foot
for a,r0,s in [(-100,.30,.085),(-24,.33,.070),(42,.34,.095),(112,.31,.075),(186,.34,.09)]:
    t=math.radians(a); bm=bmesh.new(); bmesh.ops.create_icosphere(bm,subdivisions=1,radius=s)
    M=Vector((math.cos(t)*r0,math.sin(t)*r0,s*.25)); base=len(body.v)
    for v_ in bm.verts: body.v.append(Vector((v_.co.x*1.2,v_.co.y,v_.co.z*.8))*(1+(rng.random()-.5)*.35)+M)
    for f in bm.faces:
        uu=[(STONE[0]+.2*((v_.co.x/s+1)/2)*.95+.005,STONE[1]+.2*((v_.co[1 if abs(f.normal.z)>.6 else 2]/s+1)/2)*.95+.005) for v_ in f.verts]
        body.face(tuple(base+v_.index for v_ in f.verts),uu)
    bm.free()
obody=body.obj('body',mbody)
# runes down the front: Algiz (protection), Dagaz (watch, day), Othala (homestead)
runes=B()
for name,z in (('algiz',1.135),('dagaz',.945),('othala',.755)): rune(runes,trunk,name,at(z)[0].x-.012,z,.062,(.765,.765))
orunes=nofix(runes,'runes',miris)
# eyeball and iris, centred on the pivot
eye=B(); nu,nv=14,9
for j in range(nv+1):
    p=math.pi*j/nv
    for i in range(nu+1):
        t=2*math.pi*i/nu+math.pi/2; eye.v.append(Vector((math.cos(t)*math.sin(p),math.sin(t)*math.sin(p),-math.cos(p)))*R)
for j in range(nv):
    for i in range(nu):
        a=j*(nu+1)+i; uu=lambda i,j:(.5+.5*i/nu,.5+.25*(.01+.98*j/nv))
        idx=(a,a+1,a+nu+2,a+nu+1); uv=(uu(i,j),uu(i+1,j),uu(i+1,j+1),uu(i,j+1))
        if j==0: idx=(idx[0],idx[2],idx[3]); uv=(uv[0],uv[2],uv[3])
        elif j==nv-1: idx=idx[:3]; uv=uv[:3]
        eye.face(idx,uv)
oeye=nofix(eye,'eye',meye)
iris=B(); n=16; rings=[(0,.262),(.055,.258),(.10,.243),(.134,.2235),(.146,.170)]
iris.v.append(Vector((0,-rings[0][1],0)))
for r_,y_ in rings[1:]:
    for k in range(n): t=2*math.pi*k/n; iris.v.append(Vector((math.cos(t)*r_,-y_,math.sin(t)*r_)))
UV=lambda p:(.625+p.x/.146*.122,.875+p.z/.146*.122)
for k in range(n): f=(0,1+k,1+(k+1)%n); iris.face(f,[UV(iris.v[i]) for i in f])
for q_ in range(3):
    for k in range(n):
        a=1+q_*n+k; b=1+q_*n+(k+1)%n; f=(a,a+n,b+n,b); iris.face(f,[UV(iris.v[i]) for i in f])
oiris=nofix(iris,'iris',miris)
export((obody,orunes,oeye,oiris),'overseer_totem')
if RENDER:
    for o in (oeye,oiris): o.location=(0,0,EYE_Z)
    light=stage(); glow=light('POINT',energy=9,location=(0,-.45,EYE_Z),shadow_soft_size=.05)
    def shot(name,ang,dist,z,tz,lens,res,tier='blue',look=0):
        a=math.radians(ang-90); c=(*lin(TIER[tier]),1); miris.node_tree.nodes['Mix'].inputs['B'].default_value=c; glow.color=c[:3]
        for o in (oeye,oiris): o.rotation_euler=(0,0,math.radians(look))
        shoot(name,(math.cos(a)*dist,math.sin(a)*dist,z),(0,0,tz),lens,res)
    SHOTS={'front':(0,4.2,1.7,1.12,50,(700,1050)),'side':(38,4.2,1.7,1.12,50,(700,1050),'blue',25),
           'back':(165,4.2,1.7,1.12,50,(700,1050)),'green':(-24,3.4,1.75,1.5,60,(700,1050),'green',-10),
           'flame':(-24,3.4,1.75,1.5,60,(700,1050),'flame',-10),'blue':(-24,3.4,1.75,1.5,60,(700,1050),'blue',-10)}
    for n in sys.argv[3:] or SHOTS: shot('r_'+n,*SHOTS[n])
