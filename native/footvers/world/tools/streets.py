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
        # Round service tank with a light cap above the stair enclosure.
        def tank(i, z):
            a = i*math.pi/5
            return x-1.1+.63*math.cos(a), y-.8+.63*math.sin(a), height+z
        for i in range(10):
            scene.quad(tank(i,1.85), tank(i+1,1.85), tank(i+1,3.14), tank(i,3.14),
                       tint((177,181,190), .92+.32*math.cos((i+.5)*math.pi/5+.34)))
            scene.triangle(tank(i,3.14), tank(i+1,3.14), (x-1.1,y-.8,height+3.18), (235,229,211))
        scene.stats['roof_tanks'] += 1


def collectors(scene, poly, height):
    # Illustrative rows of south-facing solar collectors on larger flat roofs.
    # Leave existing service rooms, courtyards, setbacks and the parapet clear.
    west, south, east, north = poly.bounds
    centre = poly.representative_point()
    usable = poly.buffer(-1.25).difference(centre.buffer(4.5))
    for y in np.arange(south+3, north-2, 6.):
        for x in np.arange(west+4, east-3, 8.):
            if not usable.contains(box(x-2.8, y-1.1, x+2.8, y+1.1)):
                continue
            z = height
            scene.quad((x-2.7,y-.9,z+.04),(x+2.7,y-.9,z+.04),
                       (x+2.1,y+1.44,z+.04),(x-3.3,y+1.44,z+.04),(87,87,94))
            scene.quad((x-2.7,y+.9,z),(x+2.7,y+.9,z),
                       (x+2.7,y+.9,z+.98),(x-2.7,y+.9,z+.98),(86,97,111))
            for i in range(5):
                a = x-2.7 + i*1.08
                scene.quad((a,y-.9,z+.24),(a+1.03,y-.9,z+.24),(a+1.03,y+.9,z+.98),
                           (a,y+.9,z+.98),(40,62,86) if i%2 else (54,78,100))
            scene.stats['solar_arrays'] += 1


def balconies(scene, blocked):
    # Local relief at the closest useful zoom. Stand back from corners and
    # skip faces that would protrude into a neighbouring building or street.
    def distance(face):
        (x, y), (u, v) = face[:2]
        return math.hypot((x+u)/2+11, (y+v)/2+39)

    for face in sorted(scene.frontages, key=distance):
        if distance(face) > 475:
            break
        (x, y), (u, v), height, floors, bays, way = face
        length = math.hypot(u-x, v-y)
        dx, dy = (u-x)/length, (v-y)/length
        width = length/bays
        colour = ((207,193,172), (189,191,185), (224,218,206))[way%3]

        def place(i, out, z):
            return x+dx*i+dy*out, y+dy*i-dx*out, z

        for col in range(way%2, bays-1, 3):
            a, b = (col+.16)*width, (col+1.84)*width
            footprint = Polygon([place(i, out, 0)[:2] for i, out in
                                 ((a,.02),(b,.02),(b,1.26),(a,1.26))])
            if len(blocked.query(footprint, predicate='intersects')):
                continue
            scene.lights.shadow(list(footprint.exterior.coords), 94)
            lobby(scene, place, a, b, height/floors, way+col)
            for j in range(1, floors):
                if scene.stats['balconies'] >= 570:
                    break
                z = j * height / floors
                # Projected slab and glass balustrade with a dark continuous rail.
                scene.quad(place(a,0,z),place(b,0,z),place(b,1.2,z),place(a,1.2,z),colour)
                scene.quad(place(a,0,z-.2),place(b,0,z-.2),place(b,1.2,z-.2),
                           place(a,1.2,z-.2),(102,100,103))
                for lo, hi, tint_rgb in ((-.2,0,colour), (.04,.82,(72,96,109)), (.82,.91,(46,51,59))):
                    scene.quad(place(a,1.2,z+lo),place(b,1.2,z+lo),place(b,1.2,z+hi),
                               place(a,1.2,z+hi),tint_rgb)
                for i in (a, b):
                    scene.quad(place(i,0,z-.2),place(i,1.2,z-.2),place(i,1.2,z+.91),
                               place(i,0,z+.91),tint(colour,.78))
                for i in (a, (a+b)/2, b-.07):
                    scene.quad(place(i,1.21,z),place(i+.07,1.21,z),place(i+.07,1.21,z+.91),
                               place(i,1.21,z+.91),(190,182,155))
                if (way + col + j) % 4 == 0:
                    blind = ((144,84,59), (233,201,147), (54,109,102))[(way+j)%3]
                    scene.quad(place(a,0,z+2.58),place(b,0,z+2.58),place(b,1.22,z+2.07),
                               place(a,1.22,z+2.07),blind)
                    scene.quad(place(a,1.22,z+2.07),place(b,1.22,z+2.07),place(b,1.22,z+1.9),
                               place(a,1.22,z+1.9),tint(blind,.78))
                scene.stats['balconies'] += 1


