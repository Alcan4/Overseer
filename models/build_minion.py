"""Builds the Overseer's minion: python3 build_minion.py <outdir> [render [shots]]
Rigid parts that turn around joints (JOINTS below); seven hats are one per extension, the others are for trades and odd jobs. All on the shared atlas."""
from common import *
TAU=2*math.pi
def pol(r,deg,z): a=math.radians(deg); return Vector((math.cos(a)*r,math.sin(a)*r,z))
def crystal(b,p,d,l,r,reg,n=5):
    p=Vector(p); d=Vector(d).normalized(); b.tube([p,p+d*l*.72,p+d*l],[r*.8,r,r*.06],n,reg,phase=rng.random())
def ball(b,c,r,reg,sub=1,sq=(1,1,1)):
    bm=bmesh.new(); bmesh.ops.create_icosphere(bm,subdivisions=sub,radius=1); k=len(b.v); u0,v0,u1,v1=reg
    for v in bm.verts: b.v.append(Vector(c)+Vector((v.co.x*sq[0],v.co.y*sq[1],v.co.z*sq[2]))*r)
    for f in bm.faces: b.face(tuple(k+v.index for v in f.verts),tuple((u0+(u1-u0)*(.5+.48*(v.co.x+v.co.y)/1.5),v0+(v1-v0)*(.5+.48*v.co.z)) for v in f.verts))
    bm.free()
def loop(b,c,rx,ry,th,reg,n=12,dz=0):
    b.tube([Vector(c)+Vector((math.cos(TAU*i/n)*rx,math.sin(TAU*i/n)*ry,dz*math.sin(TAU*i/n))) for i in range(n+1)],[th]*(n+1),4,reg,phase=.78,cap=False)
TRUNK=(0,.42,.5,.95)
JOINTS={'body':(0,0,.27),'head':(0,-.01,.535),'arm_l':(.135,0,.475),'arm_r':(-.135,0,.475),'leg_l':(.07,0,.27),'leg_r':(-.07,0,.27)}
P={}; GL={}
# body: a knotty stump, belted with rope, a basket on its back
b=B(); b.tube([(0,0,.20),(0,0,.25),(0,-.012,.34),(0,-.005,.44),(0,0,.52),(0,0,.56)],[.085,.125,.142,.125,.095,.06],9,TRUNK,jit=.05,up=(0,1,0))
bodybvh=BVHTree.FromPolygons([tuple(v) for v in b.v],b.f)
for z in (.262,.288): loop(b,(0,-.004,z),.134,.134,.014,ROPE,12)
b.tube([(.05,-.128,.27),(.056,-.150,.20),(.05,-.146,.13)],[.013,.012,.006],4,ROPE)
for a in (-150,-95,-35,20,75,130,185): # bark skirt
    p=pol(.125,a,.27); q=pol(.150,a+4,.155); b.tube([p,p.lerp(q,.6),q],[.030,.030,.006],4,X['troll'],jit=.1)
b.tube([(0,.175,.27),(0,.18,.29),(0,.19,.47),(0,.19,.49)],[.070,.082,.105,.098],8,ROPE); loop(b,(0,.19,.485),.105,.105,.013,BR,10)
b.tube([(.085,.13,.50),(.095,-.02,.525),(.075,-.105,.45),(.045,-.13,.29)],[.012]*4,4,ROPE); b.tube([(-.085,.13,.50),(-.095,-.02,.525),(-.075,-.105,.45),(-.045,-.13,.29)],[.012]*4,4,ROPE)
P['body']=b; g=B(); rune(g,bodybvh,'othala',0,.375,.036,(.765,.765),.0062,.005); GL['body']=g
# head: a hollow stump with one big eye, brow and lip of wood
b=B(); b.tube([(0,0,.50),(0,-.005,.56),(0,-.01,.66),(0,-.005,.76),(.004,.005,.835),(.008,.01,.86)],[.075,.135,.172,.165,.12,.06],10,TRUNK,jit=.05,up=(0,1,0))
E=Vector((0,-.112,.685)); R=.098
nu,nv=12,7; k=len(b.v)
for j in range(nv+1):
    p=math.pi*j/nv
    for i in range(nu): t=TAU*i/nu+math.pi/2; b.v.append(E+Vector((math.cos(t)*math.sin(p),math.sin(t)*math.sin(p),-math.cos(p)))*R)
