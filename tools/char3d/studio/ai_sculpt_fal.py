#!/usr/bin/env python3
"""Repeatable multi-view Image-to-3D benchmark & generator via fal.ai.

Generates high-poly stylized hero meshes + PBR textures from locked 360° reference
views for any VibeGame villager. Supports benchmarking multiple flagship 3D models
in parallel and downloading GLB + preview renders + full request metadata.

Supported model presets (--models):
  - tripo      : tripo3d/h3.5/multiview-to-3d     (2-4 views [front,left,back,right], ~$0.65)
  - hunyuan    : fal-ai/hunyuan-3d/v3.1/pro/image-to-3d (front+back+left+right+3/4, ~$0.90)
  - hunyuan36  : hunyuan-3d/v3.6/image-to-3d      (front+views, 4K unlit PBR, ~$1.70)
  - trellis    : fal-ai/trellis-2                 (single best view, 1024/1536p O-Voxel, ~$0.30-$0.35)
  - rodin      : fal-ai/hyper3d/rodin/v2.5        (up to 5 views, delighted PBR / TAPose, ~$0.40)

Usage examples:
  # Dry-run on Tracer head views (validates paths & shows payloads, $0 spent):
  python3 tools/char3d/studio/ai_sculpt_fal.py --character tracer --mode head --dry-run

  # Benchmark Tripo H3.5 + Hunyuan3D 3.1 Pro + TRELLIS.2 on Tracer head views:
  python3 tools/char3d/studio/ai_sculpt_fal.py --character tracer --mode head \\
      --models tripo,hunyuan,trellis

  # Split a 4-panel horizontal turnaround sheet and run full-body benchmark:
  python3 tools/char3d/studio/ai_sculpt_fal.py --character tracer --mode fullbody \\
      --sheet art/characters/canon3d/tracer/refs/tracer_360_fullbody_sheet.jpg \\
      --models tripo,hunyuan,rodin
"""

from __future__ import annotations

import argparse
import concurrent.futures
import json
import os
import sys
import time
import urllib.request
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

import numpy as np
from PIL import Image

REPO = Path(__file__).resolve().parents[3]


@dataclass(frozen=True)
class ModelSpec:
    key: str
    endpoint: str
    label: str
    est_usd: float


MODEL_SPECS: Dict[str, ModelSpec] = {
    "tripo": ModelSpec(
        key="tripo",
        endpoint="tripo3d/h3.5/multiview-to-3d",
        label="Tripo H3.5 Multiview",
        est_usd=0.65,
    ),
    "hunyuan": ModelSpec(
        key="hunyuan",
        endpoint="fal-ai/hunyuan-3d/v3.1/pro/image-to-3d",
        label="Hunyuan3D 3.1 Pro Multiview",
        est_usd=0.90,
    ),
    "hunyuan36": ModelSpec(
        key="hunyuan36",
        endpoint="hunyuan-3d/v3.6/image-to-3d",
        label="Hunyuan3D 3.6 Multiview",
        est_usd=1.70,
    ),
    "trellis": ModelSpec(
        key="trellis",
        endpoint="fal-ai/trellis-2",
        label="TRELLIS.2 (1024p)",
        est_usd=0.30,
    ),
    "rodin": ModelSpec(
        key="rodin",
        endpoint="fal-ai/hyper3d/rodin/v2.5",
        label="Hyper3D Rodin v2.5",
        est_usd=0.40,
    ),
}