def dugout(scene, at, x):
    """Open pitch-facing shelter with a curved ribbed roof, bench and low plinth."""
    def p(i, y, z):
        return (*at(x+i, y), z)

    run = np.subtract(at(1,0), at(0,0))
    block(scene, at(x,37.63), run, 8.2, 2.12, .17, .41, (103,107,111), (71,74,78))
    block(scene, at(x,37.94), run, 7.92, .48, .41, .83, (65,67,70), (33,43,53))
    for seat in range(12):
        a = seat*.65-3.85
        scene.quad(p(a,37.44,.89),p(a+.58,37.44,.89),p(a+.58,38.04,.89),
                   p(a,38.04,.89),(228,164,45))
        scene.quad(p(a,38.04,.83),p(a+.58,38.04,.83),p(a+.58,38.22,1.58),
                   p(a,38.22,1.58),(148,97,32))
    shell = [(38.69,.41),(38.69,1.78),(38.54,2.18),(38.25,2.49),(37.81,2.63),(36.62,2.63)]
    for n, (bottom, top) in enumerate(zip(shell, shell[1:])):
        scene.quad(p(-4.1,*bottom),p(4.1,*bottom),p(4.1,*top),p(-4.1,*top),
                   tint((129,165,183), .54 + .156*n))
        for i in np.linspace(-4.1,4.1,5):
            beam(scene,p(i,*bottom),p(i,*top),.043,(184,191,202))
    for i in (-4.1,4.1):
        beam(scene,p(i,36.62,.41),p(i,36.62,2.63),.055,(113,128,140))
    beam(scene,p(-4.1,36.62,2.63),p(4.1,36.62,2.63),.10,(253,191,58))


def passage(scene, left, right, floor, ceiling):
    """Recessed access from the mid-height concourse to the seating bank."""
    front, rear = .50, .75
    scene.quad(left(front,floor),right(front,floor),right(rear,floor),left(rear,floor),
               (114,107,99))
    scene.quad(left(rear,floor),right(rear,floor),right(rear,ceiling),left(rear,ceiling),
               (12,16,23))
    for edge in (left,right):
        scene.quad(edge(front,floor),edge(rear,floor),edge(rear,ceiling+.24),edge(front,ceiling+.24),
                   (102,105,109))
        beam(scene,edge(front,ceiling+.32),edge(rear,ceiling+.32),.072,(252,192,60))
        beam(scene,edge(front,floor),edge(front,ceiling+.25),.068,(221,218,206))
        beam(scene,edge(front,floor+.94),edge(rear,floor+.94),.055,(241,175,35))
    scene.quad(left(front,ceiling+.24),right(front,ceiling+.24),
               right(rear,ceiling+.24),left(rear,ceiling+.24),(166,165,164))
    scene.quad(left(front,ceiling-.2),right(front,ceiling-.2),
               right(front,ceiling+.24),left(front,ceiling+.24),(36,39,45))
    beam(scene,left(front,ceiling-.2),right(front,ceiling-.2),.052,(255,250,231))
    beam(scene,left(front,ceiling+.32),right(front,ceiling+.32),.071,(253,192,57))
    scene.stats['seating_passages'] += 1


