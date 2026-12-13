"""精卫归巢 · 原创低模模型。用 Blender -b -P jingwei_lodge.py 重新生成。
米制坐标，局部 -Y 为南。每个命名组单独合批，顶点色由内置管线着色器读取。
"""
import math
import random
import sys
from math import cos, pi, sin
from pathlib import Path

import bpy
from mathutils import Vector

OUT = Path(__file__).resolve().parents[2] / "My/Assets/Resources/ShanHai"
rng = random.Random(1928)
bpy.ops.wm.read_factory_settings(use_empty=True)
vertices, faces, colors = [], [], []
ink, tile, jade = "182e3a", "285465", "437c7b"
lacquer, vermilion, wood = "672b22", "ad3925", "854835"
brass, sun, linen = "d99945", "ffcc65", "f4dfbb"
granite, slate, chalk = "747875", "485960", "b5b29c"
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'


def color(hexcode):
    return tuple((int(hexcode[i:i+2], 16) / 255) ** 2.2 for i in (0, 2, 4)) + (1,)


def shape(points, polygons, paint):
    offset = len(vertices)
    vertices.extend(points)
    for poly in polygons:
        faces.append(tuple(offset + i for i in poly))
        colors.append(paint)


def finish(name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    if mesh.validate() or min(p.area for p in mesh.polygons) < 1e-8:
        raise ValueError(name)
    layer = mesh.color_attributes.new(name="Pigment", type='BYTE_COLOR', domain='CORNER')
    for poly, paint in zip(mesh.polygons, colors):
        value = color(paint)
        for i in poly.loop_indices:
            layer.data[i].color = value
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    vertices.clear()
    faces.clear()
    colors.clear()
    return obj


def rod(a, b, r, paint, end=None, sides=8):
    a, b = Vector(a), Vector(b)
    axis = (b-a).normalized()
    u = axis.orthogonal().normalized()
    v = axis.cross(u)
    ring = [cos(2*pi*i/sides)*u + sin(2*pi*i/sides)*v for i in range(sides)]
    points = [a+r*d for d in ring] + [b+(r if end is None else end)*d for d in ring]
    polygons = [tuple(reversed(range(sides))), tuple(range(sides, 2*sides))]
    for i in range(sides):
        j = (i+1) % sides
        polygons.append((i, j, j+sides, i+sides))
    shape(points, polygons, paint)


def post(x, y, z, top, radius, paint, end=None, sides=12):
    rod((x, y, z), (x, y, top), radius, paint, end, sides)


def box(x, y, z, w, d, h, paint, angle=0):
    points = [(x+a*w*cos(angle)-b*d*sin(angle), y+a*w*sin(angle)+b*d*cos(angle), z+c*h)
              for c in (-.5, .5) for a, b in ((-.5,-.5),(.5,-.5),(.5,.5),(-.5,.5))]
    shape(points, [(3,2,1,0),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)], paint)


def oval(x, y, z, w, d, h, paint, sides=8):
    points = [(x+w*cos(a)*cos(t), y+d*cos(a)*sin(t), z+h*sin(a))
              for a in (-.86, 0, .86) for t in (2*pi*i/sides for i in range(sides))]
    polys = []
    for i in range(sides):
        j = (i+1) % sides
        for k in (0, sides):
            polys.append((k+i, k+j, k+j+sides, k+i+sides))
        polys.extend([(j,i,sides*3),(i+2*sides,j+2*sides,sides*3+1)])
    shape(points + [(x,y,z-h),(x,y,z+h)], polys, paint)