for j in range(nv):
    for i in range(nu):
        a=k+j*nu+i; c=k+j*nu+(i+1)%nu; uu=lambda i,j:(.5+.5*i/nu,.5+.25*(.01+.98*j/nv)); b.wound.add(len(b.f)); b.face((a,c,c+nu,a+nu),(uu(i,j),uu(i+1,j),uu(i+1,j+1),uu(i,j+1)))
def lid(a0,a1,r,out,th,n=7):
    b.tube([E+Vector((math.cos(math.radians(a0+(a1-a0)*i/n))*r,-out*math.sin(math.pi*(.18+.64*i/n)),math.sin(math.radians(a0+(a1-a0)*i/n))*r*.92)) for i in range(n+1)],[th*(.35+.65*math.sin(math.pi*(.12+.76*i/n))) for i in range(n+1)],6,BR,jit=.08)
lid(168,12,.096,.062,.040); lid(196,344,.100,.040,.032)
for s,h in ((1,.17),(-1,.13)): # twig horns, like the totem's claws, and leaf ears
    q=Vector((s*.10,.03,.79)); m=q+Vector((s*.075,.01,.065)); t=q+Vector((s*.075,.0,h)); b.tube([q,m,t],[.034,.024,.004],6,BR,jit=.1); b.tube([m,m+Vector((s*.05,.02,.045))],[.013,.003],4,BR)
    e=Vector((s*.155,.015,.67)); b.tube([e,e+Vector((s*.07,.02,.03)),e+Vector((s*.15,.05,.015))],[.018,.036,.003],4,(.02,.02,.2,.2))
for x,l in ((-.05,.035),(.0,.05),(.05,.032)): b.tube([(x,-.135,.572),(x*1.05,-.158,.572+l)],[.013,.002],4,BONE)
P['head']=b
g=B(); n=14; rings=[(0,.112),(.028,.109),(.048,.1005),(.058,.088)]; g.v.append(E+Vector((0,-rings[0][1],0)))
for r_,y_ in rings[1:]:
    for i in range(n): t=TAU*i/n; g.v.append(E+Vector((math.cos(t)*r_,-y_,math.sin(t)*r_)))
UV=lambda p:(.625+(p.x-E.x)/.058*.12,.875+(p.z-E.z)/.058*.12)
for i in range(n): f=(0,1+i,1+(i+1)%n); g.face(f,[UV(g.v[j]) for j in f])
for q in range(2):
    for i in range(n): a=1+q*n+i; c=1+q*n+(i+1)%n; f=(a,a+n,c+n,c); g.face(f,[UV(g.v[j]) for j in f])
GL['head']=g
for s,nm in ((1,'l'),(-1,'r')):
    b=B(); S=Vector((s*.135,0,.475)); H=Vector((s*.215,-.055,.185))
    b.tube([S-Vector((s*.03,0,-.01)),S+Vector((s*.045,0,-.03)),(s*.215,.01,.35),(s*.222,-.03,.24),H],[.040,.044,.031,.038,.030],7,BR,jit=.08)
    loop(b,(s*.221,-.025,.262),.038,.038,.010,ROPE,8)
    for dx,dy in ((-.03,-.012),(.0,-.03),(.03,-.008)): p=H+Vector((dx*.6,dy*.5,0)); b.tube([p,p+Vector((dx*.8,dy-.012,-.045)),p+Vector((dx*.4,dy-.035,-.085))],[.015,.014,.003],4,BR)
    P['arm_'+nm]=b
    b=B(); b.tube([(s*.065,0,.29),(s*.075,-.012,.19),(s*.078,.004,.09),(s*.08,-.005,.02)],[.058,.055,.044,.052],7,BR,jit=.08)
    for a in (-135,-90,-45,90): d=pol(1,a,0); p=Vector((s*.08,-.005,.028)); b.tube([p,p+d*.065+Vector((0,0,-.004)),p+d*.115+Vector((0,0,-.022))],[.030,.024,.006],5,BR)
    P['leg_'+nm]=b
