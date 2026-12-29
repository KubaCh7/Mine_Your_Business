# Blender 5.x -b --factory-startup --python Assets/_Game/Monsters/Sculpt~/skinwalker.py
# Pivot-local metres. Y up, Z forward. Skin colour and rough/wet contrast baked at export.
import bpy, bmesh
from math import sin, cos, exp, pi, tau, sqrt
from mathutils import Vector as V
from pathlib import Path
from random import Random

bpy.ops.wm.read_factory_settings(use_empty=True)
rand = Random(783).uniform
pallor = (.636,.611,.556,.32)
ash = (.389,.371,.371,.34)
bone = (.69,.59,.441,.48)
rot = (.248,.093,.092,.59)
black = (.038,.016,.026,.29)
blood = (.297,.046,.039,.71)
blue = (.192,.157,.211,.42)
sides = (-1,1)

def g(x,w):
    return exp(-(x/w)**2)

def mix(a,b,t):
    t = min(1,max(0,t))
    return tuple(x+(y-x)*t for x,y in zip(a,b))

def shade(c,f):
    return tuple(max(0,min(1,k*f)) for k in c[:3])+(c[3],)

def sample(points,t):
    u = min(1,max(0,t))*(len(points)-1)
    i = min(len(points)-2,int(u))
    a,b,c,d = [points[min(len(points)-1,max(0,i+j))] for j in (-1,0,1,2)]
    w = u-i
    return b+.5*w*(c-a+w*(2*a-5*b+4*c-d+w*(3*(b-c)+d-a)))

class Sculpt:
    def __init__(self,name):
        self.name = name
        self.v,self.c,self.f = [],[],[]

    def skin(self,fn,rows,cols):
        start = len(self.v)
        for i in range(rows+1):
            for j in range(cols):
                (x,y,z),c = fn(i/rows,j*tau/cols)
                self.v.append((x,z,y))
                self.c.extend(c)
                if i:
                    a = start+i*cols+j
                    b = start+i*cols+(j+1)%cols
                    self.f.append((a-cols,b-cols,b,a))
        self.f.extend((tuple(reversed(range(start,start+cols))),tuple(range(len(self.v)-cols,len(self.v)))))

    def oval(self,p,r,c,n=14):
        def surface(t,a):
            b = (t-.5)*3.131
            return V(p)+V((r[0]*sin(a)*cos(b),r[1]*sin(b),r[2]*cos(a)*cos(b))),c
        self.skin(surface,n//2,n)

    def line(self,path,r,c,n=7,cuts=2):
        knots = list(map(V,path))
        axis = None
        def surface(t,a):
            nonlocal axis
            centre = sample(knots,t)
            tangent = (sample(knots,t+.001)-sample(knots,t-.001)).normalized()
            if axis is None:
                axis = tangent.orthogonal().normalized()
            across = tangent.cross(axis).normalized()
            axis = across.cross(tangent).normalized()
            radius = max(.0001,sample(r,t))
            return centre+radius*(axis*cos(a)+across*sin(a)),c(t) if callable(c) else c
        self.skin(surface,(len(path)-1)*cuts,n)

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.v,[],self.f)
        mesh.update()
        attr = mesh.color_attributes.new(name="Skin",type='FLOAT_COLOR',domain='POINT')
        attr.data.foreach_set("color",self.c)
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.polygons.foreach_set('use_smooth',[True]*len(mesh.polygons))
        obj = bpy.data.objects.new(self.name,mesh)
        bpy.context.collection.objects.link(obj)
        # Decimate offline so weak clients never need to simplify a model at runtime.
        if len(mesh.vertices)>1000 or self.name=="Jaw":
            low=mesh.copy()
            low.name=self.name+"_Far"
            far=bpy.data.objects.new(low.name,low)
            bpy.context.collection.objects.link(far)
            bpy.context.view_layer.objects.active=far
            mod=far.modifiers.new("Distance",'DECIMATE')
            mod.ratio=.14 if len(mesh.vertices)>10000 else .24
            bpy.ops.object.modifier_apply(modifier=mod.name)
            print(self.name,len(mesh.vertices),"near",len(low.vertices),"far",flush=True)

