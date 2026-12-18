#!/usr/bin/env python3
"""Fit the comfy object rolls (trees + gatherable props) into 256x512 frames.

Same contract as the critters (art/_scripts/fit_creature.py): key the dim
chroma-green backdrop with cleanup.key_out_tolerant (per-roll backdrop
probe), scale DOWN-only to a per-object target height, bottom-center with
feet at y=480. Trees are world decor (Main.World.cs BuildTrees); props
replace the Kenney gather-node sprites (Main.Gathering.cs). The four roof
rolls stay study assets (no world target yet) and are not fitted here.

Sources in art/objects/raw are NOT modified; frames land in
art/_generated/clean/ as comfy-object-<name>.png plus a contact sheet.
"""
import os
import sys
import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cleanup import key_out_tolerant  # reuse the game's keyer

RAW = r"D:\VibeGame\art\objects\raw"
CLEAN = r"D:\VibeGame\art\_generated\clean"
FRAME_W, FRAME_H, FEET = 256, 512, 480

# (raw stem, frame name, target subject height)
# Owner iso correction 2026-12-16: ground objects must be rendered with an
# isometric camera (top surfaces visible), not front elevation. The first
# pass's front-elevation rolls were replaced by the *-iso re-rolls below;
# the frames keep their names so the wiring is unchanged.
OBJECTS = [
    ("comfy-tree-farm-tree-iso-505882895769", "comfy-object-farm-tree", 220),
    ("comfy-tree-forest-oak-iso-381380972671", "comfy-object-forest-oak", 230),
    ("comfy-tree-forest-pine-iso-844553044863", "comfy-object-forest-pine", 240),
    ("comfy-tree-exotic-tree-iso-781475050364", "comfy-object-exotic-tree", 200),
    ("comfy-wood-logs-iso-955998025617", "comfy-object-wood-logs", 55),
    ("comfy-stone-pile-iso-370169423873", "comfy-object-stone-pile", 60),
    ("comfy-ore-node-iso-363764756139", "comfy-object-ore-node", 80),
    ("comfy-berry-bush-iso-844790296431", "comfy-object-berry-bush", 70),
]


def probe(rgb):
    border = np.concatenate([
        rgb[0, :, :].reshape(-1, 3), rgb[-1, :, :].reshape(-1, 3),
        rgb[:, 0, :].reshape(-1, 3), rgb[:, -1, :].reshape(-1, 3)])
    ref = np.median(border.astype(np.float32), axis=0)
    dom = float(np.median(border[:, 1].astype(np.float32)))
    return ref, dom


frames = []
for stem, name, target_h in OBJECTS:
    rgb = np.array(Image.open(os.path.join(RAW, stem + ".png")).convert("RGB"))
    ref, dom = probe(rgb)
    rgba = key_out_tolerant(rgb, 60)
    a = rgba[:, :, 3]
    ys, xs = np.where(a > 128)
    if xs.size == 0:
        print(f"{name}: KEYING FAILED (empty)")
        continue
    x0, y0, x1, y1 = xs.min(), ys.min(), xs.max() + 1, ys.max() + 1
    subj = rgba[y0:y1, x0:x1]
    # Fit inside the frame on BOTH axes: broad canopies are width-limited,
    # pines height-limited; feet stay at 480 either way.
    scale = min(target_h / (y1 - y0), 250.0 / (x1 - x0))
    w = max(1, round(subj.shape[1] * scale))
    h = max(1, round((y1 - y0) * scale))
    im = Image.fromarray(subj).resize((w, h), Image.LANCZOS)
    frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    frame.alpha_composite(im, (int(round(FRAME_W / 2 - w / 2)), FEET - h))
    frame.save(os.path.join(CLEAN, name + ".png"))
    frames.append(frame)
    print(f"{name}: dom={dom:.0f} subject {x1-x0}x{y1-y0} -> {w}x{h} feet@{FEET}")

sheet = Image.new("RGBA", (FRAME_W * 4, FRAME_H * 2), (24, 40, 24, 255))
for i, f in enumerate(frames):
    sheet.alpha_composite(f, ((i % 4) * FRAME_W, (i // 4) * FRAME_H))
sheet.convert("RGB").save(os.path.join(CLEAN, "_preview-comfy-objects.png"))
print("wrote _preview-comfy-objects.png")