# hats, one per extension
HT={}
def hat(name,col):
    def w(f): b=B(); g=B(); f(b,g); HT[name]=(b,g,col); return f
    return w
@hat('tally',(.3,.95,.85))
def _(b,g):
    b.tube([(0,0,.775),(0,0,.79),(0,.005,.825),(.01,.02,.94),(.03,.05,1.02)],[.165,.195,.155,.070,.006],9,X['copper']); loop(b,(0,.003,.822),.158,.158,.012,ROPE)
@hat('guck',(.45,.9,.2))
def _(b,g):
    b.tube([(0,.0,.80),(0,0,.86)],[.06,.05],7,X['ygg']); b.tube([(0,0,.835),(0,0,.85),(0,0,.90),(0,0,.945),(0,0,.965)],[.10,.195,.165,.085,.01],10,(0,.02,.5,.14))
    for a,r,z,s in ((-110,.145,.905,.03),(-50,.10,.94,.026),(20,.15,.905,.028),(90,.10,.94,.03),(165,.14,.905,.024),(-85,.03,.965,.02)): ball(g,pol(r,a,z),s,X['guck'])
@hat('horn',(.65,.92,1))
def _(b,g):
    loop(b,(0,.0,.80),.150,.150,.022,X['silver'])
    for s in (1,-1): b.tube([(s*.14,.0,.80),(s*.235,.0,.83),(s*.285,-.02,.92),(s*.265,-.04,1.01)],[.042,.036,.024,.003],7,BONE)
    for a,l in ((-90,.13),(-55,.09),(-125,.09)): crystal(g,pol(.13,a,.80),pol(.25,a,1),l,.024,X['ice'])
@hat('drum',(.95,.62,.2))
def _(b,g):
    b.tube([(0,.03,.70),(0,.02,.77),(0,.015,.84),(0,.02,.90),(0,.03,.925)],[.185,.196,.175,.11,.02],10,X['fur'],jit=.08)
    for a in range(-10,200,30): p=pol(.18,a,.72)+Vector((0,.03,0)); b.tube([p,p+pol(.03,a,-.09)],[.036,.004],4,X['fur'])
    for s in (1,-1): b.tube([(s*.12,.02,.85),(s*.20,.0,.90),(s*.21,-.03,.97)],[.030,.022,.003],6,BONE)
    for x in (-.05,0,.05): ball(g,(x,-.168,.80),.014,X['gold_glow'])
@hat('wisp',(.85,.95,1))
def _(b,g):
    loop(b,(0,.0,.81),.145,.145,.018,X['ygg'])
    for s,h in ((1,.26),(-1,.22)):
        q=Vector((s*.09,.02,.81)); m=q+Vector((s*.09,.02,.12)); b.tube([q,m,q+Vector((s*.06,0,h))],[.022,.017,.003],5,X['ygg']); b.tube([m,m+Vector((s*.08,-.02,.07))],[.012,.003],4,X['ygg'])
    ball(g,(0,-.01,.985),.046,X['wisp'],2)
    for p in ((.09,-.05,1.06),(-.11,-.04,.96),(.17,-.03,.95)): ball(g,p,.015,X['wisp'])
