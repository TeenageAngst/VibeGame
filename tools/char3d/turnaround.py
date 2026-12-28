"""Task 4: Tracer T-pose turnaround (GATE G1).

Generates the four orthographic T-pose views of the fantasy Tracer anchor with the
local H3 image edit wrapper, keys them off the green screen, aligns them on a shared
2048 canvas and composes the labelled review sheet.
"""

import json
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image

REPO = Path(__file__).resolve().parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import graphs, review  # noqa: E402

RAW_DIR = REPO / "art/characters/raw/tracer3d/turnaround"
REVIEW_DIR = REPO / "art/characters/raw/tracer3d/review"
ANCHOR = REPO / "art/characters/sheets/comfy-tracer-fantasy-238184040549.png"
SHEET_SCRIPT = REPO / "art/_scripts/make_tracer_turnaround_sheet.py"
VIEWS = ("front", "right", "back", "left")
CANVAS = 2048
TARGET_H = 1600

# Camera on the character's right side (at -X looking +X) puts the character's front (-Y) on
# screen-right; the left side mirrors it. This matches register.canvas_to_world_side.
VIEW_PHRASES = {
    "front": "Orthographic front view, the character facing the camera directly.",
    "right": "Orthographic side view, camera on the character's right side, character facing screen-right.",
    "back": "Orthographic back view, the character facing directly away from the camera.",
    "left": "Orthographic side view, camera on the character's left side, character facing screen-left.",
}

_PROMPT_TEMPLATE = (
    "Using <Picture 1> as the exact character: same face, same skin tone, same short spiky dark hair, "
    "same goggles, same fantasy villager outfit pieces, colours, palette and accessories (hooded cloak "
    "draped over the shoulders and down the back, tunic, belt and pouches, bracers, boots). Full body "
    "head to toe, single figure, neutral straight-on T-pose: arms extended horizontally to the sides "
    "at shoulder height, palms down, legs straight, feet slightly apart, chin level. {VIEW}. "
    "Accurate realistic-fantasy proportions as in <Picture 1>, not chibi. Isolated on a completely "
    "flat pure green chroma-key background #00FF00 filling the entire frame, even neutral studio "
    "lighting, no ground, no cast shadow, no text, no border. Character centred with clear green "
    "margin on all sides."
)

# MiniMax edit ignores polite "side view" phrasing and re-renders the front; the explicit
# 90-degree rotation + facial profile cues below are what actually produces true profiles.
_SIDE_TEMPLATE = (
    "Using <Picture 1> as the exact character. ROTATE the character 90 degrees around the vertical "
    "axis so the camera sees her in a strict side profile. {SIDE}. Her face is in profile: nose "
    "points to the {DIR} edge of the frame, only one eye and one ear are visible, her chest and feet "
    "point to the {DIR} side. The shoulders are one directly behind the other and the outstretched "
    "T-pose arms point toward and away from the camera (the near arm is foreshortened toward the "
    "viewer, the far arm is hidden behind her). Same face, same short spiky dark hair, same goggles "
    "on the forehead, same brown hooded shoulder cloak draped over the shoulders and down the back, "
    "same cream and orange tunic, belt with two pouches, leather bracers on both forearms, brown "
    "boots. Full body head to toe, neutral straight-on T-pose, legs straight together. Isolated on a "
    "completely flat pure green chroma-key background #00FF00 filling the entire frame, even neutral "
    "studio lighting, no ground, no cast shadow, no text, no border. Character centred with clear "
    "green margin on all sides."
)

# From the anchor the model draws the back cloak as a short shawl; this prompt pins the long
# hooded cloak to mid-calf (matching the front) and asks for a zoomed-out framing.
_BACK_TEMPLATE = (
    "Using <Picture 1> as the exact character. ROTATE the character 180 degrees around the "
    "vertical axis so the camera is directly behind her and we see her BACK. Back view: we see "
    "the back of her short spiky brown hair, the goggles strap around the back of her head, and "
    "the LONG brown hooded cloak covering her entire back, hanging from the shoulders all the "
    "way down to her mid-calves in a long flowing cape exactly as long as the cape seen at the "
    "sides in <Picture 1> - NOT a short shawl or capelet. The long cloak has the hood resting "
    "between the shoulder blades, covering the back and the backs of the legs. Outstretched "
    "T-pose arms horizontal to the sides with the brown leather bracers and hands visible on "
    "both sides, legs straight, feet slightly apart, heels visible from behind. Same outfit, "
    "colours and materials: long brown cloak, cream and orange tunic, belt, brown boots. Full "
    "body head to toe, neutral straight-on T-pose, zoomed out so the whole figure including "
    "BOTH fully visible hands fits inside the frame with at least 8% empty green margin on the "
    "left, right, top and bottom edges - do NOT crop the hands or arms at the frame edges. "
    "Isolated on a completely flat pure green chroma-key background #00FF00 filling the entire "
    "frame, even neutral studio lighting, no ground, no cast shadow, no text, no border."
)

