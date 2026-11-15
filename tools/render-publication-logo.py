"""Render publication icons directly from the production Kraken and its swim pose.

Read-only inputs: model JSON and the five runtime PNGs. No asset regeneration.
Run from anywhere with Python 3 and Pillow.
"""
import hashlib
import json
import math
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont
from kraken_materials import MaterialRenderer

ROOT = Path(__file__).resolve().parents[1]
DEST = ROOT / "docs/publication-0.2.1"
SHAPE = ROOT / "assets/seamonsters/shapes/entity/kraken.json"
BACKGROUND = (34, 49, 59)
INK = (238, 229, 208)
FACES = ("north", "east", "south", "west", "up", "down")
INDICES = ((0, 4, 6, 2), (4, 5, 7, 6), (1, 3, 7, 5),
           (0, 2, 3, 1), (2, 6, 7, 3), (0, 1, 5, 4))


def add(a, b):
    return tuple(x + y for x, y in zip(a, b))


def sub(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1],
            a[2] * b[0] - a[0] * b[2],
            a[0] * b[1] - a[1] * b[0])


def unit(v):
    length = math.sqrt(dot(v, v))
    return tuple(x / max(length, 1e-8) for x in v)


def rotate(v, rx, ry, rz):
    x, y, z = v
    rx, ry, rz = map(math.radians, (rx, ry, rz))
    y, z = y * math.cos(rx) - z * math.sin(rx), y * math.sin(rx) + z * math.cos(rx)
    x, z = x * math.cos(ry) + z * math.sin(ry), -x * math.sin(ry) + z * math.cos(ry)
    x, y = x * math.cos(rz) - y * math.sin(rz), x * math.sin(rz) + y * math.cos(rz)
    return x, y, z


def main():
    shape = json.loads(SHAPE.read_text(encoding="utf-8"))
    swim = next(a for a in shape["animations"] if a["code"] == "swim")
    frame = min(swim["keyframes"], key=lambda k: k["frame"])
    pose = frame["elements"]
    polygons = []

    def visit(element, parent):
        lo, hi, pivot = (tuple(x / 16 for x in element[key])
                         for key in ("from", "to", "rotationOrigin"))
        animation = pose.get(element["name"], {})
        angles = [element.get("rotation" + axis, 0) + animation.get("rotation" + axis, 0)
                  for axis in "XYZ"]
        offset = tuple(animation.get("offset" + axis, 0) / 16 for axis in "XYZ")

        def transform(v):
            return parent(add(add(rotate(sub(v, pivot), *angles), pivot), offset))

        vertices = [transform((x, y, z)) for x in (lo[0], hi[0])
                    for y in (lo[1], hi[1]) for z in (lo[2], hi[2])]
        for name, indices in zip(FACES, INDICES):
            face = element.get("faces", {}).get(name)
            if face:
                polygons.append(([vertices[i] for i in indices], face))
        for child in element.get("children", []):
            visit(child, lambda v, t=transform, origin=lo: t(add(v, origin)))

    visit(shape["elements"][0], lambda v: sub(v, (.5, 0, .5)))
    forward = unit((-50, -140, -62))
    right = unit(cross(forward, (0, 1, 0)))
    up = unit(cross(right, forward))
    light = unit((1, 2, 1))
    projected = [(dot(v, right), -dot(v, up)) for vertices, _ in polygons for v in vertices]
    min_x, min_y = (min(v[i] for v in projected) for i in (0, 1))
    max_x, max_y = (max(v[i] for v in projected) for i in (0, 1))
    ordered = sorted(polygons, key=lambda p: dot(tuple(sum(v[i] for v in p[0]) / 4
                                                     for i in range(3)), forward), reverse=True)
    materials = MaterialRenderer()

    def render(titled=False):
        size, aa = 1024, 2
        image = Image.new("RGB", (size * aa, size * aa), BACKGROUND)
        left, top, width, height = (48, 46, 928, 790) if titled else (40, 40, 944, 944)
        scale = min(width / (max_x - min_x), height / (max_y - min_y))
        cx, cy = (min_x + max_x) / 2, (min_y + max_y) / 2

        def project(v):
            return ((left + width / 2 + (dot(v, right) - cx) * scale) * aa,
                    (top + height / 2 + (-dot(v, up) - cy) * scale) * aa)

        for vertices, face in ordered:
            normal = unit(cross(sub(vertices[1], vertices[0]), sub(vertices[2], vertices[0])))
            brightness = .68 + .32 * abs(dot(normal, light))
            materials.draw(image, [project(v) for v in vertices], face, brightness)
        if titled:
            draw = ImageDraw.Draw(image)
            font = ImageFont.truetype("C:/Windows/Fonts/georgiab.ttf", 88 * aa)
            draw.text((size * aa / 2, 878 * aa), "SEA MONSTERS", font=font, fill=INK,
                      anchor="mt")
        return image.resize((size, size), Image.Resampling.LANCZOS)

    DEST.mkdir(parents=True, exist_ok=True)
    model = render()
    model.save(DEST / "sea-monsters-model-master.png")
    model.resize((480, 480), Image.Resampling.LANCZOS).save(DEST / "sea-monsters-model-480.png")
    render(titled=True).resize((480, 480), Image.Resampling.LANCZOS).save(
        DEST / "sea-monsters-model-title-480.png")
    inputs = [SHAPE] + sorted((ROOT / "assets/seamonsters/textures/entity").glob("kraken-*.png"))
    record = ["Sea Monsters publication image: production-model render, 31 October 2026.",
              "Preferred upload: sea-monsters-model-480.png (480 x 480, creature only).",
              "Alternative: sea-monsters-model-title-480.png (480 x 480, plain title).",
              "Master: sea-monsters-model-master.png (1024 x 1024).",
              "Source: tools/render-publication-logo.py; orthographic camera (50, 140, 62).",
              "Pose: first keyframe of the production swim animation.",
              "Uses the production cuboids, UVs, textures and steady eye emission.",
              "Plain background and offline directional lighting. Not an in-game screenshot.",
              "No new generative artwork was used for this revision.",
              "The previous ImageGen logo is retained as a superseded draft.",
              "Attack reference inspected: docs/kraken-grip-pose.json and tools/render-grip.py.",
              "The attack uses a sideways grip at the ship's waist. The reference ship is",
              "a cutaway of collision voxels, so it was omitted from the publication icon.",
              "This artwork preparation adds no gameplay or client verification.",
              "", "Input SHA-256:"]
    record += [f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.relative_to(ROOT)}"
               for path in inputs]
    (DEST / "model-logo-source.txt").write_text("\n".join(record) + "\n", encoding="utf-8")
    print("Rendered production model,", len(polygons), "faces;", DEST)


if __name__ == "__main__":
    main()