def mottled(p,tint):
    x,y,z = p
    pools = .18+.13*sin(33*x+29*y+sin(54*z))+.12*cos(65*z+61*y-25*x)
    return shade(mix(tint,(.264,.205,.251,.38),pools),rand(.936,1.065))

# One skin from the crown to the chin. Unity weights the lower face to the
# mandibular hinge, so the cheeks stretch without seams as the jaw drops.
face = Sculpt("Cranium")
jaw = Sculpt("Jaw")
eyes = Sculpt("Glints")
profile = list(map(V,[
    (-.216,.001,.002,.083),(-.208,.028,.029,.085),(-.196,.044,.046,.086),
    (-.181,.056,.060,.078),(-.165,.063,.071,.061),(-.146,.073,.085,.043),
    (-.118,.083,.101,.024),(-.091,.089,.111,.019),(-.066,.093,.119,.016),
    (-.047,.098,.122,.011),(-.024,.117,.132,.007),(.001,.125,.139,.002),
    (.026,.125,.144,.001),(.053,.129,.15,-.002),(.083,.134,.155,-.009),
    (.123,.122,.145,-.019),(.164,.093,.115,-.026),(.188,.058,.079,-.027),
    (.2,.021,.036,-.03),(.202,.001,.002,-.031)]))

def mask(t,a):
    y,w,d,z = sample(profile,t)
    x = sin(a)*w
    z += cos(a)*d
    u = abs(x)
    f = max(0,cos(a))**.45
    def mark(h,v,sx,sy):
        return g(u-h,sx)*g(y-v,sy)*f
    # Deep orbital rims, compressed nose cartilage and a bony, hollow cheek.
    lid = y-.025-.24*(u-.058)+x*.049
    socket = g(u-.053,.034)*g(lid,.025)*f
    cheek = mark(.087,-.015+.37*(u-.08),.035,.013)
    hollow = mark(.076,-.061,.026,.031)
    ridge = mark(.054,.034+.34*u,.049,.015)
    bridge = mark(0,.001,.014,.054)
    nose = mark(0,-.033,.017,.013)
    nostril = mark(.012,-.043+.36*(u-.011),.0055,.004)
    ala = mark(.018,-.035,.007,.008)
    eye_fold = mark(.054,.001+.14*(u-.054),.028,.0025)
    scar = mark(.055+.34*(y+.057)+.004*sin(169*y),-.069,.002,.025)
    fibres = sin(1140*u+342*y+sin(273*y))*mark(.061,-.109,.021,.051)
    anger = mark(.023+.17*(y-.055),.063,.004,.03)
    bag = g((lid+.019)-.32*(u-.056),.005)*g(u-.051,.028)*f
    brow = mark(.068,.043+.37*u,.03,.004)
    chip = brow*min(1,max(0,-24*x))*g(y-.067,.011)
    # Displace the zygoma itself before colouring exposed bone and ragged skin.
    fracture = y+.019-.31*(u-.079)-.003*sin(171*u)-.0018*sin(309*u+39*y)
    crest = g(fracture,.007)*g(u-.083,.025)*f
    wound = crest*min(1,max(0,39*x))
    crease = mark(.023-.49*(y+.038),-.063,.0034,.028)
    temple = mark(.115,.05,.024,.044)
    cleft = mark(.011,.074,.003,.026)
    wrinkle = f*g(y-.101,.032)*g(x,.087)*sin(485*y+2.7*sin(19*x)+3*sin(47*u))
    z += .026*ridge-.045*socket+.018*cheek-.019*temple+.024*bridge+.026*nose
    z += .012*mark(.017,-.036,.01,.012)-.016*nostril-.007*crease-.005*cleft+.00155*wrinkle
    z += .003*bag+.006*brow+.003*chip
    z += .009*ala+.012*crest-.003*eye_fold-.004*scar+.0018*fibres-.004*anger
    z -= .026*hollow+.004*mark(0,-.193,.007,.013)
    x *= 1-.16*hollow+.067*cheek-.06*temple
    z += .0017*sin(y*60+2*a)*sin(7*a)
    # Downturned labial corners and irregular wet folds around a recessed throat.
    v = (y+.116+.16*x+.004*sin(94*x))/.047
    h = (x+.004-.005*v)/(.039+.007*max(-1,min(1,v)))
    r = (abs(h)**2.4+abs(v)**2.4)**(1/2.4)+.036*sin(11*h+4*v)+.026*sin(19*v+3*h)
    r += .14*g(h+.93,.2)*g(v+.32,.37)-.21*g(h-.89,.23)*g(v-.1,.22)
    opening = min(1,f*2)*max(0,min(1,(1.012-r)*5.5))
    lip = g(r-1.024,.094)*f
    jowl = g(abs(h)-1.21,.086)*g(v+.04,.81)*f
    z += .009*lip+.006*jowl+.009*g(r-1,.43)*f-.057*opening
    x += .007*g(y+.166,.053)*sin(2.5*a)-.003*g(y+.186,.041)
    p = (x,y,z)
    c = mottled(p,shade(pallor,1+.17*cheek+.17*ridge-.36*temple-.23*crease-.23*cleft+.08*wrinkle-.33*hollow))
    c = mix(c,blue,1.56*socket+.73*mark(.051,.006,.043,.035))
    c = mix(c,black,1.9*socket+1.74*nostril+.2*anger+.21*eye_fold)
    c = mix(c,rot,.38*scar+.22*ala+.23*g(r-1.13,.14)*f)
    c = shade(c,1+.11*fibres+.14*crest)
    c = mix(c,shade(rot,.77),1.87*wound+.96*chip)
    c = mix(c,bone,min(1,max(0,(chip-.41)*2.1)))
    c = mix(c,shade(bone,.94+.15*sin(y*245)),min(1,max(0,(wound-.34)*4)))
    c = mix(c,rot,.38*mark(.045,-.011,.023,.02)+.52*g(r-1,.23)*f)
    tear = u-.057+.13*y+.003*sin(y*152+sin(103*x))+.18*x
    tracks = g(tear,.004)+.62*g(tear-.009-.13*y,.0018)+.53*g(tear+.08*y+.013,.003)
    c = mix(c,shade(rot,.55),tracks*g(y+.017,.052)*f*min(1,max(0,(.014-y)*200)))
    c = mix(c,shade(rot,.68+.23*sin(27*h+33*v)),lip+.7*jowl)
    c = mix(c,black,opening*1.35)
    return p,c

