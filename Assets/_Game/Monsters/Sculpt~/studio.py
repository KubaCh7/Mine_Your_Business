# Open the Unity idle pose as editable meshes. The live animation stays in MonsterMotion.
# Unity: run VesperCheck.Run with -vesperPose, then run vesper.py in Blender with -- --studio.
import bpy
import json
from mathutils import Vector as V
from mathutils import Matrix

def studio(logs):
    swap = Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))
    def transform(m):
        return swap @ Matrix([[m[f'e{i}{j}'] for j in range(4)] for i in range(4)]) @ swap

    def deform(mesh, joints):
        # Resolve the original vertex indices via UV loops before posing each mesh.
        uv = mesh.uv_layers.active
        if uv:
            coords = [None] * len(mesh.vertices)
            for loop in mesh.loops:
                coords[loop.vertex_index] = uv.data[loop.index].uv
        for v in mesh.vertices:
            p = v.co.copy()
            if len(joints)==3:
                root = 1-min(1,max(0,(p.z-.21)/.36))
                tip = min(1,max(0,(p.z-.59)/.37))
                v.co = (joints[0] @ p)*root + (joints[1] @ p)*(1-root-tip) + (joints[2] @ p)*tip
            else:
                u, weight = coords[v.index]
                joint = round(8*u)
                if len(joints)==2:
                    joint, weight = 1,u
                v.co = (joints[0] @ p).lerp(joints[joint] @ p,weight)
        mesh.update()

    collection = bpy.context.collection
    originals = list(collection.objects)
    source = {o.name:o.data for o in originals}
    groups = {}
    for name in ('Face','Pinnae','Torso','Arms','Legs'):
        group = bpy.data.collections.new(name)
        collection.children.link(group)
        groups[name] = group
    mat = bpy.data.materials.new("Vesper | Hide and keratin")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    surface = nodes.get("Principled BSDF")
    attr = nodes.new("ShaderNodeVertexColor")
    attr.layer_name = 'Skin'
    attr.location = (-780,230)
    gloss = nodes.new("ShaderNodeMath")
    gloss.operation = 'SUBTRACT'
    gloss.inputs[0].default_value = 1.
    gloss.location = (-480,40)
    links = mat.node_tree.links
    links.new(attr.outputs['Color'],surface.inputs['Base Color'])
    links.new(attr.outputs['Alpha'],gloss.inputs[1])
    links.new(gloss.outputs[0],surface.inputs['Roughness'])
    for line in (logs/'Vesper-pose.jsonl').read_text(encoding='utf-8-sig').splitlines():
        piece = json.loads(line)
        mesh = source[piece['mesh']]
        joints = piece.get('joints')
        if joints:
            mesh = mesh.copy()
            deform(mesh,[transform(m) for m in joints])
        if not mesh.materials:
            mesh.materials.append(mat)
            colors = mesh.color_attributes['Skin']
            for v in colors.data:
                r,g,b,a = v.color
                v.color_srgb = (r,g,b,a)
        name = piece['name']
        if piece['mesh'] in ('Humerus','Radius','Talons','Hand'):
            kind = 'Arms' if int(''.join(i for i in name if i.isdigit())) < 4 else 'Legs'
        elif piece['mesh'] in ('Pinna','Notched','Satellite'):
            kind = 'Pinnae'
        else:
            kind = 'Torso' if piece['mesh']=='Thorax' else 'Face'
        part = bpy.data.objects.new(name,mesh)
        groups[kind].objects.link(part)
        part.matrix_world = transform(piece['world'])

    for obj in originals:
        bpy.data.objects.remove(obj, do_unlink=True)
    for mesh in source.values():
        if mesh.users==0: bpy.data.meshes.remove(mesh)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 1600
    scene.world = bpy.data.worlds.new("Slate")
    scene.world.use_nodes = True
    background = scene.world.node_tree.nodes.get('Background')
    background.inputs['Color'].default_value = (.006,.011,.019,1)
    background.inputs['Strength'].default_value = .7
    scene.view_settings.look = 'AgX - Medium High Contrast'
    studio = bpy.data.collections.new("Studio")
    collection.children.link(studio)
    # A separate, hideable photographic floor. Keep the modelling view clear.
    floor = bpy.data.meshes.new("Floor")
    floor.from_pydata([(-60,-60,0),(60,-60,0),(60,60,0),(-60,60,0)],[],[(0,1,2,3)])
    floor.update()
    ground = bpy.data.objects.new("Shadow floor",floor)
    studio.objects.link(ground)
    ground.hide_set(True)
    ground_material = bpy.data.materials.new("Charcoal")
    ground_material.use_nodes = True
    base = ground_material.node_tree.nodes.get('Principled BSDF')
    base.inputs['Base Color'].default_value = (.007,.011,.019,1)
    base.inputs['Roughness'].default_value = .63
    ground.data.materials.append(ground_material)
    def place(name,data,point,focus):
        obj = bpy.data.objects.new(name,data)
        studio.objects.link(obj)
        obj.location = point
        obj.rotation_euler = (V(focus)-V(point)).to_track_quat('-Z','Y').to_euler()
        return obj
    for name, pos, color, size, power in (
            ('Warm',(-3,4,4),(1,.81,.65),3,610),
            ('Rim',(1,-3,3.8),(.41,.69,1),1.85,1050),
            ('Bounce',(2,1.7,1.1),(.72,.79,1),2,115)):
        light = bpy.data.lights.new(name,'AREA')
        light.energy,light.color,light.shape,light.size = power,color,'DISK',size
        place(name,light,pos,(0,0,1.8))
    camera = place("Portrait",bpy.data.cameras.new("Portrait"),(-1.68,6.72,1.63),(0,0,1.47))
    camera.data.lens = 55
    scene.camera = camera
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type != 'VIEW_3D': continue
            v = area.spaces.active
            v.overlay.show_overlays = False
            v.shading.type = 'SOLID'
            v.shading.color_type = 'VERTEX'
            v.shading.show_cavity = True
            v.region_3d.view_location = (0,0,1.68)
            v.region_3d.view_rotation = camera.rotation_euler.to_quaternion()
            v.region_3d.view_distance = 5.8
    print("Vesper meshes:",sum(len(c.objects) for c in groups.values()),flush=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(logs/"Vesper.blend"),compress=True)
