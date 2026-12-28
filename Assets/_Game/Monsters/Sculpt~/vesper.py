# Blender 5.3, background mode. Run from the project root.
# Coordinates in metres relative to each animation pivot: Y up, Z towards the face.
from math import cos, sin, sqrt, pi, exp, tau
from pathlib import Path
from random import Random
import sys
import runpy
import bpy
import bmesh
from mathutils import Vector as V

rng = Random(2471)
rand = rng.uniform
sides = (-1, 1)
up = V((0, 1, 0))
front = V((0, 0, 1))
bpy.ops.wm.read_factory_settings(use_empty=True)
out = Path(__file__).resolve().parents[1] / "Vesper"
out.mkdir(exist_ok=True)

# RGB is perceptual, alpha stores gloss. One surface pass per articulated section.
skin = (.186, .154, .143, .34)
hide = (.099, .088, .09, .27)
rim = (.195, .116, .11, .38)
cartilage = (.283, .143, .144, .36)
wet = (.16, .089, .087, .64)
lip = (.184, .067, .055, .54)
black = (.034, .019, .025, .24)
horn = (.181, .155, .13, .57)
bone = (.684, .59, .439, .46)
fur = (.086, .08, .084, .2)

def shade(c, gain):
    return tuple(min(1, max(0, v * gain)) for v in c[:3]) + (c[3],)

def mix(a, b, t):
    t = min(1, max(0, t))
    return tuple(x + (y-x)*t for x, y in zip(a, b))

def bell(x, centre, width):
    return exp(-((x-centre)/width)**2)

def spline(values, t):
    u = min(1, max(0, t)) * (len(values)-1)
    i = min(len(values)-2, int(u))
    a, b, c, d = (values[min(len(values)-1, max(0, i+k))] for k in (-1,0,1,2))
    t = u - i
    return b + .5*t*((c-a)+t*((2*a-5*b+4*c-d)+t*(3*(b-c)+d-a)))

