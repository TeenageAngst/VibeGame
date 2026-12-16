#!/usr/bin/env python3
"""Proof of concept: LAYERED door system for the barn (warp placement).

Architecture:
  base    = canon with the doorway cleared to a dark void (one-time edit)
  overlay = door-unit sprites rolled standalone on green, keyed to RGBA, then
            PERSPECTIVE-WARPED onto the canon door quad so the door plane
            matches the barn's wall plane exactly (scale-fit left the sprite
            on its own tilted plane - owner rejected that)
  swap    = same base + different overlay

The paste boundary hides UNDER the overlay; no composite seam touches canon.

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

CANVAS = 2048

# canon door quad grown 14px = the void; overlays must cover it fully
VOID = [(1266, 1351), (1759, 1277), (1765, 1697), (1271, 1854)]


def find_coeffs(src_quad, dst_quad):
    """Coefficients mapping DST -> SRC (same solve as comfy_tools_export/warp_patch.py)."""
    mat, vec = [], []
    for (dx, dy), (sx, sy) in zip(dst_quad, src_quad):
        mat.append([dx, dy, 1, 0, 0, 0, -dx * sx, -dy * sx])
        vec.append(sx)
        mat.append([0, 0, 0, dx, dy, 1, -dx * sy, -dy * sy])
        vec.append(sy)
    return np.linalg.solve(np.array(mat, dtype=np.float64), np.array(vec, dtype=np.float64))


def key_sprite(path):
    rgb = np.array(Image.open(path).convert("RGB"))
    rgba = key_out(rgb)
    r = rgb[:, :, 0].astype(np.int16)
    g = rgb[:, :, 1].astype(np.int16)
    b = rgb[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    rgba[:, :, 3] = np.where(dom > 115, 0, rgba[:, :, 3]).astype(np.uint8)
    return rgba


def warp_to_canvas(rgba, src_quad):
    """Perspective-warp the keyed sprite so src_quad lands on VOID, on a full
    2048x2048 canvas. Alpha rides along; bicubic ringing on alpha is clipped."""
    coeffs = tuple(find_coeffs(src_quad, VOID))
    spr = Image.fromarray(rgba, "RGBA")
    warped = np.array(
        spr.transform((CANVAS, CANVAS), Image.Transform.PERSPECTIVE, coeffs,
                      resample=Image.Resampling.BICUBIC), dtype=np.int16)
    warped[:, :, 3] = np.clip(warped[:, :, 3], 0, 255)
    # despill residual green fringe on semi-transparent edge pixels
    r, g, b = warped[:, :, 0], warped[:, :, 1], warped[:, :, 2]
    fringe = (warped[:, :, 3] > 0) & ((g - np.maximum(r, b)) > 10)
    warped[:, :, 1] = np.where(fringe, np.maximum(r, b) + 8, g)
    return np.clip(warped, 0, 255).astype(np.uint8)


def composite(base, warped_rgba):
    out = base.convert("RGBA")
    out.alpha_composite(Image.fromarray(warped_rgba, "RGBA"))
    return out.convert("RGB")


def main():
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    base = Image.open(BASE).convert("RGB")

    # closed: outer silhouette corners of the door unit (measured off the keyed
    # alpha: extrema of x+y and x-y on the rotated rectangle)
    closed_rgba = key_sprite(sys.argv[1])
    closed_warped = warp_to_canvas(closed_rgba, [(432, 112), (1652, 276),
                                                 (1471, 1978), (528, 1574)])
    img = composite(base, closed_warped)
    img.save(OUT_CLOSED)
    img.resize((256, 256), Image.LANCZOS).save(OUT_CLOSED.replace(".png", "-256.png"))
    print("closed ->", OUT_CLOSED)

    # open: variant B (whole silhouette mapped onto the void quad) won review -
    # frame lands on the doorway, right leaf protrudes past the wall corner
    # (correct for swung-open), proportions match the closed state. Variant A
    # (frame-ring only) oversized the unit and stranded the left leaf; archived.
    open_rgba = key_sprite(sys.argv[2])
    variants = {
        "B-full": [(742, 253), (1503, 604), (1503, 1682), (527, 1615)],
        "A-frame": [(742, 253), (1503, 604), (1503, 1682), (860, 1380)],
    }
    for tag, sq in variants.items():
        warped = warp_to_canvas(open_rgba, sq)
        img = composite(base, warped)
        path = OUT_OPEN if tag == "B-full" else OUT_OPEN.replace(".png", f"-{tag}.png")
        img.save(path)
        img.resize((256, 256), Image.LANCZOS).save(path.replace(".png", "-256.png"))
        print(f"open {tag} ->", path)

    # review zooms
    for path in (OUT_CLOSED, OUT_OPEN):
        im = Image.open(path)
        tag = path.split("\\")[-1].replace("barn-layered-", "").replace(".png", "")
        im.crop((1100, 1050, 2048, 1998)).resize((1232, 1232), Image.LANCZOS).save(
            rf"D:\VibeGame\art\_generated\candidates\_barn-layer-{tag}-zoom.png")
    print("zooms saved")


if __name__ == "__main__":
    main()