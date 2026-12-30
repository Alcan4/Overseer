"""Builds the Overseer's seven extensions: python3 build_stations.py <outdir> [render [names]]   ('icons' instead of names: only the hammer icons)
Each has two meshes, body and glow, all on the shared atlas: two draw calls, two shared materials.
The glow is in the colour of the station's biome (TierLight in OverseerTotem.cs), except the drum's gold runes."""
from common import *
TAU=2*math.pi
def pol(r,deg,z): a=math.radians(deg); return Vector((math.cos(a)*r,math.sin(a)*r,z))
def lathe(b,prof,n,reg,c=(0,0),jit=0,phase=0,wrapv=1): b.tube([(c[0],c[1],z) for z,_ in prof],[r for _,r in prof],n,reg,jit=jit,up=(0,1,0),phase=phase,wrapv=wrapv)
def ring(b,p,d,r,h,n,reg,t=.012):
    """A metal band of height h around the axis d."""
    p=Vector(p); d=Vector(d).normalized()
    b.tube([p-d*h/2,p-d*(h/2-.004),p+d*(h/2-.004),p+d*h/2],[r-t,r,r,r-t],n,reg)
def box(b,c,ax,ay,az,reg):
    """Half-extent vectors ax, ay, az around c."""
    c=Vector(c); ax=Vector(ax); ay=Vector(ay); az=Vector(az); u0,v0,u1,v1=reg
    for a,s,t in ((ax,ay,az),(ay,az,ax),(az,ax,ay)):
        for g in (1,-1):
            k=len(b.v); q=[c+a*g-s-t,c+a*g+s-t,c+a*g+s+t,c+a*g-s+t]; b.v+=q; f=[k,k+1,k+2,k+3]; uv=[(u0,v0),(u1,v0),(u1,v1),(u0,v1)]
            if g*(a.cross(s).dot(t))<0: f.reverse(); uv.reverse()
            b.wound.add(len(b.f)); b.face(tuple(f),tuple(uv))
def ball(b,c,r,reg,sub=1,sq=(1,1,1),jit=0):
    bm=bmesh.new(); bmesh.ops.create_icosphere(bm,subdivisions=sub,radius=1); k=len(b.v); u0,v0,u1,v1=reg
    for v in bm.verts: b.v.append(Vector(c)+Vector((v.co.x*sq[0],v.co.y*sq[1],v.co.z*sq[2]))*r*(1+(rng.random()-.5)*jit))
    for f in bm.faces: b.face(tuple(k+v.index for v in f.verts),tuple((u0+(u1-u0)*(.5+.48*(v.co.x+v.co.y)/1.5),v0+(v1-v0)*(.5+.48*v.co.z)) for v in f.verts))
    bm.free()
def crystal(b,p,d,l,r,reg,n=5):
    p=Vector(p); d=Vector(d).normalized(); b.tube([p,p+d*l*.72,p+d*l],[r*.8,r,r*.06],n,reg,phase=rng.random())
def roots(b,reg,n,r0,ln,a0=0,w=.05,h=.26):
    for k in range(n):
        a=a0+360*k/n+rng.uniform(-10,10); L=ln*rng.uniform(.88,1.1); s=(pol(1,a+90,0))*rng.choice((-.05,.05))
        b.tube([pol(r0*.6,a,h),pol(r0*1.1,a,h*.55),pol(L*.62,a,h*.2)+s*.5,pol(L*.9,a,.02)+s,pol(L*1.15,a,-.06)+s*2],[w,w*1.25,w,w*.75,w*.3],6,reg,jit=.1)
def stones(b,pts,reg=STONE):
    for a,r,s in pts: ball(b,pol(r,a,s*.2),s,reg,1,(1.2,1,.8),.3)
