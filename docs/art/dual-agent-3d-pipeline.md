# VibeGame Dual-Agent 3D Character Pipeline (Local ComfyUI + Antigravity + Blender 5.3)

This document defines the unified, repeatable pipeline for creating stylized 3D villager characters (`tracer`, `dva`, `mercy`, `sombra`, `widowmaker`, …) so **Local** (Windows GPU + ComfyUI Desktop + local coding agent + live Godot editor) and **Antigravity** (cloud Linux VM + `fal.ai` + headless Blender 5.3) can work together on the same repository without collisions or duplicated tooling.

---

## 1. Why We Pivoted (Lessons Learned)

Two earlier experiments taught us what *not* to do:

1. **Pure Python math sculpting (`tools/char3d/studio/sculpt_head.py`)** hits a hard regression ceiling on organic Pixar/Overwatch facial anatomy, layered hair blades, and cloth drapery.
2. **Per-part 2D slicing + 3D reassembly (`tools/char3d/generate_parts.py` + `assemble.py`)** introduces scale drift, neck/cloak seams, and mirrored-boot bugs when slicing a character into 5 separate 2D pieces before 3D generation.

**The new division of labor plays to each tool's actual strength:**

| Job | Best Tool | Why |
|---|---|---|
| **Stage 0: 360° Reference Sheet Lock** | Local ComfyUI (MiniMax H3 / Flux) or Antigravity image gen | Locks exact face, hair, costume, and silhouette across 4 orthographic views before touching 3D. |
| **Stage 1: High-Poly Hero Sculpt + PBR** | **Whole-character** Native 3D Diffusion — **Local ComfyUI** (`TRELLIS.2` + `UltraShape 1.0` / `Hunyuan3D 2.1`) **OR** **Antigravity Cloud** (`fal.ai`: Tripo H3.5 / Hunyuan3D 3.1–3.6 / Rodin v2.5 / TRELLIS.2) | Native 3D diffusion solves organic likeness, layered hair, and folds in 1–2 minutes with zero part-assembly seams. |
| **Stage 2: Retopo + UV + 2K Bake** | **Blender 5.3** (automated Python + Cycles bake) | Converts 200k–1M tri AI sculpt into a clean ~12k–20k quad animation-ready mesh while preserving 100% of sculpt detail in 2K Albedo / Normal / Roughness maps. |
| **Stage 3: 26-Bone Rig + 8-Pose Audit** | **Blender 5.3** (`rig_spec.py` + heat/semantic weights + automated 8-pose seam checker) | Guarantees every villager shares the exact 26-bone skeleton and passes extreme bend checks before animation. |
| **Stage 4: Animations + 8-Dir Sprites** | **Blender 5.3** (`animate.py` + `render_sprites.py` per `contract.py`) | Deterministic 2:1 isometric 256×256 sprite sheets (`art/_generated/clean/<slug>/`) + canonical `.blend`/`.glb`. |

---

## 2. Local ComfyUI 3D Stack (Windows RTX Setup)

Your local ComfyUI Desktop server (`http://localhost:8188`) handles unlimited free 3D rolls and refinement passes.

### 2.1 Recommended Custom Nodes (Install via ComfyUI Manager → *Install via Git URL*)

| Role | Custom Node Pack | Repo / Source | VRAM Target |
|---|---|---|---|
| **Primary 3D Generator (Stylized + PBR)** | **ComfyUI-TRELLIS2** *(stock ComfyUI also ships native TRELLIS.2 nodes)* | `https://github.com/PozzettiAndrea/ComfyUI-TRELLIS2.git` *(or `visualbruno/ComfyUI-Trellis2` for Windows prebuilt `nvdiffrast` wheels)* | 8–16 GB (use `Aero-Ex/ComfyUI-Trellis2-TiledDecode` if 1024–1536p OOMs) |
| **Multi-View Geometry + Paint Alternative** | **ComfyUI-Hunyuan3d-2-1** *(or ComfyUI core Hunyuan3D 2.1 workflow)* | `https://github.com/visualbruno/ComfyUI-Hunyuan3d-2-1.git` | 10 GB shape / 16–24 GB full PBR (enable low-VRAM offload under 24 GB) |
| **Mesh Detail Refiner (CRITICAL!)** | **ComfyUI-UltraShape1** | `https://github.com/jtydhr88/ComfyUI-UltraShape1.git` | 12–16 GB (has built-in Low VRAM + Chunk Processing) |
| **Optional Fast Auto-Rig Preview** | **ComfyUI-UniRig** | `https://github.com/PozzettiAndrea/ComfyUI-UniRig.git` | 8–12 GB (great for quick skinning weight reference; final rig still maps to our 26-bone `rig_spec.py`) |

