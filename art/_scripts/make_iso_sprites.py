#!/usr/bin/env python3
"""Build the isometric player and critter sprites.

Sources (downloaded once, CC0 / free-to-use-with-a-game):
  * Player: Grab3D "Character Sprites, 8 Directions" -> Farmer
    https://grab3d.com/sprites/character-sprites/  (CC0)
    2x iso frames are 256x256, pivot (128, 208), 1 m = 128 px.
  * Critters: Engvee free isometric packs
    - Fox:      https://engvee.itch.io/isometric-animated-fox  (free)
    - Reptile:  https://engvee.itch.io/animated-isometric-reptile  (free)
    - Centipede:https://engvee.itch.io/free-isometric-centipede  (free)
    2x frames are 256x256 (256 px per metre), same 2:1 iso camera.

Output contract (unchanged, so later art swaps stay cheap):
  256x512 RGBA, character's feet on y=480, centred on x=128.
  Scenes use centered=false, offset=(-128,-480).

The raw source zips live in %TEMP% while working; they are not
committed. Re-download them from the pages above to re-run this.
"""
import io
import os
import zipfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ART = os.path.dirname(HERE)
OUT = os.path.join(ART, "_generated", "clean")
CAND = os.path.join(ART, "_generated", "candidates")
TMP = os.environ.get("TEMP", "")

FRAME = (256, 512)
FEET_Y = 480
CENTER_X = 128

# Player: source pivot is between the feet, at (128, 208) in a 256 px cell.
PLAYER_SCALE = 1.45
PLAYER_PIVOT = (128, 208)
# Index = round(atan2(dy, dx) / 45 deg) mod 8, 0 = screen east.
PLAYER_DIRS = [
    ("e", "E"), ("se", "SE"), ("s", "S"), ("sw", "SW"),
    ("w", "W"), ("nw", "NW"), ("n", "N"), ("ne", "NE"),
]

# Critter source: (zip name, path inside zip); one side-on idle frame each.
CRITTERS = [
    ("critter-fox.png", "fox-256.zip", "256x256/Idle/Body/090/Idle_Body_090_0001.png"),
    ("critter-reptile.png", "reptile-256.zip", "256x256/Idle/Body/090/Idle_Body_090_0001.png"),
    # Centipede ships one 4x4 sheet per direction; frame 0 is top-left.
    ("critter-centipede.png", "centipede-sheets.zip", "x256p_Spritesheets/Idle/Idle_Body_090.png"),
]


def load_zip_frame(zip_name, member, cell=None):
    path = os.path.join(TMP, "itchdl", zip_name)
    with zipfile.ZipFile(path) as z:
        img = Image.open(io.BytesIO(z.read(member))).convert("RGBA")
    if cell:
        img = img.crop(cell)
    return img


def alpha_bbox(img):
    return img.getchannel("A").getbbox()


def place_at_feet(img, scale=1.0):
    """Scale, then centre horizontally and put the lowest pixel on FEET_Y."""
    bbox = alpha_bbox(img)
    if bbox is None:
        raise ValueError("empty sprite")
    crop = img.crop(bbox)
    w = max(1, round(crop.width * scale))
    h = max(1, round(crop.height * scale))
    crop = crop.resize((w, h), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", FRAME, (0, 0, 0, 0))
    x = CENTER_X - crop.width // 2
    y = FEET_Y - crop.height
    canvas.alpha_composite(crop, (x, y))
    return canvas


def place_by_pivot(img, scale, pivot):
    """Keep the source pivot on (CENTER_X, FEET_Y) so frames line up."""
    w = round(img.width * scale)
    h = round(img.height * scale)
    scaled = img.resize((w, h), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", FRAME, (0, 0, 0, 0))
    x = round(CENTER_X - pivot[0] * scale)
    y = round(FEET_Y - pivot[1] * scale)
    canvas.alpha_composite(scaled, (x, y))
    return canvas


def build_player():
    src_dir = os.path.join(
        TMP, "grab3d-farmer", "character-sprites-8-directions-farmer",
        "png", "2x", "iso", "farmer",
    )
    for slug, name in PLAYER_DIRS:
        path = os.path.join(src_dir, f"farmer_iso_idle_{name}_00.png")
        img = Image.open(path).convert("RGBA")
        out = place_by_pivot(img, PLAYER_SCALE, PLAYER_PIVOT)
        dest = os.path.join(OUT, f"farmer-{slug}.png")
        out.save(dest)
        print(dest, out.size)


def build_critters():
    for out_name, zip_name, member in CRITTERS:
        cell = (0, 0, 256, 256) if "centipede" in zip_name else None
        img = load_zip_frame(zip_name, member, cell)
        out = place_at_feet(img, 1.0)
        dest = os.path.join(OUT, out_name)
        out.save(dest)
        print(dest, out.size)


def build_sheet():
    """One-row review sheet: villager, farmer x4, critters, strange animal."""
    entries = [
        ("villager", os.path.join(OUT, "villager-1.png")),
        ("farmer S", os.path.join(OUT, "farmer-s.png")),
        ("farmer SE", os.path.join(OUT, "farmer-se.png")),
        ("farmer E", os.path.join(OUT, "farmer-e.png")),
        ("farmer N", os.path.join(OUT, "farmer-n.png")),
        ("fox", os.path.join(OUT, "critter-fox.png")),
        ("reptile", os.path.join(OUT, "critter-reptile.png")),
        ("centipede", os.path.join(OUT, "critter-centipede.png")),
        ("strange", os.path.join(OUT, "animal-strange.png")),
    ]
    cell_w, cell_h = 256, 512
    label_h = 34
    bg = (70, 110, 62, 255)
    sheet = Image.new("RGBA", (cell_w * len(entries), cell_h + label_h), bg)
    from PIL import ImageDraw, ImageFont
    font = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 22)
    draw = ImageDraw.Draw(sheet)
    for i, (label, path) in enumerate(entries):
        draw.text((i * cell_w + 12, 6), label, fill=(240, 245, 235, 255), font=font)
        img = Image.open(path).convert("RGBA")
        sheet.alpha_composite(img, (i * cell_w, label_h))
        draw.line([(i * cell_w, 0), (i * cell_w, sheet.height)], fill=(255, 255, 255, 40))
    os.makedirs(CAND, exist_ok=True)
    dest = os.path.join(CAND, "iso-sprite-review.png")
    sheet.convert("RGB").save(dest, quality=95)
    print(dest, sheet.size)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    build_player()
    build_critters()
    build_sheet()
