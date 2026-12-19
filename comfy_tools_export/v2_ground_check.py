#!/usr/bin/env python3
"""Review helper for VARIATION ground rolls.

Usage: python v2_ground_check.py <png> [--diag] [--thumb DIR]

- corner/center luminance ratio of the raw roll and of the flattened roll
  (flatten_lighting from make_ground_tile, clip 0.5-2.0);
- --diag: sample luminance along both diagonals of the flattened image and
  report variability + lag-1 autocorrelation, to verify a tilled-roll ridge
  direction (bottom-left -> top-right should show periodic structure on the
  BL->TR diagonal, not TL->BR);
- --thumb DIR: save a 768px review thumbnail (review copy only; the raw
  keeper file itself is never resized).
"""
import os
import sys

import numpy as np
from PIL import Image

sys.path.insert(0, os.path.join(os.path.dirname(__file__), '..', 'art', '_scripts'))
from make_ground_tile import flatten_lighting  # noqa: E402


def corner_center_ratio(arr):
    lum = arr.astype(np.float32).mean(axis=2)
    h, w = lum.shape
    c = max(8, min(h, w) // 10)
    corners = np.concatenate([
        lum[:c, :c].ravel(), lum[:c, -c:].ravel(),
        lum[-c:, :c].ravel(), lum[-c:, -c:].ravel()])
    center = lum[h // 2 - c:h // 2 + c, w // 2 - c:w // 2 + c]
    return corners.mean() / center.mean()


def diag_stats(arr):
    lum = arr.astype(np.float32).mean(axis=2)
    h, w = lum.shape
    n = min(h, w)
    bl_tr = np.array([lum[h - 1 - i, i] for i in range(n)])   # bottom-left -> top-right
    tl_br = np.array([lum[i, i] for i in range(n)])           # top-left -> bottom-right

    def stats(d):
        d = d - d.mean()
        ac = float(np.dot(d[:-1], d[1:]) / max(np.dot(d, d), 1e-6))
        return float(d.std()), ac

    return stats(bl_tr), stats(tl_br)


def main():
    path = sys.argv[1]
    diag = '--diag' in sys.argv
    thumb_dir = None
    if '--thumb' in sys.argv:
        thumb_dir = sys.argv[sys.argv.index('--thumb') + 1]

    im = Image.open(path).convert('RGB')
    raw = np.asarray(im, dtype=np.float32)
    flat = np.asarray(flatten_lighting(im), dtype=np.float32)
    print(f"size={im.size[0]}x{im.size[1]}")
    print(f"corner_center_raw={corner_center_ratio(raw):.3f}")
    print(f"corner_center_flattened={corner_center_ratio(flat):.3f}")
    print(f"mean_lum_flattened={flat.mean(axis=2).mean():.1f}")
    if diag:
        (bl_sd, bl_ac), (tb_sd, tb_ac) = diag_stats(flat)
        print(f"diag_bl_tr: std={bl_sd:.2f} lag1_ac={bl_ac:.3f}")
        print(f"diag_tl_br: std={tb_sd:.2f} lag1_ac={tb_ac:.3f}")
    if thumb_dir:
        os.makedirs(thumb_dir, exist_ok=True)
        thumb = im.copy()
        thumb.thumbnail((768, 768), Image.LANCZOS)
        out = os.path.join(thumb_dir, 'review_' + os.path.basename(path))
        thumb.save(out)
        print(f"thumb={out}")


if __name__ == '__main__':
    main()