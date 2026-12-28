"""Task 9: Walk + Idle actions and canonical Tracer asset export (GATE G5).

Run:
  blender --background --python tools/char3d/blender/animate.py

Opens assembly/tracer_rigged.blend, writes the Walk (12 frames, LINEAR) and Idle (frame 1)
actions on TracerRig from anim.py poses, saves the canonical
art/characters/canon3d/tracer/{tracer.blend,tracer.glb,manifest.json,tracer_tpose_4view.png},
verifies both actions survive a GLB re-import, and renders the G5 review strips to
art/characters/raw/tracer3d/anim/.
"""

import datetime
import json
import math
import shutil
import subprocess
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Vector

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import anim, contract, review, rig_spec  # noqa: E402

RAW_ROOT = REPO / "art/characters/raw/tracer3d"
ASSEMBLY_DIR = RAW_ROOT / "assembly"
BLEND_IN = ASSEMBLY_DIR / "tracer_rigged.blend"
MESH_REPORT = ASSEMBLY_DIR / "mesh_report.json"
REPORT_PATH = RAW_ROOT / "parts" / "report.json"
TURNAROUND_4VIEW = ASSEMBLY_DIR / "turnaround_4view.png"
REVIEW_DIR = RAW_ROOT / "review"
ANIM_DIR = RAW_ROOT / "anim"

CANON_DIR = REPO / "art/characters/canon3d/tracer"
CANON_BLEND = CANON_DIR / "tracer.blend"
CANON_GLB = CANON_DIR / "tracer.glb"
MANIFEST_PATH = CANON_DIR / "manifest.json"
TPOSE_COPY = CANON_DIR / "tracer_tpose_4view.png"

COMPOSE_SCRIPT = REPO / "tools/char3d/compose.py"
ANCHOR = "art/characters/sheets/comfy-tracer-fantasy-238184040549.png"
HEIGHT_M = 1.75
TARGET_Z = 0.9
CAM_DIST = 6.0
ORTHO = 2.4
EL = math.radians(contract.ELEVATION_DEG)
STRIP_RES = 256
ROW_RES = 512
VIEWS_3Q = (("front", 0.0), ("right", -90.0), ("back", 180.0), ("three_quarter", -35.0))


def _all_fcurves(action):
    if hasattr(action, "fcurves"):
        return list(action.fcurves)
    out = []
    for layer in getattr(action, "layers", []):
        for strip in layer.strips:
            for bag in getattr(strip, "channelbags", []):
                out.extend(bag.fcurves)
    return out


def _set_linear(action):
    for fc in _all_fcurves(action):
        for kp in fc.keyframe_points:
            kp.interpolation = "LINEAR"
        fc.update()


def _assign_action(arm, act):
    arm.animation_data_create()
    ad = arm.animation_data
    ad.action = act
    try:
        slots = getattr(act, "slots", None)
        if slots is not None and len(slots) > 0:
            ad.action_slot = slots[0]
    except Exception as exc:
        print(f"[anim] action_slot assign warning: {exc}", flush=True)


def _rot_local(pb, degrees_xyz):
    rx, ry, rz = (math.radians(float(v)) for v in degrees_xyz)
    R = Euler((rx, ry, rz), "XYZ").to_matrix()
    rest3 = pb.bone.matrix_local.to_3x3()
    return (rest3.inverted() @ R @ rest3).to_quaternion()


def _reset_pose(arm):
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


def _key_pose(arm, pose, frame):
    for name, deg in pose.items():
        pb = arm.pose.bones.get(name)
        if pb is None:
            raise KeyError(f"no pose bone {name}")
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = _rot_local(pb, deg)
        pb.keyframe_insert("rotation_quaternion", frame=frame)


def _cleanup_review_objects():
    for name in ("PoseCameraRig", "PoseCam", "PoseLightTarget", "PoseKey", "PoseFill", "PoseRim"):
        obj = bpy.data.objects.get(name)
        if obj is not None:
            bpy.data.objects.remove(obj, do_unlink=True)


