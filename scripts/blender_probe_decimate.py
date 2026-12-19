# Wave-B fix round 1 probe (2): the reviewer's point - every prior isolation
# config operated on the DECIMATED assets, so the decimation axis was never
# tested. Import each source STL (kept by the acquisition agent in
# %TEMP%\opencode\smk_stl\) and export four GLB variants per model:
#   full         - NO decimation (pre-decimation asset reconstruction)
#   dissolve     - Decimate DISSOLVE (angle-based; Blender 5.3 has no PLANAR
#                  mode - enum is COLLAPSE/UNSUBDIV/DISSOLVE - dissolve is
#                  the different-topology-path substitute)
#   collapse3    - Decimate COLLAPSE at ratio 0.3 (gentler than shipped)
#   collapsedel - Decimate COLLAPSE at the SHIPPED ratio with delimiters
#                  enabled (the reviewer's "Delimiters enabled" path) - a
#                  shippable candidate if it renders clean
# Orientation is auto-matched against the shipped GLBs' per-axis sizes
# (tolerance 2.0: the shipped meshes are decimated, so extreme scan verts may
# have been trimmed). Outputs: assets/models/bryce/_probe/<variant>_<key>.glb
import bpy, math, os

ROOT = r"C:\Users\wooho\.local\share\opencode\worktree\ca98fb\bryce-mode"
STL_DIR = os.path.join(os.environ["TEMP"], "opencode", "smk_stl")
OUT_DIR = os.path.join(ROOT, "assets", "models", "bryce", "_probe")
os.makedirs(OUT_DIR, exist_ok=True)

SHIPPED = {
    "dory": ((46.072, 46.246, 129.938), 0.159895),
    "zeus": ((128.716, 29.146, 121.662), 0.210030),
}
MODELS = [("dory", "doryphoros_kas11.stl"), ("zeus", "zeus_kas2100.stl")]

ROT_CANDIDATES = [
    (0, 0, 0),
    (90, 0, 0), (-90, 0, 0),
    (0, 0, 90), (0, 0, -90),
    (90, 0, 90), (-90, 0, 90), (90, 0, -90), (-90, 0, -90),
    (0, 90, 0), (0, -90, 0),
]


def dims(obj):
    return tuple(round(v, 2) for v in obj.dimensions)


def match_orient(obj, want):
    for rot in ROT_CANDIDATES:
        obj.rotation_euler = tuple(math.radians(a) for a in rot)
        bpy.context.view_layer.update()
        d = dims(obj)
        if all(abs(a - b) < 2.0 for a, b in zip(d, want)):
            bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
            return rot, d
    return None, dims(obj)


def tri_count(obj):
    me = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    me.calc_loop_triangles()
    n = len(me.loop_triangles)
    obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh_clear()
    return n


for key, stl in MODELS:
    want_dims, shipped_ratio = SHIPPED[key]
    path = os.path.join(STL_DIR, stl)

    def fresh_import():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        try:
            bpy.ops.wm.stl_import(filepath=path)
        except AttributeError:
            bpy.ops.import_mesh.stl(filepath=path)
        o = [x for x in bpy.context.scene.objects if x.type == "MESH"][0]
        bpy.context.view_layer.objects.active = o
        o.select_set(True)
        r, d = match_orient(o, want_dims)
        return o, r, d

    obj, rot, d = fresh_import()
    orig = tri_count(obj)
    print(f"[probe] {key}: imported {stl} tris={orig} dims={d} orient={rot}")
    if rot is None:
        print(f"[probe] {key}: ORIENTATION UNMATCHED - proceeding as imported")

    def export(variant, o):
        p = os.path.join(OUT_DIR, f"{variant}_{key}.glb")
        bpy.ops.export_scene.gltf(filepath=p, export_format='GLB')
        print(f"[probe] {key}: {variant} tris={tri_count(o)} -> {p}")

    export("full", obj)

    obj, _, _ = fresh_import()
    mod = obj.modifiers.new(name="Dis", type='DECIMATE')
    mod.decimate_type = 'DISSOLVE'
    mod.angle_limit = math.radians(5.0)
    bpy.ops.object.modifier_apply(modifier=mod.name)
    export("dissolve", obj)

    obj, _, _ = fresh_import()
    mod = obj.modifiers.new(name="C3", type='DECIMATE')
    mod.decimate_type = 'COLLAPSE'
    mod.ratio = 0.30
    bpy.ops.object.modifier_apply(modifier=mod.name)
    export("collapse3", obj)

    obj, _, _ = fresh_import()
    mod = obj.modifiers.new(name="Cdel", type='DECIMATE')
    mod.decimate_type = 'COLLAPSE'
    mod.ratio = shipped_ratio
    print(f"[probe] {key}: delimit enum items: "
          f"{[e.identifier for e in mod.bl_rna.properties['delimit'].enum_items]}")
    valid = {e.identifier for e in mod.bl_rna.properties['delimit'].enum_items}
    pick = valid & {'NORMAL', 'SHARP', 'UV', 'MATERIAL', 'SEAM'}
    print(f"[probe] {key}: delimit set to {pick}")
    mod.delimit = pick
    bpy.ops.object.modifier_apply(modifier=mod.name)
    export("collapsedel", obj)

print("[probe] done")
