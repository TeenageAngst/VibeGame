#!/usr/bin/env python3
"""Local ComfyUI Image-to-3D runner & server capability checker for VibeGame villagers.

Mirrors `tools/char3d/studio/ai_sculpt_fal.py` so Local (Windows RTX + ComfyUI Desktop
at http://localhost:8188) and Antigravity (cloud fal.ai) share the EXACT same input view
splitting, output directory layout, and Blender 5.3 QA harness (`qa_ai_mesh.py`).

Usage examples:
  # 1. Inspect local ComfyUI server and report installed vs missing 3D nodes:
  python tools/char3d/studio/ai_sculpt_comfy.py --check-server

  # 2. Dry-run view resolution + workflow patching without queueing a job:
  python tools/char3d/studio/ai_sculpt_comfy.py --character tracer --mode fullbody \\
      --workflow comfy_tools_export/workflows_3d/trellis2_multiview_api.json \\
      --seeds 101,202 --dry-run

  # 3. Roll 3 seeds on local ComfyUI and save GLBs ready for qa_ai_mesh.py:
  python tools/char3d/studio/ai_sculpt_comfy.py --character tracer --mode fullbody \\
      --workflow comfy_tools_export/workflows_3d/trellis2_multiview_api.json \\
      --seeds 101,202,303
"""

from __future__ import annotations

import argparse
import copy
import json
import sys
import time
from pathlib import Path
from typing import Any, Dict, List, Optional, Tuple

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import comfy  # noqa: E402
from tools.char3d.studio.ai_sculpt_fal import resolve_views  # noqa: E402

# Known late-2026 ComfyUI 3D node class prefixes/patterns for --check-server diagnostics.
NODE_FAMILIES: Dict[str, Tuple[str, ...]] = {
    "TRELLIS.2": ("Trellis2", "TRELLIS2", "VaeDecodeShapeTrellis", "Trellis"),
    "Pixal3D Multi-View": ("Pixal3D",),
    "Hunyuan3D 2.1": ("Hy3D", "Hunyuan3D", "Hunyuan3d"),
    "UltraShape 1.0": ("UltraShape", "Ultrashape"),
    "UniRig": ("UniRig", "Unirig"),
    "3D Mesh Save/Load": ("Save3DAdvanced", "SaveGLB", "VoxelToMesh", "ExportMesh", "Load3D", "Preview3D"),
}


def check_server(server: str) -> int:
    """Query ComfyUI /object_info and print an audit of installed 3D generation nodes."""
    print(f"[comfy-3d] probing {server}/object_info ...", flush=True)
    try:
        info = comfy.object_info(server=server)
    except Exception as exc:
        print(f"[comfy-3d] ERROR: cannot reach ComfyUI at {server}: {exc}", file=sys.stderr)
        print("           Start ComfyUI Desktop (default http://localhost:8188) or pass --server URL.")
        return 1

    all_nodes = sorted(info.keys())
    print(f"[comfy-3d] connected! Total registered nodes: {len(all_nodes)}\n")
    for family, patterns in NODE_FAMILIES.items():
        matched = [n for n in all_nodes if any(p.lower() in n.lower() for p in patterns)]
        status = f"OK ({len(matched)} nodes)" if matched else "MISSING"
        print(f"  [{status:15s}] {family}")
        if matched:
            sample = ", ".join(matched[:8])
            more = f" ... (+{len(matched) - 8} more)" if len(matched) > 8 else ""
            print(f"                    -> {sample}{more}")
    print("\nRecommended missing packs can be installed via ComfyUI Manager (see docs/art/dual-agent-3d-pipeline.md).")
    return 0


def _match_view_key(title: str) -> Optional[str]:
    t = title.strip().lower().replace("-", "_").replace(" ", "_")
    aliases = {
        "front": ("front", "front_view", "front_source", "input_front", "main"),
        "left": ("left", "left_view", "left_source", "side", "side_view"),
        "back": ("back", "back_view", "back_source", "rear"),
        "right": ("right", "right_view", "right_source"),
        "left_front": ("left_front", "3q", "three_quarter", "hero_3q"),
        "right_front": ("right_front",),
    }
    for key, names in aliases.items():
        if t in names or any(t.startswith(n + "_") for n in names):
            return key
    return None


