"""Bake the PlayerX match interior from the reviewed local Modern Stadium GLB.

python3 scripts/bake-playerx-stadium.py /private/modern_stadium.glb TARGET
TARGET is a frontend/ or native/playerx-simulator/ folder. Requires NumPy.
The original file remains private. No general glTF loader, source triangles,
materials, images, pitch, advert, bench or goal assets are shipped.
"""
import gzip
import hashlib
import json
import math
import mmap
import random
import struct
import sys
from pathlib import Path

import numpy as np

SOURCE = "0f789c3621454cd5a6e9088a8f9e843227374df2612122fc54a30f10ff97a3f6"
CX, CZ = 58.04, 38.70  # Centres of the four corner arcs, pitch-centred metres.


def survey(source):
    with open(source, 'rb') as f, mmap.mmap(f.fileno(), 0, access=mmap.ACCESS_READ) as data:
        if hashlib.sha256(data).hexdigest() != SOURCE:
            raise ValueError('Expected the reviewed Modern Stadium by Razny')
        size, = struct.unpack_from('<I', data, 12)
        doc = json.loads(data[20:20 + size])

        def read(index, dim):
            a = doc['accessors'][index]
            buf = doc['bufferViews'][a['bufferView']]
            dtype = np.dtype({5123: '<u2', 5125: '<u4', 5126: '<f4'}[a['componentType']])
            return np.ndarray((a['count'], dim), dtype, data,
                              28 + size + buf.get('byteOffset', 0) + a.get('byteOffset', 0),
                              (buf.get('byteStride', dim*dtype.itemsize), dtype.itemsize)).copy()

        def points(index):
            p = doc['meshes'][index]['primitives'][0]
            # Source uses inches with Z up. Fit both end lines to 105 metres.
            return (read(p['attributes']['POSITION'], 3)[:, [1, 2, 0]]*.0254 -
                    [52.39713, -1.5, 30.59693])*(105/105.852958912)

        # One small upward triangle on the front lip identifies each chair.
        # Measure the actual row, location and facing, ignoring the chair mesh.
        seats = []
        for i in range(80, 93):
            p = doc['meshes'][i]['primitives'][0]
            assert p['material'] == 17
            a, b, c = points(i)[read(p['indices'], 1).reshape(-1, 3)].transpose(1, 0, 2)
            norm = np.cross(b-a, c-a)
            pick = (norm[:, 1] > .075) & (np.linalg.norm(norm, axis=1) < .078)
            # Pull the midpoint of the front edge back to the row centre.
            tri = np.stack((a[pick], b[pick], c[pick]), axis=1)
            other = np.roll(tri, -1, axis=1)
            edge = np.linalg.norm(tri-other, axis=2)
            front = ((tri+other)*.5)[np.arange(len(tri)),abs(edge-.387).argmin(axis=1)]
            seats.append(front)
        anchors = np.concatenate(seats)
        assert len(anchors) == 32968
        heights = np.unique(anchors[:, 1].round(1))
        assert len(heights) == 46
        rows = [anchors[anchors[:, 1].round(1) == h] for h in heights]
        profile = [(float(np.median(np.abs(row[np.abs(row[:, 2]) < 8, 0])))-CX,
                    float(np.median(row[:, 1]))) for row in rows]
        # Some aisle-only rows have no seats along the centre strip.
        for i, (radius, y) in enumerate(profile):
            if not math.isfinite(radius) or abs(radius-(3.95+i*.79355)) > .10:
                profile[i] = (3.95+i*.79355, y)
        roof = np.vstack((points(190), points(191)))
        return rows, profile, (roof[:, 1].min(), roof[:, 1].max(), roof[:, 0].max()-CX)


