#!/usr/bin/env python3
"""Stage 2 (Blender 5.3): Game-ready quad retopology + UV unwrap + 2K Cycles PBR bake.

Converts a high-poly AI-generated 3D character sculpt (.glb or normalized .blend from
Local ComfyUI or Antigravity fal.ai) into a clean, animation-ready quad mesh (~14k-22k
quads) with 2K baked PBR maps (unlit Albedo, 16-bit Tangent Normal, Roughness, AO),
normalized to VibeGame's canonical villager scale (height 1.75m, feet at Z=0, facing -Y).

Usage:
  blender --background --python tools/char3d/studio/retopo_bake.py -- \\
      --input art/characters/raw/tracer_studio/comfy_bench_fullbody/s101/s101.glb \\
      --out-dir art/characters/raw/tracer_studio/stage2_retopo \\
      --character tracer --target-faces 18000 --tex-size 2048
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

import bmesh
import bpy
from mathutils import Vector

REPO = Path(__file__).resolve().parents[3]
if str(REPO) not in sys.path:
    sys.path.insert(0, str(REPO))

from tools.char3d.studio import rendering


def _configure_cycles_device(scene: bpy.types.Scene, samples: int = 16) -> str:
    """Use GPU (OPTIX/CUDA/HIP) when available on local workstation, else CPU."""
    scene.render.engine = "CYCLES"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = False
    scene.cycles.max_bounces = 4
    scene.cycles.diffuse_bounces = 2
    scene.cycles.glossy_bounces = 2

    try:
        prefs = bpy.context.preferences.addons["cycles"].preferences
        for dev_type in ("OPTIX", "CUDA", "HIP"):
            try:
                prefs.compute_device_type = dev_type
                prefs.get_devices()
                gpu_devs = [d for d in prefs.devices if d.type != "CPU"]
                if gpu_devs:
                    for d in prefs.devices:
                        d.use = (d.type != "CPU")
                    scene.cycles.device = "GPU"
                    return f"GPU ({dev_type})"
            except Exception:
                continue
    except Exception:
        pass

    scene.cycles.device = "CPU"
    return "CPU"


def _world_bbox(objs: List[bpy.types.Object]) -> Tuple[Vector, Vector]:
    bpy.context.view_layer.update()
    mn = Vector((1e9, 1e9, 1e9))
    mx = Vector((-1e9, -1e9, -1e9))
    for obj in objs:
        for corner in obj.bound_box:
            wc = obj.matrix_world @ Vector(corner)
            mn.x = min(mn.x, wc.x)
            mn.y = min(mn.y, wc.y)
            mn.z = min(mn.z, wc.z)
            mx.x = max(mx.x, wc.x)
            mx.y = max(mx.y, wc.y)
            mx.z = max(mx.z, wc.z)
    return mn, mx


def _mesh_stats(obj: bpy.types.Object) -> Dict:
    me = obj.data
    polys = len(me.polygons)
    tris = sum(1 for p in me.polygons if len(p.vertices) == 3)
    quads = sum(1 for p in me.polygons if len(p.vertices) == 4)
    ngons = polys - tris - quads
    bm = bmesh.new()
    bm.from_mesh(me)
    non_manifold = sum(1 for e in bm.edges if not e.is_manifold)
    bm.free()
    return {
        "vertices": len(me.vertices),
        "polygons": polys,
        "triangles": tris,
        "quads": quads,
        "ngons": ngons,
        "quad_pct": round(100.0 * quads / max(polys, 1), 1),
        "tri_equiv": tris + 2 * quads + 3 * ngons,
        "non_manifold_edges": non_manifold,
    }


def _load_and_normalize_hp(
    input_path: Path,
    height_m: float,
    yaw_deg: float,
) -> bpy.types.Object:
    """Import GLB or BLEND, join meshes into HP_Source, and normalize to height_m with feet at Z=0."""
    suffix = input_path.suffix.lower()
    if suffix == ".blend":
        bpy.ops.wm.open_mainfile(filepath=str(input_path))
        # Remove cameras, lights, empties we don't need
        for obj in list(bpy.context.scene.objects):
            if obj.type != "MESH":
                bpy.data.objects.remove(obj, do_unlink=True)
    elif suffix in (".glb", ".gltf"):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=str(input_path))
    elif suffix == ".obj":
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.wm.obj_import(filepath=str(input_path))
    else:
        raise ValueError(f"Unsupported input format: {input_path}")

    bpy.context.view_layer.update()
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh objects found in {input_path}")

    # Unparent meshes preserving world transforms, then apply transforms and join
    for obj in meshes:
        mw = obj.matrix_world.copy()
        obj.parent = None
        obj.matrix_world = mw

    bpy.ops.object.select_all(action="DESELECT")
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if len(meshes) > 1:
        bpy.ops.object.join()

    hp = bpy.context.view_layer.objects.active
    hp.name = "HP_Source"

    if abs(yaw_deg) > 1e-4:
        hp.rotation_euler = (0.0, 0.0, math.radians(yaw_deg))
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)

    mn, mx = _world_bbox([hp])
    span_z = max(mx.z - mn.z, 1e-5)
    scale = height_m / span_z
    cx = 0.5 * (mn.x + mx.x)
    cy = 0.5 * (mn.y + mx.y)

    hp.scale = (scale, scale, scale)
    hp.location = (-cx * scale, -cy * scale, -mn.z * scale)
    bpy.ops.object.select_all(action="DESELECT")
    hp.select_set(True)
    bpy.context.view_layer.objects.active = hp
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Ensure smooth shading on high-poly so baked tangent normals are smooth
    hp.data.polygons.foreach_set("use_smooth", [True] * len(hp.data.polygons))
    hp.data.update()
    return hp


def _build_quad_retopo(
    hp: bpy.types.Object,
    name: str,
    target_faces: int,
    height_m: float,
    voxel_div: float = 200.0,
) -> bpy.types.Object:
    """Create watertight animation-ready quad mesh projected tightly onto HP_Source."""
    bpy.ops.object.select_all(action="DESELECT")
    hp.select_set(True)
    bpy.context.view_layer.objects.active = hp
    bpy.ops.object.duplicate()
    lp = bpy.context.view_layer.objects.active
    lp.name = name
    lp.data.name = f"{name}_Mesh"
    lp.data.materials.clear()
    for uv in list(lp.data.uv_layers):
        lp.data.uv_layers.remove(uv)

    # Step 1: Watertight Voxel Remesh pre-pass so Quadriflow never chokes on non-manifold AI GLBs
    voxel_size = max(height_m / float(voxel_div), 0.003)
    print(f"[retopo] voxel pre-pass (size={voxel_size:.4f}m)...", flush=True)
    rem = lp.modifiers.new("PreVoxel", type="REMESH")
    rem.mode = "VOXEL"
    rem.voxel_size = voxel_size
    rem.adaptivity = 0.0
    rem.use_smooth_shade = True
    bpy.ops.object.modifier_apply(modifier=rem.name)

    # Guarantee clean manifold normals & no stray micro-shells before Quadriflow
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.delete_loose()
    bpy.ops.mesh.remove_doubles(threshold=0.0001)
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")

    # Step 2: Quadriflow quad remesh
    print(f"[retopo] running Quadriflow (target_faces={target_faces})...", flush=True)
    qflow_ok = False
    try:
        res = bpy.ops.object.quadriflow_remesh(
            use_mesh_symmetry=False,
            use_preserve_sharp=True,
            use_preserve_boundary=True,
            preserve_attributes=False,
            smooth_normals=True,
            mode="FACES",
            target_faces=int(target_faces),
            seed=42,
        )
        if "FINISHED" in res and len(lp.data.polygons) >= max(500, target_faces // 8):
            qflow_ok = True
    except Exception as exc:
        print(f"[retopo] Quadriflow warning: {exc}", flush=True)

    if not qflow_ok:
        print("[retopo] falling back to Decimate + Tris-to-Quads...", flush=True)
        ratio = min(1.0, (2.0 * target_faces) / max(len(lp.data.polygons), 1))
        dec = lp.modifiers.new("DecimateFallback", type="DECIMATE")
        dec.ratio = max(ratio, 0.02)
        bpy.ops.object.modifier_apply(modifier=dec.name)
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.tris_convert_to_quads()
        bpy.ops.object.mode_set(mode="OBJECT")

    # Step 3: Shrinkwrap onto HP_Source + gentle relaxation + final Shrinkwrap lock
    sw1 = lp.modifiers.new("SW_Lock1", type="SHRINKWRAP")
    sw1.target = hp
    sw1.wrap_method = "NEAREST_SURFACEPOINT"
    sw1.wrap_mode = "ON_SURFACE"
    bpy.ops.object.modifier_apply(modifier=sw1.name)

    sm = lp.modifiers.new("RelaxJoints", type="SMOOTH")
    sm.factor = 0.25
    sm.iterations = 2
    bpy.ops.object.modifier_apply(modifier=sm.name)

    sw2 = lp.modifiers.new("SW_Lock2", type="SHRINKWRAP")
    sw2.target = hp
    sw2.wrap_method = "NEAREST_SURFACEPOINT"
    sw2.wrap_mode = "ON_SURFACE"
    bpy.ops.object.modifier_apply(modifier=sw2.name)

    # Recalculate normals & enable smooth shading
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    lp.data.polygons.foreach_set("use_smooth", [True] * len(lp.data.polygons))
    lp.data.update()
    return lp


def _unwrap_uvs(lp: bpy.types.Object, island_margin: float = 0.015) -> None:
    print("[retopo] unwrapping UVs (Smart UV Project)...", flush=True)
    bpy.ops.object.select_all(action="DESELECT")
    lp.select_set(True)
    bpy.context.view_layer.objects.active = lp
    if not lp.data.uv_layers:
        lp.data.uv_layers.new(name="UVMap")
    lp.data.uv_layers.active_index = 0

    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(
        angle_limit=math.radians(66.0),
        margin_method="SCALED",
        island_margin=island_margin,
        area_weight=0.0,
        correct_aspect=True,
        scale_to_bounds=True,
    )
    bpy.ops.object.mode_set(mode="OBJECT")


def _temporarily_unmetal_hp(hp: bpy.types.Object) -> List[Tuple[bpy.types.NodeSocket, float, Optional[bpy.types.NodeSocket]]]:
    """Clamp HP Metallic to 0 during DIFFUSE color bake so metallic trim doesn't bake black."""
    saved: List[Tuple[bpy.types.NodeSocket, float, Optional[bpy.types.NodeSocket]]] = []
    for mat in hp.data.materials:
        if not mat or not mat.use_nodes or not mat.node_tree:
            continue
        nt = mat.node_tree
        for node in nt.nodes:
            if node.type == "BSDF_PRINCIPLED" and "Metallic" in node.inputs:
                inp = node.inputs["Metallic"]
                linked_from = None
                if inp.is_linked:
                    linked_from = inp.links[0].from_socket
                    nt.links.remove(inp.links[0])
                saved.append((inp, float(inp.default_value), linked_from))
                inp.default_value = 0.0
    return saved


