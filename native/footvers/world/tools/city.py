"""Rebuild the public Tsirion district from an offline Geofabrik OSM extract.

Input is untrusted geography. No identities, GPS traces, place names, original tags
or user submissions enter the resource. Geometry and lighting are independent of
any runtime overlay. Coordinates are local east, north, up in metres.
"""
from collections import Counter
import hashlib
import json
import math
from pathlib import Path
import struct
import sys

import mapbox_earcut
import numpy as np
import osmium
from shapely import STRtree, make_valid, union_all
from shapely.geometry import LineString, Polygon, box
from shapely.geometry.polygon import orient

import materials as mat
import relief
import streets

LAT, LON, NORTH, EAST, R = 34.7013, 33.023, 110940., 91620., 700.
AREA = box(-R, -R, R, R)
PITCH = 197851261
STANDS = {669241151, 669241395}
VERTEX = struct.Struct('<fffBBBB')
HEADER = struct.Struct('<4sI5d')
LIMIT = 600000
ROOT = Path(__file__).resolve().parents[1]


def parts(shape):
    if shape.is_empty:
        return
    if isinstance(shape, Polygon):
        if shape.area > 0.01:
            yield orient(shape, sign=1.)
    elif hasattr(shape, 'geoms'):
        for sub in shape.geoms:
            yield from parts(sub)


def colour(hexcode, k=1):
    return tuple(min(255, max(0, round(c*k))) for c in bytes.fromhex(hexcode))