def stadium(scene, at):
    competition(scene, at)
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
            # A static club-neutral ribbon. Face the identity toward the pitch.
            lo, hi = (a,a+2.94) if s > 0 else (a+2.94,a)
            scene.panel(place(lo,s*36,.47),place(hi,s*36,.47),
                        place(hi,s*36,1.42),place(lo,s*36,1.42),
                        (255,255,255),mat.RIBBON if a%9 else mat.ARROWS)
            # A separate back and top keep the lettering from appearing
            # mirrored to spectators on the other side of a pitch-side sign.
            back = s*36.115
            scene.quad(place(lo,back,.45),place(hi,back,.45),place(hi,back,1.43),
                       place(lo,back,1.43),(52,59,68))
            scene.quad(place(lo,back,1.43),place(hi,back,1.43),place(hi,s*36,1.42),
                       place(lo,s*36,1.42),(168,171,174))
            for z in (.47,1.27):
                beam(scene,place(lo,back,z),place(hi,back,z),.025,(95,100,102))
            for side in (a+.24, a+2.7):
                beam(scene,place(side,back,1.31),place(side,s*36.58,.27),.045,(115,121,125))
            scene.stats['ribbon_panels'] += 1
        if s>0:
            for x in (-14,14):
                dugout(scene, at, x)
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


def palm(scene, x, y, height, phase):
    """Two tiers of arching date-palm leaves, each folded along its midrib."""
    beam(scene, (x,y,.11), (x,y,height), .159, (122,95,67))
    for i in range(11):
        angle = phase + i*2.39996
        dx, dy = math.cos(angle), math.sin(angle)
        length = 2.85+.43*math.sin(phase+i)
        rise = -.94 if i < 6 else .69

        def leaf(s, width, h):
            return x+length*s*dx-dy*width, y+length*s*dy+dx*width, height+h

        root = (x,y,height)
        ridge = leaf(.48, 0, 1.15+.45*rise)
        tip = leaf(1, 0, rise)
        for side in (-1, 1):
            edge = leaf(.53, side*.53, .84+.45*rise)
            shade = .86+.31*dx+.15*side
            scene.triangle(root,ridge,edge,tint((90,122,57), shade))
            scene.triangle(edge,ridge,tip,tint((102,136,66), shade))
    scene.stats['palms'] += 1


def tree(scene, x, y, rng):
    h = rng.uniform(4.5, 9.8)
    width = rng.uniform(.26,.41)*h
    scene.stats['trees'] += 1
    base = rng.choice([(58,88,49),(39,75,60),(70,86,52),(66,91,67),(41,68,61)])
    # Keep placement of subsequent props stable across detail levels.
    for _ in range(21):
        rng.random()
    distance = math.hypot(x+11,y+39)
    if distance < 275 and scene.stats['trees']%5 == 0:
        palm(scene, x, y, h+2.6, h)
        return
    local = random.Random(scene.stats['trees'])
    turn = local.uniform(0.,2*math.pi)
    beam(scene,(x,y,.11),(x,y,.64*h),.125,(90,72,48))
    # Overlap small irregular leaf clusters, keeping a continuous projection
    # onto each tuft. The previous narrow wedge UVs pinched at the treetop.
    count = 5 if distance < 211 else 3
    for branch in range(count):
        theta = turn + branch*2*math.pi/(count-1)
        radius = width*(.74 if branch else .77)
        offset = 0 if branch == 0 else width*local.uniform(.5,.75)
        cx,cy = x+offset*math.cos(theta),y+offset*math.sin(theta)
        cz = h*(.815 if not branch else local.uniform(.54,.72))
        stretch = h*(.22 if branch else .19)
        core = (cx, cy, cz-stretch)
        crown = (cx+radius*.12, cy, cz+stretch)
        ring = []
        for j in range(5):
            phi = theta+2*math.pi*j/5
            size = radius*local.uniform(.75,1.08)
            ring.append((cx+size*math.cos(phi),cy+size*math.sin(phi),
                         cz+stretch*local.uniform(-.42,.42)))
        def uv(point):
            return mat.tile(mat.LEAVES,.5+.44*(point[0]-cx)/radius,
                            .5+.44*(point[1]-cy)/radius)
        sun = 1. if branch == 0 else .83+.28*math.cos(theta+.34)
        # Share the same tint across adjacent facets. Diffuse scatter under
        # each cluster is cooler, with a warmer crown and a broken outline.
        colours = [tint(base, sun*(1.46+.33*math.cos(theta+2*math.pi*j/5+.34)))
                   for j in range(len(ring))]
        for j,a in enumerate(ring):
            b = ring[j-1]
            for tip, levels in ((core,.64),(crown,1.97 if branch else 2.21)):
                scene.triangle(tip,a,b,base,(uv(tip),uv(a),uv(b)),
                               (tint(base, sun*levels),colours[j],colours[j-1]))
        scene.stats['leaf_clusters'] += 1


