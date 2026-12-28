"""Deterministic canvas -> world registration math for part assembly (Task 7)."""

from dataclasses import dataclass

BoxPx = tuple[float, float, float, float]


@dataclass
class Placement:
    scale: float
    tx: float
    ty: float
    tz: float


def canvas_to_world_front(box: BoxPx, front_sil: BoxPx, canvas_px: int,
                          height_m: float = 1.75) -> tuple[float, float, float, float]:
    """Map a canvas-pixel box on the front view to world (x0, x1, z0, z1)."""
    sx0, sy0, sx1, sy1 = front_sil
    bx0, by0, bx1, by1 = box
    sil_h = float(sy1 - sy0)
    scale = height_m / sil_h
    cx = (sx0 + sx1) / 2.0
    x0 = (bx0 - cx) * scale
    x1 = (bx1 - cx) * scale
    z0 = (sy1 - by1) * scale
    z1 = (sy1 - by0) * scale
    return x0, x1, z0, z1


def canvas_to_world_side(box: BoxPx, side_sil: BoxPx, canvas_px: int,
                         height_m: float = 1.75) -> tuple[float, float]:
    """Map a canvas-pixel box on the right-side view to world (y0, y1); front = -Y.

    The right-side view has screen right = -Y (character front).
    """
    sx0, sy0, sx1, sy1 = side_sil
    bx0, by0, bx1, by1 = box
    sil_h = float(sy1 - sy0)
    scale = height_m / sil_h
    cx = (sx0 + sx1) / 2.0
    y1 = -(bx0 - cx) * scale   # screen-left edge -> larger +Y (back)
    y0 = -(bx1 - cx) * scale   # screen-right edge -> smaller/negative Y (front)
    return y0, y1


def solve_placement(part_bbox_min, part_bbox_max,
                    target_front_xz, target_side_y,
                    adjust_m=(0.0, 0.0, 0.0)) -> Placement:
    """Scale + translate a part's local bbox onto its canvas target boxes."""
    bminx, bminy, bminz = part_bbox_min
    bmaxx, bmaxy, bmaxz = part_bbox_max
    tx0, tx1, tz0, tz1 = target_front_xz
    ty0, ty1 = target_side_y
    scale = (tz1 - tz0) / (bmaxz - bminz)
    bcx = (bminx + bmaxx) / 2.0
    bcy = (bminy + bmaxy) / 2.0
    target_cx = (tx0 + tx1) / 2.0
    target_cy = (ty0 + ty1) / 2.0
    tx = target_cx - scale * bcx
    ty = target_cy - scale * bcy
    tz = tz0 - scale * bminz
    tx += adjust_m[0]
    ty += adjust_m[1]
    tz += adjust_m[2]
    return Placement(scale=scale, tx=tx, ty=ty, tz=tz)