> **Verify what your local server already has in one command:**
> ```powershell
> python tools/char3d/studio/ai_sculpt_comfy.py --check-server
> ```
> This queries `http://localhost:8188/object_info` and prints an exact checklist of installed vs. missing 3D nodes.

### 2.2 The 4-Pass Local ComfyUI 3D Character Graph

Instead of slicing the character into parts, run **whole-character generation** in 4 clean passes (each saves a `.glb` checkpoint so you can iterate one pass at a time without re-rolling earlier wins):

```
[Stage 0 Locked 360° Sheet]
   art/characters/canon3d/<slug>/refs/<slug>_360_fullbody_sheet.jpg
        │
        ▼  (Deterministic Python split via split_turnaround_sheet -> 4x 1024px clean square PNGs)
   front.png | left_front.png | left.png | back.png
   (+ optional right.png generated via 1-hop H3 edit if character is asymmetric)
        │
        ▼
┌──────────────────────────────────────────────────────────────────────────┐
│ PASS 1 — Coarse-to-Fine Base 3D Mesh (Whole Character, A-Pose / T-Pose)  │
│  • Track A (Best Stylized Hair/Eyes): TRELLIS.2 Multi-View               │
│      - Input: front, left, back, right (pre-flattened on neutral bg)     │
│      - Resolution: 1024p (iterate) -> 1536p (hero, tiled decode if <24G) │
│      - Roll 3-4 seeds (e.g. 101, 202, 303, 404); pick best silhouette    │
│  • Track B (Best 4-View Silhouette Lock): Hunyuan3D 2.1 Multi-View       │
│      - Input: front + back + left (+ right if available)                 │
│      - Shape-only pass first (~10 GB VRAM, fast) -> pick best seed       │
└──────────────────────────────────────────────────────────────────────────┘
        │  outputs: raw_pass1_s<seed>.glb
        ▼
┌──────────────────────────────────────────────────────────────────────────┐
│ PASS 2 — Image-Guided Geometric Refinement (UltraShape 1.0)              │
│  • Node: ComfyUI-UltraShape1 (UltraShapeRefine)                          │
│  • Inputs: raw_pass1_s<seed>.glb + front.png (or 3/4 hero close-up)      │
│  • What it fixes: sharpens eyelids, brow arches, smile/lips, distinct    │
│    hair spikes, headband knot, belt buckle, and crisp cloak folds that   │
│    base TRELLIS/Hunyuan leave slightly soft or melty.                    │
│  • Settings: Low-VRAM chunk mode ON if <=16 GB; target ~300k-500k tris.  │
└──────────────────────────────────────────────────────────────────────────┘
        │  outputs: refined_pass2.glb
        ▼
┌──────────────────────────────────────────────────────────────────────────┐
│ PASS 3 — Unlit PBR Texture Bake / Retexture                              │
│  • Option A: TRELLIS.2 Texture Decode / Retexture (2048px or 4096px)     │
│  • Option B: Hunyuan3D 2.1 Paint (multi-view PBR: Albedo + Rough + Met)  │
│  • Rule: Prefer UNLIT / DELIGHTED albedo so Blender Cycles & Godot       │
│    directional lights cast crisp shadows instead of double-shading.      │
└──────────────────────────────────────────────────────────────────────────┘
        │  outputs: hero_highpoly.glb  (200k-500k tris + 2K/4K PBR)
        ▼
┌──────────────────────────────────────────────────────────────────────────┐
│ PASS 4 — Automated Blender 5.3 Visual QA Gate (Same Script as Cloud!)    │
│  blender --background --python tools/char3d/studio/qa_ai_mesh.py -- ...  │
│  • Auto-orients front axis, frames to ref bbox, renders Shaded + Clay    │
│  • Computes Silhouette IoU (target >= 0.85 front & side)                 │
│  • Produces 4-view Red/Cyan alignment + 3/4 vertical stack + grid        │
└──────────────────────────────────────────────────────────────────────────┘
```

