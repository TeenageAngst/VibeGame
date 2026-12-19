#!/usr/bin/env python3
"""In-place region recolor: affine color transfer inside a mask, geometry untouched.

Companion to patch_composite.py. patch_composite moves DONOR PIXELS (geometry) onto a
target; this tool keeps the target's own pixels (structure, shading, grain) and remaps
their per-channel color statistics onto a reference region's statistics - for when a
masked fill has the right structure but drifted color/style, and no same-plane donor
exists. Deterministic, no GPU.

Per channel: out = (px - mean_t) / std_t * std_r + mean_r, blended by --strength,
applied through a feathered alpha so the boundary blends instead of cutting.

Usage:
  py recolor_region.py --base base.png --mask mask.png \
      --ref-polygon "x,y;x,y;..." [--feather 4] [--strength 1.0] --out out.png
"""
import argparse

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def poly_mask(size, poly):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(poly, fill=255)
    return m


def stats(arr, mask):
    px = arr[mask > 128]
    if len(px) == 0:
        raise ValueError("empty region for stats")
    flat = px.reshape(-1, 3)
    return flat.mean(axis=0), np.maximum(flat.std(axis=0), 1.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--mask", required=True, help="white=recolor, black=keep")
    ap.add_argument("--ref-polygon", required=True,
                    help="region on base whose color stats the masked region adopts")
    ap.add_argument("--feather", type=int, default=4)
    ap.add_argument("--strength", type=float, default=1.0)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    if not 0.0 <= a.strength <= 1.0:
        raise ValueError("--strength must be 0..1")
    if a.feather < 0:
        raise ValueError("--feather must be >= 0")

    base = Image.open(a.base).convert("RGB")
    mask = Image.open(a.mask).convert("L")
    if mask.size != base.size:
        raise ValueError(f"mask {mask.size} != base {base.size}")

    pts = []
    for p in a.ref_polygon.split(";"):
        if not p.strip():
            continue
        x, y = p.split(",")
        pts.append((float(x), float(y)))
    if len(pts) < 3:
        raise ValueError("--ref-polygon needs at least 3 points")

    arr = np.array(base, dtype=np.float64)
    mnp = np.array(mask)
    rmask = np.array(poly_mask(base.size, pts))

    tmean, tstd = stats(arr, mnp)
    rmean, rstd = stats(arr, rmask)
    print(f"masked mean {np.round(tmean, 1)} std {np.round(tstd, 1)}")
    print(f"ref    mean {np.round(rmean, 1)} std {np.round(rstd, 1)}")

    mapped = np.clip((arr - tmean) / tstd * rstd + rmean, 0, 255)
    out_arr = arr * (1 - a.strength) + mapped * a.strength

    # Feathered alpha from the mask so the boundary blends (same pad trick as
    # patch_composite: blur must not see black at the canvas edge).
    pad = max(1, int(a.feather * 3))
    padded = Image.new("L", (mask.width + 2 * pad, mask.height + 2 * pad), 0)
    padded.paste(mask, (pad, pad))
    alpha = padded.filter(ImageFilter.GaussianBlur(a.feather)).crop(
        (pad, pad, pad + mask.width, pad + mask.height))
    # Strength is already blended into out_arr above; scaling alpha by it too
    # would apply it twice (--strength 0.5 would land as a 0.25 blend).
    alpha = np.array(alpha, dtype=np.float64) / 255.0

    final = arr * (1 - alpha[..., None]) + out_arr * alpha[..., None]
    Image.fromarray(np.clip(final, 0, 255).astype(np.uint8)).save(a.out)
    print(f"saved {a.out} (strength {a.strength}, feather {a.feather})")


if __name__ == "__main__":
    main()