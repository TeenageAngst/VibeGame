#!/usr/bin/env python3
"""Split a four-stage crop growth ladder into stage sprites.

Pipeline (crop-batch brief 2026-12-16):
  cleanup.key_out (pure-green ramp) -> scipy.ndimage.label on alpha>128
  -> group components into 4 clusters by x-centroid (largest-gap split,
  quarter-band fallback) -> crop each cluster to its bbox -> save
  comfy-crop-<crop>-stage1..4.png.

Never resizes. Working/check files stay in comfy_tools_export; only the
four stage sprites are written to the output dir.

Usage:
  python split_crop_ladder.py LADDER.png CROP [--out DIR] [--tolerant]
                               [--mode gap|band] [--check NAME]
"""
import argparse
import os
import sys

import numpy as np
from PIL import Image
from scipy import ndimage

sys.path.insert(0, r"D:\VibeGame\art\_scripts")
import cleanup  # noqa: E402  (key_out / key_out_tolerant)

TOOLKIT = os.path.dirname(os.path.abspath(__file__))
MIN_COMPONENT = 200  # px; drops keying speckle, keeps even tiny sprouts


def key_roll(path, tolerant=False):
    rgb = np.array(Image.open(path).convert("RGB"))
    if tolerant:
        return cleanup.key_out_tolerant(rgb)
    return cleanup.key_out(rgb)


def components(rgba):
    """Opaque components >= MIN_COMPONENT px as (label, area, cx, cy)."""
    mask = rgba[:, :, 3] > 128
    lab, n = ndimage.label(mask)
    if n == 0:
        return lab, []
    sizes = ndimage.sum_labels(mask, lab, range(1, n + 1))
    coms = ndimage.center_of_mass(mask, lab, range(1, n + 1))
    comps = [(i + 1, int(s), float(cx), float(cy))
             for i, (s, (cy, cx)) in enumerate(zip(sizes, coms))
             if s >= MIN_COMPONENT]
    return lab, comps


def group_gap(comps):
    """4 clusters by x-centroid: cut at the 3 largest centroid gaps."""
    order = sorted(range(len(comps)), key=lambda i: comps[i][2])
    gaps = sorted(((comps[order[k + 1]][2] - comps[order[k]][2], k)
                   for k in range(len(order) - 1)), reverse=True)
    cuts = sorted(k for _, k in gaps[:3])
    groups, start = [], 0
    for k in cuts + [len(order) - 1]:
        groups.append(order[start:k + 1])
        start = k + 1
    return groups


def group_band(comps, width):
    """4 clusters by quarter-band of x-centroid (even-spacing fallback)."""
    groups = [[] for _ in range(4)]
    for i, (_, _, cx, _) in enumerate(comps):
        groups[min(3, int(cx / (width / 4)))].append(i)
    return groups


def crop_of(rgba, lab, ids):
    """RGBA crop of the listed components, bbox from a 2px dilation so
    the semi-transparent anti-alias fringe survives the cut."""
    sel = np.isin(lab, ids)
    ys, xs = np.where(sel)
    y0, y1 = max(ys.min() - 2, 0), min(ys.max() + 3, rgba.shape[0])
    x0, x1 = max(xs.min() - 2, 0), min(xs.max() + 3, rgba.shape[1])
    return rgba[y0:y1, x0:x1], int(sel.sum())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("ladder")
    ap.add_argument("crop")
    ap.add_argument("--out", default=r"D:\VibeGame\art\objects\raw")
    ap.add_argument("--tolerant", action="store_true",
                    help="use key_out_tolerant (tinted backdrop rescue)")
    ap.add_argument("--mode", choices=["gap", "band"], default="gap")
    ap.add_argument("--check", metavar="NAME",
                    help="also save a gray composite for keying review")
    args = ap.parse_args()

    rgba = key_roll(args.ladder, args.tolerant)
    h, w = rgba.shape[:2]
    lab, comps = components(rgba)
    if len(comps) < 4:
        print(f"WARNING: only {len(comps)} components >= {MIN_COMPONENT}px")
    groups = (group_gap(comps) if args.mode == "gap"
              else group_band(comps, w))
    groups = [g for g in groups if g]
    if len(groups) != 4:
        raise SystemExit(f"expected 4 clusters, got {len(groups)} -- "
                         "inspect, then re-run with --mode band")

    os.makedirs(args.out, exist_ok=True)
    crops = []
    for gi, g in enumerate(groups, 1):
        ids = [comps[i][0] for i in g]
        crop, area = crop_of(rgba, lab, ids)
        name = f"comfy-crop-{args.crop}-stage{gi}.png"
        Image.fromarray(crop).save(os.path.join(args.out, name))
        xs = [comps[i][2] for i in g]
        crops.append((name, crop, area))
        print(f"stage{gi}: {name}  {crop.shape[1]}x{crop.shape[0]}  "
              f"area={area}  centroid-x {min(xs):.0f}..{max(xs):.0f}")

    if args.check:
        canvas_w = sum(c.shape[1] for _, c, _ in crops) + 40 * len(crops)
        canvas = Image.new("RGBA", (canvas_w, h), (90, 90, 90, 255))
        x = 0
        for _, crop, _ in crops:
            canvas.alpha_composite(Image.fromarray(crop), (x, 0))
            x += crop.shape[1] + 40
        out = os.path.join(TOOLKIT, args.check)
        canvas.convert("RGB").save(out)
        print(f"check composite: {out}")


if __name__ == "__main__":
    main()