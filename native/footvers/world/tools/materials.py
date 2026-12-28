"""Generate the shared 4096² district atlas from local metric geometry.

The daylight, pavement, façades, windows and seats are original illustrations.
No photographs or private positions enter this build. UVs count down from
the upper left of the JPEG. Borders keep mip levels away from adjacent tiles.
"""
import math
import cv2 as cv
import numpy as np
import daylight

SIZE = 4096
GROUND = 3072
GUTTER = 12
WHITE = (4030, 4040)
LEAVES = (3584, 3584, 352, 512)
PITCH_TILE = (0, 3072, 1536, 1024)
PRACTICE = (3936, 3584, 160, 240)
ROOF = (1536, 3072, 1024, 512)
CANOPY = (1536, 3584, 1024, 512)
SCREEN = (2560, 3072, 1024, 512)
FLOOD = (3584, 3072, 512, 512)
TRACK = (2560, 3584, 1024, 512)
FACES = [(3072, 512 * i, 1024, 512) for i in range(4)]
COLONNADE = (3072, 2048, 1024, 512)
SEATS = (3072, 2560, 1024, 512)


def tile(rect, u, v):
    x, y, w, h = rect
    return (x + GUTTER + (w - 2*GUTTER)*u, y + GUTTER + (h - 2*GUTTER)*v)


def ground(x, y):
    return tile((0, 0, GROUND, GROUND), .5 + x/1400, .5 - y/1400)


def pixels(points):
    return np.rint([ground(x, y) for x, y in points]).astype('int32')


def rgb(image):
    return np.clip(image, 0, 255).astype('uint8')