TRUNK=(0,0,.5,1); PALE=(.19,.46,.31,.72)
def rope_turns(b,c,r,z0,turns,pitch,th=.016,n=10):
    pts=[Vector((c[0]+math.cos(TAU*i/n)*(r+th*.5),c[1]+math.sin(TAU*i/n)*(r+th*.5),z0+pitch*i/n)) for i in range(int(n*turns)+1)]
    b.tube(pts,[th]*len(pts),4,ROPE,phase=.78)

def tally():
    b=B(); g=B()
    prof=[(-.1,.17),(.08,.15),(.35,.122),(.75,.115),(1.15,.112),(1.45,.12)]
    lathe(b,prof,9,TRUNK,jit=.05); bvh=BVHTree.FromPolygons([tuple(v) for v in b.v],b.f)
    roots(b,BR,4,.13,.34,20); stones(b,[(-70,.26,.07),(100,.28,.08),(200,.27,.06)])
    # copper cap and bands
    lathe(b,[(1.43,.13),(1.45,.155),(1.50,.155),(1.53,.12),(1.72,.018)],9,X['copper'])
    ring(b,(0,0,1.22),(0,0,1),.128,.06,9,X['copper']); ring(b,(0,0,.44),(0,0,1),.135,.06,9,X['copper'])
    # cross beam, a troll hide on one side and tally boards on the other
    b.tube([(-.47,0,1.325),(-.2,.0,1.34),(.2,0,1.335),(.47,0,1.35)],[.026,.034,.034,.026],6,BR,jit=.08)
    rope_turns(b,(0,0),.118,1.29,2,.03)
    W=5; k=len(b.v); u0,v0,u1,v1=X['troll']; drop=[.40,.52,.44,.57,.42]
    for side in (-1,1):
        for i in range(W):
            x=-.44+.27*i/(W-1)
            for j,(z,y) in enumerate(((1.378,0),(1.345,.04),(1.18,.045),(1.345-drop[i]*(1 if side<0 else .7),.035+.01*(i%2)))): b.v.append(Vector((x+.012*math.sin(j*2+i),side*y,z)))
    # the cloth is seen from both sides: a second sheet, just behind the first and facing the other way
    for s in range(2):
        o=k+s*W*4; n=(b.v[o+5]-b.v[o+1]).cross(b.v[o+2]-b.v[o+1]); sg=1 if n.y>0 else -1
        b.v+=[v+Vector((0,-sg*.004,0)) for v in b.v[o:o+W*4]]
    for s in range(2):
        for i in range(W-1):
            for j in range(3):
                a=k+s*W*4+i*4+j; f=(a,a+4,a+5,a+1); uv=tuple((u0+(u1-u0)*ii/(W-1),v1-(v1-v0)*jj/3) for ii,jj in ((i,j),(i+1,j),(i+1,j+1),(i,j+1)))
                for q,w in ((f,uv),(tuple(x+W*8 for x in f[::-1]),uv[::-1])): b.wound.add(len(b.f)); b.face(q,w)
    for x,l,h in ((.215,.10,.15),(.315,.15,.13),(.41,.08,.16)):
        b.tube([(x,0,1.335),(x,-.004,1.335-l)],[.007,.007],4,ROPE)
        box(b,(x,0,1.335-l-h),(.038,.004,0),(0,.013,0),(0,0,h),PALE)
        for i in range(3): box(g,(x,-.014,1.335-l-h*(.45+.4*i)),(.024,.003,0),(0,.003,0),(0,0,.006),X['teal'])
    # tally marks: fives, scored into the bared wood
    for row,z in enumerate((1.06,.90,.74,.58)):
        n=(5,5,5,3)[row]; m=[((-.75+.5*i,-1),(-.75+.5*i+rng.uniform(-.08,.08),1)) for i in range(min(n,4))]
        if n==5: m.append(((-1.15,-.55),(1.15,.6)))
        G['t']=m; rune(g,bvh,'t',0,z,.052,((X['teal'][0]+X['teal'][2])/2,(X['teal'][1]+X['teal'][3])/2),.0065,.006)
    return b,g