face.skin(mask,152,132)
for s in sides:
    # Thin shadowed lids and pinpoint glints inside the sockets.
    face.oval((s*.052,.024,.098),(.03,.018,.02),black,22)
    eyes.oval((s*.051,.025,.118),(.0065,.0058,.0038),pallor,16)
    for k in sides:
        path=[]
        for j in range(13):
            t=j/12
            x=.024+.061*t
            path.append((s*x,.018+k*(.011 if k>0 else .012)*sin(pi*t)+.014*t-s*.002,
                         .122-.019*t+.002*sin(pi*t)))
        face.line(path,[.0001,.002,.0017,.0001],mix(black,rot,.125) if k<0 else black,7,1)

    # A splinter breaks free from the outer corner of the right eye.
    if s>0:
        edge=[mask(t,a)[0] for t,a in ((.515,.63),(.519,.71),(.535,.81),(.545,.89))]
        edge[2]=V(edge[2])+V((.004,.003,.006))
        edge[3]=V(edge[3])+V((.011,.008,.009))
        face.line(edge,[.001,.006,.005,.0004],lambda t:mix(rot,bone,t*1.7),9,4)
    # Raised temporal vessels follow the skull, far from the eyelids.
    for j in range(3):
        path=[]
        for k in range(14):
            t=.68+.12*k/13+.017*sin(k*.5+j)
            a=s*(.85+.22*j+.094*sin(k*.31+j)+.024*sin(k*2))
            path.append(mask(t,a)[0])
        face.line(path,[.0001,.0015,.001,.0001],mix(blue,ash,.5),5,1)
    face.oval((s*.123,.002,-.014),(.021,.043,.025),ash,16)
    face.oval((s*.139,.005,-.009),(.008,.028,.016),blue)
    face.line([(s*.134,-.026,-.012),(s*.147,.005,-.031),(s*.15,.039,-.021),
        (s*.142,.035,.005),(s*.139,.012,.008),(s*.146,.002,-.011)],
        [.003,.006,.005,.003,.001],pallor)