def field(rng, w, h, scale, amplitude):
    samples = rng.normal(0, amplitude, (max(2, h//scale), max(2, w//scale))).astype('float32')
    return cv.resize(samples, (w, h), interpolation=cv.INTER_CUBIC)


def grain(rng, w, h, variation):
    return sum(field(rng, w, h, scale, weight) for scale, weight in variation)


def building(rng, style):
    # Each façade covers six bays across two floors. Inset balconies, glass,
    # railings, cooling units and blinds are baked into the surface, not pins.
    body = [(214, 208, 192), (179, 170, 162), (191, 170, 140), (155, 175, 188)][style]
    face = np.full((512, 1024, 3), body, dtype=np.uint8)
    for row in range(2):
        top = 12 + row * 244
        face[top:top+42] = rgb(np.linspace(.47, 1, 42)[:, None, None] * np.array(body))
        for col in range(6):
            x = 26 + col * 166
            y = top + 44
            wide = style in (0, 3) or col % 3 == 2
            left, right = (x, x+137) if wide else (x+21, x+114)
            face[y-7:y+144, left-6:right+6] = (65, 66, 75)
            face[y-5:y+141, left-2:right+4] = (230, 219, 194)
            face[y:y+139, left:right] = (25, 30, 42)
            lit = rng.random() < (.48 if style in (0, 2) else .27)
            base = rng.choice([(255, 190, 103), (255, 217, 153), (251, 156, 80)]) if lit else (
                rng.choice([(68, 87, 107), (48, 57, 78), (74, 87, 104), (32, 46, 65)]))
            window = np.linspace(1.21, .53, 130)[:, None, None] * base
            face[y+4:y+134, left+5:right-4] = rgb(window)
            if lit:
                for i in range(10, right-left-10, 7):
                    face[y+7:y+130, left+i:left+i+3] = rgb(window[3:-4] * .86)
            else:
                face[y+18:y+30, left+4:right-4] = rgb(window[14:26] * 1.24)
                # Sky and the broken roofline opposite, reflected across the
                # mullions rather than another uniform sheet of blue.
                glass = face[y+4:y+134, left+5:right-4]
                pane = np.arange(glass.shape[1])
                horizon = 53 + ((pane + col*14)//27*17 + row*35 + col*19) % 40
                reflection = (np.arange(130)[:, None] < horizon[None, :])
                glass[reflection] = rgb(glass[reflection]*.82 + [42, 48, 57])
                glass[~reflection] = rgb(glass[~reflection]*.79)
                if (style+col+row) % 3 == 0:
                    glass[:39] = (162, 162, 151)
                    glass[0:39:5] = (106, 105, 100)
            face[y+3:y+135, (left+right)//2-2:(left+right)//2+3] = (35, 40, 49)
            face[y+31:y+35, left:right] = (27, 35, 50)
            if wide:
                face[y+105:y+110, x-6:x+143] = (58, 60, 67)
                face[y+106:y+107, x-6:x+143] = (240, 218, 180)
                for i in range(-4, 143, 13):
                    face[y+109:y+152, x+i:x+i+3] = (53, 55, 62)
                face[y+151:y+178, x-7:x+143] = (120, 110, 97)
                face[y+151:y+163, x-7:x+143] = (231, 218, 201)
            elif rng.random() < .34:
                face[y+159:y+193, x+85:x+143] = (92, 83, 80)
                face[y+154:y+186, x+83:x+140] = (222, 212, 196)
                cv.circle(face, (x+100, y+170), 12, (90, 92, 92), -1)
        face[top+225:top+231] = (85, 77, 74)
        face[top+231:top+237] = (236, 225, 214)
    return rgb(face + grain(rng, 1024, 512, [(1, 5), (24, 3)])[:, :, None])


def flood():
    y, x = np.indices((512, 512))
    d = np.hypot((x-6) % 100 - 50, (y-6) % 100 - 50)
    return rgb(28 + (235 * np.exp(-np.power(d/37, 4)))[:, :, None] * [1.32, 1.25, 1.11])


def stadium_screen():
    # Static stadium identity on the end boards. Keep commercial content in
    # the independently expiring, permission-checked native map layer.
    screen = np.full((512,1024,3), (18,23,31), np.uint8)
    gold = (251,194,44)
    for x in range(-400,1300,52):
        cv.line(screen,(x,495),(x+380,15),(35,40,47),13)
    for y in (35,461):
        screen[y:y+13,26:998] = gold
    for label,scale,y,weight,shade in [('FOOTVERS',5.0,265,14,(255,255,255)),('W O R L D',2.4,371,7,gold)]:
        width=cv.getTextSize(label,cv.FONT_HERSHEY_DUPLEX,scale,weight)[0][0]
        cv.putText(screen,label,((1024-width)//2,y),cv.FONT_HERSHEY_DUPLEX,scale,shade,weight,cv.LINE_AA)
    screen[::5] = screen[::5]//2
    return screen


def stadium(rng):
    # Folded metal, fasteners, trusses and translucent amber concourse windows.
    y, x = np.indices((512, 1024))
    sheet = grain(rng, 1024, 512, [(1, 3), (40, 5), (160, 9)])
    sheet += 11 * np.sin(.51*x) + 4*np.sin(.10*x)
    sheet[(x % 171) < 6] -= 47
    sheet[(y % 252) < 5] -= 43
    sheet[y > 474] -= 45
    canopy = rgb(232 + sheet[:, :, None] * np.array([.92, .99, 1.1]))
    wall = np.full((512, 1024, 3), [45, 50, 59], dtype=np.uint8)
    wall[302:314] = (197, 194, 187)
    for x0 in range(12, 1000, 124):
        wall[86:296, x0:x0+109] = (12, 21, 28)
        wall[345:491, x0:x0+109] = (18, 30, 43)
        for z, h in ((101, 175), (346, 138)):
            for offset in range(5, 104, 35):
                light = rng.choice([[250, 178, 71], [255, 225, 169], [74, 76, 80], [41, 54, 68]])
                wall[z:z+h, x0+offset:x0+offset+31] = rgb(np.linspace(1.37, .4, h)[:, None, None]*light)
        wall[109:140, x0:x0+105] = (27, 37, 41)
        wall[173:182, x0:x0+109] = (20, 32, 42)
        wall[376:382, x0:x0+109] = (15, 23, 31)
        wall[83:298, x0+104:x0+118] = (125, 114, 100)
    seats = np.full_like(wall, [56, 61, 65])
    for row in range(10):
        for col in range(22):
            top, left = 11 + row*49, 12 + col*45
            gold = row in (2, 3, 8) or (row in (1, 4, 7) and rng.random() < .28)
            base = np.array((248, 182, 53) if gold else (55, 66, 83)) * rng.uniform(.87, 1.14)
            seats[top+4:top+48, left:left+43] = (21, 25, 34)
            seats[top+4:top+45, left+3:left+40] = rgb(np.linspace(1.05, .43, 41)[:, None, None]*base)
            seats[top+5:top+9, left+5:left+37] = rgb(base * 1.28)
            seats[top+10:top+13, left+13:left+30] = (29, 29, 28)
            seats[top+15:top+42, left+7:left+35] = rgb(np.linspace(.62, 1.13, 27)[:, None, None]*base)
    return canopy, wall, seats


def materials(atlas, rng):
    def put(rect, artwork):
        x, y, w, h = rect
        atlas[y:y+h, x:x+w] = artwork
        panel = atlas[y:y+h, x:x+w]
        # Duplicate inset edge texels for the first mip levels.
        b = GUTTER
        panel[:b] = panel[b]
        panel[-b:] = panel[-b-1]
        panel[:, :b] = panel[:, b:b+1]
        panel[:, -b:] = panel[:, -b-1:-b]

    for index, rect in enumerate(FACES):
        put(rect, building(rng, index))
    roof, wall, seats = stadium(rng)
    put(CANOPY, roof)
    put(COLONNADE, wall)
    put(SEATS, seats)
    put(FLOOD, flood())
    noise = grain(rng, 1024, 512, [(1, 6), (17, 7), (80, 11)])
    y, x = np.indices((512, 1024))
    edge = np.minimum.reduce([x, y, 1023-x, 511-y])
    joints = ((x % 123) < 2) | ((y % 124) < 3)
    roof = 215 + noise - 96*np.exp(-edge/32) - 31*joints
    roof += 20 * (edge < 22) - 66*((edge >= 22) & (edge < 28))
    put(ROOF, rgb(roof[:, :, None] * [1., .98, .93]))
    put(SCREEN, stadium_screen())
    leaves = grain(np.random.default_rng(116),352,512,[(2,18),(6,25),(19,34),(68,17)])
    put(LEAVES, rgb((180+leaves)[:, :, None]*[1.,1.,.92]))
    rubber = 223 + noise - 5*np.cos(x/22)
    rubber += grain(np.random.default_rng(832), 1024, 512, [(1, 13), (24, 6)])
    put(TRACK, rgb(rubber[:, :, None] * [1.01, .98, .93]))
    y, x = np.indices((1024, 1536), dtype='float32')
    turf = grain(rng, 1536, 1024, [(1, 16), (4, 7), (15, 5), (84, 6)])
    # Fine overlapping mower runs and cross-cut bands, with a warmer,
    # rougher patch around each goal and both penalty marks.
    run = np.minimum((x-65)%88, 88-(x-65)%88)
    turf += 6*np.tanh(3*np.sin((y-512)*math.pi/82)) + 2*np.sin(y*.22) - 13*np.exp(-run**2/10)
    turf -= 14*((x/768-1)**2 + (y/512-1)**2)
    wear = np.exp(-((y-512)**2/3450 + (abs(x-768)-680)**2/2200))
    wear += .47*np.exp(-((y-512)**2/700 + (abs(x-768)-553)**2/480))
    wear += .23*np.exp(-((x-768)**2 + (y-512)**2)/11000)
    wear *= np.clip(.91 + grain(rng,1536,1024,[(1,.26),(7,.22)]),0,1.35)
    grass = rgb((228+turf)[:, :, None]*[.84, 1., 1.08] + wear[:,:,None]*[106,-30,29])
    put(PITCH_TILE, grass)
    put(PRACTICE, cv.resize(grass, (PRACTICE[2],PRACTICE[3]),interpolation=cv.INTER_AREA))


class Lighting:
    """One reproducible light field for roofs, streets, sidewalks and trees."""

    def __init__(self):
        self.dark = np.zeros((GROUND, GROUND), np.uint8)
        self.light = np.zeros_like(self.dark)
        self.occlusion = np.zeros_like(self.dark)
        self.asphalt = np.zeros_like(self.dark)
        self.wear = np.zeros_like(self.dark)
        self.venue = None

    def contact(self, polygon):
        cv.polylines(self.occlusion, [pixels(polygon.exterior.coords)], True, 113, 6, cv.LINE_AA)

    def pavement(self, line, width):
        # Generate one kerb mask for the whole network, so crossing roads
        # share a continuous worn surface at their junctions.
        scale = (GROUND - 2*GUTTER) / 1400
        cv.polylines(self.asphalt, [pixels(line.coords)], False, 255,
                     max(1, round(width*scale)-1), cv.LINE_AA)
        if width >= 6:
            for side in (-1, 1):
                for wheel in (-.77, .77):
                    path = line.offset_curve(side*width*.234 + wheel, join_style=3)
                    if path.geom_type == 'LineString' and not path.is_empty:
                        cv.polylines(self.wear, [pixels(path.coords)], False, 28, 1, cv.LINE_AA)

    def shadow(self, polygon, value=96):
        cv.fillPoly(self.dark, [pixels(polygon)], value)

    def pool(self, point, metres, value=160):
        centre = tuple(pixels([point])[0])
        cv.circle(self.light, centre, max(1, round(2.18*metres)), value, -1)

    def bake(self, payload):
        rng = np.random.default_rng(411)
        atlas = np.full((SIZE, SIZE, 3), 255, np.uint8)
        materials(atlas, rng)
        noise = grain(rng, GROUND, GROUND, [(1, 6), (3, 4), (20, 5), (96, 8)])
        shade = cv.GaussianBlur(self.dark, (13, 13), 2).astype('float32')
        shade += cv.GaussianBlur(self.occlusion, (23, 23), 4).astype('float32')
        noise -= cv.GaussianBlur(self.wear, (3, 3), .65)
        kerb = cv.morphologyEx(self.asphalt, cv.MORPH_GRADIENT, np.ones((3,3), np.uint8))
        noise -= kerb.astype('float32') * .14
        glow = cv.GaussianBlur(self.light, (49, 49), 9).astype('float32')
        glow += cv.GaussianBlur(self.light, (11, 11), 2).astype('float32') * .35
        noise += 4 * np.sin(np.arange(GROUND, dtype='float32') * .24)
        for channel, (base, shadow, weight) in enumerate(((194, .50, 1.24), (193, .43, .73), (198, .34, .27))):
            atlas[:GROUND, :GROUND, channel] = rgb(base + noise + glow*weight - np.minimum(shade, 114)*shadow)
        faces = daylight.casters(payload)
        centre, axis, span = self.venue
        daylight.bake(atlas, faces, (0,0,GROUND,GROUND), (0,0), (1,0), (1400,-1400),
                      .18, (.42,.34,.22), GUTTER)
        daylight.bake(atlas, faces, TRACK, centre, (1,0), (206,206),
                      .15, (.47,.38,.26), GUTTER)
        daylight.bake(atlas, faces, PITCH_TILE, centre, axis, span,
                      .41, (.45,.34,.19), GUTTER)
        # cv encodes BGR. JPEG storage and both native decoders operate in sRGB.
        ok, data = cv.imencode('.jpg', atlas[:, :, ::-1],
                                [cv.IMWRITE_JPEG_QUALITY, 90, cv.IMWRITE_JPEG_OPTIMIZE, 1])
        if not ok:
            raise RuntimeError('district atlas encoding failed')
        return data.tobytes()
