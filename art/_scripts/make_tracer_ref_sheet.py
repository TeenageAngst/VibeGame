#!/usr/bin/env python3
"""Compose Tracer's character reference sheet in the official OW1 guide style:
full-body render on a light panel + canonical color specs + detail crops.

Source: tracer-fullbody.png (generated full-body reference, keyed transparent)
and the official color codes from _tracer-official-reference.pdf p1.
"""
import os

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
OW = os.path.join(ART, "characters", "refs", "overwatch")
SHEETS = os.path.join(ART, "characters", "sheets")

SPECS = [
    # official p1 prints "Blue Accents #4dffe" - a 5-digit hex (truncated in the
    # source PDF). Normalized to #44dffe (cyan) for the swatch; label keeps both.
    ("Blue Accents", "#44dffe", "#4dffe"),
    ("Jacket", "#8c684e", None),
    ("Orange Upr", "#ffcf35", None),
    ("Orange Lwr", "#ce532a", None),
    ("Straps", "#46423f", None),
]

CROPS = [
    ("Face / goggles", (250, 0, 820, 520)),
    ("Chest core", (300, 550, 920, 1180)),
    ("Boots", (140, 2880, 1120, 3424)),
]

BG = (240, 242, 244, 255)
PANEL = (252, 252, 252, 255)
INK = (40, 44, 48, 255)
SUB = (110, 118, 124, 255)


def main():
    try:
        big = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 96)
        mid = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 34)
        small = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 26)
    except OSError:
        big = mid = small = ImageFont.load_default()

    full = Image.open(os.path.join(OW, "tracer-fullbody.png"))
    W, H = 2600, 1900
    sheet = Image.new("RGBA", (W, H), BG)
    d = ImageDraw.Draw(sheet)

    # left panel: full body
    pw, ph = 1000, H - 120
    d.rectangle([60, 60, 60 + pw, 60 + ph], fill=PANEL, outline=(200, 204, 208, 255))
    scale = min((pw - 80) / full.width, (ph - 80) / full.height)
    fitted = full.resize((int(full.width * scale), int(full.height * scale)),
                         Image.LANCZOS)
    sheet.alpha_composite(fitted, (60 + (pw - fitted.width) // 2,
                                   60 + (ph - fitted.height) // 2))

    x = 60 + pw + 80
    d.text((x, 70), "TRACER", fill=INK, font=big)
    d.text((x, 190), "full-body generated reference - official OW1 color specs",
           fill=SUB, font=small)

    # swatches
    y = 280
    d.text((x, y), "COLOR SPECS (official reference guide p1)", fill=INK, font=mid)
    y += 60
    for name, hexv, printed in SPECS:
        rgb = tuple(int(hexv[i:i + 2], 16) for i in (1, 3, 5))
        d.rectangle([x, y, x + 70, y + 70], fill=rgb + (255,),
                    outline=(120, 124, 128, 255))
        label = f"{name}  {hexv}" if printed is None else \
            f"{name}  {hexv} (guide p1 prints {printed})"
        d.text((x + 95, y + 8), label, fill=INK, font=mid)
        y += 95

    # detail crops
    y += 30
    d.text((x, y), "DETAILS (from the full-body reference)", fill=INK, font=mid)
    y += 60
    cx = x
    for label, box in CROPS:
        crop = full.crop(box)
        cw, ch = 420, 420
        s = min(cw / crop.width, ch / crop.height)
        crop = crop.resize((int(crop.width * s), int(crop.height * s)),
                           Image.LANCZOS)
        cell = Image.new("RGBA", (cw, ch), PANEL)
        cell.alpha_composite(crop, ((cw - crop.width) // 2, (ch - crop.height) // 2))
        sheet.alpha_composite(cell, (cx, y))
        d.rectangle([cx, y, cx + cw, y + ch], outline=(200, 204, 208, 255))
        d.text((cx, y + ch + 8), label, fill=SUB, font=small)
        cx += cw + 30

    dest = os.path.join(SHEETS, "tracer-ref-sheet.png")
    os.makedirs(SHEETS, exist_ok=True)
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    main()