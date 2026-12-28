"""Reproduce the geometry QA render on Linux with EGL, ModernGL, NumPy and FFmpeg.
This is the bundled map in isolation, not a simulator or a device screenshot.
"""
from pathlib import Path
import argparse
import hashlib
import json
import math
import struct
import subprocess

ROOT = Path(__file__).resolve().parents[1]
HEADER = struct.Struct('<4sI5d')
POINT = struct.Struct('<fffBBBB')


def validate():
    data = (ROOT / 'assets/limassol.fvw').read_bytes()
    source = json.loads((ROOT / 'provenance.json').read_text())
    magic, count, *datum = HEADER.unpack_from(data)
    if (magic != b'FVW1' or datum != [34.7013, 33.023, 110940., 91620., 700.]
            or count != source['vertices'] or not 0 < count <= 600000 or count % 3
            or len(data) != HEADER.size + count * POINT.size
            or hashlib.sha256(data).hexdigest() != source['mesh_sha256']):
        raise ValueError('bad district header, version or provenance')
    payload = data[HEADER.size:]
    stands, centre = 0, False
    for x, y, z, r, g, b, a in POINT.iter_unpack(payload):
        if not (abs(x) <= 700.001 and abs(y) <= 700.001 and -2 <= z <= 160 and a == 255):
            raise ValueError('invalid district vertex')
        if (r, g, b) == (248, 232, 191) and z > 9:
            stands |= (1 if x < -55 else 2 if x > 40 else 0)
        if abs(x+11) < 11 and abs(y+39) < 11 and (r, g, b) == (238, 255, 228):
            centre = True
    if stands != 3 or not centre:
        raise ValueError('missing stadium landmarks')
    print(f'Validated {count//3:,} triangles around the Tsirion pitch')
    return payload


def render(payload, target, width):
    import moderngl
    import numpy as np
    height = width * 9 // 16
    gl = moderngl.create_standalone_context(backend='egl')
    program = gl.program(vertex_shader="""#version 330
        uniform mat4 camera;
        in vec3 position;
        in vec4 tint;
        out vec4 paint;
        void main() {
            gl_Position = camera * vec4(position,1);
            paint = tint;
        }
    """,fragment_shader="""#version 330
        in vec4 paint;
        out vec4 result;
        void main() { result=paint; }
    """)
    def unit(v):
        return v/np.linalg.norm(v)
    focus = np.array([-11., -39., 0.])
    eye = focus + np.array([202.,-192.,202.])
    forward = unit(focus-eye)
    right = unit(np.cross(forward,[0,0,1]))
    view = np.eye(4)
    view[:3,:3] = [right, np.cross(right,forward), -forward]
    view[:3,3] = view[:3,:3] @ -eye
    near, far = 4., 1800.
    k = 1 / math.tan(math.radians(21.))
    projection = np.array([[k*height/width,0,0,0],[0,k,0,0],
                           [0,0,-(far+near)/(far-near),-2*near*far/(far-near)],[0,0,-1,0]])
    program['camera'].write((projection@view).astype('f4').T.tobytes())
    mesh=gl.vertex_array(program,[(gl.buffer(payload),'3f 4f1','position','tint')])
    scene=gl.simple_framebuffer((width,height), samples=4)
    scene.use()
    gl.enable(moderngl.DEPTH_TEST)
    scene.clear(.05,.07,.08)
    mesh.render(moderngl.TRIANGLES)
    image=gl.simple_framebuffer((width,height))
    gl.copy_framebuffer(image,scene)
    # Burn in data provenance on every standalone map output.
    fs=width//96
    legend=(f"vflip,drawtext=text='TSIRION    /    LIMASSOL      •      3D MAP STUDY':fontcolor=white:"
            f"font='DejaVu Sans':fontsize={fs}:x={fs}:y={fs}:box=1:boxborderw={fs//2}:boxcolor=black@0.8,"
            f"drawtext=text='© OpenStreetMap contributors   •   www.openstreetmap.org/copyright   •   Estimated heights':"
            f"font='DejaVu Sans':fontsize={fs*3//4}:x={fs}:y=h-{fs*2}:fontcolor=white:box=1:boxborderw={fs//3}:boxcolor=black@0.8")
    subprocess.run(['ffmpeg','-nostdin','-v','error','-y','-f','rawvideo','-pixel_format','rgb24',
                    '-video_size',f'{width}x{height}','-i','pipe:0','-vf',legend,'-frames:v','1',
                    '-threads','2',str(target)],input=image.read(components=3,alignment=1),check=True)


if __name__ == '__main__':
    args=argparse.ArgumentParser()
    args.add_argument('--png',type=Path)
    args.add_argument('--width',type=int,choices=[1024,3840],default=3840)
    options=args.parse_args()
    mesh=validate()
    if options.png:
        render(mesh,options.png,options.width)
