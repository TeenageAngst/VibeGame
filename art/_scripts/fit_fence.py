#!/usr/bin/env python3
"""Key + fit the comfy fence set into the game's 256x512 sprite contract.

Reads the five unkeyed green-chroma rolls from art/objects/raw/ (sources
are NOT modified), keys each with cleanup.key_out_tolerant (the backdrop
is dim/off-hue green, border-dom ~141-224, so the fixed key_out ramp can't
span it), and writes fitted 256x512 frames to art/_generated/clean/.

Contract (cleanup.py place_character):
  - 256x512 transparent frame, sprite pasted bottom-center,
    feet/baseline at y=480.
  - scale DOWN only (never up), aspect preserved, sized to fit within the
    on-screen footprint of the Kenney fence/gate texture it replaces
    (measured from that texture's alpha bbox at runtime).

Mirrors: the comfy gates run along the gy axis (perpendicular to the
corridor's gx axis), so gate-closed / gate-open are horizontally mirrored
here to lay them along the corridor axis (ascending -> descending). The
rail is emitted twice — plain (slope -0.5, for the NW/SE tile edges) and
 horizontally mirrored (slope +0.5, for the NE/SW edges) — because a
bottom-center sprite can't be flipped in-scene without displacing it; the
two pre-mirrored frames let Main.World.cs pick the slope-matched variant
per edge so a run reads continuous.
"""
import os
import sys
import numpy as np
from PIL import Image

SCRIPTS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS)
from cleanup import key_out_tolerant  # reuse the game's keyer

ART = os.path.dirname(SCRIPTS)
RAW = os.path.join(ART, "objects", "raw")
KENNEY = os.path.join(ART, "_packs", "kenney-isometric-miniature-farm", "Isometric")
CLEAN = os.path.join(ART, "_generated", "clean")
os.makedirs(CLEAN, exist_ok=True)

FRAME_W, FRAME_H = 256, 512
FEET = 480  # baseline, cleanup.py character contract

# piece -> (source roll, Kenney texture whose footprint to match, mirror_x)
# The rail ships in two orientations: plain (slope -0.5, matches the NW/SE
# tile edges) and horizontally mirrored (slope +0.5, matches the NE/SW
# edges) so a run reads continuous along either axis. See Main.World.cs.
PIECES = {
    "post":          ("comfy-fence-post-30288680517.png",      "fenceHigh_E.png",        False),
    "rail":          ("comfy-fence-rail-887580782876.png",     "fenceHigh_S.png",        False),
    "rail-mirrored": ("comfy-fence-rail-887580782876.png",     "fenceHigh_S.png",        True),
    "corner":        ("comfy-fence-corner-90612143079.png",    "fenceHigh_S.png",        False),
    "gate-closed":   ("comfy-fence-gate-closed-967629044983.png", "woodWallGateClosed_S.png", True),
    "gate-open":     ("comfy-fence-gate-open-994511286338.png",   "woodWallGateOpen_S.png",   True),
}


def alpha_bbox(arr):
    a = arr[:, :, 3]
    ys, xs = np.where(a > 128)
    if not len(xs):
        return None
    return xs.min(), ys.min(), xs.max() + 1, ys.max() + 1


def kenney_size(path):
    a = np.array(Image.open(path).convert("RGBA"))[:, :, 3]
    ys, xs = np.where(a > 10)
    return xs.max() + 1 - xs.min(), ys.max() + 1 - ys.min()


def top_slope(rgba):
    """Slope of the subject's top edge across its middle 60% of columns.
    +0.5 = descends left->right (Kenney gx-axis iso), -0.5 = ascends."""
    bb = alpha_bbox(rgba)
    if not bb:
        return None
    x0, y0, x1, y1 = bb
    a = rgba[:, :, 3]
    cols = []
    for x in range(x0, x1):
        col = np.where(a[:, x] > 128)[0]
        if len(col):
            cols.append((x, col.min()))
    if len(cols) < 4:
        return None
    xs = np.array([c[0] for c in cols], float)
    tops = np.array([c[1] for c in cols], float)
    i0, i1 = int(len(cols) * 0.2), int(len(cols) * 0.8)
    return float(np.polyfit(xs[i0:i1], tops[i0:i1], 1)[0])


def main():
    for label, (src, kenney_ref, mirror_x) in PIECES.items():
        rgb = np.array(Image.open(os.path.join(RAW, src)).convert("RGB"))
        rgba = key_out_tolerant(rgb)
        if mirror_x:
            rgba = rgba[:, ::-1, :]
        bb = alpha_bbox(rgba)
        if not bb:
            print(f"!! {label}: keying produced no opaque pixels — skipped")
            continue
        cw, ch = bb[2] - bb[0], bb[3] - bb[1]
        kw, kh = kenney_size(os.path.join(KENNEY, kenney_ref))
        scale = min(kw / cw, kh / ch, 1.0)  # fit within footprint, never up
        nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
        sprite = Image.fromarray(rgba[bb[1]:bb[3], bb[0]:bb[2]]).resize((nw, nh), Image.LANCZOS)
        frame = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
        frame.alpha_composite(sprite, ((FRAME_W - nw) // 2, FEET - nh))
        out = os.path.join(CLEAN, f"comfy-fence-{label}.png")
        frame.save(out)
        slope = top_slope(rgba)
        print(f"{label:12s}: subj {cw}x{ch} -> {nw}x{nh} (scale {scale:.3f}, "
              f"kenney {kw}x{kh}) mirror_x={mirror_x} top_slope={slope:+.3f} "
              f"-> {os.path.basename(out)}")

    # Lightweight preview on dark green for review.
    names = [f"comfy-fence-{lbl}.png" for lbl in PIECES]
    loaded = [Image.open(os.path.join(CLEAN, n)) for n in names if os.path.exists(os.path.join(CLEAN, n))]
    if loaded:
        bg = Image.new("RGBA", (FRAME_W * len(loaded), FRAME_H), (16, 60, 16, 255))
        for i, f in enumerate(loaded):
            bg.alpha_composite(f, (i * FRAME_W, 0))
        bg.convert("RGB").save(os.path.join(CLEAN, "_preview-comfy-fences.png"))
        print("wrote _preview-comfy-fences.png")


if __name__ == "__main__":
    main()