# Isolated tufts, not a hair cap. A few wisps fall asymmetrically over the brow.
hair_random=Random(967).uniform
for t,a,length in ((.91,.39,.098),(.929,.87,.151),(.884,-.71,.105),(.89,1.13,.193),
                   (.815,-1.23,.157),(.873,2.4,.15),(.798,1.68,.207),(.77,-2.14,.161)):
    for i in range(2 if a<.45 and a>0 else 5):
        angle=a+hair_random(-.074,.074)
        s=1 if angle>0 else -1
        root_t=t+hair_random(-.015,.015)
        arc=[]
        d=length*hair_random(.75,1.13)
        drift=hair_random(.01,.027)
        fly=hair_random(.003,.011)
        for j in range(12):
            q=j/11
            rad=angle+s*.19*q
            side=V((sin(rad),0,cos(rad)))
            p=V(mask(root_t+(.716-root_t)*q,rad)[0])
            arc.append(p+side*(.004*q+fly*sin(q*pi))+V((0,.006*sin(pi*q),0)))
        arc[0]-=side*.002
        for j in range(1,11):
            q=j/10
            arc.append(arc[11]+V((s*drift*(q+.21*sin(q*6)),-d*q,
                                  .012*sin(q*5+angle)*q+.007*q)))
        face.line(arc,[.00045,.00094,.001,.00077,.00042,.0001],
                  shade((.156,.116,.096,.46),hair_random(.56,1.7)),4,1)

# Ragged strands at the mouth corners stretch with the same weights as the lips.
for s in sides:
    for j in range(3):
        x=s*(.033-j*.003)-.004
        base=V((x+s*.008,-.081-.16*x,.124))
        tip=V((x-s*.004,-.15-.16*x,.124))
        mid=base.lerp(tip,.51)+V((.003*s,-.002*j,-.004*j))
        face.line([base,base.lerp(mid,.31),mid,mid.lerp(tip,.77),tip],
                  [.002,.0017,.00067,.0017,.002],shade(rot,.74+j*.19),5,3)

# Discoloured, unevenly spaced roots. Leave the sides of the gape in shadow.
teeth=Random(435).uniform
for k,part in ((1,face),(-1,jaw)):
    gum=[]
    for j in range(21):
        u=(j-10)/10
        x=(.038 if k==1 else .029)*u-.004+.003*k
        y=-.116-.16*x-.004*sin(94*x)+k*(.047-.018*u*u)
        z=(.134 if k==1 else .127)-.019*u*u
        gum.append((x,y,z))
    part.line(gum,[.001,.006,.006,.004,.001],shade(rot,.62),10,1)
    for j in range(1,20,2):
        if (k==1 and j in (3,13)) or (k==-1 and j==7): continue
        root=V(gum[j])
        root.z+=.001
        length=teeth(.009,.024)+(.009 if j in (5,17) else 0)
        end=root+V((teeth(-.003,.003),-k*length,teeth(-.006,.002)))
        radius=teeth(.003,.0044)
        part.line([root,root.lerp(end,.36)+V((0,0,.001)),end],
            [.0028,radius,.0018 if 6<j<14 else .00045],
            lambda t:mix(rot,shade(bone,.78),t*1.75),9,3)
