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
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from cleanup import key_out  # chroma key ramp + despill

BLD = os.path.join(os.path.dirname(HERE), "buildings", "barn")
BASE = os.path.join(BLD, "views", "barn-layer-base.png")
OUT_CLOSED = os.path.join(BLD, "views", "barn-layered-closed.png")
OUT_OPEN = os.path.join(BLD, "views", "barn-layered-open.png")
SCRATCH = os.path.join(BLD, "_scratch")
os.makedirs(SCRATCH, exist_ok=True)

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


def key_sprite(path, mirror=False):
    rgb = np.array(Image.open(path).convert("RGB"))
    rgba = key_out(rgb)
    r = rgb[:, :, 0].astype(np.int16)
    g = rgb[:, :, 1].astype(np.int16)
    b = rgb[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    rgba[:, :, 3] = np.where(dom > 115, 0, rgba[:, :, 3]).astype(np.uint8)
    if mirror:
        # the rolls came from the OPPOSITE iso viewing side (depth cues - lintel
        # top face, jamb thickness, leaf swing - read mirrored against the barn
        # wall). Mirror before warping so the viewing side matches.
        rgba = rgba[:, ::-1].copy()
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


def auto_corners(rgba):
    """Corners of the keyed silhouette: extrema of x+y (TL/BR) and x-y (TR/BL)
    - exact for the rotated-rectangle door units."""
    a = rgba[:, :, 3]
    ys, xs = np.where(a > 128)
    s, d = xs + ys, xs - ys
    return [(int(xs[s.argmin()]), int(ys[s.argmin()])),
            (int(xs[d.argmax()]), int(ys[d.argmax()])),
            (int(xs[s.argmax()]), int(ys[s.argmax()])),
            (int(xs[d.argmin()]), int(ys[d.argmin()]))]


def slope_check(name, quad):
    """Numerically confirm the door plane's top edge rises to the right like the
    barn wall (VOID TL->TR): slope must be negative (y decreases left to right)."""
    (x0, y0), (x1, y1) = quad[0], quad[1]
    print(f"  {name}: top edge slope {(y1 - y0) / (x1 - x0):+.3f} (wall slope "
          f"{(VOID[1][1] - VOID[0][1]) / (VOID[1][0] - VOID[0][0]):+.3f})")


def main():
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    base = Image.open(BASE).convert("RGB")
    slope_check("wall", VOID)

    # closed: mirrored sprite, corners auto-measured off the keyed alpha
    closed_rgba = key_sprite(sys.argv[1], mirror=True)
    cq = auto_corners(closed_rgba)
    print("closed corners:", cq)
    slope_check("closed door (pre-warp, mirrored sprite)", cq)
    closed_warped = warp_to_canvas(closed_rgba, cq)
    img = composite(base, closed_warped)
    img.save(OUT_CLOSED)
    img.resize((256, 256), Image.LANCZOS).save(OUT_CLOSED.replace(".png", "-256.png"))
    print("closed ->", OUT_CLOSED)

    # open: mirrored sprite. Auto extrema would grab the protruding leaf tip,
    # so anchors are semantic: the pre-mirror B-full quad mirrored about
    # x=1023.5, keeping the same frame->void correspondence (lintel-left ->
    # void TL, post-top -> void TR, post-bottom -> void BR, leaf tip -> void BL).
    open_rgba = key_sprite(sys.argv[2], mirror=True)
    oq = [(1305, 253), (544, 604), (544, 1682), (1520, 1615)]
    warped = warp_to_canvas(open_rgba, oq)
    img = composite(base, warped)
    img.save(OUT_OPEN)
    img.resize((256, 256), Image.LANCZOS).save(OUT_OPEN.replace(".png", "-256.png"))
    print("open ->", OUT_OPEN)

    # review zooms
    for path in (OUT_CLOSED, OUT_OPEN):
        im = Image.open(path)
        tag = os.path.basename(path).replace("barn-layered-", "").replace(".png", "")
        im.crop((1100, 1050, 2048, 1998)).resize((1232, 1232), Image.LANCZOS).save(
            os.path.join(SCRATCH, f"_barn-layer-{tag}-zoom.png"))
    print("zooms saved")


if __name__ == "__main__":
    main()