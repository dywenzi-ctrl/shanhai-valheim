"""精卫归巢 · 原创低模模型。用 Blender -b -P jingwei_lodge.py 重新生成。
米制坐标，局部 -Y 为南。每个命名组单独合批，顶点色由内置管线着色器读取。
"""
import math
import random
import json
from math import cos, pi, sin
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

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


# 把三种灰阶纹样装进同一张 64² 贴图。RGB 依次为木纹、矿脉、窑变釉。
# 每面用顶点色的 alpha 选通道，保留一套材质和一次采样。其余色取弱纹理。
def detail_map():
    seed = random.Random(2026)
    image = bpy.data.images.new("WoodStoneGlaze", width=64, height=64, alpha=False)
    pixels = []
    for y in range(64):
        for x in range(64):
            u,v = x*pi/32, y*pi/32
            dx,dy = (x+11)%64-32, ((y+3)%64-32)*.58
            knot = math.sqrt(dx*dx + dy*dy)
            ring = x + .88*sin(v+2*u) + .42*sin(3*v+u) + 3*math.exp(-knot*knot/30)
            grain = .49 + .083*sin(ring*pi/4) + .042*cos(ring*1.875*pi+v)
            if knot<5:
                grain = .29 if knot<2 else .48+.132*cos(knot*3)
            if sin(ring*pi*.75)>.83 and cos(11*u+2*v)>.05:
                grain -= .116
            cloud = sin(u*2+cos(3*v)) + .81*cos(3*v+sin(3*u)) + .45*sin(5*u-4*v)
            vein = abs(sin(2*v-u+.6*cloud+.17*sin(7*v)))
            rock = .48 + .041*round(cloud*2) + (.125 if vein<.093 else 0)
            rock += seed.choice([-.151,.121]) if seed.random()<.063 else seed.uniform(-.034,.034)
            glaze = .48 + .066*sin(u*7+.52*sin(2*v)) + .036*round(1.74*cloud)
            if sin(u*13+v+sin(v))>.95 and cloud>.1:
                glaze += .138
            pixels.extend((grain,rock,glaze,1))
    image.pixels[:] = pixels
    image.filepath_raw = str(OUT / "WoodStoneGlaze.png")
    image.file_format = 'PNG'
    image.save()


def material_code(paint):
    if paint in {wood,vermilion,lacquer,"4d302c","57332d","69382f","51372f","77513c",
                 "894323","bb733c","e89a4f","a1683e","ba7748","769647","6d9748","73983e"}:
        return 0
    if paint in {granite,slate,chalk,"818481","828682","727677","69797c","87908b",
                 "75868a","889393","41565a","5e717d","704437","35475c"}:
        return 1/3
    if paint in {tile,jade,"244556","558988","388991"}:
        return 2/3
    return 1


