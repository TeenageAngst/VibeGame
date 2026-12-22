from tests.char3d_util import collect
from tools.char3d import generate_parts as gp

load_tests = collect(globals())

GOOD = {"front": 0.8, "right": 0.7, "back": 0.75, "left": 0.65}


def test_qa_thresholds_and_reasons():
    ok, reasons = gp.evaluate_part(GOOD, 40_000, (0, 0, 0), (0.3, 0.2, 0.5))
    assert ok and reasons == []
    ok, reasons = gp.evaluate_part({**GOOD, "left": 0.40}, 40_000, (0, 0, 0), (0.3, 0.2, 0.5))
    assert not ok and any("left" in r for r in reasons)
    ok, reasons = gp.evaluate_part(GOOD, 200_000, (0, 0, 0), (0.3, 0.2, 0.5))
    assert not ok and any("tri" in r for r in reasons)
    ok, reasons = gp.evaluate_part(GOOD, 40_000, (0, 0, 0), (0.3, 0.2, 0.0))
    assert not ok


def test_mean_threshold_and_missing_view():
    ok, reasons = gp.evaluate_part({**GOOD, "front": 0.51, "right": 0.51, "back": 0.51, "left": 0.51},
                                   40_000, (0, 0, 0), (0.3, 0.2, 0.5))
    assert not ok and any("mean" in r for r in reasons)
    ok, reasons = gp.evaluate_part({"front": 0.9, "right": 0.9, "back": 0.9},
                                   40_000, (0, 0, 0), (0.3, 0.2, 0.5))
    assert not ok and any("left" in r for r in reasons)


def test_flipped_beats_unflipped_flags_mirrored():
    ious = {**GOOD, "front_flipped": 0.95, "right_flipped": 0.72}
    ok, reasons = gp.evaluate_part(ious, 40_000, (0, 0, 0), (0.3, 0.2, 0.5))
    assert not ok and "mirrored:front" in reasons
    assert not any("right" in r for r in reasons)


def test_flat_view_composites_rgba_onto_black(tmp_path):
    from PIL import Image
    src = tmp_path / "view.png"
    im = Image.new("RGBA", (8, 8), (0, 0, 0, 0))
    im.putpixel((4, 4), (200, 100, 50, 255))
    im.save(src)
    dest = tmp_path / "out" / "flat.png"
    gp.flat_view(src, dest)
    out = Image.open(dest)
    assert out.mode == "RGB" and out.size == (8, 8)
    assert out.getpixel((0, 0)) == (0, 0, 0)
    assert out.getpixel((4, 4)) == (200, 100, 50)