def guck():
    b=B(); g=B(); I=X['iron']
    P=[(-.14,0,-.1),(-.13,0,.12),(-.17,.02,.5),(-.22,0,.9),(-.18,-.02,1.28),(-.05,0,1.58),(.12,0,1.70),(.25,0,1.62),(.27,0,1.53)]
    b.tube(P,[.13,.11,.085,.078,.07,.06,.048,.032,.018],8,(0,0,.5,1),jit=.1,up=(0,1,0),wrapv=.38)
    for i,d in ((3,(-.8,.2,.75)),(4,(-.9,-.3,.6)),(5,(-.3,.4,1))):
        p=Vector(P[i]); d=Vector(d).normalized(); b.tube([p,p+d*.13,p+d*.22+Vector((0,0,.06))],[.034,.022,.005],5,BR,jit=.1)
    sub=B(); roots(sub,BR,5,.11,.33,30); b_off=len(b.v); b.v+=[v+Vector((-.13,0,0)) for v in sub.v]; b.f+=[tuple(i+b_off for i in f) for f in sub.f]; b.uv+=sub.uv
    stones(b,[(-125,.36,.07),(20,.34,.06)])
    # iron lantern on a chain
    c=Vector((.27,0,0))
    for i in range(3): box(b,c+Vector((0,0,1.525-.034*i)),(.011,0,0) if i%2 else (.004,0,0),(0,.004,0) if i%2 else (0,.011,0),(0,0,.021),I)
    lathe(b,[(1.27,.145),(1.285,.165),(1.31,.16),(1.40,.05),(1.44,.02)],8,I,(c.x,0)); lathe(b,[(.82,.05),(.86,.13),(.885,.15),(.90,.145)],8,I,(c.x,0))
    for k in range(8): b.tube([c+pol(.135,45*k,.89),c+pol(.168,45*k,1.08),c+pol(.142,45*k,1.285)],[.0095]*3,4,I)
    ring(b,c+Vector((0,0,1.08)),(0,0,1),.177,.022,12,I,.02)
    ball(g,c+Vector((0,0,1.05)),.118,X['guck'],2,(1,1,1.18),.16)
    # guck seeping down the bark and pooling at the foot
    for x,y,z,r,s in ((-.13,-.075,1.24,.040,1.7),(-.20,-.085,.95,.050,1.9),(-.155,-.095,.60,.045,2.2),(-.24,-.06,.70,.034,1.6),(-.10,-.125,.24,.045,1.6)): ball(g,(x,y,z),r,X['guck'],2,(1,.7,s),.05)
    ball(g,(.12,-.20,.0),.15,X['guck'],2,(1.3,.9,.16),.1)
    return b,g
