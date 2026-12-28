"""Task 8: template humanoid rig with scripted weights and pose test (GATE G4).

Run:
  blender --background --python tools/char3d/blender/rig.py

Opens assembly/tracer_assembly.blend, builds the 26-bone TracerRig from rig_spec.fit_bones(1.75),
assigns vertex weights per part rule (head rigid, boots/gear per mesh island, body inverse-
distance^4 to deform bone segments top-2, cloak arc-length hat basis over the cloak chain),
parents every part mesh to the rig, asserts weight coverage/normalisation, renders the pose test
to assembly/pose_test/{front,three_quarter}.png, resets the pose and saves
assembly/tracer_rigged.blend.
"""

import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Euler, Matrix, Vector

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d import contract, review, rig_spec  # noqa: E402

RAW_ROOT = REPO / "art/characters/raw/tracer3d"
ASSEMBLY_DIR = RAW_ROOT / "assembly"
BLEND_IN = ASSEMBLY_DIR / "tracer_assembly.blend"
BLEND_OUT = ASSEMBLY_DIR / "tracer_rigged.blend"
POSE_DIR = ASSEMBLY_DIR / "pose_test"
REVIEW_DIR = RAW_ROOT / "review"

HEIGHT_M = 1.75
POSE_RES = 512
POSE_ORTHO = 2.4
CAM_DIST = 6.0
TARGET_Z = 0.9

# Deform bones for the body (Root and the cloak chain are not body deformers).
BODY_BONES = (
    "Hips", "Spine", "Chest", "Neck", "Head",
    "Shoulder.L", "Shoulder.R", "UpperArm.L", "UpperArm.R",
    "LowerArm.L", "LowerArm.R", "Hand.L", "Hand.R",
    "UpperLeg.L", "UpperLeg.R", "LowerLeg.L", "LowerLeg.R",
    "Foot.L", "Foot.R", "Toe.L", "Toe.R",
)
CLOAK_BONES = ("Cloak.Root", "Cloak.01", "Cloak.02", "Cloak.03")


# ------------------------------------------------------------------------------- weights

def _point_segment_distance(p: Vector, a: Vector, b: Vector) -> float:
    ab = b - a
    denom = ab.length_squared
    if denom <= 1e-20:
        return (p - a).length
    t = max(0.0, min(1.0, (p - a).dot(ab) / denom))
    return (p - (a + ab * t)).length


def body_weights(mesh, bones, height_m):
    """Inverse-distance^4 to deform bone segments, top 2 bones, normalised (per vertex)."""
    segs = []
    for name in BODY_BONES:
        head, tail = bones[name]
        segs.append((name, Vector(head), Vector(tail)))
    out = []
    for v in mesh.vertices:
        p = Vector(v.co)
        scored = []
        for name, a, b in segs:
            d = _point_segment_distance(p, a, b)
            scored.append((1.0 / (d ** 4 + 1e-8), name))
        scored.sort(reverse=True)
        top = scored[:2]
        total = sum(w for w, _ in top)
        out.append({name: w / total for w, name in top})
    return out


def _cloak_chain_points(height_m):
    H = float(height_m)
    pts = getattr(rig_spec, "_CLOAK_PTS", None)
    if pts is None:
        b = rig_spec.fit_bones(H)
        pts = [b[n][0] for n in CLOAK_BONES] + [b[CLOAK_BONES[-1]][1]]
    return [Vector((x * H, y * H, z * H)) for x, y, z in pts]