def finish(name):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(vertices, [], faces)
    mesh.update()
    if mesh.validate() or min(p.area for p in mesh.polygons) < 1e-8:
        raise ValueError(name)
    layer = mesh.color_attributes.new(name="Pigment", type='BYTE_COLOR', domain='CORNER')
    uv = mesh.uv_layers.new(name="Detail")
    for poly, paint in zip(mesh.polygons, colors):
        value = color(paint)[:3] + (material_code(paint),)
        # 取法线主轴的垂面，长边顺纹。以模型米制坐标固定采样，移动和旋转时不会滑动。
        axis = max(range(3), key=lambda k: abs(poly.normal[k]))
        a,b = [k for k in range(3) if k != axis]
        pts = [mesh.vertices[j].co for j in poly.vertices]
        if value[3] == 0 and max(q[a] for q in pts)-min(q[a] for q in pts) > max(q[b] for q in pts)-min(q[b] for q in pts):
            a,b = b,a
        for i,point in zip(poly.loop_indices,pts):
            layer.data[i].color = value
            uv.data[i].uv = point[a]*.5, point[b]*.5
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
    # 檐下彩绘雀替和悬挂的双尾锦幡
    for sign in (-1,1):
        for i in range(5):
            x=sign*(2.44-i*.23)
            box(x,-1.85,3.16+i*.055,.24,.23,.15,jade)
            box(x,-1.98,3.16+i*.055,.07,.034,.076,brass)
        for i in range(2):
            x=sign*(2.6-i*.23)
            length=1.31-i*.24
            box(x,-2.01,3.27-length*.5,.214,.034,length,"a82c21")
            for t in (.05,.18,length-.13):
                box(x,-2.034,3.27-t,.208,.021,.036,brass)
        for i in range(12):
            a,b=pi*i/6,pi*(i+1)/6
            rod((sign*2.49+.135*cos(a),-2.04,2.62+.135*sin(a)),
                (sign*2.49+.135*cos(b),-2.04,2.62+.135*sin(b)),.015,sun,sides=4)
    for i in range(22):
        x=-2.625+i*.25
        box(x,-2.26,3.68,.106,1.14,.126,wood)
        box(x,-2.85,3.68,.102,.06,.122,brass)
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
            rod(p,p-Vector((0,0,.53)),.016,brass)
            post(p.x,p.y,p.z-.73,p.z-.46,.126,brass,.049)
            rod(p-Vector((0,0,.64)),p-Vector((0,0,1.21)),.021,vermilion,.035)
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


def leaf(a, b, width, paint, tilt=.15):
    a, b = Vector(a), Vector(b)
    along = b-a
    across = Vector((-along.y, along.x, tilt * along.length)).normalized()*width
    mid = a+along*.45
    shape([a, mid+across, b, mid-across, mid+Vector((0,0,width*.58))],
          [(0,4,1),(1,4,2),(2,4,3),(3,4,0)], paint)


def crown(center, radius, palette, count):
    # 内层枝叶遮住树冠中心，外圈以不规则叶片收边。
    x,y,z = center
    oval(x,y,z, radius*.87,radius*.75,radius*.39,palette[0],7)
    for i in range(count):
        a = i*2.4
        r = radius*rng.uniform(.48,1.01)
        origin = Vector((x+cos(a)*r,y+sin(a)*r*.82,z+rng.uniform(-.16,.3)*radius))
        for j in range(4):
            b = j*pi*.5 + a
            d = radius*rng.uniform(.18,.43)
            tint = rng.choice(palette[1:] if origin.z > z else palette[:-1])
            leaf(origin,origin+Vector((cos(b)*d,sin(b)*d,d*rng.uniform(-.51,.54))),d*.55,tint)


def grove():
    for x,y,lean in ((-5,.3,-1), (4.7,2.65,1), (-7.7,-3.4,1)):
        root = Vector((x,y,-.1))
        fork = root + Vector((lean*.43,.16,1.65))
        rod(root,fork,.27,"4d302c",.184)
        for i in range(5):
            a = i*2*pi/5
            rod(root+Vector((cos(a)*.89,sin(a)*.82,.1)),fork*.31+root*.69,.045,"4d302c",.12)
            joint = fork+Vector((cos(a)*.77,sin(a)*.6,.74+i*.18))
            end = joint+Vector((.91*cos(a),.85*sin(a),.51+i*.16))
            rod(fork,joint,.145,"57332d",.107)
            rod(joint,end,.109,"69382f",.055)
            for j in range(4):
                b = a+j*1.7
                p = end+Vector((.72*cos(b),.76*sin(b),rng.uniform(-.32,.75)))
                rod(end,p,.05,wood,.014,5)
                crown(p, rng.uniform(.63,1.01), ("c55c69","e37a80","ffa1a0","ffc1af","ffdfc3"), 27)
                if j % 2 == 0:
                    for k in range(6):
                        t = k*2.4
                        bud = p + Vector((cos(t)*.81,sin(t)*.74,-.24))
                        oval(*bud,.106,.103,.084,"ffe4d0",5)
        for i in range(90):
            a = i*2.4
            u,v = x+rng.uniform(.2,2.65)*cos(a),y+rng.uniform(.2,2.65)*sin(a)
            leaf((u,v,.018),(u+.079*cos(a),v+.079*sin(a),.026),.028,"ffc7b9")
    for i in range(360):
        x, y = rng.uniform(-8,8),rng.uniform(-4.8,3.8)
        if (abs(x)<3.18 and y> -2.1) or (x>3 and -3.1<y<2.1) or abs(x)<1.42: continue
        for j in range(6):
            a=rng.random()*2*pi
            h=rng.uniform(.12,.48)
            leaf((x,y,-.02),(x+cos(a)*.31,y+sin(a)*.32,h),.058,
                 rng.choice(["538451","a1b954","406d52","84a259"]))
        if i%3==0:
            rod((x,y,0),(x,y,.34),.012,"7ba553",sides=4)
            for j in range(5):
                a=j*2*pi/5
                leaf((x,y,.34),(x+.102*cos(a),y+.102*sin(a),.391),.045,"fff1c3")
            oval(x,y,.352,.04,.04,.036,sun,5)
    finish("Grove")