def horn():
    b=B(); g=B(); S_=X['silver']
    # two crossed trestles
    for x in (-.24,.27):
        top=.86 if x<0 else 1.02
        for s in (-1,1): b.tube([(x+.02*s,s*.27,-.08),(x+.02*s,s*.13,top*.48),(x+.02*s,-s*.045,top*.9),(x+.02*s,-s*.17,top*1.22)],[.05,.046,.04,.022],6,BR,jit=.12)
        rope_turns(b,(x,0),.062,top*.73,2,.03,.015,8)
    b.tube([(-.30,0,.38),(.33,0,.42)],[.03,.03],6,BR,jit=.1)
    # the horn, silver-bound
    P=[Vector(p) for p in ((-.56,0,1.13),(-.46,0,1.02),(-.27,0,.93),(-.02,0,.93),(.22,0,1.04),(.38,0,1.24),(.45,0,1.46))]; R_=[.030,.044,.068,.094,.125,.160,.205]
    b.tube(P,R_,10,BONE,jit=.03,wrapv=1); H=BVHTree.FromPolygons([tuple(v) for v in b.v[-70:]],[tuple(i-(len(b.v)-70) for i in f) for f in b.f[-61:] if min(f)>=len(b.v)-70])
    for i,h in ((1,.05),(3,.06),(5,.06)): ring(b,P[i],P[i+1]-P[i-1],R_[i]+.012,h,10,S_)
    ring(b,P[0],P[1]-P[0],.042,.03,8,S_); d=(P[6]-P[5]).normalized(); ring(b,P[6],d,.222,.05,10,S_,.02)
    # frost breaking out of the bell and at its feet
    e=P[6]+d*.01; s=Vector((d.z,0,-d.x)); t=Vector((0,1,0))
    for a,r,l,w in ((0,0,.30,.06),(60,.10,.20,.045),(150,.11,.24,.05),(235,.10,.17,.042),(310,.11,.22,.045)):
        o=s*math.cos(math.radians(a))*r+t*math.sin(math.radians(a))*r; crystal(g,e+o-d*.04,d+o*2.6,l,w,X['ice'])
    for x,y,l,w,dx,dy in ((-.02,-.12,.34,.055,-.1,-.2),(.09,-.06,.24,.045,.45,-.1),(-.12,-.05,.22,.045,-.5,-.1),(.03,.08,.27,.05,.1,.4),(-.06,-.21,.15,.035,-.3,-.7)): crystal(g,(x,y,-.03),(dx,dy,1),l,w,X['ice'])
    rune(g,H,'algiz',-.02,.935,.052,((X['ice'][0]+X['ice'][2])/2,X['ice'][1]*.3+X['ice'][3]*.7),.0075,.007)
    stones(b,[(-120,.26,.07),(-20,.36,.06),(80,.24,.07)]); return b,g
def drum():
    b=B(); g=B(); M=X['blackmetal']; F=X['fur']
    lathe(b,[(.14,.30),(.17,.33),(.36,.385),(.56,.395),(.76,.37),(.90,.345)],12,(0,.45,.5,1),wrapv=.35,phase=TAU/24); bvh=BVHTree.FromPolygons([tuple(v) for v in b.v],b.f)
    for k in range(3): p=pol(.25,90+120*k,0); b.tube([p*1.2+Vector((0,0,-.05)),p+Vector((0,0,.2))],[.055,.065],6,BR,jit=.1)
    ring(b,(0,0,.23),(0,0,1),.372,.055,12,M); ring(b,(0,0,.70),(0,0,1),.396,.055,12,M)
    # the stretched skin over a lox fur collar
    n=14; k=len(b.v); u0,v0,u1,v1=X['skin']; cu,cv=(u0+u1)/2,(v0+v1)/2; ru,rv=(u1-u0)/2,(v1-v0)/2
    for r,z in ((.375,.90),(.350,.955),(.30,.965)):
        for i in range(n): b.v.append(pol(r,360*i/n,z))
    b.v.append(Vector((0,0,.955)))
    U=lambda i,r:(cu+ru*r/.375*math.cos(TAU*i/n),cv+rv*r/.375*math.sin(TAU*i/n))
    for i in range(n):
        j=(i+1)%n
        for q,(ra,rb) in enumerate(((.375,.35),(.35,.30))): b.face((k+q*n+i,k+q*n+j,k+q*n+n+j,k+q*n+n+i),(U(i,ra),U(j,ra),U(j,rb),U(i,rb)))
        b.face((k+2*n+i,k+2*n+j,k+3*n),(U(i,.3),U(j,.3),(cu,cv)))
    m=26; k=len(b.v); fu=lambda i:F[0]+(F[2]-F[0])*((i%13)/13)
    for i in range(m):
        a=360*i/m; lo=.77-(.085 if i%2 else .0)-rng.uniform(0,.03)
        b.v+=[pol(.355,a,.935),pol(.425,a,.905),pol(.435,a,.85),pol(.405,a,lo),pol(.36,a,.84)]
    for i in range(m):
        j=(i+1)%m
        for q in range(4): b.face((k+i*5+q+1,k+j*5+q+1,k+j*5+q,k+i*5+q),((fu(i),F[3]-(F[3]-F[1])*(q+1)/4),(fu(i)+.018,F[3]-(F[3]-F[1])*(q+1)/4),(fu(i)+.018,F[3]-(F[3]-F[1])*q/4),(fu(i),F[3]-(F[3]-F[1])*q/4)))
    for i in range(12): # lacing
        a=30*i+15
        if 230<a<310: continue
        b.tube([pol(.41,a,.80),pol(.408,a+7.5,.50),pol(.378,a+15,.25)],[.009]*3,3,ROPE); b.tube([pol(.41,a+30,.80),pol(.408,a+22.5,.50),pol(.378,a+15,.25)],[.009]*3,3,ROPE)
    for s in (-1,1): # lox horns
        b.tube([(s*.33,0,.46),(s*.45,-.02,.44),(s*.565,-.05,.54),(s*.595,-.07,.72),(s*.54,-.08,.90)],[.066,.062,.05,.034,.006],7,BONE,jit=.04); ring(b,(s*.42,-.012,.443),(s,0,-.1),.078,.05,8,M)
    b.tube([(-.24,-.14,.99),(.20,.10,1.00)],[.016,.018],5,BR); ball(b,(.24,.12,1.01),.062,F,1,(1,1,1),.15)
    p=X['gold_glow']; uv=((p[0]+p[2])/2,p[1]*.15+p[3]*.85)
    G['ehwaz']=[((-.7,-1),(-.7,1)),((.7,-1),(.7,1)),((-.7,1),(0,.35)),((.7,1),(0,.35))]; G['fehu']=[((-.4,-1),(-.4,1)),((-.4,.35),(.6,1)),((-.4,-.2),(.6,.45))]
    rune(g,bvh,'ehwaz',0,.47,.098,uv,.014,.008); rune(g,bvh,'fehu',-.205,.47,.075,uv,.011,.008); rune(g,bvh,'fehu',.205,.47,.075,uv,.011,.008)
    stones(b,[(-60,.40,.06),(60,.42,.07),(190,.42,.06)]); return b,g
