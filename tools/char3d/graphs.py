"""ComfyUI runners and API-graph builders."""

import copy
import json
import re
import shutil
import subprocess
from pathlib import Path

from tools.char3d import comfy

REPO = Path(__file__).resolve().parents[2]
H3_SCRIPT = REPO / "comfy_tools_export" / "generate_image_edit.ps1"
TRELLIS_TEMPLATE = REPO / "2D to 3D Multi-views.json"
VIEW_KEYS = ("front", "left", "back", "right")

# Hardcoded Mercy crop/background chain in the template, plus the BiRefNet loader it uses.
_TEMPLATE_DROP = {
    "364", "338", "341", "342", "345", "192", "348", "351", "353", "312",
    "349", "350", "352", "340", "343", "344", "346", "193",
}
_SAVED_RE = re.compile(r"Saved:\s*(.+?\.png)\b")
_SEED_RE = re.compile(r"edited_(\d+)\.png$")


def run_h3_edit(source, prompt: str, dest, megapixels: int = 4) -> int:
    """Run the local H3 edit wrapper; move the result to dest; return the H3 seed."""
    source = Path(source).resolve()
    dest = Path(dest)
    if not source.exists():
        raise FileNotFoundError(f"H3 source not found: {source}")
    cmd = [
        "powershell", "-NoProfile", "-ExecutionPolicy", "Bypass",
        "-File", str(H3_SCRIPT),
        "-Source", str(source),
        "-Prompt", prompt,
        "-Megapixels", str(int(megapixels)),
        "-Server", comfy.SERVER,
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8",
                          errors="replace", timeout=3600)
    out = (proc.stdout or "") + "\n" + (proc.stderr or "")
    if proc.returncode != 0:
        raise RuntimeError(f"H3 edit failed (exit {proc.returncode}):\n{out[-3000:]}")
    m = _SAVED_RE.search(out)
    if not m:
        raise RuntimeError(f"H3 edit did not report a Saved: path:\n{out[-3000:]}")
    saved = Path(m.group(1).strip())
    if not saved.exists():
        raise FileNotFoundError(f"H3 edit reported missing output: {saved}")
    seed_m = _SEED_RE.search(saved.name)
    seed = int(seed_m.group(1)) if seed_m else -1
    dest.parent.mkdir(parents=True, exist_ok=True)
    shutil.move(str(saved), str(dest))
    return seed


def build_trellis2_multiview(views: dict, seed: int,
                             template=TRELLIS_TEMPLATE,
                             decimate_faces: int = 180_000) -> dict:
    """API-format Trellis2 multi-view graph from four keyed RGBA view images.

    `views` must have exactly the keys front/left/back/right, each an already
    uploaded ComfyUI image name. Improvements over the template: no hardcoded
    Mercy crop chain, no BiRefNet pass (the views carry their own alpha key:
    LoadImage MASK -> InvertMask -> ImageCropToMask), one seed for both samplers,
    and in-graph decimation to `decimate_faces`.
    """
    if set(views.keys()) != set(VIEW_KEYS):
        raise ValueError(f"views must have exactly keys {VIEW_KEYS}, got {sorted(views.keys())}")
    graph = copy.deepcopy(json.loads(Path(template).read_text(encoding="utf-8")))
    for nid in _TEMPLATE_DROP:
        graph.pop(nid, None)

    next_id = 401
    for key in VIEW_KEYS:
        load_id, inv_id, crop_id, save_id = (str(next_id + i) for i in range(4))
        next_id += 4
        graph[load_id] = {
            "class_type": "LoadImage",
            "inputs": {"image": views[key]},
            "_meta": {"title": f"{key} source"},
        }
        graph[inv_id] = {
            "class_type": "InvertMask",
            "inputs": {"mask": [load_id, 0]},
            "_meta": {"title": f"{key} alpha -> foreground mask"},
        }
        graph[crop_id] = {
            "class_type": "ImageCropToMask",
            "inputs": {
                "width": 1024, "height": 1024, "pad_factor": 1.1,
                "grow_mask": 0, "background": "#000000",
                "images": [load_id, 0], "masks": [inv_id, 0],
            },
            "_meta": {"title": f"{key} crop"},
        }
        graph[save_id] = {
            "class_type": "SaveImageAdvanced",
            "inputs": {"filename_prefix": f"{key}_view", "images": [crop_id, 0]},
            "_meta": {"title": f"{key}_view"},
        }
        graph["324"]["inputs"][key] = [save_id, 0]

    graph["3"]["inputs"]["seed"] = int(seed)
    graph["12"]["inputs"]["seed"] = int(seed)
    graph["186"]["inputs"]["target_face_count"] = int(decimate_faces)
    return graph