class Part:
    def __init__(self, name):
        self.name = name
        self.v, self.f, self.c = [], [], []
        self.hairs = []

    def vertex(self, p, color):
        x,y,z = p
        self.v.append((x,z,y))
        self.c.append(color)
        return len(self.v)-1

    def grid(self, fn, rows, cols, closed=True, caps=True):
        rings = []
        for i in range(rows+1):
            ring = [self.vertex(*fn(i/rows,j/cols)) for j in range(cols if closed else cols+1)]
            if rings:
                last = rings[-1]
                for j in range(cols):
                    k = (j+1)%len(ring)
                    self.f.append((last[j],last[k],ring[k],ring[j]))
            rings.append(ring)
        if caps and closed:
            self.f.extend((rings[0][::-1],rings[-1]))
        return rings

    def oval(self, centre, radii, col, n=18, tilt=0):
        def sample(t,u):
            a = (t-.5)*(pi-.004)
            x = sin(tau*u)*cos(a)*radii[0]
            y = sin(a)*radii[1]
            return V(centre)+V((x*cos(tilt)-y*sin(tilt),y*cos(tilt)+x*sin(tilt),
                                radii[2]*cos(tau*u)*cos(a))),col
        self.grid(sample,n//2,n)

    def cord(self, points, radii, col, n=7, cuts=1):
        path = [V(p) for p in points]
        count = (len(path)-1)*cuts
        axis = None
        for i in range(count+1):
            t = i/count
            p = spline(path,t)
            tangent = (spline(path,t+.0005)-spline(path,t-.0005)).normalized()
            if axis is None:
                axis = tangent.orthogonal().normalized()
            side = tangent.cross(axis).normalized()
            axis = side.cross(tangent).normalized()
            radius = max(.00015,spline(radii,t))
            tint = col(t) if callable(col) else col
            ring = [self.vertex(p+(axis*cos(tau*j/n)+side*sin(tau*j/n))*radius,tint) for j in range(n)]
            if i:
                for j in range(n):
                    self.f.append((last[j-1],last[j],ring[j],ring[j-1]))
            else:
                self.f.append(ring[::-1])
            last = ring
        self.f.append(last)

    def hair(self, p, normal, comb, length, width, tint=fur, kink=.12):
        # Curved, individually tapered guard hairs with darker roots and lightly silvered ends.
        n = normal.normalized()
        d = (comb.normalized()+n*rand(.16,.76)+V([rand(-kink,kink) for _ in range(3)])).normalized()
        w = d.cross(n).normalized()
        w = (w+n*rand(-.7,.7)).normalized()*width
        start = p-n*.002
        mid = p+d*length*.46+n*length*.095
        stop = p+d*length+n*length*rand(-.17,.15)-up*length*.07
        tint = shade(tint,rand(.52,1.66))
        i = len(self.v)
        self.hairs.append(i)
        for pos,c in ((start-w,.53),(start+w,.53),(mid-w*.51,1.04),(mid+w*.51,1.04),(stop,1.52)):
            self.vertex(pos,shade(tint,c))
        self.f.extend(((i,i+1,i+3,i+2),(i+2,i+3,i+4)))

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.v,[],self.f)
        mesh.update()
        if self.name == "Hand":
            uv = mesh.uv_layers.new(name="Knuckles")
            for loop in mesh.loops:
                uv.data[loop.index].uv = self.weights[loop.vertex_index]
        if self.name == "Commissure":
            uv = mesh.uv_layers.new(name="Mandible")
            for loop in mesh.loops:
                x,z,y = self.v[loop.vertex_index]
                t = min(1,max(0,(-.072-y+(.193-z)*.2)/.068))
                uv.data[loop.index].uv = (t*t*(3-2*t),0)
        attr = mesh.color_attributes.new(name="Skin",type='FLOAT_COLOR',domain='POINT')
        attr.data.foreach_set("color",[v for c in self.c for v in c])
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.polygons.foreach_set('use_smooth',[True]*len(mesh.polygons))
        obj = bpy.data.objects.new(self.name,mesh)
        bpy.context.collection.objects.link(obj)
        # At distance, preserve the silhouette and cartilage but discard individual guard hairs.
        low = mesh.copy()
        low.name = self.name + "_Far"
        reduced = bpy.data.objects.new(low.name,low)
        bpy.context.collection.objects.link(reduced)
        bm = bmesh.new()
        bm.from_mesh(low)
        bm.verts.ensure_lookup_table()
        hairs = [bm.verts[j+k] for j in self.hairs for k in range(5)]
        bmesh.ops.delete(bm,geom=hairs,context='VERTS')
        bm.to_mesh(low)
        bm.free()
        bpy.context.view_layer.objects.active = reduced
        mod = reduced.modifiers.new("Distance", 'DECIMATE')
        mod.ratio = .12 if self.name in ("Thorax","Mask","Pinna","Notched") else .23
        bpy.ops.object.modifier_apply(modifier=mod.name)
        print(self.name,len(mesh.vertices),'near',len(low.vertices),'far',flush=True)

# Sculpt a single continuous facial mask, with high cheekbones and asymmetric expression.
face = Part("Mask")
def skull(t,u):
    a = tau*u
    y = -.115+.467*t
    r = spline([.125,.184,.227,.268,.268,.267,.264,.243,.18,.115,.004],t)
    depth = spline([.15,.22,.241,.249,.268,.258,.25,.23,.177,.104,.004],t)
    x = sin(a)*r
    q = abs(x)
    f = max(0,cos(a))
    z = -.025 + depth*cos(a)
    orbit = bell(q,.114,.076)*bell(y,.071+.042*x,.052)
    brow = bell(q,.111,.095)*bell(y,.114+.034*bell(q,.168,.061)-.065*x,.03)
    cheek = bell(q,.173,.059)*bell(y,.009,.041)
    ridge = bell(x,0,.043)*bell(y,.066,.094)
    muzzle = bell(x,0,.139)*bell(y,-.069,.093)
    crease = bell(q,.088+(.02-y)*.51,.01)*bell(y,-.049,.064)
    fold = bell(q,.032,.011)*bell(y,.146,.039)
    z += f*(.029*brow-.078*orbit+.039*cheek+.072*ridge+.069*muzzle-.022*crease+.018*fold)
    z += f*.0028*sin(222*y+6*cos(12*x))*bell(y,.19,.04)*bell(x,0,.15)
    z += f*.0035*cos(178*q+36*y)*bell(y,-.08,.055)
    z += max(0,-cos(a))*.019*cos(7*a)*sin(pi*t)
    color = mix(hide,skin,.84*f**1.8)
    c = shade(color,1+f*(.14*brow-.84*orbit+.13*cheek+.16*ridge-.53*crease-.24*bell(q,.136,.078)*bell(y,-.029,.056))+rand(-.043,.043))
    return V((x,y,z)),c
