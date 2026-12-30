#!/usr/bin/env python3
"""Stage 3 (Blender 5.3): Canonical 26-bone rigging + semantic weight cleanup + 8-pose bend audit.

Fits VibeGame's canonical 26-bone skeleton (`tools/char3d/rig_spec.py`) to a Stage-2
retopologized character mesh (auto-detecting A-pose vs T-pose arm pitch and neck height),
binds with Blender heat weights + geodesic fallback + rigid-head & cloak-isolation rules,
normalizes to max 4 bone influences/vertex (Godot 4 GPU contract), and automatically runs
an 8-pose deformation stress test measuring edge stretch and rendering a QA contact sheet.

Usage:
  blender --background --python tools/char3d/studio/rig_and_audit.py -- \\
      --input art/characters/raw/tracer_studio/stage2_retopo/tracer_retopo.blend \\
      --out-dir art/characters/raw/tracer_studio/stage3_rig \\
      --character tracer
"""

from __future__ import annotations

import argparse
import json
import math
import shutil
import subprocess
import sys
import time
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import bpy
from mathutils import Euler, Vector

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import rig_spec  # noqa: E402
from tools.char3d.studio import rendering  # noqa: E402

BODY_DEFORM_BONES = (
    "Hips", "Spine", "Chest", "Neck", "Head",
    "Shoulder.L", "Shoulder.R", "UpperArm.L", "UpperArm.R",
    "LowerArm.L", "LowerArm.R", "Hand.L", "Hand.R",
    "UpperLeg.L", "UpperLeg.R", "LowerLeg.L", "LowerLeg.R",
    "Foot.L", "Foot.R", "Toe.L", "Toe.R",
)
CLOAK_BONES = ("Cloak.Root", "Cloak.01", "Cloak.02", "Cloak.03")

# 8-pose stress suite: bone name -> (rx, ry, rz) local Euler degrees in armature rest space
STRESS_POSES: List[Tuple[str, str, Dict[str, Tuple[float, float, float]]]] = [
    ("01_rest", "REST POSE", {}),
    (
        "02_arms_up",
        "ARMS UP +65",
        {
            "Shoulder.L": (0, 12, 0),
            "Shoulder.R": (0, -12, 0),
            "UpperArm.L": (0, 58, 0),
            "UpperArm.R": (0, -58, 0),
            "LowerArm.L": (0, 15, -20),
            "LowerArm.R": (0, -15, 20),
        },
    ),
    (
        "03_elbows",
        "ELBOWS 105",
        {
            "UpperArm.L": (15, 0, -25),
            "UpperArm.R": (15, 0, 25),
            "LowerArm.L": (0, 0, -105),
            "LowerArm.R": (0, 0, 105),
            "Hand.L": (0, 20, 0),
            "Hand.R": (0, -20, 0),
        },
    ),
    (
        "04_squat",
        "SQUAT 85",
        {
            "Spine": (18, 0, 0),
            "UpperLeg.L": (-70, 0, -8),
            "UpperLeg.R": (-70, 0, 8),
            "LowerLeg.L": (85, 0, 0),
            "LowerLeg.R": (85, 0, 0),
            "Foot.L": (-15, 0, 0),
            "Foot.R": (-15, 0, 0),
        },
    ),
    (
        "05_walk_l",
        "WALK STRIDE L",
        {
            "Hips": (0, 0, 8),
            "Chest": (0, 0, -10),
            "UpperLeg.L": (-34, 0, 0),
            "LowerLeg.L": (18, 0, 0),
            "UpperLeg.R": (26, 0, 0),
            "LowerLeg.R": (32, 0, 0),
            "UpperArm.L": (24, 0, 0),
            "LowerArm.L": (-25, 0, 0),
            "UpperArm.R": (-28, 0, 0),
            "LowerArm.R": (-35, 0, 0),
            "Cloak.01": (14, 0, 0),
            "Cloak.02": (12, 0, 0),
        },
    ),
    (
        "06_walk_r",
        "WALK STRIDE R",
        {
            "Hips": (0, 0, -8),
            "Chest": (0, 0, 10),
            "UpperLeg.R": (-34, 0, 0),
            "LowerLeg.R": (18, 0, 0),
            "UpperLeg.L": (26, 0, 0),
            "LowerLeg.L": (32, 0, 0),
            "UpperArm.R": (24, 0, 0),
            "LowerArm.R": (-25, 0, 0),
            "UpperArm.L": (-28, 0, 0),
            "LowerArm.L": (-35, 0, 0),
            "Cloak.01": (14, 0, 0),
            "Cloak.02": (12, 0, 0),
        },
    ),
    (
        "07_head_turn",
        "HEAD +35 / -15",
        {
            "Neck": (-8, 0, 14),
            "Head": (-10, 0, 24),
        },
    ),
    (
        "08_cloak_sway",
        "CLOAK SWAY",
        {
            "Cloak.Root": (12, 0, 10),
            "Cloak.01": (18, 0, 12),
            "Cloak.02": (22, 0, 14),
            "Cloak.03": (20, 0, 12),
        },
    ),
]