def patch_workflow(
    template: Dict[str, Any],
    uploaded_views: Dict[str, str],
    seed: int,
    prefix: str,
    mesh_input: Optional[str] = None,
) -> Tuple[Dict[str, Any], List[str]]:
    """Patch an API-format ComfyUI 3D workflow with uploaded views, seed, and output prefix.

    Convention for API-format workflow templates:
      - Any `LoadImage` node whose `_meta.title` matches a view name (`front`, `left`,
        `back`, `right`, `left_front`, `side`, `3q`) gets its `inputs.image` replaced.
      - If only ONE `LoadImage` node exists and its title is generic, it receives `front`.
      - Any node with an integer `seed` (or `noise_seed`) input gets set to `seed`.
      - Any 3D save node (`Save3DAdvanced` / `SaveGLB` / `SaveMesh` / `Hy3DExportMesh` /
        `Trellis2ExportMesh` / `UltraShapeSaveMesh` / etc.) gets its `filename_prefix`
        set to `prefix`, and its node ID is returned so outputs can be downloaded cleanly.
    """
    graph = copy.deepcopy(template)
    load_nodes = [
        (nid, node) for nid, node in graph.items()
        if isinstance(node, dict) and node.get("class_type") == "LoadImage"
    ]

    patched_views: Dict[str, str] = {}
    for nid, node in load_nodes:
        title = str(node.get("_meta", {}).get("title", ""))
        vkey = _match_view_key(title)
        if vkey and vkey in uploaded_views:
            node.setdefault("inputs", {})["image"] = uploaded_views[vkey]
            patched_views[nid] = vkey

    if not patched_views and len(load_nodes) == 1 and "front" in uploaded_views:
        nid, node = load_nodes[0]
        node.setdefault("inputs", {})["image"] = uploaded_views["front"]
        patched_views[nid] = "front"

    save_node_ids: List[str] = []
    for nid, node in graph.items():
        if not isinstance(node, dict):
            continue
        ct = str(node.get("class_type", ""))
        inputs = node.setdefault("inputs", {})

        # Patch seed fields on samplers/generators
        for sk in ("seed", "noise_seed"):
            if sk in inputs and isinstance(inputs[sk], (int, float)):
                inputs[sk] = int(seed)

        # Optional mesh input path for Pass 2 refinement workflows (e.g. UltraShape 1.0)
        if mesh_input and any(tok in ct.lower() for tok in ("load3d", "loadmesh", "trimeshload", "ultrashapeload")):
            for mk in ("mesh_path", "file_path", "path", "model_file", "mesh"):
                if mk in inputs and isinstance(inputs[mk], str):
                    inputs[mk] = mesh_input

        # Identify 3D output / export nodes
        ct_l = ct.lower()
        if any(tok in ct_l for tok in ("save3d", "saveglb", "savemesh", "exportmesh", "exportglb", "trimeshsave", "ultrashapesave")):
            save_node_ids.append(str(nid))
            for pk in ("filename_prefix", "file_prefix", "prefix"):
                if pk in inputs and isinstance(inputs[pk], str):
                    inputs[pk] = prefix

    return graph, save_node_ids


def _collect_glb_outputs(entry: Dict[str, Any], preferred_nodes: List[str]) -> List[Dict[str, Any]]:
    """Find saved .glb/.obj/.ply output file entries in a ComfyUI /history entry."""
    found: List[Dict[str, Any]] = []
    node_order = list(preferred_nodes) + [
        nid for nid in entry.get("outputs", {}).keys() if nid not in preferred_nodes
    ]
    seen = set()
    for nid in node_order:
        for item in comfy.output_entries(entry, nid):
            fn = str(item.get("filename", ""))
            if fn.lower().endswith((".glb", ".gltf", ".obj", ".ply")):
                key = (item.get("subfolder", ""), fn, item.get("type", "output"))
                if key not in seen:
                    seen.add(key)
                    found.append(item)
    return found


