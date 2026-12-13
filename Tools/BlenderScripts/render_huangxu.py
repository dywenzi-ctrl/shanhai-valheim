"""blender -b -P Tools/BlenderScripts/render_huangxu.py。使用与 Unity 一致的关节和顶点，导出预览。"""
import sys
import os
from pathlib import Path
import bpy
from mathutils import Vector
from math import pi, radians
sys.path.insert(0,str(Path(__file__).parent))
import huangxu as hx

bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
out=Path(__file__).resolve().parents[2]/'docs/previews'
pigment=bpy.data.materials.new('Pigment')
pigment.use_nodes=True
nodes=pigment.node_tree.nodes
vc=nodes.new('ShaderNodeVertexColor')
vc.layer_name='Col'
link=pigment.node_tree.links.new
tex=nodes.new('ShaderNodeTexImage')
tex.image=bpy.data.images.load(str(hx.OUT/'Roughspun.png'))
tex.interpolation='Closest'
mix=nodes.new('ShaderNodeMixRGB')
mix.blend_type='MULTIPLY'
mix.inputs[0].default_value=1
link(vc.outputs[0],mix.inputs[1])
link(tex.outputs[0],mix.inputs[2])
boost=nodes.new('ShaderNodeVectorMath')
boost.operation='SCALE'
boost.inputs['Scale'].default_value=2
link(mix.outputs[0],boost.inputs[0])
link(boost.outputs[0],nodes.get('Principled BSDF').inputs['Base Color'])
nodes.get('Principled BSDF').inputs['Roughness'].default_value=.82


def actor(name,x,y=0,angle=0,scale=1):
    parts={}
    pivot=bpy.data.objects.new(name,None)
    scene.collection.objects.link(pivot)
    pivot.location=(x,y,0)
    pivot.rotation_euler=(pi/2,0,radians(angle))
    pivot.scale=(scale,)*3
    for joint,(parent,coords,triangles) in hx.assets[name].items():
        mesh=None
        if triangles:
            mesh=bpy.data.meshes.new(joint)
            mesh.from_pydata([v for c,vs in triangles for v in vs],[],[(i*3,i*3+1,i*3+2) for i in range(len(triangles))])
            mesh.update()
            uv=mesh.uv_layers.new()
            layer=mesh.color_attributes.new(name='Col',type='BYTE_COLOR',domain='CORNER')
            for i,(color,verts) in enumerate(triangles):
                col=tuple((v/255)**2.2 for v in bytes.fromhex(color))+(1,)
                n=mesh.polygons[i].normal
                axis=max(range(3),key=lambda k:abs(n[k]))
                for j,(x,y,z) in enumerate(verts):
                    layer.data[i*3+j].color=col
                    uv.data[i*3+j].uv=((z if axis==0 else x)*1.13,(z if axis==1 else y)*1.13)
            mesh.materials.append(pigment)
        obj=bpy.data.objects.new(joint,mesh)
        obj.parent=parts.get(parent,pivot)
        obj.location=coords
        obj.rotation_mode='ZXY'
        scene.collection.objects.link(obj)
        parts[joint]=obj
    if name[0] in ('M','F'):
        parts['root'].location.y+=hx.pose('Idle',.2)[0]
        for joint,angles in hx.pose('Idle',.2)[1].items():
            parts[joint].rotation_euler=tuple(radians(v) for v in angles)
        parts['head'].rotation_euler.y=radians(-9)
    return parts


