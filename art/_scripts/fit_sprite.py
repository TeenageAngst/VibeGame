#!/usr/bin/env python3
"""Fit the keyed comfy crop growth stages into the game's sprite contract.

Reads art/objects/raw/comfy-crop-<crop>-stage1..4.png (already keyed RGBA,
original resolution — the sources are NOT modified) and writes fitted
256x512 frames to art/_generated/clean/comfy-crop-<crop>-stage1..4.png.

Usage: python fit_sprite.py [crop ...]   (default: corn)

Contract (cleanup.py place_character):
  - 256x512 transparent frame, sprite pasted bottom-center,
    feet/baseline at y=480.
  - scale DOWN only (never up), aspect preserved.

Scale rule: ONE shared factor for all four stages, chosen so the grown
stage4 lands at TARGET_GROWN_HEIGHT px tall — the on-screen footprint of
the Kenney corn it replaces (corn_E ~179px, cornDouble ~195px). A shared
factor keeps the artist's relative growth sizes (stage1 sprout -> stage4
tall stalk), so the plot visibly grows. Scaling each stage independently
to "fill" the 256x512 frame would make stage3/4 ~480px tall (3.75 tiles,
towering over the player) — verified absurd in a mockup — so the scale
targets the Kenney footprint instead, per the original art brief.

The parallel pass's keyed stage crops can carry green fringe inside the
alpha (residual chroma up to ~9% of opaque pixels). Fringe is purged
where it touches the transparent boundary band (leaf interiors are
legitimate green and stay), then despilled — same treatment
fit_crop_ladder.py established for the crop-catalog frames.
"""
import os
import sys

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # art/
RAW = os.path.join(ROOT, "objects", "raw")
CLEAN = os.path.join(ROOT, "_generated", "clean")
os.makedirs(CLEAN, exist_ok=True)

FRAME_W, FRAME_H = 256, 512
FEET = 480                 # baseline, cleanup.py character contract
# Owner 2026-12-19: stage 1 read faint at 0.75 zoom; crops accepted
# "slightly larger than Kenney". The grown-stage target moves 210 -> 240
# (~14% bump, still below the exotic placeholder's old 195px frame and
# well under the ~250px player sprite — no towering), and the SMALLEST
# stage gets a readability floor: a stage-1 mound under 42px is scaled up
# to 42px, guarded so it can never exceed stage 2 (growth order holds).
# The floor only touches genuinely tiny sprouts (corn's 28px); broad
# stage-1 mounds (potato, pumpkin) are already readable.
TARGET_GROWN_HEIGHT = 240  # stage4 px tall, modest bump over Kenney ~210
STAGE1_MIN_HEIGHT = 42     # readability floor for a faint stage 1


def purge_fringe(rgba):
    """Kill border-connected chroma fringe, then despill the rest."""
    out = rgba.astype(np.float32)
    r, g, b, a = out[:, :, 0], out[:, :, 1], out[:, :, 2], out[:, :, 3]
    chroma = (g > 140) & (g > r + 50) & (g > b + 50) & (a > 0)
    clear = a <= 128
    band = clear.copy()
    for _ in range(3):  # iterative dilation of the transparent region
        band |= (np.roll(band, 1, 0) | np.roll(band, -1, 0)
                 | np.roll(band, 1, 1) | np.roll(band, -1, 1))
    out[chroma & band, 3] = 0
    r, g, b, a = out[:, :, 0], out[:, :, 1], out[:, :, 2], out[:, :, 3]
    spill = (a > 0) & (g > np.maximum(r, b) + 40)
    out[spill, 1] = (out[spill, 0] + out[spill, 2]) / 2
    return np.clip(out, 0, 255).astype(np.uint8)


def fit_crop(crop):
    names = [f"comfy-crop-{crop}-stage{i}.png" for i in (1, 2, 3, 4)]
    imgs = [Image.fromarray(purge_fringe(
        np.array(Image.open(os.path.join(RAW, n)).convert("RGBA"))))
        for n in names]

    # Shared scale from the tallest stage (stage4) so it hits the target.
    tallest = max(im.height for im in imgs)
    scale = min(1.0, TARGET_GROWN_HEIGHT / tallest)  # never upscale

    out_names = []
    sizes = [(im.width, im.height) for im in imgs]
    for i, (name, im) in enumerate(zip(names, imgs)):
        w, h = sizes[i]
        nw, nh = max(1, int(round(w * scale))), max(1, int(round(h * scale)))
        # Stage-1 readability floor (see STAGE1_MIN_HEIGHT): scale a faint
        # sprout up, but never past stage 2's height so growth stays visible.
        if i == 0 and nh < STAGE1_MIN_HEIGHT:
            stage2_h = max(1, int(round(sizes[1][1] * scale)))
            if stage2_h >= STAGE1_MIN_HEIGHT + 16:
                bump = STAGE1_MIN_HEIGHT / nh
                nw, nh = max(1, int(round(nw * bump))), STAGE1_MIN_HEIGHT
        # Width guard: broad stage4s (potato mounds) must fit the frame.
        if nw > FRAME_W:
            extra = FRAME_W / nw
            nw, nh = FRAME_W, max(1, int(round(nh * extra)))
        sprite = im.resize((nw, nh), Image.LANCZOS)
        frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
        frame.alpha_composite(sprite, ((FRAME_W - nw) // 2, FEET - nh))
        out = os.path.join(CLEAN, name)
        frame.save(out)
        out_names.append(name)
        print(f"  {name}: {w}x{h} -> {nw}x{nh}  feet@{FEET}")
    print(f"[{crop}] shared scale = {scale:.4f} (target stage4 height "
          f"{TARGET_GROWN_HEIGHT}px)")

    # Lightweight preview on dark green (like cleanup.py) for review.
    bg = Image.new("RGBA", (FRAME_W * len(imgs), FRAME_H), (16, 60, 16, 255))
    for i, name in enumerate(out_names):
        bg.alpha_composite(Image.open(os.path.join(CLEAN, name)), (i * FRAME_W, 0))
    bg.convert("RGB").save(os.path.join(CLEAN, f"_preview-comfy-{crop}-stages.png"))
    print(f"  wrote _preview-comfy-{crop}-stages.png")


if __name__ == "__main__":
    crops = sys.argv[1:] or ["corn"]
    for crop in crops:
        fit_crop(crop)