for obj in (face,jaw,eyes):
    obj.finish()

# One continuous arc from the base of the pelvis up over the hump to the nape.
# Each section carries the outward tilt and radius of the ribs.
# Keep the torso colours independent of the number of facial vertices.
rand = Random(783).uniform
trunk = Sculpt("Back")
arc = list(map(V,[(-.169,-.044,.01,.01),(-.121,-.045,.139,.109),(-.03,-.061,.177,.148),
    (.066,-.074,.159,.131),(.137,-.09,.13,.107),(.277,-.108,.109,.101),
    (.426,-.102,.122,.11),(.534,-.094,.157,.142),(.639,-.083,.19,.176),
    (.766,-.057,.215,.195),(.889,-.036,.238,.208),(1.02,-.001,.257,.213),
    (1.123,.042,.28,.213),(1.192,.12,.245,.201),(1.22,.221,.199,.171),
    (1.216,.34,.15,.13),(1.193,.466,.106,.102),(1.15,.577,.088,.086),
    (1.084,.716,.079,.077),(1.07,.799,.036,.035)]))

def body(t,a):
    y,z,w,d = sample(arc,t)
    ca,sa=cos(a),sin(a)
    ang=(t-.56)/.3
    bend=2.025*min(1,max(0,ang))**1.25
    x=sa*w
    u=abs(sa)
    front=max(0,ca)
    back=max(0,-ca)
    # Serratus, clavicle, vertebrae, flexor bands and scapula.
    rib=sin(86*y+3.1*u+sin(a*2)+.4*sin(y*13))*g(y-.81,.229)*g(u-.74,.46)*front**.23
    blade=g(u-.57,.31)*back*g(t-.596,.092)
    vertebra=g(sa,.12)*back*(.63+.37*cos(t*169))
    band=g(u-.44,.17)*g(t-.842,.155)
    clav=g(t-.607-.021*u,.012)*front*g(u-.62,.54)
    abdomen=sin(y*51+u*1.95)*g(y-.34,.17)*front**2
    fold=.006*rib+.034*blade+.021*vertebra+.009*band+.014*clav+.003*abdomen
    fold+=.0023*sin(6*a+26*t)+.002*cos(a*14+38*t)
    # The cavity is sunk into the ribs with an irregular, folded rim.
    h = (x+.066)/.112
    v = (y-.843-.24*x)/.207
    r = sqrt(h*h+v*v)+.048*sin(18*h+8*v)+.039*sin(17*v-4*h)
    wound = min(1,front*3)*min(1,max(0,(.677-t)*36))
    pit = min(1,max(0,(1.025-r)*5.3))*wound
    rim = g(r-1,.104)*wound
    fold += .014*rim-.106*pit
    p=V((x+sa*fold*.43,y-sin(bend)*ca*(d+fold),z+cos(bend)*ca*(d+fold)))
    c=mottled(p,shade(pallor,.94+.15*rib+.13*blade+.14*band+.22*vertebra+.17*clav+.079*abdomen))
    c=mix(c,rot,g(r-.98,.26)*wound*.8)
    c=mix(c,black,pit)
    c=mix(c,blood,rim*.92)
    return p,c

trunk.skin(body,151,84)

