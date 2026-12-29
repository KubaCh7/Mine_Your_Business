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
        if len(mesh.vertices)>1000:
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

# Face modelled as a continuous mask. The lower jaw pivots below the ear.
face = Sculpt("Cranium")
jaw = Sculpt("Jaw")
eyes = Sculpt("Glints")
profile = list(map(V,[(-.134,.003,.004,.058),(-.113,.069,.061,.041),
    (-.085,.085,.098,.022),(-.060,.093,.116,.017),(-.025,.119,.133,.008),
    (.017,.127,.144,.001),(.057,.131,.15,-.002),(.09,.134,.158,-.013),
    (.14,.118,.139,-.022),(.178,.077,.102,-.029),(.195,.033,.048,-.032),
    (.2,.001,.002,-.033)]))

def mask(t,a):
    y,w,d,z = sample(profile,t)
    x = sin(a)*w
    z += cos(a)*d
    u = abs(x)
    f = max(0,cos(a))**.45
    def mark(h,v,sx,sy):
        return g(u-h,sx)*g(y-v,sy)*f
    lid = y-.025+.09*(u-.058)+x*.042
    socket = g(u-.056,.036)*g(lid,.029)*f
    cheek = mark(.087,-.017,.03,.021)
    ridge = mark(.05,.061-.14*u,.041,.016)
    bridge = mark(0,.001,.015,.059)
    nose = mark(0,-.038,.021,.015)
    nostril = mark(.012,-.044,.006,.007)
    crease = mark(.029-.51*(y+.047),-.061,.004,.031)
    temple = mark(.115,.05,.024,.044)
    cleft = mark(.012,.073,.003,.025)
    wrinkle = f*g(y-.101,.027)*g(x,.087)*sin(485*y+2.7*sin(19*x)+3*sin(47*u))
    # Retreat of the muzzle leaves a real overhang above both rows of teeth.
    z += .017*ridge-.039*socket+.018*cheek-.017*temple+.021*bridge+.034*nose
    z += .011*mark(.017,-.036,.01,.012)-.01*nostril-.005*crease-.004*cleft+.00125*wrinkle
    z += .009*mark(0,-.063,.045,.009)-.037*mark(0,-.099,.062,.025)
    x *= 1-.12*mark(.091,-.051,.042,.022)
    z += .002*sin(y*60+2*a)*sin(7*a)
    p = (x,y,z)
    c = mottled(p,shade(pallor,1+.11*cheek+.12*ridge-.29*temple-.2*crease-.21*cleft+.068*wrinkle))
    c = mix(c,blue,1.47*socket+.6*mark(.05,.005,.046,.032))
    c = mix(c,black,1.43*socket+1.6*nostril+mark(.04,-.089,.053,.025))
    c = mix(c,rot,.82*mark(.025,-.071,.058,.01)+.4*mark(.045,-.011,.023,.02))
    # Fine branching fissures in the skin below the sockets.
    tear = u-.057+.13*y+.003*sin(y*152+sin(103*x))+.18*x
    tracks = g(tear,.004)+.62*g(tear-.009-.13*y,.0018)+.53*g(tear+.08*y+.013,.003)
    c = mix(c,shade(rot,.55),tracks*g(y+.012,.044)*f*min(1,max(0,(.014-y)*200)))
    return p,c

face.skin(mask,96,112)
for s in sides:
    # Thin shadowed lids, a tiny cold pupil and raised tear ducts.
    face.oval((s*.054,.025,.104),(.029,.017,.017),black,22)
    eyes.oval((s*.053,.025,.121),(.011,.011,.007),pallor,16)
    for k in sides:
        path=[]
        for j in range(13):
            t=j/12
            x=.024+.061*t
            path.append((s*x,.026+k*(.016 if k>0 else .013)*sin(pi*t)-.003*t-s*.002,
                         .126-.019*t+.002*sin(pi*t)))
        face.line(path,[.0001,.002,.0017,.0001],mix(blue,rot,.43) if k<0 else black,7,1)
    for j in range(3):
        path=[]
        for k in range(12):
            t=.41+.095*j+.17*sin(k*.31+j)
            a=s*(.22+.83*j/3+.39*k/11)
            p=V(mask(t,a)[0])
            path.append(p+V((sin(a),0,cos(a)))*.0003)
        face.line(path,[.0001,.0015,.001,.0001],mix(blue,ash,.5),5,1)
    # Torn ear rim and recessed cartilage.
    face.oval((s*.123,.002,-.014),(.021,.043,.025),ash,16)
    face.oval((s*.139,.005,-.009),(.008,.028,.016),blue)
    face.line([(s*.134,-.026,-.012),(s*.147,.005,-.031),(s*.15,.039,-.021),
        (s*.142,.035,.005),(s*.139,.012,.008),(s*.146,.002,-.011)],
        [.003,.006,.005,.003,.001],pallor)
    # Sparse, lank strands clinging to the occiput.
    for j in range(36):
        a=s*rand(1.25,2.95)
        t=rand(.73,.92)
        path=[V(mask(t-i*.061,a+i*s*.032)[0])+V((sin(a),0,cos(a)))*(.001+.002*i) for i in range(6)]
        path.append(path[-1]+V((s*.011,rand(-.16,-.043),-.03)))
        face.line(path,[.0004,.0016,.001,.0001],shade(ash,rand(.25,.68)),4,1)

face.oval((0,-.102,.089),(.078,.049,.036),black,26)
mandible=list(map(V,[(-.19,.003,.003,.096),(-.183,.034,.027,.093),
    (-.162,.057,.046,.09),(-.146,.074,.061,.074),(-.132,.074,.053,.072),
    (-.117,.058,.032,.066),(-.11,.009,.009,.057)]))
def chin(t,a):
    y,w,d,z=sample(mandible,t)
    x=w*sin(a)
    p=(x,y,z+d*cos(a)-.004*g(x,.009)*max(0,cos(a)))
    return p,mottled(p,mix(ash,pallor,.52-.34*cos(t*tau)))
jaw.skin(chin,21,32)
jaw.oval((0,-.122,.096),(.053,.009,.036),rot,18)
for s in sides:
    jaw.line([(s*.108,-.034,.003),(s*.091,-.115,.019),(s*.053,-.148,.088),(0,-.151,.114)],
        [.01,.021,.02,.018],ash,12,4)
    for k,part in ((1,face),(-1,jaw)):
        gum=[]
        for j in range(10):
            t=j/9
            x=.069*t
            y=(-.068 if k==1 else -.134)+.012*t*t
            z=(.14 if k==1 else .131)-.039*t*t
            gum.append((s*x,y,z))
            if j==9: continue
            root=V((s*(x+.004),y,z))
            length=rand(.014,.028)+(.01 if j==4 else 0)
            end=root+V((rand(-.003,.003),-k*length,.002))
            part.line([root,root.lerp(end,.36)+V((0,0,.003)),end],
                [.003,.0048,.0018 if j<3 else .0003],lambda t:mix(rot,bone,t*1.9),8)
        part.line(gum,[.005,.006,.004],rot,8,1)
        part.line([(x,y+.004*k,z+.003) for x,y,z in gum],[.002,.003,.001],shade(rot,.6),6,1)
for obj in (face,jaw,eyes):
    obj.finish()

# One continuous arc from the base of the pelvis up over the hump to the nape.
# Each section carries the outward tilt and radius of the ribs.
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