face.grid(skull,86,144)
for i in range(9700):
    t,u = rng.random(),rng.random()
    p,c = skull(t,u)
    x,y,z = p
    if cos(u*tau) > .71+rand(-.08,.085) and y < .159+.031*cos(21*x)+rand(-.018,.021): continue
    n = V((x,y-.08,z)).normalized()
    length = rand(.033,.13)*(1+.41*bell(y,.012,.09))
    face.hair(p,n,V((x*.65,-.42 if y<.18 else -.04,-.26)),length,rand(.00055,.00182))

# Velvet along the receding forehead, combed away from the sockets.
coat = Random(87)
for i in range(1950):
    t = coat.uniform(.608,.945)
    u = coat.uniform(-.141,.141)
    p,c = skull(t,u)
    n = V((p.x,p.y-.102,p.z))
    face.hair(p,n,V((p.x+.12,.27,-.23)),rand(.01,.048),rand(.00062,.00154),shade(hide,1.14))

# Separate cornea and rotating upper lid. The iris bulges out of a dark limbal ring.
eye = Part("Gaze")
eye.oval((0,0,0),(.056,.044,.049),(.399,.331,.25,.67),34)
def iris(t,u):
    a = tau*u
    r = .0235*(t+.001)
    x,y = r*cos(a),r*sin(a)
    z = .049*sqrt(1-(x/.056)**2-(y/.044)**2)+.0007+.0026*(1-t*t)
    if t<.492: color=(.013,.009,.012,.76)
    elif t>.87: color=(.069,.05,.043,.7)
    else:
        fibre = .75+.13*cos(39*a+6*t)+.18*sin(77*a+2*t)+rand(-.16,.19)
        color=shade(mix((.926,.515,.169,.68),(.675,.62,.411,.72),(t-.41)*2.8),fibre)
    return (x,y,z),color
eye.grid(iris,14,100,caps=False)
for s in sides:
    for j in range(7):
        def vein(u):
            x = s*(.048-.022*u)
            y = .014*cos(j*2.7)+.002*sin(6*u+j)+.001*sin(20*u+j)
            return (x,y,.049*sqrt(1-(x/.056)**2-(y/.044)**2)+.0001)
        eye.cord([vein(i/11) for i in range(12)],[.00035,.00016,.00012],shade(lip,1.3),4)
eye.oval((-.008,.008,.051),(.003,.0026,.0012),(.885,.898,.825,.91),10)
eye.oval((-.013,.004,.049),(.0009,.0008,.001),(.54,.56,.52,.86),8)
eye.finish()

blink = Part("Blink")
def hood(t,u):
    a = (u-.5)*2.43
    b = .637+1.903*t
    r = .055+.0013*cos(t*17)*sin(pi*t)
    return (.061*sin(a),r*sin(b)*cos(a),r*cos(b)*cos(a)),mix(wet,skin,t**.5)
blink.grid(hood,21,30,False)
blink.cord([hood(0,i/24)[0] for i in range(25)],[.0005,.0021,.0024,.0005],lip,6)
blink.finish()

