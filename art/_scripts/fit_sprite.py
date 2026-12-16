#!/usr/bin/env python3
"""Fit the keyed comfy corn growth stages into the game's sprite contract.

Reads art/objects/raw/comfy-crop-corn-stage1..4.png (already keyed RGBA,
original resolution — the sources are NOT modified) and writes fitted
256x512 frames to art/_generated/clean/comfy-crop-corn-stage1..4.png.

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
"""
import os
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # art/
RAW = os.path.join(ROOT, "objects", "raw")
CLEAN = os.path.join(ROOT, "_generated", "clean")
os.makedirs(CLEAN, exist_ok=True)

FRAME_W, FRAME_H = 256, 512
FEET = 480                 # baseline, cleanup.py character contract
TARGET_GROWN_HEIGHT = 210  # stage4 px tall ~ Kenney corn footprint

STAGES = [f"comfy-crop-corn-stage{i}.png" for i in (1, 2, 3, 4)]


def main():
    imgs = [Image.open(os.path.join(RAW, n)).convert("RGBA") for n in STAGES]

    # Shared scale from the tallest stage (stage4) so it hits the target.
    tallest = max(im.height for im in imgs)
    scale = min(1.0, TARGET_GROWN_HEIGHT / tallest)  # never upscale
    print(f"shared scale = {scale:.4f} (target stage4 height {TARGET_GROWN_HEIGHT}px)")

    for name, im in zip(STAGES, imgs):
        w, h = im.size
        nw, nh = max(1, int(round(w * scale))), max(1, int(round(h * scale)))
        sprite = im.resize((nw, nh), Image.LANCZOS)
        frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
        frame.alpha_composite(sprite, ((FRAME_W - nw) // 2, FEET - nh))
        out = os.path.join(CLEAN, name)
        frame.save(out)
        print(f"  {name}: {w}x{h} -> {nw}x{nh}  feet@{FEET}  -> {os.path.relpath(out, ROOT)}")

    # Lightweight preview on dark green (like cleanup.py) for review.
    bg = Image.new("RGBA", (FRAME_W * len(imgs), FRAME_H), (16, 60, 16, 255))
    for i, name in enumerate(STAGES):
        bg.alpha_composite(Image.open(os.path.join(CLEAN, name)), (i * FRAME_W, 0))
    bg.convert("RGB").save(os.path.join(CLEAN, "_preview-comfy-corn-stages.png"))
    print("wrote _preview-comfy-corn-stages.png")


if __name__ == "__main__":
    main()
