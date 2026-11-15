"""Reproducible Vintage Story Kraken: native shape, UV atlas layout and animations.
Run with Python 3 (standard library only). Coordinates use 16 model units per block.
"""
import json, math, random
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "assets/seamonsters/shapes/entity/kraken.json"
LENGTHS = [5, 4.5, 4, 3.5, 3]
WIDTHS = [2.2, 1.8, 1.35, .95, .55]
FACES = ["north", "east", "south", "west", "up", "down"]
UV_SPACE = 2048
TEXEL_SIZE = {"skin": 2048, "underside": 512, "sucker": 512, "beak": 512, "eye": 512}
TEXELS_PER_BLOCK = {"skin": 24, "underside": 14, "sucker": 36, "beak": 28, "eye": 32}
EYE_GLOW = 224
SKIN_MARKER = 1


def vector(v): return [round(x * 16, 4) for x in v]


def box(name, lo, hi, texture="skin", children=None, pivot=None, rx=0, ry=0, rz=0, faces=FACES):
    item = {"name": name, "from": vector(lo), "to": vector(hi), "rotationOrigin": vector(pivot or lo),
            "faces": {f: {"texture": "#" + texture} for f in faces}}
    if rx: item["rotationX"] = round(rx, 3)
    if ry: item["rotationY"] = round(ry, 3)
    if rz: item["rotationZ"] = round(rz, 3)
    if children: item["children"] = children
    return item


def group(name, at, children, rx=0, ry=0, rz=0):
    return box(name, at, at, children=children, pivot=at, rx=rx, ry=ry, rz=rz, faces=[])


def lerp(a, b, t): return a + (b - a) * t


def sample(table, s):
    for (s0, *a), (s1, *b) in zip(table, table[1:]):
        if s <= s1:
            t = (s - s0) / (s1 - s0)
            t = t * t * (3 - 2 * t)
            return [lerp(x, y, t) for x, y in zip(a, b)]
    return table[-1][1:]


# The body is one lofted sac: oral crown, the head carrying the eyes, a short neck and the
# great mantle swept back and up. Rings of facets follow a curved spine (y, z in blocks).
SPINE = [(0, -1.2, .8), (.14, .8, 1.0), (.3, 2.6, 1.0), (.45, 4.1, .2), (.62, 5.4, -1.3), (.8, 6.5, -3.1), (1, 7.1, -4.9)]
RADII = [(0, 3.9, 3.7), (.12, 4.9, 4.4), (.28, 5.2, 4.5), (.45, 5.0, 4.7), (.6, 5.0, 4.9),
         (.72, 4.7, 4.6), (.84, 3.7, 3.6), (.94, 2.3, 2.2), (1, .8, .8)]
RINGS, FACETS = 24, 22
EYE_RING = .27


def spine_point(s):
    return sample(SPINE, s)


def spine_tilt(s):
    y0, z0 = spine_point(max(0, s - .02))
    y1, z1 = spine_point(min(1, s + .02))
    return math.degrees(math.atan2(z1 - z0, y1 - y0))


def ellipse(rx, rz, t):
    point = (rx * math.sin(t), rz * math.cos(t))
    normal = math.degrees(math.atan2(math.sin(t) / rx, math.cos(t) / rz))
    return point, normal