def guardian():
    # 建木的根、盘绕的金脉和分层青冠。碑身对齐旧石圈碰撞代理。
    for i in range(7):
        a = i*2*pi/7
        p = Vector((cos(a)*3,sin(a)*3,-.14))
        for j in range(9):
            b = a+j*.28
            r = 1.43-j*.085
            q = Vector((r*cos(b),r*sin(b),.85+j*1.14))
            rod(p,q,.68-j*.043,"51372f" if i%2 else "77513c",.64-j*.043)
            rod(p+Vector((.5*cos(b),.5*sin(b),0)),q+Vector((.5*cos(b),.5*sin(b),0)),.053,brass)
            p=q
        tip = p+Vector((cos(a)*3.8,sin(a)*3.8,1.7+i*.54))
        rod(p,tip,.39,wood,.19)
        for k in range(4):
            b = a+1.56*k
            q = tip+Vector((cos(b)*2.38,sin(b)*2.38,rng.uniform(-.4,1.9)))
            rod(tip,q,.18,wood,.07)
            crown(q,2.7,("14434a","256351","4c9462","9eb544","e2bf58"),40)
            if k==0:
                rod(q,q-Vector((0,0,2.1)),.031,brass)
                oval(q.x,q.y,q.z-2,.14,.14,.3,sun)
    finish("JianMu")
    for z,w,d,h,c in ((.23,1.42,2.53,.46,slate),(.56,1.25,2.24,.23,granite),
                      (2.58,1.02,2,3.84,"41565a"),(4.55,1.18,2.2,.16,brass),
                      (4.77,1.35,2.48,.29,ink),(5,1.15,2.19,.2,jade)):
        box(0,0,z,w,d,h,c)
    for s in (-1,1):
        for v in (-.8,.8):
            box(s*.519,v,2.54,.04,.052,3.6,brass)
        for i in range(16):
            a,b=pi*i/8,pi*(i+1)/8
            rod((s*.54,.55*cos(a),3.53+.55*sin(a)),(s*.54,.55*cos(b),3.53+.55*sin(b)),.043,brass,sides=5)
        for i in range(7):
            box(s*.535,0,1.33+.21*i,.043,.41 if i%3 else .89,.085,brass)
    finish("Stele")


