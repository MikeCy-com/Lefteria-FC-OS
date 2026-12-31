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
    uv = (ROOT / 'assets/limassol.fvu').read_bytes()
    atlas = (ROOT / 'assets/limassol.jpg').read_bytes()
    if (len(uv) != 8 + count * 4 or uv[:8] != struct.pack('<4sI', b'FVU1', count)
            or hashlib.sha256(uv).hexdigest() != source['uv_sha256']
            or hashlib.sha256(atlas).hexdigest() != source['atlas_sha256']
            or atlas[:2] != b'\xff\xd8' or atlas[-2:] != b'\xff\xd9'):
        raise ValueError('bad district texture coordinates or atlas')
    import cv2 as cv
    import numpy as np
    image = cv.imdecode(np.frombuffer(atlas, np.uint8), cv.IMREAD_COLOR)
    if image is None or image.shape != (4096,4096,3):
        raise ValueError('expected 4096x4096 RGB')
    panorama = (ROOT / 'assets/sky.jpg').read_bytes()
    sky = cv.imdecode(np.frombuffer(panorama, np.uint8), cv.IMREAD_COLOR)
    if (sky is None or sky.shape != (1024,2048,3)
            or hashlib.sha256(panorama).hexdigest() != source['sky_sha256']):
        raise ValueError('bad district sky')
    return payload, uv[8:], image, sky


def draw(resource, width, view_name, offset=0., samples=4, read_depth=False):
    """Render bottom-up RGB in memory. An optional lateral baseline supports camera QA."""
    if read_depth and samples:
        raise ValueError('depth inspection requires single-sample rendering')
    payload, uv, atlas, sky = resource
    import moderngl
    import numpy as np
    height = width * 9 // 16
    gl = moderngl.create_standalone_context(backend='egl')
    program = gl.program(vertex_shader="""#version 330
        uniform mat4 camera;
        in vec3 position;
        in vec4 tint;
        in vec2 a_uv;
        out vec2 tex;
        out vec4 paint;
        void main() {
            gl_Position = camera * vec4(position,1);
            paint = tint;
            tex = a_uv;
        }
    """,fragment_shader="""#version 330
        in vec4 paint;
        in vec2 tex;
        uniform sampler2D diffuse;
        uniform float focus_depth;
        out vec4 result;
        void main() {
            vec4 colour=paint*texture(diffuse,tex);
            float haze=smoothstep(1.08,3.55,1./max(.2,gl_FragCoord.w*focus_depth));
            result=vec4(mix(colour.rgb,vec3(.76,.815,.85),haze),colour.a);
        }
    """)
    def unit(v):
        return v/np.linalg.norm(v)
    focus = np.array([-11., -39., 0.])
    if view_name == 'district':
        eye = focus + np.array([260.,-291.,213.])
    elif view_name == 'street':
        eye = np.array([-87., 57., 62.])
        focus = np.array([-158.,140.,6.])
    elif view_name == 'terrace':
        eye = focus + np.array([39.,-106.,47.])
        focus += np.array([0.,28.,-3.])
    elif view_name == 'grandstand':
        eye = focus + np.array([-51.,-96.,68.])
        focus += np.array([14.,6.,2.])
    elif view_name == 'touchline':
        eye = focus + np.array([-41.,-36.,10.])
        focus += np.array([4.,14.,6.])
    elif view_name == 'home':
        eye = focus + np.array([68.,24.,32.])
        focus += np.array([-16.,-15.,3.])
    elif view_name == 'turnstile':
        eye = focus + np.array([-28.,-74.,22.])
        focus += np.array([6.,15.,6.])
    elif view_name == 'crossing':
        eye = np.array([-144.,148.,22.])
        focus = np.array([-170.,216.,3.])
    elif view_name == 'sideline':
        eye = focus + np.array([-39.,-39.,24.])
        focus += np.array([3.,14.,3.])
    elif view_name == 'boulevard':
        eye = np.array([-135.,103.,22.])
        focus = np.array([-170.,145.,6.])
    elif view_name == 'avenue':
        eye = np.array([-124.,95.,37.])
        focus = np.array([-164.,144.,8.])
    else:
        eye = focus + np.array([170.,-186.,154.])
    # Match the normalized clip depth of the Android renderer. Off-axis
    # camera offsets used for triangulation leave the focal depth unchanged.
    program['focus_depth'].value = float(np.linalg.norm(focus-eye))
    forward = unit(focus-eye)
    right = unit(np.cross(forward,[0,0,1]))
    eye += offset*right
    view = np.eye(4)
    view[:3,:3] = [right, np.cross(right,forward), -forward]
    view[:3,3] = view[:3,:3] @ -eye
    near, far = 4., 1800.
    k = math.sqrt(3)*width/height if view_name == "street" else 1 / math.tan(math.radians(21.))
    projection = np.array([[k*height/width,0,0,0],[0,k,0,0],
                           [0,0,-(far+near)/(far-near),-2*near*far/(far-near)],[0,0,-1,0]])
    program['camera'].write((projection@view).astype('f4').T.tobytes())
    tex = gl.texture((4096,4096),3,atlas[:,:,::-1].tobytes())
    tex.repeat_x = tex.repeat_y = False
    tex.build_mipmaps()
    tex.filter = (moderngl.LINEAR_MIPMAP_LINEAR, moderngl.LINEAR)
    tex.use(0)
    program['diffuse'].value = 0
    coords = np.frombuffer(uv, '<u2').astype('f4')/65535.
    mesh = gl.vertex_array(program, [(gl.buffer(payload),'3f 4f1','position','tint'),
                                     (gl.buffer(coords),'2f','a_uv')])
    scene=gl.simple_framebuffer((width,height), samples=samples)
    scene.use()
    gl.enable(moderngl.DEPTH_TEST)
    scene.clear(.76,.815,.85)
    mesh.render(moderngl.TRIANGLES)
    # Same unit rays as the phone camera. Fill uncovered samples at the
    # far plane so neither the measured depth nor the district changes.
    backdrop = gl.program(vertex_shader="""#version 330
        uniform mat3 rays;
        in vec2 ndc;
        out vec3 direction;
        void main(){ direction=rays*vec3(ndc,1.); gl_Position=vec4(ndc,1.,1.); }
    """,fragment_shader="""#version 330
        in vec3 direction;
        uniform sampler2D sky;
        out vec4 result;
        void main(){
            vec3 d=normalize(direction);
            vec2 uv=vec2(0.5+atan(d.x,d.y)*0.15915494,0.5-asin(clamp(d.z,-1.,1.))*0.31830989);
            result=texture(sky,uv);
        }
    """)
    background = gl.texture((2048,1024),3,sky[:,:,::-1].tobytes())
    background.repeat_y = False
    background.use(1)
    backdrop['sky'].value = 1
    rays = np.array([right/projection[0,0],view[1,:3]/projection[1,1],forward])
    backdrop['rays'].write(rays.astype('f4').tobytes())
    corners = gl.buffer(np.asarray([-1,-1,3,-1,-1,3],dtype='f4').tobytes())
    gl.depth_func = '<='
    gl.vertex_array(backdrop, [(corners,'2f','ndc')]).render(moderngl.TRIANGLES)
    image=scene
    if samples:
        image=gl.simple_framebuffer((width,height))
        gl.copy_framebuffer(image,scene)
    rgb=image.read(components=3,alignment=1)
    if read_depth:
        # The synthetic calibration pass needs the optical-axis distance to
        # the nearest visible surface in the original upper-left image frame.
        raw = scene.read(attachment=-1, components=1, dtype='f4', alignment=1)
        depth = np.frombuffer(raw, np.float32).reshape(height, width)[::-1]
        depth = near * far / (far - depth * (far - near))
    gl.release()
    return (rgb, depth) if read_depth else rgb