class Scene:
    def __init__(self):
        self.payload = bytearray()
        self.uv = bytearray()
        self.lights = mat.Lighting()
        self.stats = Counter()
        self.roads = []
        self.trees = []
        self.keep_out = []
        self.parks = []
        self.lots = []
        self.stands = []
        self.markings = []
        self.transit = []
        self.light_feet = []
        self.frontages = []

    def triangle(self, a, b, c, rgb, tex=None, colours=None):
        for (x, y, z), (u, v), paint in zip((a, b, c), tex or (mat.WHITE,)*3,
                                            colours or (rgb,)*3, strict=True):
            if not (-R <= x <= R and -R <= y <= R and -2 <= z <= 160):
                raise ValueError('vertex outside district')
            self.payload.extend(VERTEX.pack(x, y, z, *paint, 255))
            self.uv.extend(struct.pack('<HH', round(u * 65535 / mat.SIZE), round(v * 65535 / mat.SIZE)))
        if len(self.payload) > LIMIT * VERTEX.size:
            raise ValueError('district exceeds mobile budget')

    def quad(self, a, b, c, d, rgb, tex=None):
        u, v, w, t = tex or (mat.WHITE,)*4
        self.triangle(a, b, c, rgb, (u, v, w))
        self.triangle(a, c, d, rgb, (u, w, t))

    def panel(self, a, b, c, d, rgb, rect, left=0, right=1, top=0, bottom=1):
        uv = [mat.tile(rect, i, j) for i, j in ((left,bottom),(right,bottom),(right,top),(left,top))]
        self.quad(a, b, c, d, rgb, uv)

    def surface(self, shape, z, shade, mapping=mat.ground):
        rgb = colour(shade) if isinstance(shade, str) else shade
        for part in parts(shape.intersection(AREA)):
            rings = [list(r.coords)[:-1] for r in [part.exterior, *part.interiors]]
            xy = np.array([p for ring in rings for p in ring], dtype='float64')
            ends = np.cumsum([len(ring) for ring in rings], dtype='uint32')
            indices = mapbox_earcut.triangulate_float64(xy, ends)
            for i, j, k in indices.reshape((-1, 3)):
                uv = tuple(mapping(*xy[m]) for m in (i,j,k)) if mapping else None
                self.triangle((*xy[i], z), (*xy[j], z), (*xy[k], z), rgb, uv)

    def road(self, path, tags):
        kind = tags.get('highway')
        if not kind or kind in ('construction', 'proposed') or tags.get('tunnel') == 'yes':
            return
        widths = {'motorway': 11, 'trunk': 10, 'trunk_link': 6, 'primary': 10, 'secondary': 9,
                  'tertiary': 8, 'residential': 6, 'service': 4, 'living_street': 5, 'track': 3}
        w = widths.get(kind, 1.65)
        road = LineString(path).simplify(.35)
        if road.is_empty or not road.intersects(AREA):
            return
        self.stats['street_and_path_segments'] += 1
        self.roads.append((road,w,kind))
        bridge = tags.get('bridge') == 'yes'
        z = .83 if bridge else .23
        if w >= 4:
            self.lights.pavement(road, w)
            self.surface(road.buffer(w/2+1.12, cap_style=3, join_style=3), z-.08, 'ADB2BB')
        self.surface(road.buffer(w/2, cap_style=3, join_style=3), z if w >= 4 else z-.035,
                     '555967' if w >= 4 else '9C998D')
        if w >= 7:
            self.markings.append((road,w,z))

    def stripes(self):
        # Exclude intersecting carriageways at the same grade. Painting
        # through a slip road left crossed chevrons in the middle of the lane.
        corridors = [road.buffer(w/2+.24, cap_style=3) for road,w,_ in self.markings]
        tree = STRtree(corridors)
        for index,(road,w,z) in enumerate(self.markings):
            other = union_all([corridors[i] for i in tree.query(corridors[index])
                               if i != index and self.markings[i][2] == z])
            if road.length > w+1:
                from shapely.ops import substring
                middle = substring(road, w/2, road.length-w/2)
                for t in (w/2-.35, .35-w/2):
                    edge = middle.offset_curve(t, join_style=3)
                    self.surface(edge.buffer(.087, cap_style=2, join_style=3).difference(other), z+.04, 'E5CF9D')
            # Keep the stroke rhythm in real metres, including high curvature.
            for start in range(1, min(3000, int(road.length)), 7):
                end = min(start+3.1,road.length)
                if end-start < .8:
                    break
                x,y = road.interpolate(start).coords[0]
                u,v = road.interpolate(end).coords[0]
                if max(map(abs,(x,y,u,v))) < R-1 and not other.intersects(LineString([(x,y),(u,v)])):
                    nx,ny = .115*(v-y)/(end-start), .115*(x-u)/(end-start)
                    corners=[(x+nx,y+ny),(u+nx,v+ny),(u-nx,v-ny),(x-nx,y-ny)]
                    self.quad(*[(m,n,z+.06) for m,n in corners],colour('F4F4ED'),
                              [mat.ground(m,n) for m,n in corners])
                    self.stats['lane_dashes'] += 1

    def building(self, poly, tags, way):
        try:
            h = float(tags['height'].rstrip(' m'))
        except (KeyError, ValueError):
            try:
                h = 3.4 * float(tags['building:levels'])
            except (KeyError, ValueError):
                h = {'apartments': 13, 'house': 6.4, 'office': 10, 'roof': 3.2,
                     'cathedral': 15, 'detached': 6.4}.get(tags['building'], 6.8 if poly.area > 100 else 3.4)
                self.stats['typical_height'] += 1
            else:
                self.stats['height_from_levels'] += 1
        else:
            self.stats['height_in_metres'] += 1
        h = max(2.6, min(h, 150))
        stand = way in STANDS
        if stand:
            self.stands.append(poly)
            self.stats['grandstands'] += 1
        self.stats['building_parts'] += 1
        self.lights.contact(poly)
        self.keep_out.append(poly.buffer(5) if stand else poly)
        west, south, east, north = poly.bounds
        for ring in (poly.exterior, *poly.interiors):
            for (x,y), (u,v) in zip(ring.coords, list(ring.coords)[1:]):
                dx, dy = u-x, v-y
                distance = math.hypot(dx, dy)
                if distance < .001:
                    continue
                normal = (.78*dy+.62*dx)/distance
                if stand:
                    continue
                warm = normal > .08
                paint = ('FFF1E3','F9E1BE','EFECED','FFEADD','E2E9F8')[way%5]
                tint = colour(paint if warm else 'B7CAED', .83+.22*normal)
                bays = max(1, round(distance/3.15))
                floors = min(9, max(1,round(h/3.4)))
                cols = max(1, math.ceil(bays/6))
                if (bays >= 3 and floors > 1 and tags['building'] in
                        ('apartments', 'yes', 'house', 'residential', 'dormitory', 'detached')):
                    self.frontages.append(((x, y), (u, v), h, floors, bays, way))
                for i in range(cols):
                    a,b = x+dx*i/cols,y+dy*i/cols
                    c,d = x+dx*(i+1)/cols,y+dy*(i+1)/cols
                    for j in range(0,floors,2):
                        lo,hi = j*h/floors, min(floors,j+2)*h/floors
                        if distance >= 2.45 and tags.get('building') != 'roof':
                            # Offset the glazing pattern by floor and turn
                            # alternate bays to avoid repeating the same lights.
                            face = mat.FACES[(way+i+int(distance)+j//2)%4]
                            span = min(1,round(bays/cols)/6)
                            start = (way+i+j)%3 * (1.-span)/2
                            edge = (start,start+span) if (i+j//2)%2 else (start+span,start)
                            self.panel((a,b,lo),(c,d,lo),(c,d,hi),(a,b,hi), tint, face,
                                       *edge,0,min(1,(floors-j)/2))
                            self.stats['facade_panels'] += 1
                        else:
                            self.quad((a,b,lo),(c,d,lo),(c,d,hi),(a,b,hi),colour('B2ACAC',.76+.22*normal))
                # Depth at the roofline, even in the reduced-memory fallback.
                if distance > 2.6:
                    self.quad((x,y,h),(u,v,h),(u,v,h+.37),(x,y,h+.37),
                              colour('D6D1CA',.84+.19*normal))
        if stand:
            self.surface(poly.buffer(6,quad_segs=3),.084,'C4BBB0')
            self.surface(poly.buffer(4.7,quad_segs=3),.087,'ABA7A0')
            self.terrace(poly,way,h)
        else:
            def rooftop(x,y):
                return mat.tile(mat.ROOF,(x-west)/(east-west),(y-south)/(north-south))
            self.surface(poly, h, colour('D6D2CE' if way%3 else 'DAB19D', .72+(way%7)*.035), rooftop)
            if poly.area>72 and abs(poly.centroid.x)+abs(poly.centroid.y)<700:
                streets.rooftop(self,poly,h,way)
                if poly.area > 350:
                    streets.collectors(self, poly, h)

    def terrace(self, poly, way, h):
        # The four corner controls identify the inner and outer mapped arcs.
        # Row widths, stairs, roof strips and seating colours are illustrative.
        pts = list(poly.exterior.coords)[:-1]
        corners = ((42.9,-99.7),(-17.7,49.2),(63.8,-113.8),(-12.9,73.7)) if way==669241151 else (
            (-78.4,24.2),(-16.9,-124.9),(-98.9,37.8),(-24.6,-148.5))
        def index(point):
            i = min(range(len(pts)),key=lambda i:math.dist(pts[i],point))
            if math.dist(pts[i],point) > .3:
                raise ValueError('review changed stand corners')
            return i
        a,b,c,d = [index(p) for p in corners]
        def arc(i,j,avoid):
            line = (pts+pts)[i:i+(j-i)%len(pts)+1]
            if pts[avoid] in line:
                line = (pts+pts)[j:j+(i-j)%len(pts)+1][::-1]
            return LineString(line)
        inner,outer = arc(a,b,c),arc(c,d,a)
        sections,rows = 72,20
        def rail(i):
            p = inner.interpolate(i/sections,normalized=True)
            q = outer.interpolate(i/sections,normalized=True)
            return lambda t,z:(p.x+t*(q.x-p.x),p.y+t*(q.y-p.y),z)
        for i in range(sections):
            left,right = rail(i),rail(i+1)
            def strip(t,z,u,w,tint):
                self.quad(left(t,z),right(t,z),right(u,w),left(u,w),colour(tint))
            strip(0,0,0,1.4,'1D2734')
            # The solid fascia has no commercial inventory. Live placements are
            # separately validated native overlays, never part of these textures.
            strip(0,1.28,0,1.74,'AD801C' if i%7 else '1C2330')
            strip(0,1.74,0,1.83,'FFF7BB')
            # Centre handrails in two runs. Keep the front and middle aisles open.
            if i%8 == 0:
                centre = rail(i+.5)
                for start in (.065,.565):
                    def bar(t, rise):
                        return centre(t, 1.4+t*(h-1.4)+rise)
                    streets.beam(self,bar(start,1.02),bar(start+.411,1.02),.055,(236,210,137))
                    for t in (start, start+.205, start+.411):
                        streets.beam(self,bar(t,-.38),bar(t,1.02),.049,(164,163,166))
                    self.stats['handrails'] += 1
            for j in range(rows):
                t,u = j/rows,(j+1)/rows
                z,w = 1.4+t*(h-1.4),1.4+u*(h-1.4)
                if i%8 == 4 and 10 <= j < 15:
                    if j == 10:
                        streets.passage(self,left,right,z,1.4+.75*(h-1.4)-.24)
                    continue
                stair = i%8 == 0 or j in (0,10)
                if stair:
                    strip(t,z,u,z,'B6A594')
                    strip(u,z,u,w,'81756C')
                else:
                    # Individual tilted seat backs leave both aisles open. The
                    # seat pans share one atlas strip and a shaded concrete riser.
                    v = j%10
                    shade = colour('FFF6E0', 1.-.24*t)
                    strip(u,z,u,w,'494345')
                    lo = (i*5 + (j//10)*7) % 17
                    self.panel(left(t,z),right(t,z),right(u,z),left(u,z),shade,
                               mat.SEATS,lo/22,(lo+5)/22,v/10,(v+1)/10)
                    p = np.array(left(t+.032, z))
                    q = np.array(right(t+.032, z))
                    top = np.array(left(t+.039, z+.69))
                    end = np.array(right(t+.039, z+.69))
                    for seat in range(5):
                        m,n = (seat+.07)/5, (seat+.93)/5
                        self.panel(p+(q-p)*m, p+(q-p)*n, top+(end-top)*n, top+(end-top)*m,
                                   shade, mat.SEATS, (lo+seat)/22, (lo+seat+1)/22, v/10, (v+1)/10)
                        self.stats['seat_backs'] += 1
                if i in (0,sections-1):
                    edge = left if i==0 else right
                    self.quad(edge(t,0),edge(u,0),edge(u,z),edge(t,z),
                              colour('A99F93' if j%4 else '625F5C'))
                    streets.beam(self,edge(t,z+1.23),edge(u,w+1.23),.067,(220,217,199))
                    if j%2==0:
                        streets.beam(self,edge(t,z),edge(t,z+1.23),.067,(176,173,170))
            self.panel(left(1,0),right(1,0),right(1,h+1.5),left(1,h+1.5),
                       colour('FFEDD7'),mat.COLONNADE,(i%4)/4,(i%4+1)/4)
            strip(1.018,.1,1.018,.64,'4D5059')
            strip(1.01,3.8,1.01,4.27,'3F414B')
            strip(1.01,4.2,1.01,4.31,'FACC6C')
            strip(1,h+1.5,1.01,h+1.8,'FFE5A6')
            strip(1.01,h+1.8,1.01,h+2.6,'4B5161')
            # Sawtooth canopy follows the two mapped arcs. The dimensions are
            # illustrative, including steel trusses and warm rim lighting.
            def fold(index):
                return abs((index%6)-3)*.65
            zi,zj = h+7.4-fold(i),h+7.4-fold(i+1)
            u,v = (i%6)/6,(i%6+1)/6
            for t,b,z0,z1 in ((.17, .86, 1.7, 0),(.86,1.09,0,-1.7)):
                self.panel(left(t,zi+z0), right(t,zj+z0),right(b,zj+z1),left(b,zi+z1),
                           colour('F8E8BF' if i%6 < 3 else 'C3C8DF'),mat.CANOPY,u,v,t/1.1,b/1.1)
            for t, rise in ((.17,1.7),(1.09,-1.7)):
                self.quad(left(t,zi+rise),right(t,zj+rise),right(t,zj+rise-.45),
                          left(t,zi+rise-.45),colour('E7D2BD'))
            streets.beam(self,left(.175,zi+1.02),right(.175,zj+1.02),.12,(255,245,206))
            if i%3==0:
                for j in range(5):
                    a,b = .22+j*.14, .22+(j+1)*.14
                    streets.beam(self,left(a,zi+1.34-j*.36),left(b,zi-.18-(j+1)*.60),
                                 .055,(198,196,195))
                    streets.beam(self,left(b,zi-.18-(j+1)*.60),left(b,zi+1.34-(j+1)*.36),
                                 .055,(169,168,173))
                streets.beam(self,left(.975,0),left(.975,zi-.7),.28,(106,108,116))
                streets.beam(self,left(.975,zi-3.5),left(.22,zi+.86),.13,(129,129,128))
                streets.beam(self,left(.975,zi-.7),left(.17,zi+1.6),.14,(247,238,208))
                streets.beam(self,left(1.022,1),left(1.022,h+1.5),.09,(255,177,70))
                self.lights.pool(left(1.12,0)[:2],3.2,214)
            if i%6==0:
                streets.beam(self,left(.17,zi+1.87),left(1.09,zi-1.48),.17,(246,240,223))
                streets.beam(self,left(.17,zi+1.87),left(.86,zi+.1),.18,(224,218,206))

    def pitch(self, polygon, way, tags):
        self.keep_out.append(polygon)
        soccer = tags.get('sport') == 'soccer'
        self.stats['pitches'] += 1
        self.surface(polygon,.34,'52864C' if soccer else '608258')
        if not soccer:
            self.surface(polygon.difference(polygon.buffer(-.62,quad_segs=2)),.37,'A2A691')
            return
        rect = list(polygon.minimum_rotated_rectangle.exterior.coords)
        x,y = polygon.centroid.coords[0]
        vector = max(((u-a,v-b) for (a,b),(u,v) in zip(rect,rect[1:])),key=lambda p:math.hypot(*p))
        length = math.hypot(*vector)
        width = polygon.minimum_rotated_rectangle.area/length
        if min(width,length) < 15 or abs(x)+length >= R or abs(y)+length >= R:
            return
        ux,uy = vector[0]/length,vector[1]/length
        def at(a,b):
            return x+a*ux-b*uy, y+a*uy+b*ux
        a,b = min(52.5,.465*length),min(34,.465*width)
        def turf(px,py):
            along = (px-x)*ux+(py-y)*uy
            across = (py-y)*ux-(px-x)*uy
            tile = mat.PITCH_TILE if way == PITCH else mat.PRACTICE
            return mat.tile(tile,.5+along/length,.5+across/width)
        if way == PITCH:
            self.lights.venue = (x,y), (ux,uy), (length,width)
        self.surface(polygon,.36, '54964F' if way == PITCH else '558A43',turf)
        def stripe(points):
            self.surface(LineString([at(*p) for p in points]).buffer(.108,join_style=2,cap_style=2),.53,'EEFFE4',None)
        for index in range(0,16,2):
            lo = -a+index*a/8
            hi = lo+a/8
            self.surface(Polygon([at(lo,-b),at(lo,b),at(hi,b),at(hi,-b)]).intersection(polygon),.43,'67AB56' if way == PITCH else '61984D',turf)
        stripe([(-a,b),(a,b),(a,-b),(-a,-b),(-a,b)])
        stripe([(0,b),(0,-b)])
        radius = min(9.15,b*.33)
        stripe([(radius*math.cos(j*math.pi/24),radius*math.sin(j*math.pi/24)) for j in range(49)])
        for s in (-1,1):
            for u,v in ((.31,.59),(.105,.27)):
                stripe([(s*a,b*v),(s*a*(1-u),b*v),(s*a*(1-u),-b*v),(s*a,-b*v)])
        if way == PITCH:
            self.stats['centre_pitch'] += 1
            for side in (-1,1):
                # Goal frames and nets follow the pitch bearing.
                def post(v,z,back=0):
                    return (*at(side*(a+back),v),z)
                streets.goal(self,post)
                for flank in (-1, 1):
                    pole = at(side*a,flank*b)
                    streets.beam(self,(*pole,.5),(*pole,2.17),.041,(251,245,206))
                    self.triangle((*pole,2.17),(*pole,1.76),(*at(side*a+.65,flank*b+.19),1.96),
                                  colour('FFD449'))
                    stripe([(side*(a-math.sin(r)),flank*(b-math.cos(r)))
                            for r in np.linspace(0,math.pi/2,10)])
            for side in (-1,1):
                # Penalty spots, centre mark and short curved 'D' outside the box.
                from shapely.geometry import Point
                self.surface(Point(at(side*(a-11),0)).buffer(.41),.535,'EEFFE4',None)
                delta=math.acos(min(1,(a*.31-11)/9.15))
                arc=np.linspace(-delta,delta,21)
                stripe([(side*(a-11-9.15*math.cos(r)),9.15*math.sin(r)) for r in arc])
            self.surface(Point(at(0,0)).buffer(.44),.535,'EEFFE4',None)
            # A cartographic running-track symbol, separate from the measured pitch and stands.
            axis=LineString([at(-42,0),at(42,0)])
            self.keep_out.append(axis.buffer(58))
            self.surface(axis.buffer(55),.061,'838283')
            self.surface(axis.buffer(51),.064,'BDAE9D')
            self.surface(axis.buffer(49),.068,'7D7671')
            def oval(px,py):
                return mat.tile(mat.TRACK,.5+(px-x)/206,.5+(py-y)/206)
            self.surface(axis.buffer(48),.10,'833D33',oval)
            self.surface(axis.buffer(38),.125,'54814B',oval)
            self.surface(axis.buffer(46.4).difference(axis.buffer(38)),.14,'AE584A',oval)
            for n in range(9):
                r=38+1.05*n
                self.surface(axis.buffer(r,quad_segs=32).difference(axis.buffer(r-.105,quad_segs=32)),.18,'F1DBBF',None)
            streets.stadium(self,at)

    def add(self, way, tags, path):
        if len(path)<2:
            return
        if tags.get('natural') == 'tree_row':
            self.trees.append(LineString(path))
        if tags.get('highway'):
            self.road(path, tags)
        if path[0] != path[-1] or len(path)<4:
            return
        for poly in parts(make_valid(Polygon(path)).intersection(AREA)):
            if tags.get('building') and tags['building']!='no':
                self.building(poly,tags,way)
            elif tags.get('leisure') == 'pitch':
                self.pitch(poly,way,tags)
            elif tags.get('leisure') == 'stadium':
                self.surface(poly,.045,'A8A099')
            elif tags.get('leisure') in ('park','garden') or tags.get('natural') == 'wood':
                self.surface(poly,.072,'4C7048')
                self.parks.append(poly)
            elif tags.get('amenity') == 'parking':
                self.surface(poly,.09,'606270')
                self.lots.append(poly)

    def output(self, timestamp, digest, path):
        self.stripes()
        streets.furnish(self)
        n = len(self.payload)//VERTEX.size
        if self.stats['centre_pitch'] != 1 or self.stats['grandstands'] != 2:
            raise ValueError('landmark footprints have changed, review before rebuilding')
        relief.shade(self.payload)
        data = HEADER.pack(b'FVW1',n,LAT,LON,NORTH,EAST,R)+self.payload
        atlas = self.lights.bake(self.payload)
        panorama = mat.sky_panorama()
        uvs = struct.pack('<4sI', b'FVU1', n) + self.uv
        if len(uvs) != 8 + n*4:
            raise ValueError('texture coordinate count')
        record = dict(sky_sha256=hashlib.sha256(panorama).hexdigest(),
                      atlas_sha256=hashlib.sha256(atlas).hexdigest(),
                      uv_sha256=hashlib.sha256(uvs).hexdigest(),timestamp=timestamp, extract_sha256=digest, mesh_sha256=hashlib.sha256(data).hexdigest(),
                      vertices=n, **self.stats)
        path.mkdir(parents=True,exist_ok=True)
        (path/'limassol.fvu').write_bytes(uvs)
        (path/'limassol.jpg').write_bytes(atlas)
        (path/'sky.jpg').write_bytes(panorama)
        (path/'limassol.fvw').write_bytes(data)
        (path.parent/'provenance.json').write_text(json.dumps(record,indent=2,sort_keys=True)+'\n')
        print(record)


class BuildingsAndStreets(osmium.SimpleHandler):
    def __init__(self):
        super().__init__()
        self.scene=Scene()
        self.scene.surface(AREA,0,'908676')

    def way(self,w):
        t=w.tags
        if (len(w.nodes)<2 or not any(k in t for k in ('highway','building','leisure','amenity','natural'))
                or not all(n.location.valid() for n in w.nodes)):
            return
        p=w.nodes[0].location
        # Avoid materializing citywide ways that cannot be local street sections.
        if len(w.nodes)<3 and abs(p.lat-LAT)>.1:
            return
        path=[(round((n.lon-LON)*EAST,2),round((n.lat-LAT)*NORTH,2)) for n in w.nodes]
        xs,ys=zip(*path)
        if min(xs)>R or max(xs)<-R or min(ys)>R or max(ys)<-R:
            return
        self.scene.add(w.id,dict(t),path)


def transit(source):
    # Read only public transport and crossing points. The mobile bundle
    # stores no stop names, timetables, external IDs or pedestrian reports.
    controls = osmium.filter.TagFilter(('highway','bus_stop'), ('highway','crossing'),
                                        ('highway','traffic_signals'))
    for node in osmium.FileProcessor(source, osmium.osm.NODE).with_filter(controls):
        if not node.location.valid():
            continue
        x,y = (node.location.lon-LON)*EAST, (node.location.lat-LAT)*NORTH
        if max(abs(x),abs(y)) < R-20:
            yield x,y,node.tags.get('highway'),node.tags.get('crossing')


def build(source, destination):
    with open(source,'rb') as f:
        digest=hashlib.file_digest(f,'sha256').hexdigest()
    reader=osmium.io.Reader(source)
    timestamp=reader.header().get("osmosis_replication_timestamp")
    reader.close()
    extract=BuildingsAndStreets()
    extract.apply_file(source,locations=True)
    extract.scene.transit = list(transit(source))
    extract.scene.output(timestamp,digest,destination)


if __name__ == '__main__':
    build(sys.argv[1],ROOT/'assets')