def cloak_weights(mesh, height_m):
    """Arc-length parameter along the cloak chain, hat basis over the 4 segment midpoints."""
    chain = _cloak_chain_points(height_m)
    seg_lens = [(chain[i + 1] - chain[i]).length for i in range(len(chain) - 1)]
    total = sum(seg_lens) or 1.0
    cum = [0.0]
    for L in seg_lens:
        cum.append(cum[-1] + L)
    centres = [(cum[i] + seg_lens[i] * 0.5) / total for i in range(len(seg_lens))]
    n = 4
    out = []
    for v in mesh.vertices:
        p = Vector(v.co)
        best_d = None
        best_t = 0.0
        for i in range(len(chain) - 1):
            a, b = chain[i], chain[i + 1]
            ab = b - a
            denom = ab.length_squared
            if denom <= 1e-20:
                t = 0.0
                q = a
            else:
                t = max(0.0, min(1.0, (p - a).dot(ab) / denom))
                q = a + ab * t
            d = (p - q).length
            if best_d is None or d < best_d:
                best_d = d
                best_t = (cum[i] + t * seg_lens[i]) / total
        # hat basis over the 4 segment centre parameters (partition of unity)
        w = {}
        if best_t <= centres[0]:
            w[CLOAK_BONES[0]] = 1.0
        elif best_t >= centres[-1]:
            w[CLOAK_BONES[-1]] = 1.0
        else:
            for i in range(n - 1):
                if centres[i] <= best_t <= centres[i + 1]:
                    span = centres[i + 1] - centres[i]
                    u = (best_t - centres[i]) / span if span > 0 else 0.0
                    w[CLOAK_BONES[i]] = 1.0 - u
                    w[CLOAK_BONES[i + 1]] = u
                    break
        if not w:
            w[CLOAK_BONES[-1]] = 1.0
        out.append(w)
    return out


def _mesh_islands(mesh):
    """Connected vertex components over mesh edges (union-find)."""
    n = len(mesh.vertices)
    parent = list(range(n))

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    def union(a, b):
        ra, rb = find(a), find(b)
        if ra != rb:
            parent[rb] = ra

    for e in mesh.edges:
        a, b = e.vertices[0], e.vertices[1]
        union(a, b)
    groups = {}
    for i in range(n):
        groups.setdefault(find(i), []).append(i)
    return list(groups.values())


def _island_centroid(mesh, indices):
    cx = cy = cz = 0.0
    for i in indices:
        co = mesh.vertices[i].co
        cx += co.x
        cy += co.y
        cz += co.z
    k = float(len(indices)) or 1.0
    return cx / k, cy / k, cz / k


def rigid_assign(mesh, part, height_m):
    """Per-island rigid bone assignment for boots and gear -> {bone: [vertex indices]}."""
    H = float(height_m)
    assign = {}
    for island in _mesh_islands(mesh):
        cx, cy, cz = _island_centroid(mesh, island)
        if part == "boots":
            bone = "Foot.L" if cx > 0.0 else "Foot.R"
        elif part == "gear":
            if cz > 0.70 * H and abs(cx) > 0.30 * H:
                bone = "LowerArm.L" if cx > 0.0 else "LowerArm.R"
            elif cz > 0.60 * H:
                bone = "Spine"
            else:
                bone = "Hips"
        else:
            raise ValueError(f"rigid_assign: unsupported part {part}")
        assign.setdefault(bone, []).extend(island)
    return assign


# ------------------------------------------------------------------------------- armature