def _load_mesh(input_path: Path, height_m: float) -> Tuple[List[bpy.types.Object], float]:
    """Load Stage-2 .blend or .glb, clean non-mesh helpers, and verify canonical height."""
    suf = input_path.suffix.lower()
    if suf == ".blend":
        bpy.ops.wm.open_mainfile(filepath=str(input_path))
        for obj in list(bpy.context.scene.objects):
            if obj.type != "MESH" or obj.hide_render or obj.name.startswith("HP_"):
                bpy.data.objects.remove(obj, do_unlink=True)
    elif suf in (".glb", ".gltf"):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=str(input_path))
    else:
        raise ValueError(f"Unsupported input format: {input_path}")

    bpy.context.view_layer.update()
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No visible character meshes found in {input_path}")

    # Normalize to canonical height_m with feet at Z=0 if off by >2%
    mn = Vector((1e9, 1e9, 1e9))
    mx = Vector((-1e9, -1e9, -1e9))
    for obj in meshes:
        mw = obj.matrix_world.copy()
        obj.parent = None
        obj.matrix_world = mw
        for corner in obj.bound_box:
            wc = obj.matrix_world @ Vector(corner)
            mn.x, mn.y, mn.z = min(mn.x, wc.x), min(mn.y, wc.y), min(mn.z, wc.z)
            mx.x, mx.y, mx.z = max(mx.x, wc.x), max(mx.y, wc.y), max(mx.z, wc.z)

    cur_h = max(mx.z - mn.z, 1e-5)
    if abs(cur_h - height_m) / height_m > 0.02 or abs(mn.z) > 0.01:
        s = height_m / cur_h
        cx, cy = 0.5 * (mn.x + mx.x), 0.5 * (mn.y + mx.y)
        for obj in meshes:
            obj.scale = (obj.scale.x * s, obj.scale.y * s, obj.scale.z * s)
            obj.location = ((obj.location.x - cx) * s, (obj.location.y - cy) * s, (obj.location.z - mn.z) * s)
        bpy.ops.object.select_all(action="DESELECT")
        for obj in meshes:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = meshes[0]
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        cur_h = height_m

    return meshes, float(cur_h)


def _gather_world_verts(meshes: List[bpy.types.Object]) -> List[Vector]:
    pts: List[Vector] = []
    for obj in meshes:
        mw = obj.matrix_world
        for v in obj.data.vertices:
            pts.append(mw @ v.co)
    return pts