def mantle():
    rings = []
    length = sum(math.dist(spine_point(i / 40), spine_point((i + 1) / 40)) for i in range(40))
    for k in range(RINGS):
        s = k / (RINGS - 1)
        y, z = spine_point(s)
        rx, rz = sample(RADII, s)
        height = length / (RINGS - 1) * 2.1
        thickness = min(1.35, rx * .6)
        facets = []
        for i in range(FACETS):
            t = (i + .5) * math.tau / FACETS
            (px, pz), normal = ellipse(rx, rz, t)
            (nx, nz), _ = ellipse(rx, rz, t + math.tau / FACETS)
            width = math.dist((px, pz), (nx, nz)) * 1.12
            faces = FACES if k >= RINGS - 2 else ["east", "south", "west", "up", "down"]
            facets.append(box(f"mantle-{k}-{i}", (px - width / 2, -height / 2, pz - thickness), (px + width / 2, height / 2, pz),
                              pivot=(px, 0, pz), ry=normal, faces=faces))
        # A solid core keeps the creases between rings from opening onto the hollow inside.
        if k < RINGS - 2:
            cx, cz = (rx - .4) / math.sqrt(2), (rz - .4) / math.sqrt(2)
            facets.append(box(f"mantle-core-{k}", (-cx, -height * .6, -cz), (cx, height * .6, cz),
                              "underside", faces=["north", "south", "east", "west"]))
        rings.append(group(f"mantle-ring-{k}", (0, y, z), facets, rx=spine_tilt(s)))
    # Where the spine bends back over the head, the rings fan open in front; half rings close the fold.
    for k, s in enumerate(x / 100 for x in range(27, 56, 2)):
        y, z = spine_point(s)
        rx, rz = sample(RADII, s)
        height = length / (RINGS - 1) * 1.6
        facets = []
        for i in range(FACETS // 2 - 1):
            t = (i - FACETS / 4 + 1) * math.tau / FACETS
            (px, pz), normal = ellipse(rx, rz, t)
            (nx, nz), _ = ellipse(rx, rz, t + math.tau / FACETS)
            width = math.dist((px, pz), (nx, nz)) * 1.12
            facets.append(box(f"fold-{k}-{i}", (px - width / 2, -height / 2, pz - 1.3), (px + width / 2, height / 2, pz - .01),
                              pivot=(px, 0, pz), ry=normal, faces=["east", "south", "west", "up", "down"]))
        rings.append(group(f"mantle-fold-{k}", (0, y, z), facets, rx=spine_tilt(s)))
    return rings


def head():
    parts = []
    y, z = spine_point(EYE_RING)
    rx, _ = sample(RADII, EYE_RING)
    ey, ez = .2, .5
    for side in (-1, 1):
        x = side * (rx - .62)
        eye = []
        def sx(a, b): return (x + side * a, x + side * b) if side > 0 else (x + side * b, x + side * a)
        # The eye sits nearly flush in a low, rounded bulge: crossed bars, never one square plate.
        for i, (half_y, half_z) in enumerate([(1.62, 1.55), (1.3, 1.95)]):
            x0, x1 = sx(-.9, .4)
            eye.append(box(f"lid-{side}-{i}", (x0, ey - half_y, ez - half_z), (x1, ey + half_y, ez + half_z)))
        for i, (half_y, half_z) in enumerate([(1.45, 1.3), (1.05, 1.78)]):
            x0, x1 = sx(-.5, .48)
            eye.append(box(f"eye-socket-{side}" + (f"-{i}" if i else ""), (x0, ey - half_y, ez - half_z), (x1, ey + half_y, ez + half_z), "beak"))
        x0, x1 = sx(-.3, .55)
        eye.append(box(f"eye-{side}", (x0, ey - 1.22, ez - 1.52), (x1, ey + 1.22, ez + 1.52), "eye"))
        x0, x1 = sx(-.2, .6)
        eye.append(box(f"pupil-{side}", (x0, ey - .22, ez - .95), (x1, ey + .22, ez + .95), "beak"))
        # Stepped lids over its four corners round the eye; a bare box would glare square.
        x0, x1 = sx(.2, .64)
        for cy in (-1, 1):
            for cz in (-1, 1):
                for i, (u, v) in enumerate([(.86, .42), (.62, .74), (.38, .9)]):
                    ys = sorted((ey + cy * 1.45, ey + cy * 1.22 * v))
                    zs = sorted((ez + cz * 1.75, ez + cz * 1.52 * u))
                    eye.append(box(f"eyelid-{side}-{cy}-{cz}-{i}", (x0, ys[0], zs[0]), (x1, ys[1], zs[1])))
        for i, (y0, y1, half_z, out) in enumerate([(1.3, 1.7, 1.75, .7), (1.4, 1.95, 1.2, .55)]):
            x0, x1 = sx(-.9, out)
            eye.append(box(f"brow-{side}" + (f"-{i}" if i else ""), (x0, ey + y0, ez - half_z), (x1, ey + y1, ez + half_z + .2)))
        for i, (along, height, lean, width) in enumerate([(-.8, 2.6, 18, .75), (.9, 1.8, 30, .58)]):
            base_x = x + side * .1
            eye.append(box(f"horn-{side}-{i}", (base_x - width / 2, ey + 1.7, ez + along), (base_x + width / 2, ey + 1.7 + height, ez + along + width),
                           pivot=(base_x, ey + 1.7, ez + along), rz=-side * lean,
                           children=[box(f"horn-{side}-{i}-tip", (width * .2, height - .1, width * .2), (width * .8, height + height * .5, width * .8),
                                         pivot=(width / 2, height, width / 2), rz=-side * 20)]))
        # Turned a little forward, so the eyes glare ahead as well as aside.
        parts.append(group(f"eye-turret-{side}", (0, y, z), eye, ry=-side * 24))
    # Ventral mouth: a ring of lips around a real two-part hooked beak, turned to the hull in a grab.
    for i in range(2):
        parts.append(group(f"oral-disc-{i}", (0, -1.25, .2), [box(f"oral-disc-{i}-plate", (-2.7, -.25, -2.7), (2.7, .25, 2.7), "underside",
                                                                   faces=["down", "north", "south", "east", "west"])], ry=45 * i))
    for i in range(10):
        a = i * 36
        parts.append(group(f"lip-{i}", (0, -1.75, 0), [box(f"lip-{i}-fold", (-.42, -.4, 1.25), (.42, .3, 1.95), "underside")], ry=a + 18 * (i % 2)))
    # Two stepped mandibles taper into opposed hooks along the jaw. They stay shallow: in a grab the
    # mouth faces the hull at the rig's stand-off, and a deeper beak would pierce the planks.
    for name, base, steps in [("beak-upper", ((-1.2, -1.95, -1.0), (1.2, -1.3, .4)),
                               [((-.95, -2.05, .3), (.95, -1.55, 1.1)), ((-.65, -2.1, .9), (.65, -1.65, 1.75)),
                                ((-.4, -2.12, 1.5), (.4, -1.7, 2.25)), ((-.2, -2.1, 2.05), (.2, -1.78, 2.6))]),
                              ("beak-lower", ((-1.1, -1.9, -1.8), (1.1, -1.3, -.6)),
                               [((-.85, -2.0, -2.3), (.85, -1.55, -1.4)), ((-.55, -2.05, -2.8), (.55, -1.65, -2.1)),
                                ((-.3, -2.05, -3.2), (.3, -1.75, -2.6))])]:
        lo = base[0]
        parts.append(box(name, *base, "beak", pivot=(0, -1.6, 0),
                         children=[box(f"{name}-{i}", tuple(a - b for a, b in zip(s, lo)), tuple(a - b for a, b in zip(e, lo)), "beak")
                                   for i, (s, e) in enumerate(steps)]))
    return parts


WEB = {0: [(0, 1.8, 1.0), (1.8, 3.4, 1.55), (3.4, 5.0, 1.15)], 1: [(0, 1.6, .7), (1.6, 3.0, .35)]}


def arm_segment(arm, joint, anchor=(0, 0, 0)):
    w, length = WIDTHS[joint], LENGTHS[joint]
    ax, ay, az = anchor
    children = []
    children.append(box(f"armflesh-{arm}-{joint}", (-w * .12, w * .18, 0), (w * 1.12, w * .8, length)))
    children.append(box(f"armback-{arm}-{joint}", (w * .17, w * .5, length * .02), (w * .83, w * 1.1, length * .98), faces=["east", "west", "up", "north", "south"]))
    if joint:
        mid = (WIDTHS[joint - 1] + w) / 2
        children.append(box(f"armcollar-{arm}-{joint}", (w / 2 - mid / 2, w / 2 - mid / 2, -.15), (w / 2 + mid / 2, w / 2 + mid / 2, length * .28),
                            faces=["east", "west", "up", "down", "south"]))
    else:
        children.append(box(f"armroot-{arm}", (-w * .05, -w * .05, -1.6), (w * 1.05, w * 1.05, 1.4), faces=["east", "west", "up"]))
    for (z0, z1, reach) in WEB.get(joint, []):
        for side in (-1, 1):
            x0, x1 = (-reach, w * .2) if side < 0 else (w * .8, w + reach)
            children.append(box(f"web-{arm}-{joint}-{side}-{int(z0 * 10)}", (x0, w * .34, z0), (x1, w * .56, z1)))
    # Two staggered rows of raised cups, largest near the mantle and never quite even: a ridged rim
    # around a well that smoulders with the rust, so the pulse breathes in every cup.
    for row in (-1, 1):
        for cup in range(3):
            r = max(.13, w * .21) * (1.12 - cup * .08) * random.Random(f"{arm % 2}-{joint}-{row}-{cup}").uniform(.88, 1.12)
            x, z = w / 2 + row * w * .24, length * (cup + .5 + row * .22) / 3
            # Two crossed bars make the rim round; a single cuboid would show square corners.
            rim = box(f"cup-{arm}-{joint}-{row}-{cup}", (x - r, -.2 - r * .3, z - r * .7), (x + r, .05, z + r * .7), "sucker",
                      children=[box(f"cupx-{arm}-{joint}-{row}-{cup}", (r * .3, 0, -r * .3), (r * 1.7, .25 + r * .3, r * 1.7), "sucker",
                                    faces=["north", "south", "down"]),
                                box(f"cupwell-{arm}-{joint}-{row}-{cup}", (r * .4, -.02, r * .32), (r * 1.6, .02, r * 1.08), faces=["down"]),
                                box(f"cupwellx-{arm}-{joint}-{row}-{cup}", (r * .62, -.03, r * .1), (r * 1.38, .01, r * 1.3), faces=["down"])])
            children.append(rim)
    if joint < 4:
        children.append(arm_segment(arm, joint + 1, (w / 2, w / 2, length)))
    else:
        children.append(tip(arm, w / 2, length))
    return box(f"arm{arm}-joint{joint}", (ax - w / 2, ay - w / 2, az), (ax + w / 2, ay + w / 2, az + length), children=children, pivot=anchor,
               faces=["east", "west", "up", "down"])


TIP = [(.82, 1.0, 10), (.68, .9, 30), (.54, .8, 34), (.4, .7, 38)]


def tip(arm, axis, start, i=0):
    # A whip tip that coils aside. The grip rig turns an arm's sides along the hull, so a sideways coil
    # stays at the height of the clearance-checked arm; a coil toward the suckers would dip into the hull.
    scale, span, curl = TIP[i]
    size = WIDTHS[4] * scale
    rest = [tip(arm, size / 2, span, i + 1)] if i + 1 < len(TIP) else None
    return box(f"armtip-{arm}-{i}", (axis - size / 2, axis - size / 2, start), (axis + size / 2, axis + size / 2, start + span),
               children=rest, pivot=(axis, axis, start), ry=curl if arm % 2 else -curl)


body = mantle() + head()
for arm in range(8):
    a = arm * math.tau / 8
    at = (math.sin(a) * 4.5, 0, math.cos(a) * 4.5)
    body.append(box(f"arm{arm}", at, at, faces=[], pivot=at, ry=arm * 45, children=[arm_segment(arm, 0)]))

root = box("root", (.5, 0, .5), (.5, 0, .5), faces=[], pivot=(.5, 0, .5), children=body)


def walk(e):
    yield e
    for c in e.get("children", []): yield from walk(c)


def face_size(e, f):
    size = [abs(t - s) / 16 for s, t in zip(e["from"], e["to"])]
    return {"north": (size[0], size[1]), "south": (size[0], size[1]), "east": (size[2], size[1]), "west": (size[2], size[1]),
            "up": (size[0], size[2]), "down": (size[0], size[2])}[f]


def pack():
    # Every face owns its texels, so the material is painted and baked on the mesh, except that
    # alternate arms are twins: they share one layout, which buys the texture twice the detail.
    twins = {}
    for arm in range(2, 8):
        for e, twin in zip(walk(body[-8 + arm]), walk(body[-8 + arm % 2])):
            for f in e["faces"]:
                twins[id(e["faces"][f])] = twin["faces"][f]
    rects = {code: [] for code in TEXEL_SIZE}
    for e in walk(root):
        for f, face in e["faces"].items():
            if id(face) in twins: continue
            code = face["texture"][1:]
            w, h = face_size(e, f)
            density = TEXELS_PER_BLOCK[code]
            rects[code].append((max(1, round(w * density)), max(1, round(h * density)), face))
    for code, items in rects.items():
        size, gap, scale = TEXEL_SIZE[code], 1, UV_SPACE / TEXEL_SIZE[code]
        x = y = shelf = 0
        for w, h, face in sorted(items, key=lambda r: (-r[1], -r[0])):
            if x + w > size: x, y, shelf = 0, y + shelf + gap, 0
            face["uv"] = [round(v * scale, 4) for v in (x, y, x + w, y + h)]
            x, shelf = x + w + gap, max(shelf, h)
        used = y + shelf
        assert used <= size, f"{code} atlas overflows: {used}px of {size}px"
        print(f"{code}: {len(items)} faces, {used}/{size}px rows used")
    for e in walk(root):
        for face in e["faces"].values():
            if id(face) in twins: face["uv"] = twins[id(face)]["uv"]


def mark_glow():
    for e in walk(root):
        for face in e["faces"].values():
            if e["name"] in ("eye--1", "eye-1"): face["glow"] = EYE_GLOW
            elif face["texture"] == "#skin": face["glow"] = SKIN_MARKER


def animation(code, frames=120):
    keys = []
    for frame in [0, 20, 40, 60, 80, 100]:
        elements = {}
        for arm in range(8):
            for joint in range(5):
                wave = math.sin(frame / frames * math.tau + arm * .65 - joint * .85)
                base = -24 if code == "grab" else -13 if code == "reach" else 13 if joint >= 3 else 3
                amp = 4 if code == "grab" else 10
                if code == "flee": amp = 17
                elements[f"arm{arm}-joint{joint}"] = {"rotationX": round(base + wave * amp, 3)}
        if code in ("grab", "reach"):
            # Beak faces upward beneath the keel. Runtime hull-aware bones form the paired U grips.
            elements["root"] = {"rotationX": 0, "offsetY": 0}
        else:
            elements["root"] = {"offsetY": round(math.sin(frame / frames * math.tau) * 2, 3)}
        keys.append({"frame": frame, "elements": elements})
    return {"name": code, "code": code, "quantityframes": frames, "onActivityStopped": "EaseOut", "onAnimationEnd": "Repeat", "keyframes": keys}


animations = [animation(code) for code in ["swim", "circle", "reach", "grab", "flee"]]
animations.append({"name": "bite", "code": "bite", "quantityframes": 24, "onActivityStopped": "EaseOut", "onAnimationEnd": "Stop", "keyframes": [
    {"frame": f, "elements": {"beak-upper": {"rotationX": a}, "beak-lower": {"rotationX": -a}}} for f, a in [(0, 0), (6, -36), (14, 12), (23, 0)]]})
animations.append({"name": "hurt", "code": "hurt", "quantityframes": 16, "onActivityStopped": "EaseOut", "onAnimationEnd": "Stop", "keyframes": [
    {"frame": f, "elements": {"root": {"rotationZ": a}}} for f, a in [(0, 0), (4, 7), (10, -5), (15, 0)]]})
animations.append({"name": "die", "code": "die", "quantityframes": 100, "onActivityStopped": "EaseOut", "onAnimationEnd": "Hold", "keyframes": [
    {"frame": f, "elements": {"root": {"rotationZ": r, "offsetY": y}}} for f, r, y in [(0, 0, 0), (50, 60, -32), (99, 110, -80)]]})

# The game's animation interpolator reads complete XYZ triplets whenever one axis is set.
for anim in animations:
    for key in anim["keyframes"]:
        for element in key["elements"].values():
            for group_name in ("rotation", "offset"):
                if any(group_name + axis in element for axis in "XYZ"):
                    for axis in "XYZ": element.setdefault(group_name + axis, 0)

if __name__ == "__main__":
    pack()
    mark_glow()
    shape = {"editor": {"allAngles": True, "entityTextureMode": True}, "textureWidth": UV_SPACE, "textureHeight": UV_SPACE,
             "textures": {code: "seamonsters:entity/kraken-" + code for code in TEXEL_SIZE}, "elements": [root], "animations": animations}
    OUT.write_text(json.dumps(shape, separators=(",", ":")), encoding="utf-8")
    names = [e["name"] for e in walk(root)]
    assert len(names) == len(set(names)), "element names must be unique"
    print(f"Generated {len(names)} elements, {sum('-joint' in n for n in names)} arm joints, {sum(n.startswith('cup-') for n in names)} sucker cups, {len(animations)} animations.")
