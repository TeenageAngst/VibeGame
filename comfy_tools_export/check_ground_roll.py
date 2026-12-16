#!/usr/bin/env python3
"""Self-review helper for full-bleed ground rolls (variation pass).

Checks a raw roll against the keeper gates before promotion to art/terrain:
  * corner/center luminance ratio, pre- AND post-flatten (keeper gate:
    >= 0.90 after flatten_lighting -- review-lessons vignette prior;
    the model bakes radial falloff even with lighting pins)
  * mean luminance + RGB (palette-band sanity: pick keepers by band,
    not just content -- diablo "bright dusty" lesson)
  * optional --furrows: verifies which diagonal the furrow rows run along
    by comparing successive-sample luminance variance along both image
    diagonals (smooth along the rows, oscillating across them).

Usage:
    python check_ground_roll.py <img.png> [--furrows]
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "art" / "_scripts"))
from make_ground_tile import flatten_lighting  # noqa: E402


def center_square(im: Image.Image) -> Image.Image:
    w, h = im.size
    side = min(w, h)
    x0, y0 = (w - side) // 2, (h - side) // 2
    return im.crop((x0, y0, x0 + side, y0 + side))


def corner_center_ratio(im: Image.Image):
    arr = np.asarray(im.convert("RGB"), dtype=np.float32)
    lum = arr.mean(axis=2)
    s = lum.shape[0]
    k = max(8, s // 5)  # 20% blocks
    corners = np.concatenate([
        lum[:k, :k].ravel(), lum[:k, -k:].ravel(),
        lum[-k:, :k].ravel(), lum[-k:, -k:].ravel()])
    c = s // 2
    half = k // 2
    center = lum[c - half:c + half, c - half:c + half]
    return corners.mean() / max(center.mean(), 1e-6), lum.mean()


def furrow_check(im: Image.Image):
    """Return (diff_std_BLTR, diff_std_TLBR). Lower = smoother along that
    diagonal = furrows run along it. Direction cue is a coin-flip (A2/r2
    mirrored lesson), so verify per roll."""
    lum = np.asarray(im.convert("RGB"), dtype=np.float32).mean(axis=2)
    s = lum.shape[0]
    t = np.linspace(0, s - 1, 500).astype(int)
    # bottom-left -> top-right: row s-1-t, col t ; top-left -> bottom-right: row t, col t
    bl_tr = lum[s - 1 - t, t]
    tl_br = lum[t, t]
    return (float(np.std(np.diff(bl_tr))), float(np.std(np.diff(tl_br))))


def main():
    if len(sys.argv) < 2:
        sys.exit("usage: check_ground_roll.py <img.png> [--furrows]")
    path = sys.argv[1]
    furrows = "--furrows" in sys.argv[2:]
    im = Image.open(path)
    im = center_square(im)
    print(f"file: {path}  size: {im.size[0]}x{im.size[1]}")

    raw_ratio, raw_mean = corner_center_ratio(im)
    print(f"pre-flatten  corner/center: {raw_ratio:.3f}   mean lum: {raw_mean:.1f}")

    flat = flatten_lighting(im)
    flat_ratio, flat_mean = corner_center_ratio(flat)
    gate = "PASS" if flat_ratio >= 0.90 else "FAIL (reroll)"
    print(f"post-flatten corner/center: {flat_ratio:.3f}   mean lum: {flat_mean:.1f}"
          f"   [gate >=0.90: {gate}]")

    rgb = np.asarray(flat.convert("RGB"), dtype=np.float32).reshape(-1, 3).mean(axis=0)
    print(f"post-flatten mean RGB: ({rgb[0]:.0f}, {rgb[1]:.0f}, {rgb[2]:.0f})")

    if furrows:
        d1, d2 = furrow_check(flat)
        direction = "bottom-left->top-right" if d1 < d2 else "top-left->bottom-right (MIRRED)"
        print(f"furrow diagonal: diff-std BL->TR {d1:.2f} vs TL->BR {d2:.2f}"
              f"  -> rows run {direction}")


if __name__ == "__main__":
    main()