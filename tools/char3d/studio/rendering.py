"""Calibrated Cycles CPU studio lighting & rendering for stylized character QA and sprites.

Uses Cycles CPU + OpenImageDenoise (fast on headless Linux, ~0.5-2s/frame, rich soft
shadows, SSS skin, crisp anti-aliased RGBA edges, zero software-EEVEE Vulkan stalls).
"""

from __future__ import annotations

import math
from pathlib import Path
from typing import Iterable, List, Sequence, Tuple

import bpy
from mathutils import Vector


def clear_render_rig(prefix: str = "Studio") -> None:
    for obj in list(bpy.data.objects):
        if obj.name.startswith(prefix):
            bpy.data.objects.remove(obj, do_unlink=True)


def _add_area_light(
    name: str,
    energy: float,
    color: Tuple[float, float, float],
    size: float,
    loc: Tuple[float, float, float],
    parent: bpy.types.Object,
    target: bpy.types.Object,
) -> bpy.types.Object:
    ld = bpy.data.lights.new(name, type="AREA")
    ld.energy = energy
    ld.color = color
    ld.shape = "DISK"
    ld.size = size
    lo = bpy.data.objects.new(name, ld)
    bpy.context.scene.collection.objects.link(lo)
    lo.parent = parent
    lo.location = loc
    con = lo.constraints.new("TRACK_TO")
    con.target = target
    con.track_axis = "TRACK_NEGATIVE_Z"
    con.up_axis = "UP_Y"
    return lo


def setup_studio_cycles(
    res_x: int = 768,
    res_y: int = 1024,
    samples: int = 32,
    transparent_bg: bool = False,
    bg_color: Tuple[float, float, float] = (0.09, 0.12, 0.10),
    target_z: float = 0.90,
    ortho_scale: float = 2.05,
    elevation_deg: float = 12.0,
    use_perspective: bool = False,
    lens_mm: float = 75.0,
    cam_dist: float = 4.5,
) -> Tuple[bpy.types.Object, bpy.types.Object]:
    """Configure warm Overwatch/Pixar hero studio lighting + camera rig."""
    clear_render_rig("Studio")
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.02
    scene.cycles.use_denoising = True
    try:
        scene.cycles.denoiser = "OPENIMAGEDENOISE"
    except Exception:
        pass
    scene.cycles.max_bounces = 6
    scene.cycles.diffuse_bounces = 3
    scene.cycles.glossy_bounces = 3
    scene.cycles.transparent_max_bounces = 4

    scene.render.film_transparent = transparent_bg
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA" if transparent_bg else "RGB"

    # AgX Punchy with luminous Pixar hero exposure (rich warm sunlit highlights + crisp warm shadows!)
    try:
        scene.view_settings.view_transform = "AgX"
        scene.view_settings.look = "AgX - Punchy"
        scene.view_settings.exposure = 0.13
    except Exception:
        scene.view_settings.view_transform = "Standard"
        scene.view_settings.exposure = 0.0

    # Balanced warm studio ambient bounce so shadows stay peachy & dimensional (never flat white or muddy dark!)
    world = bpy.data.worlds.get("StudioWorld") or bpy.data.worlds.new("StudioWorld")
    nt = world.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    if transparent_bg:
        bg = nt.nodes.new("ShaderNodeBackground")
        bg.inputs["Color"].default_value = (0.64, 0.48, 0.38, 1.0)
        bg.inputs["Strength"].default_value = 0.18
        nt.links.new(bg.outputs["Background"], out.inputs["Surface"])
    else:
        lp = nt.nodes.new("ShaderNodeLightPath")
        bg_light = nt.nodes.new("ShaderNodeBackground")
        bg_light.inputs["Color"].default_value = (0.64, 0.48, 0.38, 1.0)
        bg_light.inputs["Strength"].default_value = 0.17
        bg_cam = nt.nodes.new("ShaderNodeBackground")
        bg_cam.inputs["Color"].default_value = (*bg_color, 1.0)
        bg_cam.inputs["Strength"].default_value = 1.0
        mix = nt.nodes.new("ShaderNodeMixShader")
        nt.links.new(lp.outputs["Is Camera Ray"], mix.inputs["Fac"])
        nt.links.new(bg_light.outputs["Background"], mix.inputs[1])
        nt.links.new(bg_cam.outputs["Background"], mix.inputs[2])
        nt.links.new(mix.outputs["Shader"], out.inputs["Surface"])
    scene.world = world

    rig = bpy.data.objects.new("StudioCameraRig", None)
    scene.collection.objects.link(rig)
    rig.location = (0.0, 0.0, target_z)

    target = bpy.data.objects.new("StudioLightTarget", None)
    scene.collection.objects.link(target)
    target.parent = rig
    target.location = (0.0, 0.0, 0.0)

    cam_data = bpy.data.cameras.new("StudioCam")
    if use_perspective:
        cam_data.type = "PERSP"
        cam_data.lens = lens_mm
    else:
        cam_data.type = "ORTHO"
        cam_data.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("StudioCam", cam_data)
    scene.collection.objects.link(cam)
    cam.parent = rig

    el = math.radians(elevation_deg)
    cam.location = (0.0, -cam_dist * math.cos(el), cam_dist * math.sin(el))
    cam.rotation_euler = (math.radians(90.0) - el, 0.0, 0.0)
    scene.camera = cam

    # Sculptural warm Pixar/Overwatch hero lighting: sunlit upper-front-right key + warm fill + crisp shadows & rims!
    _add_area_light("StudioKey", 580.0, (1.00, 0.91, 0.81), 2.0, (1.05, -2.65, 2.60), rig, target)
    _add_area_light("StudioFill", 118.0, (1.00, 0.85, 0.75), 3.4, (-2.5, -2.2, 1.1), rig, target)
    _add_area_light("StudioBounce", 22.0, (1.00, 0.74, 0.58), 3.0, (0.0, -2.1, -1.5), rig, target)
    _add_area_light("StudioRimL", 300.0, (1.00, 0.93, 0.84), 1.9, (2.1, 2.2, 1.9), rig, target)
    _add_area_light("StudioRimR", 215.0, (0.98, 0.94, 0.92), 1.9, (-2.2, 2.0, 1.7), rig, target)

    return rig, cam


