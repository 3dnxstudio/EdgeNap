"""Draws the app icon: the strip-shaped screen at dusk, under a moon. Needs Pillow.

    python tools/make_icon.py
"""
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "src" / "EdgeNap" / "Assets" / "EdgeNap.ico"
PNG = ROOT / "docs" / "icon.png"
SS = 4  # supersampling


def gradient(size, stops, horizontal=False):
    w, h = size
    length = w if horizontal else h
    line = Image.new("RGB", (length, 1))
    for i in range(length):
        t = i / max(1, length - 1)
        for (a, ca), (b, cb) in zip(stops, stops[1:]):
            if a <= t <= b:
                k = (t - a) / (b - a)
                line.putpixel((i, 0), tuple(round(x + (y - x) * k) for x, y in zip(ca, cb)))
                break
    if horizontal:
        return line.resize((w, h))
    return line.rotate(-90, expand=True).resize((w, h))


def rounded(size, box, radius):
    mask = Image.new("L", size, 0)
    ImageDraw.Draw(mask).rounded_rectangle(box, radius, fill=255)
    return mask


def draw(size):
    n = size * SS
    u = n / 64
    small = size <= 24
    icon = Image.new("RGBA", (n, n), (0, 0, 0, 0))

    # Night sky tile
    tile = gradient((n, n), [(0, (22, 34, 56)), (1, (10, 14, 24))]).convert("RGBA")
    icon.paste(tile, (0, 0), rounded((n, n), (1 * u, 1 * u, 63 * u - 1, 63 * u - 1), 13 * u))

    # Crescent moon
    cx, cy, r = (32 * u, 21 * u, (10.5 if small else 8.5) * u)
    moon = Image.new("L", (n, n), 0)
    ImageDraw.Draw(moon).ellipse((cx - r, cy - r, cx + r, cy + r), fill=255)
    bite = Image.new("L", (n, n), 0)
    bx, by, br = cx + r * 0.55, cy - r * 0.32, r * 0.88
    ImageDraw.Draw(bite).ellipse((bx - br, by - br, bx + br, by + br), fill=255)
    moon = ImageChops.subtract(moon, bite)
    icon.paste(Image.new("RGBA", (n, n), (240, 226, 196, 255)), (0, 0), moon)

    # The strip and the light it casts
    top, bottom = ((37, 54) if small else (38, 52.5))
    left, right = ((5, 59) if small else (7.5, 56.5))
    glow = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    ImageDraw.Draw(glow).ellipse((left * u, (bottom - 6) * u, right * u, (bottom + 7) * u), fill=(243, 180, 110, 120))
    glow = glow.filter(ImageFilter.GaussianBlur(3.2 * u))
    clip = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    clip.paste(glow, (0, 0), rounded((n, n), (1 * u, 1 * u, 63 * u - 1, 63 * u - 1), 13 * u))
    icon = Image.alpha_composite(icon, clip)

    strip = gradient((n, n), [(0, (36, 118, 158)), (0.12, (36, 118, 158)), (0.6, (120, 186, 192)), (0.88, (247, 196, 134)), (1, (247, 196, 134))], horizontal=True).convert("RGBA")
    icon.paste(strip, (0, 0), rounded((n, n), (left * u, top * u, right * u, bottom * u), 3.2 * u))
    return icon.resize((size, size), Image.LANCZOS)


sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
images = [draw(s) for s in sizes]
OUT.parent.mkdir(parents=True, exist_ok=True)
images[-1].save(OUT, format="ICO", sizes=[(s, s) for s in sizes], append_images=images[:-1])
PNG.parent.mkdir(parents=True, exist_ok=True)
images[-1].save(PNG)
print(OUT, OUT.stat().st_size, "bytes")
