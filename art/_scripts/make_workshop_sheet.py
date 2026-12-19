#!/usr/bin/env python3
"""Compose the Workshop building turnaround sheet (the gospel reference).

Keys the four canonical view rolls out of their green screens, cuts detail
close-ups from the canonical roll itself (truth, not re-imagination), and
lays out a labeled review sheet in buildings/workshop/sheets/. Also saves
each keyed view at full resolution for future sprite work.

Keying notes (why this is not just cleanup.py's key_out):
  * Edited rolls' backgrounds drift off pure #00FF00, so the chroma ramp
    leaves a semi-transparent green veil; any pixel still green-dominant
    (g - max(r,b) > 115) is snapped to fully transparent after keying.
  * The largest-component bbox crop can still contain speckle pixels inside
    the bbox, so non-kept components are zeroed before cropping.
  * Detail crops are keyed too, so green screen margins vanish into the
    cell background instead of shipping as rectangles of pure green.

Views (all single edit hops from the canonical roll, seed 106596010724):
  view1 canonical   lean-to bay + braced gable front-left, door wall front-right
  view2             long wall front-left, open lean-to bay front-right
  view3 rear        plain braced gable front-left, shuttered wall front-right
  view4 blind       blind long wall front-left, plain braced gable front-right
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cleanup import key_out  # chroma key ramp + despill

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
BLD = os.path.join(ART, "buildings", "workshop")
RAW = os.path.join(BLD, "raw")
CAND = os.path.join(BLD, "views")
SHEETS = os.path.join(BLD, "sheets")
os.makedirs(CAND, exist_ok=True)
os.makedirs(SHEETS, exist_ok=True)

VIEWS = [
    ("view1", "comfy-workshop-106596010724.png",
     "VIEW 1 - CANONICAL (lean-to gable left, door wall right)"),
    ("view2", "comfy-workshop-v2-28688396816.png",
     "VIEW 2 (long wall left, lean-to bay right)"),
    ("view3", "comfy-workshop-v3-523713702092.png",
     "VIEW 3 rear (plain gable left, shutters right)"),
    ("view4", "comfy-workshop-v4-621534324276.png",
     "VIEW 4 (blind wall left, plain gable right)"),
]

# Detail close-ups cropped from the canonical roll (2048x2048), keyed like views.
CROPS = [
    ("detail-bay", (470, 980, 1090, 1540),
     "DETAIL: workbench, tools, lantern, sawdust floor"),
    ("detail-gable", (460, 640, 1040, 1130),
     "DETAIL: braced gable, iron straps over the lean-to"),
    ("detail-roof", (860, 300, 1680, 810),
     "DETAIL: ridge beam, iron straps, mossy shingles"),
    ("detail-base", (640, 1320, 1400, 1800),
     "DETAIL: stone foundation, firewood, crates"),
]

BG = (24, 28, 32, 255)
CELL_BG = (33, 39, 44, 255)
LABEL = (196, 208, 200, 255)
MARGIN = 20
CELL_W = 640
VIEW_H = 640
DETAIL_H = 440
LABEL_H = 36


def key_and_clean(rgb_array, flood_bg=False):
    """Chroma key, snap drifted-green veil to transparent, keep largest
    component only, crop to its bbox. Returns RGBA PIL image.

    flood_bg=True (for rolls whose background drifts BELOW the snap threshold,
    e.g. later edit hops whose green dominance decays hop by hop): additionally
    clears every border-connected component of greenish pixels (dom > 70).
    Background touches the image border; moss and straw never do, so the flood
    removes drifted background blobs without touching interior greenery. A
    moss tuft directly welded to the silhouette edge would leak - rare, and
    visible as a roof-edge hole if it happens.
    """
    rgba = key_out(rgb_array)
    # Greenness must be measured on the INPUT rgb: key_out's despill caps the green
    # channel of exactly the background pixels we need to snap (dom 138 -> 40 after
    # despill), so measuring post-despill misses the whole veil.
    r = rgb_array[:, :, 0].astype(np.int16)
    g = rgb_array[:, :, 1].astype(np.int16)
    b = rgb_array[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    # Drifted backgrounds sit at greenness ~130-160, inside the chroma ramp's
    # partial-alpha zone; feathered edges bridge the veil to the building so the
    # component mask cannot drop it. Moss stays well under 115, so snapping
    # everything above 115 to transparent clears the veil without eating moss.
    rgba[:, :, 3] = np.where(dom > 115, 0, rgba[:, :, 3]).astype(np.uint8)
    if flood_bg:
        # Border-connected greenish components = drifted background (dominance
        # decays per hop, sometimes below the 115 snap). Interior greenery
        # (moss, straw) never touches the border, so it survives.
        greenish = dom > 70
        lab_g, _ = ndimage.label(greenish)
        border_labels = set(lab_g[0, :].tolist()) | set(lab_g[-1, :].tolist()) \
            | set(lab_g[:, 0].tolist()) | set(lab_g[:, -1].tolist())
        border_labels.discard(0)
        if border_labels:
            rgba[:, :, 3] = np.where(
                np.isin(lab_g, list(border_labels)), 0, rgba[:, :, 3]).astype(np.uint8)
    # Boundary despill: opaque greenish silhouette-edge pixels (dom ~60-115) slip past
    # both the chroma ramp and cleanup.py's despill (which only touches alpha<255),
    # leaving a green fringe. Cap their green toward max(r,b)+15, but only within 2px
    # of transparency so moss inside the roof keeps its saturation.
    a = rgba[:, :, 3]
    near = ndimage.binary_dilation(a == 0, structure=np.ones((3, 3), bool),
                                   iterations=2) & (a == 255)
    rr = rgba[:, :, 0].astype(np.int16)
    gg = rgba[:, :, 1].astype(np.int16)
    bb = rgba[:, :, 2].astype(np.int16)
    cap = np.maximum(rr, bb) + 15
    rgba[:, :, 1] = np.where(near, np.minimum(gg, cap), gg).astype(np.uint8)
    mask = a > 128
    lab, n = ndimage.label(mask)
    if n >= 1:
        sizes = ndimage.sum_labels(mask, lab, range(1, n + 1))
        keep = int(np.argmax(sizes)) + 1
        rgba[lab != keep, 3] = 0
    ys, xs = np.where(rgba[:, :, 3] > 0)
    if len(xs) == 0:
        raise ValueError("empty sprite")
    return Image.fromarray(rgba[ys.min():ys.max() + 1, xs.min():xs.max() + 1])


def keyed_file(fname):
    im = Image.open(os.path.join(RAW, fname)).convert("RGB")
    return key_and_clean(np.array(im))


def fit(img, box_w, box_h):
    s = min(box_w / img.width, box_h / img.height, 1.0)
    if s < 1.0:
        # Premultiply before resizing: LANCZOS over straight-alpha RGBA drags
        # the RGB of transparent pixels (despilled green/black) into the
        # silhouette edge as a fringe on the sheet.
        arr = np.array(img).astype(np.float64)
        arr[:, :, :3] *= (arr[:, :, 3:4] / 255.0)
        img = Image.fromarray(arr.astype(np.uint8), "RGBA").resize(
            (max(1, int(img.width * s)), max(1, int(img.height * s))),
            Image.Resampling.LANCZOS)
        arr = np.array(img).astype(np.float64)
        nz = arr[:, :, 3] > 0
        arr[nz, :3] = np.clip(arr[nz, :3] * 255.0 / arr[nz, 3][:, None], 0, 255)
        img = Image.fromarray(arr.astype(np.uint8), "RGBA")
    return img


def main():
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 19)
    except OSError:
        font = ImageFont.load_default()
    n = len(VIEWS)
    width = MARGIN + n * CELL_W + (n + 1) * 8
    height = MARGIN + LABEL_H + VIEW_H + 16 + LABEL_H + DETAIL_H + MARGIN
    sheet = Image.new("RGBA", (width, height), BG)
    draw = ImageDraw.Draw(sheet)

    x = MARGIN + 8
    for name, fname, label in VIEWS:
        img = keyed_file(fname)
        img.save(os.path.join(CAND, f"workshop-{name}.png"))
        cell = Image.new("RGBA", (CELL_W, VIEW_H), CELL_BG)
        fitted = fit(img, CELL_W - 40, VIEW_H - 40)
        cell.alpha_composite(fitted, ((CELL_W - fitted.width) // 2,
                                      (VIEW_H - fitted.height) // 2))
        draw.text((x + 4, MARGIN + 6), label, fill=LABEL, font=font)
        sheet.alpha_composite(cell, (x, MARGIN + LABEL_H))
        draw.rectangle([x, MARGIN + LABEL_H, x + CELL_W - 1,
                        MARGIN + LABEL_H + VIEW_H - 1], outline=(70, 80, 86, 255))
        x += CELL_W + 8

    canon_arr = np.array(
        Image.open(os.path.join(RAW, "comfy-workshop-106596010724.png")).convert("RGB"))
    x = MARGIN + 8
    y_top = MARGIN + LABEL_H + VIEW_H + 16
    for name, box, label in CROPS:
        crop = key_and_clean(canon_arr[box[1]:box[3], box[0]:box[2]])
        crop.save(os.path.join(CAND, f"workshop-{name}.png"))
        cell = Image.new("RGBA", (CELL_W, DETAIL_H), CELL_BG)
        fitted = fit(crop, CELL_W - 20, DETAIL_H - 20)
        cell.alpha_composite(fitted, ((CELL_W - fitted.width) // 2,
                                      (DETAIL_H - fitted.height) // 2))
        draw.text((x + 4, y_top - LABEL_H + 6), label, fill=LABEL, font=font)
        sheet.alpha_composite(cell, (x, y_top))
        draw.rectangle([x, y_top, x + CELL_W - 1, y_top + DETAIL_H - 1],
                       outline=(70, 80, 86, 255))
        x += CELL_W + 8

    dest = os.path.join(SHEETS, "comfy-workshop-turnaround.png")
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    main()