# Thread veins along the actual skin. Small forks end flush with the surface.
def vessels(obj,fn,start,end,a,b,radius,n=25):
    path=[]
    for j in range(n):
        q=j/(n-1)
        angle=a+(b-a)*q+.083*sin(10*q+2*a)+.027*cos(31*q)
        path.append(V(fn(start+q*(end-start),angle)[0]))
    obj.line(path,[.0001,radius,radius*.7,.0001],mix(blue,ash,.59),5,1)
    for k in (n//3,n*2//3):
        fork=[path[k]]
        for j in range(1,7):
            q=(k+.8*j)/(n-1)
            angle=a+(b-a)*q+.083*sin(10*q+2*a)+.027*cos(31*q)+j*.048*(-1 if k==n//3 else 1)
            fork.append(V(fn(start+q*(end-start),angle)[0]))
        obj.line(fork,[radius*.58,.0001],blue,5,1)

for s in sides:
    vessels(trunk,body,.09,.401,.68*s,.22*s,.0033)
    vessels(trunk,body,.605,.941,1.3*s,.82*s,.0029)
    vessels(trunk,body,.29,.7,2.1*s,2.81*s,.0024)
    for j in range(4):
        # The stumps point in different directions and expose marrow.
        y=.684+.077*j+.007*s
        start=-.063+s*(.097 if j==0 else .109)
        end=-.063+s*rand(.033,.077)
        depth=.057+.036*j
        p=V((end,y+.024*s+rand(-.008,.008),depth+.066))
        trunk.line([(start+s*.023,y+.048,depth-.038),(start,y+.02,depth+.019),
            p+V((s*.019,.004,-.002)),p],[.018,.014,.011,.006],
            lambda t:mix(blood,bone,t**.76),9,3)
        trunk.oval(p,(.004,.004,.004),rot,8)
        trunk.line([p,p+V((-.009*s,-.013,.002)),p+V((-.006*s,-rand(.017,.041),-.006))],
                   [.003,.001,.0001],blood,5)
for j in range(14):
    a=rand(-.78,.09)
    t=rand(.433,.54)
    path=[body(t-.0034*k,a+.011*sin(k*.64+j))[0] for k in range(16)]
    trunk.line(path,[.001,.0035,.0001],shade(blood,rand(.61,1.11)),5,1)
trunk.finish()

lung=Sculpt("Pleura")
def lobe(t,a):
    h=(t-.5)*.352
    w=(sin(pi*t)**.48)*(.093-.038*t)
    x=w*sin(a)
    fold=g(h+.048-.48*x,.008)
    z=.057*cos(a)*sin(pi*t)**.47*(1-.33*fold)+.34*h
    p=(x+.008*sin(t*7),h,z+.003*sin(5*a+11*t))
    return p,shade((.424,.119,.124,.69),rand(.79,1.08)*(1-.69*fold)*(.86+.14*cos(a)))
lung.skin(lobe,38,28)
for j in range(5):
    vessels(lung,lobe,.91,.08,.23*j-.55,rand(-1.5,1.5),rand(.0016,.0039))
lung.finish()

# Muscle, tendon and bony landmarks on each limb. Reuse meshes left and right.
def limb(name,length,w,d,profile):
    obj=Sculpt(name)
    rows=list(map(V,profile))
    def point(t,a):
        h,width,depth,offset=sample(rows,t)
        ridge=.066*sin(5*a+t*3)+.038*sin(9*a-2*t)+.014*sin(19*a+t)
        sinew=g(t-.74,.21)*cos(8*a+sin(t*3))
        size=1+ridge+.052*sinew
        p=(w*width*sin(a)*size,-length*h,d*(depth*cos(a)*size+offset))
        c=mottled(p,shade(pallor,.94+ridge*1.22+.061*sinew-.29*g(t-.88,.07)))
        return p,c
    obj.skin(point,46,24)
    for a in (-1.6,.18,2.5):
        vessels(obj,point,.13,.923,a,a+rand(-.55,.55),.0031,24)
    obj.finish()

limb("Brachium",.69,.087,.095,[
    (-.095,.02,.02,0),(-.052,.82,.89,0),(.049,1.12,1.1,0),(.19,.97,.99,.02),(.32,.75,.77,.04),
    (.46,.71,.83,.08),(.67,.6,.62,0),(.87,.5,.5,-.05),(.98,.64,.65,-.07),(1.036,.55,.49,-.13),(1.078,.01,.01,0)])
limb("Radius",.646,.066,.073,[
    (-.074,.01,.01,0),(-.016,.86,.81,-.08),(.094,1.07,1.01,0),(.241,.983,.901,.051),(.44,.699,.72,0),
    (.71,.526,.566,0),(.896,.49,.59,0),(.97,.57,.719,0),(1.028,.432,.605,0),(1.058,.01,.01,0)])
limb("Femur",.745,.106,.125,[
    (-.117,.01,.01,-.26),(-.039,.847,.971,-.29),(.121,1,1,-.28),(.37,.911,.966,-.143),(.62,.694,.812,-.06),
    (.823,.621,.633,0),(.961,.673,.711,.115),(1.02,.656,.573,.114),(1.079,.024,.021,0)])
limb("Tibia",.715,.076,.085,[
    (-.081,.01,.01,0),(-.01,.92,.89,.091),(.09,.88,.991,-.089),(.221,.99,1.027,-.22),(.47,.71,.77,-.172),
    (.734,.48,.56,-.056),(.907,.53,.58,0),(.982,.63,.621,.008),(1.056,.032,.01,0)])
limb("Palm",.151,.04,.077,[
    (-.214,.01,.01,0),(-.05,.69,.66,0),(.255,1,.856,0),(.82,.83,1,0),(1,.633,.933,0),(1.1,.01,.01,0)])

foot=Sculpt("Heel")
foot.oval((0,-.021,.013),(.055,.058,.094),ash,18)
foot.oval((0,-.048,.119),(.068,.034,.103),pallor,20)
for j in range(5):
    x=(j-2)*.026
    end=.285-.012*abs(j-1)
    foot.line([(x*.45,.017,0),(x,-.021,.13),(x,-.041,.194),(x*1.21,-.055,end-.034),
               (x*1.23,-.063,end)],[.01,.018,.014,.013,.008],ash,8,3)
    foot.line([(x*1.21,-.046,end-.028),(x*1.23,-.049,end),(x*1.3,-.08,end+.029)],
              [.005,.009,.0001],bone,7)
foot.finish()
finger=Sculpt("Digit")
finger.line([(0,.009,0),(0,-.003,0),(.002,-.045,0),(.001,-.077,0),(0,-.105,0),(0,-.129,0)],
            [.007,.016,.011,.014,.01,.013],lambda t:mix(ash,rot,t**3*.62),9,3)
finger.finish()
tip=Sculpt("Nail")
tip.line([(0,.012,0),(0,-.021,0),(-.008,-.064,0),(-.021,-.088,0)],[.008,.012,.009,.007],ash,9)
tip.line([(.002,-.059,0),(-.004,-.086,0),(-.021,-.119,.006),(-.053,-.14,.011),(-.081,-.147,.018)],
         [.006,.009,.007,.004,.0002],lambda t:mix((.167,.099,.063,.52),bone,t),9,3)
tip.finish()
heart=Sculpt("HeartMuscle")
heart.oval((0,0,0),(.081,.103,.071),blood,24)
for s in sides:
    heart.oval((s*.033,.059,.006),(.051,.042,.065),rot,16)
    heart.line([(s*.043,.054,0),(s*.039,.109,-.008),(s*.015,.124,0),(s*.008,.152,.013)],
        [.023,.021,.017,.013],blood,10,3)
    heart.line([(s*.066,.078,.031),(s*.042,.047,.061),(s*.006,0,.071),(s*.025,-.054,.054),(0,-.096,.021)],
        [.003,.006,.003,.001],blue,6,3)
heart.finish()

out=Path(__file__).resolve().parents[1]/"Resources"/"Gaunt.fbx"
bpy.ops.export_scene.fbx(filepath=str(out),axis_forward='-Z',axis_up='Y',bake_space_transform=True,
    apply_scale_options='FBX_SCALE_UNITS',colors_type='LINEAR',object_types={'MESH'},
    use_triangles=True,bake_anim=False,add_leaf_bones=False)