def _fit_bones_to_mesh(meshes: List[bpy.types.Object], height_m: float) -> Tuple[Dict[str, Tuple[Tuple[float, float, float], Tuple[float, float, float]]], Dict[str, float]]:
    """Adapt canonical rig_spec bones to actual sculpted neck height and A-pose/T-pose arm axis."""
    base = rig_spec.fit_bones(height_m)
    pts = _gather_world_verts(meshes)
    H = height_m

    # 1. Measure actual neck height (narrowest X-span slice in z in [0.78*H, 0.88*H])
    best_neck_z = 0.84 * H
    best_neck_w = 1e9
    for i in range(15):
        z0 = (0.78 + 0.007 * i) * H
        z1 = z0 + 0.012 * H
        xs = [p.x for p in pts if z0 <= p.z <= z1 and abs(p.y) < 0.12 * H]
        if len(xs) >= 8:
            w = max(xs) - min(xs)
            if w < best_neck_w:
                best_neck_w = w
                best_neck_z = 0.5 * (z0 + z1)

    neck_top_z = min(best_neck_z + 0.045 * H, 0.90 * H)
    base["Chest"] = (base["Chest"][0], (0.0, 0.0, best_neck_z))
    base["Neck"] = ((0.0, 0.0, best_neck_z), (0.0, 0.0, neck_top_z))
    base["Head"] = ((0.0, 0.0, neck_top_z), (0.0, 0.0, H))

    # 2. Detect A-pose vs T-pose arm pitch by fitting shoulder -> hand points on outer arm vertices
    shoulder_z = best_neck_z - 0.03 * H
    arm_diag: Dict[str, float] = {"neck_z": round(best_neck_z, 4)}
    for side, s in (("L", 1.0), ("R", -1.0)):
        # Collect outer limb vertices (far beyond torso width)
        outer = [p for p in pts if (p.x * s) > 0.15 * H and 0.35 * H <= p.z <= 0.88 * H]
        if len(outer) >= 20:
            max_r = max(p.x * s for p in outer)
            # Hand tip = centroid of outermost 8% of X span
            hand_pts = [p for p in outer if (p.x * s) >= max_r - 0.045 * H]
            hand_tip = sum(hand_pts, Vector((0, 0, 0))) / max(len(hand_pts), 1)
            # Shoulder pivot just inward of upper arm root
            sh_x = s * min(0.115 * H, max_r * 0.32)
            sh_y = hand_tip.y * 0.35
            sh_pt = Vector((sh_x, sh_y, shoulder_z))
            arm_vec = hand_tip - sh_pt
            elbow_pt = sh_pt + arm_vec * 0.44
            wrist_pt = sh_pt + arm_vec * 0.82
            base[f"Shoulder.{side}"] = ((s * 0.03 * H, sh_y * 0.5, shoulder_z), tuple(sh_pt))
            base[f"UpperArm.{side}"] = (tuple(sh_pt), tuple(elbow_pt))
            base[f"LowerArm.{side}"] = (tuple(elbow_pt), tuple(wrist_pt))
            base[f"Hand.{side}"] = (tuple(wrist_pt), tuple(hand_tip))
            drop_deg = math.degrees(math.atan2(-(hand_tip.z - sh_pt.z), abs(hand_tip.x - sh_pt.x) + 1e-6))
            arm_diag[f"arm_drop_deg_{side}"] = round(drop_deg, 1)

    return base, arm_diag


def _build_armature(arm_name: str, bone_map: Dict[str, Tuple[Tuple[float, float, float], Tuple[float, float, float]]]) -> bpy.types.Object:
    arm_data = bpy.data.armatures.new(f"{arm_name}_Data")
    arm_obj = bpy.data.objects.new(arm_name, arm_data)
    bpy.context.scene.collection.objects.link(arm_obj)
    bpy.ops.object.select_all(action="DESELECT")
    arm_obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")

    ebones: Dict[str, bpy.types.EditBone] = {}
    for bname, parent_name in rig_spec.BONES:
        eb = arm_data.edit_bones.new(bname)
        head, tail = bone_map[bname]
        eb.head = Vector(head)
        eb.tail = Vector(tail)
        if (eb.tail - eb.head).length < 1e-4:
            eb.tail = eb.head + Vector((0.0, 0.0, 0.05))
        eb.use_deform = (bname != "Root")
        if parent_name and parent_name in ebones:
            eb.parent = ebones[parent_name]
            eb.use_connect = (eb.head - ebones[parent_name].tail).length < 1e-3
        ebones[bname] = eb

    bpy.ops.object.mode_set(mode="OBJECT")
    arm_obj.show_in_front = True
    return arm_obj


def _point_seg_dist(p: Vector, a: Vector, b: Vector) -> float:
    ab = b - a
    d2 = ab.length_squared
    if d2 <= 1e-18:
        return (p - a).length
    t = max(0.0, min(1.0, (p - a).dot(ab) / d2))
    return (p - (a + ab * t)).length


