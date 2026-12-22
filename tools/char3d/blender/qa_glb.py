"""Blender QA probe: import a GLB, join meshes, measure tris/bbox, render 4 silhouettes.

Run:
  blender --background --python tools/char3d/blender/qa_glb.py -- --glb <file.glb> --out <dir>
Writes <out>/silhouettes/{front,right,back,left}.png (512x512 RGBA white-on-transparent)
and <out>/stats.json.
"""

import argparse
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

QA_WORLD_H = 2.0
RENDER_PX = 512
CAM_DIST = 4.0


def parse_args():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--glb", required=True)
    ap.add_argument("--out", required=True)
    return ap.parse_args(argv)


def join_meshes():
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError("no mesh objects imported")
    bpy.ops.object.select_all(action="DESELECT")
    for o in meshes:
        o.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return obj


def mesh_stats(obj):
    dg = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(dg)
    mesh = ev.to_mesh()
    mesh.calc_loop_triangles()
    tris = len(mesh.loop_triangles)
    verts = [obj.matrix_world @ v.co for v in mesh.vertices]
    xs = [v.x for v in verts]
    ys = [v.y for v in verts]
    zs = [v.z for v in verts]
    ev.to_mesh_clear()
    return tris, [min(xs), min(ys), min(zs)], [max(xs), max(ys), max(zs)]


def setup_render():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = RENDER_PX
    scene.render.resolution_y = RENDER_PX
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    try:
        scene.view_settings.view_transform = "Standard"
    except Exception:
        pass
    shading = scene.display.shading
    shading.light = "FLAT"
    shading.color_type = "SINGLE"
    shading.single_color = (1.0, 1.0, 1.0)
    shading.show_shadows = False
    shading.show_cavity = False
    shading.show_object_outline = False
    try:
        scene.display.render_aa = "OFF"
    except Exception:
        pass
    # pure white silhouette: force RGB to white on save via a compositor-free flat shading
    scene.world = bpy.data.worlds.new("QAWorld") if scene.world is None else scene.world


def add_camera():
    cam_data = bpy.data.cameras.new("QACam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = QA_WORLD_H
    cam = bpy.data.objects.new("QACam", cam_data)
    bpy.context.scene.collection.objects.link(cam)
    bpy.context.scene.camera = cam
    return cam


VIEW_ROT = {
    # camera side -> (offset direction, euler XYZ radians)
    "front": ((0, -1, 0), (math.radians(90), 0, 0)),
    "right": ((-1, 0, 0), (math.radians(90), 0, math.radians(-90))),
    "back": ((0, 1, 0), (math.radians(90), 0, math.radians(180))),
    "left": ((1, 0, 0), (math.radians(90), 0, math.radians(90))),
}


def render_views(obj, out_dir: Path, bbox_min, bbox_max):
    center = Vector(((bbox_min[0] + bbox_max[0]) / 2,
                     (bbox_min[1] + bbox_max[1]) / 2,
                     (bbox_min[2] + bbox_max[2]) / 2))
    cam = add_camera()
    sil_dir = out_dir / "silhouettes"
    sil_dir.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    for view, (direction, euler) in VIEW_ROT.items():
        cam.location = center + Vector(direction) * CAM_DIST
        cam.rotation_euler = euler
        scene.render.filepath = str(sil_dir / f"{view}.png")
        bpy.ops.render.render(write_still=True)
    return sil_dir


def main():
    args = parse_args()
    glb = Path(args.glb).resolve()
    out_dir = Path(args.out).resolve()
    out_dir.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(glb))
    obj = join_meshes()
    tris, bbox_min, bbox_max = mesh_stats(obj)
    setup_render()
    render_views(obj, out_dir, bbox_min, bbox_max)
    stats = {
        "tris": int(tris),
        "bbox_min": [float(v) for v in bbox_min],
        "bbox_max": [float(v) for v in bbox_max],
        "objects": 1,
    }
    (out_dir / "stats.json").write_text(json.dumps(stats, indent=2), encoding="utf-8")
    print("QA_GLB_STATS", json.dumps(stats))


if __name__ == "__main__":
    main()
