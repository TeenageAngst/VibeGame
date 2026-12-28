"""Task 10: 8-direction sprite render from the canonical Tracer asset (GATE G6).

Run:
  blender --background --python tools/char3d/blender/render_sprites.py
  (or: python tools/char3d/run_prototype.py --stage 7-sprites)

Opens canon3d/tracer/tracer.blend, renders the 12-frame Walk and the Idle pose for all
eight ROW_ORDER directions as 512x512 RGBA cells into art/characters/raw/tracer3d/sprites/,
then (via the system Python - Blender's bundled python has no Pillow) fits/aligns/builds the
final sheets into art/_generated/clean/tracer/{tracer_iso_walk,tracer_iso_idle}.png,
validates them against the sheet contract and writes the G6 review bundle.
"""

import math
import shutil
import subprocess
import sys
from pathlib import Path

import bpy

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import contract, review  # noqa: E402

RAW_ROOT = REPO / "art/characters/raw/tracer3d"
SPRITES_DIR = RAW_ROOT / "sprites"
WALK_DIR = SPRITES_DIR / "walk"
IDLE_DIR = SPRITES_DIR / "idle"
REVIEW_DIR = RAW_ROOT / "review"

CANON_BLEND = REPO / "art/characters/canon3d/tracer/tracer.blend"
FINAL_DIR = REPO / "art/_generated/clean/tracer"
FINAL_WALK = FINAL_DIR / "tracer_iso_walk.png"
FINAL_IDLE = FINAL_DIR / "tracer_iso_idle.png"

BUILD_SCRIPT = REPO / "tools/char3d/build_sheets.py"
COMPOSE_SCRIPT = REPO / "tools/char3d/compose.py"

TARGET_Z = 0.9
CAM_DIST = 6.0
ORTHO = 2.4
EL = math.radians(contract.ELEVATION_DEG)
RES = 512

ROW_DIRECTION = {
    "s": "walking toward the viewer",
    "sw": "down-left",
    "w": "screen-left",
    "nw": "up-left",
    "n": "away from the viewer",
    "ne": "up-right",
    "e": "screen-right",
    "se": "down-right",
}


# ---------------------------------------------------------------- action helpers

def _assign_action(arm, act):
    arm.animation_data_create()
    ad = arm.animation_data
    ad.action = act
    try:
        slots = getattr(act, "slots", None)
        if slots is not None and len(slots) > 0:
            ad.action_slot = slots[0]
    except Exception as exc:
        print(f"[sprites] action_slot assign warning: {exc}", flush=True)


# ---------------------------------------------------------------- render setup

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


