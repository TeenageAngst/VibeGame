#!/usr/bin/env python3
"""Full-bleed ground texture -> game tile diamond.

Unlike cleanup.py's place_tile (which keys a green-screen roll and fits
the diamond to the keyed bbox), the family ground-tile pipeline rolls
full-bleed square textures (no chroma background -- green keying risks
eating mossy/verdant tiles, see style-bibles.md). This script masks the
inscribed diamond of a square texture, squashes it to the iso tile ratio,
and pastes it into the 256x512 RGBA frame at y=373 (tile diamond
256x139), matching the Kenney/cleanup.py contract.

Usage:
    python make_ground_tile.py <input.png> <output.png>

Input: any square (or near-square) full-bleed texture; the center square
region is used. Output: 256x512 RGBA tile frame.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

FRAME_W, FRAME_H = 256, 512
TILE_TOP = 373
TILE_H = 139


def flatten_lighting(im: Image.Image) -> Image.Image:
    """Remove baked vignette/gradient from a full-bleed ground texture.

    t2i rolls bake radial falloff into texture surfaces (scifi farm-dirt
    roll 1: edge/center lum 0.921; roll 2 with lighting pins: 0.740 — the
    pins alone did not hold). Deterministic fix: divide the image by its
    own low-pass luminance field and renormalize to the global mean, so
    high-frequency detail (plating, grain, scatter) is untouched while the
    slow lighting field is flattened to uniform.
    """
    arr = np.asarray(im.convert("RGB"), dtype=np.float32)
    blur = np.asarray(
        im.convert("RGB").filter(
            ImageFilter.GaussianBlur(max(8, im.size[0] // 12))),
        dtype=np.float32)
    mean = arr.mean(axis=2, keepdims=True).mean()
    scale = np.clip(mean / np.maximum(blur.mean(axis=2, keepdims=True), 1e-6),
                    0.5, 2.0)
    out = np.clip(arr * scale, 0, 255).astype(np.uint8)
    return Image.fromarray(out)


def make_tile(src_path: str, out_path: str, flatten: bool = True) -> None:
    im = Image.open(src_path).convert("RGB")
    w, h = im.size
    side = min(w, h)
    x0, y0 = (w - side) // 2, (h - side) // 2
    im = im.crop((x0, y0, x0 + side, y0 + side))
    if flatten:
        im = flatten_lighting(im)

    # Inscribed diamond: top, right, bottom, left vertices of the square.
    mask = Image.new("L", (side, side), 0)
    ImageDraw.Draw(mask).polygon(
        [(side // 2, 0), (side - 1, side // 2),
         (side // 2, side - 1), (0, side // 2)],
        fill=255)
    # Soften the diamond edge by ~1px so the tile anti-aliases in-game.
    mask = mask.filter(ImageFilter.GaussianBlur(0.8))

    im.putalpha(mask)
    # Squash to the iso tile ratio (top-down ground viewed at 2:1).
    tile = im.resize((FRAME_W, TILE_H), Image.LANCZOS)
    frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    frame.alpha_composite(tile, (0, TILE_TOP))
    frame.save(out_path)
    print(f"wrote {out_path} ({FRAME_W}x{FRAME_H}, diamond y={TILE_TOP})")


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit("usage: make_ground_tile.py <input.png> <output.png>")
    make_tile(sys.argv[1], sys.argv[2])