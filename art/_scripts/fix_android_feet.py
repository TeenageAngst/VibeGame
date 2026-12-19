#!/usr/bin/env python3
"""Normalize the android sheet's feet row across every facing/frame.

The grab3d 2x sheets frame each 256x256 cell differently per direction:
measured feet (alpha bbox bottom) rows swing ~50px between facings, so a
single sprite offset seats the boots on some facings and leaves the
android floating above its shadow on others (owner-reported, 2026-12-19,
playtest/shots/alignment-shadowtest.png). This script shifts every cell
vertically so its feet land on a constant row, in place on the clean
sheets (the derived assets; the grab3d raw sources are untouched).

Feet target 240: the tallest android frame is ~150 rows, so the head
stays inside the 256 cell with room to spare.
"""
import os
import numpy as np
from PIL import Image

CLEAN = r"art/_generated/clean/android"
FEET_TARGET = 240
CELL = 256

for fname, cols, rows in [("android_iso_walk.png", 12, 8), ("android_iso_idle.png", 1, 8)]:
    path = os.path.join(CLEAN, fname)
    im = Image.open(path).convert("RGBA")
    assert im.size == (cols * CELL, rows * CELL), f"{fname}: unexpected size {im.size}"
    sheet = np.array(im)
    moved = 0
    for r in range(rows):
        for c in range(cols):
            cell = sheet[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL]
            ys = np.where(cell[:, :, 3] > 128)[0]
            if len(ys) == 0:
                print(f"{fname} r{r} c{c}: EMPTY cell")
                continue
            feet = ys.max()
            shift = FEET_TARGET - feet
            if shift == 0:
                continue
            head = ys.min()
            new_head = head + shift
            assert new_head >= 0, f"{fname} r{r} c{c}: head would clip ({new_head})"
            out = np.full_like(cell, (0, 0, 0, 0))
            src_y0 = max(0, -shift)
            src_y1 = min(CELL, CELL - shift)
            out[src_y0 + shift:src_y1 + shift] = cell[src_y0:src_y1]
            sheet[r * CELL:(r + 1) * CELL, c * CELL:(c + 1) * CELL] = out
            moved += 1
            print(f"{fname} r{r} c{c}: feet {feet} -> {FEET_TARGET} (shift {shift:+d})")
    Image.fromarray(sheet).save(path)
    print(f"{fname}: shifted {moved} cells, saved")