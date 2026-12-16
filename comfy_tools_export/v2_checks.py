#!/usr/bin/env python3
"""One-off checks: ridge orientation (structure tensor), flower blob count,
diamond-crop preview."""
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

sys.path.insert(0, os.path.join(os.path.dirname(__file__), '..', 'art', '_scripts'))
from make_ground_tile import flatten_lighting  # noqa: E402

TMP = r'C:\Users\wooho\AppData\Local\Temp\opencode\v2_thumbs'


def orientation(path):
    im = flatten_lighting(Image.open(path).convert('RGB'))
    a = np.asarray(im.convert('L'), dtype=np.float32)
    gy, gx = np.gradient(a)
    # ridge direction is perpendicular to gradient; histogram gradient angles
    ang = (np.degrees(np.arctan2(gy, gx)) + 180) % 180  # gradient direction
    mag = np.hypot(gx, gy)
    hist, edges = np.histogram(ang, bins=36, range=(0, 180), weights=mag)
    top = np.argsort(hist)[-3:][::-1]
    print(f'{os.path.basename(path)}: dominant gradient angles '
          + ', '.join(f'{(edges[i]+edges[i+1])/2:.0f}deg(w={hist[i]:.0f})' for i in top))
    print('  (gradient 45deg => ridges run bottom-left->top-right "/"; '
          'gradient 135deg => ridges run top-left->bottom-right "\\")')


def blob_count(path, lo=170, sat_max=60, min_px=4, max_px=400):
    im = Image.open(path).convert('RGB')
    a = np.asarray(im, dtype=np.float32)
    lum = a.mean(axis=2)
    sat = a.max(axis=2) - a.min(axis=2)
    mask = (lum > lo) & (sat < sat_max)
    # simple connected components via scipy-free BFS on downscale
    from collections import deque
    lab = np.zeros(mask.shape, dtype=np.int32)
    n = 0
    sizes = []
    H, W = mask.shape
    for y in range(H):
        row = mask[y]
        for x in np.nonzero(row)[0]:
            if lab[y, x]:
                continue
            n += 1
            q = deque([(y, x)])
            lab[y, x] = n
            s = 0
            while q:
                cy, cx = q.popleft()
                s += 1
                for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    ny, nx = cy + dy, cx + dx
                    if 0 <= ny < H and 0 <= nx < W and mask[ny, nx] and not lab[ny, nx]:
                        lab[ny, nx] = n
                        q.append((ny, nx))
            sizes.append(s)
    keep = [s for s in sizes if min_px <= s <= max_px]
    print(f'{os.path.basename(path)}: bright blobs {min_px}-{max_px}px: {len(keep)}')


def diamond_preview(path, out):
    im = flatten_lighting(Image.open(path).convert('RGB'))
    w, h = im.size
    side = min(w, h)
    x0, y0 = (w - side) // 2, (h - side) // 2
    im = im.crop((x0, y0, x0 + side, y0 + side))
    mask = Image.new('L', (side, side), 0)
    from PIL import ImageDraw
    ImageDraw.Draw(mask).polygon(
        [(side // 2, 0), (side - 1, side // 2), (side // 2, side - 1), (0, side // 2)],
        fill=255)
    im.putalpha(mask)
    tile = im.resize((512, 278), Image.LANCZOS)
    frame = Image.new('RGBA', (512, 384), (40, 40, 40, 255))
    frame.alpha_composite(tile, (0, 60))
    frame.convert('RGB').save(out)
    print(f'diamond preview: {out}')


if __name__ == '__main__':
    base = r'D:\VibeGame\comfy_tools_export'
    orientation(os.path.join(base, 'generated_633686513790.png'))
    blob_count(os.path.join(base, 'generated_151351276420.png'))  # grass fantasy flowers
    diamond_preview(os.path.join(base, 'generated_708444739125.png'),
                    os.path.join(TMP, 'diamond_gravel_scifi.png'))