@hat('engine',(1,.45,.1))
def _(b,g):
    b.tube([(0,0,.765),(0,0,.79),(0,0,.86),(0,.0,.915),(0,0,.93)],[.176,.178,.160,.09,.02],10,X['blackmetal']); loop(b,(0,0,.785),.178,.178,.016,X['flametal'])
    b.tube([(.05,.05,.89),(.06,.06,1.0),(.06,.06,1.005),(.06,.06,1.03)],[.036,.034,.046,.046],8,X['flametal']); b.tube([(.06,.06,1.024),(.06,.06,1.034)],[.036,.030],8,X['flame'])
    for x in (-.05,0,.05): b.tube([(x,-.172,.83),(x,-.150,.875)],[.012,.010],4,X['flame'])
    g.v+=b.v[-24:]; g.f=[tuple(i-(len(b.v)-24) for i in f) for f in b.f[-18:]]; g.uv=b.uv[-18:]; b.v=b.v[:-24]; b.f=b.f[:-18]; b.uv=b.uv[:-18]
@hat('frost',(.4,.95,1))
def _(b,g):
    loop(b,(0,.0,.80),.150,.150,.024,X['frostwood']); loop(b,(0,.0,.825),.148,.148,.012,ROPE)
    for i in range(7): a=-90+i*360/7; crystal(g,pol(.140,a,.80),pol(.22,a,1),(.20 if i==0 else .15 if i in (1,6) else .10),.027,X['cyan'])
mhat=material('ov_hatglow',1.6)
obs={}
def shift(o,j):
    for v in o.data.vertices: v.co-=Vector(j)
    o.location=j; return o
for n_,b in P.items(): obs[n_]=[shift(b.obj(n_,mbody),JOINTS[n_])]
for n_,g in GL.items(): obs[n_].append(shift(nofix(g,n_+'_glow',miris) if n_=='body' else nofix(g,n_+'_glow',miris),JOINTS[n_]))
hats={n_:[shift(b.obj('hat_'+n_,mbody),JOINTS['head'])]+([shift(g.obj('hat_'+n_+'_glow',mhat),JOINTS['head'])] if g.v else []) for n_,(b,g,_) in HT.items()}
# the torch it holds after dark, standing on its grip
b=B(); g=B(); b.tube([(0,0,-.10),(0,0,.06),(0,0,.17)],[.014,.017,.021],6,BR,jit=.08); b.tube([(0,0,.14),(0,0,.16),(0,0,.215),(0,0,.23)],[.022,.036,.038,.024],7,ROPE)
for a,l,w in ((0,.17,.030),(130,.12,.024),(250,.13,.024)): crystal(g,pol(.012,a,.205),pol(.10,a,1),l,w,X['flame'])
torch=[b.obj('torch',mbody),g.obj('torch_glow',mhat)]
export([o for l in obs.values() for o in l]+[o for l in hats.values() for o in l]+torch,'minion')
# hats without a station: three trades, and the odd ones for jobs nobody can place. The mod carries these itself (pack_hats).
FIRST=len(HT)
def block(b,c,h,reg,yaw=0): # a box: centre, half sizes
    k=len(b.v); u0,v0,u1,v1=reg; r=Matrix.Rotation(math.radians(yaw),3,'Z')
    for z in (-1,1):
        for x,y in ((-1,-1),(1,-1),(1,1),(-1,1)): b.v.append(Vector(c)+r@Vector((x*h[0],y*h[1],z*h[2])))
    for f in ((3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)): b.face(tuple(k+i for i in f),((u0,v0),(u1,v0),(u1,v1),(u0,v1)))
def gem(b,c,r,reg,d=(0,0,1),n=6): # a cut stone: table, girdle and point, facing d
    c=Vector(c); d=Vector(d).normalized(); b.tube([c-d*r*.75,c,c+d*r*.4],[r*.08,r,r*.55],n,reg)
