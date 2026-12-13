"""Blender -b -P render_catalog.py：从实际材料与构件模型绘制 8×5 透明图集。"""
import json
from pathlib import Path

import bpy
from mathutils import Vector

CATALOG = Path(__file__).resolve().parents[2] / "My/Assets/Resources/ShanHai/BuildingCatalog.json"

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(CATALOG.parent / "Jingwei.fbx"))
order = ["Bamboo", "Timber", "Stone", "CopperOre", "Plank", "IronFitting", "IronOre"]
models = [bpy.data.objects["Stock"+name] for name in order]
for piece in json.loads(CATALOG.read_text(encoding="utf-8"))["pieces"]:
    models.append(bpy.data.objects["Piece_"+piece["id"]])
pigment = bpy.data.materials.new("Pigment")
pigment.use_nodes = True
nodes = pigment.node_tree.nodes
color = nodes.new("ShaderNodeVertexColor")
color.layer_name = "Pigment"
# 用与 LodgePigment 相同的顶点色标记取样，确保图标与场景中的构件对应。
link = pigment.node_tree.links.new
tex = nodes.new("ShaderNodeTexImage")
tex.image = bpy.data.images.load(str(CATALOG.parent / "WoodStoneGlaze.png"))
tex.interpolation = 'Closest'
channels = nodes.new("ShaderNodeSeparateColor")
link(tex.outputs[0],channels.inputs[0])


def operation(op,a,b):
    node = nodes.new("ShaderNodeMath")
    node.operation = op
    for i, value in enumerate((a,b)):
        if isinstance(value, (int,float)):
            node.inputs[i].default_value = value
        else:
            link(value,node.inputs[i])
    return node.outputs[0]


shade = .5
for index in range(3):
    mask = operation('COMPARE',color.outputs[1],index/3)
    mask.node.inputs[2].default_value = .05
    delta = operation('SUBTRACT',channels.outputs[index],.5)
    shade = operation('ADD',shade,operation('MULTIPLY',delta,mask))
scale = nodes.new("ShaderNodeVectorMath")
scale.operation = 'SCALE'
link(color.outputs[0],scale.inputs[0])
link(operation('ADD',operation('MULTIPLY',shade,1.6),.2),scale.inputs['Scale'])
link(scale.outputs[0], nodes.get("Principled BSDF").inputs["Base Color"])
for obj in list(bpy.context.scene.objects):
    if obj not in models:
        bpy.data.objects.remove(obj, do_unlink=True)
    else:
        obj.data.materials.clear()
        obj.data.materials.append(pigment)
        obj.select_set(False)

scene = bpy.context.scene
assert len(models) == 40
for i, obj in enumerate(models):
    rotation = Vector((-4, 7, -6.2)).to_track_quat('-Z','Y').inverted()
    obj.rotation_euler = rotation.to_euler()
    coords = [rotation @ v.co for v in obj.data.vertices]
    low = Vector(min(p[j] for p in coords) for j in range(3))
    high = Vector(max(p[j] for p in coords) for j in range(3))
    size = .85 / max((high-low).xy)
    obj.scale = (size,)*3
    obj.location = Vector((i%8-3.5, 2-i//8, 0)) - (low+high)*size*.5
    obj.visible_shadow = False

bpy.ops.object.camera_add(location=(0,0,10))
scene.camera = bpy.context.object
scene.camera.data.type = 'ORTHO'
scene.camera.data.ortho_scale = 8
bpy.ops.object.light_add(type='SUN', rotation=(.62,.55,-.18))
bpy.context.object.data.energy = 3.2
scene.world = bpy.data.worlds.new("Ambient")
scene.world.use_nodes = True
scene.world.node_tree.nodes.get("Background").inputs[0].default_value = (.62,.74,.87,1)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 10
scene.render.film_transparent = True
scene.render.resolution_x = 1536
scene.render.resolution_y = 960
scene.render.resolution_percentage = 100
scene.view_settings.look = 'AgX - Medium High Contrast'
scene.render.filepath = str(CATALOG.parent / "Catalog.png")
bpy.ops.render.render(write_still=True)
