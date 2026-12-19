#!/usr/bin/env python3
"""Re-fit the comfy rail so consecutive rails SHARE a post at every join.

Problem: the fitted rail is a post-beam-post span with posts 113px apart
(cell centres are 128px apart), so each rail-to-rail join showed TWO posts
~15px apart instead of one. Real farm panels share their posts.

Fix: move the rail's posts apart to exactly 128px (one cell step) so rail
k's right post lands pixel-exactly on rail k+1's left post. Posts must move
ALONG the foot-slope line (not straight across, which would flatten the
slope), so this is a shear-aware horizontal scale:

    x' = cx + s*(x - cx)
    y' = y  + m*(x' - x)          (m = foot-line slope)

which keeps the beam slope, the post height and the foot line intact while
stretching the beam ~13% and widening posts ~13% (hand-painted, straight
grain: reads fine). Applied with PIL's inverse-affine transform.

Chain: fit_fence.py (rolls -> fitted) THEN this script (fitted -> join-
matched fitted). Overwrites comfy-fence-rail.png and re-derives
comfy-fence-rail-mirrored.png. Sources in art/objects/raw stay untouched.
"""
import os
import numpy as np
from PIL import Image

CLEAN = r"D:\VibeGame\art\_generated\clean"
FRAME_W, FRAME_H = 256, 512
CELL_STEP_X = 128  # AddFence places a neighbouring cell 128px apart in x


def load(name):
    return Image.open(os.path.join(CLEAN, name)).convert("RGBA")


def post_clusters(im):
    a = np.array(im)[:, :, 3]
    ys, xs = np.where(a > 128)
    cols = []
    for x in range(xs.min(), xs.max() + 1):
        col = np.where(a[:, x] > 128)[0]
        if len(col) and (col.max() - col.min()) > 40:
            cols.append((x, col.max()))
    groups = []
    for c in cols:
        if groups and c[0] - groups[-1][-1][0] <= 4:
            groups[-1].append(c)
        else:
            groups.append([c])
    return [((g[0][0] + g[-1][0]) / 2, max(t[1] for t in g)) for g in groups]


rail = load("comfy-fence-rail.png")
(LX, LF), (RX, RF) = post_clusters(rail)
assert len(post_clusters(rail)) == 2
span = RX - LX
m = (RF - LF) / span          # foot-line slope (negative)
s = CELL_STEP_X / span        # horizontal scale so posts land 128px apart
cx = (LX + RX) / 2
print(f"posts before: ({LX},{LF}) ({RX},{RF})  span={span} slope={m:.3f} scale={s:.3f}")

# Forward map: x' = cx + s(x-cx); y' = y + m*(x' - x) = y + m(s-1)(x-cx).
# Inverse (for PIL's output<-input transform):
#   x = x'/s + cx(s-1)/s
#   y = y' - m(s-1)(x' - cx)/s = y' - [m(s-1)/s]x' + [m(s-1)cx/s]
a, b, c = 1.0 / s, 0.0, cx * (s - 1.0) / s
d, e, f = -m * (s - 1.0) / s, 1.0, m * (s - 1.0) * cx / s
out = rail.transform((FRAME_W, FRAME_H), Image.AFFINE, (a, b, c, d, e, f),
                     resample=Image.BICUBIC, fillcolor=(0, 0, 0, 0))

new_posts = post_clusters(out)
(LX2, LF2), (RX2, RF2) = new_posts
print(f"posts after:  ({LX2},{LF2}) ({RX2},{RF2})  span={RX2-LX2} "
      f"slope={(RF2-LF2)/(RX2-LX2):.3f}")
assert abs((RX2 - LX2) - CELL_STEP_X) < 2, new_posts
assert abs((RF2 - LF2) / (RX2 - LX2) - m) < 0.02, new_posts

out.save(os.path.join(CLEAN, "comfy-fence-rail.png"))
mirror = out.transpose(Image.FLIP_LEFT_RIGHT)
mirror.save(os.path.join(CLEAN, "comfy-fence-rail-mirrored.png"))
print("wrote comfy-fence-rail.png + comfy-fence-rail-mirrored.png")