def wisp():
    b=B(); g=B(); K=X['blackstone']
    lathe(b,[(-.08,.38),(.10,.37),(.13,.34)],6,K,phase=TAU/12); lathe(b,[(.12,.28),(.26,.27),(.30,.23)],6,K,phase=TAU/12)
    for k in range(4): # yggdrasil roots winding up and opening around the wisp
        a0=75+90*k; pts=[]; rad=[]; top=1.62+.13*(k%2)+.05*(k==1)
        for z,r,w,da in ((.02,.36,.050,-28),(.20,.27,.060,0),(.45,.125,.058,45),(.72,.075,.054,95),(.97,.105,.050,140),(1.15,.200,.044,165),(1.36,.250,.034,182),(top-.10,.205,.022,196),(top,.125,.006,206)): pts.append(pol(r,a0+da,z)); rad.append(w)
        b.tube(pts,rad,6,X['ygg'],jit=.1); q=pts[6]; b.tube([q,Vector((q.x*1.25,q.y*1.25,q.z+.07)),Vector((q.x*1.33,q.y*1.33,q.z+.19))],[.022,.014,.004],4,X['ygg'])
    ball(g,(0,0,1.36),.135,X['wisp'],2)
    for x,y,z,r in ((.13,-.17,1.62,.026),(-.19,-.10,1.13,.022),(.03,.16,1.80,.030),(-.07,-.12,1.76,.018),(.22,.02,.90,.02)): ball(g,(x,y,z),r,X['wisp'],1)
    stones(b,[(-20,.46,.05),(150,.45,.06)],K); return b,g