def split_turnaround_sheet(
    sheet_path: Path,
    out_dir: Path,
    view_names: Tuple[str, str, str, str] = ("front", "left_front", "left", "back"),
    pad_frac: float = 0.08,
    target_size: int = 1024,
) -> Dict[str, Path]:
    """Split a 4-panel horizontal turnaround sheet into clean, uniformly framed square PNGs.

    Detects the uniform studio gray background from corner pixels, finds the 4 horizontal
    character islands, crops each tightly with consistent vertical scale across all 4 panels,
    and centers them on a clean square canvas matching the background color.
    """
    out_dir.mkdir(parents=True, exist_ok=True)
    im = Image.open(sheet_path).convert("RGB")
    arr = np.asarray(im, dtype=np.float32)
    h, w, _ = arr.shape

    # Sample background color from the four corners
    corners = np.concatenate(
        [arr[:16, :16].reshape(-1, 3), arr[:16, -16:].reshape(-1, 3),
         arr[-16:, :16].reshape(-1, 3), arr[-16:, -16:].reshape(-1, 3)],
        axis=0,
    )
    bg_rgb = np.median(corners, axis=0)
    dist = np.linalg.norm(arr - bg_rgb[None, None, :], axis=-1)
    fg = dist > 18.0

    # Find global vertical span across all 4 panels so every view shares identical vertical scale
    ys_all = np.where(fg.any(axis=1))[0]
    if len(ys_all) == 0:
        raise RuntimeError(f"Could not detect foreground subject in {sheet_path}")
    y0_global, y1_global = int(ys_all[0]), int(ys_all[-1]) + 1
    subj_h = y1_global - y0_global

    # Divide horizontally into 4 equal quarters, then tighten horizontally around each panel's subject
    q_w = w / 4.0
    side = int(round(subj_h * (1.0 + 2.0 * pad_frac)))
    bg_tuple = tuple(int(round(c)) for c in bg_rgb)

    paths: Dict[str, Path] = {}
    for idx, vname in enumerate(view_names):
        x_lo = int(round(idx * q_w))
        x_hi = int(round((idx + 1) * q_w))
        sub_fg = fg[y0_global:y1_global, x_lo:x_hi]
        xs = np.where(sub_fg.any(axis=0))[0]
        if len(xs) == 0:
            raise RuntimeError(f"Panel {idx} ({vname}) appears empty in {sheet_path}")
        px0 = x_lo + int(xs[0])
        px1 = x_lo + int(xs[-1]) + 1
        panel_w = px1 - px0
        panel_side = max(side, int(round(panel_w * (1.0 + 2.0 * pad_frac))))

        crop = im.crop((px0, y0_global, px1, y1_global))
        canvas = Image.new("RGB", (panel_side, panel_side), bg_tuple)
        ox = (panel_side - panel_w) // 2
        oy = (panel_side - subj_h) // 2
        canvas.paste(crop, (ox, oy))
        if panel_side != target_size:
            canvas = canvas.resize((target_size, target_size), Image.Resampling.LANCZOS)

        out_p = out_dir / f"{vname}.png"
        canvas.save(out_p)
        paths[vname] = out_p

    return paths


def resolve_views(args: argparse.Namespace, work_dir: Path) -> Dict[str, Path]:
    """Resolve input view paths from CLI args, turnaround sheet, or default Tracer refs."""
    views: Dict[str, Path] = {}

    if args.sheet:
        sheet_p = Path(args.sheet)
        if not sheet_p.is_absolute():
            sheet_p = REPO / sheet_p
        views.update(split_turnaround_sheet(sheet_p, work_dir / "split_views"))
    elif not args.front and args.character == "tracer":
        if args.mode == "head":
            hv = REPO / "art/characters/canon3d/tracer/refs/head_views"
            defaults = {
                "front": hv / "head_front.png",
                "left_front": hv / "head_3q.png",
                "left": hv / "head_side.png",
                "back": hv / "head_back.png",
            }
            for k, p in defaults.items():
                if p.exists():
                    views[k] = p
        else:
            sheet_p = REPO / "art/characters/canon3d/tracer/refs/tracer_360_fullbody_sheet.jpg"
            views.update(split_turnaround_sheet(sheet_p, work_dir / "split_views"))

    # Explicit CLI overrides
    cli_map = {
        "front": args.front,
        "left": args.left,
        "back": args.back,
        "right": args.right,
        "left_front": args.left_front,
        "right_front": args.right_front,
    }
    for k, val in cli_map.items():
        if val:
            p = Path(val)
            if not p.is_absolute():
                p = REPO / p
            if not p.exists():
                raise FileNotFoundError(f"View '{k}' not found: {p}")
            views[k] = p

    if "front" not in views:
        raise ValueError("A 'front' view is required (pass --front or --sheet).")
    return views