@hat('jewel',(1,.40,.80))
def _(b,g):
    b.tube([(0,0,.775),(0,0,.80),(0,.005,.865),(0,.01,.905),(0,.01,.92)],[.166,.164,.135,.07,.01],10,X['troll']); loop(b,(0,0,.79),.164,.164,.020,X['gold'],14)
    for a,n_ in ((-20,'guck'),(20,'flame'),(65,'ice'),(115,'guck'),(160,'flame'),(200,'ice')): d=pol(1,a,0); gem(g,pol(.172,a,.795),.024,X[n_],d)
    b.tube([(0,.01,.905),(0,.01,.925),(0,.01,.945)],[.040,.030,.052],8,X['gold']); gem(g,(0,.01,.985),.068,X['cyan'],n=8)
    # the loupe, folded up over the eye
    b.tube([(.15,-.07,.80),(.135,-.17,.835),(.085,-.205,.86)],[.011]*3,5,X['gold']); c=Vector((.02,-.20,.87)); d=Vector((0,-.8,.35)).normalized(); sd=Vector((1,0,0)); up=d.cross(sd)
    b.tube([c+(sd*math.cos(TAU*i/12)+up*math.sin(TAU*i/12))*.056 for i in range(13)],[.013]*13,5,X['gold'],cap=False); g.tube([c-d*.006,c+d*.006],[.050,.046],12,X['ice'])
@hat('cook',(1,.85,.55))
def _(b,g):
    b.tube([(0,0,.775),(0,0,.785),(0,.005,.885),(0,.005,.89)],[.150,.160,.150,.14],12,BONE); loop(b,(0,0,.790),.163,.163,.010,X['copper'],12)
    ball(b,(0,.005,.965),.115,BONE,2,(1,1,.75))
    for i in range(7): a=20+i*360/7; ball(b,pol(.112,a,.955+.018*(i%2))+Vector((0,.005,0)),.078,BONE,1,(1,1,.95))
    b.tube([(.155,-.045,.80),(.185,-.055,.90),(.195,-.06,1.03)],[.010,.010,.008],5,X['ygg']); ball(b,(.198,-.062,1.055),.034,X['ygg'],1,(1,.55,1.25)) # a wooden spoon in the band
@hat('smith',(1,.30,.18))
def _(b,g):
    b.tube([(0,0,.775),(0,0,.795),(0,.005,.845),(0,.01,.862)],[.168,.166,.125,.05],10,X['fur'],jit=.05); loop(b,(0,0,.785),.170,.170,.013,ROPE,12)
    I=X['iron']; b.tube([(0,.0,.850),(0,0,.872),(0,0,.905),(0,0,.935)],[.112,.098,.055,.085],4,I,phase=.785); block(b,(0,0,.965),(.105,.062,.036),I)
    b.tube([(-.10,0,.968),(-.17,0,.978),(-.245,0,.992)],[.056,.040,.006],6,I); block(b,(.125,0,.982),(.040,.045,.018),I)
    g.tube([(-.015,-.10,1.009),(.03,.085,1.009)],[.015,.015],4,X['flame'],phase=.78) # still hot
    b.tube([(.03,.08,1.009),(.055,.18,1.009)],[.012,.011],4,X['blackmetal'],phase=.78)
@hat('riddle',(.72,.48,1))
def _(b,g):
    b.tube([(0,0,.775),(0,0,.80),(0,.005,.86),(0,.01,.885)],[.166,.163,.115,.02],10,X['skin']); loop(b,(0,0,.785),.166,.166,.014,ROPE,12)
    b.tube([(0,.01,.87),(.012,.01,.91),(-.008,.01,.94),(.004,.01,.965)],[.008]*4,5,X['blackmetal']) # on a bent wire
    ball(g,(.004,.005,.985),.024,X['gold_glow'],1)
    pts=[(math.cos(math.radians(a))*.055,math.sin(math.radians(a))*.055) for a in (170,130,90,50,10,-30,-65)]
    g.tube([Vector((.004+x,.005,1.125+z)) for x,z in pts]+[Vector((.004,.005,1.055)),Vector((.004,.005,1.025))],[.013]+[.018]*7+[.015],6,X['gold_glow'])