def _build_armature(bones):
    arm_data = bpy.data.armatures.new("TracerRig")
    arm = bpy.data.objects.new("TracerRig", arm_data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for name, parent in rig_spec.BONES:
        eb = arm_data.edit_bones.new(name)
        head, tail = bones[name]
        eb.head = Vector(head)
        eb.tail = Vector(tail)
    for name, parent in rig_spec.BONES:
        if parent:
            arm_data.edit_bones[name].parent = arm_data.edit_bones[parent]
            arm_data.edit_bones[name].use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def _weights_for_part(obj, part, bones, H):
    mesh = obj.data
    n = len(mesh.vertices)
    if part == "head":
        return [{"Head": 1.0} for _ in range(n)]
    if part in ("boots", "gear"):
        assign = rigid_assign(mesh, part, H)
        per = [None] * n
        for bone, idxs in assign.items():
            for i in idxs:
                per[i] = {bone: 1.0}
        if any(w is None for w in per):
            raise RuntimeError(f"{part}: rigid assignment missed vertices")
        return per
    if part == "body":
        return body_weights(mesh, bones, H)
    if part == "cloak":
        return cloak_weights(mesh, H)
    raise ValueError(f"unknown part {part}")


def _apply_weights(obj, weights):
    obj.vertex_groups.clear()
    mesh = obj.data
    groups = {}
    for i, w in enumerate(weights):
        total = sum(w.values())
        if abs(total - 1.0) > 1e-4:
            raise AssertionError(f"{obj.name} vertex {i}: weight sum {total}")
        for bone, val in w.items():
            if val <= 0.0:
                continue
            vg = groups.get(bone)
            if vg is None:
                vg = obj.vertex_groups.new(name=bone)
                groups[bone] = vg
            vg.add([i], float(val), "REPLACE")


def _check_weights(obj, bones, bone_names):
    mesh = obj.data
    gnames = {g.index: g.name for g in obj.vertex_groups}
    for gname in gnames.values():
        if gname not in bone_names:
            raise AssertionError(f"{obj.name}: vertex group {gname} is not a bone")
    for v in mesh.vertices:
        vals = [g.weight for g in v.groups if g.weight > 0.0]
        if not vals:
            raise AssertionError(f"{obj.name} vertex {v.index}: no weights")
        if abs(sum(vals) - 1.0) > 1e-4:
            raise AssertionError(
                f"{obj.name} vertex {v.index}: weight sum {sum(vals):.6f} != 1")
    return True


def _bind(arm, obj):
    mod = obj.modifiers.new(name="Armature", type="ARMATURE")
    mod.object = arm
    mod.use_vertex_groups = True
    world = obj.matrix_world.copy()
    obj.parent = arm
    obj.matrix_parent_inverse = arm.matrix_world.inverted()
    obj.matrix_world = world


# ------------------------------------------------------------------------------- posing

def armature_space_rotation(pb, degrees_xyz):
    """Convert armature-space Euler XYZ degrees into the pose bone's local quaternion."""
    rx, ry, rz = (math.radians(float(v)) for v in degrees_xyz)
    R = Euler((rx, ry, rz), "XYZ").to_matrix()
    rest3 = pb.bone.matrix_local.to_3x3()
    q = (rest3.inverted() @ R @ rest3).to_quaternion()
    pb.rotation_mode = "QUATERNION"
    pb.rotation_quaternion = q


def _apply_pose(arm, pose):
    for name, deg in pose.items():
        pb = arm.pose.bones.get(name)
        if pb is None:
            raise KeyError(f"no pose bone {name}")
        armature_space_rotation(pb, deg)


def _reset_pose(arm):
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.location = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)


# ------------------------------------------------------------------------------- renders

