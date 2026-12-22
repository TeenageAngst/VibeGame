"""Mechanical QA metrics for rendered silhouettes and sprite frames."""

import numpy as np
from PIL import Image


def alpha_bbox(img: Image.Image, threshold: int = 8):
    """(x0, y0, x1, y1) bounding box of pixels with alpha > threshold, or None."""
    a = np.asarray(img.convert("RGBA").getchannel("A"))
    mask = a > threshold
    if not mask.any():
        return None
    ys, xs = np.nonzero(mask)
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def _mask(img: Image.Image, size, threshold: int = 8):
    im = img.convert("RGBA")
    if im.size != tuple(size):
        im = im.resize(tuple(size), Image.NEAREST)
    a = np.asarray(im.getchannel("A"))
    return a > threshold


def silhouette_iou(a: Image.Image, b: Image.Image, size=(512, 512)) -> float:
    ma = _mask(a, size)
    mb = _mask(b, size)
    union = np.logical_or(ma, mb).sum()
    if union == 0:
        return 0.0
    return float(np.logical_and(ma, mb).sum() / union)


def frame_delta(a: Image.Image, b: Image.Image) -> float:
    """Mean absolute RGBA difference over pixels opaque in either image (0..1)."""
    ia = np.asarray(a.convert("RGBA"), dtype=np.float32)
    ib = np.asarray(b.convert("RGBA"), dtype=np.float32)
    if ia.shape != ib.shape:
        raise ValueError(f"frame_delta: size mismatch {ia.shape} vs {ib.shape}")
    union = (ia[..., 3] > 8) | (ib[..., 3] > 8)
    if not union.any():
        return 0.0
    return float(np.abs(ia[union] - ib[union]).mean() / 255.0)