def _bind_and_refine_weights(
    arm_obj: bpy.types.Object,
    meshes: List[bpy.types.Object],
    bone_map: Dict[str, Tuple[Tuple[float, float, float], Tuple[float, float, float]]],
    height_m: float,
    enable_cloak_rule: bool = True,
) -> Dict:
    """Bind meshes with Blender heat weights + geodesic fallback + rigid-head & cloak cleanup."""
    H = height_m
    neck_z = float(bone_map["Neck"][0][2])
    neck_top_z = float(bone_map["Neck"][1][2])

    # Pre-build bone segments for fallback weighting
    deform_segs = [
        (bn, Vector(bone_map[bn][0]), Vector(bone_map[bn][1]))
        for bn in BODY_DEFORM_BONES
        if bn in bone_map
    ]
    cloak_zs = [
        (bn, 0.5 * (bone_map[bn][0][2] + bone_map[bn][1][2]))
        for bn in CLOAK_BONES
        if bn in bone_map
    ]

    heat_ok = 0
    fallback_verts = 0
    total_verts = 0

    for obj in meshes:
        obj.vertex_groups.clear()
        for mod in list(obj.modifiers):
            if mod.type == "ARMATURE":
                obj.modifiers.remove(mod)

        # Attempt Blender Automatic Heat Weights
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        arm_obj.select_set(True)
        bpy.context.view_layer.objects.active = arm_obj
        try:
            bpy.ops.object.parent_set(type="ARMATURE_AUTO")
            heat_ok += 1
        except Exception as exc:
            print(f"[rig] heat bind warning on {obj.name}: {exc} -> using parent + distance fallback", flush=True)
            bpy.ops.object.parent_set(type="ARMATURE_NAME")

        # Ensure every canonical bone vertex group exists
        vgs: Dict[str, bpy.types.VertexGroup] = {}
        for bn, _ in rig_spec.BONES:
            vg = obj.vertex_groups.get(bn) or obj.vertex_groups.new(name=bn)
            vgs[bn] = vg

        mw = obj.matrix_world
        me = obj.data
        total_verts += len(me.vertices)

        # Pass 1: Catch any unweighted vertices (heat-solve islands / floating geo)
        for v in me.vertices:
            wsum = sum(g.weight for g in v.groups)
            if wsum < 1e-4:
                fallback_verts += 1
                wp = mw @ v.co
                scored = sorted(
                    ((_point_seg_dist(wp, a, b), bn) for bn, a, b in deform_segs),
                    key=lambda x: x[0],
                )[:2]
                invs = [(1.0 / max(d, 1e-3) ** 4, bn) for d, bn in scored]
                tot = sum(w for w, _ in invs)
                for w, bn in invs:
                    vgs[bn].add([v.index], w / tot, "REPLACE")

        # Pass 2: Semantic rigid-head rule (prevents rubber-face/hair shearing!)
        for v in me.vertices:
            wp = mw @ v.co
            if wp.z >= neck_top_z and abs(wp.x) < 0.16 * H:
                for bn, vg in vgs.items():
                    if bn != "Head":
                        vg.remove([v.index])
                vgs["Head"].add([v.index], 1.0, "REPLACE")
            elif neck_z <= wp.z < neck_top_z and abs(wp.x) < 0.11 * H and wp.y < 0.06 * H:
                t = (wp.z - neck_z) / max(neck_top_z - neck_z, 1e-4)
                for bn, vg in vgs.items():
                    if bn not in ("Head", "Neck"):
                        vg.remove([v.index])
                vgs["Head"].add([v.index], t, "REPLACE")
                vgs["Neck"].add([v.index], 1.0 - t, "REPLACE")

        # Pass 3: Optional posterior cloak isolation (prevents leg/arm bones yanking back cape)
        if enable_cloak_rule and cloak_zs:
            cloak_top = bone_map["Cloak.Root"][0][2]
            cloak_bot = bone_map["Cloak.03"][1][2] - 0.04 * H
            for v in me.vertices:
                wp = mw @ v.co
                if cloak_bot <= wp.z <= cloak_top and wp.y > 0.085 * H and abs(wp.x) < 0.24 * H:
                    for bn, vg in vgs.items():
                        if bn not in CLOAK_BONES:
                            vg.remove([v.index])
                    scored = sorted(((abs(wp.z - cz), bn) for bn, cz in cloak_zs), key=lambda x: x[0])[:2]
                    invs = [(1.0 / max(d, 0.015) ** 2, bn) for d, bn in scored]
                    tot = sum(w for w, _ in invs)
                    for w, bn in invs:
                        vgs[bn].add([v.index], w / tot, "REPLACE")

        # Pass 4: Limit Total = 4 + Normalize All (Godot 4 GPU skinning contract)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
        bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)

    return {
        "total_verts": total_verts,
        "heat_bound_meshes": heat_ok,
        "fallback_verts": fallback_verts,
        "max_influences_enforced": 4,
    }