def stock():
    for item in ("Bamboo","Timber"):
        for y,z in ((-.23,.2),(.23,.2),(0,.59)):
            a,b = (-.82,y,z),(.82,y,z)
            if item=="Bamboo":
                rod(a,b,.206,"73983e")
                for x in (-.71,-.07,.61):
                    rod((x,y,z),(x+.056,y,z),.221,"d2c669")
                for s in (-1,1):
                    rod((s*.82,y,z),(s*.838,y,z),.159,"3a5329")
            else:
                rod(a,b,.22,"894323")
                for s in (-1,1):
                    rod((s*.82,y,z),(s*.846,y,z),.185,"eda75f")
                    rod((s*.846,y,z),(s*.85,y,z),.106,"b86c36")
        for x in (-.46,.46):
            rod((x,0,.32),(x+.086,0,.32),.478,linen,sides=10)
        finish("Stock"+item)
    for item,base,ore in (("Stone","5e717d","a3b9b6"),("CopperOre","704437","f0914b"),("IronOre","35475c","769acd")):
        for i in range(5):
            a=i*2.4
            oval(cos(a)*.38,sin(a)*.32,.25,.43,.36,.35,base,5)
        for i in range(7):
            a=i*2.4
            rod((0,0,.28),(cos(a)*.6,sin(a)*.47,.66+i*.045),.206,ore,.102,5)
        finish("Stock"+item)
    for i in range(4):
        box(.07*(i%2),0,.11+i*.236,1.72,.89,.221,"bb733c" if i%2 else "e89a4f")
    finish("StockPlank")
    for i in range(2):
        box(-.24+i*.63,0,.29,.45,1.26,.58,"46586d")
        for j in range(3):
            box(-.24+i*.63,-.48+j*.48,.29,.47,.117,.615,brass)
    finish("StockIronFitting")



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
        for j in (-1,1):
            center=(cos(a)*reach-sin(a)*j*.31,sin(a)*reach+cos(a)*j*.31,z+.57+j*.14)
            crown(center,reach*.82,("163e36","33614c","467758","67904c","92aa45"),10)
    crown((0,0,5.11),.82,("235040","387550","589051","8da956"),16)
    finish("Pine")
    post(0,0,-.18,4.78,.119,"6d9748",.081)
    for i in range(1,10):
        post(0,0,i*.5,i*.5+.05,.133,"90a753")
        if i<5: continue
        a=i*2.4
        x,y=cos(a)*.65,sin(a)*.65
        rod((0,0,i*.5),(x,y,i*.5+.27),.035,"558148",.01,5)
        for j in range(18):
            b=a+(j-9)*.19
            leaf((x,y,i*.5+.27),(x+cos(b)*rng.uniform(.42,1.14),y+sin(b)*.89,i*.5+rng.uniform(-.41,.64)),
                 .082,rng.choice(["427456","71993f","9db753"]),sin(b))
    finish("Bamboo")
    for i in range(5):
        oval(cos(i*2.4)*.36,sin(i*2.4)*.36,.22,.62,.56,rng.uniform(.48,.82),
             (granite,slate,"889393")[i%3],5)
    finish("Mineral")


