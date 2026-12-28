from PIL import Image

from tests.char3d_util import collect
from tools.char3d import review

load_tests = collect(globals())


def test_write_review_is_cumulative_and_replaces_by_key(tmp_path):
    src = tmp_path / "a.png"
    Image.new("RGB", (8, 8), "red").save(src)
    b = tmp_path / "review"
    html = review.write_review(b, "Tracer 3D", [review.Section("G1", "G1 turnaround", [src], "old")])
    html = review.write_review(b, "Tracer 3D", [
        review.Section("G1", "G1 turnaround", [src], "new caption"),
        review.Section("G2", "G2 parts", [src], "parts"),
    ])
    text = html.read_text(encoding="utf-8")
    assert "new caption" in text and "old" not in text and "G2 parts" in text and "<img" in text
    assert (b / "img" / "a.png").exists()
    assert review.write_review(b, "Tracer 3D", []) is not None  # empty call keeps page
    assert "G2 parts" in (b / "index.html").read_text(encoding="utf-8")


def test_same_filename_from_different_paths_gets_distinct_stable_names(tmp_path):
    (tmp_path / "x").mkdir()
    (tmp_path / "y").mkdir()
    a = tmp_path / "x" / "view.png"
    b = tmp_path / "y" / "view.png"
    Image.new("RGB", (8, 8), "red").save(a)
    Image.new("RGB", (8, 8), "blue").save(b)
    out = tmp_path / "review"
    review.write_review(out, "T", [review.Section("k", "h", [a, b], "two")])
    imgs = sorted(p.name for p in (out / "img").iterdir())
    assert len(imgs) == 2
    # calling again with the same inputs reuses the same stable names
    review.write_review(out, "T", [review.Section("k", "h", [a, b], "two")])
    assert sorted(p.name for p in (out / "img").iterdir()) == imgs