def main() -> None:
    ap = argparse.ArgumentParser(description="Run local ComfyUI 3D character workflows")
    ap.add_argument("--server", default=comfy.SERVER, help=f"ComfyUI URL (default: {comfy.SERVER})")
    ap.add_argument("--check-server", action="store_true", help="Probe local ComfyUI 3D nodes and exit")
    ap.add_argument("--character", default="tracer")
    ap.add_argument("--mode", choices=("head", "fullbody"), default="fullbody")
    ap.add_argument("--workflow", default="", help="Path to ComfyUI API-format 3D workflow JSON")
    ap.add_argument("--seeds", default="101,202,303", help="Comma-separated seeds to roll")
    ap.add_argument("--mesh-in", default="", help="Optional input mesh path for Pass-2 refiner (UltraShape)")
    ap.add_argument("--sheet", default="")
    ap.add_argument("--front", default="")
    ap.add_argument("--left", default="")
    ap.add_argument("--back", default="")
    ap.add_argument("--right", default="")
    ap.add_argument("--left-front", default="")
    ap.add_argument("--right-front", default="")
    ap.add_argument("--out-dir", default="")
    ap.add_argument("--timeout", type=int, default=1800)
    ap.add_argument("--dry-run", action="store_true")
    args = ap.parse_args()

    if args.check_server:
        raise SystemExit(check_server(args.server))

    if not args.workflow:
        raise SystemExit("ERROR: pass --workflow <api_workflow.json> (or run --check-server first).")

    wf_path = Path(args.workflow)
    if not wf_path.is_absolute():
        wf_path = REPO / wf_path
    if not wf_path.exists():
        raise SystemExit(f"ERROR: workflow file not found: {wf_path}")

    template = json.loads(wf_path.read_text(encoding="utf-8"))
    if "nodes" in template and isinstance(template["nodes"], list):
        raise SystemExit(
            f"ERROR: {wf_path.name} is a ComfyUI UI workflow, not API format.\n"
            "Enable Dev Mode in ComfyUI Settings and use 'Export (API)' to save the JSON."
        )

    if args.out_dir:
        out_dir = Path(args.out_dir)
        if not out_dir.is_absolute():
            out_dir = REPO / out_dir
    else:
        out_dir = REPO / f"art/characters/raw/{args.character}_studio/comfy_bench_{args.mode}"
    out_dir.mkdir(parents=True, exist_ok=True)

    views = resolve_views(args, out_dir)
    seeds = [int(s.strip()) for s in args.seeds.split(",") if s.strip()]
    print(f"[comfy-3d] character={args.character} mode={args.mode} workflow={wf_path.name}")
    print(f"[comfy-3d] views={ {k: str(v) for k, v in views.items()} }")
    print(f"[comfy-3d] seeds={seeds} out={out_dir}")

    if args.dry_run:
        fake_uploads = {k: f"dryrun/{v.name}" for k, v in views.items()}
        patched, save_ids = patch_workflow(
            template,
            fake_uploads,
            seed=seeds[0],
            prefix=f"{args.character}_{args.mode}_s{seeds[0]}",
            mesh_input=args.mesh_in or None,
        )
        print(f"[comfy-3d] dry-run patched OK; detected save nodes: {save_ids}")
        print(f"[comfy-3d] graph nodes: {len(patched)}")
        return

    # Upload all reference views once into ComfyUI input/char3d_<slug>/
    uploaded: Dict[str, str] = {}
    sub = f"char3d_{args.character}_{args.mode}"
    for k, p in views.items():
        print(f"[comfy-3d] uploading {k}: {p.name} -> {args.server}", flush=True)
        uploaded[k] = comfy.upload_image(p, server=args.server, subfolder=sub)

    records: List[Dict[str, Any]] = []
    for seed in seeds:
        tag = f"s{seed}"
        seed_dir = out_dir / tag
        seed_dir.mkdir(parents=True, exist_ok=True)
        prefix = f"{args.character}_{args.mode}_{tag}"
        graph, save_ids = patch_workflow(
            template,
            uploaded,
            seed=seed,
            prefix=prefix,
            mesh_input=args.mesh_in or None,
        )
        (seed_dir / "graph_api.json").write_text(json.dumps(graph, indent=2), encoding="utf-8")

        t0 = time.time()
        pid = comfy.submit(graph, server=args.server)
        print(f"[{tag}] queued prompt_id={pid} ...", flush=True)
        entry = comfy.wait(pid, timeout_s=args.timeout, server=args.server)
        elapsed = round(time.time() - t0, 1)
        (seed_dir / "history.json").write_text(json.dumps(entry, indent=2), encoding="utf-8")

        meshes = _collect_glb_outputs(entry, save_ids)
        if not meshes:
            raise RuntimeError(
                f"[{tag}] ComfyUI finished in {elapsed}s but no .glb/.obj output was reported. "
                f"Check {seed_dir / 'history.json'}."
            )

        primary = meshes[0]
        ext = Path(primary["filename"]).suffix or ".glb"
        dest = seed_dir / f"{tag}{ext}"
        comfy.fetch_output(
            primary["filename"],
            primary.get("subfolder", ""),
            dest,
            server=args.server,
            kind=primary.get("type", "output"),
        )
        mb = round(dest.stat().st_size / (1024 * 1024), 2)
        print(f"[{tag}] DONE in {elapsed}s -> {dest} ({mb:.2f} MB)", flush=True)
        records.append({
            "seed": seed,
            "tag": tag,
            "prompt_id": pid,
            "elapsed_sec": elapsed,
            "glb_path": str(dest),
            "glb_mb": mb,
        })

    summary = {
        "character": args.character,
        "mode": args.mode,
        "workflow": str(wf_path),
        "views": {k: str(v) for k, v in views.items()},
        "rolls": records,
    }
    summary_p = out_dir / "comfy_benchmark_summary.json"
    summary_p.write_text(json.dumps(summary, indent=2), encoding="utf-8")
    print(f"\n[comfy-3d] wrote summary -> {summary_p}", flush=True)

    # Print exact copy-paste Blender QA command for convenience
    ref_dir = out_dir / "split_views" if (out_dir / "split_views").exists() else Path(views["front"]).parent
    model_flags = " ".join(f"--model {r['tag']}={r['glb_path']}" for r in records)
    print(
        "\nNext step — run shared Blender 5.3 QA:\n"
        f"  blender --background --python tools/char3d/studio/qa_ai_mesh.py -- "
        f"--ref-dir {ref_dir} --out-dir {out_dir / 'qa'} {model_flags}"
    )


if __name__ == "__main__":
    main()
