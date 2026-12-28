import json

from PIL import Image

from tests.char3d_util import collect
from tools.char3d import parts

load_tests = collect(globals())


def test_map_view_to_canvas_maps_silhouette_back():
    crop = (100, 200, 500, 600)                       # 400 px crop
    sil = (100, 100, 300, 400)                        # half-size, offset in a 800x800 view
    out = parts.map_view_to_canvas(crop, (800, 800), sil)
    assert out == (150, 250, 250, 400)


def test_load_boxes_rejects_missing_view_and_out_of_range(tmp_path):
    good = {p: {v: [0.1, 0.2, 0.9, 0.8] for v in parts.VIEWS} for p in parts.TRACER_PARTS}
    p = tmp_path / "parts.json"
    p.write_text(json.dumps(dict(good, targets={"x": 1})), encoding="utf-8")
    boxes = parts.load_boxes(p)
    assert set(boxes) == set(parts.TRACER_PARTS)
    assert boxes["head"]["front"] == (0.1, 0.2, 0.9, 0.8)

    bad = json.loads(json.dumps(good))
    del bad["gear"]["back"]
    p.write_text(json.dumps(bad), encoding="utf-8")
    try:
        parts.load_boxes(p)
        assert False
    except ValueError:
        pass

    bad = json.loads(json.dumps(good))
    bad["head"]["front"] = [0.1, 0.2, 1.2, 0.8]
    p.write_text(json.dumps(bad), encoding="utf-8")
    try:
        parts.load_boxes(p)
        assert False
    except ValueError:
        pass

    bad = json.loads(json.dumps(good))
    bad["head"]["front"] = [0.5, 0.2, 0.4, 0.8]
    p.write_text(json.dumps(bad), encoding="utf-8")
    try:
        parts.load_boxes(p)
        assert False
    except ValueError:
        pass


def test_crop_part_pads_and_composites_on_green(tmp_path):
    src = tmp_path / "view.png"
    im = Image.new("RGBA", (200, 200), (0, 0, 0, 0))
    im.paste((200, 100, 50, 255), (80, 80, 120, 120))
    im.save(src)
    dest = tmp_path / "crop.png"
    parts.crop_part(src, (0.4, 0.4, 0.6, 0.6), dest)
    out = Image.open(dest)
    assert out.mode == "RGB"
    # box is 40x40 px at (80,80)-(120,120); 8% pad ~3 px each side -> 46x46
    assert out.size == (46, 46)
    assert out.getpixel((0, 0)) == (0, 255, 0)
    assert out.getpixel((23, 23)) == (200, 100, 50)


def test_build_targets_maps_views_and_preserves_boxes(tmp_path):
    boxes = {p: {v: [0.25, 0.0, 0.75, 1.0] for v in parts.VIEWS} for p in parts.TRACER_PARTS}
    parts_dir = tmp_path / "parts"
    for part in parts.TRACER_PARTS:
        d = parts_dir / part
        d.mkdir(parents=True)
        for view in parts.VIEWS:
            im = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
            im.paste((255, 255, 255, 255), (256, 256, 768, 768))
            im.save(d / f"{view}.png")
    pj = tmp_path / "turnaround" / "parts.json"
    pj.parent.mkdir(parents=True)
    pj.write_text(json.dumps(boxes), encoding="utf-8")
    targets = parts.build_targets(parts_dir, boxes, canvas=2048, parts_json=pj)
    # head front: crop box (512,0)-(1536,2048); sil is at 25%..75% of view -> canvas x 768..1280
    t = targets["head"]["front_box_px"]
    assert t == [768, 512, 1280, 1536]
    saved = json.loads(pj.read_text(encoding="utf-8"))
    assert saved["targets"]["head"]["front_box_px"] == [768, 512, 1280, 1536]
    assert saved["head"]["front"] == [0.25, 0.0, 0.75, 1.0]   # hand-filled boxes preserved
