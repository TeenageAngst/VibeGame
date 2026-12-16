#!/usr/bin/env python3
"""Split a crop ladder with a tunable-tolerance key (strange-corn/starbloom).

key_out_tolerant's default tol=60 leaves a green rim when a blue/violet
glow blends into the chroma backdrop: the flood cut lands mid-gradient.
This wraps split_crop_ladder's clustering with a caller-set tol.

Usage: python exotic_split_tol.py LADDER.png CROP --tol 110 [--check NAME]
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, r"D:\VibeGame\comfy_tools_export")
sys.path.insert(0, r"D:\VibeGame\art\_scripts")
import cleanup  # noqa: E402
import split_crop_ladder as scl  # noqa: E402


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("ladder")
    ap.add_argument("crop")
    ap.add_argument("--tol", type=float, default=110.0)
    ap.add_argument("--out", default=r"D:\VibeGame\art\objects\raw")
    ap.add_argument("--check", metavar="NAME")
    args = ap.parse_args()

    rgb = np.array(Image.open(args.ladder).convert("RGB"))
    rgba = cleanup.key_out_tolerant(rgb, tol=args.tol)
    h, w = rgba.shape[:2]
    lab, comps = scl.components(rgba)
    if len(comps) < 4:
        print(f"WARNING: only {len(comps)} components >= {scl.MIN_COMPONENT}px")
    groups = scl.group_gap(comps)
    groups = [g for g in groups if g]
    if len(groups) != 4:
        raise SystemExit(f"expected 4 clusters, got {len(groups)}")

    os.makedirs(args.out, exist_ok=True)
    crops = []
    for gi, g in enumerate(groups, 1):
        ids = [comps[i][0] for i in g]
        crop, area = scl.crop_of(rgba, lab, ids)
        name = f"comfy-crop-{args.crop}-stage{gi}.png"
        Image.fromarray(crop).save(os.path.join(args.out, name))
        crops.append((name, crop))
        print(f"stage{gi}: {name}  {crop.shape[1]}x{crop.shape[0]}  area={area}")

    if args.check:
        canvas_w = sum(c.shape[1] for _, c in crops) + 40 * len(crops)
        canvas = Image.new("RGBA", (canvas_w, h), (90, 90, 90, 255))
        x = 0
        for _, crop in crops:
            canvas.alpha_composite(Image.fromarray(crop), (x, 0))
            x += crop.shape[1] + 40
        out = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                           args.check)
        canvas.convert("RGB").save(out)
        print(f"check composite: {out}")


if __name__ == "__main__":
    main()
