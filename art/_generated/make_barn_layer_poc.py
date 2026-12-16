#!/usr/bin/env python3
"""Proof of concept: LAYERED door system for the barn.

Architecture being proven:
  base   = canon with the doorway cleared to a dark void (one-time edit)
  overlay = door-unit sprites (closed pair / open pair) rolled standalone on
            green, keyed to RGBA, pasted over the void
  swap   = same base + different overlay -> closed/open states that share a
            pixel-identical building.

The paste boundary is hidden UNDER the overlay: the base void is grown 14px
beyond the door quad, the overlay lands on top with its own (keyed) edges.
No composite seam ever touches canon pixels.

Usage:
  py make_barn_layer_poc.py <closed_roll.png> <open_roll.png>
"""
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, r"D:\VibeGame\art\_generated")
from cleanup import key_out  # chroma key ramp + despill

BASE = r"D:\VibeGame\art\_generated\candidates\barn-layer-base.png"
OUT_CLOSED = r"D:\VibeGame\art\_generated\candidates\barn-layered-closed.png"
OUT_OPEN = r"D:\VibeGame\art\_generated\candidates\barn-layered-open.png"

# door quad grown 14px (matches the base void quad) - overlay target box
QUAD = [(1266, 1351), (1759, 1277), (1765, 1697), (1271, 1854)]


def key_sprite(path):
    """Key a standalone green-background roll to a cropped RGBA sprite."""
    rgb = np.array(Image.open(path).convert("RGB"))
    rgba = key_out(rgb)
    r = rgb[:, :, 0].astype(np.int16)
    g = rgb[:, :, 1].astype(np.int16)
    b = rgb[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    rgba[:, :, 3] = np.where(dom > 115, 0, rgba[:, :, 3]).astype(np.uint8)
    # crop to the opaque bbox with a small margin
    alpha = rgba[:, :, 3]
    ys, xs = np.where(alpha > 8)
    if len(ys) == 0:
        raise SystemExit(f"{path}: keyed sprite is empty - keying failed")
    y0, y1, x0, x1 = ys.min(), ys.max(), xs.min(), xs.max()
    m = 6
    y0, y1 = max(0, y0 - m), min(rgba.shape[0] - 1, y1 + m)
    x0, x1 = max(0, x0 - m), min(rgba.shape[1] - 1, x1 + m)
    return Image.fromarray(rgba[y0 : y1 + 1, x0 : x1 + 1])


def place(base, sprite):
    """Cover-fit the sprite onto the door target box (scale = max of width/height
    ratios so the overlay ALWAYS covers the void; overhang spills onto the wall,
    which is fine - the door unit is the top layer and carries its own frame)
    and alpha-composite centered on the quad."""
    xs = [p[0] for p in QUAD]
    ys = [p[1] for p in QUAD]
    box = (min(xs), min(ys), max(xs), max(ys))
    bw, bh = box[2] - box[0], box[3] - box[1]
    scale = max(bw / sprite.width, bh / sprite.height)   # cover-fit
    tw, th = round(sprite.width * scale), round(sprite.height * scale)
    spr = sprite.resize((tw, th), Image.LANCZOS)
    cx = (box[0] + box[2]) // 2
    cy = (box[1] + box[3]) // 2
    out = base.convert("RGBA")
    out.alpha_composite(spr, (cx - tw // 2, cy - th // 2))
    return out.convert("RGB"), (cx - tw // 2, cy - th // 2, tw, th)


def main():
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    base = Image.open(BASE).convert("RGB")

    for path, out in ((sys.argv[1], OUT_CLOSED), (sys.argv[2], OUT_OPEN)):
        spr = key_sprite(path)
        print(f"{path}: keyed sprite {spr.width}x{spr.height}")
        img, (px, py, pw, ph) = place(base, spr)
        img.save(out)
        print(f"  placed at ({px},{py}) size {pw}x{ph} -> {out}")
        img.resize((256, 256), Image.LANCZOS).save(
            out.replace(".png", "-256.png"))

    # door-region zooms for the review tab
    for out in (OUT_CLOSED, OUT_OPEN):
        im = Image.open(out)
        tag = "closed" if "closed" in out else "open"
        im.crop((1150, 1150, 2048, 1950)).resize(
            (1347, 1200), Image.LANCZOS).save(
            rf"D:\VibeGame\art\_generated\candidates\_barn-layer-{tag}-zoom.png")
    print("zooms saved")


if __name__ == "__main__":
    main()