def render(resource, target, width, view_name):
    height = width * 9 // 16
    rgb = draw(resource, width, view_name)
    # Burn in data provenance on every standalone map output.
    fs=width//96
    legend=(f"vflip,drawtext=text='TSIRION    /    LIMASSOL      •      FOOTVERS WORLD':fontcolor=white:"
            f"font='DejaVu Sans':fontsize={fs}:x={fs}:y={fs}:box=1:boxborderw={fs//2}:boxcolor=black@0.8,"
            f"drawtext=text='© OpenStreetMap contributors   •   www.openstreetmap.org/copyright   •   Illustrative detail':"
            f"font='DejaVu Sans':fontsize={fs*3//4}:x={fs}:y=h-{fs*2}:fontcolor=white:box=1:boxborderw={fs//3}:boxcolor=black@0.8")
    subprocess.run(['ffmpeg','-nostdin','-v','error','-y','-f','rawvideo','-pixel_format','rgb24',
                    '-video_size',f'{width}x{height}','-i','pipe:0','-vf',legend,'-frames:v','1',
                    '-threads','2',str(target)],input=rgb,check=True)


if __name__ == '__main__':
    args=argparse.ArgumentParser()
    args.add_argument('--png',type=Path)
    args.add_argument('--width',type=int,choices=[1024,3840],default=3840)
    args.add_argument('--view',choices=['stadium','district','terrace','street','grandstand','avenue','sideline','boulevard','turnstile','crossing','touchline','home'],
                      default='stadium')
    options=args.parse_args()
    mesh=validate()
    if options.png:
        render(mesh,options.png,options.width,options.view)
