"""Task 7: deterministic silhouette-registered assembly of Tracer parts (GATE G3).

Run:
  blender --background --python tools/char3d/blender/assemble.py

Reads art/characters/raw/tracer3d/parts/report.json (all parts must be OK), the canvas
targets from turnaround/parts.json and the silhouette boxes from turnaround/views.json.
Imports each parts/<part>-s<seed>.glb, joins it to tracer_<part>, scales/places it by
register.solve_placement, saves assembly/tracer_assembly.blend, writes mesh_report.json and
renders the 4-view T-pose composite plus an 8-yaw orbit strip for the G3 review gate.
"""

import json
import math
import shutil
import subprocess
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import contract, register, review  # noqa: E402

RAW_ROOT = REPO / "art/characters/raw/tracer3d"
PARTS_DIR = RAW_ROOT / "parts"
REPORT_PATH = PARTS_DIR / "report.json"
TURN_DIR = RAW_ROOT / "turnaround"
PARTS_JSON = TURN_DIR / "parts.json"
VIEWS_JSON = TURN_DIR / "views.json"
ALIGNED_SHEET = TURN_DIR / "aligned.png"
ASSEMBLY_DIR = RAW_ROOT / "assembly"
BLEND_PATH = ASSEMBLY_DIR / "tracer_assembly.blend"
MESH_REPORT_PATH = ASSEMBLY_DIR / "mesh_report.json"
TURNAROUND_4VIEW = ASSEMBLY_DIR / "turnaround_4view.png"
ORBIT_DIR = ASSEMBLY_DIR / "orbit"
ORBIT_STRIP = ASSEMBLY_DIR / "orbit_strip.png"
TPOSE_DIR = ASSEMBLY_DIR / "tpose_render"
REVIEW_DIR = RAW_ROOT / "review"
COMPOSE_SCRIPT = REPO / "tools/char3d/compose.py"

HEIGHT_M = 1.75
MAX_TRIS = 150_000
DECIMATE_TARGET = 120_000
# H3 keeps rendering a single boot no matter how the isolation prompt is worded, so the
# assembler places it as a mirrored pair at the turnaround's boot-centre offset.
BOOT_HIP_DX = 0.093
CANVAS_PX = 2048
TPOSE_RES = 2048
ORBIT_RES = 512
ORBIT_ORTHO = 2.4
CAM_DIST = 6.0
TARGET_Z = 0.9
TPOSE_VIEW_YAW = (("front", 0.0), ("right", -90.0), ("back", 180.0), ("left", 90.0))


def _system_python() -> str:
    candidates = []
    env_py = None
    try:
        import os
        env_py = os.environ.get("VIBEGAME_PYTHON")
    except Exception:
        pass
    if env_py:
        candidates.append(env_py)
    for name in ("python", "python3", "py"):
        p = shutil.which(name)
        if p:
            candidates.append(p)
    candidates.append(sys.executable)
    for cand in candidates:
        try:
            r = subprocess.run([cand, "-c", "import PIL"], capture_output=True, timeout=30)
            if r.returncode == 0:
                return cand
        except Exception:
            continue
    raise RuntimeError("no Python with Pillow found for image composition")


def _compose(*args) -> None:
    cmd = [_system_python(), str(COMPOSE_SCRIPT), *[str(a) for a in args]]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=300)
    if proc.returncode != 0:
        raise RuntimeError(f"compose failed: {proc.stdout}\n{proc.stderr}")


def _load_inputs():
    report = json.loads(REPORT_PATH.read_text(encoding="utf-8"))
    parts_data = json.loads(PARTS_JSON.read_text(encoding="utf-8"))
    exclude = set(parts_data.get("exclude", []))
    for part in contract.TRACER_PARTS:
        if part in exclude:
            continue
        entry = report.get(part)
        if not entry or not entry.get("ok") or entry.get("seed") is None:
            raise RuntimeError(f"part {part} did not pass QA; refusing to assemble")
        glb = PARTS_DIR / f"{part}-s{entry['seed']}.glb"
        if not glb.exists():
            raise FileNotFoundError(f"missing GLB for {part}: {glb}")
    views = json.loads(VIEWS_JSON.read_text(encoding="utf-8"))
    targets = parts_data.get("targets")
    if not targets:
        raise RuntimeError("parts.json has no 'targets' - run the 2-parts stage first")
    return report, views, parts_data, targets


