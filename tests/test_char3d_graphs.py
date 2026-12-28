import json

from tests.char3d_util import collect
from tools.char3d import graphs

load_tests = collect(globals())

VIEWS = {"front": "a.png", "left": "b.png", "back": "c.png", "right": "d.png"}


def _walk(g, link):
    node = g[link[0]]
    out = [node]
    for value in node["inputs"].values():
        if isinstance(value, list) and len(value) == 2 and isinstance(value[0], str):
            out.extend(_walk(g, value))
    return out


def _first_load_image(g, link):
    """Follow single-input links until the LoadImage node; return its `image` value."""
    node = g[link[0]]
    if node["class_type"] == "LoadImage":
        return node["inputs"]["image"]
    for value in node["inputs"].values():
        if isinstance(value, list) and len(value) == 2 and isinstance(value[0], str):
            found = _first_load_image(g, value)
            if found is not None:
                return found
    return None


def _chain(g, link):
    """Same link walker as _first_load_image, returning visited nodes instead."""
    return _walk(g, link)


def test_multiview_graph_wires_four_views_and_seeds():
    g = graphs.build_trellis2_multiview(VIEWS, seed=1234)
    cond = g["324"]["inputs"]
    for key in ("front", "left", "back", "right"):
        assert _first_load_image(g, cond[key]) == VIEWS[key]
    assert g["3"]["inputs"]["seed"] == 1234 and g["12"]["inputs"]["seed"] == 1234
    assert "Save3DAdvanced" == g["372"]["class_type"]
    assert "mercy_tpose_square.png" not in json.dumps(g)


def test_multiview_graph_workflow_improvements():
    g = graphs.build_trellis2_multiview(VIEWS, seed=1)
    assert g["186"]["inputs"]["target_face_count"] == 180_000
    # view chains feed LoadImage straight into the conditioning (views arrive
    # pre-flattened); no in-graph masking and no BiRefNet anywhere
    chain = _chain(g, g["324"]["inputs"]["front"])
    classes = [n["class_type"] for n in chain]
    assert "InvertMask" not in classes and "ImageCropToMask" not in classes
    assert "RemoveBackground" not in classes
    assert "RemoveBackground" not in [n["class_type"] for n in g.values()]
    assert "InvertMask" not in [n["class_type"] for n in g.values()]


def test_multiview_graph_requires_all_four_views():
    try:
        graphs.build_trellis2_multiview({"front": "a.png"}, seed=1)
        assert False
    except ValueError:
        pass
    try:
        graphs.build_trellis2_multiview({**VIEWS, "extra": "e.png"}, seed=1)
        assert False
    except ValueError:
        pass


def test_multiview_graph_has_no_dangling_links_and_keeps_output_chain():
    g = graphs.build_trellis2_multiview(VIEWS, seed=7)
    for nid, node in g.items():
        for key, value in node["inputs"].items():
            if isinstance(value, list) and len(value) == 2 and isinstance(value[0], str):
                assert value[0] in g, f"node {nid}.{key} -> missing {value[0]}"
    # all four SaveImageAdvanced previews + the conditioning + the output stay
    assert g["372"]["inputs"]["filename_prefix"] == "3d/ComfyUI"
    assert g["324"]["inputs"]["fov"] == 20
    for key in VIEWS:
        save = _chain(g, g["324"]["inputs"][key])[0]
        assert save["class_type"] == "SaveImageAdvanced"
        assert save["inputs"]["filename_prefix"] == f"{key}_view"
