# Model Credits — assets/models/bryce/

All assets CC0 (Public Domain Dedication): https://creativecommons.org/publicdomain/zero/1.0/
Acquisition date: 2026-12-18

Provenance chain (both models): SMK – National Gallery of Denmark, Royal Cast
Collection (Den Kongelige Afstøbningssamling), Copenhagen → SMK released the scans
as CC0 (Sketchfab + SMK Open) → SMK also uploaded the same meshes to Wikimedia
Commons under CC0 → downloaded from `upload.wikimedia.org` (no login) → converted
STL → GLB losslessly with headless Blender 5.3 (**no decimation applied yet** —
both meshes exceed 50k tris and need a decimate pass before shipping).

Why not Sketchfab/SMK Open directly: Sketchfab downloads require login; SMK's own
GLB endpoint (open.smk.dk) is behind a bot-protection WAF that blocks automated
clients. The Wikimedia Commons mirrors are SMK's own CC0 uploads of the identical
meshes (triangle counts match SMK's published figures exactly).

---

## doryphoros.glb

- **File:** `doryphoros.glb` (23,021,800 bytes ≈ 22.0 MiB)
- **Model:** Doryphoros (The Spear Bearer), Polykleitos, ca. 450 BCE — 3D scan of
  the plaster cast KAS11, Royal Cast Collection
- **Author / digitization:** SMK – National Gallery of Denmark (scan of cast KAS11;
  original: Polykleitos)
- **License:** CC0 1.0 — https://creativecommons.org/publicdomain/zero/1.0/
- **Source pages:**
  - SMK canonical (CC0): https://sketchfab.com/3d-models/doryphoros-the-spear-bearer-2b213f98afa742a5880af130b4d4eddc
  - SMK Open: https://open.smk.dk/artwork/image/kas11
  - Downloaded from (CC0 mirror): https://commons.wikimedia.org/wiki/File:Ubekendt,_St%C3%A5ende_n%C3%B8gen_ung_mand_med_b%C3%B8jet_venstre_arm,_Spydb%C3%A6reren_eller_Doryforos,_,_KAS11,_Statens_Museum_for_Kunst,_3D_model.stl
- **Downloaded:** 2026-12-18 (STL, 13,759,184 bytes) → converted to GLB same day
- **Triangles:** 275,181 (137,585 verts) — verified via Blender import.
  **>50k tris → decimate in Blender in the later optimization pass.**
- **Notes:** Single material-less scan mesh, Y-up after export. No textures.

## zeus_artemision.glb

- **File:** `zeus_artemision.glb` (17,593,340 bytes ≈ 16.8 MiB)
- **Model:** Zeus or Poseidon from the Artemision, unknown artist, ca. 460–450 BCE —
  3D scan of the plaster cast KAS2100, Royal Cast Collection
- **Author / digitization:** SMK – National Gallery of Denmark (scan of cast KAS2100;
  original artist unknown)
- **License:** CC0 1.0 — https://creativecommons.org/publicdomain/zero/1.0/
- **Source pages:**
  - SMK canonical (CC0): https://sketchfab.com/3d-models/zeus-or-poseidon-from-the-artemision-d4876aa609304682945145debedfc77e
  - Downloaded from (CC0 mirror): https://commons.wikimedia.org/wiki/File:Ubekendt,_Poseidon_eller_Zeus_fra_Artemision,_,_KAS2100,_Statens_Museum_for_Kunst,_3D_model.stl
- **Downloaded:** 2026-12-18 (STL, 10,474,784 bytes) → converted to GLB same day
- **Triangles:** 209,494 (104,738 verts) — verified via Blender import; matches
  SMK's published figure (209.5k) exactly.
  **>50k tris → decimate in Blender in the later optimization pass.**
- **Notes:** Single material-less scan mesh, Y-up after export. No textures.

---

## Fallbacks evaluated (not needed)

- CMA "Head of Alexander" (metmuseum.org) — not required; both primary targets obtained.
- Poly Haven "Marble Bust 01" — not required.
- Optional higher fidelity: SMK Open lists smaller official GLBs (Doryphoros 4.7 MB)
  and full-res STLs (Commons: KAS11 131 MB, KAS2100 99.9 MB, both CC0) if the owner
  ever wants them — full-res exceed the 50 MB budget as-is.

---

## Decimation pass (2026-12-18)

Method for both files: Blender 5.3 headless (`--background`), Decimate modifier
(COLLAPSE) with ratio computed from actual imported tri count to land ~44k tris,
applied and re-exported GLB in place (`scripts/blender_decimate_bryce.py`).
Triangle counts verified post-export two ways: bpy re-import and direct GLB
container parse — both agree. License unchanged: CC0 1.0.

- `doryphoros.glb`: 275,181 → **44,000 tris** (collapse ratio 0.159895), 22.0 MiB → 3.5 MiB.
- `zeus_artemision.glb`: 209,494 → **44,000 tris** (collapse ratio 0.210030), 16.8 MiB → 3.5 MiB.

### Re-decimation (2026-12-18, wave-B fix round 1)

The first collapse pass (above) ran WITHOUT delimiters and produced
degenerate/overlapping sheets and winding damage: in Godot 4.7.2 both statues
rendered speckled/perforated (z-fight-like stipple) while the same files
rendered clean in Blender. Isolation testing pinned it on the decimation -
the UN-decimated source (re-imported from the acquisition agent's STLs:
275,181 / 209,494 tris) rendered clean in-game, as did a collapse pass with
delimiters enabled. Both GLBs were therefore re-decimated in place with the
SAME collapse ratios (0.159895 / 0.210030) plus Decimate delimiters
{NORMAL, SHARP, UV, MATERIAL, SEAM} enabled (Blender 5.3 headless,
`scripts/blender_decimate_bryce.py`), landing at 43,999 / 44,000 tris
(<50k, GLB-parse verified). In-game capture-verified: both statues read as
solid marble figures (bryce-06-swarm). License unchanged: CC0 1.0.