def _build_actions(arm):
    _reset_pose(arm)
    scene = bpy.context.scene
    scene.render.fps = contract.WALK_FPS
    scene.frame_start = 1
    scene.frame_end = anim.WALK_FRAMES

    _reset_pose(arm)
    arm.animation_data_create()
    walk = bpy.data.actions.new("Walk")
    walk.use_fake_user = True
    _assign_action(arm, walk)
    hips = arm.pose.bones["Hips"]
    hips_rest3 = hips.bone.matrix_local.to_3x3()
    for f in range(1, anim.WALK_FRAMES + 1):
        phase = (f - 1) / float(anim.WALK_FRAMES)
        pose = anim.walk_pose(phase)
        _key_pose(arm, pose, f)
        offset = Vector(anim.walk_hips_offset(phase))
        hips.location = hips_rest3.inverted() @ offset
        hips.keyframe_insert("location", frame=f)
    _set_linear(walk)
    try:
        walk.use_frame_range = True
        walk.frame_start = 1
        walk.frame_end = anim.WALK_FRAMES
    except Exception:
        pass

    _reset_pose(arm)
    idle = bpy.data.actions.new("Idle")
    idle.use_fake_user = True
    _assign_action(arm, idle)
    _key_pose(arm, anim.idle_pose(), 1)
    _set_linear(idle)
    try:
        idle.use_frame_range = True
        idle.frame_start = 1
        idle.frame_end = 1
    except Exception:
        pass
    _reset_pose(arm)
    print(f"[anim] actions: Walk fcurves={len(_all_fcurves(walk))} "
          f"Idle fcurves={len(_all_fcurves(idle))}", flush=True)
    return walk, idle


def _export_canonical(arm, walk, idle):
    CANON_DIR.mkdir(parents=True, exist_ok=True)
    _assign_action(arm, idle)
    bpy.context.scene.frame_set(1)
    bpy.context.view_layer.update()
    try:
        bpy.ops.file.pack_all()
    except Exception as exc:
        print(f"[anim] pack_all warning: {exc}", flush=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(CANON_BLEND))
    print(f"[anim] saved {CANON_BLEND}", flush=True)

    # GLB export: actions mode so both fake-user actions ride along
    for obj in bpy.context.scene.objects:
        obj.select_set(False)
    bpy.ops.export_scene.gltf(
        filepath=str(CANON_GLB),
        export_format="GLB",
        export_animations=True,
        export_animation_mode="ACTIONS",
        export_apply=False,
    )
    print(f"[anim] exported {CANON_GLB}", flush=True)

    # manifest
    mesh_report = json.loads(MESH_REPORT.read_text(encoding="utf-8"))
    part_report = json.loads(REPORT_PATH.read_text(encoding="utf-8"))
    parts_manifest = {}
    for part in mesh_report["parts"]:
        mr = mesh_report["parts"][part]
        pr = part_report.get(part, {})
        parts_manifest[part] = {
            "seed": mr.get("seed", pr.get("seed")),
            "ious": pr.get("ious", mr.get("ious", {})),
            "tris": mr.get("tris", pr.get("tris")),
            "placement": mr.get("placement", {}),
        }
    manifest = {
        "anchor": ANCHOR,
        "parts": parts_manifest,
        "actions": ["Walk", "Idle"],
        "frames": anim.WALK_FRAMES,
        "fps": contract.WALK_FPS,
        "height_m": HEIGHT_M,
        "bone_count": len(rig_spec.BONES),
        "date": datetime.date.today().isoformat(),
    }
    MANIFEST_PATH.write_text(json.dumps(manifest, indent=2), encoding="utf-8")
    print(f"[anim] wrote {MANIFEST_PATH}", flush=True)

    if TURNAROUND_4VIEW.exists():
        shutil.copyfile(TURNAROUND_4VIEW, TPOSE_COPY)
        print(f"[anim] copied {TPOSE_COPY}", flush=True)
    else:
        print(f"[anim] WARNING missing {TURNAROUND_4VIEW}", flush=True)
    return manifest


def _verify_glb_actions(glb_path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(glb_path))
    names = set(bpy.data.actions.keys())
    missing = {"Walk", "Idle"} - names
    print(f"[anim] GLB re-import actions: {sorted(names)}", flush=True)
    if missing:
        raise AssertionError(f"GLB missing actions {sorted(missing)}; got {sorted(names)}")


# ------------------------------------------------------------------------------- review renders

def _system_python():
    candidates = []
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


def _compose(*args):
    cmd = [_system_python(), str(COMPOSE_SCRIPT), *[str(a) for a in args]]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=300)
    if proc.returncode != 0:
        raise RuntimeError(f"compose failed: {proc.stdout}\n{proc.stderr}")


def _new_light(name, energy, size, loc, rig, target):
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.size = size
    lo = bpy.data.objects.new(name, ld)
    bpy.context.scene.collection.objects.link(lo)
    lo.parent = rig
    lo.location = loc
    con = lo.constraints.new("TRACK_TO")
    con.target = target
    con.track_axis = "TRACK_NEGATIVE_Z"
    con.up_axis = "UP_Y"
    return lo


