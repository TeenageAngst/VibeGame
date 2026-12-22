"""Task 6: per-part Trellis2 rolls, mechanical silhouette QA, auto re-roll."""

import argparse
import hashlib
import json
import subprocess
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageOps

REPO = Path(__file__).resolve().parents[2]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import comfy, graphs, parts, qa  # noqa: E402

RAW_ROOT = REPO / "art/characters/raw/tracer3d"
PARTS_DIR = RAW_ROOT / "parts"
QA_DIR = PARTS_DIR / "qa"
GRAPHS_DIR = RAW_ROOT / "graphs"
REPORT_PATH = PARTS_DIR / "report.json"
BLENDER_EXE = Path(r"C:\Program Files\Blender Foundation\Blender 5.3\blender.exe")
QA_GLB_SCRIPT = REPO / "tools/char3d/blender/qa_glb.py"

ATTEMPT_SEEDS = (4242, 4243)
REQUIRED_VIEWS = ("front", "right", "back", "left")
MIN_IOU = 0.50
MEAN_IOU = 0.65
MAX_TRIS = 150_000
# In-graph decimation must land UNDER the QA tris cap (the plan's 180k builder
# default guaranteed a tris failure on every part); 120k matches assemble.py.
DECIMATE_FACES = 120_000
NEG_AXIS_FRAC = 0.01
MIRROR_MARGIN = 0.10


def evaluate_part(ious: dict, tris: int, bbox_min, bbox_max) -> tuple:
    """Mechanical QA pass/fail for one rolled part."""
    reasons = []
    vals = {}
    for view in REQUIRED_VIEWS:
        v = ious.get(view)
        if v is None:
            reasons.append(f"missing view: {view}")
        else:
            vals[view] = float(v)
    for view, v in vals.items():
        if v < MIN_IOU:
            reasons.append(f"{view} IoU {v:.3f} < {MIN_IOU:.2f}")
    if vals:
        mean = sum(vals.values()) / len(vals)
        if mean < MEAN_IOU:
            reasons.append(f"mean IoU {mean:.3f} < {MEAN_IOU:.2f}")
    if int(tris) > MAX_TRIS:
        reasons.append(f"tris {int(tris)} > {MAX_TRIS}")
    ext = [float(b - a) for a, b in zip(bbox_min, bbox_max)]
    largest = max(ext) if ext else 0.0
    if largest <= 0.0 or any(e <= NEG_AXIS_FRAC * largest for e in ext):
        reasons.append(f"degenerate bbox extents {ext}")
    for view in REQUIRED_VIEWS:
        flipped = ious.get(f"{view}_flipped")
        if flipped is not None and view in vals and float(flipped) > vals[view] + MIRROR_MARGIN:
            reasons.append(f"mirrored:{view}")
    return (len(reasons) == 0), reasons