def scenery():
    # 只在展示图搭景。树石与远山是摄影布景，角色和祭坛直接取游戏网格。
    import random
    r=random.Random(419)
    rand=r.uniform
    actor('M1',-.68,0,21)
    actor('F1',.68,.05,148)
    actor('Shrine',.16,9,-8,.83)
    hx.begin('Scenery')
    hx.part()
    ball,bar=hx.ball,hx.bar
    for i in range(180):
        x=rand(-9,9)
        d=rand(.94,13)
        a=rand(.4,1.4)
        ball(x,-.26-a*.52,-d,a,a*.66,a*.86,r.choice(['655c46','475447','3b4336','726b54']),6)
    for x,d in [(-.72,0),(.68,.05)]:
        hx.rings(x,0,-d,[(-.77,1.04,1),(-.162,.77,.659),(-.004,.588,.58)],['39413c','646452'],8)
    for i in range(1900):
        x=rand(-4,4)
        d=rand(-.86,7.7)
        if abs(d)<.38 and abs(x)<1: continue
        h=rand(.056,.224)
        col=r.choice(['8b893f','957737','746934','adb04d','536335','55642c','363f24'])
        for j in range(3):
            a=x+rand(-.06,.06)
            hx.poly([(a,-.03,-d),(a+.027,-.03,-d),(a+rand(-.091,.091),h*rand(.47,1.16),-d+.045)],col,(0,0,-d-.5))
    for i in range(63):
        d=rand(4,28)
        x=r.choice([-1,1])*rand(1.9,d*.53+2)
        h=rand(4.4,10)
        w=h*.024
        col=r.choice(['40372b','433e34','39332a'])
        top=x+rand(-.65,.65)
        bar((x,-.3,-d),(top,h,-d),w,col,.042)
        for j in range(13):
            y=h*(.34+.047*j)
            dx=(-1)**j*rand(.58,1.46)*(1-j/21)
            z=-d+rand(-.64,.64)
            end=top+dx
            bar((x+(top-x)*y/h,y,-d),(end,y+.48,z),.056,col,.019,5)
            for k in range(3):
                rad=rand(.43,1.02)
                ball(end+rand(-.28,.28),y+.57+rand(-.18,.18),z+rand(-.24,.24),rad,rad*.29,rad*.81,
                     r.choice(['344333','394832','556237','21382c','515a34']),5)
    for i in range(66):
        d=rand(28,85)
        x=rand(-.5,.5)*d
        h=rand(.09,.37)*d
        w=rand(.06,.13)*d
        hx.rings(x,0,-d,[(-2,w,w),(.59*h,w*.7,w*.91),(.91*h,w*.45,w*.75),(h,w*.18,w*.28)],
                 r.choice(['405655','324846','374442']),6)
    actor('Scenery',0)
    # 远景按相机距离融入青灰山岚
    graph=pigment.node_tree
    depth=nodes.new('ShaderNodeCameraData')
    mist=nodes.new('ShaderNodeMapRange')
    mist.inputs[1].default_value=5
    mist.inputs[2].default_value=36
    mist.inputs[3].default_value=0
    mist.inputs[4].default_value=.9
    link(depth.outputs['View Distance'],mist.inputs[0])
    fog=nodes.new('ShaderNodeEmission')
    fog.inputs[0].default_value=(.315,.44,.448,1)
    haze=nodes.new('ShaderNodeMixShader')
    link(mist.outputs[0],haze.inputs[0])
    link(nodes.get('Principled BSDF').outputs[0],haze.inputs[1])
    link(fog.outputs[0],haze.inputs[2])
    link(haze.outputs[0],nodes.get('Material Output').inputs[0])


landscape=os.getenv('SHOW_LANDSCAPE')

portraits=os.getenv("SHOW_PORTRAITS")
pair=os.getenv('SHOW_PAIR')
video=os.getenv("SHOW_ACTIONS")
monsters=os.getenv("SHOW_BEASTS")
if landscape:
    scenery()
    span=3.7
    height=.915
elif video:
    dancers=[actor('M0',-1.48,0,33),actor('F1',-.5,0,-24),actor('M2',.51,0,148),actor('F3',1.51,0,211)]
    fps=24
    frame=1
    for clip in ['Idle','Walk','Run','Jump','Gather','Strike','Guard','Hit','Salute']:
        count=round(hx.clips[clip]*fps)
        for repeat in range(2 if clip in ('Run','Walk','Strike') else 1):
            for k in range(count):
                bob,poses=hx.pose(clip,k/count)
                for parts in dancers:
                    root=parts['root']
                    root.location.y=.888+bob+(.38*hx.sin(k*pi/count) if clip=='Jump' else 0)
                    root.keyframe_insert('location',frame=frame)
                    for joint,angles in poses.items():
                        parts[joint].rotation_euler=tuple(radians(v) for v in angles)
                        parts[joint].keyframe_insert('rotation_euler',frame=frame)
                frame+=1
    scene.frame_start=1
    scene.frame_end=frame-1
    scene.render.fps=fps
    span=4.94
    height=1.15