def build_payload(
    model_key: str,
    urls: Dict[str, str],
    mode: str,
    trellis_view: str = "front",
    trellis_res: int = 1024,
    rodin_quad: bool = False,
) -> Dict[str, Any]:
    """Construct verified fal.ai request payload for each 3D model."""
    if model_key == "tripo":
        # Tripo H3.5 multiview positional order: [front, left, back, right] (2-4 views; front required).
        # Tripo docs: use the subject's left and right sides.
        if "right" in urls:
            ordered = [
                urls["front"],
                urls.get("left", ""),
                urls.get("back", ""),
                urls["right"],
            ]
        elif "back" in urls:
            ordered = [urls["front"], urls.get("left", ""), urls["back"]]
        elif "left" in urls:
            ordered = [urls["front"], urls["left"]]
        else:
            ordered = [urls["front"]]
        return {
            "image_urls": ordered,
            "texture": True,
            "pbr": True,
            "texture_quality": "detailed",
            "geometry_quality": "detailed",
            "texture_alignment": "original_image",
            "orientation": "align_image",
        }

    if model_key == "hunyuan":
        payload: Dict[str, Any] = {
            "input_image_url": urls["front"],
            "generate_type": "Normal",
            "enable_pbr": True,
            "face_count": 500000,
        }
        opt_fields = {
            "back": "back_image_url",
            "left": "left_image_url",
            "right": "right_image_url",
            "left_front": "left_front_image_url",
            "right_front": "right_front_image_url",
        }
        for k, field_name in opt_fields.items():
            if k in urls:
                payload[field_name] = urls[k]
        return payload

    if model_key == "hunyuan36":
        view_images = []
        for k in ("back", "left", "right", "left_front", "right_front"):
            if k in urls:
                view_images.append({"view": k, "image_url": urls[k]})
        payload = {
            "image_url": urls["front"],
            "generate_type": "Normal",
            "enable_pbr": True,
            "texture_resolution": "4k",
            "texture_format": "png",
            "seamless_texture": True,
            "bake_lighting": False,
        }
        if view_images:
            payload["view_images"] = view_images
        return payload

    if model_key == "trellis":
        chosen = urls.get(trellis_view) or urls["front"]
        return {
            "image_url": chosen,
            "resolution": trellis_res,
            "texture_size": 2048,
            "decimation_target": 500000,
            "remesh": True,
        }

    if model_key == "rodin":
        ordered = [urls[k] for k in ("front", "left_front", "left", "back", "right") if k in urls]
        return {
            "image_urls": ordered[:5],
            "tier": "Gen-2.5-High",
            "geometry_file_format": "glb",
            "material": "PBR",
            "quality_mesh_option": "50K Quad" if rodin_quad else "Auto",
            "hd_texture": True,
            "texture_delight": True,
            "TAPose": (mode == "fullbody"),
            "preview_render": True,
        }

    raise KeyError(f"Unsupported model key: {model_key}")


def _extract_glb_url(result: Dict[str, Any]) -> Optional[str]:
    """Extract primary GLB download URL across Tripo / Hunyuan / TRELLIS / Rodin schemas."""
    for key in ("model_mesh", "model_glb", "pbr_model", "base_model"):
        val = result.get(key)
        if isinstance(val, dict) and val.get("url"):
            return str(val["url"])
    model_urls = result.get("model_urls")
    if isinstance(model_urls, dict):
        glb = model_urls.get("glb")
        if isinstance(glb, dict) and glb.get("url"):
            return str(glb["url"])
        if isinstance(glb, str) and glb:
            return glb
    return None


def _extract_preview_url(result: Dict[str, Any]) -> Optional[str]:
    for key in ("rendered_image", "thumbnail", "preview_image"):
        val = result.get(key)
        if isinstance(val, dict) and val.get("url"):
            return str(val["url"])
        if isinstance(val, str) and val.startswith("http"):
            return val
    return None


