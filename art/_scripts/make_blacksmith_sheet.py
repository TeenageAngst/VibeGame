#!/usr/bin/env python3
"""Compose the Blacksmith building turnaround sheet (the gospel reference).

Mirrors make_barn_sheet.py and reuses the workshop keying pipeline
(key_and_clean, fit): green-veil snap, boundary despill, largest-component
crop, premultiply-on-resize.

Views (single edit hops off the canonical roll):
  view1 canonical   forge bay front-left, door wall front-right
  view2             door wall front-left, forge bay corner front-right
  view3 rear        chimney front-left, blind wall front-right
  view4             door + blind gable (forge posts at the far edge)
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_workshop_sheet import (key_and_clean, fit, BG, CELL_BG, LABEL,
                                 MARGIN, CELL_W, VIEW_H, DETAIL_H, LABEL_H)

HERE = os.path.dirname(os.path.abspath(__file__))
BLD = os.path.join(os.path.dirname(HERE), "buildings", "blacksmith")
RAW = os.path.join(BLD, "raw")
VIEWS_DIR = os.path.join(BLD, "views")
SHEETS = os.path.join(BLD, "sheets")
os.makedirs(VIEWS_DIR, exist_ok=True)
os.makedirs(SHEETS, exist_ok=True)

VIEWS = [
    ("view1", "comfy-blacksmith-725298253427.png",
     "VIEW 1 - CANONICAL (forge bay left, door wall right)"),
    ("view2", "comfy-blacksmith-v2-612122531903.png",
     "VIEW 2 (door wall left, forge corner right)"),
    ("view3", "comfy-blacksmith-v3-431600318970.png",
     "VIEW 3 rear (chimney left, blind wall right)"),
    ("view4", "comfy-blacksmith-v4-341511595171.png",
     "VIEW 4 (door + blind gable, forge posts at edge)"),
]

# Detail close-ups cropped from the canonical roll (2048x2048), keyed like views.
CROPS = [
    ("detail-forge", (90, 950, 1000, 2000),
     "DETAIL: forge hearth glow, anvil, tongs rack, lantern"),
    ("detail-chimney", (550, 80, 1350, 900),
     "DETAIL: stone chimney, slate shingles, moss, ridge straps"),
    ("detail-door", (1100, 1050, 1850, 1900),
     "DETAIL: plank door, iron hinges, quenching barrel"),
    ("detail-base", (150, 1450, 1150, 2040),
     "DETAIL: stone foundation + apron, coal pile, stump anvil"),
]


def key_view(rgb):
    """key_and_clean + an unconditional green snap for the smithy's open-bay
    gaps: background seen THROUGH the bay is an enclosed component flood_bg
    cannot reach, and drifted green sits under the 115 snap. The smithy has no
    true green anywhere (forge glow is amber, moss dominance stays < 60), so
    any pixel with dom > 90 is repainted pure green BEFORE keying - the
    standard ramp + snap then clear it with correct alignment."""
    r = rgb[:, :, 0].astype(np.int16)
    g = rgb[:, :, 1].astype(np.int16)
    b = rgb[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    rgb2 = rgb.copy()
    rgb2[dom > 90] = (0, 255, 0)
    return key_and_clean(rgb2, flood_bg=True)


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
        rgb = np.array(Image.open(os.path.join(RAW, fname)).convert("RGB"))
        img = key_view(rgb)
        img.save(os.path.join(VIEWS_DIR, f"blacksmith-{name}.png"))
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
        Image.open(os.path.join(RAW, "comfy-blacksmith-725298253427.png")).convert("RGB"))
    x = MARGIN + 8
    y_top = MARGIN + LABEL_H + VIEW_H + 16
    for name, box, label in CROPS:
        crop = key_and_clean(canon_arr[box[1]:box[3], box[0]:box[2]])
        crop.save(os.path.join(VIEWS_DIR, f"blacksmith-{name}.png"))
        cell = Image.new("RGBA", (CELL_W, DETAIL_H), CELL_BG)
        fitted = fit(crop, CELL_W - 20, DETAIL_H - 20)
        cell.alpha_composite(fitted, ((CELL_W - fitted.width) // 2,
                                      (DETAIL_H - fitted.height) // 2))
        draw.text((x + 4, y_top - LABEL_H + 6), label, fill=LABEL, font=font)
        sheet.alpha_composite(cell, (x, y_top))
        draw.rectangle([x, y_top, x + CELL_W - 1, y_top + DETAIL_H - 1],
                        outline=(70, 80, 86, 255))
        x += CELL_W + 8

    dest = os.path.join(SHEETS, "comfy-blacksmith-turnaround.png")
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    main()