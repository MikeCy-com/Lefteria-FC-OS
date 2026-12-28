"""Public-map detail at district scale. All props are illustrative and stationary."""
import math
import random

import numpy as np
from shapely import STRtree
from shapely.geometry import Point, Polygon, box

import materials as mat


def tint(rgb, strength):
    return tuple(min(255, max(0, round(c*strength))) for c in rgb)


def beam(scene, start, end, radius, colour):
    delta = np.subtract(end, start)
    if np.linalg.norm(delta) < .001:
        return
    direction = delta / np.linalg.norm(delta)
    left = np.cross(direction, [0, 0, 1] if abs(direction[2]) < .8 else [1, 0, 0])
    left *= radius / np.linalg.norm(left)
    front = np.cross(direction, left)
    corners = [left+front, front-left, -left-front, left-front]
    for i, a in enumerate(corners):
        b = corners[(i+1) % 4]
        scene.quad(start+a, end+a, end+b, start+b, tint(colour, (.82, 1, .95, .65)[i]))


def block(scene, mid, direction, length, width, lo, hi, roof, wall):
    x, y = mid
    dx, dy = direction

    def corner(i, j, z):
        return x + dx*i*length/2 - dy*j*width/2, y + dy*i*length/2 + dx*j*width/2, z

    corners = ((-1,-1), (1,-1), (1,1), (-1,1))
    top = [corner(i,j,hi) for i,j in corners]
    for i, (a,b) in enumerate(corners):
        scene.quad(corner(a,b,lo),corner(*corners[i-1],lo),top[i-1],top[i],tint(wall,(.7,1,.95,.8)[i]))
    scene.quad(*top,roof)


def rooftop(scene, poly, height, way):
    # Small service rooms, collectors and water tanks. Skip narrow and split roofs.
    point = poly.representative_point()
    x, y = point.coords[0]
    if not poly.contains(box(x-2.85, y-2.7, x+2.85, y+2.7)):
        return
    scene.stats['roof_details'] += 1
    block(scene,(x,y-.8),(1,0),4.6,2.4,height,height+1.85,(205,195,186),(145,148,160))
    if way % 3:
        block(scene,(x+.6,y+1.48),(1,0),2.85,1.58,height,height+.54,(61,81,101),(105,110,120))
        for dx in (-.11, .6, 1.31):
            scene.quad((x+dx,y+.7,height+.56),(x+dx+.05,y+.7,height+.56),
                       (x+dx+.05,y+2.26,height+.56),(x+dx,y+2.26,height+.56),(160,162,165))
    if way % 2:
        block(scene,(x-1.1,y-.8),(1,0),1.2,1.2,height+1.85,height+2.89,(234,227,211),(170,177,192))