def modules():
    # 以碰撞和吸附共用的米制数据为骨架，所有纹饰只影响表现。
    palette = (wood,vermilion,tile,granite,"769647","b38c47",ink)
    catalog = json.loads((OUT / "BuildingCatalog.json").read_text(encoding="utf-8"))
    for piece in catalog["pieces"]:
        name = piece["id"]
        for i,part in enumerate(piece["parts"]):
            c, d = part["center"], part["size"]
            x,y,z = c["x"],c["z"],c["y"]
            w,depth,h = d["x"],d["z"],d["y"]
            tone = part["tone"]
            paint = palette[tone]
            if part["cylinder"]:
                post(x,y,z-h/2,z+h/2,w/2,paint)
                if h>1:
                    for u in (.245,h-.165,h-.09):
                        post(x,y,u,u+.052,w/2+.01,brass)
            elif name in ("wood_wall","wood_half_wall","wood_half_deck") and tone==0:
                for j in range(7):
                    box(x+(j-3)*w/7,y,z,w/7-.009,depth,h,"ba7748" if j%2 else "a1683e")
            elif name in ("brick_base","stone_wall","stone_plinth","horse_head_wall") and i==0:
                rows=round(h*4)
                for row in range(rows):
                    count=3+row%2
                    for k in range(count):
                        box(x-w/2+(k+.5)*w/count,y,z-h/2+(row+.5)*h/rows,w/count-.014,depth,h/rows-.013,
                            rng.choice(["69797c","87908b","75868a"]))
            elif name.startswith(("tile_","eave_","thatch_")) and name!="tile_ridge":
                start=len(vertices)
                box(0,0,0,w,depth,h,paint)
                count=round(w*5 if tone==2 else w*11)
                for j in range(count):
                    u=(j+.5)*w/count-w*.5
                    tint=jade if tone==2 else rng.choice(["a47434","d2b95b","edc96e"])
                    rod((u,-depth*.5,.051),(u,depth*.5,.051),.044,tint,sides=6)
                if i==0: box(0,-depth*.5,0,w,.04,.124,brass)
                rotation=Matrix.Rotation(math.radians(-part["pitch"]),3,'X')
                for k in range(start,len(vertices)):
                    vertices[k]=rotation @ Vector(vertices[k])+Vector((x,y,z))
            else:
                box(x,y,z,w-.006,depth-.006,h,paint)
                if "beam" in name:
                    for side in (-1,1):
                        for edge in (.1,.19):
                            box(side*(w*.5-edge),y,z,.052,depth+.017,h+.017,brass)
                    box(x,y,z,w,depth+.012,.038,ink)
                elif name in ("wood_deck","wood_steps","stone_stairs"):
                    for side in (-1,1):
                        post(x+side*(w*.5-.064),y-.12,z+h*.5,z+h*.5+.008,.02,ink,sides=6)
                elif name=="workbench" and i>=2:
                    box(x,y,z+.2,w+.022,depth+.022,.07,brass)
        if name=="workbench":
            for u in (-.51,.51):
                box(u,0,1.014,.058,.823,.04,brass)
            box(-.12,0,1.015,.58,.45,.014,linen)
            for v in (-.22,.22):
                rod((-.43,v,1.05),(.19,v,1.05),.041,"e3b86b")
            post(.34,.15,1.01,1.2,.093,jade)
            for j in range(3):
                rod((.34,.15,1.19),(.36+.085*(j-1),.18,1.45),.017,wood)
        finish("Piece_"+name)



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
    # 笠上的竹篾、云肩、绳结与编织背篓，近距离从背后也能辨认轮廓。
    for i in range(32):
        a=i*pi/16
        rod((.52*cos(a),.52*sin(a),1.64),(.092*cos(a),.092*sin(a),1.947),.009,"f6c876",.004,4)
    for i in range(12):
        a=i*pi/6
        rod((.179*cos(a),-.306+.179*sin(a),.855),(.244*cos(a),-.306+.244*sin(a),1.34),.013,brass,sides=4)
    for i in range(8):
        post(0,-.306,.87+i*.061,.894+i*.061,.189+i*.008,"ad6a34")
    for i in range(6):
        x=.07*(i-3)
        box(x,-.14,1.303,.062,.28,.03,"163f49")
    post(0,0,.633,.67,.392,brass,.38)
    post(0,0,1.19,1.36,.346,"d04629",.168)
    post(0,0,1.172,1.215,.35,"f7b751",.315)
    for j in range(2):
        rod((.14,-.34,1.19),(.35+j*.1,-.41,.62+j*.1),.055,vermilion,.035,5)
    for s in (-1,1):
        oval(s*.101,.2,1.51,.022,.018,.031,ink)
        rod((s*.27,0,1.04),(s*.337,-.119,.86),.147,"194757",.126)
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


detail_map()
grove()
pool()
resources()
cast()
guardian()
stock()
modules()

# 标定点随 FBX 同步导出，导入时用构件局部坐标统一方向和米制比例。
for name, position in (("North",(0,1,0)),("East",(1,0,0)),("Origin",(0,0,0)),("Up",(0,0,1))):
    obj = bpy.data.objects.new(name, None)
    scene.collection.objects.link(obj)
    obj.location = position
bpy.ops.export_scene.fbx(filepath=str(OUT / "Jingwei.fbx"), bake_anim=False,
                         object_types={"MESH","EMPTY"}, colors_type='SRGB',
                         apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS')
