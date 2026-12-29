"""Blender background authoring: python in Blender, from the project root.
The exported meshes share a pivot. The .blend spaces the models out for editing.
Coordinates below are metres, Y up, Z forward. Alpha is the emissive mask.
"""
from pathlib import Path
from math import sin, cos, pi, tau, sqrt
from random import Random
import bpy
import bmesh
from mathutils import Vector as V

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
folder = Path(__file__).resolve().parent
rng = Random(314)
rand = rng.uniform
up = V((0, 1, 0))

def tint(c, gain):
    return tuple(min(1, v*gain) for v in c[:3]) + (c[3],)

def radial(a, r, h):
    return V((r*cos(a), h, r*sin(a)))

mat = bpy.data.materials.new("Obsidian / silk / embers")
mat.use_nodes = True
nodes = mat.node_tree.nodes
bsdf = nodes.get("Principled BSDF")
paint = nodes.new("ShaderNodeVertexColor")
paint.layer_name = "Chitin"
paint.location = (-500, 300)
for output, socket in (("Color", "Base Color"), ("Color", "Emission Color"), ("Alpha", "Emission Strength")):
    mat.node_tree.links.new(paint.outputs[output], bsdf.inputs[socket])
bsdf.inputs["Roughness"].default_value = .33

class Form:
    def __init__(self, name):
        self.name = name
        self.v, self.faces, self.paint = [], [], []

    def vertex(self, point, color):
        self.v.append((point[0], point[2], point[1]))
        self.paint.append(color)
        return len(self.v)-1

    def rings(self, rows, caps=True):
        last = None
        for row in rows:
            ring = [self.vertex(p,c) for p,c in row]
            if last:
                for j in range(len(ring)):
                    self.faces.append((last[j-1],last[j],ring[j],ring[j-1]))
            elif caps:
                self.faces.append(ring[::-1])
            last = ring
        if caps:
            self.faces.append(last)

    def oval(self, centre, radii, col, n=8, m=5):
        def row(i):
            a = (pi-.018)*(i/m-.5)
            for j in range(n):
                b = tau*j/n
                xyz = V((cos(b)*cos(a)*radii[0],sin(a)*radii[1],sin(b)*cos(a)*radii[2]))
                yield V(centre)+xyz, tint(col, .66+.42*i/m)
        self.rings(row(i) for i in range(m+1))

    def tube(self, points, radii, col, n=5):
        points = list(map(V, points))
        rows = []
        basis = None
        for i,p in enumerate(points):
            d = (points[min(i+1,len(points)-1)]-points[max(i-1,0)]).normalized()
            if basis is None:
                basis = d.orthogonal().normalized()
            axis = d.cross(basis).normalized()
            basis = axis.cross(d).normalized()
            color = col[i] if isinstance(col,list) else col
            rows.append([(p + (basis*cos(tau*j/n)+axis*sin(tau*j/n))*radii[i], color) for j in range(n)])
        self.rings(rows)

    def finish(self):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.v,[],self.faces)
        mesh.update()
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
        bm.to_mesh(mesh)
        bm.free()
        mesh.polygons.foreach_set('use_smooth',[True]*len(mesh.polygons))
        attr = mesh.color_attributes.new(name="Chitin",type='FLOAT_COLOR',domain='POINT')
        attr.data.foreach_set("color",[v for c in self.paint for v in c])
        mesh.materials.append(mat)
        obj = bpy.data.objects.new(self.name,mesh)
        bpy.context.collection.objects.link(obj)
        print(self.name, len(mesh.vertices), "vertices")
        return obj

black = (.009,.006,.014,0)
shell = (.035,.026,.052,0)
ridge = (.101,.087,.13,0)
wine = (.15,.011,.022,.035)
blood = (.37,.018,.012,.14)
tip = (.76,.52,.314,.065)
bone = (.36,.215,.12,0)
eye = (1,.032,.004,1)
hair = (.157,.127,.148,0)

def spider(frame, far=False):
    a = Form("WeaverFar" if far else "Weaver%d"%frame)
    phase = tau*frame/6
    lift = .002*sin(phase*2)
    a.oval((0,.059+lift,-.048),(.046,.044,.061),shell,6 if far else 12,4 if far else 8)
    a.oval((0,.052,.03),(.037,.031,.042),black,6 if far else 10,4 if far else 6)
    for s in (-1,1):
        for j in range(4):
            beat = phase + pi*(j+(s==1)) + j*.32
            root = V((.024*s,.05,.009+(j-1.5)*.014))
            knee = V(((.084-.011*abs(j-1.5))*s,.112+.009*cos(beat),(-.088,-.029,.041,.092)[j]+.012*sin(beat)))
            foot = V(((.153-.032*abs(j-1.5))*s,.002+.031*max(0,cos(beat)),
                      (-.135,-.051,.065,.148)[j]+.024*sin(beat)))
            mid = knee.lerp(foot,.65)+V((.009*s,0,0))
            if far:
                a.tube([root,knee,foot],[.012,.008,.001],[black,ridge,black],3)
                continue
            a.tube([root,root.lerp(knee,.35),root.lerp(knee,.78),knee, knee.lerp(mid,.16),
                    mid,mid.lerp(foot,.7),foot,foot+V((-.009*s,0,.002))],
                   [.009,.012,.007,.009,.0065,.005,.0028,.002,.0003],
                   [wine,shell,black,ridge,wine,shell,ridge,black,tip])
            for k in range(3):
                start = knee.lerp(mid,.02+k*.22)
                a.tube([start,start+V((.018*s,.024-.003*k,.006*(j-1)))],[.0024,.00014],hair,3)
        # Recurved chelicerae, guarding pedipalps and eight eyes.
        a.oval((s*.014,.041,.071),(.013,.018,.012),wine,6,4)
        a.tube([(s*.018,.04,.074),(s*.019,.032,.09),(s*.012,.019,.099),(s*.004,.015,.095)],
               [.009,.006,.003,.00025],[wine,bone,tip,tip])
        for x,y,z,r in [(12,62,69,8)] if far else [(10,62,69,8),(23,60,61,5),(29,56,52,4),(18,73,53,4)]:
            a.oval((s*x*.001,y*.001,z*.001),(.001*r,)*3,eye,5,3)
        if far:
            continue
        a.tube([(s*.024,.036,.055),(s*.044,.042,.08),(s*.035,.024,.094)],
               [.007,.005,.0004],[shell,wine,bone])
        for j in range(3):
            z = -.024-j*.022
            a.tube([(0,.103+lift,z-.011),(s*.014,.101+lift,z),(s*.032,.088+lift,z+.004)],
                   [.003,.004,.00028],[wine,blood,wine],4)
        for k in range(9):
            b = -.7 + k*.18
            p = V((s*.037*cos(b),.084+lift,-.05+.048*sin(b)))
            a.tube([p,p+V((.014*s,.011,-.014))],[.002,.00018],hair,3)
    return a.finish()