def engine():
    b=B(); g=B(); K=X['blackstone']; M=X['blackmetal']; L=X['flametal']
    lathe(b,[(-.08,.42),(.10,.42),(.14,.36),(.45,.375),(.78,.36),(.90,.29),(.99,.17)],8,K,phase=TAU/16,jit=.02)
    for z,r in ((.16,.378),(.70,.383)): ring(b,(0,0,z),(0,0,1),r,.05,16,M)
    # the glowing mouth, framed and barred
    y=-.368; k=len(g.v); p=X['flame']; arch=[(-.15,.24),(.15,.24),(.15,.46),(.09,.565),(0,.60),(-.09,.565),(-.15,.46)]
    g.v+=[Vector((x,y-.012,z)) for x,z in arch]; g.face(tuple(range(k,k+7)),tuple((p[0]+(p[2]-p[0])*(x/.3+.5),p[3]-(p[3]-p[1])*(z-.24)/.36) for x,z in arch))
    fr=[Vector((x*1.12,y-.012,z if z>.3 else .225)) for x,z in arch]
    for i in range(7): b.tube([fr[i],fr[(i+1)%7]],[.026,.026],5,M)
    for x in (-.075,0,.075): b.tube([(x,y-.026,.23),(x,y-.026,.59 if x==0 else .565)],[.0105]*2,4,M)
    # chimney with an ember throat, and feed pipes
    lathe(b,[(.92,.15),(1.02,.125),(1.38,.105),(1.40,.145),(1.47,.15),(1.475,.10)],8,L); lathe(g,[(1.465,.104),(1.482,.10)],8,p)
    ring(b,(0,0,1.17),(0,0,1),.135,.045,10,M)
    b.tube([(-.30,.06,.52),(-.47,.06,.56),(-.49,.06,.86),(-.38,.05,1.10),(-.08,.02,1.27)],[.046]*5,6,X['copper']); ring(b,(-.482,.06,.70),(0,0,1),.06,.04,8,M)
    # a flametal gear on the side
    n=10; c=Vector((.43,0,.47)); k=len(b.v); u0,v0,u1,v1=L; cu,cv=(u0+u1)/2,(v0+v1)/2
    for x in (-.025,.025):
        for i in range(n*4): r=.215 if i%4 in (0,1) else .165; a=TAU*(i+.5)/(n*4); b.v.append(c+Vector((x,math.cos(a)*r,math.sin(a)*r)))
    N=n*4; UV=[(cu+(u1-u0)*.48*(b.v[k+i].y-c.y)/.215,cv+(v1-v0)*.48*(b.v[k+i].z-c.z)/.215) for i in range(N)]
    b.face(tuple(k+N+i for i in range(N)),tuple(UV)); b.face(tuple(k+i for i in reversed(range(N))),tuple(reversed(UV)))
    for i in range(N): j=(i+1)%N; b.face((k+i,k+j,k+N+j,k+N+i),(UV[i],UV[j],UV[j],UV[i]))
    b.tube([(.30,0,.47),(.485,0,.47)],[.05,.045],7,M)
    for a in (35,80,125,215,325): b.tube([pol(.30,a,.80),pol(.41,a,.93),pol(.43,a,1.10)],[.05,.036,.004],5,L)
    stones(b,[(-50,.46,.06),(-128,.45,.07),(100,.47,.07)],K); return b,g
