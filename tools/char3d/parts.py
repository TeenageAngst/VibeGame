"""Task 5: Tracer part isolation sheets and canvas targets (GATE G2)."""

import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

REPO = Path(__file__).resolve().parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import contract, graphs, review, turnaround  # noqa: E402

TRACER_PARTS = contract.TRACER_PARTS
VIEWS = ("front", "right", "back", "left")
RAW_ROOT = REPO / "art/characters/raw/tracer3d"
TURN_DIR = RAW_ROOT / "turnaround"
PARTS_DIR = RAW_ROOT / "parts"
PARTS_JSON = TURN_DIR / "parts.json"
ISOLATED_SIZE = 1024
GREEN = (0, 255, 0)

# Per-part noun phrases (also the {PART} substitution).
ISOLATION_PROMPTS = {
    "head": "head (face, short spiky hair and goggles)",
    "body": ("under-tunic body wearing the OPEN hooded cloak: the cape panels hang at the sides and "
             "back leaving the tunic front, belt and pouches visible, the hood folded flat at the "
             "upper back, collar at the nape; torso, arms, hands, leggings and boots (boots are part "
             "of this piece), in a neutral T-pose with the arms extended horizontally to the sides at "
             "shoulder height, palms down"),
    "cloak": ("hooded cloak (long brown hooded cape hanging from the shoulders down to the calves; "
              "the hood is folded FLAT against the upper back between the shoulder blades, not raised "
              "at the neck; the collar sits snug at the nape; the cape hangs straight down behind)"),
    "boots": "pair of boots (both boots side by side, a symmetric pair as worn on both feet - not a single boot)",
    "gear": "belt with pouches and the two forearm bracers",
}

_ISOLATION_TEMPLATE = (
    "Using <Picture 1> as reference, show ONLY the character's {PART} from the same fantasy outfit. "
    "Same design, colours, materials and details as in <Picture 1>. Nothing else in the image: no "
    "face, no body, no other clothing pieces, no ground. {VIEW}. The complete {PART} centred and fully "
    "in frame on a completely flat pure green chroma-key background #00FF00, even neutral studio "
    "lighting, no shadow, no text."
)

ISOLATION_PROMPTS_VIEWS = {
    "front": "Orthographic front view",
    "right": "Orthographic side view from the character's right",
    "back": "Orthographic back view",
    "left": "Orthographic side view from the character's left",
}


def isolation_prompt(part: str, view: str) -> str:
    phrase = ISOLATION_PROMPTS[part]
    view_desc = turnaround.VIEW_PHRASES[view]
    return _ISOLATION_TEMPLATE.format(PART=phrase, VIEW=view_desc)


def load_boxes(path) -> dict:
    """Load normalised (x0, y0, x1, y1) crop boxes per part/view from parts.json."""
    path = Path(path)
    raw = json.loads(path.read_text(encoding="utf-8"))
    boxes = {}
    for part in TRACER_PARTS:
        if part not in raw or not isinstance(raw[part], dict):
            raise ValueError(f"parts.json: missing part '{part}'")
        boxes[part] = {}
        for view in VIEWS:
            if view not in raw[part]:
                raise ValueError(f"parts.json: missing view '{view}' for part '{part}'")
            vals = raw[part][view]
            if not isinstance(vals, (list, tuple)) or len(vals) != 4:
                raise ValueError(f"parts.json: {part}.{view} must be 4 numbers")
            try:
                x0, y0, x1, y1 = (float(v) for v in vals)
            except (TypeError, ValueError):
                raise ValueError(f"parts.json: {part}.{view} is not numeric")
            if not (0.0 <= x0 < x1 <= 1.0 and 0.0 <= y0 < y1 <= 1.0):
                raise ValueError(
                    f"parts.json: {part}.{view} box ({x0}, {y0}, {x1}, {y1}) out of bounds or inverted")
            boxes[part][view] = (x0, y0, x1, y1)
    return boxes


def crop_part(view_png, box_frac, dest, pad_frac: float = 0.08) -> Path:
    """Crop the aligned RGBA view to box_frac (+padding), composite on #00FF00, save RGB."""
    view_png = Path(view_png)
    dest = Path(dest)
    img = Image.open(view_png).convert("RGBA")
    w, h = img.size
    x0, y0, x1, y1 = box_frac
    bw, bh = (x1 - x0) * w, (y1 - y0) * h
    px0 = max(0, int(round(x0 * w - pad_frac * bw)))
    py0 = max(0, int(round(y0 * h - pad_frac * bh)))
    px1 = min(w, int(round(x1 * w + pad_frac * bw)))
    py1 = min(h, int(round(y1 * h + pad_frac * bh)))
    cut = img.crop((px0, py0, px1, py1))
    bg = Image.new("RGBA", cut.size, GREEN + (255,))
    bg.alpha_composite(cut)
    dest.parent.mkdir(parents=True, exist_ok=True)
    bg.convert("RGB").save(dest)
    return dest


def map_view_to_canvas(crop_box_px, view_size, silhouette_bbox):
    """Map a keyed isolated view's silhouette bbox back into aligned-canvas pixels."""
    cx0, cy0, cx1, cy1 = crop_box_px
    vw, vh = view_size
    sx0, sy0, sx1, sy1 = silhouette_bbox
    crop_w = cx1 - cx0
    crop_h = cy1 - cy0
    return (
        int(round(cx0 + sx0 * crop_w / float(vw))),
        int(round(cy0 + sy0 * crop_h / float(vh))),
        int(round(cx0 + sx1 * crop_w / float(vw))),
        int(round(cy0 + sy1 * crop_h / float(vh))),
    )