@hat('bucket',(.72,.48,1))
def _(b,g):
    r=Matrix.Rotation(math.radians(9),3,'Y')@Matrix.Rotation(math.radians(-7),3,'X'); o=Vector((0,.01,.785)); k=lambda p:o+r@Vector(p)
    b.tube([k((0,0,0)),k((0,0,.005)),k((0,0,.235)),k((0,0,.24))],[.165,.176,.128,.12],10,X['ygg'])
    for z,q in ((.03,.174),(.195,.139)): b.tube([k(pol(q,i*30,z)) for i in range(13)],[.012]*13,4,X['iron'],phase=.78,cap=False)
    b.tube([k(pol(.180,180,.02)),k((-.185,-.09,-.012)),k((-.10,-.195,-.01)),k((.0,-.225,.0)),k((.10,-.195,-.01)),k((.185,-.09,-.012)),k(pol(.180,0,.02))],[.007]*7,4,X['iron'])
@hat('nest',(.72,.48,1))
def _(b,g):
    for i,(q,z,t) in enumerate(((.150,.800,.030),(.168,.832,.030),(.176,.862,.024))): b.tube([pol(q*(1+.06*math.sin(i*2+j*2.3)),j*30,z+.010*math.sin(j*1.9+i)) for j in range(12)]+[pol(q*(1+.06*math.sin(i*2)),0,z+.010*math.sin(i))],[t]*13,5,(X['ygg'],ROPE,X['ygg'])[i],cap=False)
    b.tube([(0,0,.80),(0,0,.835),(0,0,.840)],[.15,.155,.02],10,X['ygg'])
    for i in range(11): a=i*33+7; p=pol(.16,a,.835+.02*(i%3)); d=pol(1,a+70-35*(i%3),.25*(i%4)); b.tube([p-d*.05,p+d*.075],[.009,.002],4,X['ygg'] if i%2 else BR)
    ball(b,(-.055,-.045,.885),.052,BONE,1,(.85,.85,1.15)); ball(b,(.055,-.02,.882),.050,BONE,1,(.85,.85,1.15)); ball(g,(-.005,.065,.888),.052,X['teal'],1,(.85,.85,1.15))
@hat('whirl',(.72,.48,1))
def _(b,g):
    n=12; rr=[(.775,.168),(.80,.167),(.845,.145),(.885,.095),(.905,.012)] # a cap of six coloured wedges
    for i in range(6):
        reg=(X['flametal'],X['gold'],X['troll'])[i%3]; k=len(b.v)
        for z,q in rr:
            for j in range(3): b.v.append(pol(q,i*60+j*30,z))
        for y in range(4):
            for j in range(2): a=k+y*3+j; u=lambda j,y:(reg[0]+(reg[2]-reg[0])*j/2,reg[1]+(reg[3]-reg[1])*y/4); b.wound.add(len(b.f)); b.face((a,a+1,a+4,a+3),(u(j,y),u(j+1,y),u(j+1,y+1),u(j,y+1)))
    loop(b,(0,0,.780),.168,.168,.012,ROPE,12)
    b.tube([(0,0,.89),(0,0,.965)],[.010,.008],5,X['blackmetal']); ball(g,(0,0,.975),.022,X['gold_glow'],1)
    for s in (1,-1): # two blades, twisted
        k=len(b.v); w=.034; q=lambda x,y,z: b.v.append(Matrix.Rotation(math.radians(28),3,'Z')@Vector((x,y,z)))
        for x,h in ((.015,.012),(.09,w),(.165,w),(.185,.012)):
            for y,z in ((-h,-.4*h*s),(h,.4*h*s)):
                for t in (.004,-.004): q(s*x,y,.965+z+t)
        R_=X['flametal']; uv=((R_[0],R_[1]),(R_[2],R_[1]),(R_[2],R_[3]),(R_[0],R_[3]))
        for i in range(3):
            a=k+i*4
            for f in ((a,a+2,a+6,a+4),(a+1,a+5,a+7,a+3),(a,a+4,a+5,a+1),(a+2,a+3,a+7,a+6)): b.face(f,uv)
        b.face((k,k+1,k+3,k+2),uv); b.face((k+12,k+14,k+15,k+13),uv)