def _apply_pose(arm_obj: bpy.types.Object, pose_spec: Dict[str, Tuple[float, float, float]]) -> None:
    for pb in arm_obj.pose.bones:
        pb.rotation_mode = "XYZ"
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)
    for bname, deg_xyz in pose_spec.items():
        pb = arm_obj.pose.bones.get(bname)
        if pb is None:
            continue
        rx, ry, rz = (math.radians(float(a)) for a in deg_xyz)
        R = Euler((rx, ry, rz), "XYZ").to_matrix()
        rest3 = pb.bone.matrix_local.to_3x3()
        local_R = rest3.transposed() @ R @ rest3
        pb.rotation_euler = local_R.to_euler("XYZ")
    bpy.context.view_layer.update()


def _measure_rest_edge_lengths(meshes: List[bpy.types.Object]) -> Dict[str, List[float]]:
    deps = bpy.context.evaluated_depsgraph_get()
    rest: Dict[str, List[float]] = {}
    for obj in meshes:
        ev = obj.evaluated_get(deps)
        me = ev.to_mesh()
        verts = me.vertices
        rest[obj.name] = [(verts[e.vertices[0]].co - verts[e.vertices[1]].co).length for e in me.edges]
        ev.to_mesh_clear()
    return rest


def _audit_pose_stretch(meshes: List[bpy.types.Object], rest_edges: Dict[str, List[float]]) -> Dict:
    deps = bpy.context.evaluated_depsgraph_get()
    max_ratio = 1.0
    over_2x = 0
    total_edges = 0
    for obj in meshes:
        ev = obj.evaluated_get(deps)
        me = ev.to_mesh()
        verts = me.vertices
        ref_lens = rest_edges.get(obj.name, [])
        for idx, e in enumerate(me.edges):
            if idx >= len(ref_lens) or ref_lens[idx] < 1e-5:
                continue
            cur = (verts[e.vertices[0]].co - verts[e.vertices[1]].co).length
            ratio = cur / ref_lens[idx]
            if ratio > max_ratio:
                max_ratio = ratio
            if ratio > 2.0:
                over_2x += 1
            total_edges += 1
        ev.to_mesh_clear()
    pct_over = round(100.0 * over_2x / max(total_edges, 1), 3)
    return {
        "max_stretch": round(max_ratio, 3),
        "edges_over_2x": over_2x,
        "pct_over_2x": pct_over,
        "status": "WARN" if max_ratio > 2.6 or pct_over > 1.0 else "OK",
    }


def _run_8pose_audit(
    arm_obj: bpy.types.Object,
    meshes: List[bpy.types.Object],
    out_dir: Path,
    height_m: float,
    samples: int = 16,
) -> Tuple[Path, List[Dict]]:
    pose_dir = out_dir / "poses"
    pose_dir.mkdir(parents=True, exist_ok=True)

    _apply_pose(arm_obj, {})
    rest_edges = _measure_rest_edge_lengths(meshes)

    rig_cam, _ = rendering.setup_studio_cycles(
        res_x=448,
        res_y=512,
        samples=samples,
        transparent_bg=False,
        bg_color=(0.14, 0.16, 0.18),
        target_z=height_m * 0.50,
        ortho_scale=height_m * 1.28,
        elevation_deg=8.0,
        use_perspective=False,
        cam_dist=5.0,
    )
    rig_cam.rotation_euler = (0.0, 0.0, math.radians(-28.0))
    scene = bpy.context.scene

    records: List[Dict] = []
    for slug, label, spec in STRESS_POSES:
        _apply_pose(arm_obj, spec)
        metrics = _audit_pose_stretch(meshes, rest_edges)
        img_path = pose_dir / f"{slug}.png"
        scene.render.filepath = str(img_path)
        bpy.ops.render.render(write_still=True)
        rec = {"slug": slug, "label": label, "image": str(img_path), **metrics}
        records.append(rec)
        print(
            f"[pose-audit] {slug:14s} max_stretch={metrics['max_stretch']:.2f}x "
            f"over_2x={metrics['edges_over_2x']} ({metrics['status']})",
            flush=True,
        )

    # Reset back to Rest Pose cleanly
    _apply_pose(arm_obj, {})

    sheet = out_dir / "rig_8pose_audit.png"
    py = shutil.which("python3") or shutil.which("python") or sys.executable
    code = f"""
from PIL import Image, ImageDraw
recs = {records!r}
tw, th = 448, 512
hdr = 42
cols, rows = 4, 2
canvas = Image.new("RGB", (tw * cols, (th + hdr) * rows), (24, 26, 30))
draw = ImageDraw.Draw(canvas)
for i, r in enumerate(recs):
    cx, cy = (i % cols) * tw, (i // cols) * (th + hdr)
    col = (120, 235, 150) if r["status"] == "OK" else (255, 145, 95)
    draw.text((cx + 12, cy + 12), f"{{r['label']}}  |  max {{r['max_stretch']:.2f}}x [{{r['status']}}]", fill=col)
    im = Image.open(r["image"]).convert("RGB").resize((tw, th))
    canvas.paste(im, (cx, cy + hdr))
canvas.save({str(sheet)!r})
print("Wrote", {str(sheet)!r})
"""
    proc = subprocess.run([py, "-c", code], capture_output=True, text=True, check=True)
    sys.stdout.write(proc.stdout)
    return sheet, records