def car(scene, origin, direction, body, z):
    x,y = origin
    dx,dy = direction

    def p(i, j, h):
        return x+dx*i-dy*j, y+dy*i+dx*j, z+h

    block(scene, origin, direction, 4.24, 1.81, z+.1, z+.76, body, tint(body,.69))
    # Glazed greenhouse with a raked windscreen, roof and rear window.
    scene.quad(p(-1.06,-.73,1.31),p(.54,-.73,1.31),p(.54,.73,1.31),p(-1.06,.73,1.31),body)
    for i, j in ((-1.6,-1.06),(1.39,.54)):
        scene.quad(p(i,-.84,.76),p(i,.84,.76),p(j,.73,1.31),p(j,-.73,1.31),(58,81,98))
    for s in (-1, 1):
        scene.quad(p(-1.6,s*.84,.76),p(1.39,s*.84,.76),p(.54,s*.73,1.31),
                   p(-1.06,s*.73,1.31),(33,46,57))
        for i in (-1.35,1.35):
            if z > .18 and math.hypot(x+11,y+39) < 390:
                # The road lanes are much closer to the street camera than
                # the parked rows. Add a tyre silhouette and hub only here.
                wheel = [p(i+.35*math.cos(a),s*.924,.32+.34*math.sin(a))
                         for a in (np.arange(8)+.5)*math.pi/4]
                for k in range(1,7):
                    scene.triangle(wheel[0],wheel[k],wheel[k+1],(21,24,31))
                scene.quad(p(i-.13,s*.943,.19),p(i+.13,s*.943,.19),
                           p(i+.13,s*.943,.45),p(i-.13,s*.943,.45),(138,147,156))
            else:
                scene.quad(p(i-.30,s*.912,0),p(i+.30,s*.912,0),p(i+.24,s*.912,.49),
                           p(i-.24,s*.912,.49),(25,28,34))
        for end, lamp in ((2.13,(255,231,173)),(-2.13,(183,46,33))):
            scene.quad(p(end,s*.47,.49),p(end,s*.85,.49),p(end,s*.85,.71),p(end,s*.47,.71),lamp)
    scene.lights.shadow([p(i,j,0)[:2] for i,j in ((-2.44,-.92),(2.1,-.92),(2.1,1.22),(-2.44,1.22))],104)
    scene.stats['illustrative_cars'] += 1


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
                car(scene,at(a,b)[:2],(-dy,dx),body,.14)