def file_sha256(path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        for chunk in iter(lambda: fh.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def input_hashes(part: str, parts_dir=None) -> dict:
    parts_dir = Path(parts_dir or PARTS_DIR)
    return {view: file_sha256(parts_dir / part / f"{view}.png") for view in REQUIRED_VIEWS}


def flat_view(src, dest) -> Path:
    """Composite a keyed RGBA view onto flat black (template ImageCropToMask bg) -> RGB."""
    src, dest = Path(src), Path(dest)
    im = Image.open(src).convert("RGBA")
    bg = Image.new("RGBA", im.size, (0, 0, 0, 255))
    bg.alpha_composite(im)
    dest.parent.mkdir(parents=True, exist_ok=True)
    bg.convert("RGB").save(dest)
    return dest


def normalize_for_iou(img: Image.Image, size: int = 512) -> Image.Image:
    """Alpha-bbox crop, scale preserving aspect to fit size x size, centre on transparent."""
    im = img.convert("RGBA")
    a = np.asarray(im.getchannel("A"))
    mask = a > 8
    if not mask.any():
        return Image.new("RGBA", (size, size), (0, 0, 0, 0))
    ys, xs = np.nonzero(mask)
    cut = im.crop((int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))
    w, h = cut.size
    scale = size / float(max(w, h))
    nw, nh = max(1, int(round(w * scale))), max(1, int(round(h * scale)))
    cut = cut.resize((nw, nh), Image.LANCZOS)
    out = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    out.alpha_composite(cut, ((size - nw) // 2, (size - nh) // 2))
    return out


def compute_ious(sil_dir, part, parts_dir=None, size: int = 512) -> dict:
    """IoU of each rendered silhouette vs the matching keyed part view (+ flipped variant)."""
    parts_dir = Path(parts_dir or PARTS_DIR)
    sil_dir = Path(sil_dir)
    out = {}
    for view in REQUIRED_VIEWS:
        ref = normalize_for_iou(Image.open(parts_dir / part / f"{view}.png"), size)
        sil_path = sil_dir / "silhouettes" / f"{view}.png"
        if not sil_path.exists():
            out[view] = 0.0
            continue
        sil = normalize_for_iou(Image.open(sil_path), size)
        out[view] = qa.silhouette_iou(sil, ref, (size, size))
        flipped_ref = ImageOps.mirror(ref)
        out[f"{view}_flipped"] = qa.silhouette_iou(sil, flipped_ref, (size, size))
    return out


def run_qa_glb(glb_path, out_dir, blender_exe=None) -> dict:
    blender_exe = Path(blender_exe or BLENDER_EXE)
    out_dir = Path(out_dir)
    cmd = [str(blender_exe), "--background", "--python", str(QA_GLB_SCRIPT),
           "--", "--glb", str(glb_path), "--out", str(out_dir)]
    proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                          errors="replace", timeout=900)
    stats_path = out_dir / "stats.json"
    if proc.returncode != 0 or not stats_path.exists():
        tail = ((proc.stdout or "") + "\n" + (proc.stderr or ""))[-2500:]
        raise RuntimeError(f"qa_glb failed for {glb_path}:\n{tail}")
    return json.loads(stats_path.read_text(encoding="utf-8"))


def _load_report() -> dict:
    if REPORT_PATH.exists():
        try:
            return json.loads(REPORT_PATH.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            return {}
    return {}


def _save_report(report: dict) -> None:
    REPORT_PATH.parent.mkdir(parents=True, exist_ok=True)
    REPORT_PATH.write_text(json.dumps(report, indent=2), encoding="utf-8")


def _cached_attempt(entry: dict | None, seed: int, hashes: dict):
    if not entry or entry.get("input_sha256") != hashes:
        return None
    for att in entry.get("attempts", []):
        if att.get("seed") == seed:
            glb = PARTS_DIR / f"{entry['part']}-s{seed}.glb"
            stats = QA_DIR / f"{entry['part']}-s{seed}" / "stats.json"
            if glb.exists() and stats.exists():
                return att
    return None


def roll_part(part: str, seeds=ATTEMPT_SEEDS, force: bool = False,
              report: dict | None = None, upload_dir=None) -> dict:
    """Roll one part across seeds until one passes QA. Updates and returns the report entry."""
    report = report if report is not None else _load_report()
    hashes = input_hashes(part)
    entry = report.get(part)
    if entry is None or entry.get("input_sha256") != hashes or force:
        entry = {
            "part": part,
            "seed": None,
            "ok": False,
            "ious": {},
            "tris": None,
            "bbox": None,
            "reasons": [],
            "attempts": [],
            "input_sha256": hashes,
            "prompt_id": None,
            "graph": None,
        }
    elif entry.get("ok"):
        print(f"[rolls] {part}: cached OK (seed {entry['seed']})", flush=True)
        report[part] = entry
        return entry

    upload_dir = Path(upload_dir or (GRAPHS_DIR / "uploads"))
    upload_dir.mkdir(parents=True, exist_ok=True)

    for seed in seeds:
        att = None if force else _cached_attempt(entry, seed, hashes)
        if att is not None:
            print(f"[rolls] {part} seed {seed}: cached attempt ok={att['ok']}", flush=True)
        else:
            uploaded = {}
            for view in REQUIRED_VIEWS:
                src = PARTS_DIR / part / f"{view}.png"
                up_path = upload_dir / f"{part}_{view}_flat.png"
                flat_view(src, up_path)
                uploaded[view] = comfy.upload_image(up_path)
            graph = graphs.build_trellis2_multiview(uploaded, seed,
                                                    decimate_faces=DECIMATE_FACES)
            graph["372"]["inputs"]["filename_prefix"] = f"3d/{part}_s{seed}"
            GRAPHS_DIR.mkdir(parents=True, exist_ok=True)
            graph_path = GRAPHS_DIR / f"{part}-s{seed}.json"
            graph_path.write_text(json.dumps(graph, indent=2), encoding="utf-8")
            print(f"[rolls] {part} seed {seed}: submitting (graph {graph_path.name}) ...", flush=True)
            prompt_id = comfy.submit(graph)
            history = comfy.wait(prompt_id, timeout_s=3600)
            items = comfy.output_entries(history, "372")
            glb_items = [it for it in items
                         if str(it.get("filename", "")).lower().endswith(".glb")]
            if not glb_items:
                raise RuntimeError(
                    f"{part} seed {seed}: no .glb in node 372 outputs: {items}")
            item = glb_items[0]
            glb_path = PARTS_DIR / f"{part}-s{seed}.glb"
            comfy.fetch_output(item["filename"], item.get("subfolder", ""), glb_path,
                               kind=item.get("type", "output"))
            qa_dir = QA_DIR / f"{part}-s{seed}"
            stats = run_qa_glb(glb_path, qa_dir)
            ious = compute_ious(qa_dir, part)
            bmin, bmax = stats["bbox_min"], stats["bbox_max"]
            ok, reasons = evaluate_part(ious, stats["tris"], bmin, bmax)
            att = {
                "seed": seed,
                "ok": ok,
                "reasons": reasons,
                "ious": {v: round(float(ious[v]), 4) for v in REQUIRED_VIEWS},
                "flipped_ious": {v: round(float(ious[f"{v}_flipped"]), 4) for v in REQUIRED_VIEWS},
                "tris": int(stats["tris"]),
                "bbox": {"min": list(bmin), "max": list(bmax)},
                "prompt_id": prompt_id,
                "graph": str(graph_path.relative_to(REPO)).replace("\\", "/"),
            }
            entry["attempts"].append(att)
            entry["prompt_id"] = prompt_id
            entry["graph"] = att["graph"]
            print(f"[rolls] {part} seed {seed}: ok={ok} tris={stats['tris']} "
                  f"ious={att['ious']} reasons={reasons}", flush=True)
        if att["ok"]:
            entry.update({
                "seed": seed,
                "ok": True,
                "ious": att["ious"],
                "tris": att["tris"],
                "bbox": att["bbox"],
                "reasons": [],
            })
            report[part] = entry
            _save_report(report)
            return entry
        entry.update({
            "seed": seed,
            "ok": False,
            "ious": att["ious"],
            "tris": att["tris"],
            "bbox": att["bbox"],
            "reasons": att["reasons"],
        })
        report[part] = entry
        _save_report(report)

    print(f"[rolls] {part}: NOT OK after seeds {list(seeds)}", flush=True)
    return entry


def run(force: bool = False, only=None) -> str:
    """Stage 3: roll all parts, write report.json, print summary table."""
    parts_list = list(only) if only else list(parts.TRACER_PARTS)
    report = _load_report()
    failed = []
    for part in parts_list:
        entry = roll_part(part, force=force, report=report)
        if not entry.get("ok"):
            failed.append(part)
    _save_report(report)
    print("\npart        seed   ok    tris     minIoU  meanIoU  reasons")
    for part in parts.TRACER_PARTS:
        e = report.get(part)
        if not e:
            continue
        ious = e.get("ious") or {}
        vals = [ious.get(v, 0.0) for v in REQUIRED_VIEWS] if ious else [0.0]
        print(f"{part:<11} {str(e.get('seed')):<6} {str(e.get('ok')):<5} "
              f"{str(e.get('tris')):<8} {min(vals):.3f}   {sum(vals)/len(vals):.3f}    "
              f"{', '.join(e.get('reasons') or [])}")
    if failed:
        raise RuntimeError(
            "parts failed QA after all seeds: " + ", ".join(failed) +
            " - pipeline stops for owner decision (do not assemble)")
    return "done"


def main(argv=None):
    ap = argparse.ArgumentParser(prog="generate_parts.py")
    ap.add_argument("--parts", default=None, help="comma-separated subset (default all)")
    ap.add_argument("--force", action="store_true")
    args = ap.parse_args(argv)
    only = [p.strip() for p in args.parts.split(",") if p.strip()] if args.parts else None
    try:
        result = run(force=args.force, only=only)
    except RuntimeError as exc:
        print(f"ERROR: {exc}")
        return 1
    print("stage 3-rolls:", result)
    return 0


if __name__ == "__main__":
    sys.exit(main())