def _join_imported(part: str):
    before = set(bpy.context.scene.objects)
    glb = PARTS_DIR / f"{part}-s{bpy.context.scene['_seed']}.glb"
    bpy.ops.import_scene.gltf(filepath=str(glb))
    new_objs = [o for o in bpy.context.scene.objects if o not in before]
    meshes = [o for o in new_objs if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"{glb}: no mesh objects imported")
    for o in new_objs:
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = f"tracer_{part}"
    obj.data.name = f"tracer_{part}_mesh"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return obj


def _bbox(obj):
    mw = obj.matrix_world
    verts = [mw @ v.co for v in obj.data.vertices]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    zs = [v.z for v in verts]
    return (min(xs), min(ys), min(zs)), (max(xs), max(ys), max(zs))


def _tri_count(obj) -> int:
    mesh = obj.data
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def _maybe_decimate(obj, part: str) -> None:
    tris = _tri_count(obj)
    if tris <= MAX_TRIS:
        return
    ratio = DECIMATE_TARGET / float(tris)
    mod = obj.modifiers.new(name="Decimate", type="DECIMATE")
    mod.decimate_type = "COLLAPSE"
    mod.ratio = ratio
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=mod.name)
    print(f"[assemble] {part}: decimated {tris} -> {_tri_count(obj)} tris", flush=True)


def _mirror_pair(obj) -> None:
    """Place a single-boot mesh as a mirrored left/right pair at +-BOOT_HIP_DX."""
    bmin, bmax = _bbox(obj)
    c = (bmin[0] + bmax[0]) / 2.0
    # the isolated boot's toe splays toward -X, so the UNmirrored copy goes on the
    # -X leg and the mirrored copy (toe +X) on the +X leg - otherwise pigeon-toed
    obj.location.x += -BOOT_HIP_DX - c
    dup = obj.copy()
    dup.data = obj.data.copy()
    bpy.context.scene.collection.objects.link(dup)
    # X-only mirror (Matrix.Scale would flip Y and Z too)
    dup.matrix_world = Matrix.Diagonal((-1.0, 1.0, 1.0, 1.0)) @ dup.matrix_world
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = dup
    dup.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bmin2, bmax2 = _bbox(dup)
    c2 = (bmin2[0] + bmax2[0]) / 2.0
    dup.location.x += BOOT_HIP_DX - c2
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    dup.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.join()
    # the negative scale inverted faces; recalculate consistently outward
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    print("[assemble] boots: mirrored pair placed", flush=True)


