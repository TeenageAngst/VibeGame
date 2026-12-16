#!/usr/bin/env python3
"""Chroma-key cleanup for VibeGame art slice (art/pass).

Reads generated sheets from art/_generated/raw/, removes the pure
#00FF00 background to transparency, splits each sheet into its
subjects, and places each subject into a 256x512 RGBA frame matching
the Kenney pack layout (tiles: diamond 256x139 at y=373..512;
characters: bottom-anchored at y=480, like Kenney corn_E.png whose
alpha bbox is (15,292,216,483)).

Outputs to art/_generated/clean/. Also writes a _preview.png per
sheet composited on dark green so halos / leftover boxes are visible.
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(ROOT)
RAW = os.path.join(ART, "_generated", "raw")
CLEAN = os.path.join(ART, "_generated", "clean")
os.makedirs(CLEAN, exist_ok=True)

FRAME_W, FRAME_H = 256, 512
CHAR_BOTTOM = 480          # feet line, Kenney corn bottom is 483
TILE_TOP = 373             # Kenney dirt diamond top
TILE_H = 139               # 512 - 373


def key_out(rgb: np.ndarray) -> np.ndarray:
    """Return RGBA with pure-green background keyed to transparent.

    The gardener's green tunic/hat has greenness ~65-120, so the ramp
    must start above that: alpha is 255 below 130, 0 above RAMP_TOP,
    linear between, so anti-aliased edge pixels feather instead of
    leaving a hard halo, and despill edge pixels (alpha<255) so no
    green fringe survives.

    Pure-#00FF00 keying (legacy sheets). For rolls whose backdrop is not
    pure green -- moody scene lighting drags it dim/tinted (C2 enemy
    rolls, 2026-12-16: RGB(0,160,7), (0,207,11), (0,163,39)) -- use
    key_out_tolerant() instead; no fixed ramp can span those dom values
    (124-160) without colliding with the gardener's tunic (dom <=120).
    """
    r = rgb[:, :, 0].astype(np.int16)
    g = rgb[:, :, 1].astype(np.int16)
    b = rgb[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)  # 255 for pure green bg
    alpha = np.where(dom >= 246, 0,
                     np.where(dom <= 130, 255,
                              ((246 - dom) * 255 // 116).astype(np.int16)))
    alpha = alpha.astype(np.uint8)
    # Despill: on partially transparent edge pixels, pull green down
    # toward the other channels so no green fringe remains.
    edge = alpha < 255
    cap = np.maximum(r, b) + 40
    g2 = np.where(edge, np.minimum(g, cap), g)
    out = np.dstack([rgb[:, :, 0], g2.astype(np.uint8),
                     rgb[:, :, 2], alpha])
    return out


def key_out_tolerant(rgb: np.ndarray, tol: float = 60.0):
    """Key a NON-pure-green backdrop by edge connectivity + color tolerance.

    For rolls where scene lighting tinted the chroma backdrop dim or
    off-hue (C2 lesson): a fixed dom ramp cannot span dom 124-160 without
    eating the gardener's tunic (dom <=120). Instead: candidate = pixels
    within Euclidean `tol` of the border-color median; background =
    candidates connected to the image border. Interior green subjects
    (tunics, moss on shells) are never touched because they are not
    border-connected. 1px feather + despill on the boundary.
    """
    border = np.concatenate([
        rgb[0, :, :].reshape(-1, 3), rgb[-1, :, :].reshape(-1, 3),
        rgb[:, 0, :].reshape(-1, 3), rgb[:, -1, :].reshape(-1, 3)])
    ref = np.median(border.astype(np.float32), axis=0)
    dist = np.sqrt(((rgb.astype(np.float32) - ref) ** 2).sum(axis=2))
    # Every pixel within tolerance of the border median is backdrop --
    # border-connected OR in an enclosed pocket (gap under an outstretched
    # arm, belly speckle -- C1/C2 sheet review 2026-12-16). Subject greens
    # sit far outside `tol` (tunic ~118, moss ~112, teal sheen ~110 vs
    # tol 60), so dropping connectivity loses nothing and catches pockets.
    cand = dist < tol
    bg = cand
    alpha = np.where(bg, 0, 255).astype(np.uint8)
    # 1px feather so the diamond/subject edge anti-aliases in game.
    alpha = np.array(Image.fromarray(alpha).filter(
        ImageFilter.GaussianBlur(0.6)))
    edge = (alpha > 0) & (alpha < 255)
    cap = np.maximum(rgb[:, :, 0], rgb[:, :, 2]) + 40
    g2 = np.where(edge, np.minimum(rgb[:, :, 1], cap), rgb[:, :, 1])
    return np.dstack([rgb[:, :, 0], g2.astype(np.uint8),
                      rgb[:, :, 2], alpha])


def alpha_bbox(a: np.ndarray, thresh: int = 10):
    ys, xs = np.where(a > thresh)
    if len(xs) == 0:
        return None
    return xs.min(), ys.min(), xs.max() + 1, ys.max() + 1


def largest_component_crop(part: np.ndarray):
    """Crop a sheet region to its largest connected opaque component.

    The sheet thirds are not cleanly separated: wide hat brims cross
    the third boundaries, so a plain bbox would include a sliver of
    the neighbouring character and shrink the real one. Keeping only
    the largest component drops those fragments and any background
    speckle that survived the key.
    """
    from scipy import ndimage
    mask = part[:, :, 3] > 128
    lab, n = ndimage.label(mask)
    assert n >= 1, "no opaque pixels in region"
    sizes = ndimage.sum_labels(mask, lab, range(1, n + 1))
    keep = int(np.argmax(sizes)) + 1
    ys, xs = np.where(lab == keep)
    return part[ys.min():ys.max() + 1, xs.min():xs.max() + 1]


def place_character(crop: Image.Image, max_h: int, name: str):
    """Scale crop to fit max_h tall, paste bottom-anchored at y=480."""
    w, h = crop.size
    s = min(1.0, max_h / h, 220 / w)
    nw, nh = max(1, int(w * s)), max(1, int(h * s))
    crop = crop.resize((nw, nh), Image.LANCZOS)
    frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    frame.alpha_composite(crop, ((FRAME_W - nw) // 2, CHAR_BOTTOM - nh))
    frame.save(os.path.join(CLEAN, name))
    return frame


def diamond_mask(w: int, h: int, bbox):
    """Diamond polygon fitted to the tile's non-green bbox.

    The forest tile has one fern frond poking past the diamond's right
    edge; fitting the right vertex from the median right edge of the
    middle rows (where the diamond is widest) keeps the mask on the
    diamond instead of on the frond.
    """
    x0, y0, x1, y1 = bbox
    return [( (x0 + x1) // 2, y0), (x1 - 1, (y0 + y1) // 2),
            ((x0 + x1) // 2, y1 - 1), (x0, (y0 + y1) // 2)]


def place_tile(crop_rgba: np.ndarray, name: str):
    """Crop the diamond, mask it, scale to 256x139, paste at y=373."""
    a = crop_rgba[:, :, 3]
    bb = alpha_bbox(a)
    assert bb, name
    x0, y0, x1, y1 = bb
    # Right vertex: median right edge over the middle 30% of rows.
    rows = []
    for y in range(y0 + (y1 - y0) // 3, y0 + 2 * (y1 - y0) // 3):
        xs = np.where(a[y] > 10)[0]
        if len(xs):
            rows.append(xs.max())
    right = int(np.median(rows)) if rows else x1 - 1
    # Left vertex likewise, top/bottom from bbox extremes.
    rows_l = []
    for y in range(y0 + (y1 - y0) // 3, y0 + 2 * (y1 - y0) // 3):
        xs = np.where(a[y] > 10)[0]
        if len(xs):
            rows_l.append(xs.min())
    left = int(np.median(rows_l)) if rows_l else x0
    cx = (left + right) // 2
    poly = [(cx, y0), (right, (y0 + y1) // 2), (cx, y1 - 1),
            (left, (y0 + y1) // 2)]
    mask = Image.new("L", (crop_rgba.shape[1], crop_rgba.shape[0]), 0)
    ImageDraw.Draw(mask).polygon(poly, fill=255)
    img = Image.fromarray(crop_rgba)
    img.putalpha(Image.fromarray(np.minimum(
        np.array(img.getchannel("A")), np.array(mask))))
    tile = img.crop((left, y0, right + 1, y1))
    tile = tile.resize((FRAME_W, TILE_H), Image.LANCZOS)
    frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    frame.alpha_composite(tile, (0, TILE_TOP))
    frame.save(os.path.join(CLEAN, name))
    return frame


def sheet(path: str):
    im = Image.open(path).convert("RGB")
    return key_out(np.array(im))


def preview(frames, name: str):
    """Composite cleaned frames on dark green for visual inspection."""
    bg = (16, 60, 16, 255)
    w = FRAME_W * len(frames)
    sheet_img = Image.new("RGBA", (w, FRAME_H), bg)
    for i, f in enumerate(frames):
        sheet_img.alpha_composite(f, (i * FRAME_W, 0))
    sheet_img.convert("RGB").save(os.path.join(CLEAN, name))


def main():
    # --- Sheet 1: three villagers, 2736x912, thirds ---
    rgba = sheet(os.path.join(
        RAW, "media-generation-villagers-sheet-0-3be7c02b-ca93-4413-ab7c-eb6cf9b1d445.png"))
    h, w = rgba.shape[0], rgba.shape[1]
    third = w // 3
    frames, names = [], []
    for i, nm in enumerate(["villager-1.png", "villager-2.png", "villager-3.png"]):
        part = rgba[:, i * third:(i + 1) * third]
        crop = Image.fromarray(largest_component_crop(part))
        frames.append(place_character(crop, 230, nm))
        names.append(nm)
    preview(frames, "_preview-villagers.png")
    print("villagers:", names)

    # --- Sheet 2: exotic plant (left) + strange animal (right), halves ---
    rgba = sheet(os.path.join(
        RAW, "media-generation-exotic-plant-animal-0-9290d648-8b90-4bf5-9372-c03088744526.png"))
    h, w = rgba.shape[0], rgba.shape[1]
    half = w // 2
    frames = []
    for i, (nm, mh) in enumerate([("exotic-plant.png", 250),
                                  ("animal-strange.png", 170)]):
        part = rgba[:, i * half:(i + 1) * half]
        crop = Image.fromarray(largest_component_crop(part))
        frames.append(place_character(crop, mh, nm))
    preview(frames, "_preview-exotic.png")
    print("exotic: exotic-plant.png, animal-strange.png")

    # --- Sheet 3: three biome tiles, thirds ---
    rgba = sheet(os.path.join(
        RAW, "media-generation-biome-tiles-0-36f1e50e-5d4f-4bb5-873b-b13bd4dd5a5f.png"))
    h, w = rgba.shape[0], rgba.shape[1]
    third = w // 3
    frames = []
    for i, nm in enumerate(["ground-forest.png", "ground-mine.png",
                            "ground-exotic.png"]):
        part = rgba[:, i * third:(i + 1) * third]
        frames.append(place_tile(part, nm))
    preview(frames, "_preview-tiles.png")
    print("tiles: ground-forest.png, ground-mine.png, ground-exotic.png")


if __name__ == "__main__":
    main()
