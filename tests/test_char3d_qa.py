from PIL import Image

from tests.char3d_util import collect
from tools.char3d import qa

load_tests = collect(globals())


def _solid(size, box, colour=(255, 255, 255, 255)):
    im = Image.new("RGBA", size, (0, 0, 0, 0))
    im.paste(colour, box)
    return im


def test_iou_identical_disjoint_and_half():
    sq = _solid((512, 512), (100, 100, 300, 300))
    assert qa.silhouette_iou(sq, sq) == 1.0
    far = _solid((512, 512), (350, 350, 500, 500))
    assert qa.silhouette_iou(sq, far) == 0.0
    shifted = _solid((512, 512), (166, 100, 366, 300))  # ~two-thirds overlap -> IoU ~0.5
    assert abs(qa.silhouette_iou(sq, shifted) - 0.5) < 0.02


def test_frame_delta_zero_for_same_and_positive_for_changed():
    sq = _solid((512, 512), (100, 100, 300, 300), (200, 180, 150, 255))
    other = _solid((512, 512), (100, 100, 300, 300), (20, 20, 20, 255))
    assert qa.frame_delta(sq, sq) == 0.0
    assert qa.frame_delta(sq, other) > 0.05
    moved = _solid((512, 512), (140, 100, 340, 300), (200, 180, 150, 255))
    assert qa.frame_delta(sq, moved) > 0.002
    empty = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    assert qa.frame_delta(empty, empty) == 0.0


def test_alpha_bbox_ignores_transparent_and_thresholds():
    im = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    im.putpixel((2, 3), (255, 255, 255, 4))   # below threshold
    im.paste((255, 255, 255, 255), (10, 12, 20, 30))
    assert qa.alpha_bbox(im) == (10, 12, 20, 30)
    assert qa.alpha_bbox(Image.new("RGBA", (8, 8), (0, 0, 0, 0))) is None