def main() -> None:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(description="Stage 3: 26-bone rigging + 8-pose bend audit")
    ap.add_argument("--input", required=True, help="Stage-2 retopo .blend or .glb")
    ap.add_argument("--out-dir", required=True, help="Output directory for rigged .blend and audit")
    ap.add_argument("--character", default="tracer")
    ap.add_argument("--height", type=float, default=1.75)
    ap.add_argument("--no-cloak-rule", action="store_true", help="Disable posterior cloak weight isolation")
    ap.add_argument("--samples", type=int, default=16, help="Cycles samples for 8-pose audit sheet")
    ap.add_argument("--export-glb", action="store_true", help="Also export rigged .glb")
    args = ap.parse_args(argv)

    t0 = time.time()
    inp = Path(args.input)
    if not inp.is_absolute():
        inp = REPO / inp
    if not inp.exists():
        raise FileNotFoundError(f"Input not found: {inp}")

    out_dir = Path(args.out_dir)
    if not out_dir.is_absolute():
        out_dir = REPO / out_dir
    out_dir.mkdir(parents=True, exist_ok=True)

    meshes, height_m = _load_mesh(inp, height_m=args.height)
    arm_name = f"{args.character.capitalize()}Rig"
    bone_map, fit_diag = _fit_bones_to_mesh(meshes, height_m)
    print(f"[rig] building {arm_name} ({len(rig_spec.BONES)} bones), fit={fit_diag}", flush=True)
    arm_obj = _build_armature(arm_name, bone_map)

    weight_diag = _bind_and_refine_weights(
        arm_obj,
        meshes,
        bone_map,
        height_m=height_m,
        enable_cloak_rule=(not args.no_cloak_rule),
    )
    print(f"[rig] weights: {weight_diag}", flush=True)

    audit_sheet, pose_records = _run_8pose_audit(
        arm_obj,
        meshes,
        out_dir=out_dir,
        height_m=height_m,
        samples=args.samples,
    )

    rendering.clear_render_rig("Studio")
    blend_out = out_dir / f"{args.character}_rigged.blend"
    try:
        bpy.ops.file.pack_all()
    except Exception:
        pass
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_out))

    glb_out: Optional[Path] = None
    if args.export_glb:
        bpy.ops.object.select_all(action="DESELECT")
        arm_obj.select_set(True)
        for m in meshes:
            m.select_set(True)
        bpy.context.view_layer.objects.active = arm_obj
        glb_out = out_dir / f"{args.character}_rigged.glb"
        bpy.ops.export_scene.gltf(
            filepath=str(glb_out),
            export_format="GLB",
            use_selection=True,
            export_skins=True,
            export_all_influences=False,
        )

    report = {
        "character": args.character,
        "armature_name": arm_name,
        "bone_count": len(rig_spec.BONES),
        "height_m": height_m,
        "fit_diag": fit_diag,
        "weight_diag": weight_diag,
        "pose_audit_sheet": str(audit_sheet),
        "poses": pose_records,
        "rigged_blend": str(blend_out),
        "rigged_glb": str(glb_out) if glb_out else None,
        "elapsed_sec": round(time.time() - t0, 1),
    }
    (out_dir / "rig_audit_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"[rig] DONE in {report['elapsed_sec']}s -> {blend_out}", flush=True)


if __name__ == "__main__":
    main()