def _restore_hp_metallic(
    hp: bpy.types.Object,
    saved: List[Tuple[bpy.types.NodeSocket, float, Optional[bpy.types.NodeSocket]]],
) -> None:
    mat_trees = {m.node_tree for m in hp.data.materials if m and m.use_nodes and m.node_tree}
    for inp, val, linked_from in saved:
        inp.default_value = val
        if linked_from is not None:
            for nt in mat_trees:
                if inp.node in set(nt.nodes):
                    nt.links.new(linked_from, inp)
                    break


def _bake_pbr_maps(
    hp: bpy.types.Object,
    lp: bpy.types.Object,
    tex_dir: Path,
    tex_size: int,
    bake_samples: int,
    cage_extrusion: float = 0.018,
    max_ray_distance: float = 0.05,
) -> Dict[str, Path]:
    """Bake Albedo, 16-bit Tangent Normal, Roughness, and AO from HP_Source onto LP."""
    tex_dir.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    dev_label = _configure_cycles_device(scene, samples=bake_samples)
    print(f"[bake] Cycles {dev_label}, {tex_size}x{tex_size}, samples={bake_samples}", flush=True)

    # Create temporary bake material on LP
    bake_mat = bpy.data.materials.new("LP_BakeTarget")
    bake_mat.use_nodes = True
    nt = bake_mat.node_tree
    nt.nodes.clear()
    out_node = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out_node.inputs["Surface"])
    tex_node = nt.nodes.new("ShaderNodeTexImage")
    nt.nodes.active = tex_node

    lp.data.materials.clear()
    lp.data.materials.append(bake_mat)

    # Configure Selected-to-Active bake settings
    scene.render.bake.use_selected_to_active = True
    scene.render.bake.use_cage = False
    scene.render.bake.cage_extrusion = cage_extrusion
    scene.render.bake.max_ray_distance = max_ray_distance
    scene.render.bake.margin = 16
    if hasattr(scene.render.bake, "margin_type"):
        scene.render.bake.margin_type = "EXTEND"

    bpy.ops.object.select_all(action="DESELECT")
    hp.hide_render = False
    lp.hide_render = False
    hp.select_set(True)
    lp.select_set(True)
    bpy.context.view_layer.objects.active = lp

    baked: Dict[str, Path] = {}

    def _run_pass(pass_key: str, bake_type: str, colorspace: str, bit16: bool = False) -> Path:
        img = bpy.data.images.new(
            name=f"baked_{pass_key}",
            width=tex_size,
            height=tex_size,
            alpha=False,
            float_buffer=bit16,
        )
        img.colorspace_settings.name = colorspace
        tex_node.image = img
        nt.nodes.active = tex_node

        print(f"[bake] baking {pass_key} ({bake_type})...", flush=True)
        if bake_type == "DIFFUSE":
            scene.render.bake.use_pass_direct = False
            scene.render.bake.use_pass_indirect = False
            scene.render.bake.use_pass_color = True
            bpy.ops.object.bake(type="DIFFUSE")
        elif bake_type == "NORMAL":
            scene.render.bake.normal_space = "TANGENT"
            bpy.ops.object.bake(type="NORMAL")
        elif bake_type == "ROUGHNESS":
            bpy.ops.object.bake(type="ROUGHNESS")
        elif bake_type == "AO":
            prev_s = scene.cycles.samples
            scene.cycles.samples = max(bake_samples, 24)
            bpy.ops.object.bake(type="AO")
            scene.cycles.samples = prev_s

        dest = tex_dir / f"{pass_key}.png"
        img.filepath_raw = str(dest)
        img.file_format = "PNG"
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_depth = "16" if bit16 else "8"
        scene.render.image_settings.color_mode = "RGB"
        img.save_render(str(dest), scene=scene)
        # Reload from disk cleanly for material wiring & packing
        baked[pass_key] = dest
        return dest

    # 1. Albedo (unmetal HP briefly so metallic trim bakes true base color)
    saved_met = _temporarily_unmetal_hp(hp)
    try:
        _run_pass("albedo", "DIFFUSE", "sRGB", bit16=False)
    finally:
        _restore_hp_metallic(hp, saved_met)

    # 2. Normal (16-bit tangent space)
    _run_pass("normal", "NORMAL", "Non-Color", bit16=True)

    # 3. Roughness
    _run_pass("roughness", "ROUGHNESS", "Non-Color", bit16=False)

    # 4. AO
    _run_pass("ao", "AO", "Non-Color", bit16=False)

    return baked