def transit(scene, obstacles):
    """Align the street furniture with the road under each mapped stop or crossing."""
    roads = [(path,width) for path,width,_ in scene.roads if width >= 4]
    paths = STRtree([road for road,_ in roads])
    footprints = []
    for x,y,kind,crossing in scene.transit:
        point = Point(x,y)
        road,width = roads[paths.nearest(point)]
        t = road.project(point)
        centre = road.interpolate(t)
        x0,y0 = centre.coords[0]
        dx,dy = np.subtract(road.interpolate(min(t+1,road.length)).coords[0],
                            road.interpolate(max(0,t-1)).coords[0])
        length = math.hypot(dx,dy)
        if length < .1 or point.distance(centre) > width/2+6:
            continue
        dx,dy = dx/length,dy/length
        if (x-x0)*dy > (y-y0)*dx:
            dx,dy = -dx,-dy

        def p(a,b,z):
            return x0+a*dx-b*dy,y0+a*dy+b*dx,z

        if kind == 'crossing':
            if crossing not in ('marked','traffic_signals','uncontrolled') or point.distance(centre)>1.5:
                continue
            for lane in np.arange(.4-width/2,width/2-.65,.87):
                scene.quad(p(-1.55,lane,.32),p(1.55,lane,.32),p(1.55,lane+.45,.32),
                           p(-1.55,lane+.45,.32),(222,219,201))
            scene.stats['crosswalks']+=1
        elif kind == 'traffic_signals':
            # Static, unlit lenses carry no live traffic instructions.
            b = width/2+.75
            beam(scene,p(0,b,.1),p(0,b,3.8),.079,(77,86,88))
            block(scene,p(0,b,0)[:2],(dx,dy),.32,.48,2.7,3.87,(54,57,65),(32,34,41))
            for z,c in ((2.91,(36,67,62)),(3.28,(101,85,44)),(3.65,(102,49,41))):
                scene.quad(p(-.17,b-.15,z-.14),p(-.17,b+.15,z-.14),
                           p(-.17,b+.15,z+.14),p(-.17,b-.15,z+.14),c)
            scene.stats['signal_poles']+=1
        else:
            b = max(width/2+1.57,point.distance(centre))
            footprint = Polygon([p(i,b+j,0)[:2] for i,j in
                                 ((-2,-.91),(2,-.91),(2,.91),(-2,.91))])
            if (len(obstacles.query(footprint,predicate='intersects'))
                    or any(footprint.intersects(other) for other in footprints)):
                continue
            footprints.append(footprint)
            block(scene,p(0,b,0)[:2],(dx,dy),4,1.82,.05,.22,(173,170,165),(130,125,124))
            for edge in (-1.75,0,1.75):
                beam(scene,p(edge,b+.55,.22),p(edge,b+.55,2.84),.063,(58,65,68))
            scene.quad(p(-1.7,b+.62,.49),p(1.7,b+.62,.49),p(1.7,b+.62,2.62),
                       p(-1.7,b+.62,2.62),(83,104,121))
            block(scene,p(0,b,0)[:2],(dx,dy),3.97,1.8,2.72,2.87,(197,203,205),(52,56,66))
            scene.quad(p(-1.97,b-.91,2.65),p(1.97,b-.91,2.65),p(1.97,b-.91,2.76),
                       p(-1.97,b-.91,2.76),(255,201,60))
            block(scene,p(0,b+.21,0)[:2],(dx,dy),2.96,.5,.61,.74,(194,139,79),(113,74,55))
            for leg in (-1.21,1.21):
                beam(scene,p(leg,b+.21,.22),p(leg,b+.21,.66),.091,(55,63,70))
            scene.lights.pool(p(0,b,0)[:2],2.7,188)
            scene.stats['stop_shelters']+=1
    return footprints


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
    stops = transit(scene,index)
    index = STRtree(masks+stops)
    balconies(scene, index)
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
                car(scene,(cx,cy),(side*dx,side*dy),body,.23)
    # Additional planting in the open belts outside the bowl.
    for _ in range(5200):
        plant(Point(rng.uniform(-287,266),rng.uniform(-299,193)))


def goal(scene, post):
    """Freestanding white frame and an open, sagging three-sided mesh."""
    white, line = (255,255,255), (221,230,222)
    for s in (-1, 1):
        v = 3.66*s
        beam(scene,post(v,.49),post(v,2.96),.073,white)
        beam(scene,post(v,2.96),post(v,2.88,1.52),.038,(209,222,215))
        beam(scene,post(v,.5),post(v,.5,1.94),.045,(199,206,202))
        for z in np.linspace(.59, 2.85, 13):
            d = 1.94 - (z-.5)*.177
            scene.quad(post(v,z),post(v,z,d),post(v,z+.018,d),post(v,z+.018),line)
        for t in np.linspace(.09,.99,10):
            scene.quad(post(v,.49,1.94*t),post(v,.49,1.94*t+.018),
                       post(v,2.96-.08*t,1.52*t+.018),post(v,2.96-.08*t,1.52*t),line)
    beam(scene,post(-3.74,2.96),post(3.74,2.96),.074,white)
    beam(scene,post(-3.66,.5,1.94),post(3.66,.5,1.94),.031,line)
    def drape(v,t):
        sag = 1 - (v/3.66)**2
        return post(v, .5+t*(2.38-.093*sag), 1.94-.42*t+.38*t*(1-t)*sag)
    for v in np.linspace(-3.65,3.63,39):
        for j in range(3):
            a,b = j/3,(j+1)/3
            scene.quad(drape(v,a),drape(v+.021,a),drape(v+.021,b),drape(v,b),line)
        scene.quad(post(v,2.96),post(v+.019,2.96),drape(v+.019,1),drape(v,1),line)
    for t in np.linspace(0, .99, 14):
        for j in range(6):
            v = -3.66 + j*1.22
            scene.quad(drape(v,t),drape(v+1.22,t),drape(v+1.22,t+.009),drape(v,t+.009),line)
    for t in np.linspace(.12,.89,7):
        scene.quad(post(-3.66,2.96-.11*t,1.52*t),post(3.66,2.96-.11*t,1.52*t),
                   post(3.66,2.96-.11*t,1.52*t+.018),post(-3.66,2.96-.11*t,1.52*t+.018),line)
    scene.stats['open_goal_nets'] += 1