@hat('fish',(.72,.48,1))
def _(b,g):
    z=.905; xs=[(-.235,.012),(-.215,.045),(-.15,.075),(-.06,.090),(.04,.080),(.13,.048),(.19,.022),(.20,.018)]; k=len(b.v); n=8; S_=X['silver']; T_=X['troll']
    for x,q in xs: # flopped over the head, tail up; blue above and pale below
        for i in range(n): a=TAU*(i+.5)/n; b.v.append(Vector((x,math.cos(a)*q*.72,z-.9*x*x+(.12*max(0,x)**.5 if x>.1 else 0)*.5+math.sin(a)*q)))
    for j in range(len(xs)-1):
        for i in range(n):
            a=k+j*n+i; c=k+j*n+(i+1)%n; R_=T_ if i in (0,1,2) else S_; w0=(i%4)/4; u=lambda di,dj:(R_[0]+(R_[2]-R_[0])*(j+dj)/7,R_[1]+(R_[3]-R_[1])*(w0+di/4)); b.face((a,c,c+n,a+n),(u(0,0),u(1,0),u(1,1),u(0,1)))
    b.face(tuple(k+i for i in range(n))[::-1],((S_[0],S_[1]),)*n)
    e=b.v[-1].z; t=Vector((.195,0,e+.0))
    for dz in (.095,-.055): b.tube([t,t+Vector((.05,0,dz*.55)),t+Vector((.105,0,dz))],[.020,.030,.004],4,T_)
    b.tube([(-.05,0,z+.075),(-.01,0,z+.125),(.06,0,z+.10)],[.030,.022,.004],4,T_)
    for s in (1,-1): ball(g,(-.175,s*.052,z-.004),.017,X['gold_glow'],1); b.tube([(-.08,s*.055,z-.03),(-.03,s*.10,z-.07)],[.028,.006],4,T_)
