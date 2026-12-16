#!/usr/bin/env python3
"""Compose a character turnaround reference sheet in the official-guide style:
a row of keyed full-body views (front / side / back) + canonical color specs.

Usage:
  py make_tracer_turnaround_sheet.py <title> <subtitle> <out.png> \
     --view "LABEL=path" --view ... [--spec "NAME=HEX" ...]

  <out.png> is resolved relative to the current working directory (run from
  the repo root, e.g. art/characters/sheets/<char>-turnaround.png).
"""
import argparse
import os

from PIL import Image, ImageDraw, ImageFont

BG = (240, 242, 244, 255)
PANEL = (252, 252, 252, 255)
INK = (40, 44, 48, 255)
SUB = (110, 118, 124, 255)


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
    ap.add_argument("--view", action="append", required=True,
                    help="LABEL=path (keyed RGBA), repeat per view")
    ap.add_argument("--spec", action="append", default=[],
                    help="NAME=HEX, repeat per swatch")
    a = ap.parse_args()

    views = []
    for v in a.view:
        label, path = v.split("=", 1)
        views.append((label, Image.open(path).convert("RGBA")))
    specs = []
    for s in a.spec:
        name, hexv = s.split("=", 1)
        specs.append((name, hexv))

    big = load_font("arialbd.ttf", 88)
    mid = load_font("arial.ttf", 32)
    small = load_font("arial.ttf", 26)

    n = len(views)
    cell_w, cell_h = 640, 1560
    col_x = 60 + n * (cell_w + 24) + 80
    W = col_x + 760
    H = cell_h + 200
    sheet = Image.new("RGBA", (W, H), BG)
    d = ImageDraw.Draw(sheet)

    x = 60
    for label, img in views:
        d.rectangle([x, 60, x + cell_w, 60 + cell_h], fill=PANEL,
                    outline=(200, 204, 208, 255))
        s = min((cell_w - 40) / img.width, (cell_h - 40) / img.height)
        fitted = img.resize((int(img.width * s), int(img.height * s)),
                            Image.LANCZOS)
        sheet.alpha_composite(fitted, (x + (cell_w - fitted.width) // 2,
                                       60 + (cell_h - fitted.height) // 2))
        d.text((x + 8, 60 + cell_h + 10), label, fill=SUB, font=mid)
        x += cell_w + 24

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

    dest = a.out
    os.makedirs(os.path.dirname(os.path.abspath(dest)), exist_ok=True)
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    main()