def _render_setup(res):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.render.resolution_x = res
    scene.render.resolution_y = res
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    try:
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.look = "None"
    except Exception:
        pass
    world = bpy.data.worlds.new("AnimReviewWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg is not None:
        bg.inputs["Color"].default_value = (0.55, 0.58, 0.62, 1.0)
        bg.inputs["Strength"].default_value = 0.55
    scene.world = world

    rig = bpy.data.objects.new("AnimCameraRig", None)
    scene.collection.objects.link(rig)
    rig.location = (0.0, 0.0, TARGET_Z)
    cam_data = bpy.data.cameras.new("AnimCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ORTHO
    cam = bpy.data.objects.new("AnimCam", cam_data)
    scene.collection.objects.link(cam)
    cam.parent = rig
    cam.location = (0.0, -CAM_DIST * math.cos(EL), CAM_DIST * math.sin(EL))
    cam.rotation_euler = (math.radians(90.0) - EL, 0.0, 0.0)
    scene.camera = cam
    target = bpy.data.objects.new("AnimLightTarget", None)
    scene.collection.objects.link(target)
    target.parent = rig
    _new_light("AnimKey", 900.0, 3.0, (2.0, -2.6, 2.2), rig, target)
    _new_light("AnimFill", 350.0, 4.0, (-2.4, -1.8, 0.8), rig, target)
    _new_light("AnimRim", 500.0, 3.0, (-0.5, 2.8, 2.4), rig, target)
    return rig, cam, target


def _render_reviews(arm, walk, idle):
    ANIM_DIR.mkdir(parents=True, exist_ok=True)
    frames_dir = ANIM_DIR / "frames"
    frames_dir.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    _reset_pose(arm)
    _assign_action(arm, walk)
    rig, cam, _target = _render_setup(STRIP_RES)
    scene.frame_start = 1
    scene.frame_end = anim.WALK_FRAMES

    grid_images = []
    for view_name, yaw in VIEWS_3Q:
        rig.rotation_euler = (0.0, 0.0, math.radians(yaw))
        for c in range(anim.WALK_FRAMES):
            scene.frame_set(c + 1)
            out = frames_dir / f"{view_name}_c{c:02d}.png"
            scene.render.filepath = str(out)
            bpy.ops.render.render(write_still=True)
            grid_images.append(out)
        print(f"[anim] rendered strip view {view_name} ({anim.WALK_FRAMES} frames)", flush=True)
    _compose("grid", *sum((["--image", p] for p in grid_images), []),
             "--columns", anim.WALK_FRAMES, "--cell", STRIP_RES,
             "--out", ANIM_DIR / "walk_strip_4view.png")

    # large s-row strip: front camera, 512 px cells
    scene.render.resolution_x = ROW_RES
    scene.render.resolution_y = ROW_RES
    rig.rotation_euler = (0.0, 0.0, 0.0)
    row_images = []
    for c in range(anim.WALK_FRAMES):
        scene.frame_set(c + 1)
        out = frames_dir / f"s_large_c{c:02d}.png"
        scene.render.filepath = str(out)
        bpy.ops.render.render(write_still=True)
        row_images.append(out)
    _compose("strip", *sum((["--image", p] for p in row_images), []),
             "--out", ANIM_DIR / "walk_row_s.png")
    print("[anim] rendered walk_row_s", flush=True)

    review.write_review(REVIEW_DIR, "Tracer 3D prototype", [review.Section(
        key="G5",
        heading="G5 walk cycle",
        images=[ANIM_DIR / "walk_strip_4view.png", ANIM_DIR / "walk_row_s.png"],
        caption=("Top: Walk cycle frames 1-12 for front, right, back and 3/4 views at 256 px. "
                 "Bottom: frames 1-12 of the s row at 512 px. Confirm: reads as a walk (no "
                 "backwards knees/arms), cloak trails naturally with lag, no limbs intersecting "
                 "the body, loop closes (frame 12 -> 1)."),
        columns=1,
    )])


def main():
    bpy.ops.wm.open_mainfile(filepath=str(BLEND_IN))
    arm = bpy.data.objects.get("TracerRig")
    if arm is None:
        raise RuntimeError("TracerRig not found in tracer_rigged.blend")
    _cleanup_review_objects()
    mesh_report = json.loads(MESH_REPORT.read_text(encoding="utf-8"))
    for part in mesh_report["parts"]:
        obj = bpy.data.objects.get(f"tracer_{part}")
        if obj is None:
            raise RuntimeError(f"missing tracer_{part} mesh")

    walk, idle = _build_actions(arm)
    _export_canonical(arm, walk, idle)
    _render_reviews(arm, walk, idle)
    _verify_glb_actions(CANON_GLB)
    print("[anim] done")


if __name__ == "__main__":
    main()