def lobby(scene, place, a, b, height, style):
    """Illustrative ground-floor glazing beneath a projected fabric awning."""
    if scene.stats['entrances'] >= 250 or height < 2.85:
        return
    top = min(3.1, height-.29)
    dark = (33, 40, 47)
    stone = ((214,204,182), (136,128,119), (162,163,167))[style%3]
    fabric = ((210,180,118), (40,98,93), (155,76,51), (50,69,87))[style%4]
    # The glazing uses a detail from the concourse atlas. Keep the residential
    # entrance unlabelled. It never indicates a business or a map destination.
    u = (style%6)*.124
    scene.panel(place(a,.065,.09), place(b,.065,.09), place(b,.065,top), place(a,.065,top),
                (224,218,206), mat.COLONNADE, u, u+.242, .682, .98)
    for i in (a, (a+b)/2-.09, b-.18):
        scene.quad(place(i,.16,.09), place(i+.18,.16,.09),
                   place(i+.18,.16,top), place(i,.16,top), stone)
    for i in (a, b):
        scene.quad(place(i,0,.09), place(i,.16,.09), place(i,.16,top),
                   place(i,0,top), tint(stone,.65))
    scene.quad(place(a,.16,.12), place(b,.16,.12), place(b,.73,.12), place(a,.73,.12), stone)
    scene.quad(place(a,0,top), place(b,0,top), place(b,1.22,top-.36),
               place(a,1.22,top-.36), fabric)
    for i in range(1,8,2):
        l = a+(b-a)*i/9
        r = l+.087
        scene.quad(place(l,0,top+.02), place(r,0,top+.02),
                   place(r,1.22,top-.34), place(l,1.22,top-.34), (242,216,163))
    scene.quad(place(a,1.22,top-.36), place(b,1.22,top-.36),
               place(b,1.22,top-.55), place(a,1.22,top-.55), tint(fabric,.74))
    scene.quad(place(a,.18,top-.13), place(b,.18,top-.13),
               place(b,.18,top-.25), place(a,.18,top-.25), dark)
    scene.lights.pool(place((a+b)/2,1.28,0)[:2], 2.4, 154)
    scene.stats['entrances'] += 1


def competition(scene, at):
    """Local track paint, staggered lanes and two long-jump runways clear of play."""
    line = (246,225,199)

    def xy(x, y, z=.225):
        return (*at(x,y),z)

    def paint(x1, y1, x2, y2, colour, z=.225):
        scene.quad(xy(x1,y1,z), xy(x2,y1,z), xy(x2,y2,z), xy(x1,y2,z), colour)

    # Seven-segment lane marks in the local metric frame.
    segments = ((0,0,1,0),(1,0,1,1),(1,1,1,2),(0,2,1,2),
                (0,1,0,2),(0,0,0,1),(0,1,1,1))
    digits = ('12','01643','01623','5612','05623','056432','012','0123456')
    for s in (-1, 1):
        paint(s*40, s*38, s*40.19, s*46.4, line)
        for lane, digit in enumerate(digits):
            y = 38.52 + lane*1.05
            for index in digit:
                i,j,k,l = segments[int(index)]
                paint(s*(37.78+j*.73), s*(y-.29+i*.48),
                      s*(37.90+l*.73), s*(y-.19+k*.48), line)
            # Each outside lane starts further along the bend.
            def bend(angle, radius):
                return xy(s*(42+radius*math.sin(angle)), s*radius*math.cos(angle))
            a = math.pi*1.05*lane/y
            scene.quad(bend(a,y-.5),bend(a,y+.5),bend(a+.005,y+.5),bend(a+.005,y-.5),line)
            for x in (-30,-13,4,21):
                scene.triangle(xy(x,s*(y-.33)),xy(x,s*(y+.33)),
                               xy(x+s*.69,s*y), (241,189,62) if lane%2 else (225,209,187))
            scene.stats['lane_marks'] += 1
        # The sand, white take-off board and perimeter are separate surfaces.
        x = s*63
        paint(x-1.08,-25,x+1.08,13,(126,63,54),.158)
        for side in (-1,1):
            paint(x+.66*side,-25,x+.74*side,13,line,.201)
        paint(x-.70,10.2,x+.70,10.54,line)
        paint(x-1.65,13,x+1.65,21.6,(77,71,69),.171)
        paint(x-1.44,13.21,x+1.44,21.39,(210,183,139),.202)
        scene.stats['jump_pits'] += 1
