#!/usr/bin/env python3
"""Composite clean iso L-corner frames from the fitted rail + post pieces.

No new art: every pixel comes from comfy-fence-rail.png /
comfy-fence-rail-mirrored.png / comfy-fence-post.png (crop + scale only).

Geometry is measured from the rails themselves so the corner joins the
verified runs exactly (see the mockup in the session for the in-pipeline
check):

  * The rail foot lines (through the measured post feet) cross at the
    apex: APEX = midpoint of the two post feet.
  * Each corner arm is a beam crop whose far end carries a post landing
    EXACTLY on the neighbouring rail's near post (pixel-identical overlap,
    draw-order-proof), so the beams stay collinear with the runs.
  * The beam's near end is cut under the apex post (hidden there).

Four orientations, named by the corner cell's place on the ring:
  bottom = V      (cell missing Down+Right):  arms up-left + up-right
  top    = lambda (cell missing Up+Left):     arms down-left + down-right
  right  = <      (cell missing Up+Right):    arms up-left + down-left
  left   = >      (cell missing Down+Left):   arms up-right + down-right

Outputs (256x512 frames):
  comfy-fence-corner.png        (bottom; overwrites the old placeholder)
  comfy-fence-corner-top.png
  comfy-fence-corner-right.png
  comfy-fence-corner-left.png
  _preview-comfy-fences.png     (row of the four)
"""
import os
import numpy as np
from PIL import Image

CLEAN = r"D:\VibeGame\art\_generated\clean"
FRAME_W, FRAME_H = 256, 512
POST_H = 70          # apex post height: matches the rail's own posts (~68px)
CROP_TOP, CROP_BOT = 348, 492   # generous vertical window; alpha trims it


def load(name):
    return Image.open(os.path.join(CLEAN, name)).convert("RGBA")


def post_clusters(im):
    """Tall opaque column groups -> [(x_center, foot_y)] left-to-right."""
    a = np.array(im)[:, :, 3]
    ys, xs = np.where(a > 128)
    cols = []
    for x in range(xs.min(), xs.max() + 1):
        col = np.where(a[:, x] > 128)[0]
        if len(col) and (col.max() - col.min()) > 40:  # post, not beam
            cols.append((x, col.max()))
    groups = []
    for c in cols:
        if groups and c[0] - groups[-1][-1][0] <= 4:
            groups[-1].append(c)
        else:
            groups.append([c])
    return [((g[0][0] + g[-1][0]) / 2, max(t[1] for t in g)) for g in groups]


rail = load("comfy-fence-rail.png")
mirror = load("comfy-fence-rail-mirrored.png")
post = load("comfy-fence-post.png")

rail_posts = post_clusters(rail)      # expected [(71,479), (184,424)]
mirror_posts = post_clusters(mirror)  # expected [(71,424), (184,479)]
assert len(rail_posts) == 2 and len(mirror_posts) == 2, (rail_posts, mirror_posts)
(LX, LF), (RX, RF) = rail_posts
assert abs(mirror_posts[0][0] - LX) < 2 and mirror_posts[0][1] == RF, mirror_posts
assert abs(mirror_posts[1][0] - RX) < 2 and mirror_posts[1][1] == LF, mirror_posts

APEX_X = (LX + RX) / 2
APEX_Y = (LF + RF) / 2
# Neighbour-post landing spots: a neighbour one cell away places its sprite
# at an exact (±128, ±64) world offset, so its posts land on integer spots.
TIP_UR = (int(LX) + 128, int(LF) - 64)   # up-neighbour's rail, left post
TIP_UL = (int(RX) - 128, int(LF) - 64)   # left-neighbour's mirror, right post
TIP_DL = (int(RX) - 128, int(RF) + 64)   # left-column rail, right post (top ring)
TIP_DR = (int(LX) + 128, int(RF) + 64)   # mirror right-neighbour, left post (top ring)
print(f"posts rail={rail_posts} mirror={mirror_posts}")
print(f"apex=({APEX_X},{APEX_Y}) tips UR{TIP_UR} UL{TIP_UL} DL{TIP_DL} DR{TIP_DR}")

# Beam+post crop templates (x windows keep one post whole + outline margin;
# the beam's other end is cut and hidden under the apex post).
cropP = rail.crop((int(LX) - 16, CROP_TOP, int(LX) + 76, CROP_BOT))   # post + beam up-right
cropQ = rail.crop((int(RX) - 76, CROP_TOP, int(RX) + 16, CROP_BOT))   # beam + post up-right end
cropPm = mirror.crop((int(LX) - 16, CROP_TOP, int(LX) + 76, CROP_BOT))  # post + beam down-right
cropQm = mirror.crop((int(RX) - 76, CROP_TOP, int(RX) + 16, CROP_BOT))  # beam + post down-right end