def _download_file(url: str, dest: Path) -> int:
    dest.parent.mkdir(parents=True, exist_ok=True)
    req = urllib.request.Request(url, headers={"User-Agent": "VibeGame-Char3D/1.0"})
    with urllib.request.urlopen(req, timeout=180) as resp:
        data = resp.read()
    dest.write_bytes(data)
    return len(data)


def run_single_model(
    model_key: str,
    urls: Dict[str, str],
    out_dir: Path,
    mode: str,
    trellis_view: str,
    trellis_res: int,
    rodin_quad: bool,
) -> Dict[str, Any]:
    import fal_client

    spec = MODEL_SPECS[model_key]
    model_dir = out_dir / model_key
    model_dir.mkdir(parents=True, exist_ok=True)

    payload = build_payload(
        model_key,
        urls,
        mode=mode,
        trellis_view=trellis_view,
        trellis_res=trellis_res,
        rodin_quad=rodin_quad,
    )
    (model_dir / "request.json").write_text(json.dumps(payload, indent=2))

    t0 = time.time()
    print(f"[{model_key}] submitting to {spec.endpoint} (~${spec.est_usd:.2f})...", flush=True)

    def _on_update(update: Any) -> None:
        status_cls = type(update).__name__
        logs = getattr(update, "logs", None)
        if logs:
            last = logs[-1].get("message", "") if isinstance(logs[-1], dict) else str(logs[-1])
            if last:
                print(f"[{model_key}] {status_cls}: {last}", flush=True)

    result = fal_client.subscribe(
        spec.endpoint,
        arguments=payload,
        with_logs=True,
        on_queue_update=_on_update,
    )
    elapsed = time.time() - t0
    (model_dir / "result.json").write_text(json.dumps(result, indent=2))

    glb_url = _extract_glb_url(result)
    if not glb_url:
        raise RuntimeError(f"[{model_key}] No GLB URL found in response keys: {list(result.keys())}")

    glb_path = model_dir / f"{model_key}.glb"
    glb_bytes = _download_file(glb_url, glb_path)

    preview_path: Optional[Path] = None
    prev_url = _extract_preview_url(result)
    if prev_url:
        ext = ".jpg" if ".jpg" in prev_url.lower() or ".jpeg" in prev_url.lower() else ".png"
        preview_path = model_dir / f"preview{ext}"
        try:
            _download_file(prev_url, preview_path)
        except Exception as exc:
            print(f"[{model_key}] warning: failed to download preview: {exc}", flush=True)
            preview_path = None

    rec = {
        "model": model_key,
        "label": spec.label,
        "endpoint": spec.endpoint,
        "est_usd": spec.est_usd,
        "elapsed_sec": round(elapsed, 1),
        "glb_path": str(glb_path),
        "glb_mb": round(glb_bytes / (1024 * 1024), 2),
        "preview_path": str(preview_path) if preview_path else None,
        "task_id": result.get("task_id"),
        "seed": result.get("seed"),
    }
    print(
        f"[{model_key}] DONE in {elapsed:.1f}s -> {glb_path.name} ({rec['glb_mb']:.2f} MB)",
        flush=True,
    )
    return rec


