"""Pack the supplied PlayerX pair in ankle space. Run on a reviewed local GLB.
The native skinned mesh includes both feet. Only one copy of their mirror-
symmetric data is stored, along with the original embedded sRGB JPEG.
"""
import argparse
from hashlib import sha256
import json
from pathlib import Path
import struct

SOURCE = 'ce4455b4e8cd7dc1b94c5a34e0ce7ff407fb5c807446ffa1db65f2934c7e62fe'
DEST = Path(__file__).resolve().parents[1] / 'Assets/PlayerX/Resources/Footballer'


def bake(source):
    raw = source.read_bytes()
    if sha256(raw).hexdigest() != SOURCE:
        raise ValueError('Expected the reviewed PlayerX-Boots.glb pair')
    length = struct.unpack_from('<I', raw, 12)[0]
    doc = json.loads(raw[20:20+length])
    data = raw[28+length:]

    def view(index):
        record = doc['bufferViews'][index]
        start = record['byteOffset']
        return data[start:start+record['byteLength']]

    def read(index, fmt):
        return list(struct.iter_unpack('<'+fmt, view(doc['accessors'][index]['bufferView'])))

    points, normals, uv, faces = read(0,'fff'), read(1,'fff'), read(2,'ff'), read(3,'HHH')
    reflect = lambda p: [(-x,y,z) for x,y,z in p]
    if (read(4,'fff') != reflect(points) or read(5,'fff') != reflect(normals) or
            read(6,'HHH') != [(a,c,b) for a,b,c in faces] or
            doc['meshes'][1]['primitives'][0]['attributes']['TEXCOORD_0'] != 2):
        raise ValueError('The two source shoes must be exact reflections with shared UVs')
    payload = bytearray(struct.pack('<4sHH', b'PXB1', len(points), len(faces)))
    for point, normal, (u,v) in zip(points, normals, uv):
        payload.extend(struct.pack('<8h', *(round(x*10000) for x in point),
                                   *(round(n*32767) for n in normal),
                                   round(u*16384), round((1-v)*16384)))
    for face in faces:
        payload.extend(struct.pack('<3H', *face))
    (DEST / 'playerx-boot-mesh.bytes').write_bytes(payload)
    (DEST / 'playerx-boot.jpg').write_bytes(view(doc['images'][0]['bufferView']))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    bake(parser.parse_args().source)