def anchor_in_crop(crop, foot_y):
    """(px,py) in the crop where the anchored post's centre-bottom sits."""
    a = np.array(crop)[:, :, 3]
    cols = []
    for x in range(crop.width):
        col = np.where(a[:, x] > 128)[0]
        if len(col) and (col.max() - col.min()) > 40:
            cols.append((x, col.max()))
    groups = []
    for c in cols:
        if groups and c[0] - groups[-1][-1][0] <= 4:
            groups[-1].append(c)
        else:
            groups.append([c])
    for g in groups:
        foot = max(t[1] for t in g)
        if abs(foot - (foot_y - CROP_TOP)) <= 2:
            return ((g[0][0] + g[-1][0]) / 2, foot)
    raise RuntimeError(f"post foot {foot_y} not found in crop")


# (crop, anchored post's foot y in SOURCE frame, tip landing spot)
ARMS = {
    "UR": (cropQ, RF, TIP_UR),
    "UL": (cropPm, RF, TIP_UL),
    "DL": (cropP, LF, TIP_DL),
    "DR": (cropQm, LF, TIP_DR),
}
ARM_POS = {}
for name, (crop, src_foot, tip) in ARMS.items():
    ax, ay = anchor_in_crop(crop, src_foot)
    ARM_POS[name] = (int(round(tip[0] - ax)), int(round(tip[1] - ay)))
    print(f"arm {name}: crop {crop.size} anchor=({ax},{ay}) paste={ARM_POS[name]}")

# Apex post: post piece scaled to POST_H tall, feet at the apex crossing.
pa = np.array(post)[:, :, 3]
py0, px0 = np.where(pa > 128)[0].min(), np.where(pa > 128)[1].min()
py1, px1 = np.where(pa > 128)[0].max() + 1, np.where(pa > 128)[1].max() + 1
post_small = post.crop((px0, py0, px1, py1)).resize(
    (max(1, round((px1 - px0) * POST_H / (py1 - py0))), POST_H), Image.LANCZOS)


def wood_face(im):
    """(mask, per-channel mean, per-channel std) over bright wood-face px."""
    a = np.array(im)
    r, g, b, al = (a[:, :, i].astype(float) for i in range(4))
    mask = (al > 200) & (r > 140)
    px = np.stack([r[mask], g[mask], b[mask]], axis=1)
    return mask, px.mean(axis=0), px.std(axis=0)


# Tone-match the apex post to the rail's wood so a corner reads as one
# material: per-channel mean+scale match on wood-face pixels only (the dark
# hand-painted outline is left untouched). Source = post piece; target =
# the rail's own posts. Measured delta was ~(-12,-25,-31): the post piece's
# hotter orange against the pale rails.
src_mask, src_mean, src_std = wood_face(post_small)
rail_a = np.array(rail)
r_g_b = [rail_a[:, :, i] for i in range(3)]
rail_mask = (rail_a[:, :, 3] > 200) & (r_g_b[0] > 140)
# rail post columns only (beams carry their own lighter top-face shade)
col_mask = np.zeros(rail_mask.shape, bool)
for cx in (int(LX), int(RX)):
    col_mask[:, max(0, cx - 13):cx + 13] = True
rail_wood = rail_mask & col_mask
tgt_mean = np.array([r_g_b[i][rail_wood].mean() for i in range(3)])
tgt_std = np.array([r_g_b[i][rail_wood].std() for i in range(3)])
print(f"apex tone: src mean {src_mean.round(1)} -> rail post mean {tgt_mean.round(1)}")
gain = tgt_std / np.maximum(src_std, 1e-6)
matched = post_small.copy()
ma = np.array(matched)
for i in range(3):
    ch = ma[:, :, i].astype(float)
    ch[src_mask] = np.clip((ch[src_mask] - src_mean[i]) * gain[i] + tgt_mean[i], 0, 255)
    ma[:, :, i] = ch.astype(np.uint8)
post_small = Image.fromarray(ma)

apex_x = int(round(APEX_X - post_small.width / 2))
apex_y = int(round(APEX_Y - POST_H))
print(f"apex post {post_small.size} paste=({apex_x},{apex_y})")

ORIENT_ARMS = {
    "bottom": ("UL", "UR"),
    "top": ("DL", "DR"),
    "right": ("UL", "DL"),
    "left": ("UR", "DR"),
}
NAMES = {
    "bottom": "comfy-fence-corner.png",
    "top": "comfy-fence-corner-top.png",
    "right": "comfy-fence-corner-right.png",
    "left": "comfy-fence-corner-left.png",
}

frames = {}
for orient, arms in ORIENT_ARMS.items():
    cv = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    for a in arms:
        crop, _, _ = ARMS[a]
        cv.alpha_composite(crop, ARM_POS[a])
    cv.alpha_composite(post_small, (apex_x, apex_y))  # apex post covers beam ends
    frames[orient] = cv
    cv.save(os.path.join(CLEAN, NAMES[orient]))
    print("saved", NAMES[orient])

bg = Image.new("RGBA", (FRAME_W * 4, FRAME_H), (16, 60, 16, 255))
for i, o in enumerate(("bottom", "top", "right", "left")):
    bg.alpha_composite(frames[o], (i * FRAME_W, 0))
bg.convert("RGB").save(os.path.join(CLEAN, "_preview-comfy-fences.png"))
print("regenerated _preview-comfy-fences.png")