# Full H3 edit prompt per view. Screen-right = -Y (character front) for the `right` view; this
# matches register.canvas_to_world_side (camera on the character's right side).
RAW_PROMPTS = {
    "front": _PROMPT_TEMPLATE.format(VIEW=VIEW_PHRASES["front"]),
    "right": _SIDE_TEMPLATE.format(
        SIDE="Camera on the character's right side, showing the character's right profile",
        DIR="right"),
    "back": _BACK_TEMPLATE,
    "left": _SIDE_TEMPLATE.format(
        SIDE="Camera on the character's left side, showing the character's left profile",
        DIR="left"),
}

# H3 keeps the source aspect and zooms a T-pose to fill the width, clipping the hands; the back
# edit gets a horizontally padded (wider) source so the full arm span stays inside the frame.
BACK_PAD_TOTAL = 636


def _pad_green(src: Path, dest: Path, extra_total: int = BACK_PAD_TOTAL) -> Path:
    from PIL import Image
    im = Image.open(src).convert("RGB")
    width = im.width + int(extra_total)
    pad = Image.new("RGB", (width, im.height), (0, 255, 0))
    pad.paste(im, ((width - im.width) // 2, 0))
    dest.parent.mkdir(parents=True, exist_ok=True)
    pad.save(dest)
    return dest


def _load_views_json(out_dir: Path) -> dict:
    p = out_dir / "views.json"
    if p.exists():
        try:
            return json.loads(p.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            return {}
    return {}


def generate_raw(raw_dir: Path = RAW_DIR, force: bool = False,
                 prompts: dict | None = None, anchor: Path = ANCHOR) -> dict:
    """Run the four H3 edits (reusing existing raw files unless force). Returns seeds."""
    raw_dir = Path(raw_dir)
    raw_dir.mkdir(parents=True, exist_ok=True)
    prompts = prompts or RAW_PROMPTS
    meta = _load_views_json(raw_dir)
    seeds = dict(meta.get("h3_seed", {}))
    for view in VIEWS:
        dest = raw_dir / f"raw_{view}.png"
        if dest.exists() and not force:
            print(f"[turnaround] reusing {dest}")
            seeds.setdefault(view, None)
            continue
        # Rotate/edit the generated front view (same figure) once it exists; fall back to
        # the identity anchor for the front view itself.
        src = raw_dir / "raw_front.png"
        if view == "front" or not src.exists():
            src = anchor
        if view == "back" and src == raw_dir / "raw_front.png":
            src = _pad_green(src, raw_dir / "_src_back_padded.png")
        print(f"[turnaround] H3 edit: {view} (source {Path(src).name}) ...", flush=True)
        seed = graphs.run_h3_edit(src, prompts[view], dest, megapixels=4)
        seeds[view] = seed
        meta["h3_seed"] = seeds
        meta_path = raw_dir / "views.json"
        meta_path.write_text(json.dumps(meta, indent=2), encoding="utf-8")
        print(f"[turnaround] {view}: seed={seed} -> {dest}", flush=True)
    meta["h3_seed"] = seeds
    (raw_dir / "views.json").write_text(json.dumps(meta, indent=2), encoding="utf-8")
    return seeds


def _key_rgba(rgb: np.ndarray) -> np.ndarray:
    """Key the green backdrop using art/_scripts/cleanup.py.

    H3 edit rolls come out on a dim textured green (RGB ~ (10,155,30)), not pure
    #00FF00, so the tolerant border-median key is the right one (see cleanup.py).
    """
    sys.path.insert(0, str(REPO / "art/_scripts"))
    import cleanup  # noqa: E402
    return cleanup.key_out_tolerant(rgb, tol=60.0)


def _crop_to_silhouette(rgba: np.ndarray) -> Image.Image:
    """Drop stray specks (largest component) and crop to the alpha bounding box."""
    try:
        sys.path.insert(0, str(REPO / "art/_scripts"))
        import cleanup  # noqa: E402
        cropped = cleanup.largest_component_crop(rgba)
    except Exception:
        alpha = rgba[:, :, 3] > 10
        if not alpha.any():
            raise ValueError("empty silhouette after keying")
        ys, xs = np.nonzero(alpha)
        cropped = rgba[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    return Image.fromarray(cropped, "RGBA")


def _key_bbox(im: Image.Image, threshold: int = 8):
    a = np.asarray(im.getchannel("A"))
    mask = a > threshold
    if not mask.any():
        return None
    ys, xs = np.nonzero(mask)
    return [int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1]


def key_and_align(raw_dir: Path, out_dir: Path, canvas: int = CANVAS,
                  target_h: int = TARGET_H) -> dict:
    """Key raw_<view>.png files, put all four on a shared canvas, write views.json."""
    raw_dir = Path(raw_dir)
    out_dir = Path(out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    meta = _load_views_json(out_dir)

    missing = [v for v in VIEWS if not (raw_dir / f"raw_{v}.png").exists()]
    if missing:
        raise FileNotFoundError(f"missing turnaround raw views: {', '.join(missing)}")

    views_info = {}
    for view in VIEWS:
        raw_im = Image.open(raw_dir / f"raw_{view}.png").convert("RGB")
        rgba = _key_rgba(np.asarray(raw_im))
        cut = _crop_to_silhouette(rgba)
        w, h = cut.size
        scale = target_h / float(h)
        new_w = max(1, int(round(w * scale)))
        new_h = target_h
        max_w = canvas - 16
        if new_w > max_w:
            scale *= max_w / float(new_w)
            new_w = max_w
            new_h = max(1, int(round(h * scale)))
        fitted = cut.resize((new_w, new_h), Image.LANCZOS)
        canvas_im = Image.new("RGBA", (canvas, canvas), (0, 0, 0, 0))
        x = (canvas - new_w) // 2
        y = canvas - 8 - new_h
        canvas_im.paste(fitted, (x, y), fitted)
        dest = out_dir / f"{view}.png"
        canvas_im.save(dest)
        views_info[view] = {
            "bbox": _key_bbox(canvas_im),
            "raw_size": [raw_im.width, raw_im.height],
            "cut_size": [w, h],
            "placed_size": [new_w, new_h],
            "scale": scale,
        }
        print(f"[turnaround] {view}: cut {w}x{h} -> placed {new_w}x{new_h} bbox {views_info[view]['bbox']}")

    data = {
        "canvas": canvas,
        "target_height": target_h,
        "views": views_info,
    }
    if meta.get("h3_seed"):
        data["h3_seed"] = meta["h3_seed"]
    (out_dir / "views.json").write_text(json.dumps(data, indent=2), encoding="utf-8")
    return data


def compose_sheet(out_dir: Path = RAW_DIR) -> Path:
    """Compose the labelled 4-view sheet + per-view crops via make_tracer_turnaround_sheet.py."""
    out_dir = Path(out_dir)
    sheet = out_dir / "aligned.png"
    crops = out_dir / "crops"
    cmd = [
        sys.executable, str(SHEET_SCRIPT),
        "Tracer T-pose turnaround", "fantasy villager anchor - H3 local edit, keyed RGBA, shared canvas",
        str(sheet), "--prefix", "tracer-tpose", "--crop-out", str(crops),
    ]
    for view in VIEWS:
        cmd += ["--view", f"{view}={(out_dir / f'{view}.png').as_posix()}"]
    subprocess.run(cmd, check=True, cwd=str(REPO))
    return sheet


def run(force: bool = False) -> str:
    """Full stage 1: generate raw views, align, write the G1 review bundle."""
    raw_dir = Path(RAW_DIR)
    raw_dir.mkdir(parents=True, exist_ok=True)
    seeds = generate_raw(raw_dir, force=force)
    data = key_and_align(raw_dir, raw_dir)
    sheet = compose_sheet(raw_dir)
    seed_text = ", ".join(f"{v} h3 seed {data.get('h3_seed', {}).get(v)}" for v in VIEWS)
    review.write_review(REVIEW_DIR, "Tracer 3D prototype", [review.Section(
        key="G1",
        heading="G1 Tracer T-pose turnaround",
        images=[ANCHOR, sheet, *[raw_dir / f"{v}.png" for v in VIEWS]],
        caption=("Anchor (left/top) then the labelled 4-view turnaround and each aligned transparent "
                 f"view (front, right, back, left) on a shared {CANVAS}px canvas.\n{seed_text}"),
        columns=2,
    )])
    print(f"[turnaround] review: {REVIEW_DIR / 'index.html'}")
    print(f"[turnaround] seeds: {seeds}")
    return "awaiting-owner"


if __name__ == "__main__":
    force = "--force" in sys.argv
    result = run(force=force)
    print("stage 1-turnaround:", result)