def _import_and_place(part: str, entry: dict, views: dict, targets: dict,
                      adjust: dict, scene) -> dict:
    front_sil = tuple(views["views"]["front"]["bbox"])
    right_sil = tuple(views["views"]["right"]["bbox"])
    canvas = int(views.get("canvas", CANVAS_PX))
    front_box = tuple(targets[part]["front_box_px"])
    right_box = tuple(targets[part]["right_box_px"])

    tx0, tx1, tz0, tz1 = register.canvas_to_world_front(
        front_box, front_sil, canvas, height_m=HEIGHT_M)
    ty0, ty1 = register.canvas_to_world_side(right_box, right_sil, canvas,
                                             height_m=HEIGHT_M)
    adj = tuple(float(v) for v in adjust.get(part, (0.0, 0.0, 0.0)))

    scene["_seed"] = int(entry["seed"])
    obj = _join_imported(part)
    bmin, bmax = _bbox(obj)
    placement = register.solve_placement(bmin, bmax, (tx0, tx1, tz0, tz1),
                                         (ty0, ty1), adjust_m=adj)
    obj.matrix_world = (Matrix.Translation((placement.tx, placement.ty, placement.tz))
                        @ Matrix.Scale(placement.scale, 4))
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if part == "boots":
        _mirror_pair(obj)
    _maybe_decimate(obj, part)
    bmin2, bmax2 = _bbox(obj)
    tris = _tri_count(obj)
    print(f"[assemble] {part}: seed={entry['seed']} scale={placement.scale:.4f} "
          f"t=({placement.tx:.3f},{placement.ty:.3f},{placement.tz:.3f}) tris={tris} "
          f"bbox={tuple(round(v, 3) for v in bmin2)}..{tuple(round(v, 3) for v in bmax2)}",
          flush=True)
    return {
        "seed": int(entry["seed"]),
        "glb": f"parts/{part}-s{entry['seed']}.glb",
        "placement": {
            "scale": float(placement.scale),
            "tx": float(placement.tx),
            "ty": float(placement.ty),
            "tz": float(placement.tz),
        },
        "adjust_m": list(adj),
        "tris": int(tris),
        "bbox_min": [float(v) for v in bmin2],
        "bbox_max": [float(v) for v in bmax2],
        "target_front_xz": [float(v) for v in (tx0, tx1, tz0, tz1)],
        "target_side_y": [float(ty0), float(ty1)],
        "ious": entry.get("ious", {}),
    }


# --------------------------------------------------------------------------- render rig

