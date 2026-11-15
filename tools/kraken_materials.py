"""Render the Kraken's runtime materials on orthographic mesh faces."""
import json
import math
from pathlib import Path
from PIL import Image, ImageChops, ImageEnhance

ROOT = Path(__file__).resolve().parents[1]
TEXTURE_DIR = ROOT / "assets/seamonsters/textures/entity"
SHAPE = ROOT / "assets/seamonsters/shapes/entity/kraken.json"
MATERIALS = ("skin", "underside", "sucker", "beak", "eye")
RUST_MINIMUM, RUST_MAXIMUM, RUST_PERIOD = .12, .55, 8


def rust_strength(seconds):
    return RUST_MINIMUM + (RUST_MAXIMUM - RUST_MINIMUM) * (.5 - .5 * math.cos(math.tau * seconds / RUST_PERIOD))


def rust_mask(r, g, b):
    def smooth(lo, hi, v):
        t = max(0, min(1, (v - lo) / (hi - lo)))
        return t * t * (3 - 2 * t)
    r, g, b = r / 255, g / 255, b / 255
    return smooth(.035, .14, r - g) * smooth(.025, .12, g - b) * smooth(.18, .40, r)


def load_textures():
    return {name: Image.open(TEXTURE_DIR / f"kraken-{name}.png").convert("RGB") for name in MATERIALS}


class MaterialRenderer:
    """Affine diffuse mapping for the existing orthographic documentation renderer.

    Reads the production PNGs and UVs. Emission is a brightness floor, as in-game;
    no bloom or light cast onto nearby surfaces is invented by the preview.
    """
    def __init__(self):
        self.textures = load_textures()
        self.uv_space = json.loads(SHAPE.read_text(encoding="utf-8"))["textureWidth"]
        self.shaded = {}
        self.rust_strength = RUST_MINIMUM
        self.mask = Image.frombytes("L", self.textures["skin"].size, bytes(round(255 * rust_mask(*rgb))
                                   for rgb in self.textures["skin"].getdata()))

    def draw(self, canvas, points, face, brightness):
        p0, p1, _, p3 = points
        ax, ay = p1[0] - p0[0], p1[1] - p0[1]
        bx, by = p3[0] - p0[0], p3[1] - p0[1]
        det = ax * by - ay * bx
        if abs(det) < .01:
            return
        left = max(0, math.floor(min(p[0] for p in points)))
        top = max(0, math.floor(min(p[1] for p in points)))
        right = min(canvas.width, math.ceil(max(p[0] for p in points)) + 1)
        bottom = min(canvas.height, math.ceil(max(p[1] for p in points)) + 1)
        if right <= left or bottom <= top:
            return
        name = face["texture"][1:]
        brightness = max(brightness, face.get("glow", 0) / 255)
        pulse = round(self.rust_strength, 3) if name == "skin" and face.get("glow") == 1 else 0
        key = name, round(brightness, 2), pulse
        if key not in self.shaded:
            shaded = ImageEnhance.Brightness(self.textures[name]).enhance(key[1])
            if pulse:
                emission = self.mask.point(lambda v: round(v * pulse)).convert("RGB")
                shaded = ImageChops.lighter(shaded, ImageChops.multiply(self.textures[name], emission))
            self.shaded[key] = shaded.convert("RGBA")
        texels = self.shaded[key].width / self.uv_space
        u0, v0, u1, v1 = (round(v * texels) for v in face["uv"])
        # Crop before projecting so adjacent source areas cannot bleed outside a face.
        tex = self.shaded[key].crop((u0, v0, max(u1, u0 + 1), max(v1, v0 + 1)))
        rotation = face.get("rotation", 0)
        if rotation:
            tex = tex.rotate(-rotation, expand=True)
        a, b = tex.width * by / det, -tex.width * bx / det
        d, e = -tex.height * ay / det, tex.height * ax / det
        dx, dy = left - p0[0], top - p0[1]
        patch = tex.transform((right - left, bottom - top), Image.Transform.AFFINE,
                              (a, b, a * dx + b * dy, d, e, d * dx + e * dy),
                              resample=Image.Resampling.NEAREST)
        canvas.paste(patch, (left, top), patch)