def stonework():
    box(0, 0, .19, 6, 4, .58, slate)
    for i in range(6):
        for j in range(4):
            box(i-2.5, j-1.5, .53, .99, .99, .14, rng.choice([granite, "818481", "828682"]))
    for sign in (-1, 1):
        for x in range(-3,3):
            box(x+.5, sign*1.93, .28, .987, .18, .35, "727677")
        for y in range(-2,2):
            box(sign*2.93, y+.5, .28, .18, .987, .35, granite)
    for i in range(3):
        box(0, -2.98+.39*i, .095*(i+1), 2.32, .38, .19*(i+1), chalk)
    for i in range(6):
        box(rng.uniform(-.1,.1), -3.59-.55*i, .015, rng.uniform(1.3,1.9), .49, .06, granite, rng.uniform(-.05,.05))
    for x in (-2.82, 2.82):
        for y in (-1.82, 1.82):
            box(x, y, .69, .49, .49, .18, chalk)
            post(x, y, .75, .92, .25, slate, .19)
            post(x, y, .9, 3.68, .16, vermilion, .14)
            for z in (.94, 3.13, 3.52):
                post(x, y, z, z+.074, .179, brass)
            for i, length in enumerate((.48,.82,1.1)):
                box(x,y,3.24+i*.18, length,.23,.13, lacquer)
                box(x,y,3.32+i*.18,.23,length,.13, jade)
    for sign in (-1,1):
        box(0,sign*1.82,3.56,6.38,.23,.29,lacquer)
        box(0,sign*1.82,3.59,5.2,.25,.08,brass)
        box(sign*2.82,0,3.58,.22,4.5,.24,lacquer)
    # 后墙月窗与两侧格扇
    for x in (-1.91,1.91):
        box(x,1.8,2.01,1.72,.15,2.82,wood)
        box(x,1.705,2.24,1.46,.07,1.69,linen)
        for i in range(-3,4):
            box(x+i*.21,1.65,2.24,.044,.055,1.71,lacquer)
        for z in (1.42,1.84,2.65,3.07):
            box(x,1.64,z,1.48,.062,.048,lacquer)
    box(0,1.8,.86,2.2,.18,.52,lacquer)
    for i in range(24):
        a, b = pi*i/12, pi*(i+1)/12
        rod((1.07*cos(a),1.8,2.19+1.07*sin(a)),(1.07*cos(b),1.8,2.19+1.07*sin(b)),.085,brass)
    for i in range(3):
        box(-1.88,1.19,.73+i*.19,1.26-i*.12,.65,.18,wood)
    box(-1.88,1.19,1.27,1.43,.72,.15,lacquer)
    box(-1.88,1.19,1.11,.14,.79,.21,brass)
    finish("Hall")


def roof():
    # 歇山正脊，屋面从高处向檐口展宽，四角的升起量独立于中段坡度。
    def point(t, k, sign):
        return Vector((k*(2.52+1.24*t), sign*t*2.89,
                       5.38-2.89*t+1.02*t*t+.66*(abs(k)**5)*t*t))
    for sign in (-1,1):
        for j in range(32):
            k, m = j/16-1, (j+1)/16-1
            for i in range(5):
                a, b = i/5, (i+1)/5
                p, q, r, s = point(a,k,sign), point(a,m,sign), point(b,m,sign), point(b,k,sign)
                shape([p,q,r,s], [(0,1,2,3) if sign>0 else (3,2,1,0)], tile if j%2 else "244556")
                rod(p,s,.049,jade if j%4 else "558988",sides=6)
                if i==4:
                    rod(s,r,.098,ink)
                    rod(s-Vector((0,0,.115)),r-Vector((0,0,.115)),.052,brass)
                    rod(s,s+Vector((0,.12*sign,0)),.075,jade)
        for k in (-1,1):
            for i in range(5):
                p, q = point(i/5,k,sign), point((i+1)/5,k,sign)
                rod(p,q,.117,ink)
                rod(p+Vector((0,0,.085)),q+Vector((0,0,.085)),.065,brass)
                shape([p,q,(k*2.78,q.y,3.58),(k*2.78,p.y,3.58)], [(0,1,2,3)],lacquer)
            p=point(1,k,sign)
            rod(p,p+Vector((k*.27,sign*.15,.48)),.13,brass,.018)
    rod((-2.78,0,5.42),(2.78,0,5.42),.17,ink)
    rod((-2.87,0,5.54),(2.87,0,5.54),.095,brass)
    for side in (-1,1):
        rod((2.5*side,0,5.46),(2.93*side,0,5.77),.19,jade,.11)
        rod((2.93*side,0,5.77),(2.98*side,0,6.14),.12,brass,.021)
    post(0,0,5.48,5.76,.29,ink,.17)
    oval(0,0,5.88,.17,.17,.2,brass)
    finish("Tiles")