def render_qa_views(out_dir: Path, samples: int = 36) -> List[Path]:
    """Render full-body 4-view turnaround + close-up front & 3/4 face portraits."""
    out_dir.mkdir(parents=True, exist_ok=True)
    outputs: List[Path] = []
    scene = bpy.context.scene

    # 1. Full-body hero turnaround (perspective 85mm for natural hero look)
    rig, _ = setup_studio_cycles(
        res_x=540,
        res_y=840,
        samples=samples,
        transparent_bg=False,
        bg_color=(0.015, 0.025, 0.018),
        target_z=0.90,
        elevation_deg=6.0,
        use_perspective=True,
        lens_mm=85.0,
        cam_dist=4.7,
    )
    for name, yaw in (
        ("turn_front", 0.0),
        ("turn_3q_right", -32.0),
        ("turn_side", -90.0),
        ("turn_back", 180.0),
    ):
        rig.rotation_euler = (0.0, 0.0, math.radians(yaw))
        out = out_dir / f"{name}.png"
        scene.render.filepath = str(out)
        bpy.ops.render.render(write_still=True)
        outputs.append(out)

    # 2. Close-up face / bust portraits (front + 3/4 matching villager-tracer-idle angle!)
    rig, _ = setup_studio_cycles(
        res_x=640,
        res_y=640,
        samples=samples + 12,
        transparent_bg=False,
        bg_color=(0.015, 0.025, 0.018),
        target_z=1.56,
        elevation_deg=4.0,
        use_perspective=True,
        lens_mm=90.0,
        cam_dist=1.32,
    )
    for name, yaw in (("face_front", 0.0), ("face_3q", -28.0)):
        rig.rotation_euler = (0.0, 0.0, math.radians(yaw))
        out = out_dir / f"{name}.png"
        scene.render.filepath = str(out)
        bpy.ops.render.render(write_still=True)
        outputs.append(out)

    # 3. Isometric 2:1 angle preview matching in-game camera (26.565 deg elevation, -35 deg yaw)
    rig, _ = setup_studio_cycles(
        res_x=512,
        res_y=512,
        samples=samples,
        transparent_bg=True,
        target_z=0.88,
        ortho_scale=2.10,
        elevation_deg=26.565,
        use_perspective=False,
        cam_dist=6.0,
    )
    rig.rotation_euler = (0.0, 0.0, math.radians(-35.0))
    out_iso = out_dir / "iso_preview.png"
    scene.render.filepath = str(out_iso)
    bpy.ops.render.render(write_still=True)
    outputs.append(out_iso)

    return outputs