def _new_light(name: str, kind: str, energy: float, size: float = 2.0):
    data = bpy.data.lights.new(name, type=kind)
    data.energy = energy
    if kind == "AREA":
        data.size = size
    obj = bpy.data.objects.new(name, data)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def _setup_world_and_eevee(engine: str = "BLENDER_EEVEE"):
    scene = bpy.context.scene
    scene.render.engine = engine
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_percentage = 100
    try:
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.look = "None"
    except Exception:
        pass
    world = bpy.data.worlds.new("TracerAssemblyWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg is not None:
        bg.inputs["Color"].default_value = (0.55, 0.58, 0.62, 1.0)
        bg.inputs["Strength"].default_value = 0.55
    scene.world = world
    if engine == "BLENDER_WORKBENCH":
        shading = scene.display.shading
        shading.light = "STUDIO"
        shading.color_type = "TEXTURE"
        shading.show_shadows = False
        shading.show_cavity = False
        shading.show_object_outline = False
        try:
            scene.display.render_aa = "8"
        except Exception:
            pass


def _setup_rig():
    scene = bpy.context.scene
    rig = bpy.data.objects.new("CameraRig", None)
    scene.collection.objects.link(rig)

    cam_data = bpy.data.cameras.new("RenderCam")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("RenderCam", cam_data)
    scene.collection.objects.link(cam)
    cam.parent = rig
    scene.camera = cam

    target = bpy.data.objects.new("LightTarget", None)
    scene.collection.objects.link(target)
    target.parent = rig
    target.location = (0.0, 0.0, 0.0)

    key = _new_light("KeyLight", "AREA", 900.0, 3.0)
    fill = _new_light("FillLight", "AREA", 350.0, 4.0)
    rim = _new_light("RimLight", "AREA", 500.0, 3.0)
    for light, loc in ((key, (2.2, -2.8, 2.4)), (fill, (-2.6, -2.0, 0.9)),
                       (rim, (-0.5, 3.0, 2.6))):
        light.parent = rig
        light.location = loc
        con = light.constraints.new("TRACK_TO")
        con.target = target
        con.track_axis = "TRACK_NEGATIVE_Z"
        con.up_axis = "UP_Y"
    return rig, cam


def _render_to(path: Path):
    path.parent.mkdir(parents=True, exist_ok=True)
    bpy.context.scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def _render_all(mesh_report: dict, views: dict):
    scene = bpy.context.scene
    _setup_world_and_eevee("BLENDER_EEVEE")
    rig, cam = _setup_rig()
    el = math.radians(contract.ELEVATION_DEG)

    try:
        _render_set(mesh_report, views, rig, cam, el)
    except Exception as exc:
        print(f"[assemble] Eevee render failed ({exc}); falling back to Workbench TEXTURE",
              flush=True)
        _setup_world_and_eevee("BLENDER_WORKBENCH")
        _render_set(mesh_report, views, rig, cam, el)


def _render_set(mesh_report: dict, views: dict, rig, cam, el: float):
    scene = bpy.context.scene
    front_sil = tuple(views["views"]["front"]["bbox"])
    canvas = int(views.get("canvas", CANVAS_PX))
    sil_h = float(front_sil[3] - front_sil[1])
    px_to_m = HEIGHT_M / sil_h
    sil_cx = (front_sil[0] + front_sil[2]) / 2.0
    x_cam = (canvas / 2.0 - sil_cx) * px_to_m
    z_cam = (front_sil[3] - canvas / 2.0) * px_to_m
    ortho = canvas * px_to_m

    scene.render.resolution_x = TPOSE_RES
    scene.render.resolution_y = TPOSE_RES
    cam.data.ortho_scale = ortho
    cam.location = (0.0, -CAM_DIST, 0.0)
    cam.rotation_euler = (math.radians(90.0), 0.0, 0.0)
    tpose_paths = []
    for view, yaw in TPOSE_VIEW_YAW:
        rig.location = (x_cam, 0.0, z_cam)
        rig.rotation_euler = (0.0, 0.0, math.radians(yaw))
        out = TPOSE_DIR / f"{view}.png"
        _render_to(out)
        tpose_paths.append(out)
        print(f"[assemble] rendered T-pose {view}", flush=True)
    _compose("turnaround", "--aligned", ALIGNED_SHEET, *sum(
        (["--render", p] for p in tpose_paths), []), "--out", TURNAROUND_4VIEW)

    # 8-yaw orbit at fixed elevation
    scene.render.resolution_x = ORBIT_RES
    scene.render.resolution_y = ORBIT_RES
    cam.data.ortho_scale = ORBIT_ORTHO
    rig.location = (0.0, 0.0, TARGET_Z)
    cam.location = (0.0, -CAM_DIST * math.cos(el), CAM_DIST * math.sin(el))
    cam.rotation_euler = (math.radians(90.0) - el, 0.0, 0.0)
    orbit_paths = []
    for r, direction in enumerate(contract.ROW_ORDER):
        yaw = contract.ROW_YAW_DEG[direction]
        rig.rotation_euler = (0.0, 0.0, -math.radians(yaw))
        out = ORBIT_DIR / f"row{r}.png"
        _render_to(out)
        orbit_paths.append(out)
        print(f"[assemble] rendered orbit row{r} ({direction})", flush=True)
    _compose("strip", *sum((["--image", p] for p in orbit_paths), []), "--out", ORBIT_STRIP)


def _active_parts(parts_data: dict):
    """TRACER_PARTS minus the parts.json 'exclude' list (e.g. boots folded into body)."""
    exclude = set(parts_data.get("exclude", []))
    return tuple(p for p in contract.TRACER_PARTS if p not in exclude)


def main():
    report, views, parts_data, targets = _load_inputs()
    adjust = parts_data.get("adjust", {}) or {}
    active = _active_parts(parts_data)
    ASSEMBLY_DIR.mkdir(parents=True, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    for part in active:
        _import_and_place(part, report[part], views, targets, adjust, scene)

    try:
        bpy.ops.file.pack_all()
    except Exception as exc:
        print(f"[assemble] pack_all warning: {exc}", flush=True)

    mesh_report = {"height_m": HEIGHT_M, "parts": {}}
    for part in active:
        obj = bpy.data.objects.get(f"tracer_{part}")
        if obj is None:
            raise RuntimeError(f"assembled mesh missing: tracer_{part}")
        bmin, bmax = _bbox(obj)
        mesh_report["parts"][part] = {
            "tris": _tri_count(obj),
            "bbox_min": [float(v) for v in bmin],
            "bbox_max": [float(v) for v in bmax],
            "seed": int(report[part]["seed"]),
        }
    # merge placement details captured during import
    for part in active:
        # recompute placement record for report (already baked; recompute for the file)
        mesh_report["parts"][part]["ious"] = report[part].get("ious", {})
    _save_blend()
    full_report = _write_mesh_report(mesh_report, report, views, parts_data)
    _render_all(mesh_report, views)
    _write_review(full_report, report)
    print(f"[assemble] saved {BLEND_PATH}")
    print(f"[assemble] review: {REVIEW_DIR / 'index.html'}")


def _save_blend():
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_PATH))
    print(f"[assemble] saved {BLEND_PATH}", flush=True)