for s in sides:
    cx,cy,cz = s*.115,.068+s*.003,.163
    for lower in (False,True):
        def lid(t,u):
            a = pi*u
            x = -.058*cos(a)
            y = (.036 if not lower else -.027)*sin(a)+.103*x+.003*s*sin(a)
            z = .049*sqrt(max(.001,1-(x/.059)**2-(y/.044)**2))
            y += t*(1 if not lower else -1)*(.013+.022*sin(a))
            edge = .013+.013*sin(a)-.46*x
            return (cx+x*s*(1+.31*t),cy+y,cz+(1-t)*(z+.004)+t*edge+.009*sin(pi*t)),mix(shade(wet,.64),black,t)
        face.grid(lid,7,30,False)
        face.cord([lid(.025,i/19)[0] for i in range(20)],[.001,.0035,.003,.001],shade(lip,.61),6)
    for i in range(3):
        face.cord([(cx+s*(j*.013-.05),cy-.025-i*.009+.00085*(j-4)**2,
                    .213-.004*j-i*.002) for j in range(10)],
                   [.0002,.0028,.003,.0002],shade(skin,1.15),6)
    for i in range(320):
        u = rand(.025,.20)
        t = rand(.488,.604)
        p,c = skull(t,u*s)
        face.hair(p,V((s*.48,.6,1)),V((s,.24,-.27)),rand(.014,.041),.0011)
    for i in range(5):
        face.cord([(s*.153,.056+i*.006,.189),(s*.19,.053+i*.011,.171),
                   (s*.225,.04+i*.019,.144)],[.001,.002,.0003],shade(skin,.77),5,3)

