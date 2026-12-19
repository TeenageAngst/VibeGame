#!/usr/bin/env python3
"""Fit the comfy crop ladder stage crops into 256x512 frames.

The parallel pass already keyed each ladder into per-stage RGBA crops
(art/objects/raw/comfy-crop-<crop>-stage<N>.png), but probes left green
fringe inside the alpha (0.5-8.8% of opaque pixels). This script:
  1. purges chroma-green fringe ONLY where it touches the transparent
     boundary band (leaf interiors are legitimate green and stay),
  2. despills what fringe remains (g clamped to the r/b mean),
  3. scales DOWN-only and pastes bottom-center, feet at y=480.

Corn is SKIPPED: its frames are already fitted, wired and owner-approved
(art/_generated/clean/comfy-crop-corn-stage1..4.png).

Strange-corn gets an explicit growth ladder (40/90/145/200 px) because its
stage-1 mound carries a glow blob that would otherwise fit near-final
height; the ladder mirrors the corn stage curve and the Kenney
youngDouble(109px)/grownDouble(195px) placeholders it replaces. The other
six crops are study assets (no crop slot in the game yet): scale-down-only
at cap 220 keeps their painted growth natural.

Outputs: art/_generated/clean/comfy-crop-<crop>-stage<N>.png plus a
contact sheet _preview-comfy-crops.png. Raw sources are NOT modified.
"""
import os
import numpy as np
from PIL import Image

RAW = r"D:\VibeGame\art\objects\raw"
CLEAN = r"D:\VibeGame\art\_generated\clean"
FRAME_W, FRAME_H, FEET = 256, 512, 480
MAX_W = 250
CROP_MAX_H = 220          # study crops: scale-down-only cap
STRANGE_LADDER = [40, 90, 145, 200]  # wired exotic ladder

CROPS = ["potato", "pumpkin", "starbloom", "strange-corn",
         "sunflower", "tomato", "wheat"]


def purge_fringe(rgba: np.ndarray) -> np.ndarray:
    """Kill border-connected chroma fringe, then despill the rest."""
    out = rgba.astype(np.float32)
    r, g, b, a = out[:, :, 0], out[:, :, 1], out[:, :, 2], out[:, :, 3]
    chroma = (g > 140) & (g > r + 50) & (g > b + 50) & (a > 0)
    # boundary band: opaque pixels within 3px of transparent/edge
    clear = a <= 128
    band = clear.copy()
    for _ in range(3):  # iterative dilation of the transparent region
        band |= (np.roll(band, 1, 0) | np.roll(band, -1, 0)
                 | np.roll(band, 1, 1) | np.roll(band, -1, 1))
    kill = chroma & band
    out[kill, 3] = 0
    # despill: remaining strongly-green pixels clamp g toward r/b mean
    r, g, b = out[:, :, 0], out[:, :, 1], out[:, :, 2]
    a = out[:, :, 3]
    spill = (a > 0) & (g > np.maximum(r, b) + 40)
    out[spill, 1] = (out[spill, 0] + out[spill, 2]) / 2
    return np.clip(out, 0, 255).astype(np.uint8)


frames_by_crop = {}
for crop in CROPS:
    frames = []
    for stage in range(1, 5):
        src = os.path.join(RAW, f"comfy-crop-{crop}-stage{stage}.png")
        rgba = purge_fringe(np.array(Image.open(src).convert("RGBA")))
        al = rgba[:, :, 3]
        ys, xs = np.where(al > 128)
        if xs.size == 0:
            print(f"{crop} stage{stage}: EMPTY after purge")
            continue
        subj = rgba[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
        h_nat, w_nat = subj.shape[0], subj.shape[1]
        if crop == "strange-corn":
            target_h = STRANGE_LADDER[stage - 1]
            scale = target_h / h_nat
        else:
            scale = min(1.0, CROP_MAX_H / h_nat, MAX_W / w_nat)
        w = max(1, round(w_nat * scale))
        h = max(1, round(h_nat * scale))
        im = Image.fromarray(subj).resize((w, h), Image.LANCZOS)
        frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
        frame.alpha_composite(im, (int(round(FRAME_W / 2 - w / 2)), FEET - h))
        name = f"comfy-crop-{crop}-stage{stage}"
        frame.save(os.path.join(CLEAN, name + ".png"))
        frames.append(frame)
        print(f"{name}: {w_nat}x{h_nat} -> {w}x{h} feet@{FEET}")
    frames_by_crop[crop] = frames

# contact sheet: 4 crops per row, stages side by side
rows = (len(CROPS) + 3) // 4
sheet = Image.new("RGBA", (FRAME_W * 4, FRAME_H * rows), (24, 40, 24, 255))
i = 0
for crop in CROPS:
    for f in frames_by_crop[crop]:
        sheet.alpha_composite(f, ((i % 4) * FRAME_W, (i // 4) * FRAME_H))
        i += 1
sheet.convert("RGB").save(os.path.join(CLEAN, "_preview-comfy-crops.png"))
print("wrote _preview-comfy-crops.png")