def _render_setup():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.render.resolution_x = RES
    scene.render.resolution_y = RES
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    try:
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.look = "None"
    except Exception:
        pass
    world = bpy.data.worlds.new("SpriteWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg is not None:
        bg.inputs["Color"].default_value = (0.55, 0.58, 0.62, 1.0)
        bg.inputs["Strength"].default_value = 0.55
    scene.world = world

    rig = bpy.data.objects.new("CameraRig", None)
    scene.collection.objects.link(rig)
    rig.location = (0.0, 0.0, TARGET_Z)
    cam_data = bpy.data.cameras.new("SpriteCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = ORTHO
    cam = bpy.data.objects.new("SpriteCam", cam_data)
    scene.collection.objects.link(cam)
    cam.parent = rig
    cam.location = (0.0, -CAM_DIST * math.cos(EL), CAM_DIST * math.sin(EL))
    cam.rotation_euler = (math.radians(90.0) - EL, 0.0, 0.0)
    scene.camera = cam
    target = bpy.data.objects.new("SpriteLightTarget", None)
    scene.collection.objects.link(target)
    target.parent = rig
    _new_light("SpriteKey", 900.0, 3.0, (2.0, -2.6, 2.2), rig, target)
    _new_light("SpriteFill", 350.0, 4.0, (-2.4, -1.8, 0.8), rig, target)
    _new_light("SpriteRim", 500.0, 3.0, (-0.5, 2.8, 2.4), rig, target)
    return rig


def _render_cells():
    if not CANON_BLEND.exists():
        raise FileNotFoundError(f"missing canonical asset: {CANON_BLEND}")
    bpy.ops.wm.open_mainfile(filepath=str(CANON_BLEND))
    scene = bpy.context.scene
    arm = bpy.data.objects.get("TracerRig")
    if arm is None:
        raise RuntimeError("TracerRig not found in tracer.blend")
    walk = bpy.data.actions.get("Walk")
    idle = bpy.data.actions.get("Idle")
    if walk is None or idle is None:
        raise RuntimeError(f"canonical actions missing: Walk={walk is not None} Idle={idle is not None}")

    WALK_DIR.mkdir(parents=True, exist_ok=True)
    IDLE_DIR.mkdir(parents=True, exist_ok=True)
    _render_setup()
    scene.frame_start = 1
    scene.frame_end = contract.WALK_COLS

    for r, direction in enumerate(contract.ROW_ORDER):
        yaw = math.radians(contract.ROW_YAW_DEG[direction])
        arm.rotation_euler = (0.0, 0.0, yaw)
        _assign_action(arm, walk)
        for c in range(contract.WALK_COLS):
            scene.frame_set(c + 1)
            scene.render.filepath = str(WALK_DIR / f"row{r}_c{c:02d}.png")
            bpy.ops.render.render(write_still=True)
        _assign_action(arm, idle)
        scene.frame_set(1)
        scene.render.filepath = str(IDLE_DIR / f"row{r}.png")
        bpy.ops.render.render(write_still=True)
        print(f"[sprites] row {r} '{direction}' done "
              f"({contract.WALK_COLS} walk frames + idle)", flush=True)
    arm.rotation_euler = (0.0, 0.0, 0.0)


# ---------------------------------------------------------------- sheet build (system python)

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
    raise RuntimeError("no Python with Pillow found for sheet building")


def _run_python(script, *args):
    cmd = [_system_python(), str(script), *[str(a) for a in args]]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=600)
    sys.stdout.write(proc.stdout)
    if proc.returncode != 0:
        raise RuntimeError(f"{script.name} failed: {proc.stdout}\n{proc.stderr}")


def _build_sheets():
    FINAL_DIR.mkdir(parents=True, exist_ok=True)
    _run_python(BUILD_SCRIPT,
                "--walk-dir", WALK_DIR, "--idle-dir", IDLE_DIR,
                "--walk-out", FINAL_WALK, "--idle-out", FINAL_IDLE)


def _write_review():
    # labelled 8-row sample grid (one walk frame per direction) via compose.py
    samples = [WALK_DIR / f"row{r}_c03.png" for r in range(8)]
    grid_path = RAW_ROOT / "sprites" / "row_samples.png"
    _run_python(COMPOSE_SCRIPT, "grid", "--columns", "4", "--cell", RES,
                "--out", grid_path,
                *sum((["--image", p] for p in samples), []))
    legend = ", ".join(f"{d} = {ROW_DIRECTION[d]}" for d in contract.ROW_ORDER)
    review.write_review(REVIEW_DIR, "Tracer 3D prototype", [review.Section(
        key="G6",
        heading="G6 8-direction sprite sheets",
        images=[FINAL_WALK, FINAL_IDLE, grid_path],
        caption=("Walk sheet (3072x2048, 8 rows x 12 cols) and idle sheet (256x2048) rendered "
                 "from the canonical 3D model. Bottom: one sample frame per row. Rows: " + legend +
                 ". Confirm: same outfit/colours as the anchor, every row facing its label, "
                 "feet on the baseline, cloak reads across the cycle."),
        columns=1,
    )])


def main():
    _render_cells()
    _build_sheets()
    _write_review()
    print("[sprites] done", flush=True)


if __name__ == "__main__":
    main()