def bake(source, target):
    rows, profile, (lip, crown, outer) = survey(source)
    native = (target / 'Assets/PlayerX').is_dir()
    rng = random.Random(21767)
    chunks = []
    # Faces are private, flat-lit quads. Group by sector and roof so a near
    # camera cut never toggles the opposite grandstand or the game surface.
    sides = [(0, -1), (1, 0), (0, 1), (-1, 0)]
    shirts = [0x273440, 0xd4a933, 0xdecfab, 0x364950, 0xc39539, 0x405e67, 0x738a8d]
    for sector in range(8):
        nx, nz = sides[sector//2]
        corner = sector % 2
        tx, tz = -nz, nx
        half = CX if nz else CZ
        steps = 18 if corner else (20 if nz else 14)
        # One radial strip between consecutive directions.
        def point(u, r, h):
            v = u / steps
            if corner:
                a = v * math.pi/2
                return ((nx+tx)*CX+r*(nx*math.cos(a)+tx*math.sin(a)), h,
                        (nz+tz)*CZ+r*(nz*math.cos(a)+tz*math.sin(a)))
            return (nx*(CX+r)+tx*half*(2*v-1), h, nz*(CZ+r)+tz*half*(2*v-1))

        def face(a, b, c, d, colour):
            tiles.append((*a, *b, *c, *d))
            shades.append(colour)

        def strip(u, v, r, y, R, Y, colour):
            face(point(u,r,y), point(v,r,y), point(v,R,Y), point(u,R,Y), colour)

        def flush(roof):
            if not tiles:
                return
            pos = np.rint(np.array(tiles)*100).astype('<i2')
            colours = np.array(shades, dtype='>u4').view('u1').reshape(-1,4)[:,1:]
            for first in range(0,len(pos),16000):
                stop = first+16000
                p = pos[first:stop]
                # cm, channel-major with horizontal deltas for fast gzip.
                delta = np.diff(p, axis=0, prepend=np.zeros((1,12),dtype='<i2')).astype('<i2')
                chunks.append(struct.pack('<BBH',sector,roof,len(p))+
                              delta.T.tobytes()+colours[first:stop].tobytes())
            tiles.clear()
            shades.clear()

        tiles, shades = [], []
        for i in range(steps):
            strip(i,i+1,3.55,-.05,3.55,1.14,0x39464c)
            strip(i,i+1,3.51,1.14,3.51,1.23,0xa0aaad)
            for k,(rad,y) in enumerate(profile):
                base = y-.36
                end = profile[k+1][1]-.36 if k<45 else 19.7
                strip(i,i+1,rad-.38,base,rad+.416,base,0x758087 if k < 17 else 0x69757a)
                strip(i,i+1,rad+.416,base,rad+.416,end,0x46525b)
                if i%3==1:
                    # Bright paired edges of the original stair aisles.
                    u = .5/(rad*math.pi/2/steps if corner else 2*half/steps)
                    if u < .46:
                        strip(i+.5-u,i+.5+u,rad-.36,base+.01,rad+.39,base+.01,0xdaa923)
                        strip(i+.5-u,i+.5+u,rad+.406,base,rad+.406,end,0xc59418)
            strip(i,i+1,40.15,18.55,40.15,24.02,0x384750)
            strip(i,i+1,40.04,20.2,40.04,23.2,0x293740)
            strip(i,i+.055,39.97,18.55,39.97,24.06,0x869395)
            for r,h in [(13.6,6.1),(28,13.2),(40,23.7)]:
                strip(i,i+1,r,h,r,h+.16,0x9ca8a7)
                strip(i,i+1,r,h+.16,r,h+.48,0x354751)
            if not corner and i%4==1:
                for r,y in [(13.7,5.02),(28.15,12.25)]:
                    strip(i+.18,i+.82,r,y-.62,r,y+1.3,0x14222a)
                    strip(i+.13,i+.87,r-.02,y+1.3,r-.02,y+1.52,0xa8b5b4)
        # Glazed press gallery above the two dugouts.
        if (nx,nz)==(0,1) and not corner:
            # Two shelters flank the central player entrance.
            for lo,hi in [(7.19,9.78),(10.22,12.81)]:
                strip(lo,hi,.3,.04,2.4,.04,0x54636a)
                strip(lo,hi,2.4,.04,2.4,1.56,0x586972)
                strip(lo,hi,.22,1.7,2.4,1.56,0x93a0a5)
                strip(lo,hi,.2,1.58,.22,1.7,0x26373e)
                for post in (lo,hi):
                    strip(post,post+.018,.25,0,.25,1.7,0x43525b)
                strip(lo,hi,1.25,.4,1.75,.4,0x283941)
                strip(lo,hi,1.75,.4,1.75,1,0x3f515a)
            for i in range(-10,10):
                u=steps/2+i*.45
                strip(u,u+.45,19.84,7.85,19.84,12.9,0x25363f)
                strip(u,u+.435,19.77,9.61,19.77,12.41,0x506875 if i%3 else 0x435b66)
                strip(u,u+.45,19.73,12.41,19.73,12.6,0xc0c6c1)
        for k,row in enumerate(rows):
            x, _, z = row.T
            dx, dz = x-np.clip(x,-CX,CX), z-np.clip(z,-CZ,CZ)
            near = (dx*nx+dz*nz)>0
            tang = dx*tx+dz*tz
            selected = near & ((tang>0) if corner else (tang==0))
            order = np.argsort((x*tx+z*tz)[selected])
            for ordinal, index in enumerate(np.where(selected)[0][order]):
                px,y,pz = row[index]
                ox,oz = dx[index],dz[index]
                length = math.hypot(ox,oz)
                ox,oz = ox/length,oz/length
                def seat(a,b,d):
                    return (px-oz*a+ox*d,y+b,pz+ox*a+oz*d)
                # The smaller native practice ground groups adjacent chairs.
                if native and (ordinal % 2 or k % 2):
                    continue
                w=.42 if native else .215
                back=.66 if native else .36
                def panel(w0,w1,b,h,d,D,col):
                    face(seat(-w0,b,d),seat(w0,b,d),seat(w1,h,D),seat(-w1,h,D),col)
                tone=0xd6d9d4 if k<19 else 0xb9c2c2
                occupied = rng.random() < (.43 if k<14 else .32)
                if not occupied or not native:
                    panel(w,w*.92,0,back,.38,.43,tone if rng.random()>.13 else 0x9eaeb1)
                    if not native:
                        panel(w*.91,w,0,0,.01,.38,0x939fa1)
                if occupied:
                    panel(w*.72,w,0,back*1.52,.04,.16,rng.choice(shirts))
                    panel(w*.42,w*.45,back*1.52,back*2.00,.15,.17,0xb88b6d if index%3 else 0x825c48)
                    panel(w*.46,w*.33,back*1.92,back*2.13,.14,.16,0x302a28)
        flush(0)
        # Annular canopy, translucent inner band represented by a cool opaque
        # underside. Include all braces and edge lights in the same cut.
        for i in range(steps):
            strip(i,i+1,4.92,lip,12.22,25.68,0xabbec5)
            strip(i,i+1,4.92,lip-.18,4.92,lip,0x62747d)
            strip(i,i+1,12.22,25.68,outer,crown,0xd5d4c7 if i%2 else 0xc7c8bb)
            strip(i,i+1,outer,crown-.65,outer,crown,0x8799a0)
            for d in [7,12,22,32,40]:
                h=lip+.055*(d-5)-.28
                strip(i,i+1,d,h-.13,d,h,0x4a5559)
            # Tapered steel lattice, cantilevered from the rear pier.
            for d in range(5,45,4):
                h=lip+(d-5)*.055-.12
                low=h-.13-(d-5)*.06
                strip(i,i+.027,d,h,d+4,h+.22,0x455158)
                strip(i,i+.027,d,low,d+4,low-.02,0x53626b)
                strip(i,i+.025,d,low,d+4,h+.18,0x5e6a71)
                strip(i,i+.022,d,h,d+4,low,0x65727a)
            strip(i,i+.085,40.21,23.95,41.1,27.1,0x687579)
            if i%2==0:
                strip(i+.12,i+.87,10.8,24.44,11.06,24.99,0x35414b)
                for k in range(6):
                    a=i+.14+k*.119
                    strip(a,a+.097,10.76,24.53,10.94,24.90,0xfffae7)
        flush(1)
    raw = b'PXB1'+struct.pack('<I',len(chunks))+b''.join(chunks)
    data = gzip.compress(raw, 9, mtime=0)
    print('chunks',len(chunks),'triangles',sum((len(x)-4)//27*2 for x in chunks),'bytes',len(data))
    if native:
        (target/'Assets/PlayerX/Resources/ModernStand.bytes').write_bytes(data)
    else:
        (target/'src/lib/playerx/modern.pxb').write_bytes(data)


if __name__ == '__main__':
    bake(Path(sys.argv[1]),Path(sys.argv[2]))