elif portraits:
    for i in range(8):
        actor(('F' if i%2 else 'M')+str(i//2),(i-3.5)*1.21,0,20)
    span=9.68
    height=.939
elif pair:
    actor('M1',-.53,0,24)
    actor('F1',.53,0,150)
    span=2.63
    height=.914
elif monsters:
    for i in range(7):
        actor("Beast"+str(i),(i-3)*3.49,0,14 if i<3 else -14,.78 if i in (1,3) else 1)
    span=25.3
    height=1.59
else:
    for i in range(4):
        for j in range(2):actor(('M' if (i+j)%2==0 else 'F')+str(i), (i-1.5)*2.064+(j-.5)*.958,0, (-19 if j==0 else 165))
    span=8.64
    height=1

bpy.ops.object.camera_add(location=(0,-16,height+1.29))
cam=bpy.context.object
scene.camera=cam
cam.rotation_euler=(Vector((0,0,height))-cam.location).to_track_quat('-Z','Y').to_euler()
cam.data.type='ORTHO'
cam.data.ortho_scale=span
if landscape:
    cam.data.type='PERSP'
    cam.location=(0,-4.82,.754)
    cam.data.lens=46
    cam.rotation_euler=(Vector((0,0,height))-cam.location).to_track_quat('-Z','Y').to_euler()
    cam.data.dof.use_dof=True
    cam.data.dof.focus_distance=4.82
    cam.data.dof.aperture_fstop=2.2
bpy.ops.mesh.primitive_plane_add(size=5000,location=(0,0,-.199 if landscape else -.009))
floor=bpy.data.materials.new('青黛')
bpy.context.object.hide_render=bool(portraits)
floor.use_nodes=True
base=floor.node_tree.nodes.get('Principled BSDF')
base.inputs['Base Color'].default_value=(.052,.074,.071,1)
base.inputs['Roughness'].default_value=1
base.inputs['Specular IOR Level'].default_value=0
bpy.context.object.data.materials.append(floor)
scene.world=bpy.data.worlds.new('Mist')
scene.world.use_nodes=True
scene.world.node_tree.nodes.get('Background').inputs[0].default_value=(.21,.31,.36,1)
for rotation,energy,color in [((.68,-.57,-.17),4.6,(1,.84,.69)),((-.94,.4,.1),6.1,(1,.74,.46))]:
    bpy.ops.object.light_add(type='SUN',rotation=rotation)
    light=bpy.context.object.data
    light.energy=energy
    light.color=color
    light.angle=.21
scene.render.engine='CYCLES'
scene.cycles.samples=4 if video else 14
scene.view_settings.look='AgX - Medium High Contrast'
scene.render.resolution_percentage=100
scene.render.resolution_x=864 if video else 1856
scene.render.resolution_y=486 if video else 1480 if pair else 482 if monsters else 558
if landscape:
    scene.cycles.samples=12
    scene.render.resolution_x=1664
    scene.render.resolution_y=936
    scene.world.node_tree.nodes.get('Background').inputs[0].default_value=(.61,.75,.82,1)
    scene.render.filepath=str(out/'Qingqiu.png')
    bpy.ops.render.render(write_still=True)
elif portraits:
    scene.render.film_transparent=True
    scene.render.resolution_x=2048
    scene.render.resolution_y=448
    scene.render.image_settings.color_mode='RGBA'
    scene.render.filepath=str(hx.OUT/'Dress.png')
    bpy.ops.render.render(write_still=True)
elif video:
    scene.render.image_settings.file_format='PNG'
    scene.render.filepath='/tmp/huangxu-final/frame_'
    bpy.ops.render.render(animation=True)
else:
    scene.render.filepath=str(out/('Deerskin.png' if pair else 'MountainSpirits.png' if monsters else 'Travellers.png'))
    bpy.ops.render.render(write_still=True)