def pit():
    a = Form("WidowHollow")
    def edge(t):
        return 1+.039*sin(5*t)+.026*cos(9*t)+.022*sin(17*t)
    def ring(r,h,c):
        for i in range(120):
            t = i*tau/120
            fold = .5+.5*cos(31*t+.8*sin(9*t))
            yield radial(t,r*edge(t),h+(.014*sin(7*t)+fold*.018)*r),tint(c,.58+.54*fold)
    # A deep, progressively darker false throat above the intact collision floor.
    a.rings(ring(r,h,c) for r,h,c in [
        (.005,.042,(0,0,0,0)),(.345,.061,(0,0,0,0)),(.413,.087,(.002,0,.002,0)),
        (.466,.118,(.013,.002,.004,0)),(.482,.143,wine),(.514,.16,black),
        (.53,.21,wine),(.57,.249,shell),(.62,.233,black),(.74,.172,shell),(.94,-.095,black)])
    for i in range(38):
        t = i*tau/38
        r = edge(t)
        # Uneven radial plates, tapered towards the inner lip.
        a.tube([radial(t,1.02*r,-.075),radial(t+.04,.81*r,.054),radial(t+.015,.67*r,.158),
                radial(t,.592*r,.206),radial(t-.03,.556*r,rand(.225,.335))],
               [.034,rand(.09,.145),.091,.052,.002],[black,tint(ridge,rand(.4,1)),shell,black,ridge],7)
        for j in range(2):
            b = t + j*.072
            f = edge(b)
            length = rand(.065,.19) * (1 if j==0 else .7)
            a.tube([radial(b,.566*f,.208),radial(b,.517*f,.23),radial(b+.018,(.5-length*.48)*f,.192),
                    radial(b+.046,(.5-length)*f,.111)],
                   [.029,.019,.011,.00045],[wine,bone,tip,tip],6)
        for j in range(4):
            b = t+rand(-.057,.055)
            a.tube([radial(b,.69*r,.186),radial(b+.04,.74*r,.28),radial(b+.06,.84*r,rand(.24,.34))],
                   [.005,.002,.00018],[black,shell,hair],3)
    # Tangled strands bridge only portions of the opening. Leave a dark centre.
    silk = (.36,.335,.317,.055)
    for base in (.37,2.1,3.98,5.64):
        cords = []
        for i in range(8):
            b = base+i*.13
            p = radial(b,.68*edge(b),.273)
            q = radial(base+.43,.345,.113)
            cords.append([p.lerp(q,j/5)+up*(rand(-.012,.012)-.025*sin(pi*j/5)) for j in range(6)])
            a.tube(cords[-1],[.0028]*6,tint(silk,rand(.35,.91)),3)
        for i in range(1,5):
            a.tube([line[i] for line in cords],[.0018]*8,silk,3)
        for i in range(15):
            b = base+rand(-.19,.12)
            r = rand(.017,.046)
            a.oval(radial(b,rand(.685,.85),rand(.12,.227)),(r,r*1.35,r),tint(bone,rand(.45,1.5)),7,5)
    return a.finish()

poses = [spider(i) for i in range(6)] + [spider(0,True)]
hollow = pit()
bpy.ops.export_scene.fbx(filepath=str(folder.parent/"Prefabs"/"Brood.fbx"),
    axis_forward='-Z',axis_up='Y',bake_space_transform=True,apply_scale_options='FBX_SCALE_UNITS',
    colors_type='LINEAR',object_types={'MESH'},use_triangles=True,bake_anim=False,add_leaf_bones=False)
for i,obj in enumerate(poses):
    obj.location = ((i-3)*.4, -1.32, 0)
for area in bpy.context.screen.areas:
    if area.type == 'VIEW_3D':
        area.spaces.active.shading.color_type = 'VERTEX'
        area.spaces.active.region_3d.view_distance = 3
bpy.ops.wm.save_as_mainfile(filepath=str(folder/"Brood.blend"), compress=True)
