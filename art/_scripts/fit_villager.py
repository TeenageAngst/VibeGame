#!/usr/bin/env python3
"""Fit the Overwatch recast villager rolls into idle + walk sprite sets.

Contract (Main.Npcs.cs AddNpc / HandleNpcs): every frame is 256x512 RGBA,
the character's own subject bbox is 230 px tall, feet bottom edge on the
y=480 line, art facing RIGHT (the game flips it with FlipH for leftward
travel). Idle = one frame (`villager-<slug>-idle.png`); walk = a 4-frame
horizontal strip 1024x512 (`villager-<slug>-walk.png`) sliced in game with
Hframes=4. Each frame is scaled so its OWN subject height is 230 px, so
idle -> walk -> idle cannot pop in size.

Body-axis alignment: centreing each frame on its OWN silhouette bbox makes
the torso swim sideways as poses change (walk frames' head-band centroid
spread 2-9 px, idle offset from walk by up to 19 px at the hips) -- at the
8 fps walk clock the wandering NPCs visibly wiggle on every idle<->walk
transition. So after fitting, every frame of a slug (idle + walk-1..4) is
shifted horizontally so its head-band centroid (top 5-25% of the subject
height) lands on one per-slug reference: the mean head centroid of the four
walk frames. Limb swing below the head stays (that IS a walk cycle); the
body axis stops translating.

Source of the keyer: cleanup.key_out_tolerant. The ComfyUI rolls land on a
nominally #00FF00 backdrop whose brightness drifts per roll, so each frame
is keyed with a tolerance probed from its own measured backdrop/subject
distance (fit_creature lesson: never assume the backdrop is keyable), then
cropped to its largest connected component so specks and neighbouring
fragments are dropped, then scaled DOWN-only (never upscaled) to TARGET_H.

Anchors (approved fantasy rolls, read-only):
    tracer     art/characters/sheets/comfy-tracer-fantasy-238184040549.png
    dva        art/characters/sheets/comfy-dva-fantasy-549034469003.png
    sombra     art/characters/sheets/comfy-sombra-fantasy-423523652953.png
    mercy      art/characters/sheets/comfy-mercy-fantasy-374301578837.png
    widowmaker art/characters/sheets/comfy-widowmaker-fantasy-81405197724.png

Fallback rule: a slug whose walk set failed the Task 1 drift budget is
listed in FALLBACK_SLUGS. That row is fitted statically from the anchor
roll (idle only, no walk strip); the game then keeps the villager on the
old static idle path. Non-fallback slugs need all five raw frames
(idle + walk-1..4) or the script exits 1 listing what is missing.

Sources in art/characters/raw are NOT modified; fitted frames land in
art/_generated/clean/ plus the _preview-villagers.png review sheet
(5 columns: idle, walk-1..4; 5 rows in SLUGS order).
"""
import os
import sys
import numpy as np
from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cleanup import key_out_tolerant, largest_component_crop  # reuse the game's keyer

FRAME_W, FRAME_H, FEET = 256, 512, 480
TARGET_H = 230

SLUGS = ["tracer", "dva", "sombra", "mercy", "widowmaker"]
RAW_ROOT = r"D:\VibeGame\art\characters\raw"
CLEAN = r"D:\VibeGame\art\_generated\clean"
ANCHORS = {
    "tracer": r"D:\VibeGame\art\characters\sheets\comfy-tracer-fantasy-238184040549.png",
    "dva": r"D:\VibeGame\art\characters\sheets\comfy-dva-fantasy-549034469003.png",
    "sombra": r"D:\VibeGame\art\characters\sheets\comfy-sombra-fantasy-423523652953.png",
    "mercy": r"D:\VibeGame\art\characters\sheets\comfy-mercy-fantasy-374301578837.png",
    "widowmaker": r"D:\VibeGame\art\characters\sheets\comfy-widowmaker-fantasy-81405197724.png",
}
# Slugs that fell back to the approved anchor roll after Task 1's drift
# budget (idle only, no walk strip). Fill in the FALLBACK marker list here.
FALLBACK_SLUGS: set[str] = set()


def probe(rgb):
    """Border median colour + dominant channel value (the 'dom' probe)."""
    border = np.concatenate([
        rgb[0, :, :].reshape(-1, 3), rgb[-1, :, :].reshape(-1, 3),
        rgb[:, 0, :].reshape(-1, 3), rgb[:, -1, :].reshape(-1, 3)])
    ref = np.median(border.astype(np.float32), axis=0)
    dom = float(np.median(border[:, 1].astype(np.float32)))  # green channel
    return ref, dom