def lattice():
    for x in (-2.82,2.82):
        box(x,0,.94,.15,3.56,.66,lacquer)
        for y in (-1.4,0,1.4):
            box(x,y,2.25,.17,.13,2.36,vermilion)
        for z in (1.27,1.56,2.9,3.19):
            box(x,0,z,.14,3.56,.08,wood)
        for i in range(11):
            box(x,(i-5)*.29,2.23,.085,.055,1.9,wood)
        for z in (1.31,3.14):
            box(x,0,z,.18,3.55,.035,brass)
    for sign in (-1,1):
        box(sign*2,-1.82,1.25,1.65,.16,.13,lacquer)
        for i in range(6):
            post(sign*(1.25+i*.27),-1.82,.6,1.24,.044,vermilion,sides=6)
        post(sign*1.21,-1.82,.6,1.34,.09,wood)
        oval(sign*1.21,-1.82,1.37,.11,.11,.12,brass)
    finish("Screens")


def lights():
    for x in (-2.15,2.15):
        post(x,-2.32,2.86,3.62,.027,ink)
        oval(x,-2.32,2.66,.295,.295,.356,"fa4922",12)
        post(x,-2.32,2.59,2.73,.299,sun,sides=12)
        for z in (2.31,2.96):
            post(x,-2.32,z,z+.06,.16,brass)
        post(x,-2.32,2.03,2.31,.04,vermilion,.075)
    for x in (-.12,.12):
        rod((x,0,5.83),(x*3,0,6.04),.05,sun,.012)
    finish("Lanterns")


stonework()
roof()
lattice()
lights()


def grove():
    for x,y,lean in ((-5, .3,-1), (4.7,2.65,1), (-7.7,-3.4,1)):
        rod((x,y,-.1),(x+.45*lean,y+.2,1.85),.25,lacquer,.16)
        for i in range(5):
            a=2*pi*i/5
            p=(x+.45*lean+cos(a)*1.08,y+.2+sin(a)*.91,2.5+rng.uniform(0,1.6))
            rod((x+.4*lean,y+.2,1.54),p,.123,wood,.057)
            for j in range(4):
                oval(p[0]+rng.uniform(-.68,.68),p[1]+rng.uniform(-.65,.65),p[2]+rng.uniform(-.22,.58),
                     rng.uniform(.75,1.24),.84,.59,rng.choice(["ed9592","ffcfaf","cf5e6f","ffaba7"]),6)
    for i in range(128):
        x, y = rng.uniform(-8,8),rng.uniform(-4.8,3.8)
        if abs(x)<3.18 or (x>3 and -3.1<y<2.1): continue
        for j in range(4):
            a=rng.random()*2*pi
            h=rng.uniform(.18,.52)
            rod((x,y,-.03),(x+cos(a)*.19,y+sin(a)*.22,h),.047,
                rng.choice(["578256","91aa4f","406d52"]),.005,4)
        if i%2==0:
            oval(x,y,.26,.09,.09,.085,sun,5)
    finish("Grove")


def pool():
    x,y=5.55,-.73
    post(x,y,-.14,.26,2.08,slate,2.08,20)
    post(x,y,.26,.36,2.1,granite,2.12,20)
    for i in range(20):
        a=pi*i/10
        box(x+2*cos(a),y+2*sin(a),.415,.29,.61,.13,chalk,a)
    finish("Basin")
    post(x,y,.352,.41,1.88,"388991",sides=24)
    for i in range(11):
        a=2*pi*i/11
        r=rng.uniform(.63,1.57)
        u,v=x+r*cos(a),y+r*sin(a)
        post(u,v,.41,.44,.24,"63984f",sides=9)
        if i%3: continue
        post(u,v,.41,.61,.026,"597851")
        for j in range(7):
            b=2*pi*j/7
            rod((u,v,.55),(u+.19*cos(b),v+.19*sin(b),.69),.083,"ffc0ba",.018,5)
        oval(u,v,.68,.066,.066,.081,sun)
    finish("Lotus")


