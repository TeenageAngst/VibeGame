#!/usr/bin/env python3
"""Place a kit piece into a base render with canon-anchored geometry.

Diffusion rolls fumble scene geometry: object-level plausibility (doors have hinges)
without scale/plane discipline, so every roll redraws the same piece at a different
size. This tool removes generation from the equation: isolate the piece once (polygon
+ feathered alpha), then place it into a base render via an affine transform whose
corners are explicit screen coordinates anchored to the base's own geometry (foundation
line, eave line, face-width fractions). Scale and placement become numbers.

Affine assumption: the target corners form a parallelogram (true for iso face planes),
solved from three corners; the fourth is checked and reported.

Usage:
  py place_kit_piece.py --base base.png --kit donor.png --kit-polygon "x,y;..." \
      --target-corners "TLx,TLy;TRx,TRy;BRx,BRy;BLx,BLy" --feather 4 \
      [--mirror] --out out.png
"""
import argparse
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter


def poly_mask(size, poly):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(poly, fill=255)
    return m


def solve_affine(kit_pts, tgt_pts):
    """A (3x3) with kit_coords = A @ [x, y, 1]^T for target (output) coords.
    kit_pts/tgt_pts: 3 matching (x, y) pairs. Solved per coordinate with a
    3x3 system; Pk @ inv(Pt) would be a PROJECTIVE map (exact only at the three
    anchors, shearing in between) - that bug tore placed pieces apart."""
    Pt = np.array([[x, y, 1] for x, y in tgt_pts], dtype=float)   # rows: target
    A = np.empty((3, 3))
    for j in range(2):
        A[j] = np.linalg.solve(Pt, np.array([p[j] for p in kit_pts]))
    A[2] = [0, 0, 1]
    return A


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", required=True)
    ap.add_argument("--kit", required=True)
    ap.add_argument("--kit-polygon", required=True)
    ap.add_argument("--target-corners", required=True, help="TL;TR;BR;BL as x,y pairs")
    ap.add_argument("--feather", type=int, default=4)
    ap.add_argument("--mirror", action="store_true",
                    help="horizontally mirror the kit first (opposite iso face orientation)")
    ap.add_argument("--out", required=True)
    a = ap.parse_args()

    def parse_pts(s):
        pts = []
        for p in s.split(";"):
            x, y = p.split(",")
            pts.append((float(x), float(y)))
        return pts

    if a.feather < 0:
        raise ValueError("--feather must be >= 0")
    base = Image.open(a.base).convert("RGB")
    kit = Image.open(a.kit).convert("RGBA")
    kit_pts = parse_pts(a.kit_polygon)
    if len(kit_pts) < 3:
        raise ValueError("--kit-polygon needs at least 3 points")
    if a.mirror:
        # Mirror the polygon with the image, or the mask lands on the wrong
        # region of the flipped kit (only symmetric pieces survived this).
        kit_pts = [(kit.width - 1 - x, y) for x, y in kit_pts]
        kit = kit.transpose(Image.FLIP_LEFT_RIGHT)

    kmask = poly_mask(kit.size, kit_pts)
    bbox = kmask.getbbox()
    if not bbox:
        raise ValueError("empty kit polygon")
    kit = kit.crop(bbox)
    # Snap green-dominant pixels to transparent BEFORE feathering, so the
    # green edge softens instead of leaving a hard transparent bite. Kit
    # polygons traced by eye clip a few rows of the roll's green background
    # at region borders. Measured on input rgb (despill-free), same rule as
    # the sheet keyer.
    ka = np.array(kit)
    r = ka[:, :, 0].astype(np.int16)
    g = ka[:, :, 1].astype(np.int16)
    b = ka[:, :, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    alpha = np.minimum(np.array(kmask.crop(bbox)), ka[:, :, 3])
    alpha = np.where(dom > 115, 0, alpha).astype(np.uint8)
    # Pad before blurring: GaussianBlur treats outside-the-crop as black, so
    # blurring the tight bbox crop shrinks alpha wherever the polygon touches
    # the bbox edge (a halo of base showing through the piece border).
    pad = max(1, int(a.feather * 3))
    alpha_img = Image.fromarray(alpha)
    padded = Image.new("L", (alpha_img.width + 2 * pad, alpha_img.height + 2 * pad), 0)
    padded.paste(alpha_img, (pad, pad))
    alpha = padded.filter(ImageFilter.GaussianBlur(a.feather)).crop(
        (pad, pad, pad + alpha_img.width, pad + alpha_img.height))
    kit.putalpha(alpha)
    stem, _ext = os.path.splitext(a.out)
    kit.save(stem + "-kit.png")  # reusable kit piece

    corners = parse_pts(a.target_corners)
    if len(corners) != 4:
        raise ValueError("--target-corners needs exactly 4 points (TL;TR;BR;BL)")
    tl, tr, br, bl = corners
    # Output canvas: target bbox, axis-aligned.
    xs = [tl[0], tr[0], br[0], bl[0]]
    ys = [tl[1], tr[1], br[1], bl[1]]
    ox, oy = int(min(xs)), int(min(ys))
    ow, oh = int(max(xs)) - ox, int(max(ys)) - oy

    W, H = kit.size
    # Solve kit = A @ target from TL, TR, BL; verify BR.
    A = solve_affine([(0, 0), (W - 1, 0), (0, H - 1)],
                     [(tl[0] - ox, tl[1] - oy), (tr[0] - ox, tr[1] - oy),
                      (bl[0] - ox, bl[1] - oy)])
    pred = A @ np.array([br[0] - ox, br[1] - oy, 1])
    err = max(abs(pred[0] - (W - 1)), abs(pred[1] - (H - 1)))
    print(f"affine BR check: err {err:.1f} px (kit space)")
    if err > 2:
        print("WARNING: target corners are not a parallelogram; the affine "
              "placement will skew the piece (BR corner will not land)")

    # Premultiply RGB by alpha before the affine resample: bicubic over
    # straight-alpha pixels drags the RGB of fully transparent (green/black)
    # border pixels into the visible edge as a fringe.
    ka = np.array(kit).astype(np.float64)
    ka[:, :, :3] *= (ka[:, :, 3:4] / 255.0)
    premul = Image.fromarray(ka.astype(np.uint8), "RGBA")
    rgb = premul.convert("RGB").transform((ow, oh), Image.AFFINE,
                                       (A[0, 0], A[0, 1], A[0, 2],
                                        A[1, 0], A[1, 1], A[1, 2]),
                                       resample=Image.BICUBIC)
    al = kit.getchannel("A").transform((ow, oh), Image.AFFINE,
                                       (A[0, 0], A[0, 1], A[0, 2],
                                        A[1, 0], A[1, 1], A[1, 2]),
                                       resample=Image.BICUBIC)
    # Un-premultiply against the transformed alpha.
    pa = np.array(al).astype(np.float64)
    prgb = np.array(rgb).astype(np.float64)
    nz = pa > 0
    prgb[nz] = np.clip(prgb[nz] * 255.0 / pa[nz][:, None], 0, 255)
    placed = Image.fromarray(prgb.astype(np.uint8), "RGB")
    placed.putalpha(al)
    out = base.copy()
    out.paste(placed, (ox, oy), placed)
    out.save(a.out)
    print(f"saved {a.out} (kit {W}x{H} -> target {ow}x{oh} at ({ox},{oy})"
          f"{', mirrored' if a.mirror else ''})")


if __name__ == "__main__":
    main()