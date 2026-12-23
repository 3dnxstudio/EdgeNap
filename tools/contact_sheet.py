"""Puts the pictures drawn by "EdgeNap.exe --demo --shots folder" side by side. Needs Pillow.

    python tools/contact_sheet.py folder pattern out.png [columns] [scale]
"""
import sys
from pathlib import Path

from PIL import Image

folder, pattern, out = Path(sys.argv[1]), sys.argv[2], sys.argv[3]
columns = int(sys.argv[4]) if len(sys.argv) > 4 else 5
scale = float(sys.argv[5]) if len(sys.argv) > 5 else 0.5
pictures = [Image.open(p).convert("RGB") for p in sorted(folder.glob(pattern))]
pictures = [p.resize((round(p.width * scale), round(p.height * scale)), Image.LANCZOS) for p in pictures]
rows = [pictures[i:i + columns] for i in range(0, len(pictures), columns)]
gap = 12
sheet = Image.new("RGB", (max(sum(p.width + gap for p in r) for r in rows) + gap,
                          sum(max(p.height for p in r) + gap for r in rows) + gap), (90, 90, 90))
y = gap
for row in rows:
    x = gap
    for picture in row:
        sheet.paste(picture, (x, y))
        x += picture.width + gap
    y += max(p.height for p in row) + gap
sheet.save(out)
print(out, sheet.size)
