"""荒墟角色、神兽、海路。python3 生成 Unity 网格与关节动作库，Blender 可直接复用同一套数据。"""
import math
import struct
from pathlib import Path
from math import sin, cos, pi, sqrt, atan2
from collections import OrderedDict

OUT = Path(__file__).resolve().parents[2] / 'My/Assets/Resources/ShanHai'
assets = OrderedDict()
ink, hair, brown, tan, sisal = "2f2925","211b18","402d23","745136","91734e"
red, cinn, dark, jade, gold = "78291e","8b3026","1e4248","739477","b28a54"
paper, cream, skin, ear, lips = "edd7a9","fff1c8","aa704a","84472e","843a2a"
teal, lake, green = "306363","529398","426244"
black = "1a1923"


def add(a,b): return tuple(i+j for i,j in zip(a,b))
def sub(a,b): return tuple(i-j for i,j in zip(a,b))
def mul(a,k): return tuple(i*k for i in a)
def dot(a,b): return sum(i*j for i,j in zip(a,b))
def unit(a): return mul(a,1/max(.000001,sqrt(dot(a,a))))
def cross(a,b): return tuple(a[i]*b[j]-a[j]*b[i] for i,j in ((1,2),(2,0),(0,1)))
def tint(c,k): return ''.join('%02x'%min(255,int(int(c[i:i+2],16)*k)) for i in (0,2,4))


def begin(name):
    global pieces
    pieces=OrderedDict()
    assets[name]=pieces


def part(name="root", parent="", x=0,y=0,z=0):
    global faces
    faces=[]
    pieces[name]=(parent,(x,y,z),faces)


def poly(pts,c,center=None):
    pts=list(pts)
    if center and dot(sub(pts[0],center),cross(sub(pts[1],pts[0]),sub(pts[2],pts[0])))<0:
        pts.reverse()
    for i in range(1,len(pts)-1):
        faces.append((c,(pts[0],pts[i],pts[i+1])))


def join(rows,c):
    n=len(rows[0])
    for i,(a,b) in enumerate(zip(rows,rows[1:])):
        col=c if isinstance(c,str) else c[i]
        center=mul(tuple(map(sum,zip(*(a+b)))),.5/n)
        for j in range(n):
            poly([a[j-1],a[j],b[j],b[j-1]],col,center)
    poly(rows[0],c if isinstance(c,str) else c[0],rows[1][0])
    poly(rows[-1],c if isinstance(c,str) else c[-1],rows[-2][0])


def rings(x,y,z,levels,c,n=8):
    join([[(x+rx*sin(2*pi*(i+.5)/n),y+h,z+rz*cos(2*pi*(i+.5)/n)+(dz[0] if dz else 0))
           for i in range(n)] for h,rx,rz,*dz in levels],c)


def ball(x,y,z,w,h,d,c,n=8):
    rings(x,y,z,[(h*a,w*b,d*b) for a,b in ((-1,.32),(-.55,.85),(.15,1),(.69,.8),(1,.37))],c,n)


def bar(a,b,w,c,r=None,n=7):
    v=unit(sub(b,a))
    u=unit(cross(v,(0,1,0) if abs(v[1])<.91 else (1,0,0)))
    t=cross(u,v)
    join([[add(p,add(mul(u,sin(2*pi*i/n)*radius),mul(t,cos(2*pi*i/n)*radius)))
           for i in range(n)] for p,radius in [(a,w),(b,w if r is None else r)]],c)


def box(x,y,z,w,h,d,c):
    join([[(x+i*w/2,y+j*h/2,z+k*d/2) for i,k in ((1,1),(-1,1),(-1,-1),(1,-1))]
          for j in (-1,1)],c)


def disc(x,y,z,r,c,width=.19,cut=0):
    for i in range(cut,20):
        a,b=pi*i/10,pi*(i+1)/10
        poly([(x+cos(t)*r*u,y+sin(t)*r*u,z) for t,u in [(a,1),(b,1),(b,1-width),(a,1-width)]],c,(x,y,0))


def cord(points,w,c):
    for a,b in zip(points,points[1:]): bar(a,b,w,c,n=5)


