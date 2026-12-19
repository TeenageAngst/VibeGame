#!/usr/bin/env python3
"""Border-dom probe for exotic crop ladder rolls (strange-corn/starbloom).

Prints backdrop stats needed to pick key_out vs key_out_tolerant per the
integration rule: border-dom median >= 246 -> pure-green key_out is safe;
below 246 -> key_out_tolerant. Also reports the pure-green pixel share.
"""
import sys

import numpy as np
from PIL import Image


def probe(path):
    rgb = np.array(Image.open(path).convert("RGB"))
    border = np.concatenate([
        rgb[0, :, :].reshape(-1, 3), rgb[-1, :, :].reshape(-1, 3),
        rgb[:, 0, :].reshape(-1, 3), rgb[:, -1, :].reshape(-1, 3)])
    r = border[:, 0].astype(np.int16)
    g = border[:, 1].astype(np.int16)
    b = border[:, 2].astype(np.int16)
    dom = g - np.maximum(r, b)
    med = float(np.median(dom))
    pure = float((dom >= 246).mean()) * 100
    # interior check too (vignette can dim center differently)
    ri = rgb[:, :, 0].astype(np.int16)
    gi = rgb[:, :, 1].astype(np.int16)
    bi = rgb[:, :, 2].astype(np.int16)
    domi = gi - np.maximum(ri, bi)
    print(f"{path}")
    print(f"  size {rgb.shape[1]}x{rgb.shape[0]}")
    print(f"  border dom: median {med:.0f}  min {dom.min()}  max {dom.max()}")
    print(f"  border pure-green (dom>=246): {pure:.1f}%")
    print(f"  full-image dom median: {float(np.median(domi)):.0f}")
    print(f"  KEY: {'key_out' if med >= 246 else 'key_out_tolerant'}")


for p in sys.argv[1:]:
    probe(p)