def _write_mesh_report(mesh_report, report, views, parts_data):
    # placement details were computed in _import_and_place; recompute deterministically for disk
    front_sil = tuple(views["views"]["front"]["bbox"])
    right_sil = tuple(views["views"]["right"]["bbox"])
    canvas = int(views.get("canvas", CANVAS_PX))
    targets = parts_data["targets"]
    adjust = parts_data.get("adjust", {}) or {}
    out = {"height_m": HEIGHT_M, "parts": {}}
    for part in _active_parts(parts_data):
        front_box = tuple(targets[part]["front_box_px"])
        right_box = tuple(targets[part]["right_box_px"])
        tx0, tx1, tz0, tz1 = register.canvas_to_world_front(
            front_box, front_sil, canvas, height_m=HEIGHT_M)
        ty0, ty1 = register.canvas_to_world_side(right_box, right_sil, canvas,
                                                 height_m=HEIGHT_M)
        info = mesh_report["parts"][part]
        out["parts"][part] = {
            "seed": info["seed"],
            "glb": f"parts/{part}-s{info['seed']}.glb",
            "tris": info["tris"],
            "bbox_min": info["bbox_min"],
            "bbox_max": info["bbox_max"],
            "target_front_xz": [float(v) for v in (tx0, tx1, tz0, tz1)],
            "target_side_y": [float(ty0), float(ty1)],
            "adjust_m": [float(v) for v in adjust.get(part, (0.0, 0.0, 0.0))],
            "ious": info.get("ious", {}),
        }
    MESH_REPORT_PATH.write_text(json.dumps(out, indent=2), encoding="utf-8")
    return out


def _write_review(mesh_report, report):
    lines = ["part         seed  tris   minIoU meanIoU  scale   t=(x,y,z)"]
    for part in mesh_report["parts"]:
        info = mesh_report["parts"][part]
        ious = info.get("ious") or {}
        vals = [float(ious.get(v, 0.0)) for v in ("front", "right", "back", "left")]
        mn = min(vals) if vals else 0.0
        mean = sum(vals) / len(vals) if vals else 0.0
        lines.append(f"{part:<12} {info['seed']:<5} {info['tris']:<6} {mn:.3f}  "
                     f"{mean:.3f}   target_xz={tuple(round(v, 3) for v in info['target_front_xz'])}")
    caption = (
        "Top/left: aligned 4-view turnaround beside the rendered T-pose front/right/back/left "
        "at the same orthographic framing. Below: 8-yaw orbit at elevation "
        f"{contract.ELEVATION_DEG} deg (rows s, sw, w, nw, n, ne, e, se).\n"
        "Confirm: reads as Tracer, parts registered (head on shoulders, cloak on shoulders, "
        "boots on legs), overlaps closed. Adjustments go in parts.json 'adjust' (metres) and "
        "re-run - never by hand.\n\n" + "\n".join(lines)
    )
    # orbit rows plus strip plus turnaround composite; skip the giant raw tpose renders
    images = [TURNAROUND_4VIEW, ORBIT_STRIP]
    for r in range(8):
        images.append(ORBIT_DIR / f"row{r}.png")
    review.write_review(REVIEW_DIR, "Tracer 3D prototype", [review.Section(
        key="G3",
        heading="G3 assembled T-pose",
        images=images,
        caption=caption,
        columns=3,
    )])


if __name__ == "__main__":
    main()