def stadium(scene, at):
    # Four steel light masts. Luminaires face the turf and have their own backs.
    for side in (-1,1):
        for end in (-1,1):
            # The two mapped stands end at different offsets from the pitch.
            foot = at(end*93-4, 27 if side>0 else -36)
            scene.light_feet.append(Point(foot))
            dx,dy = np.subtract(foot,at(0,0))
            nx,ny = (-dx/math.hypot(dx,dy),-dy/math.hypot(dx,dy))
            def p(u,v,z):
                return foot[0]-u*ny+v*nx, foot[1]+u*nx+v*ny, z
            colour=(156,166,178)
            for x in (-1,1):
                for y in (-1,1):
                    beam(scene,p(x,y,.23),p(.56*x,.56*y,37),.117,colour)
            for j in range(10):
                height=3.65*j+.32
                radius=1-.044*j
                for a,b in ((1,1),(-1,1),(-1,-1),(1,-1)):
                    beam(scene,p(a*radius,b*radius,height),p(-b*radius,a*radius,height),
                         .084,(107,119,122))
                    beam(scene,p(a*radius,b*radius,height),p(-b*(radius-.044),a*(radius-.044),height+3.65),
                         .067,(200,210,212))
            block(scene,foot,(-ny,nx),6.4,.48,36,41,(225,226,217),(79,94,105))
            scene.panel(p(-3,.26,36.1),p(3,.26,36.1),p(3,1.4,40.9),p(-3,1.4,40.9),
                        (255,255,255),mat.FLOOD)
            beam(scene,p(-3.2,1.42,41),p(3.2,1.42,41),.1,(247,243,210))
            scene.lights.pool(foot,5,170)
            scene.stats['floodlights']+=1
    # Two technical areas, an elevated scoreboard and perimeter rail.
    for s in (-1,1):
        def place(a,b,z):
            return (*at(a,b),z)
        for a in range(-48,48,3):
            scene.quad(place(a,s*36,.47),place(a+2.94,s*36,.47),
                       place(a+2.94,s*36,1.42),place(a,s*36,1.42),
                       (255,200,53) if (a//12)%2 else (44,49,60))
        if s>0:
            for x in (-14,14):
                loc=at(x,37.65)
                v=np.subtract(at(1,0),at(0,0))
                block(scene,loc,v,7.2,1.95,.25,2.8,(154,179,187),(42,71,77))
        a=s*94
        for b in (-4.2,4.2):
            beam(scene,place(a,b,.2),place(a,b,5.6),.33,(84,87,99))
        v=np.subtract(at(0,1),at(0,0))
        block(scene,at(a,0),v,13,.83,4,10.6,(129,132,140),(26,34,41))
        for normal in (-1,1):
            face = a+normal*.46
            scene.panel(place(face,-normal*6.28,4.24),place(face,normal*6.28,4.24),
                        place(face,normal*6.28,10.36),place(face,-normal*6.28,10.36),
                        (255,255,255),mat.SCREEN)
        beam(scene,place(a,-6.5,4.1),place(a,6.5,4.1),.124,(242,186,58))
        for j in range(40):
            angle = math.pi*(j+10)/60
            def fence(theta,z):
                return place(s*(42+49*math.sin(theta)),49*math.cos(theta),z)
            beam(scene,fence(angle,1.66),fence(angle+math.pi/60,1.66),.063,(117,124,134))
            if j%2==0:
                beam(scene,fence(angle,.1),fence(angle,1.66),.067,(136,142,146))


def tree(scene, x, y, rng):
    h = rng.uniform(4.5, 9.8)
    width = rng.uniform(.26,.41)*h
    scene.stats['trees'] += 1
    beam(scene,(x,y,.11),(x,y,.60*h),.125,(90,72,48))
    base = rng.choice([(58,88,49),(39,75,60),(70,86,52),(66,91,67),(41,68,61)])
    # Irregular crowns with a warm rim facing the low western light.
    n=7
    ring=[]
    for j in range(n):
        a=j*2*math.pi/n
        radius=width*rng.uniform(.82,1.16)
        ring.append((x+math.cos(a)*radius,y+math.sin(a)*radius,h*rng.uniform(.49,.69)))
    scene.lights.shadow([(a-h*.39,b+h*.32) for a,b,_ in ring],76)
    shoulder = [(x+(a-x)*.74,y+(b-y)*.74,h*rng.uniform(.78,.93)) for a,b,_ in ring]
    for j, a in enumerate(ring):
        b=ring[j-1]
        light=1+.38*math.cos(2*math.pi*j/n-1.9)
        scene.triangle((x,y,h*.36),a,b,tint(base,light*.55))
        uv = lambda i,v: mat.tile(mat.LEAVES,(i+1)/n,v)
        scene.quad(b,a,shoulder[j],shoulder[j-1],tint(base,light*1.56),
                   (uv(j-1,1),uv(j,1),uv(j,.4),uv(j-1,.4)))
        scene.triangle((x,y,h),shoulder[j-1],shoulder[j],tint(base,light*1.88),
                       (uv(j-.5,0),uv(j-1,.4),uv(j,.4)))


def parking(scene, rng):
    # Align illustrative rows with each mapped car park. Cut out buildings,
    # other pitches and all travelled lanes, including access roads.
    occupied = STRtree(scene.keep_out+[line.buffer(w/2+1) for line,w,_ in scene.roads])
    for poly in scene.lots:
        if poly.area < 200 or poly.centroid.distance(Point(-11,-39)) > 390:
            continue
        rect = poly.minimum_rotated_rectangle
        origin = rect.centroid.coords[0]
        pts = list(rect.exterior.coords)
        x,y = max(((u-a,v-b) for (a,b),(u,v) in zip(pts,pts[1:])),key=lambda p:math.hypot(*p))
        length = math.hypot(x,y)
        width = rect.area/length
        dx,dy = x/length,y/length
        def at(a,b,z=.137):
            return (origin[0]+a*dx-b*dy,origin[1]+a*dy+b*dx,z)
        scene.surface(poly.difference(poly.buffer(-.44,quad_segs=2)),.12,'D7CEB1')
        for j in range(int(width/8)):
            b = (j+.5-int(width/8)/2)*8 + (1.35 if j%2==0 else -1.35)
            for k in range(int(length/2.7)):
                a = (k+.5-int(length/2.7)/2)*2.7
                bay = Polygon([at(a+u,b+v)[:2] for u,v in ((-1.36,-2.5),(1.36,-2.5),(1.36,2.5),(-1.36,2.5))])
                if not poly.contains(bay) or len(occupied.query(bay,predicate='intersects')):
                    continue
                scene.stats['parking_spaces'] += 1
                scene.quad(at(a-1.35,b-2.5),at(a-1.21,b-2.5),at(a-1.21,b+2.5),at(a-1.35,b+2.5),(186,182,156))
                rear = b+(2.32 if j%2==0 else -2.45)
                scene.quad(at(a-1.35,rear),at(a+1.35,rear),at(a+1.35,rear+.13),at(a-1.35,rear+.13),(157,155,140))
                if rng.random()>.48:
                    continue
                body=rng.choice([(207,204,192),(52,68,82),(98,118,144),(165,67,61),(153,156,160),(223,225,222)])
                block(scene,at(a,b)[:2],(-dy,dx),4.21,1.83,.24,.92,body,tint(body,.69))
                block(scene,at(a,b)[:2],(-dy,dx),2.48,1.7,.92,1.56,body,(38,52,61))
                scene.lights.shadow([(x-.72,y+.42) for x,y in bay.exterior.coords],94)
                scene.stats['illustrative_cars']+=1


def furnish(scene):
    rng = random.Random(1381)
    for foot in scene.light_feet:
        if any(foot.distance(stand)<3.5 for stand in scene.stands):
            raise ValueError('review tower clearance from changed grandstands')
    parking(scene,random.Random(568))
    # Reserve actual building, track and pitch footprints. Avoid parking lots
    # and roadways when distributing illustrative trees around mapped parks.
    masks=scene.keep_out+scene.lots+[road.buffer(width/2+.6) for road,width,_ in scene.roads]
    index=STRtree(masks)
    used=set()
    def plant(point):
        x,y = point.coords[0]
        if max(abs(x),abs(y))>689 or scene.stats['trees']>=1230:
            return
        key = round(x/5.5),round(y/5.5)
        if key in used or len(index.query(point.buffer(1.34), predicate='intersects')):
            return
        used.add(key)
        tree(scene,x,y,rng)
    # Preserve open sightlines immediately around the track.
    for a in range(150):
        angle = 2*math.pi*a/150
        for radius in (115, 123, 136):
            plant(Point(-11+radius*math.cos(angle),-39+radius*math.sin(angle)))
    for line in scene.trees:
        for i in range(1, min(2500, int(line.length)), 7):
            plant(line.interpolate(i))
    for poly in sorted(scene.parks, key=lambda p:p.distance(Point(-11,-39))):
        x1,y1,x2,y2 = poly.bounds
        for _ in range(min(65,round(poly.area/49))):
            p=Point(rng.uniform(x1,x2),rng.uniform(y1,y2))
            if poly.contains(p):
                plant(p)
    # Place lamps just outside streets, with warm ground light and a visible head.
    ordered=sorted(scene.roads,key=lambda item:item[0].distance(Point(-11,-39)))
    lamps=set()
    for road,width,kind in ordered:
        if width<4:
            continue
        for m in range(8, min(2500, int(road.length)-3), 29):
            x,y = road.interpolate(m).coords[0]
            a,b = road.interpolate(m+1).coords[0]
            dx,dy=a-x,b-y
            if max(abs(x),abs(y)) > 683 or math.hypot(dx,dy)<.87:
                continue
            s = (1 if (m//29)%2 else -1)*(width/2+1.55)
            lx,ly = x-dy*s,y+dx*s
            cell = round(lx/10),round(ly/10)
            if cell not in lamps and not len(index.query(Point(lx,ly),predicate='intersects')):
                scene.lights.pool((lx,ly),6.2,204)
                if math.hypot(x,y)<366:
                    beam(scene,(lx,ly,.05),(lx,ly,6.2),.069,(114,116,117))
                    beam(scene,(lx,ly,6.2),(lx+.9*dy,ly-.9*dx,6.16),.14,(255,231,173))
                    scene.stats['street_lamps']+=1
                lamps.add(cell)
            if math.hypot(x,y)<382:
                for mult in (-2.4,1.54):
                    plant(Point(x-mult*s*dy,y+mult*s*dx))
            if width>=6 and m>10 and kind not in ('trunk','motorway','trunk_link') and rng.random()<.30:
                side = rng.choice([1,-1])
                cx,cy = x-dy*side*1.6,y+dx*side*1.6
                body=rng.choice([(207,204,192),(59,72,86),(104,129,152),(155,72,62)])
                block(scene,(cx,cy),(dx,dy),4.24,1.8,.33,.98,body,tint(body,.73))
                block(scene,(cx,cy),(dx,dy),2.43,1.68,.98,1.58,body,(38,52,61))
                beam(scene,(cx+dx*2.08-.59*dy,cy+dy*2.08+.59*dx,.87),
                     (cx+dx*2.08+.59*dy,cy+dy*2.08-.59*dx,.87),.12,(255,227,173))
                scene.stats['illustrative_cars']+=1
    # Additional planting in the open belts outside the bowl.
    for _ in range(5200):
        plant(Point(rng.uniform(-287,266),rng.uniform(-299,193)))
