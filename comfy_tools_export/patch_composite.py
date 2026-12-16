#!/usr/bin/env python3
"""Donor-patch composite: fix a bad masked fill with pixels from the same render.

Instruction-edit models draw objects from a reference reliably but invent content
(camo/swirl) where a masked region crosses high-contrast structure. This tool skips
generation entirely for the patch: isolate a donor region from a source image with a
polygon mask + feathered alpha, optionally color-match it onto a base region, and
composite it over the target region so color and style match by construction.

Limitation (by design): assumes donor and target sit on the same iso plane, so the
donor crop is resized anisotropically into the target bbox - no shear/rotation.

Usage:
  py patch_composite.py --base base.png --donor donor.png \
      --donor-polygon "x,y;x,y;..." --target-polygon "x,y;x,y;..." \
      --feather 6 --out out.png [--color-ref-polygon "x,y;x,y;..."]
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
    # Floor the std: a near-flat donor region would otherwise blow the
    # affine up into clipped noise.
    return px.reshape(-1, 3).mean(axis=0), np.maximum(px.reshape(-1, 3).std(axis=0), 1.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--donor", required=True)
    ap.add_argument("--donor-polygon", required=True, help="x,y;x,y;... on donor")
    ap.add_argument("--target-polygon", required=True, help="x,y;x,y;... on base")
    ap.add_argument("--color-ref-polygon", default="", help="x,y;x,y;... on base whose stats the donor adopts")
    ap.add_argument("--feather", type=int, default=6)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    def parse_poly(s):
        pts = []
        for p in s.split(";"):
            if not p.strip():
                continue
            x, y = p.split(",")
            pts.append((float(x), float(y)))
        if len(pts) < 3:
            raise ValueError(f"polygon needs at least 3 points: {s!r}")
        return pts

    if a.feather < 0:
        raise ValueError("--feather must be >= 0")

    base = Image.open(a.base).convert("RGB")
    donor = Image.open(a.donor).convert("RGB")
    size = base.size
    if donor.size != size:
        raise ValueError(f"donor {donor.size} != base {size} (same-canvas coords assumed)")

    dmask = poly_mask(size, parse_poly(a.donor_polygon))
    tmask = poly_mask(size, parse_poly(a.target_polygon))
    db = dmask.getbbox()
    tb = tmask.getbbox()
    if not db or not tb:
        raise ValueError("empty polygon bbox")

    donor_arr = np.array(donor, dtype=np.float64)
    if a.color_ref_polygon:
        rmask = poly_mask(size, parse_poly(a.color_ref_polygon))
        dmean, dstd = stats(donor_arr, np.array(dmask))
        rmean, rstd = stats(np.array(base), np.array(rmask))
        lut = (donor_arr - dmean) / dstd * rstd + rmean
        donor_arr = np.clip(lut, 0, 255)
        print("color-matched donor stats onto base reference region")

    size_t = (tb[2] - tb[0], tb[3] - tb[1])
    crop = Image.fromarray(donor_arr.astype(np.uint8)).crop(db)
    crop = crop.resize(size_t, Image.Resampling.LANCZOS)
    alpha = dmask.crop(db).resize(size_t, Image.Resampling.LANCZOS)
    # Pad before blurring so alpha does not shrink where the polygon touches
    # the crop bbox edge (blur sees black outside the crop).
    pad = max(1, int(a.feather * 3))
    padded = Image.new("L", (alpha.width + 2 * pad, alpha.height + 2 * pad), 0)
    padded.paste(alpha, (pad, pad))
    alpha = padded.filter(ImageFilter.GaussianBlur(a.feather)).crop(
        (pad, pad, pad + alpha.width, pad + alpha.height))
    crop.putalpha(alpha)

    out = base.copy()
    out.paste(crop, (tb[0], tb[1]), crop)
    out.save(a.out)
    print(f"saved {a.out} (donor bbox {db} -> target bbox {tb}, feather {a.feather})")


if __name__ == "__main__":
    main()