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
from shapely import make_valid
from shapely.geometry import LineString, Polygon, box
from shapely.geometry.polygon import orient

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
        self.stats = Counter()

    def triangle(self, a, b, c, rgb):
        for x, y, z in (a, b, c):
            if not (-R <= x <= R and -R <= y <= R and -2 <= z <= 160):
                raise ValueError('vertex outside district')
            self.payload.extend(VERTEX.pack(x, y, z, *rgb, 255))
        if len(self.payload) > LIMIT * VERTEX.size:
            raise ValueError('district exceeds mobile budget')

    def quad(self, a, b, c, d, rgb):
        self.triangle(a, b, c, rgb)
        self.triangle(a, c, d, rgb)

    def surface(self, shape, z, shade):
        rgb = colour(shade) if isinstance(shade, str) else shade
        for part in parts(shape.intersection(AREA)):
            rings = [list(r.coords)[:-1] for r in [part.exterior, *part.interiors]]
            xy = np.array([p for ring in rings for p in ring], dtype='float64')
            ends = np.cumsum([len(ring) for ring in rings], dtype='uint32')
            indices = mapbox_earcut.triangulate_float64(xy, ends)
            for i, j, k in indices.reshape((-1, 3)):
                self.triangle((*xy[i], z), (*xy[j], z), (*xy[k], z), rgb)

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
        z = .83 if tags.get('bridge') == 'yes' else .23
        if w >= 4:
            self.surface(road.buffer(w/2+.92, cap_style=3, join_style=3), z-.08, '728490')
        self.surface(road.buffer(w/2, cap_style=3, join_style=3), z,
                     '465361' if w >= 7 else '394856' if w >= 4 else '637C83')
        if w >= 7:
            self.surface(road.buffer(.18, cap_style=2, join_style=3), z+.07, 'E4B66E')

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
            self.stats['grandstands'] += 1
        self.stats['building_parts'] += 1
        # A low directional shadow, with surface centres retained even at the boundary.
        for ring in (poly.exterior, *poly.interiors):
            for (x,y), (u,v) in zip(ring.coords, list(ring.coords)[1:]):
                dx, dy = u-x, v-y
                distance = math.hypot(dx, dy)
                if distance < .001:
                    continue
                normal = (.78*dy+.62*dx)/distance
                if normal < -.08:
                    self.surface(Polygon([(x,y),(u,v),(u-h*.51,v+h*.41),(x-h*.51,y+h*.41)]),
                                 .13,'122332')
                if stand:
                    continue
                tint = .84+.36*normal
                self.quad((x,y,0),(u,v,0),(u,v,h),(x,y,h),colour('607A8E',tint))
                # Thin parapets and recessed-looking floor bands aid depth perception.
                if min(R-abs(t) for t in (x,y,u,v)) < .1 or distance < 3.2:
                    continue
                ex,ey = .035*dy/distance, -.035*dx/distance
                def band(z1,z2,inset,rgb):
                    a,b = x+ex+dx*inset,y+ey+dy*inset
                    c,d = u+ex-dx*inset,v+ey-dy*inset
                    self.quad((a,b,z1),(c,d,z1),(c,d,z2),(a,b,z2),rgb)
                band(h-.32,h,0,colour('D7DCD8',tint))
                if distance > 5 and abs(x)+abs(y) < 730:
                    for floor in range(min(9,round(h/3.4))):
                        z = .98+3.4*floor
                        if z+1.24 < h-.4:
                            band(z,z+1.24,.11,colour('354F66' if (way+floor)%8 else 'FFD495',tint))
        if stand:
            self.terrace(poly,way,h)
        else:
            self.surface(poly, h, colour('9BB1BF', .91+(way%7)*.021))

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
            strip(0,0,0,1.4,'1D3346')
            for j in range(rows):
                t,u = j/rows,(j+1)/rows
                z,w = 1.4+t*(h-1.4),1.4+u*(h-1.4)
                stair = i%8 == 0 or j in (0,10)
                seat = ('2675A6' if (i//8)%2 else '2F88B8') if j < 10 else '4CA2C3'
                strip(t,z,u,z,'DDDCD2' if stair else seat)
                strip(u,z,u,w,'848F95' if stair else '173C58')
                if i in (0,sections-1):
                    edge = left if i==0 else right
                    self.quad(edge(t,0),edge(u,0),edge(u,z),edge(t,z),colour('6F8291'))
            strip(1,0,1,h,'C3D0D0' if i%2 else '526D7F')
            strip(0,1.4,0,1.85,'F9BC32')
            if i%4==0:
                strip(.98,h,.98,h+3.6,'69828D')
            strip(.62,h+4.1,1,h+3.6,'F8E8BF' if i%2 else 'E0D6B8')
            strip(.62,h+4.1,.62,h+3.67,'EAB345')

    def pitch(self, polygon, way, tags):
        soccer = tags.get('sport') == 'soccer'
        self.stats['pitches'] += 1
        self.surface(polygon,.34,'12965D' if soccer else '276452')
        if not soccer:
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
        def stripe(points):
            self.surface(LineString([at(*p) for p in points]).buffer(.18,join_style=2,cap_style=2),.53,'EEFFE4')
        for index in range(0,16,2):
            lo = -a+index*a/8
            hi = lo+a/8
            self.surface(Polygon([at(lo,-b),at(lo,b),at(hi,b),at(hi,-b)]).intersection(polygon),.43,'22AB60')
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
                for v in (-3.66,3.66):
                    self.quad(post(v-.09,.52),post(v+.09,.52),post(v+.09,2.96),post(v-.09,2.96),colour('FFFFFF'))
                    self.quad(post(v,.52),post(v,.52,1.6),post(v,2.96,.6),post(v,2.96),colour('BED6CE'))
                self.quad(post(-3.75,2.96),post(3.75,2.96),post(3.75,2.96,.6),post(-3.75,2.96,.6),colour('FFFFFF'))
                for n in range(-9,10):
                    v = n*.4
                    self.quad(post(v,.52,1.6),post(v+.075,.52,1.6),post(v+.075,2.96,.6),post(v,2.96,.6),colour('E4F2EF'))
            # A cartographic running-track symbol, separate from the measured pitch and stands.
            axis=LineString([at(-42,0),at(42,0)])
            self.surface(axis.buffer(45).difference(axis.buffer(38)),.12,'A35B45')
            for n in range(6):
                r=38.5+1.2*n
                self.surface(axis.buffer(r,quad_segs=12).difference(axis.buffer(r-.14,quad_segs=12)),.18,'E6A487')

    def add(self, way, tags, path):
        if len(path)<2:
            return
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
                self.surface(poly,.045,'394946')
            elif tags.get('leisure') in ('park','garden') or tags.get('natural') == 'wood':
                self.surface(poly,.072,'234F40')
            elif tags.get('amenity') == 'parking':
                self.surface(poly,.09,'344657')

    def output(self, timestamp, digest, path):
        n = len(self.payload)//VERTEX.size
        if self.stats['centre_pitch'] != 1 or self.stats['grandstands'] != 2:
            raise ValueError('landmark footprints have changed, review before rebuilding')
        data = HEADER.pack(b'FVW1',n,LAT,LON,NORTH,EAST,R)+self.payload
        record = dict(timestamp=timestamp, extract_sha256=digest, mesh_sha256=hashlib.sha256(data).hexdigest(),
                      vertices=n, **self.stats)
        path.mkdir(parents=True,exist_ok=True)
        (path/'limassol.fvw').write_bytes(data)
        (path.parent/'provenance.json').write_text(json.dumps(record,indent=2,sort_keys=True)+'\n')
        print(record)


class BuildingsAndStreets(osmium.SimpleHandler):
    def __init__(self):
        super().__init__()
        self.scene=Scene()
        self.scene.surface(AREA,0,'213341')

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


def build(source, destination):
    with open(source,'rb') as f:
        digest=hashlib.file_digest(f,'sha256').hexdigest()
    reader=osmium.io.Reader(source)
    timestamp=reader.header().get("osmosis_replication_timestamp")
    reader.close()
    extract=BuildingsAndStreets()
    extract.apply_file(source,locations=True)
    extract.scene.output(timestamp,digest,destination)


if __name__ == '__main__':
    build(sys.argv[1],ROOT/'assets')
