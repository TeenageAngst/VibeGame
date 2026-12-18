"""Decimate the two Bryce menu-statue GLBs to under 50k tris (Blender 5.3 headless).

Run:
  "C:\\Program Files\\Blender Foundation\\Blender 5.3\\blender.exe" --background --python scripts/blender_decimate_bryce.py

For each file in assets/models/bryce/:
  1. Import GLB (default importer settings).
  2. Count actual tris; compute Decimate collapse ratio to land at ~44k tris.
  3. Add + apply a Decimate (COLLAPSE) modifier on every mesh object.
  4. Re-export GLB in place (default exporter settings, same node/material structure).
  5. Verify: re-import the exported GLB and count tris, and parse the GLB
     container JSON directly; both counts must agree and be < 50,000.

Fix round 1 (2026-12-18): the first collapse pass ran WITHOUT delimiters and
produced degenerate/overlapping sheets + winding damage - in Godot 4.7.2 both
statues rendered speckled/perforated while the same files rendered clean in
Blender. Isolation testing pinned it on the decimation (the un-decimated
source renders clean in-game). Delimiters are now enabled on the collapse
pass; re-run of this script reproduces the fixed assets.
"""

import bpy
import json
import os
import struct

TARGET_TRIS = 44_000  # aim mid-band so both files land ~40-48k
FILES = ["doryphoros.glb", "zeus_artemision.glb"]


def project_root():
    script_dir = os.path.dirname(os.path.abspath(__file__))
    return os.path.dirname(script_dir)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def scene_tri_count():
    depsgraph = bpy.context.evaluated_depsgraph_get()
    tris = 0
    verts = 0
    for obj in mesh_objects():
        me = obj.evaluated_get(depsgraph).to_mesh()
        me.calc_loop_triangles()
        tris += len(me.loop_triangles)
        verts += len(me.vertices)
        obj.evaluated_get(depsgraph).to_mesh_clear()
    return tris, verts


def glb_json_tri_count(path):
    """Count triangles by parsing the GLB container (JSON chunk) directly."""
    with open(path, "rb") as f:
        magic, _version, _length = struct.unpack("<III", f.read(12))
        if magic != 0x46546C67:  # 'glTF'
            raise ValueError(f"{path}: not a GLB file")
        chunk_len, chunk_type = struct.unpack("<II", f.read(8))
        if chunk_type != 0x4E4F534A:  # 'JSON'
            raise ValueError(f"{path}: first chunk is not JSON")
        doc = json.loads(f.read(chunk_len).decode("utf-8"))
    total = 0
    for mesh in doc.get("meshes", []):
        for prim in mesh.get("primitives", []):
            if prim.get("mode", 4) != 4:  # 4 = TRIANGLES
                continue
            if "indices" in prim:
                total += doc["accessors"][prim["indices"]]["count"] // 3
            else:
                pos = prim["attributes"]["POSITION"]
                total += doc["accessors"][pos]["count"] // 3
    return total


def decimate_and_export(name):
    path = os.path.join(project_root(), "assets", "models", "bryce", name)

    clear_scene()
    bpy.ops.import_scene.gltf(filepath=path)

    before_tris, before_verts = scene_tri_count()
    ratio = min(1.0, TARGET_TRIS / before_tris) if before_tris else 1.0
    print(f"[{name}] imported: {before_tris:,} tris / {before_verts:,} verts "
          f"-> collapse ratio {ratio:.6f} (target ~{TARGET_TRIS:,})")

    for obj in mesh_objects():
        mod = obj.modifiers.new(name="DecimateBryce", type='DECIMATE')
        mod.decimate_type = 'COLLAPSE'
        mod.ratio = ratio
        # Fix round 1: delimiters keep collapse from merging across normal/
        # sharp/uv/material/seam boundaries - without them the collapse
        # produced degenerate/overlapping sheets and winding damage that
        # rendered as speckle in Godot (see CREDITS.md).
        valid = {e.identifier for e in mod.bl_rna.properties['delimit'].enum_items}
        mod.delimit = valid & {'NORMAL', 'SHARP', 'UV', 'MATERIAL', 'SEAM'}
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)
        bpy.ops.object.modifier_apply(modifier=mod.name)

    after_tris, after_verts = scene_tri_count()
    print(f"[{name}] after decimate (in memory): {after_tris:,} tris / {after_verts:,} verts")

    bpy.ops.export_scene.gltf(filepath=path, export_format='GLB')

    # Verification 1: re-import the re-exported file and count tris via bpy.
    clear_scene()
    bpy.ops.import_scene.gltf(filepath=path)
    reimported_tris, reimported_verts = scene_tri_count()

    # Verification 2: parse the GLB container directly.
    parsed_tris = glb_json_tri_count(path)

    size = os.path.getsize(path)
    ok = (reimported_tris == parsed_tris) and parsed_tris < 50_000
    print(f"[{name}] VERIFIED  re-import: {reimported_tris:,} tris / {reimported_verts:,} verts "
          f"| GLB parse: {parsed_tris:,} tris | file: {size:,} bytes | "
          f"{'OK (<50k, counts agree)' if ok else 'FAIL (mismatch or >=50k)'}")
    if not ok:
        raise SystemExit(f"[{name}] verification failed")
    return before_tris, reimported_tris


def main():
    results = {}
    for name in FILES:
        results[name] = decimate_and_export(name)
    print("DONE: both files decimated, re-exported in place, and verified.")
    for name, (before, after) in results.items():
        print(f"  {name}: {before:,} -> {after:,} tris")


main()