def pack_hats(path,names):
    """The hats in the mod's own small format, in Unity's axes (-x, z, -y) around the head's joint. Base/HatMeshes.cs reads it."""
    import struct
    with open(path,'wb') as f:
        f.write(struct.pack('<B',len(names)))
        for n_ in names:
            vs=[];at={};tris=[]
            for o in hats[n_]:
                me=o.data; me.calc_loop_triangles(); uv=me.uv_layers[0].data; idx=[]
                for t in me.loop_triangles:
                    for l in reversed(t.loops): # mirrored, so the other way round
                        c=me.vertices[me.loops[l].vertex_index].co; m=me.corner_normals[l].vector; w=uv[l].uv
                        key=(*(round(q*20000) for q in (-c.x,c.z,-c.y)),*(round(q*127) for q in (-m.x,m.z,-m.y)),*(round(min(max(q,0),1)*65535) for q in w))
                        idx.append(at.setdefault(key,len(at)))
                        if len(at)>len(vs): vs.append(key)
                tris.append(idx)
            tris+=[[]]*(2-len(tris)); f.write(struct.pack('<HHH',len(vs),len(tris[0]),len(tris[1])))
            for k in vs: f.write(struct.pack('<3h3b2H',*k))
            for t in tris: f.write(struct.pack('<%dH'%len(t),*t))
            print('hat',n_,len(vs),'vertices',(len(tris[0])+len(tris[1]))//3,'tris')
hats.update({n_:[shift(b.obj('hat_'+n_,mbody),JOINTS['head'])]+([shift(g.obj('hat_'+n_+'_glow',mhat),JOINTS['head'])] if g.v else []) for n_,(b,g,_) in list(HT.items())[FIRST:]})
pack_hats(os.path.join(OUT,'hats'),list(HT)[FIRST:])
if RENDER:
    def clone(o,tint=None):
        c=o.copy(); c.hide_render=False; bpy.context.collection.objects.link(c)
        if tint and o.data.materials[0]==miris:
            m=miris.copy(); m.node_tree.nodes['Mix'].inputs['B'].default_value=(*lin(tint),1); c.data=o.data.copy(); c.data.materials[0]=m
        return c
    def make(hatname,x,y,yaw,pose):
        """pose: part -> (pitch, roll, yaw) in degrees; 'z' lifts the body"""
        root=bpy.data.objects.new('r',None); bpy.context.collection.objects.link(root); root.location=(x,y,pose.get('z',0)); root.rotation_euler=(math.radians(pose.get('lean',0)),0,math.radians(yaw))
        out=[root]; col=HT[hatname][2] if hatname else (.35,.75,1)
        for n_,l in list(obs.items())+([('head',hats[hatname])] if hatname else []):
            for o in l:
                c=clone(o,col); c.parent=root; c.rotation_euler=[math.radians(a) for a in pose.get(n_,(0,0,0))]; out.append(c)
        return out
    for l in list(obs.values())+list(hats.values())+[torch]:
        for o in l: o.hide_render=True
    light=stage(24)
    want=sys.argv[3:] or ['lineup','hero','back','run']
    names=['tally','guck','horn','drum','wisp','engine','frost']
    POSES=[{'arm_l':(-10,0,0),'head':(0,0,12)},{'arm_r':(-150,20,0),'head':(0,8,-10)},{'arm_l':(15,0,0),'arm_r':(-20,0,0)},{'arm_l':(0,-25,0),'arm_r':(0,25,0),'head':(6,0,0)},{'arm_r':(-20,0,0),'head':(-8,0,15)},{'arm_l':(-140,-15,0),'head':(0,-8,5)},{'head':(0,6,-14)}]
    if 'lineup' in want:
        t=[o for i,n_ in enumerate(names) for o in make(n_,(i-3)*.72,0,(i-3)*-3,POSES[i])]
        shoot('lineup',(0,-6.9,1.25),(0,0,.52),44,(2000,680))
        for o in t: o.hide_render=True
    if 'hats' in want: # the ones without a station
        new=list(HT)[FIRST:]
        for row,(w,yaw) in enumerate((('hats',0),('hats_side',55))):
            t=[o for i,n_ in enumerate(new) for o in make(n_,(i-3.5)*.72,0,yaw+(i-3.5)*-3,{})]
            shoot(w,(0,-7.6,1.35),(0,0,.62),44,(2200,680))
            for o in t: o.hide_render=True
    if 'hero' in want:
        t=make('tally',-.42,0,18,{'arm_r':(-35,10,0),'arm_l':(20,0,0),'leg_l':(-15,0,0),'leg_r':(15,0,0)})+make('engine',.42,.1,-20,{'arm_l':(-155,-10,0),'head':(-6,0,0)})
        shoot('hero',(0,-3.0,.95),(0,0,.52),62,(1400,1050))
        for o in t: o.hide_render=True
    if 'back' in want:
        t=make('drum',-.42,0,150,{})+make('frost',.42,0,60,{}); shoot('back',(0,-3.0,.95),(0,0,.52),62,(1000,750))
        for o in t: o.hide_render=True
    frames=[w for w in want if w.startswith('run')]   # run0..run9: one stride, for a preview GIF
    if frames: bpy.context.scene.cycles.samples=14
    for f in frames:
        f=int(f[3:]); a=TAU*f/10; s=math.sin(a)*48; h=.03*abs(math.cos(a)); t=[]
        t+=make('horn',-.45,0,62,{'leg_l':(s,0,0),'leg_r':(-s,0,0),'arm_l':(-s*.9,0,0),'arm_r':(s*.9,0,0),'body':(8,0,s*.12),'head':(4,0,-s*.1),'z':h})
        t+=make('tally',.45,0,62,{'leg_l':(s,0,0),'leg_r':(-s,0,0),'arm_l':(-72,0,-14),'arm_r':(-72,0,14),'body':(5,0,s*.1),'z':h})
        c=B(); c.tube([(-.17,0,0),(.17,0,0)],[.055,.055],4,X['copper'],phase=.78); o=c.obj('bar',mbody); o.location=(.45+.883*.335,-.469*.335,.455+h); o.rotation_euler=(0,0,math.radians(62)); t.append(o)
        shoot('run%d'%f,(0,-3.4,.95),(0,0,.55),56,(720,450))
        for o in t: o.hide_render=True