def _setup_render():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.render.resolution_x = POSE_RES
    scene.render.resolution_y = POSE_RES
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    try:
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.look = "None"
    except Exception:
        pass
    world = bpy.data.worlds.new("RigPoseWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg is not None:
        bg.inputs["Color"].default_value = (0.55, 0.58, 0.62, 1.0)
        bg.inputs["Strength"].default_value = 0.55
    scene.world = world

    rig = bpy.data.objects.new("PoseCameraRig", None)
    scene.collection.objects.link(rig)
    rig.location = (0.0, 0.0, TARGET_Z)
    cam_data = bpy.data.cameras.new("PoseCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = POSE_ORTHO
    cam = bpy.data.objects.new("PoseCam", cam_data)
    scene.collection.objects.link(cam)
    cam.parent = rig
    cam.location = (0.0, -CAM_DIST, 0.0)
    cam.rotation_euler = (math.radians(90.0), 0.0, 0.0)
    scene.camera = cam
    target = bpy.data.objects.new("PoseLightTarget", None)
    scene.collection.objects.link(target)
    target.parent = rig
    for name, kind, energy, size, loc in (
        ("PoseKey", "AREA", 900.0, 3.0, (2.2, -2.8, 2.4)),
        ("PoseFill", "AREA", 350.0, 4.0, (-2.6, -2.0, 0.9)),
        ("PoseRim", "AREA", 500.0, 3.0, (-0.5, 3.0, 2.6)),
    ):
        ld = bpy.data.lights.new(name, type=kind)
        ld.energy = energy
        if kind == "AREA":
            ld.size = size
        lo = bpy.data.objects.new(name, ld)
        scene.collection.objects.link(lo)
        lo.parent = rig
        lo.location = loc
        con = lo.constraints.new("TRACK_TO")
        con.target = target
        con.track_axis = "TRACK_NEGATIVE_Z"
        con.up_axis = "UP_Y"
    return rig, cam


def _render_pose_tests():
    rig, cam = _setup_render()
    scene = bpy.context.scene
    renders = []
    for name, yaw in (("front", 0.0), ("three_quarter", 35.0)):
        rig.rotation_euler = (0.0, 0.0, math.radians(yaw))
        out = POSE_DIR / f"{name}.png"
        scene.render.filepath = str(out)
        bpy.ops.render.render(write_still=True)
        renders.append(out)
        print(f"[rig] rendered pose_test {name}", flush=True)
    return renders


def main():
    bpy.ops.wm.open_mainfile(filepath=str(BLEND_IN))
    bones = rig_spec.fit_bones(HEIGHT_M)
    bone_names = set(rig_spec.BONE_NAMES)
    arm = _build_armature(bones)

    for part in contract.TRACER_PARTS:
        obj = bpy.data.objects.get(f"tracer_{part}")
        if obj is None:
            print(f"[rig] skipping missing part mesh: tracer_{part}", flush=True)
            continue
        weights = _weights_for_part(obj, part, bones, HEIGHT_M)
        _apply_weights(obj, weights)
        _check_weights(obj, bones, bone_names)
        _bind(arm, obj)
        print(f"[rig] weighted {part}: {len(obj.data.vertices)} verts, "
              f"{len(obj.vertex_groups)} groups", flush=True)

    # pose test: arms lowered 70 deg, left leg forward 30, right knee bent 40,
    # chest twist 15, cloak sway 20
    pose = {
        "UpperArm.L": (0.0, 70.0, 0.0),
        "UpperArm.R": (0.0, -70.0, 0.0),
        "UpperLeg.L": (-30.0, 0.0, 0.0),
        "LowerLeg.R": (40.0, 0.0, 0.0),
        "Chest": (0.0, 0.0, 15.0),
        "Cloak.Root": (20.0, 0.0, 0.0),
        "Cloak.01": (10.0, 0.0, 0.0),
        "Cloak.02": (8.0, 0.0, 0.0),
        "Cloak.03": (6.0, 0.0, 0.0),
    }
    POSE_DIR.mkdir(parents=True, exist_ok=True)
    _apply_pose(arm, pose)
    bpy.context.view_layer.update()
    renders = _render_pose_tests()
    _reset_pose(arm)
    bpy.context.view_layer.update()

    try:
        bpy.ops.file.pack_all()
    except Exception as exc:
        print(f"[rig] pack_all warning: {exc}", flush=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_OUT))
    print(f"[rig] saved {BLEND_OUT}")

    review.write_review(REVIEW_DIR, "Tracer 3D prototype", [review.Section(
        key="G4",
        heading="G4 rig pose test",
        images=renders,
        caption=("Pose test: UpperArm.L/R lowered 70 deg, UpperLeg.L forward 30 deg, "
                 "LowerLeg.R bent 40 deg, Chest twisted 15 deg, cloak chain swayed 20 deg. "
                 "Confirm: no tearing at shoulders/hips/neck, cloak bends smoothly, "
                 "does not collapse or clip the legs."),
        columns=2,
    )])


if __name__ == "__main__":
    main()