def resources():
    post(0,0,-.18,4.25,.23,wood,.16)
    for i in range(8):
        a=i*2.4
        z=1.94+i*.36
        reach=1.31-.097*i
        rod((0,0,z),(cos(a)*reach,sin(a)*reach,z+.55),.12,lacquer,.04)
        oval(cos(a)*reach,sin(a)*reach,z+.62,reach*.81,reach*.87,.63,
             ("1e5548","346d57","648443")[i%3],7)
    oval(0,0,4.96,.81,.84,1.05,"4c8051",7)
    finish("Pine")
    post(0,0,-.18,4.78,.119,"6d9748",.081)
    for i in range(1,10):
        post(0,0,i*.5,i*.5+.05,.133,"90a753")
        if i<5: continue
        a=i*2.4
        x,y=cos(a)*.65,sin(a)*.65
        rod((0,0,i*.5),(x,y,i*.5+.27),.035,"558148",.01,5)
        for j in range(6):
            b=a+(j-3)*.65
            rod((x,y,i*.5+.27),(x+cos(b)*.71,y+sin(b)*.61,i*.5+rng.uniform(-.28,.4)),
                .102,"598044" if j%2 else "779953",.005,4)
    finish("Bamboo")
    for i in range(5):
        oval(cos(i*2.4)*.36,sin(i*2.4)*.36,.22,.62,.56,rng.uniform(.48,.82),
             (granite,slate,"889393")[i%3],5)
    finish("Mineral")


def cast():
    # 民间行脚匠，衣领、蓑笠和竹篓随躯干运动，双腿以胯部为轴。
    post(0,0,.55,1.25,.391,"256468",.255)
    post(0,0,.54,.64,.398,"224351",.38)
    post(0,0,.94,1,.34,lacquer)
    post(0,0,1.21,1.32,.315,linen,.14)
    for s in (-1,1):
        rod((.24*s,0,1.2),(.395*s,.075,.83),.155,"347978",.13)
        oval(.4*s,.088,.8,.089,.092,.11,"d9996c")
        rod((s*.18,.17,1.31),(-s*.05,.31,1.03),.047,linen)
    oval(0,.015,1.49,.237,.216,.26,"e9b27f",10)
    oval(0,-.07,1.53,.241,.194,.267,ink)
    post(0,0,1.634,1.96,.52,"d89843",.061,20)
    post(0,0,1.621,1.663,.53,"8b5723",.493,20)
    post(0,0,1.917,1.973,.135,vermilion,.061)
    post(0,-.306,.827,1.342,.172,wood,.231)
    for h in (.9,1.12,1.336):
        post(0,-.306,h,h+.036,.19+(h-.9)*.14,brass)
    rod((-.13,-.46,1.28),(-.19,-.48,.68),.06,vermilion,.031)
    finish("Traveller")
    for s,side in ((-1,"Left"),(1,"Right")):
        post(s*.152,0,.083,.66,.122,ink)
        oval(s*.152,.044,.09,.134,.19,.102,lacquer)
        finish(side+"Foot")

    # 白喙赤足，黑羽衔石。翼根在本地原点，脚和尾羽朝后收。
    oval(0,0,0,.166,.34,.162,ink)
    oval(0,-.214,.136,.158,.181,.165,ink)
    rod((0,-.34,.126),(0,-.54,.114),.066,linen,.009)
    for s in (-1,1):
        oval(.118*s,-.307,.161,.036,.04,.038,sun)
        rod((.068*s,.06,-.11),(.065*s,.19,-.186),.027,vermilion,.014)
        rod((.058*s,.19,0),(.106*s,.62,.068),.073,ink,.017)
        rod((.07*s,-.22,.24),(.12*s,-.05,.373),.06,vermilion,.008)
    finish("Bird")
    for s,side in ((-1,"Left"),(1,"Right")):
        for i in range(5):
            rod((0,-.073+i*.052,0),(s*(.64-i*.057),.026+i*.106,.068),
                .079,jade if i==1 else ink,.015,5)
        finish("Bird"+side)


grove()
pool()
resources()
cast()

# 标定点随 FBX 同步导出，导入时用构件局部坐标统一方向和米制比例。
for name, position in (("North",(0,1,0)),("East",(1,0,0)),("Origin",(0,0,0)),("Up",(0,0,1))):
    obj = bpy.data.objects.new(name, None)
    scene.collection.objects.link(obj)
    obj.location = position
bpy.ops.export_scene.fbx(filepath=str(OUT / "Jingwei.fbx"), bake_anim=False,
                         object_types={"MESH","EMPTY"}, colors_type='SRGB',
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS')
