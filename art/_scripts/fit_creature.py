#!/usr/bin/env python3
"""Fit the comfy creature rolls into 256x512 critter frames.

Contract (Main.Critters.cs AddCritter): one side-on idle frame, 256x512,
feet at y=480, art facing RIGHT (FlipH turns it around in-game). The rolls
are 2048x2048 t2i on a chroma-green backdrop that drifts dim per roll, so
each is keyed with cleanup.key_out_tolerant with tol probed from the
measured backdrop/subject distance (review-lessons: never assume the
backdrop is keyable), scaled DOWN-only to a per-creature target height,
and pasted bottom-center at (128, 480).

Target heights mirror the placeholder sprites they replace (fox 98,
reptile 104, centipede 52) plus owner-reviewed sizes for the three new
creatures. Mirrors: pebbleback and rot-husk rolls face LEFT, flipped here
so every frame faces right per the contract.

Sources in art/creatures/raw are NOT modified; frames land in
art/_generated/clean/ as comfy-critter-<name>.png, plus a contact sheet.
"""
import os
import sys
import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cleanup import key_out_tolerant  # reuse the game's keyer

RAW = r"D:\VibeGame\art\creatures\raw"
CLEAN = r"D:\VibeGame\art\_generated\clean"
FRAME_W, FRAME_H, FEET = 256, 512, 480

# (raw stem, frame name, target subject height, mirror_x)
CREATURES = [
    ("comfy-cursed-scarecrow-540625390835", "comfy-critter-scarecrow", 150, False),
    ("comfy-gnash-boar-367730460632", "comfy-critter-boar", 110, False),
    ("comfy-mossback-293967251325", "comfy-critter-mossback", 104, False),
    ("comfy-pebbleback-598716741916", "comfy-critter-pebbleback", 80, True),
    ("comfy-rot-husk-908486969484", "comfy-critter-rothusk", 140, True),
    ("comfy-starling-283624455174", "comfy-critter-starling", 100, False),
    ("comfy-thicket-critter-648027041582", "comfy-critter-thicket", 98, False),
]


def probe(rgb):
    """Border median colour + dominant channel value (the 'dom' probe)."""
    border = np.concatenate([
        rgb[0, :, :].reshape(-1, 3), rgb[-1, :, :].reshape(-1, 3),
        rgb[:, 0, :].reshape(-1, 3), rgb[:, -1, :].reshape(-1, 3)])
    ref = np.median(border.astype(np.float32), axis=0)
    dom = float(np.median(border[:, 1].astype(np.float32)))  # green channel
    return ref, dom


def tol_for(rgb, ref):
    """Pick tol from measured backdrop/subject distance: subjects here are
    dark grey/brown/teal, far from any green, so tol can sit high; cap at
    110 per the C2 lesson (tol=110 was safe at ~185 subject distance)."""
    a = rgb.astype(np.float32)
    d = np.sqrt(((a - ref) ** 2).sum(axis=2))
    # subject-ish pixels: far from the backdrop; take a conservative
    # percentile so a few tinted backdrop pixels can't drive tol down
    far = d[d > np.percentile(d, 50)]
    nearest = float(np.percentile(far, 1)) if far.size else 185.0
    return float(min(110.0, max(60.0, nearest / 2.0))), nearest


frames = []
for stem, name, target_h, mirror in CREATURES:
    rgb = np.array(Image.open(os.path.join(RAW, stem + ".png")).convert("RGB"))
    ref, dom = probe(rgb)
    tol, nearest = tol_for(rgb, ref)
    rgba = key_out_tolerant(rgb, tol)
    a = rgba[:, :, 3]
    ys, xs = np.where(a > 128)
    if xs.size == 0:
        print(f"{name}: KEYING FAILED (empty)")
        continue
    x0, y0, x1, y1 = xs.min(), ys.min(), xs.max() + 1, ys.max() + 1
    subj = rgba[y0:y1, x0:x1]
    scale = target_h / (y1 - y0)
    w = max(1, round(subj.shape[1] * scale))
    h = target_h
    im = Image.fromarray(subj).resize((w, h), Image.LANCZOS)
    if mirror:
        im = im.transpose(Image.FLIP_LEFT_RIGHT)
    frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    frame.alpha_composite(im, (int(round(FRAME_W / 2 - w / 2)), FEET - h))
    frame.save(os.path.join(CLEAN, name + ".png"))
    # green-fringe probe on the keyed silhouette edge
    fa = np.array(frame)[:, :, 3]
    edge = (fa > 128) & (np.roll(fa, 1, 0) < 128) | (fa > 128) & (np.roll(fa, -1, 0) < 128)
    fr = np.array(frame).astype(np.float32)
    fringe = int(((fr[:, :, 1] > fr[:, :, 0] + 30) & (fr[:, :, 1] > fr[:, :, 2] + 30) & edge).sum())
    frames.append(frame)
    print(f"{name}: dom={dom:.0f} tol={tol:.0f} (nearest subj {nearest:.0f}) "
          f"subject {x1-x0}x{y1-y0} -> {w}x{h} feet@{FEET} fringe_px={fringe}")

# contact sheet: 4 across, dark backdrop
sheet = Image.new("RGBA", (FRAME_W * 4, FRAME_H * 2), (24, 40, 24, 255))
for i, f in enumerate(frames):
    sheet.alpha_composite(f, ((i % 4) * FRAME_W, (i // 4) * FRAME_H))
sheet.convert("RGB").save(os.path.join(CLEAN, "_preview-comfy-creatures.png"))
print("wrote _preview-comfy-creatures.png")