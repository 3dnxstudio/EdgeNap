"""Makes the pictures of the README from those drawn by the app itself. Needs Pillow.

    EdgeNap.exe --demo --shots shots
    python tools/readme_images.py shots
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

SHOTS = Path(sys.argv[1])
DOCS = Path(__file__).resolve().parent.parent / "docs"


def card(picture, radius=16, margin=36):
    """Rounded corners and a soft shadow, on a transparent background."""
    w, h = picture.size
    mask = Image.new("L", (w * 2, h * 2), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, w * 2 - 1, h * 2 - 1), radius * 2, fill=255)
    mask = mask.resize((w, h), Image.LANCZOS)
    out = Image.new("RGBA", (w + 2 * margin, h + 2 * margin), (0, 0, 0, 0))
    shadow = Image.new("L", out.size, 0)
    shadow.paste(mask.point(lambda v: v * 90 // 255), (margin, margin + 10))
    out.putalpha(shadow.filter(ImageFilter.GaussianBlur(14)))
    out.paste(picture.convert("RGBA"), (margin, margin), mask)
    return out


on = card(Image.open(SHOTS / "flyout-dark-en.png"))
off = card(Image.open(SHOTS / "flyout-dark-off.png"))
pair = Image.new("RGBA", (on.width + off.width - 24, max(on.height, off.height)), (0, 0, 0, 0))
pair.alpha_composite(on, (0, 0))
pair.alpha_composite(off, (on.width - 24, 0))
pair.save(DOCS / "flyout.png", optimize=True)

settings = Image.open(SHOTS / "settings-dark-en.png")
card(settings.crop((0, 0, settings.width, 1640))).save(DOCS / "settings.png", optimize=True)
for name in ("flyout.png", "settings.png"):
    print(name, (DOCS / name).stat().st_size // 1024, "KB")