def tol_for(rgb, ref):
    """Pick tol from measured backdrop/subject distance.

    Same rule as fit_creature.tol_for: subjects here are painted fantasy
    characters, far from the green backdrop, so tol can sit high; cap at
    110 per the C2 lesson (tol=110 was safe at ~185 subject distance).
    """
    a = rgb.astype(np.float32)
    d = np.sqrt(((a - ref) ** 2).sum(axis=2))
    # subject-ish pixels: far from the backdrop; take a conservative
    # percentile so a few tinted backdrop pixels can't drive tol down
    far = d[d > np.percentile(d, 50)]
    nearest = float(np.percentile(far, 1)) if far.size else 185.0
    return float(min(110.0, max(60.0, nearest / 2.0))), nearest


def alpha_bbox(a, thresh=10):
    """Inclusive (x0, y0, x1, y1) of pixels above `thresh`, or None."""
    ys, xs = np.where(a > thresh)
    if xs.size == 0:
        return None
    return int(xs.min()), int(ys.min()), int(xs.max()), int(ys.max())


def head_axis_x(frame):
    """Centroid x of the head band of a fitted frame (body-axis anchor).

    The head band (5-25% of the subject height, alpha > 128) is the most
    pose-stable horizontal feature of a walk cycle: arms and legs swing
    below it, the head stays over the torso. Used to align every frame of
    a slug on one reference x so the body does not translate between
    frames (see module docstring).
    """
    a = frame[:, :, 3]
    ys, xs = np.where(a > 128)
    y0, y1 = ys.min(), ys.max()
    h = y1 - y0 + 1
    m = (ys >= y0 + 0.05 * h) & (ys <= y0 + 0.25 * h)
    sel = xs[m]
    if sel.size == 0:  # degenerate subject: fall back to the whole bbox
        x0, _, x1, _ = alpha_bbox(a)
        return (x0 + x1) / 2.0
    return float(sel.mean())


def shift_frame(frame, dx):
    """Translate a fitted frame horizontally by `dx` px (no wrap).

    Only whole-pixel shifts of the opaque subject are needed; the cell has
    far more margin than any alignment delta, and check_frame still asserts
    the result is not clipped.
    """
    if dx == 0:
        return frame
    x0, y0, x1, y1 = alpha_bbox(frame[:, :, 3])
    if x0 + dx < 0 or x1 + dx > FRAME_W - 1:
        raise AssertionError(f"shift by {dx} would clip subject x{x0}..{x1}")
    out = np.zeros_like(frame)
    out[:, x0 + dx:x1 + dx + 1, :] = frame[:, x0:x1 + 1, :]
    return out


def edge_mask(frame):
    """Silhouette-edge pixels (fit_creature fringe-probe formula)."""
    fa = frame[:, :, 3]
    return ((fa > 128) & (np.roll(fa, 1, 0) < 128)) | \
           ((fa > 128) & (np.roll(fa, -1, 0) < 128))


def green_dominant(frame):
    """Pixels that read as green under the fringe probe's thresholds."""
    f = frame.astype(np.int16)
    return (f[:, :, 1] > f[:, :, 0] + 30) & (f[:, :, 1] > f[:, :, 2] + 30)


def fringe_stats(frame):
    """Green-fringe pixels on the silhouette edge (fit_creature formula)."""
    edge = edge_mask(frame)
    fringe = int((green_dominant(frame) & edge).sum())
    return fringe, int(edge.sum())


def despill_edges(frame):
    """Cap green on green-dominant silhouette-edge pixels.

    cleanup.key_out_tolerant only despills feathered pixels (0 < alpha < 255)
    and caps green at max(R,B) + 40 -- which the fringe probe (G > R+30 and
    G > B+30) can still flag -- and leaves full-alpha boundary pixels alone.
    On these rolls the outline can carry real green paint (Mercy's flower
    crown leaves, herb sprigs) that reads as a green halo once shrunk to
    230 px. Cap green at max(R,B) + 25 on every green-dominant boundary
    pixel so none of it survives as fringe; alpha is untouched.
    """
    out = frame.copy()
    m = edge_mask(frame) & green_dominant(frame)
    f = frame.astype(np.int16)
    cap = np.maximum(f[:, :, 0], f[:, :, 2]) + 25
    out[:, :, 1] = np.where(m, np.minimum(f[:, :, 1], cap),
                            f[:, :, 1]).astype(np.uint8)
    return out, int(m.sum())


