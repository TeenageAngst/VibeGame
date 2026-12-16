#!/usr/bin/env python3
"""Compose a 4-pose character reference sheet (FRONT / LEFT / RIGHT / BACK).

Hard contract from the owner: the four poses must NOT overlap - they get
cropped and transformed into a 3D model. Two guarantees:
  1. sheet layout: one disjoint cell per pose with an explicit gap, so no
     crop box around one pose can touch another pose's silhouette;
  2. --crop-out DIR: each pose is ALSO exported as its own transparent PNG,
     cropped to its silhouette plus a uniform margin - the per-pose source
     files for 3D work, zero overlap by construction.

Usage (run from repo root):
  py art/_scripts/make_tracer_turnaround_sheet.py TITLE SUBTITLE out.png \
     --prefix tracer-nogun \
     --view "front=path" --view "left=path" --view "right=path" --view "back=path" \
     [--spec "NAME=HEX" ...] [--crop-out dir]
"""
import argparse
import os

from PIL import Image, ImageDraw, ImageFont

BG = (240, 242, 244, 255)
PANEL = (252, 252, 252, 255)
INK = (40, 44, 48, 255)
SUB = (110, 118, 124, 255)
GAP = 48          # explicit empty band between pose cells
PAD = 32          # figure padding inside its cell
CROP_MARGIN = 48  # uniform transparent margin around each exported pose


def load_font(name, size):
    try:
        return ImageFont.truetype(f"C:/Windows/Fonts/{name}", size)
    except OSError:
        return ImageFont.load_default()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("title")
    ap.add_argument("subtitle")
    ap.add_argument("out")
    ap.add_argument("--prefix", default="char")
    ap.add_argument("--view", action="append", required=True,
                    help="LABEL=path (keyed RGBA), repeat per pose")
    ap.add_argument("--spec", action="append", default=[])
    ap.add_argument("--crop-out", default=None)
    a = ap.parse_args()

    views = []
    for v in a.view:
        label, path = v.split("=", 1)
        views.append((label.lower(), Image.open(path).convert("RGBA")))
    want = ["front", "left", "right", "back"]
    have = [lbl for lbl, _ in views]
    missing = [w for w in want if w not in have]
    if missing:
        raise SystemExit(f"missing poses: {missing} - the 4-pose contract "
                         f"requires {want}")
    views.sort(key=lambda p: want.index(p[0]))
    specs = [s.split("=", 1) for s in a.spec]

    # per-pose crops first (source of truth for the sheet too)
    crops = {}
    if a.crop_out:
        os.makedirs(a.crop_out, exist_ok=True)
        for lbl, img in views:
            bbox = img.getbbox()
            x0, y0, x1, y1 = bbox
            x0 = max(0, x0 - CROP_MARGIN); y0 = max(0, y0 - CROP_MARGIN)
            x1 = min(img.width, x1 + CROP_MARGIN)
            y1 = min(img.height, y1 + CROP_MARGIN)
            cut = img.crop((x0, y0, x1, y1))
            dest = os.path.join(a.crop_out, f"{a.prefix}-{lbl}.png")
            cut.save(dest)
            crops[lbl] = cut
            print("crop:", dest, cut.size)

    big = load_font("arialbd.ttf", 88)
    mid = load_font("arial.ttf", 32)
    small = load_font("arial.ttf", 26)

    n = len(views)
    cell_w, cell_h = 620, 1560
    col_x = 60 + n * cell_w + (n - 1) * GAP + 80
    W = col_x + 760
    H = cell_h + 200
    sheet = Image.new("RGBA", (W, H), BG)
    d = ImageDraw.Draw(sheet)

    x = 60
    for lbl, img in views:
        # disjoint cell rectangle: crops around poses can never intersect
        d.rectangle([x, 60, x + cell_w, 60 + cell_h], fill=PANEL,
                    outline=(200, 204, 208, 255))
        src = crops.get(lbl, img)
        s = min((cell_w - 2 * PAD) / src.width, (cell_h - 2 * PAD) / src.height)
        fitted = src.resize((int(src.width * s), int(src.height * s)),
                            Image.LANCZOS)
        sheet.alpha_composite(fitted, (x + (cell_w - fitted.width) // 2,
                                       60 + (cell_h - fitted.height) // 2))
        d.text((x + 8, 60 + cell_h + 10), lbl.upper(), fill=SUB, font=mid)
        x += cell_w + GAP

    d.text((col_x, 80), a.title.upper(), fill=INK, font=big)
    d.text((col_x, 200), a.subtitle, fill=SUB, font=small)
    y = 280
    if specs:
        d.text((col_x, y), "COLOR SPECS", fill=INK, font=mid)
        y += 56
        for name, hexv in specs:
            rgb = tuple(int(hexv[i:i + 2], 16) for i in (1, 3, 5))
            d.rectangle([col_x, y, col_x + 60, y + 60], fill=rgb + (255,),
                        outline=(120, 124, 128, 255))
            d.text((col_x + 82, y + 12), f"{name}  {hexv}", fill=INK, font=mid)
            y += 84

    dest = a.out if os.path.isabs(a.out) else a.out
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    main()