def frost():
    b=B(); g=B(); W=X['frostwood']; O=X['gold']; C=X['cyan']
    lathe(b,[(-.08,.37),(.08,.35),(.12,.29),(.30,.265),(.34,.29),(.40,.27)],8,STONE,jit=.05); ring(b,(0,0,.215),(0,0,1),.292,.055,10,O)
    for a,h in ((-22,1.38),(42,1.58),(100,1.46),(158,1.62),(203,1.34)): # timberwood claws around the heart
        t=pol(1,a+90,0)
        b.tube([pol(.13,a,.34),pol(.235,a,.52),pol(.315,a,.74),pol(.325,a,1.00)+t*.03,pol(.265,a,h-.14)+t*.02,pol(.16,a,h)],[.054,.056,.048,.040,.026,.006],6,W,jit=.12)
        ring(b,pol(.319,a,.86)+t*.015,(0,0,1),.055,.04,7,O)
    for a,l,w in ((-90,.44,.085),(-20,.34,.07),(60,.46,.08),(140,.36,.075),(205,.40,.08)): d=pol(1,a,0); crystal(g,d*.07+Vector((0,0,.42)),d*.42+Vector((0,0,1)),l,w,C)
    g.tube([(0,0,.38),(0,0,.62),(0,0,1.02),(0,0,1.40)],[.075,.172,.157,.010],6,C)
    for a,r,l in ((-60,.33,.19),(-75,.40,.12),(200,.36,.17),(75,.36,.2)): crystal(g,pol(r,a,-.03),pol(.4,a,1),l,.036,C)
    stones(b,[(-140,.42,.07),(10,.42,.08),(120,.42,.06)]); return b,g

ALL={'tally':(tally,(.3,.95,.85)),'guck':(guck,(.45,.9,.2)),'horn':(horn,(.65,.92,1)),'drum':(drum,(1,.6,.2)),'wisp':(wisp,(.85,.95,1)),'engine':(engine,(1,.45,.1)),'frost':(frost,(.4,.95,1))}
names=[a for a in sys.argv[3:] if a in ALL] or list(ALL)
# modelled at the totem's size, then scaled to sit clearly below it
SCALE={'tally':.76,'guck':.74,'horn':.70,'drum':.80,'wisp':.70,'engine':.78,'frost':.76}
mglow=material('ov_station_glow',1.1); made={}
for i,n in enumerate(ALL):
    rng.bit_generator.state=np.random.default_rng(40+i).bit_generator.state
    if n not in names: continue
    b,g=ALL[n][0]()
    for q in (b,g): q.v=[v*SCALE[n] for v in q.v]
    pts=b.v+g.v; print(n,'height %.2f'%max(v.z for v in pts),'width %.2f depth %.2f'%tuple(max(v[a] for v in pts)-min(v[a] for v in pts) for a in (0,1)))
    o=(b.obj('body',mbody,38),g.obj('glow',mglow,80 if n in('wisp','guck') else 30)); export(o,'station_'+n); made[n]=o
    for ob in o: ob.name=n+'_'+ob.name
if RENDER:
    light=stage(16); L=light('POINT',energy=5,location=(0,-.5,1.2),shadow_soft_size=.05)
    for n in names:
        for m,o in made.items():
            for ob in o: ob.hide_render=m!=n
        L.color=lin(ALL[n][1])
        if 'icons' not in sys.argv: shoot('s_'+n,(1.35,-3.35,1.75),(0,0,.74),56,(700,900))
    # icons: the same models on a transparent background
    scene=bpy.context.scene; cam=scene.camera
    scene.render.film_transparent=True; bpy.data.objects['Plane'].hide_render=True; cam.data.type='ORTHO'; scene.cycles.samples=32
    d=Vector((.42,-1,.30)).normalized(); rot=(-d).to_track_quat('-Z','Y'); inv=rot.inverted()
    for n in names:
        for m,o in made.items():
            for ob in o: ob.hide_render=m!=n
        q=[inv@v.co for ob in made[n] for v in ob.data.vertices if v.co.z>-.005]; lo=[min(p[a] for p in q) for a in (0,1)]; hi=[max(p[a] for p in q) for a in (0,1)]
        c=rot@Vector(((lo[0]+hi[0])/2,(lo[1]+hi[1])/2,0)); cam.data.ortho_scale=max(hi[0]-lo[0],hi[1]-lo[1])*1.06; L.color=lin(ALL[n][1])
        cam.location=c+d*5; cam.rotation_euler=rot.to_euler(); scene.render.resolution_x=scene.render.resolution_y=128; scene.render.filepath=os.path.join(OUT,'icon_'+n+'.png'); bpy.ops.render.render(write_still=True)