# Rounded, furred cheek pads and a broken arch over the hollow orbits.
# Their seams are folds between muscles and short velvet, with no hard shell.
velvet = (.221,.18,.146,.283)
for s in sides:
    def pad(t,u):
        a,b = tau*u,(t-.5)*(pi-.005)
        r = cos(b)
        x = .079+.092*sin(a)*r
        y = -.037+.053*sin(b)+.068*(x-.066)+s*.009
        z = .222+.086*cos(a)*r-.18*(x-.081)
        if cos(a)>0:
            z += .004*sin(66*x+3*b)*r
        return V((s*x,y,z)),shade(velvet,.9+.14*sin(b)+.08*cos(4*a))
    face.grid(pad,24,52)
    def cheekbone(t,u):
        a,b = tau*u,(t-.5)*(pi-.005)
        x = .197+.078*sin(a)*cos(b)
        y = -.012+.074*sin(b)+.31*(x-.21)+.014*s
        z = .117+.091*cos(a)*cos(b)-.58*(x-.19)
        return V((s*x,y,z)),shade(skin,.94+.15*cos(b)+.08*sin(4*a))
    face.grid(cheekbone,21,36)
    def brow(t,u):
        a = tau*u
        x = .034+.191*t
        r = max(.001,sin(pi*t))**.45
        if s < 0: r *= 1-.52*bell(t,.573,.045)
        y = .126+.045*sin(t*pi)+.026*s*(1-t)-.021*t+.036*r*sin(a)
        z = .222-.084*t*t+.052*r*cos(a)
        return V((s*x,y,z)), shade(hide,.83+.17*cos(a))
    face.grid(brow,44,20)
    if s < 0:
        scar = [brow(.526+.085*j/18,.21-.463*j/18)[0] for j in range(19)]
        face.cord(scar,[.001,.0035,.004,.001],shade(cartilage,.82),7,2)
        for k in range(2):
            scar = [cheekbone(.91-j*.045,.089-.005*j+.012*k)[0] for j in range(17)]
            face.cord(scar,[.0007,.003,.0019,.0002],shade(cartilage,.79-.22*k),5,2)
    for i in range(1600):
        fn = pad if i<540 else cheekbone if i<1070 else brow
        t,u = rand(.04,.96),rng.random()
        p,c = fn(t,u)
        n = V((s*sin(tau*u),t-.5,cos(tau*u))) if fn!=brow else V((s*.19,sin(tau*u),cos(tau*u)))
        d = V((s*.9,-.6,-.33)) if fn!=brow else V((s*.81,.38-t,-.21))
        face.hair(p,n,d,rand(.006,.019) if fn==pad else rand(.012,.036),rand(.00062,.00132),c)
    # Whisker follicles and sparse sensory hairs.
    for i in range(21):
        u = .013+(i%7)*.024
        t = .346+.121*(i//7)+.033*sin(17*i)
        p,c = pad(t,u)
        face.oval(p,(.0023,.0021,.0014),shade(hide,.55),7)
        if i%3==0:
            face.cord([p,p+V((s*.044,.008,.021)),p+V((s*rand(.12,.21),rand(-.078,.054),.013))],
                      [.0014,.00068,.0002],shade(skin,1.52),4,3)

# A folded leaf nose and a leathery, downturned nose tip.
nose = (.076,.058,.056,.489)
def rhinarium(t,u):
    a,b = tau*u,(t-.5)*(pi-.008)
    x = .083*sin(a)*cos(b)*(.92+.26*sin(b))
    y = .013+.052*sin(b)+.014*sin(a)**2*cos(b)
    z = .303+.044*cos(a)*cos(b)+.013*bell(x,0,.017)
    return (x,y,z),shade(nose,.83+.19*cos(a)+rand(-.13,.14))
face.grid(rhinarium,24,46)
for s in sides:
    def leaf(t,u):
        a = tau*u
        width = spline([.023,.047,.03,.01,.001],t)
        x = .016+.065*t+width*sin(a)
        y = -.013+.128*t+.01*sin(pi*t)
        z = .281-.052*t+.019*sin(pi*t)+cos(a)*(.004+.012*sin(pi*t))
        return (s*x,y,z),mix(nose,shade(wet,.63),t*.87)
    face.grid(leaf,16,16)
    face.oval((s*.041,.006,.341),(.022,.011,.005),(.017,.011,.014,.225),22,s*.56)
    face.cord([(s*.011,-.008,.346),(s*.03,.016,.349),(s*.055,.026,.338),
               (s*.071,.011,.318),(s*.062,-.018,.307)],[.003,.009,.011,.008,.001],nose,10,4)
    face.cord([(s*.016,.008,.337),(s*.026,.053,.306),(s*.051,.082,.268),
               (s*.081,.115,.231)],[.011,.016,.009,.001],shade(nose,1.46),10,4)
face.cord([(0,.135,.239),(0,.105,.267),(0,.068,.299),(0,.029,.348),(0,-.013,.355)],
          [.002,.012,.014,.008,.001],shade(nose,1.43),11,4)

# Teeth follow a parabolic dental arch. The lower arcade is a separate hinge.
jaw = Part("Mandible")
jaw.oval((0,-.089,.123),(.149,.079,.114),shade(skin,.77),40)
jaw.oval((0,-.057,.128),(.147,.033,.081),hide,28)
jaw.oval((0,-.025,.148),(.107,.022,.053),(.212,.073,.079,.56),28)
for s in sides:
    jaw.cord([(s*.17,.018,0),(s*.168,-.051,.095),(s*.11,-.107,.197),(0,-.112,.21)],
             [.041,.033,.028,.031],shade(hide,1.24),12,4)
    for i in range(820):
        t = rng.random()
        a = rand(.03,1.51)
        p = V((s*.17*sin(a),-.09-.062*t,.132+.105*cos(a)*sqrt(1-t*t)))
        jaw.hair(p,V((s*sin(a),-t,cos(a))),V((s*.35,-1,-.28)),rand(.048,.116),.0016)
for part,is_low in ((face,False),(jaw,True)):
    def arch(t):
        x = (.152 if is_low else .163)*t
        if is_low: return V((x,-.038+.014*t*t+.002*sin(11*t),.213-.103*t*t))
        return V((x,-.103+.037*t*t+.005*cos(10*t)+.018*t,.256-.119*t*t))
    part.cord([arch(i/18) for i in range(-18,19)],[.016,.019,.014,.017,.013],lip,11)
    # Inner gum follows the teeth. Outer vermilion and small creases sit behind their roots.
    part.cord([arch(i/19)+V((0,-.013 if is_low else .014,-.008)) for i in range(-19,20)],
              [.009,.023,.019,.022,.009],shade(wet,1.02),10)
    part.cord([arch(i/19)+V((0,-.009 if is_low else .009,.009)) for i in range(-19,20)],
              [.006,.009,.006,.008,.004],rim,9)
    for i in range(-10,11):
        t = i/10.6
        p = arch(t)
        p.z += rand(-.005,.004)
        sign = 1 if is_low else -1
        length = rand(.033,.063) + (.058 if abs(i)==(7 if is_low else 5) else 0)
        if is_low: length = .012+.66*length
        length *= 1-.44*abs(t)**3
        if not is_low and i == -2: length *= .47
        if (not is_low and i == 6) or abs(i) >= 10: continue
        rad = (.0091+.002*abs(t))*rand(.82,1.17)
        if abs(i) == (7 if is_low else 5): rad *= 1.24
        if abs(i)>=8: p.x *= .95
        if abs(i)<3 and not is_low: rad *= 1.08
        part.cord([p,p+V((t*.003,sign*length*.42,.009)),
                   p+V((t*.003,sign*length*.77,.003 if is_low else -.011)),p+V((-t*.012+rand(-.005,.005),sign*length,-.009 if is_low else -.039))],
                  [rad,rad*.8,rad*rand(.26,.64),.0004],
                  lambda u:mix((.24,.117,.086,.51),shade(bone,.81+.14*sin(16*i)),u**.78),8,2)
face.oval((0,-.113,.088),(.16,.095,.104),black,32)
for s in sides:
    # Short folds follow the actual cheek contour.
    for j in range(4):
        path = []
        for i in range(16):
            t = i/15
            p,_ = skull(.257-.155*t+.011*j, s*(.052+.071*t+.005*j))
            path.append(p+front*.001)
        face.cord(path,[.0004,.002,.0028,.0003],shade(skin,1-.085*j),6)
    for j in range(470):
        a = rand(.66,1.48)
        y = rand(-.088,-.03)
        p = V((s*.208*sin(a),y,.205*cos(a)))
        face.hair(p,V((s,-.1,.2)),V((s*.12,-1,-.38)),rand(.035,.124),rand(.0007,.002))
    for j in range(490):
        x = rand(-.14,.14)
        y = rand(-.148,-.076)
        p = V((x,y,.12+.113*sqrt(max(.008,1-(x/.156)**2-((y+.096)/.08)**2))))
        jaw.hair(p,V((x*3,-.24,1)),V((s*.15,-1,-.39)),rand(.031,.098),.0014)
face.finish()
jaw.finish()

# Stretch skin around the jaw corners. Store the contribution of the mandible in UV0.
cheek = Part("Commissure")
for s in sides:
    def fold(t,u):
        top = V((s*(.112+.101*u),-.048+.03*u,.216-.167*u))
        low = V((s*(.105+.071*u),-.181+.049*u,.217-.155*u))
        bulge = sin(pi*t)
        p = top.lerp(low,t)
        p.x += s*(.03*sin(pi*u)+.011*bulge+.004*sin(u*37+3*t))
        p.z += bulge*(.01*cos(6*u)-.024*u)
        gain = .87+.15*sin(u*37+3*t)+.15*cos(9*u)*bulge
        return p,shade(mix(lip,skin,max(0,u)**.46),gain)
    cheek.grid(fold,19,32,False)
    for j in range(4):
        u = .011+.051*j
        cheek.cord([fold(i/12,u+.036*sin(j*.8+i*.38))[0] for i in range(13)],
                   [.004,.0021,.0032,.0027],shade(rim,.94-.08*j),6)
    for j in range(2):
        x = (.079+.016*j)*s
        cheek.cord([(x,-.09,.221),(x+s*.003,-.117,.222),(x+s*.002,-.135,.221),(x,-.148,.215)],
                   [.003,.001,.00055,.0025],(.293,.237,.206,.81),6,3)
# A dark lining follows the jaw down to hide the back of the mouth through the cheeks.
def buccal(t,u):
    a = (u-.5)*pi
    x = (.139+.008*sin(pi*t))*sin(a)
    y = -.067-.125*t
    z = .178-.104*cos(a)+.002*sin(24*t+9*a)
    return (x,y,z),shade((.063,.024,.027,.31),.69+.22*sin(24*t+9*a))
cheek.grid(buccal,16,30,False)
cheek.finish()

# Cupped pinnae. The helix curls back over the concha; branching vessels run under thin skin.
def pinna(small, torn=False):
    ear = Part("Satellite" if small else "Notched" if torn else "Pinna")
    def skinpoint(t,u):
        w = spline([.035,.083,.134,.139,.129,.117,.094,.069,.002],t)
        if torn and u>0:
            w *= 1-u**2*(.49*bell(t,.731,.022)+.25*bell(t,.67,.016)+.36*bell(t,.843,.028))
        x = w*u+.084*t**2-.016*sin(tau*t)
        z = .091*sin(pi*t)-.111*t*t+.067*u*u*sin(pi*t)**.52+.024*t*u
        z += (.0035*cos(42*t+4*u)+.003*cos(63*t-6*u))*sin(pi*t)
        return V((x,t,z))
    def shell(t,u):
        a = tau*u
        p = skinpoint(t,sin(a))
        p.z += cos(a)*(.008+.015*sin(pi*t))
        red = max(0,cos(a))**.45
        return p,shade(mix(hide,cartilage,red),.53+.47*sin(pi*t)+.06*cos(22*t+5*a))
    ear.grid(shell,15 if small else 76,12 if small else 34)
    for s in sides:
        steps = 74 if torn else 22
        ear.cord([skinpoint(i/steps,s*.96) for i in range(steps+1)],
                 [.017,.023,.015,.012,.008,.002],shade(rim,.84),5 if small else 9)
        ear.cord([skinpoint(.05+i*.055,s*(.18+i*.052))+front*.022 for i in range(14)],
                 [.006,.017,.007,.0008],rim,5 if small else 8)
    if small:
        ear.oval((.003,.239,.102),(.071,.145,.022),wet,10)
        ear.oval((.008,.245,.119),(.041,.099,.009),black,10)
        ear.cord([(-.058,.19,.107),(-.081,.34,.113),(-.041,.49,.114),
                  (.056,.56,.117),(.081,.69,.096)], [.012,.029,.019,.016,.004],rim,5,2)
    else:
        for i in range(18):
            a = rand(.11,.77)
            s = rng.choice(sides)
            t = rand(.07,.21)
            for branch in range(2):
                start = .12+branch*.34
                path = []
                for j in range(10):
                    u = j/9
                    p = skinpoint(a+t*(u*.79+branch*.21)+.012*sin(8*u+i),s*(start+u*(.85-start)))
                    p.z += .023*sqrt(1-(start+u*(.85-start))**2)
                    path.append(p)
                ear.cord(path,[.0023,.0014,.0002],(.245,.062,.069,.52),5)
        for i in range(1100):
            t = rand(.03,.94)
            u = rng.choice(sides)*rand(.91,1)
            p = skinpoint(t,u)
            ear.hair(p,V((u,0,.13)),V((u*.34,-1,-.25)),rand(.017,.068),.0013)
        ear.oval((.005,.148,.075),(.049,.079,.019),wet,20)
        ear.oval((.002,.155,.086),(.027,.057,.011),black,16)
    ear.finish()
pinna(False)
pinna(True)
pinna(False,True)

# Torso runs along the spine. Thin flanks, high scapulae, rib ridges under the pelt.
trunk = Part("Thorax")
def torso(t,u):
    a = tau*u
    z = -.647+1.155*t
    r = spline([.01,.213,.247,.212,.242,.292,.332,.337,.293,.177,.019],t)
    y = spline([.0,.016,.027,.014,.026,.057,.086,.102,.127,.17,.23],t)
    rib = .012*sin(56*t+2.7*cos(a))*sin(pi*t)**2
    h = r*.89+rib+.037*bell(t,.68,.16)
    return V(((r+rib)*sin(a),y+h*cos(a),z)),shade(hide,1+rib*17+.13*sin(9*a))
trunk.grid(torso,88,48)
for s in sides:
    trunk.cord([(s*.19,.199,.122),(s*.163,.255,.255),(s*.109,.261,.384),
                (s*.095,.253,.49)],[.108,.103,.129,.074],hide,14,4)
for i in range(14):
    p,c = torso(.12+i*.055,0)
    trunk.oval(p,(.045,.043,.053),shade(hide,1.3),10)
for i in range(11500):
    t = rand(.028,.96)
    u = rng.random()
    p,c = torso(t,u)
    n = V((sin(u*tau),cos(u*tau),.32*(t-.5)))
    length = rand(.039,.145)*(1+.55*bell(t,.71,.18))
    trunk.hair(p,n,V((p.x*.42,-.19,-1)),length,rand(.0015,.0044))
trunk.finish()

# Each unit-length tendon can telescope independently. Forked claws sit at ground contact.
for upper in (True,False):
    part = Part("Humerus" if upper else "Radius")
    def limb(t,u):
        a = tau*u
        widths = [.058,.078,.073,.054,.041,.034,.033,.033,.039,.052,.045] if upper else [
                   .046,.057,.046,.039,.031,.028,.023,.021,.022,.028,.023]
        r = spline(widths,t)*(1+.07*sin(5*a+4*t)+.042*sin(8*a-6*t))
        return V((sin(a)*r+.017*sin(t*pi),t,cos(a)*r*.9)),shade(hide,1.17+.28*sin(5*a+4*t))
    part.grid(limb,28,13)
    for i in range(4):
        part.cord([limb(t/14,(i+.38*t/14)/4)[0] for t in range(15)],
                  [.003,.005,.002,.003],shade(skin,.63),5)
    part.oval((0,0,0),(.068,.059,.063) if upper else (.059,.052,.055),hide,12)
    if upper: part.oval((0,1,0),(.053,.038,.054),skin,12)
    for i in range(690 if upper else 250):
        t = rng.random()**1.45
        u = rng.random()
        p,c = limb(t,u)
        part.hair(p,V((sin(u*tau),0,cos(u*tau))),up,rand(.032,.128)*(1-.31*t),.0021)
    part.finish()
claw = Part("Talons")
claw.oval((0,.037,0),(.047,.063,.045),skin,14)
for i in range(4):
    a = tau*i/4
    d = V((cos(a),0,sin(a)))
    n = up.cross(d)
    reach = rand(.099,.156)
    knuckle = d*reach*.66+up*.068
    claw.cord([up*.064,d*.044+up*.036,knuckle,d*reach+up*.043],
              [.023,.016,.012,.011],skin,8,2)
    claw.oval(knuckle,(.017,.017,.017),wet,8)
    claw.cord([d*reach+up*.043,d*(reach+.023)+up*.026,d*(reach+.027),d*(reach+.017)-up*.01],
              [.012,.009,.005,.0002],lambda t:mix(horn,bone,.5*t),7,2)
claw.finish()

# Long, splayed hand. UV0 marks the digit and the distance from its knuckle.
hand = Part("Hand")
hand.weights = []
hand.cord([(0,.027,0),(0,-.024,.003),(0,-.087,.002),(0,-.125,0)],
          [.027,.034,.045,.032],hide,13,3)
hand.oval((0,-.1,0),(.075,.055,.031),skin,20)
for i in range(5):
    thumb = i==4
    x = -.056+.037*i if not thumb else -.057
    y = -.135+.006*(i-1)**2 if not thumb else -.061
    base = V((x,y,-.012 if thumb else 0))
    hand.cord([(0,.02,0),(x*.4,-.052,.023),base+front*.016,base],
              [.008,.011,.008,.012],skin,8,2)
    hand.oval(base,(.021,.023,.02),hide,12)
    hand.weights.extend([(0,0)]*(len(hand.v)-len(hand.weights)))
    d = V(((i-1.6)*.183,-1,0) if not thumb else (-.81,-.52,-.168)).normalized()
    length = [.217,.256,.236,.191,.167][i]
    a = base+d*length*.4+front*.027
    b = base+d*length*.76+front*.015
    c = base+d*length-front*.019
    hand.cord([base,base.lerp(a,.53),a,a.lerp(b,.6),b,c],
              [.017,.012,.017,.011,.013,.008],skin,9,3)
    hand.oval(a,(.017,.017,.016),rim,10)
    hand.oval(b,(.013,.014,.013),wet,10)
    hand.cord([b,b.lerp(c,.52)+front*.012,c+front*.008,c+d*.016-front*.028,c+d*.005-front*.057],
              [.007,.011,.009,.005,.0004],lambda t:mix(horn,bone,.72*t*t),8,3)
    for p in hand.v[len(hand.weights):]:
        offset = V((p[0],p[2],p[1]))-base
        hand.weights.append(((i+1)/8,min(1,max(0,offset.dot(d)/.029))))
hand.finish()

if "--studio" in sys.argv:
    studio = runpy.run_path(str(Path(__file__).with_name("studio.py")))["studio"]
    studio(Path(__file__).resolve().parents[4] / "Logs")
else:
    bpy.ops.export_scene.fbx(filepath=str(out/"Vesper.fbx"),axis_forward='-Z',axis_up='Y',
        bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',colors_type='LINEAR',
        object_types={'MESH'},use_triangles=True,bake_anim=False,add_leaf_bones=False)