def fit_frame(rgb, slug="?", frame="?"):
    """Key, crop, scale to TARGET_H and seat in a 256x512 frame.

    Returns the RGBA frame array, or None when keying left nothing behind.
    `slug`/`frame` only label the progress line (defaults keep the pinned
    single-argument call working).
    """
    ref, dom = probe(rgb)
    tol, nearest = tol_for(rgb, ref)
    rgba = key_out_tolerant(rgb, tol)
    try:
        crop = largest_component_crop(rgba)
    except AssertionError:
        print(f"{slug} {frame}: KEYING FAILED (no opaque pixels)")
        return None
    h, w = crop.shape[:2]
    s = min(1.0, TARGET_H / h)  # DOWN-only: never upscale a small subject
    nw, nh = max(1, round(w * s)), max(1, round(h * s))
    im = Image.fromarray(crop).resize((nw, nh), Image.LANCZOS)
    # LANCZOS can soften the outermost row under the alpha>10 test, which
    # would move the feet off y=480; trim to the real bbox first so the
    # pasted subject's bottom edge is exactly FEET.
    bb = alpha_bbox(np.array(im)[:, :, 3])
    if bb is None:
        print(f"{slug} {frame}: KEYING FAILED (empty after resize)")
        return None
    im = im.crop((bb[0], bb[1], bb[2] + 1, bb[3] + 1))
    nw, nh = im.size
    out = Image.new("RGBA", (FRAME_W, FRAME_H), (0, 0, 0, 0))
    out.alpha_composite(im, ((FRAME_W - nw) // 2, FEET - nh))
    arr = np.array(out)
    pre_fringe, _ = fringe_stats(arr)
    arr, capped = despill_edges(arr)
    post_fringe, edge_px = fringe_stats(arr)
    print(f"{slug} {frame}: dom={dom:.0f} tol={tol:.0f} (nearest subj "
          f"{nearest:.0f}) subject {w}x{h} -> {nw}x{nh} "
          f"feet@{FEET} fringe_px={post_fringe}/{edge_px} "
          f"(edge-despilled {capped}, was {pre_fringe})")
    return arr


def sources_for(slug):
    """Ordered (frame label, path) inputs a slug needs fitted."""
    if slug in FALLBACK_SLUGS:
        return [("idle(anchor)", ANCHORS[slug])]
    folder = os.path.join(RAW_ROOT, "villager-" + slug)
    return [("idle", os.path.join(folder, "idle.png"))] + [
        (f"walk-{i}", os.path.join(folder, f"walk-{i}.png")) for i in range(1, 5)]


def fit_slug(slug):
    """Return (idle frame, walk frames | None) for one slug."""
    frames = []
    for frame, path in sources_for(slug):
        rgb = np.array(Image.open(path).convert("RGB"))
        arr = fit_frame(rgb, slug, frame)
        if arr is None:
            print(f"{slug}: FIT FAILED on {frame} ({path})")
            return None, None
        frames.append(arr)
    if slug in FALLBACK_SLUGS:
        return frames[0], None
    idle, walk = frames[0], frames[1:]
    # Body-axis alignment: one reference x per slug (mean head-band
    # centroid of the walk frames); every frame is shifted so its head
    # centroid lands on it. Kills the per-frame bbox-centreing swim and the
    # idle<->walk snap (see module docstring).
    ref = float(np.mean([head_axis_x(w) for w in walk]))
    deltas = [round(ref - head_axis_x(idle))] + \
             [round(ref - head_axis_x(w)) for w in walk]
    idle = shift_frame(idle, deltas[0])
    walk = [shift_frame(w, d) for w, d in zip(walk, deltas[1:])]
    print(f"{slug}: body-axis ref x={ref:.1f} shifts idle/walk1-4 "
          f"{deltas[0]:+d}/{', '.join(f'{d:+d}' for d in deltas[1:])}")
    return idle, walk


def write_slug(slug, idle, walk):
    """Save the idle frame and (when present) the 4-frame walk strip."""
    idle_path = os.path.join(CLEAN, f"villager-{slug}-idle.png")
    Image.fromarray(idle).save(idle_path)
    paths = [idle_path]
    if walk is not None:
        strip = Image.new("RGBA", (FRAME_W * 4, FRAME_H), (0, 0, 0, 0))
        for i, arr in enumerate(walk):
            strip.alpha_composite(Image.fromarray(arr), (i * FRAME_W, 0))
        walk_path = os.path.join(CLEAN, f"villager-{slug}-walk.png")
        strip.save(walk_path)
        paths.append(walk_path)
    else:
        # Fallback slug: make sure a previous animated run cannot leave a
        # stale walk strip behind for a static-only villager.
        stale = os.path.join(CLEAN, f"villager-{slug}-walk.png")
        if os.path.exists(stale):
            os.remove(stale)
            print(f"{slug}: removed stale walk strip {os.path.basename(stale)}")
    return paths


def check_frame(frame, label):
    """Assert one fitted frame meets the sprite contract."""
    assert frame.shape == (FRAME_H, FRAME_W, 4), \
        f"{label}: shape {frame.shape} != ({FRAME_H}, {FRAME_W}, 4)"
    bb = alpha_bbox(frame[:, :, 3])
    assert bb is not None, f"{label}: empty frame (no opaque pixels)"
    x0, y0, x1, y1 = bb
    assert y1 + 1 == FEET, f"{label}: feet bottom y={y1 + 1}, expected {FEET}"
    assert 249 <= y0 <= 251, \
        f"{label}: subject top y={y0}, expected 249..251 ({TARGET_H}px tall)"
    assert x0 >= 0 and x1 <= FRAME_W - 1, \
        f"{label}: subject clipped horizontally (x {x0}..{x1})"
    fringe, edge = fringe_stats(frame)
    ratio = fringe / max(1, edge)
    assert ratio < 0.01, \
        f"{label}: green fringe {fringe}/{edge} ({ratio:.2%}) >= 1%"
    print(f"  {label}: bbox x{x0}..{x1} y{y0}..{y1} "
          f"({y1 - y0 + 1}px) fringe {fringe}/{edge} ({ratio:.2%})")


def check_outputs(rows):
    """Assert the written files have the sizes the game slices."""
    for slug, _, walk in rows:
        idle_path = os.path.join(CLEAN, f"villager-{slug}-idle.png")
        with Image.open(idle_path) as im:
            assert im.size == (FRAME_W, FRAME_H), \
                f"{slug} idle: {im.size} != ({FRAME_W}, {FRAME_H})"
        if walk is None:
            continue
        walk_path = os.path.join(CLEAN, f"villager-{slug}-walk.png")
        with Image.open(walk_path) as im:
            assert im.size == (FRAME_W * 4, FRAME_H), \
                f"{slug} walk: {im.size} != ({FRAME_W * 4}, {FRAME_H})"


def build_sheet(rows):
    """Review contact sheet: 5 columns (idle, walk-1..4) x SLUGS rows."""
    sheet = Image.new("RGBA", (FRAME_W * 5, FRAME_H * len(SLUGS)),
                      (24, 40, 24, 255))
    for r, (slug, idle, walk) in enumerate(rows):
        frames = [idle] + (walk if walk is not None else [])
        for c, arr in enumerate(frames):
            sheet.alpha_composite(Image.fromarray(arr),
                                  (c * FRAME_W, r * FRAME_H))
    path = os.path.join(CLEAN, "_preview-villagers.png")
    sheet.convert("RGB").save(path)
    print(f"wrote {path}")


def main():
    os.makedirs(CLEAN, exist_ok=True)

    # Pre-flight: fail loudly (and without half-written outputs) until every
    # non-fallback raw set exists.
    missing = []
    for slug in SLUGS:
        for frame, path in sources_for(slug):
            if not os.path.exists(path):
                missing.append((slug, frame, path))
    if missing:
        print("MISSING INPUT FRAMES -- cannot fit the villager sets yet:")
        for slug, frame, path in missing:
            print(f"  {slug:11s} {frame:14s} {path}")
        print(f"{len(missing)} missing file(s); Task 1 generation must finish first.")
        return 1

    rows = []
    for slug in SLUGS:
        idle, walk = fit_slug(slug)
        if idle is None:
            return 1
        paths = write_slug(slug, idle, walk)
        rows.append((slug, idle, walk))
        print(f"{slug}: wrote " + ", ".join(os.path.basename(p) for p in paths))

    for slug, idle, walk in rows:
        check_frame(idle, f"{slug} idle")
        for i, arr in enumerate(walk or []):
            check_frame(arr, f"{slug} walk-{i + 1}")
    check_outputs(rows)
    build_sheet(rows)
    print("ALL CHECKS PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main())