def _sil_bbox(im: Image.Image):
    a = np.asarray(im.convert("RGBA").getchannel("A"))
    mask = a > 8
    if not mask.any():
        raise ValueError("empty silhouette")
    ys, xs = np.nonzero(mask)
    return int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1


def build_targets(parts_dir, boxes: dict, canvas: int = 2048, parts_json=None) -> dict:
    """Write per-part canvas target boxes into parts.json under 'targets'."""
    parts_dir = Path(parts_dir)
    parts_json = Path(parts_json) if parts_json is not None else parts_dir.parent / "turnaround" / "parts.json"
    targets = {}
    for part in TRACER_PARTS:
        targets[part] = {}
        for view in VIEWS:
            vp = parts_dir / part / f"{view}.png"
            im = Image.open(vp).convert("RGBA")
            x0, y0, x1, y1 = boxes[part][view]
            crop_box = (
                int(round(x0 * canvas)), int(round(y0 * canvas)),
                int(round(x1 * canvas)), int(round(y1 * canvas)),
            )
            sil = _sil_bbox(im)
            mapped = map_view_to_canvas(crop_box, im.size, sil)
            targets[part][f"{view}_box_px"] = list(mapped)
            targets[part][f"{view}_crop_px"] = list(crop_box)

    data = {}
    if parts_json.exists():
        try:
            data = json.loads(parts_json.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            data = {}
    data["targets"] = targets
    parts_json.parent.mkdir(parents=True, exist_ok=True)
    parts_json.write_text(json.dumps(data, indent=2), encoding="utf-8")
    return targets


def isolate_view(part: str, view: str, boxes: dict, force: bool = False) -> Path:
    """Run the H3 part isolation for one part/view and key it onto a 1024 canvas.

    The aligned T-pose front view is passed as the second conditioning reference so
    H3 keeps the neutral T-pose instead of re-posing the piece.
    """
    dst = PARTS_DIR / part / f"{view}.png"
    raw = PARTS_DIR / part / f"raw_{view}.png"
    if dst.exists() and not force:
        print(f"[parts] reusing {dst}")
        return dst
    crop = TURN_DIR / f"partcrop_{part}_{view}.png"
    crop_part(TURN_DIR / f"{view}.png", boxes[part][view], crop)
    print(f"[parts] H3 isolate {part}/{view} ...", flush=True)
    ref = TURN_DIR / "front.png"
    seed = graphs.run_h3_edit(crop, isolation_prompt(part, view), raw, megapixels=4,
                              source2=ref if ref.exists() else None)
    rgb = np.asarray(Image.open(raw).convert("RGB"))
    rgba = turnaround._key_rgba(rgb)
    cut = turnaround._crop_to_silhouette(rgba)
    w, h = cut.size
    scale = min(1.0, (ISOLATED_SIZE - 32) / float(max(w, h)))
    if scale < 1.0:
        cut = cut.resize((max(1, int(round(w * scale))), max(1, int(round(h * scale)))), Image.LANCZOS)
    canvas = Image.new("RGBA", (ISOLATED_SIZE, ISOLATED_SIZE), (0, 0, 0, 0))
    canvas.alpha_composite(cut, ((ISOLATED_SIZE - cut.width) // 2, (ISOLATED_SIZE - cut.height) // 2))
    dst.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(dst)
    meta_path = PARTS_DIR / part / "seeds.json"
    seeds = json.loads(meta_path.read_text(encoding="utf-8")) if meta_path.exists() else {}
    seeds[view] = seed
    meta_path.write_text(json.dumps(seeds, indent=2), encoding="utf-8")
    print(f"[parts] {part}/{view}: seed={seed} -> {dst} ({cut.size})", flush=True)
    return dst


def run(force: bool = False, only: list | None = None) -> str:
    """Stage 2: isolate all parts, write targets, write the G2 review bundle."""
    if not PARTS_JSON.exists():
        raise FileNotFoundError(f"missing {PARTS_JSON} - fill the per-part crop boxes first")
    boxes = load_boxes(PARTS_JSON)
    parts = list(only) if only else list(TRACER_PARTS)
    for part in parts:
        for view in VIEWS:
            isolate_view(part, view, boxes, force=force)
    # rebuild targets from all parts present on disk
    if all((PARTS_DIR / p / f"{v}.png").exists() for p in TRACER_PARTS for v in VIEWS):
        build_targets(PARTS_DIR, boxes, canvas=2048, parts_json=PARTS_JSON)

    images = []
    for part in TRACER_PARTS:
        images.extend(PARTS_DIR / part / f"{v}.png" for v in VIEWS)
    review.write_review(REVIEW_DIR_OF(), "Tracer 3D prototype", [review.Section(
        key="G2",
        heading="G2 Part isolation sheets",
        images=images,
        caption=("Rows = head, body, cloak, boots, gear; columns = front, right, back, left "
                 "(keyed RGBA, 1024px centred). Confirm each part is recognisably Tracer's own "
                 "piece, isolated cleanly, in the right colour."),
        columns=4,
    )])
    return "awaiting-owner"


def REVIEW_DIR_OF():
    return RAW_ROOT / "review"


if __name__ == "__main__":
    print("stage 2-parts:", run(force="--force" in sys.argv))