def main() -> None:
    ap = argparse.ArgumentParser(description="Benchmark multi-view Image-to-3D models on fal.ai")
    ap.add_argument("--character", default="tracer", help="Character slug (default: tracer)")
    ap.add_argument("--mode", choices=("head", "fullbody"), default="head")
    ap.add_argument("--models", default="tripo,hunyuan,trellis", help="Comma-separated model keys")
    ap.add_argument("--sheet", default="", help="Optional 4-panel horizontal turnaround sheet")
    ap.add_argument("--front", default="")
    ap.add_argument("--left", default="")
    ap.add_argument("--back", default="")
    ap.add_argument("--right", default="")
    ap.add_argument("--left-front", default="")
    ap.add_argument("--right-front", default="")
    ap.add_argument("--trellis-view", default="front", help="View key for TRELLIS.2 (front or left_front)")
    ap.add_argument("--trellis-res", type=int, choices=(512, 1024, 1536), default=1024)
    ap.add_argument("--rodin-quad", action="store_true", help="Request 50K Quad mesh on Rodin v2.5")
    ap.add_argument("--out-dir", default="", help="Output directory (defaults under art/characters/raw/)")
    ap.add_argument("--dry-run", action="store_true", help="Validate views & print payloads without API calls")
    args = ap.parse_args()

    model_keys = [m.strip() for m in args.models.split(",") if m.strip()]
    for mk in model_keys:
        if mk not in MODEL_SPECS:
            raise SystemExit(f"Unknown model '{mk}'. Choices: {', '.join(MODEL_SPECS)}")

    if args.out_dir:
        out_dir = Path(args.out_dir)
        if not out_dir.is_absolute():
            out_dir = REPO / out_dir
    else:
        out_dir = REPO / f"art/characters/raw/{args.character}_studio/fal_bench_{args.mode}"
    out_dir.mkdir(parents=True, exist_ok=True)

    views = resolve_views(args, out_dir)
    est_total = sum(MODEL_SPECS[m].est_usd for m in model_keys)
    print(f"[ai_sculpt_fal] character={args.character} mode={args.mode} out={out_dir}")
    print(f"[ai_sculpt_fal] resolved views: { {k: str(v) for k, v in views.items()} }")
    print(f"[ai_sculpt_fal] models={model_keys} est_total=${est_total:.2f}")

    if args.dry_run:
        fake_urls = {k: f"https://v3b.fal.media/files/dry-run/{v.name}" for k, v in views.items()}
        for mk in model_keys:
            payload = build_payload(
                mk,
                fake_urls,
                mode=args.mode,
                trellis_view=args.trellis_view,
                trellis_res=args.trellis_res,
                rodin_quad=args.rodin_quad,
            )
            print(f"\n--- {mk} ({MODEL_SPECS[mk].endpoint}) ---")
            print(json.dumps(payload, indent=2))
        return

    if not os.environ.get("FAL_KEY"):
        raise SystemExit("ERROR: FAL_KEY environment variable is not set.")

    import fal_client

    # Upload each view once to fal CDN and reuse across all models
    uploaded_urls: Dict[str, str] = {}
    for k, path in views.items():
        print(f"[upload] uploading {k}: {path.name}...", flush=True)
        uploaded_urls[k] = fal_client.upload_file(str(path))
        print(f"[upload] {k} -> {uploaded_urls[k]}", flush=True)

    (out_dir / "uploaded_views.json").write_text(json.dumps(uploaded_urls, indent=2))

    records: List[Dict[str, Any]] = []
    errors: Dict[str, str] = {}
    with concurrent.futures.ThreadPoolExecutor(max_workers=len(model_keys)) as pool:
        fut_map = {
            pool.submit(
                run_single_model,
                mk,
                uploaded_urls,
                out_dir,
                args.mode,
                args.trellis_view,
                args.trellis_res,
                args.rodin_quad,
            ): mk
            for mk in model_keys
        }
        for fut in concurrent.futures.as_completed(fut_map):
            mk = fut_map[fut]
            try:
                records.append(fut.result())
            except Exception as exc:
                errors[mk] = str(exc)
                print(f"[{mk}] FAILED: {exc}", file=sys.stderr, flush=True)

    records.sort(key=lambda r: model_keys.index(r["model"]))
    summary = {
        "character": args.character,
        "mode": args.mode,
        "views": {k: str(v) for k, v in views.items()},
        "models": records,
        "errors": errors,
    }
    summary_path = out_dir / "benchmark_summary.json"
    summary_path.write_text(json.dumps(summary, indent=2))
    print(f"\n[ai_sculpt_fal] wrote summary -> {summary_path}", flush=True)
    if errors:
        print(f"[ai_sculpt_fal] errors: {errors}", file=sys.stderr, flush=True)


if __name__ == "__main__":
    main()
