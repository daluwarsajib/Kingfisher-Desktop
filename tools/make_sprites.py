"""Cuts the 9x9 transparent kingfisher artwork into an evenly spaced sprite sheet.

usage: python make_sprites.py source.webp layout.json out_dir
layout.json holds each frame's bounding box in the original 53px cells, so that
the new art keeps the original animation registration.
"""
import json, sys
import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage as nd

src, layout, out = sys.argv[1:4]
CELL, N, BASE = 172, 9, 164  # BASE: row the feet stand on
art = np.asarray(Image.open(src).convert("RGBA"))
alpha = art[..., 3]

# Every bird is one connected blob; sort them into reading order.
lab, n = nd.label(alpha > 64, np.ones((3, 3)))
size = nd.sum(lab > 0, lab, range(1, n + 1))
birds = np.where(size > 1500)[0] + 1
if len(birds) != N * N:
    sys.exit("expected 81 birds, found %d" % len(birds))
cent = np.array(nd.center_of_mass(lab > 0, lab, birds))
order = np.argsort(cent[:, 0])
rows = [sorted(order[r * N:(r + 1) * N], key=lambda k: cent[k, 1]) for r in range(N)]
seq = [birds[k] for r in rows for k in r]

boxes = json.load(open(layout))
found = nd.find_objects(lab)
scale = np.median([(found[l - 1][1].stop - found[l - 1][1].start) / (b[2] - b[0]) for l, b in zip(seq, boxes)])
print("source px per original px: %.3f" % scale)
# The soft edge pixels belong to whichever bird is nearest.
dist, (iy, ix) = nd.distance_transform_edt(~np.isin(lab, birds), return_indices=True)
owner = np.where(dist < 5, lab[iy, ix], 0)

sheet = Image.new("RGBA", (CELL * N, CELL * (N + 1)))
for i, (l, (x0, y0, x1, y1)) in enumerate(zip(seq, boxes)):
    ys, xs = found[l - 1]
    t, b, le, r = max(ys.start - 4, 0), ys.stop + 4, max(xs.start - 4, 0), xs.stop + 4
    spr = art[t:b, le:r].copy()
    spr[..., 3][owner[t:b, le:r] != l] = 0
    spr = Image.fromarray(spr, "RGBA")
    cx = CELL / 2 + ((x0 + x1) / 2 - 26) * scale
    foot = BASE + (y1 - 52) * scale
    px, py = round(cx - (xs.start + xs.stop) / 2 + le), round(foot - ys.stop + t)
    box = spr.getbbox()
    if px + box[0] < 0 or py + box[1] < 0 or px + box[2] > CELL or py + box[3] > CELL:
        print("nudged", i, px, py, spr.size)
        px, py = min(max(px, -box[0]), CELL - box[2]), min(max(py, -box[1]), CELL - box[3])
    cell = Image.new("RGBA", (CELL, CELL))
    cell.paste(spr, (px, py))
    sheet.paste(cell, (i % N * CELL, i // N * CELL))


def close_eye(frame, slot, ex, ey):
    """The artwork has no closed-eye frames, so paint an eyelid over an open one."""
    x, y, k = frame % N * CELL, frame // N * CELL, 8
    cell = sheet.crop((x, y, x + CELL, y + CELL))
    lid = Image.new("RGBA", (CELL * k, CELL * k))
    d = ImageDraw.Draw(lid)
    d.ellipse([(ex - 9.5) * k, (ey - 7.5) * k, (ex + 9.5) * k, (ey + 7.5) * k], fill=(18, 128, 150, 255))
    d.arc([(ex - 8) * k, (ey - 7) * k, (ex + 8) * k, (ey + 5) * k], 15, 165, fill=(8, 12, 24, 255), width=int(2.6 * k))
    cell.alpha_composite(lid.resize((CELL, CELL), Image.LANCZOS))
    sheet.paste(cell, (slot % N * CELL, slot // N * CELL))


close_eye(0, 81, 64, 95.5)
close_eye(30, 82, 50.5, 97.5)
sheet.save(out + "/sprites.png", optimize=True)
icon = sheet.crop((0, 0, CELL, CELL))
icon = icon.crop(icon.getbbox())
side = max(icon.size) + 2
square = Image.new("RGBA", (side, side))
square.paste(icon, ((side - icon.width) // 2, (side - icon.height) // 2))
square.resize((256, 256), Image.LANCZOS).save(out + "/bird.ico", sizes=[(z, z) for z in (16, 20, 24, 32, 48, 64, 256)])