def _assign_final_pbr_material(lp: bpy.types.Object, character: str, baked: Dict[str, Path]) -> None:
    mat = bpy.data.materials.new(f"MAT_{character}_PBR")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Albedo + subtle AO multiply (0.15) for crisp stylized contact grounding
    alb_img = bpy.data.images.load(str(baked["albedo"]))
    alb_img.colorspace_settings.name = "sRGB"
    alb_n = nt.nodes.new("ShaderNodeTexImage")
    alb_n.image = alb_img

    ao_img = bpy.data.images.load(str(baked["ao"]))
    ao_img.colorspace_settings.name = "Non-Color"
    ao_n = nt.nodes.new("ShaderNodeTexImage")
    ao_n.image = ao_img

    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs["Factor"].default_value = 0.15
    nt.links.new(alb_n.outputs["Color"], mix.inputs["A"])
    nt.links.new(ao_n.outputs["Color"], mix.inputs["B"])
    nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])

    # Roughness
    rgh_img = bpy.data.images.load(str(baked["roughness"]))
    rgh_img.colorspace_settings.name = "Non-Color"
    rgh_n = nt.nodes.new("ShaderNodeTexImage")
    rgh_n.image = rgh_img
    nt.links.new(rgh_n.outputs["Color"], bsdf.inputs["Roughness"])

    # Tangent Normal
    nrm_img = bpy.data.images.load(str(baked["normal"]))
    nrm_img.colorspace_settings.name = "Non-Color"
    nrm_n = nt.nodes.new("ShaderNodeTexImage")
    nrm_n.image = nrm_img
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nmap.inputs["Strength"].default_value = 1.0
    nt.links.new(nrm_n.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    lp.data.materials.clear()
    lp.data.materials.append(mat)


def _render_hp_vs_lp_qa(
    hp: bpy.types.Object,
    lp: bpy.types.Object,
    out_dir: Path,
    height_m: float,
    samples: int = 20,
) -> Path:
    """Render side-by-side Front and 3/4 QA comparison of High-Poly vs Low-Poly Baked."""
    rig, _ = rendering.setup_studio_cycles(
        res_x=512,
        res_y=512,
        samples=samples,
        transparent_bg=False,
        bg_color=(0.355, 0.358, 0.355),
        target_z=height_m * 0.5,
        ortho_scale=height_m * 1.18,
        elevation_deg=4.0,
        use_perspective=False,
        cam_dist=4.5,
    )
    scene = bpy.context.scene

    renders: Dict[str, Path] = {}
    for tag, show_obj, hide_obj in (("hp", hp, lp), ("lp", lp, hp)):
        show_obj.hide_render = False
        hide_obj.hide_render = True
        for vname, yaw in (("front", 0.0), ("3q", 28.0)):
            rig.rotation_euler = (0.0, 0.0, math.radians(yaw))
            p = out_dir / f"qa_{tag}_{vname}.png"
            scene.render.filepath = str(p)
            bpy.ops.render.render(write_still=True)
            renders[f"{tag}_{vname}"] = p

    hp.hide_render = False
    lp.hide_render = False

    sheet = out_dir / "retopo_hp_vs_lp.png"
    py = shutil.which("python3") or shutil.which("python") or sys.executable
    code = f"""
from PIL import Image, ImageDraw
paths = { {k: str(v) for k, v in renders.items()}!r }
canvas = Image.new("RGB", (512 * 4, 512 + 36), (26, 28, 32))
draw = ImageDraw.Draw(canvas)
order = [
    ("hp_front", "HIGH-POLY FRONT"),
    ("lp_front", "RETOPO + 2K BAKE FRONT"),
    ("hp_3q", "HIGH-POLY 3/4"),
    ("lp_3q", "RETOPO + 2K BAKE 3/4"),
]
for i, (k, title) in enumerate(order):
    draw.text((i * 512 + 16, 10), title, fill=(235, 238, 242))
    im = Image.open(paths[k]).convert("RGB").resize((512, 512))
    canvas.paste(im, (i * 512, 36))
canvas.save({str(sheet)!r})
print("Wrote", {str(sheet)!r})
"""
    proc = subprocess.run([py, "-c", code], capture_output=True, text=True, check=True)
    sys.stdout.write(proc.stdout)
    return sheet


def main() -> None:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(description="Stage 2: Blender 5.3 quad retopo + 2K PBR bake")
    ap.add_argument("--input", required=True, help="High-poly .glb or .blend path")
    ap.add_argument("--out-dir", required=True, help="Output directory for Stage 2 assets")
    ap.add_argument("--character", default="tracer")
    ap.add_argument("--target-faces", type=int, default=18000, help="Target quad count (default 18000)")
    ap.add_argument("--tex-size", type=int, choices=(1024, 2048, 4096), default=2048)
    ap.add_argument("--height", type=float, default=1.75, help="Canonical character height in meters")
    ap.add_argument("--yaw-deg", type=float, default=0.0, help="Optional yaw rotation to face -Y")
    ap.add_argument("--voxel-div", type=float, default=200.0, help="Height divisor for voxel pre-pass")
    ap.add_argument("--bake-samples", type=int, default=16)
    ap.add_argument("--qa-samples", type=int, default=20)
    ap.add_argument("--keep-hp", action="store_true", help="Keep hidden HP_Source inside output .blend")
    args = ap.parse_args(argv)

    t0 = time.time()
    inp = Path(args.input)
    if not inp.is_absolute():
        inp = REPO / inp
    if not inp.exists():
        raise FileNotFoundError(f"Input mesh not found: {inp}")

    out_dir = Path(args.out_dir)
    if not out_dir.is_absolute():
        out_dir = REPO / out_dir
    out_dir.mkdir(parents=True, exist_ok=True)

    hp = _load_and_normalize_hp(inp, height_m=args.height, yaw_deg=args.yaw_deg)
    hp_stats = _mesh_stats(hp)
    print(f"[retopo] loaded HP_Source: {hp_stats}", flush=True)

    lp_name = f"LP_{args.character}"
    lp = _build_quad_retopo(
        hp,
        name=lp_name,
        target_faces=args.target_faces,
        height_m=args.height,
        voxel_div=args.voxel_div,
    )
    lp_stats = _mesh_stats(lp)
    print(f"[retopo] built {lp_name}: {lp_stats}", flush=True)

    _unwrap_uvs(lp)
    baked = _bake_pbr_maps(
        hp,
        lp,
        tex_dir=out_dir / "textures",
        tex_size=args.tex_size,
        bake_samples=args.bake_samples,
    )
    _assign_final_pbr_material(lp, args.character, baked)
    qa_sheet = _render_hp_vs_lp_qa(hp, lp, out_dir, height_m=args.height, samples=args.qa_samples)

    # Clean up camera/lights & optionally remove HP before saving canonical retopo .blend/.glb
    rendering.clear_render_rig("Studio")
    if args.keep_hp:
        hp.hide_viewport = True
        hp.hide_render = True
    else:
        bpy.data.objects.remove(hp, do_unlink=True)

    # Export clean unrigged GLB (LP only)
    bpy.ops.object.select_all(action="DESELECT")
    lp.select_set(True)
    bpy.context.view_layer.objects.active = lp
    glb_out = out_dir / f"{args.character}_retopo.glb"
    bpy.ops.export_scene.gltf(
        filepath=str(glb_out),
        export_format="GLB",
        use_selection=True,
        export_apply=True,
    )

    blend_out = out_dir / f"{args.character}_retopo.blend"
    try:
        bpy.ops.file.pack_all()
    except Exception:
        pass
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_out))

    report = {
        "character": args.character,
        "input": str(inp),
        "height_m": args.height,
        "hp_stats": hp_stats,
        "lp_stats": lp_stats,
        "textures": {k: str(v) for k, v in baked.items()},
        "qa_sheet": str(qa_sheet),
        "retopo_blend": str(blend_out),
        "retopo_glb": str(glb_out),
        "elapsed_sec": round(time.time() - t0, 1),
    }
    (out_dir / "retopo_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"[retopo] DONE in {report['elapsed_sec']}s -> {blend_out} & {glb_out}", flush=True)


if __name__ == "__main__":
    main()