### 2.3 High-Detail Head-Swap Option (When Full-Body Faces Look Soft)

Full-body 3D diffusion spends ~85% of its voxel/latent budget on torso, cloak, legs, and boots, leaving only ~15% for the face. If a full-body roll nails the costume/body silhouette but the face loses crisp Pixar charm:

1. Roll a dedicated **head-bust** from `refs/head_views/` (spends 100% of voxel resolution on eyes, eyelids, nose, smile, freckles, and spiky hair).
2. In Blender 5.3, align the high-res head bust onto the full-body neck ring, Boolean-union / bridge the neck loop cleanly, and smooth the collar junction — **keeping the cloak collar as a natural seam hider!**
3. Bake both into a single unified 2K texture atlas during Stage 2.

---

## 3. Blender 5.3 Refinement Pipeline (Standard Studio Workflow)

Once a Stage 1 high-poly hero `.glb` passes visual QA (from **either** Local ComfyUI or Antigravity `fal.ai`), Blender 5.3 executes the studio retopo → bake → rig → animate → sprite pipeline:

### Stage 2 — Game-Ready Retopo + UV + 2K Map Bake (`tools/char3d/studio/retopo_bake.py` — next script to build)

1. **Pre-Clean High-Poly Sculpt:**
   - Normalize scale to canonical villager height (`1.75m`, feet on `Z = 0`, facing `-Y`, `.L = +X`).
   - Fix flipped normals, weld micro-doubles (`0.0002m`), separate non-deforming rigid shells if clean (e.g., `cloak` vs `body+head` so cloak doesn't stick to arms/legs during walk cycles!).
   - *Symmetry & Pose Check:* Verify A-pose arm clearance (arms ≥ 25° away from cloak/skirt; if an AI roll fused hands to cloak, separate cleanly in Blender before retopo!).
2. **Quad Retopology (Animation-Aware!):**
   - Remember why topology matters for rigging: deforming joints (shoulders, elbows, wrists, hips, knees, ankles, neck) need **even, roughly square quads** — never long skinny triangles or dense blobs next to huge faces.
   - **Target Budgets:**
     - Game-ready canonical `.glb` (Godot 3D + sprite source): **14,000 – 22,000 quads** (~28k–44k tris) — plenty of resolution for smooth Pixar silhouettes and zero joint pinching.
     - Remesh via Blender `Quadriflow` (`use_preserve_sharp=True`, `use_preserve_boundary=True`, `use_mesh_symmetry=False` for asymmetric hair/belt, `target_faces=18000`) + `Shrinkwrap` modifier (`PROJECT` + `NEAREST_SURFACEPOINT`, `offset=0.0`) onto the high-poly sculpt to lock silhouette within `< 1mm`, followed by 1-iteration Taubin smooth (`lambda=0.35, mu=-0.36`) to keep joint quads uniform.
   - **Face Loop Option (If Facial Expressions / Lip-Sync Needed Later):** Shrinkwrap our clean topology `GEO-body_female_stylized` face mask onto the AI head sculpt and bridge at the hairline/neck. For isometric villager sprites + head-bob Talk animations, uniform Quadriflow + 2K normal bake is already crisp and fast.
3. **UV Unwrap & 2K Cycles Texture Bake:**
   - Unwrap clean non-overlapping UVs (`Smart UV Project`, angle `66°`, island margin `0.015`, pack with margin) — or seam-split along cloak hem, under-arms, inner legs, and behind ears.
   - Bake in Cycles (`Selected to Active`, `use_cage=True`, `cage_extrusion=0.015m`, `margin=16px`) at `2048×2048`:
     - `albedo.png` (Diffuse, Color only — direct/indirect OFF)
     - `normal.png` (Tangent-space Normal, 16-bit PNG)
     - `roughness.png` (Roughness pass)
     - `ao.png` (Ambient Occlusion, 32 samples — subtle multiply `0.15` for contact grounding in Godot/isometric renders)
4. **Stage 2 QA Gate:**
   - Run `qa_ai_mesh.py` comparing **Retopo + Baked PBR** vs **High-Poly Sculpt** vs **360° Reference**.
   - Must pass: `quad_pct >= 95%`, `non_manifold == 0`, silhouette drift `< 0.015` IoU vs high-poly, zero black bake rays or cage bleed on armpits/fingers/cloak!

### Stage 3 — Canonical 26-Bone Rigging + Automated 8-Pose Stress Test

1. **Auto-Fit `tools/char3d/rig_spec.py` (26 Bones):**
   - Measure actual mesh joint cross-sections (ankle min-width, knee centroid, crotch/hip height, shoulder-armpit crease, elbow, wrist, neck narrowest ring, head center) so bone pivots sit *inside* the actual sculpted limbs rather than generic ratios.
2. **Clean Skinning (Upgrade over `tools/char3d/blender/rig.py`):**
   - Primary bind: Blender `ARMATURE_AUTO` (heat diffusion — respects geodesic surface connectivity so arm bones don't pull torso/cloak!) with fallback to cleaned voxel/geodesic weights.
   - **Hard Semantic Weight Rules (eliminates 90% of AI-character rig bugs):**
     - **Head + Hair + Headband:** 100% rigid weight to `Head` above the neck blend band (smooth 4cm gradient across `Neck` → `Head`). Zero rubber-face distortion!
     - **Cloak Chain (`Cloak.Root` → `Cloak.03`):** Isolate cloak vertices (separate mesh or behind-torso shell) and weight *exclusively* to the 4 cloak bones (never `UpperArm` or `UpperLeg`, so arms don't yank the cloak sideways!).
     - **Normalize All** + `Limit Total = 4` influences per vertex (Godot 4 GPU skinning contract).
3. **Automated 8-Pose Seam & Bend Audit (`qa_rig_poses.py` — implements the X-post rigging check!):**
   - Automatically poses the character into 8 stress poses and renders front + 3/4 + close-up joint crops:
     1. Rest A-Pose
     2. Arms Raised +75° (checks shoulder/armpit collapse & cloak separation)
     3. Elbows Bent 105° (checks bicep/forearm crease)
     4. Deep Squat / Knees Bent 90° (checks skirt/apron stretch & knee pinch)
     5. Walk Stride Left / Right (checks boot/skirt clipping)
     6. Head Turn ±35° & Nod ±20° (checks neck collar intersection & headband/hair rigidity)
     7. Cloak Sway ±25° (checks back-of-cloak separation)
   - Automatically flags stretched edges (`> 2.2x` rest length), inverted face normals, or interpenetration, then renders a single contact sheet for owner sign-off.

### Stage 4 — Animations + 8-Direction Isometric Sprite Export

- Reuse `tools/char3d/blender/animate.py` (`Idle`, `Walk` 12 frames, `Talk`) and `tools/char3d/blender/render_sprites.py` per `tools/char3d/contract.py` (`256×256` cells, `2:1` isometric `26.565°`, `ROW_ORDER = ("s","sw","w","nw","n","ne","e","se")`).
- Export canonical assets:
  - `art/characters/canon3d/<slug>/<slug>.blend`
  - `art/characters/canon3d/<slug>/<slug>.glb`
  - `art/characters/canon3d/<slug>/manifest.json`
  - `art/_generated/clean/<slug>/` (idle + 12-frame walk sprite sheets)

---

## 4. Antigravity ↔ Local Collaboration Protocol

Both environments work against the **exact same repository paths and scripts**. Here is how to split work so both agents accelerate each other with zero merge conflicts:

### 4.1 Who Owns What

| Capability | **Local (Windows GPU + ComfyUI + Local Agent)** | **Antigravity (Cloud VM + `fal.ai` + Headless Blender)** |
|---|---|---|
| **ComfyUI Local 2D & 3D Rolls** | **PRIMARY** — free unlimited seeds (`TRELLIS.2`, `UltraShape 1.0`, `Hunyuan3D 2.1`, MiniMax H3 edits) | Cannot reach `localhost:8188`; writes/maintains workflow scripts & JSON graph patchers |
| **Cloud SOTA 3D Benchmarks (`fal.ai`)** | Optional (same CLI works locally too if `FAL_KEY` set) | **PRIMARY** — benchmarks Tripo H3.5, Hunyuan3D 3.1/3.6, TRELLIS.2, Rodin v2.5 in parallel |
| **Blender Pipeline Scripting** | Runs GPU-accelerated renders/bakes (~5s) & quick local iterations | **PRIMARY** — builds/refactors `ai_sculpt_*.py`, `qa_ai_mesh.py`, `retopo_bake.py`, `rig.py`, `qa_rig_poses.py`, `animate.py` |
| **Visual QA & Rig Debugging** | Fast interactive Blender GUI + live Godot MCP playtests (`docs/godot-mcp.md`) | Deep visual audit of 4-view Red/Cyan, Clay, 8-pose rig sheets, weight fixes, C# Godot hooks |

### 4.2 Shared File Contract (Zero-Collision Layout)

```text
art/characters/
├── canon3d/<slug>/
│   ├── refs/                          # COMMITTED TO GIT (shared ground truth)
│   │   ├── <slug>_360_fullbody_sheet.jpg
│   │   ├── <slug>_360_head_sheet.jpg
│   │   └── head_views/                # head_{front,3q,side,back}.png
│   ├── handoff.json                   # COMMITTED TO GIT (tiny status + active winner metadata)
│   ├── <slug>.glb                     # COMMITTED (or Git LFS) — final game-ready rigged asset
│   └── manifest.json                  # COMMITTED — polycount, rig spec, sprite contract checksum
└── raw/<slug>_studio/                 # GITIGNORED (local scratch / large high-poly rolls)
    ├── fal_bench_head/                # Antigravity fal.ai rolls
    ├── fal_bench_fullbody/            # Antigravity fal.ai rolls
    ├── comfy_bench_head/              # Local ComfyUI rolls (identical subfolder layout!)
    ├── comfy_bench_fullbody/          # Local ComfyUI rolls (identical subfolder layout!)
    └── stage2_retopo/                 # Retopo + 2K bakes + rig pose tests
```

> **Moving a winning `.glb` between Local and Antigravity:**
> - **Local → Antigravity:** Commit the winning high-poly or retopo `.glb` to a feature branch (e.g. `art/tracer-comfy-sculpt`) or drop it via file upload in chat — Antigravity immediately runs `qa_ai_mesh.py`, `retopo_bake.py`, and rigging on it.
> - **Antigravity → Local:** Antigravity pushes scripts (`tools/char3d/studio/*.py`), QA sheets, and finalized rigged `.glb`/`.blend` to the branch; Local pulls and runs `ai_sculpt_comfy.py` or opens the `.blend` directly in Windows Blender / Godot.

### 4.3 Standard `handoff.json` Format (`art/characters/canon3d/<slug>/handoff.json`)

Keep a tiny JSON file per character so either agent knows the exact current stage on turn 1:

```json
{
  "character": "tracer",
  "stage": "1-sculpt-benchmark",
  "refs_locked": true,
  "active_source": "pending",
  "candidates": {
    "local_comfy": [],
    "cloud_fal": []
  },
  "winner_highpoly_glb": null,
  "retopo_blend": null,
  "rigged_blend": null,
  "notes": "Compare local ComfyUI (TRELLIS.2 + UltraShape) vs fal.ai (Tripo H3.5 / Hunyuan3D / Rodin v2.5) via qa_ai_mesh.py"
}
```

---

## 5. Step-by-Step Quickstart for Local (Copy-Paste Commands)

### Step A — Audit Your Local ComfyUI 3D Nodes
```powershell
python tools/char3d/studio/ai_sculpt_comfy.py --check-server
```

### Step B — Export Your ComfyUI 3D Workflows in API Format (One-Time)
In ComfyUI Desktop (`http://localhost:8188`):
1. Enable **Dev Mode** in ComfyUI Settings.
2. Build & save two clean API-format JSON templates under `tools/char3d/workflows/` (not gitignored, unlike `comfy_tools_export/*.json`):
   - `trellis2_multiview_api.json` (your working TRELLIS.2 multi-view graph, with `LoadImage` nodes titled `front`, `left`, `back`, `right` — or single `front` for single-view)
   - `ultrashape_refine_api.json` (takes coarse `.glb` + `front` ref image → outputs refined `.glb`)
   - *(Optional)* `hunyuan21_multiview_api.json` (Hunyuan3D 2.1 multi-view → `.glb`)
3. Commit those `.json` workflow templates (no weights, tiny text files) so both Local and Antigravity can patch seeds/resolutions automatically.

### Step C — Roll Seeds Locally & Run the Shared Blender QA Harness
```powershell
# 1. Split full-body sheet & roll 3 seeds in local ComfyUI:
python tools/char3d/studio/ai_sculpt_comfy.py `
  --character tracer --mode fullbody `
  --workflow tools/char3d/workflows/trellis2_multiview_api.json `
  --seeds 101,202,303

# 2. Evaluate all rolled GLBs in Blender 5.3 with the exact same QA harness Antigravity uses:
blender --background --python tools/char3d/studio/qa_ai_mesh.py -- `
  --ref-dir art/characters/raw/tracer_studio/comfy_bench_fullbody/split_views `
  --out-dir art/characters/raw/tracer_studio/comfy_bench_fullbody/qa `
  --model s101=art/characters/raw/tracer_studio/comfy_bench_fullbody/s101/s101.glb `
  --model s202=art/characters/raw/tracer_studio/comfy_bench_fullbody/s202/s202.glb `
  --model s303=art/characters/raw/tracer_studio/comfy_bench_fullbody/s303/s303.glb

# 3. Once the winning high-poly GLB is approved, run Stage 2 (Retopo + 2K PBR Bake):
blender --background --python tools/char3d/studio/retopo_bake.py -- `
  --input art/characters/raw/tracer_studio/comfy_bench_fullbody/s101/s101.glb `
  --out-dir art/characters/raw/tracer_studio/stage2_retopo `
  --character tracer --target-faces 18000 --tex-size 2048

# 4. Run Stage 3 (Canonical 26-Bone Rig + Automated 8-Pose Bend Audit):
blender --background --python tools/char3d/studio/rig_and_audit.py -- `
  --input art/characters/raw/tracer_studio/stage2_retopo/tracer_retopo.blend `
  --out-dir art/characters/raw/tracer_studio/stage3_rig `
  --character tracer --export-glb
```

### Step D — Local Agent Prompt Template (Copy-Paste into Local OpenCode / Agent)

```text
Read docs/art/dual-agent-3d-pipeline.md first.
We are building the 3D character for `<slug>` using the unified Local ComfyUI + Blender 5.3 pipeline.
1. Run `python tools/char3d/studio/ai_sculpt_comfy.py --check-server` and report which 3D nodes (TRELLIS.2, Hunyuan3D 2.1, UltraShape 1.0, UniRig) are installed on http://localhost:8188.
2. Verify/create the API-format workflow JSONs under `tools/char3d/workflows/` using the installed nodes.
3. Generate 3 full-body seeds from `art/characters/canon3d/<slug>/refs/<slug>_360_fullbody_sheet.jpg` (whole-character, NOT sliced parts), refine the best silhouette with UltraShape 1.0 if available, and run `tools/char3d/studio/qa_ai_mesh.py` in Blender 5.3.
4. Open `benchmark_comparison.png` in `art/preview.html` for owner review before proceeding to Stage 2 retopo/bake (`retopo_bake.py`) and Stage 3 rigging (`rig_and_audit.py`).
```

---

## 6. Pipeline Status

1. **Done & Verified:** `tools/char3d/studio/ai_sculpt_comfy.py` — local ComfyUI 3D server auditor + multi-seed workflow runner
2. **Done & Verified:** `tools/char3d/studio/ai_sculpt_fal.py` — optional cloud multi-view benchmark CLI (`fal.ai`)
3. **Done & Verified:** `tools/char3d/studio/qa_ai_mesh.py` — shared Blender 5.3 auto-orient, Shaded + Clay + Red/Cyan + IoU + multi-model comparison harness
4. **Done & Verified (Blender 5.3):** `tools/char3d/studio/retopo_bake.py` — Voxel + Quadriflow quad retopo, Shrinkwrap projection, Smart UV, 2K Cycles Albedo/Normal/Roughness/AO bake, HP-vs-LP QA sheet
5. **Done & Verified (Blender 5.3):** `tools/char3d/studio/rig_and_audit.py` — 26-bone `rig_spec.py` auto-fitter (detects A-pose/T-pose & neck height), heat + semantic Head/Cloak weights (Godot 4-bone cap), 8-pose stretch audit contact sheet
6. **Next (after first winning Tracer `.glb` passes Stage 1 QA):**
   - Run Stages 2–3 on Tracer's winning mesh, then wire Stage 4 into `tools/char3d/blender/animate.py` & `render_sprites.py` → Godot verification via `playtester`