def hero(f,k):
    begin(('F' if f else 'M')+str(k))
    cloth=['93816b','344141','653a2c','898576'][k]
    trim=[dark,'605242',gold,teal][k]
    shoulder=.198 if f else .239
    w=.191 if f else .228
    part("root","",0,.888,0)
    # 交领、腰带、侧开襟与绑腿
    rings(0,0,0,[(-.145,.242,.166),(.02,.19,.142),(.1,.161,.128)],cloth,10)
    rings(0,0,0,[(-.14,.244,.17),(-.11,.24,.169)],trim,10)
    for layer in range(2):
        for i in range(44):
            def hem(j,edge):
                a=j*2*pi/44
                y=.072 if not edge else -.299+.107*layer+.038*sin(a*3+layer)+.021*cos(j*21)
                r=.178 if not edge else .262-layer*.007
                return r*sin(a),y,(r*.8+.009*sin(7*a))*cos(a)
            poly([hem(i,0),hem(i+1,0),hem(i+1,1),hem(i,1)],tint(cloth if layer else '554235',.77+.18*sin(i*4)+.11*layer),(0,0,0))
    for sign in (-1,1):
        x=sign*.107
        side='L' if sign<0 else 'R'
        part("hip"+side,"root",x,0,0)
        rings(0,0,0,[(-.399,.089,.088,.017),(-.265,.121,.128),(-.023,.113,.108),(.04,.084,.087)],ink)
        part("knee"+side,"hip"+side,0,-.404,.016)
        rings(0,0,0,[(-.39,.064,.061,-.018),(-.31,.068,.071,-.017),(-.136,.092,.096),(-.07,.11,.109),(.049,.085,.087)],
              [brown,paper if k==0 else tan,ink,ink])
        for j in range(4):
            bar((0,-.15-.057*j,-.005*j),(0,-.171-.057*j,-.005*j),.099-j*.006,"74604a" if j%2 else brown)
        part("foot"+side,"knee"+side,0,-.385,-.016)
        rings(0,0,.046,[(-.095,.085,.16),(-.061,.09,.162),(.003,.071,.145),(.078,.069,.074,-.045)],
              [black,tan if k==0 else brown,brown])
        for i in range(3): box(0,-.019,.09+i*.026,.132,.035,.014,tan if k==0 else brown)
    part("spine","root",0,.045,0)
    rings(0,0,0,[(0,.19,.14),(.158,w*.87,.132),(.36,w,.167),(.488,w,.124),(.538,.116,.107)],cloth,10)
    bar((0,.47,0),(0,.63,0),.079,skin,.069)
    for sign in (-1,1):
        cord([(sign*.1,.529,.065),(sign*.113,.456,.126),(sign*.055,.374,.166),(0,.312,.169)],.028,trim)
    cord([(0,.312,.17),(-.108,.183,.12),(-.163,.093,.077)],.025,trim)
    rings(0,0,0,[(-.019,.209,.16),(.023,.21,.156),(.078,.199,.149),(.09,.197,.147)],[red,brown,tan],10)
    box(0,.049,.154,.062,.059,.021,'796346')
    box(0,.049,.169,.043,.039,.01,brown)
    if k==2:
        rings(0,0,0,[(.105,.206,.147),(.332,.264,.183),(.46,.259,.157)],['3a4841','475850'])
        for s in (-1,1):
            cord([(s*.014,.309,.187),(s*.014,.162,.171),(s*.124,.162,.15),
                  (s*.124,.261,.166),(s*.067,.261,.185),(s*.067,.218,.181)],.012,gold)
            for j in range(3):
                x=s*(.035+j*.071)
                box(x,-.062,.167-abs(x)*.32,.065,.212,.027,dark)
                box(x,-.148,.185-abs(x)*.32,.065,.012,.01,gold)
            cord([(s*.02,.388,-.181),(s*.141,.388,-.157),(s*.141,.28,-.17),
                  (s*.076,.28,-.191),(s*.076,.334,-.195)],.012,gold)
            cord([(s*.02,.389,-.191),(s*.02,.183,-.184),(s*.135,.183,-.163)],.011,gold)
        box(.19,.015,-.09,.148,.142,.104,brown)
        disc(.19,.015,-.149,.055,gold,.33)
    if k==3:
        rings(0,0,0,[(.405,.314,.205),(.529,.173,.143),(.591,.117,.119)],[teal,dark],10)
        bar((0,.262,-.131),(0,.262,-.219),.224,brown,n=16)
        disc(0,.262,-.222,.212,jade,.59,1)
        for i in (0,1,2):
            a=pi*(.5+2*i/3)
            bar((0,.262,-.232),(.224*cos(a),.262+.224*sin(a),-.232),.013,red)
        bar((0,.06,-.23),(0,-.083,-.23),.012,red,.032)
    if k==0:
        rings(0,.238,-.218,[(-.196,.156,.105),(.168,.198,.142)],tan,10)
        for i in range(14):
            a=i*pi/7
            bar((.156*sin(a),.042,-.218+.105*cos(a)),(.198*sin(a),.408,-.218+.142*cos(a)),.016,sisal)
        for j in range(6):
            rings(0,.056+j*.066,-.218,[(0,.169+.008*j,.116+.007*j),(.018,.169+.008*j,.116+.007*j)],brown if j%3==0 else sisal,14)
        bar((-.247,.436,-.245),(.247,.436,-.245),.063,paper,n=10)
        for s in (-1,1):
            bar((s*.099,.436,-.245),(s*.123,.436,-.245),.071,red)
            cord([(s*.134,.38,-.173),(s*.182,.523,-.023),(s*.195,.449,.091),(s*.166,.137,.078)],.017,brown)
        ball(.204,.141,-.249,.059,.069,.059,sisal)
        ball(.204,.229,-.249,.041,.043,.041,sisal)
    if k==1:
        # 右肩缝兽皮，三层撕裂下摆
        for row in range(3):
            for j in range(23):
                a=j*2*pi/23
                u,v=sin(a),cos(a)
                x=.209+u*.157
                t=.43+.082*u-.046*row-.023*sin(17*j+row)
                p=(.151+u*.085,.55-.023*row,.124*v)
                q=(x,t+.045,v*(.18+.011*row))
                end=(x+.025*u,t-.068-.039*sin(5*j),q[2]*1.038)
                col=tint(['4a3426','60422e','715139'][2-row],1+.186*sin(j*4+row))
                bar(p,q,.043,col,.052,5)
                bar(q,end,.053,col,.003,4)
        for s in (-1,1):
            cord([(.214,.492,.134*s),(.123,.34,.177*s),(-.06,.211,.155*s),(-.189,.104,.064*s)],.031,brown)
            cord([(-.162,.493,.115*s),(-.065,.344,.174*s),(.048,.252,.153*s),(.181,.115,.069*s)],.018,'503728')
        bar((-.198,.016,-.196),(.198,.016,-.196),.086,'604532',n=10)
        for s in (-1,1):
            bar((s*.112,.016,-.196),(s*.14,.016,-.196),.093,'35251b')
            for i in range(4):
                a=i*1.57
                bar((s*.202,.016+.052*sin(a),-.196+.052*cos(a)),(s*.202,.016+.052*cos(a),-.196-.052*sin(a)),.009,'38271c')
    box(.163,-.016,.114,.154,.131,.078,'503729')
    box(.164,.012,.16,.154,.072,.018,'77553c')
    for i in range(8):
        box(.1+i*.018,-.017,.171,.005,.011,.006,'af8555')
    box(.16,-.014,.175,.027,.033,.013,'997249')

    for s in (-1,1):
        cord([(s*.099,.539,.079),(s*.08,.459,.18),(0,.388,.219)],.009,red)
    disc(0,.356,.222,.043,jade,.49,1)
    if k==0:
        for j in range(7):
            x=.053*(j-3)
            box(x,-.127,.172-1.53*x*x,.029,.037,.014,dark)
            box(x,-.127,-.172+1.53*x*x,.029,.037,.014,dark)
    part("tail","spine",-.115,.036,.148)
    for j in range(6):
        x=.014*j
        y=-.364+.031*sin(15*j)
        poly([(x,0,.017),(x-.062,y,.104),(x-.047,y+.018,.106),(x+.015,0,.018)],tint(red,.91+.12*cos(j)))
    if k==3:
        for s in (-1,1):
            x=.139+s*.108
            poly([(x-.068,.044,-.236),(x+.068,.044,-.236),(x+.114,-.542,-.31),(x-.104,-.433,-.31)],teal)
    for s in (-1,1):
        side='L' if s<0 else 'R'
        part("arm"+side,"spine",s*shoulder,.421,0)
        bar((0,.029,0),(s*.058,-.301,0),.09,skin,.069)
        rings(.021*s,0,0,[(-.204,.102,.107),(-.165,.107,.117),(-.021,.101,.115),(.061,.086,.09),(.093,.043,.05)],[trim,cloth,cloth,cloth])
        if k in (2,3):
            for j in range(2 if k>1 else 1):
                col=[tan,'a86132','425552',lake][k]
                y=.063-j*.065
                rings(.019*s,y,0,[(-.071,.157,.168),(-.047,.155,.165),(.044,.084,.121)],[gold if k==2 else col,col])
        part("elbow"+side,"arm"+side,s*.058,-.297,0)
        bar((0,.031,0),(0,-.271,.04),.076,skin,.047)
        if k!=1 or f:
            bar((0,-.091,.012),(0,-.26,.04),.071,brown if k!=2 else dark,.052)
            for h in (.112,.224):
                bar((0,-h,h*.14),(0,-h-.015,h*.14),.088-h*.124,gold if k==2 else tan)
        else:
            rings(0,0,0,[(-.25,.044,.047,.034),(-.091,.074,.075,.014),(-.056,.072,.075,.008),(.012,.063,.062)],skin)
        part('palm'+side,'elbow'+side,0,-.276,.041)
        bar((0,.036,0),(0,-.059,.014),.041,skin,.039)
        ball(0,-.059,.015,.041,.06,.053,skin)
        ball(-s*.033,-.043,.07,.026,.051,.026,ear)
        for j in range(4): bar((0,-.092,.052-j*.028),(-s*.014,-.142+.004*j,.042-j*.028),.016,skin)
    part("head","spine",0,.605,0)
    r=.101 if f else .109
    rings(0,0,0,[(-.046,.039,.048,.059),(-.017,r*.73,.088,.022),(.049,r,.121,.005),(.083,r,.114),(.113,r,.123),(.156,.081,.094)],skin,12)
    for s in (-1,1):
        ball(s*r,.049,-.004,.019,.037,.022,ear,6)
        # 眉弓、眼窝和眼睑
        bar((s*.009,.089,.118),(s*.077,.105,.096),.012,hair,.006,5)
        bar((s*.015,.072,.117),(s*.067,.079,.101),.009,"562f21",.006,5)
        bar((s*.023,.073,.123),(s*.059,.078,.111),.004,"c9956d",.003,4)
        bar((s*.039,.07,.12),(s*.039,.08,.12),.006,"201911",n=5)
        bar((s*.016,.053,.123),(s*.068,.064,.102),.003,ear,.007)
        bar((s*.095,.133,.039),(s*.098,.026,.052),.029,hair,.005,5)
        if not f:
            bar((s*.017,-.033,.097),(s*.098,.044,.049),.035,hair,.009)
            bar((s*.004,.013,.116),(s*.042,-.01,.106),.011,hair,.005)
            for j in range(5):
                x=.016*j*s
                bar((x,-.021+j*.003,.104-.006*j),(x,-.081+.009*j+.009*sin(j*4),.098-.004*j),.021,tint(hair,1+j*.07),.002,4)
    bar((0,.09,.107),(0,.033,.135),.01,skin,.018,5)
    bar((-.018,.028,.121),(.018,.028,.121),.009,ear)
    bar((-.026,0,.111),(.026,0,.111),.004,lips,.004,4)
    ball(0,.125,-.029,r*1.114,.105,.147,hair,10)
    for i in range(23):
        a=i*2*pi/23
        x=sin(a)*r
        z=cos(a)*.131
        h=.066+.069*cos(a)+.014*sin(i*5)
        col=tint(hair,1+.23*sin(i*4))
        bar((x*.55,.199,-.052+z*.47),(x,h,z-.019),.038,col,.024,5)
        bar((x,h+.021,z-.019),(x*1.23+.017*sin(i),h-.029-.055*(1-cos(a)),z*1.21-.019),.026,col,.001,4)
    for s in (-1,1):
        for j in range(3):
            bar((s*.049,.172,.071),(s*(.088+.022*j),.036+.038*j,.09+.012*j),.018,hair,.001,4)
    ball(0,.203,-.086,.062,.034,.058,red)
    if f: ball(0,.21,-.145,.067,.064,.066,hair)
    if not f:
        ball(0,.254,-.094,.075,.058,.076,hair)
        bar((-.129,.241,-.103),(.113,.234,-.103),.007,gold if k==2 else brown)
        for i in range(6):
            bar((0,.206,-.101),(.16,.25-i*.026,-.133-i*.016),.013,hair,.001,4)
    part("locks","head",0,.205,-.139)
    if f:
        for j in range(9):
            x=sin(j*4)*.049
            col=tint(hair,1+sin(j*1.56)*.2)
            bar((0,0,0),(x,-.165,-.092),.037,col,.039,5)
            bar((x,-.165,-.092),(x+.054,-.39-.016*j,-.151+.047*cos(j)),.042,col,.002,5)
    else:
        for s in (-1,1): bar((0,0,0),(s*.074,-.176,-.081),.012,red,.004,4)


    if f:
        # 共享骨长，按衣物和肢体部位收束轮廓
        for name,(parent,pivot,triangles) in pieces.items():
            kx=.855 if name.startswith(("arm","elbow","palm")) else .935
            for i,(color,vertices) in enumerate(triangles):
                triangles[i]=(color,tuple((x*kx,y,z*(.915 if name!="head" else .98)) for x,y,z in vertices))


