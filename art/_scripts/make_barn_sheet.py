#!/usr/bin/env python3
"""Compose the Barn building turnaround sheet (the gospel reference).

Mirrors make_workshop_sheet.py but reuses its keying pipeline (key_and_clean,
fit) instead of duplicating it: the green-veil snap, boundary despill,
largest-component crop and premultiply-on-resize rules are building-agnostic.

Views (single edit hops, each re-anchored on its predecessor):
  view1 canonical   blank long wall front-left, door gable + hayloft front-right
  view2             door gable front-left, opposite long wall front-right
  view3             long wall front-left, plain gable front-right
  view4             plain gable front-left, long wall front-right
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from make_workshop_sheet import (key_and_clean, fit, BG, CELL_BG, LABEL,
                                 MARGIN, CELL_W, VIEW_H, DETAIL_H, LABEL_H)

HERE = os.path.dirname(os.path.abspath(__file__))
BLD = os.path.join(os.path.dirname(HERE), "buildings", "barn")
RAW = os.path.join(BLD, "raw")
VIEWS_DIR = os.path.join(BLD, "views")
SHEETS = os.path.join(BLD, "sheets")
os.makedirs(VIEWS_DIR, exist_ok=True)
os.makedirs(SHEETS, exist_ok=True)

VIEWS = [
    ("view1", "comfy-barn-459702078276.png",
     "VIEW 1 - CANONICAL (blank long wall left, door gable + hayloft right)"),
    ("view2", "comfy-barn-v2-908459691579.png",
     "VIEW 2 (door gable left, opposite long wall right)"),
    ("view3", "comfy-barn-v3-711738506172.png",
     "VIEW 3 (long wall left, plain gable right)"),
    ("view4", "comfy-barn-v4-755858348875.png",
     "VIEW 4 (plain gable left, long wall right)"),
]

# Detail close-ups cropped from the canonical roll (2048x2048), keyed like views.
CROPS = [
    ("detail-doors", (1200, 1050, 1820, 1850),
     "DETAIL: double plank doors, strap hinges, slide latch"),
    ("detail-hayloft", (1280, 540, 1750, 1060),
     "DETAIL: hayloft opening, winch beam, straw spill"),
    ("detail-roof", (400, 150, 1500, 800),
     "DETAIL: uneven oxblood/grey shingles, moss, broken edges"),
    ("detail-base", (500, 1450, 1500, 2000),
     "DETAIL: stone foundation, straw bales, pitchfork"),
]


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
        img = key_and_clean(rgb, flood_bg=True)
        img.save(os.path.join(VIEWS_DIR, f"barn-{name}.png"))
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
        Image.open(os.path.join(RAW, "comfy-barn-459702078276.png")).convert("RGB"))
    x = MARGIN + 8
    y_top = MARGIN + LABEL_H + VIEW_H + 16
    for name, box, label in CROPS:
        crop = key_and_clean(canon_arr[box[1]:box[3], box[0]:box[2]])
        crop.save(os.path.join(VIEWS_DIR, f"barn-{name}.png"))
        cell = Image.new("RGBA", (CELL_W, DETAIL_H), CELL_BG)
        fitted = fit(crop, CELL_W - 20, DETAIL_H - 20)
        cell.alpha_composite(fitted, ((CELL_W - fitted.width) // 2,
                                      (DETAIL_H - fitted.height) // 2))
        draw.text((x + 4, y_top - LABEL_H + 6), label, fill=LABEL, font=font)
        sheet.alpha_composite(cell, (x, y_top))
        draw.rectangle([x, y_top, x + CELL_W - 1, y_top + DETAIL_H - 1],
                        outline=(70, 80, 86, 255))
        x += CELL_W + 8

    dest = os.path.join(SHEETS, "comfy-barn-turnaround.png")
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    main()