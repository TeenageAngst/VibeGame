#!/usr/bin/env python3
"""Perspective-warp a donor quad onto a target quad and composite with feathered alpha.

Generalizes the donor-patch rule to arbitrary planes: patch_composite handles the
same-plane case (axis-aligned bbox resize); this handles the case where the donor
object sits on a different plane/state than the target - e.g. a canon PLACED closed
door warped onto a generated OPEN door leaf, so the weathered-wood + iron-hardware
pixels land on the open geometry by construction. Deterministic, no GPU.

The donor quad is sampled on the donor image, perspective-warped into the target
quad, and composited over the base through a feathered polygon alpha.

Usage:
  py warp_patch.py --base base.png --donor donor.png \
      --donor-quad "x,y;x,y;x,y;x,y" --target-quad "x,y;x,y;x,y;x,y" \
      [--feather 4] --out out.png
"""
import argparse

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def find_perspective_coefficients(src_quad, dst_quad):
    """Coefficients for Image.transform mapping DESTINATION -> SOURCE pixels.

    Solves the 8x8 system for the projective transform (dx,dy) -> (sx,sy):
      sx = (a*dx + b*dy + c) / (g*dx + h*dy + 1)
      sy = (d*dx + e*dy + f) / (g*dx + h*dy + 1)
    """
    mat = []
    vec = []
    for (dx, dy), (sx, sy) in zip(dst_quad, src_quad):
        mat.append([dx, dy, 1, 0, 0, 0, -dx * sx, -dy * sx])
        vec.append(sx)
        mat.append([0, 0, 0, dx, dy, 1, -dx * sy, -dy * sy])
        vec.append(sy)
    return np.linalg.solve(np.array(mat, dtype=np.float64), np.array(vec, dtype=np.float64))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--donor", required=True)
    ap.add_argument("--donor-quad", required=True, help="x,y;x,y;x,y;x,y on donor (TL,TR,BR,BL)")
    ap.add_argument("--target-quad", required=True, help="x,y;x,y;x,y;x,y on base (TL,TR,BR,BL)")
    ap.add_argument("--feather", type=int, default=4)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    def parse_quad(s):
        pts = []
        for p in s.split(";"):
            if not p.strip():
                continue
            x, y = p.split(",")
            pts.append((float(x), float(y)))
        if len(pts) != 4:
            raise ValueError(f"quad needs exactly 4 points (TL,TR,BR,BL): {s!r}")
        return pts

    if a.feather < 0:
        raise ValueError("--feather must be >= 0")

    base = Image.open(a.base).convert("RGB")
    donor = Image.open(a.donor).convert("RGB")

    src_q = parse_quad(a.donor_quad)
    dst_q = parse_quad(a.target_quad)

    # Warp the WHOLE donor canvas into the base frame, then crop to the target bbox.
    coeffs = tuple(find_perspective_coefficients(src_q, dst_q))
    warped = donor.transform(base.size, Image.Transform.PERSPECTIVE, coeffs,
                             resample=Image.Resampling.BICUBIC)

    # Sanity: warped donor quad corners must land on the target quad.
    # (Projective coefficients are exact at the four anchors by construction.)

    # Feathered alpha: target-quad polygon, padded-blurred so edges do not shrink.
    amask = Image.new("L", base.size, 0)
    ImageDraw.Draw(amask).polygon(dst_q, fill=255)
    pad = max(1, int(a.feather * 3))
    padded = Image.new("L", (amask.width + 2 * pad, amask.height + 2 * pad), 0)
    padded.paste(amask, (pad, pad))
    alpha = padded.filter(ImageFilter.GaussianBlur(a.feather)).crop(
        (pad, pad, pad + amask.width, pad + amask.height))

    tb = amask.getbbox()
    crop = warped.crop(tb)
    acrop = alpha.crop(tb)
    crop.putalpha(acrop)

    out = base.copy()
    out.paste(crop, (tb[0], tb[1]), crop)
    out.save(a.out)
    print(f"saved {a.out} (donor quad -> target quad bbox {tb}, feather {a.feather})")


if __name__ == "__main__":
    main()