def patina():
    import random, zlib
    rng=random.Random(1123)
    def field(n):
        grid=[[rng.uniform(-1,1) for _ in range(n)] for y in range(n)]
        return lambda x,y:grid[y*n//64][x*n//64]
    a,b,c=field(64),field(32),field(16)
    data=bytearray()
    for y in range(64):
        data.append(0)
        for x in range(64):
            k=.5+.21*a(x,y)+.115*b(x,y)+.085*c(x,y)+.04*sin(x*1.57)
            data.extend([round(255*k**(1/2.2))]*3)
    def chunk(tag,d):
        return struct.pack(">I",len(d))+tag+d+struct.pack(">I",zlib.crc32(tag+d))
    header=struct.pack(">IIBBBBB",64,64,8,2,0,0,0)
    (OUT/'Roughspun.png').write_bytes(bytes.fromhex("89504e470d0a1a0a")+chunk(b'IHDR',header)+chunk(b'IDAT',zlib.compress(data))+chunk(b'IEND',b''))



def beast(index):
    # 四足巡游兽、角雕、蛇神、双面蜂神与终局烛阴
    begin("Beast"+str(index))
    c=[brown,"235362","976032",red,"492a32",lake,"721f24",tan,"633833","527643","26394e"][index]
    accent=[sisal,gold,"ffbf35",cream,cinn,jade,"ffc754",cream,ear,"add954",lake][index]
    part("root")
    if index>=7:
        deer=index==7
        y=1 if deer else .69
        ball(0,y,0,.242,.311 if deer else .363,.606,c,10)
        bar((0,y,-.44),(0,y+.22,-.74),.082,c,.021)
        for s in (-1,1):
            for i in range(6):
                if deer and s<0: ball(.222*s,y+.064*(i%2),-.321+.112*i,.026,.029,.032,paper,5)
                if deer and s<0: ball(-.222*s,y+.064*(i%2),-.321+.112*i,.026,.029,.032,paper,5)
            for j in (-1,1):
                part(('arm' if j>0 else 'hip')+('L' if s<0 else 'R'),"root",s*.151,y,j*.37)
                bar((0,0,0),(0,-y*.51,-.065*j),.116,c,.056)
                bar((0,-y*.51,-.065*j),(0,-y+.083,.02),.049,c,.033)
                ball(0,-y+.049,.053,.058,.058,.091,ink,6)
        part("head","root",0,y,.412)
        bar((0,0,0),(0,.36,.162),.192,c,.124)
        ball(0,.398,.212,.147,.153,.206,c)
        bar((0,.368,.296),(0,.309,.518),.136,c,.081)
        ball(0,.318,.502,.088,.063,.054,black)
        for s in (-1,1):
            ball(s*.11,.419,.34,.028,.027,.03,black)
            bar((s*.09,.47,.139),(s*.227,.655,.121),.071,c,.008)
            if deer:
                cord([(s*.08,.501,.191),(s*.163,.681,.156),(s*.29,.833,.05),(s*.22,.931,.124)],.022,cream)
                bar((s*.157,.68,.132),(s*.137,.837,.289),.019,cream,.004)
            else:
                bar((s*.072,.275,.454),(s*.149,.39,.562),.029,accent,.002)
        return
    if index in (4,6):
        if index==6:
            for j in range(26):
                t=j*pi/13
                bar((.92*cos(t),2.36+.92*sin(t),-.53),(1.14*cos(t),2.36+1.14*sin(t),-.53),.049,accent,.006)
            disc(0,2.36,-.53,.96,gold,.057)
        for j in range(14):
            t=j/13
            x=.65*sin(6*t)
            ball(x,.18+2.04*t,.3*cos(t*8),.465-.191*t,.34,.44-t*.14,c)
            bar((x,.21+t*2.04,.3*cos(t*8)-.245),(x,.45+t*2.04,.3*cos(t*8)-.66),.087,accent,.006)
            if j%2==0: bar((x,.16+t*2.04,.31*cos(t*8)),(x,.203+t*2.04,.31*cos(t*8)),.493-.19*t,gold)
    elif index in (1,3):
        ball(0,1.15,0,.44,.484,.752,c)
        for i in range(19):
            a=i*2*pi/19
            bar((.38*sin(a),1.316,.36*cos(a)),(.53*sin(a),.753+.16*cos(a),.61*cos(a)),.12,tint(c,.78+.13*sin(i)),.007,4)
        if index==3:
            for j in range(13):
                bar((.08*(j-6),1,-.275),((j-6)*.227,.18,-1.8),.126,tint(red,.95+.31*sin(j)),.003,5)
        bar((0,1.22,.291),(0,1.8,.549),.247,c,.168)
        for s in (-1,1):
            for j in range(4):
                bar((s*.1,1.03,-.41),(s*(j*.147+.08),.839,-1.74+j*.17),.133,accent if j%2 else c,.012,5)
    else:
        rings(0,0,0,[(.35,.45,.414),(.889,.522,.413),(1.472,.771,.517),(1.833,.591,.447)],c)
        for j in range(9):
            x=(j-4)*.144
            bar((x,1.43,-.12),(x*1.5,2.39-abs(x)*.59,-.55),.173,black if index==0 else accent,.006)
        if index==0:
            for i in range(27):
                x=(i-13)*.061
                h=1.91-.43*abs(x)
                bar((x*.76,h,-.02),(x*1.31,h-.52-.23*cos(3*i),.274),.128,tint(brown,1+.24*sin(i)),.002,5)
                bar((x*.81,h,-.091),(x*1.41,h+.543+.14*cos(1.25*i),-.59),.074,ink,.004,4)
            for s in (-1,1):
                for j in range(7):
                    bar((s*.47,1.47,.343),(s*.72,1.02-.067*j,.19-j*.049),.064,tan,.003)
        if index==2:
            for j in range(6):
                ball(0,.66-.069*j,-.24-.123*j,.54-j*.049,.34,.324,accent if j%2 else ink)
        if index==5:
            rings(0,0,0,[(.057,.826,.594),(.552,.604,.485),(.888,.46,.412)],["174340","426c60"],12)
            for j in range(14):
                a=j*pi/7
                bar((.48*sin(a),.841,.363*cos(a)),(.853*sin(a),.095,.61*cos(a)),.043,gold,.023)

            for j in range(12):
                a=j*pi/6
                ball(1.062*sin(a),1.817+1.063*cos(a),-.462,.091,.113,.092,jade)
            disc(0,1.817,-.47,1.06,gold,.027)
        disc(0,1.283,.533,.26,accent,.38,1)
        for j in range(3):
            bar((0,.58+j*.093,0),(0,.627+j*.093,0),.56,accent)
    for s in (-1,1):
        side="L" if s<0 else "R"
        if index not in (4,6):
            part('hip'+side,'root',s*.258,.792,0)
            bird=index in (1,3)
            bar((0,.186,0),(0,-.65,.064),.126 if bird else .236,c,.049 if bird else .151)
            if bird:
                for j in range(3):
                    bar((0,-.735,.086),(.129*(j-1),-.768,.48),.073,tan,.008,5)
            ball(0,-.67,.12,.112 if bird else .201,.132,.146 if bird else .26,black)
            part('arm'+side,'root',s*.349,1.51,0)
            if index in (1,2,3):
                for j in range(16):
                    x=.095*j
                    bar((s*x,-.03*j,0),(s*(x*1.28+.62),-.63+.08*j,-1.18+.056*j),.156,tint(c,1+.18*cos(j)),.003,5)
                for j in range(9):
                    bar((s*.063*j,-.011*j,0),(s*(2.11-.135*j),.505-.083*j,.294-.21*j),.193,accent if j%3==2 else c,.021,5)
            else:
                if index==0:
                    for j in range(4):
                        bar((s*(.6+.088*j),-.937,.42),(s*(.62+.091*j),-1.291,.524),.078,ink,.029,5)
                ball(s*.286,-.119,0,.352,.344,.332,c)
                bar((s*.3,-.149,0),(s*.718,-.87,.276),.267,c,.214)
                ball(s*.725,-.924,.297,.254,.266,.254,black)
                bar((s*.646,-.746,.235),(s*.702,-.822,.262),.257,accent)
    part("head","root",-.17 if index in (4,6) else 0,2.362 if index in (4,6) else 1.896,.569 if index in (1,3) else .156)
    for x in (-.36,.36) if index==2 else (0,):
        face=ear if index in (0,4) else c
        ball(x,0,0,.367,.407,.374,face)
        for s in (-1,1):
            if index in (1,2,6):
                bar((x+s*.196,.21,0),(x+s*.464,.693,-.143),.115,accent,.014)
            if index==3:
                for i in range(6): bar((x,.268,.088),(x+s*.043*i,.693-.061*i,-.492),.079,red,.003)
            if index==0:
                for j in range(10):
                    bar((s*.23,.17-j*.026,.08),(s*(.552-.02*j),.07-.047*j,.253),.076,tint(ink,1+.21*sin(j)),.002)
            if index==5:
                for j in range(5):
                    bar((s*.064*j,.255,0),(s*.104*j,.867-.086*j,.014),.102,gold,.043,4)
            if index==4:
                for j in range(6):
                    bar((s*.244,.199,.039),(s*(.311+.061*j),-.539+.137*j,-.251),.156,hair,.01)
            if index==6:
                cord([(s*.19,.227,.044),(s*.49,.46,-.044),(s*.71,.648,-.169),(s*.85,.91,-.44)],.056,tan)
                bar((s*.174,-.097,.39),(s*1.04,-.333,.51),.039,gold,.009)
                for j in range(7):
                    bar((s*.033*j,-.213,.245),(s*.05*j,-.991+.067*j,.386),.088,red,.001)
            ball(x+s*.158,.043,.346,.061,.047,.036,'fff69c')
            bar((x+s*.037,.094,.382),(x+s*.318,.173,.151),.069,black,.04)
        if index in (1,3): bar((x,0,.217),(x,-.198,.751),.203,gold,.015)
        else:
            if index==0:
                ball(x,-.134,.311,.232,.159,.254,"693b30")
                for s in (-1,1):
                    ball(x+s*.093,-.12,.542,.053,.037,.021,black)
            elif index==4:
                bar((-.076,-.026,.345),(.076,-.026,.345),.015,lips)
            else: ball(x,-.126,.32,.181,.1,.143,ink)
            if index==6: disc(x,.235,.351,.122,gold,.82)
            for s in (-1,1): bar((x+s*.19,-.196,.338),(x+s*.281,.01,.519),.051,paper,.006)


def objects():
    for level in range(1,4):
        begin("Ship"+str(level))
        part()
        size=.88+.18*level
        for j in range(-4,5):
            l=(1.8-.034*j*j)*size
            bar((j*.252,.08,-l),(j*.252,.08,l),.145,sisal if j%2 else tan,n=8)
        for z in (-.97,.97): box(0,.176,z,2.41,.131,.114,brown)
        if level>1:
            for x in (-1.13,1.13):
                bar((x,.328,-1.18),(x,.328,1.22),.176,brown)
                bar((x,.328,1.22),(x*.231,.71,2.31),.18,brown,.09)
            bar((0,.243,1.21),(0,3.24,1.21),.062,brown)
            for j in range(8):
                w=.72+j*.064
                y=3.14-j*.23
                box(0,y,1.28+.31*sin(j*pi/8),w*2,.254,.103,red if level==3 else paper)
                box(0,y-.117,1.32+.31*sin(j*pi/8),w*2+.089,.028,.118,tan)
        if level==3:
            for s in (-1,1):
                bar((s*.43,.51,2.196),(s*.24,1.007,2.426),.091,gold,.02)
                box(s*1.08,.415,-.098,.114,.281,2.76,teal)
    begin("Shrine")
    part()
    for i in range(3): bar((0,-.42+i*.22,0),(0,-.194+i*.22,0),2.31-i*.29,["555456","817865","454748"][i],n=12)
    for s in (-1,1):
        box(s*1.317,.958,.44,.388,2.07,.388,brown)
        for y in (.18,.39,1.72,1.994): box(s*1.317,y,.44,.43,.124,.431,gold)
        box(s*1.317,2.043,.44,.622,.226,.597,teal)
        for j in range(5): box(s*(1.29-j*.23),1.588+.025*j,.46,.156,.452,.058,red if j%2 else paper)
    box(0,2.187,.448,3.94,.211,.423,dark)
    disc(0,2.205,-.028,.486,jade,.361,1)
    box(0,.482,-.366,1.141,.546,.661,'606064')
    box(0,.786,-.366,1.296,.099,.749,gold)
    for j,col in enumerate((cream,jade,'f4a93a','8abbda',red,lake,gold)):
        begin("Offering"+str(j))
        part()
        if j==0:
            bar((-.214,.049,0),(.214,.286,0),.054,col)
            for i in (-1,1):
                for h in (-.054,.054): ball(i*.214,.161+.127*i+h,0,.067,.072,.064,col,6)
        elif j==2:
            for i in range(4):bar((0,i*.117,0),(0,.165+i*.117,0),.284-i*.036,col if i%2 else tan,n=6)
        elif j==3:
            for i in range(6):bar((0,0,0),(.168-i*.065,.622-abs(i-2)*.055,0),.067,col,.011)
        else:
            for i in range(3): bar(((i-1)*.139,.035,0),((i-1)*.287,.67-abs(i-1)*.244,.09),.176,col,.014,n=5)
    begin("Seal")
    part()
    bar((0,0,0),(0,.792,0),.247,dark,.185,n=6)
    disc(0,1.216,.026,.366,jade,.471,1)
    disc(0,1.216,-.026,.366,gold,.471,1)


def pose(name,t):
    # 每项为局部欧拉角（度），由父关节向下传递。正 X 使垂下的肢体向后摆。
    p={}
    a=t*2*pi
    pulse=sin(pi*t)
    push=sin(pi*min(1,max(0,(t-.19)/.81)))
    walk=name in ("Walk","Run")
    run=name=="Run"
    v=sin(a) if walk else 0
    bob=abs(v)*-.041 if walk else .009*sin(a)
    bow=9 if run else 2+1.4*sin(a)
    twist=9*v
    if name=="Gather": bow+=51*pulse
    if name=="Salute": bow+=17*pulse
    if name=="Hit": bow-=19*pulse
    if name=="Strike": twist+=33*sin(2*pi*t)*pulse; bow+=14*push
    if name=="Guard": bow+=8
    p["root"]=(0,0,0)
    p["spine"]=(bow,twist,-3*v)
    p["head"]=(-.73*bow,-twist*.7,0)
    p["tail"]=((14 if walk else 3)+7*sin(a-.4),0,6*sin(a))
    p["locks"]=((16 if walk else 0)+8*sin(a+.83),0,7*sin(a))
    soles=[]
    for sign in (-1,1):
        s="L" if sign<0 else "R"
        phase=v*sign
        hip=phase*(47 if run else 29)
        knee=(79 if run else 38)*max(0,sign*cos(a))
        hip-=knee*.45
        arm=-(53 if run else 30)*phase
        elbow=-66 if run else -13+3*sin(a)
        if name=="Gather": hip-=52*pulse; knee+=105*pulse; arm-=34*pulse
        if name=="Salute": arm-=52*pulse; elbow-=57*pulse
        if name=="Jump": hip=-39-sign*20; knee=63; arm=sign*59
        if name=="Hit": arm+=40*pulse
        if name=="Guard": arm=-51; elbow=-86; hip-=12; knee+=21
        if name=="Strike":
            arm+=(-116*push+39*sin(pi*min(1,t/.29)) if sign>0 else 28*pulse)
            elbow-=31*pulse
        # 将较低的一只鞋底贴合地面。用大腿、小腿两个局部向量计算垂直落差。
        thigh,shin=hip*pi/180,(hip+knee)*pi/180
        soles.append((.404*cos(thigh)+.016*sin(thigh)+.385*cos(shin)-.016*sin(shin))*cos(pi/30))
        p["hip"+s]=(hip,0,sign*6)
        p["knee"+s]=(knee,0,0)
        p["foot"+s]=(-hip-knee,sign*5,-sign*5)
        p["arm"+s]=(arm,0,sign*(6 if name!="Guard" else 18))
        p["elbow"+s]=(elbow,-sign*32 if name in ("Guard","Salute") else 0,0)
    if name!="Jump": bob=max(soles)+.095-.888
    return bob,p


clips=dict(Idle=2.64,Walk=.72,Run=.54,Jump=.62,Gather=.65,Strike=.49,Guard=1.33,Hit=.36,Salute=1.14)
for f in (0,1):
    for k in range(4): hero(f,k)
for i in range(11): beast(i)
objects()


def export():
    patina()
    with (OUT/"Travellers.bytes").open("wb") as stream:
        def write(fmt,*args):stream.write(struct.pack("<"+fmt,*args))
        def label(s):
            raw=s.encode()
            write("B",len(raw))
            stream.write(raw)
        write("ii",0x485831,len(assets))
        for name,parts in assets.items():
            label(name)
            write("i",len(parts))
            for joint,(parent,xyz,tris) in parts.items():
                label(joint)
                label(parent)
                write("3fi",*xyz,len(tris))
                for color,verts in tris:
                    stream.write(bytes.fromhex(color))
                    for point in verts: write("3f",*point)
        write("i",len(clips))
        for name,duration in clips.items():
            label(name)
            write("f",duration)
            keys=list(pose(name,0)[1])
            write("ii",len(keys),25)
            for k in keys:label(k)
            for i in range(25):
                bob,p=pose(name,i/24)
                write("f",bob)
                for k in keys:write("3f",*p[k])
    print(len(assets),"meshes",len(clips),"clips",(OUT/"Travellers.bytes").stat().st_size,"bytes")


if __name__=="__main__":
    export()
