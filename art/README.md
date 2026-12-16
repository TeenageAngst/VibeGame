# art/ manifest

How the art tree is organized, what lives where, and which scripts write where.
Reorganized 2026-12-16 on branch `comfy-asset-pipeline`.

## Tree

```
art/
  preview.html              owner-facing viewer (point it at any image below)
  compare-*.html            side-by-side debug viewers (same folder rule)
  README.md                 this manifest

  buildings/                one folder per building; each has the same shape:
    barn/
      raw/                  green-screen roll sources (comfy-barn-*.png, masks)
      views/                keyed rotation views + detail crops (deliverables)
      sheets/               generated turnaround sheet (comfy-barn-turnaround.png)
      _scratch/             debug crops, diff maps, rejected/style-test variants
    workshop/               (same shape)
    blacksmith/             (same shape)
    well/  coop/  mini-datacenter/   placeholders (README only)

  characters/
    refs/                   reference renders (OVERWATCH HERE - UNTRACKED, see below)
      overwatch/            copyrighted refs + PDFs + references.html viewer
    sheets/                 generated character sheets (gitignored *.png)

  objects/
    refs/                   item/object reference renders (empty; README)
    sheets/                 generated item/object sheets (empty; README)
    raw/                    green-screen prop/tree/material rolls (added 2026-12-16)

  terrain/                  family ground tiles (added 2026-12-16, family art plan):
    raw/                    full-bleed t2i texture rolls (comfy-*.png; NO green
                            screen -- ground rolls are full-bleed, masked not keyed)
    views/                  game-ready 256x512 RGBA tile frames (diamond 256x139
                            at y=373, via _scripts/make_ground_tile.py)

  creatures/                critters + enemies (added 2026-12-16, family art plan):
    raw/                    green-screen character rolls (comfy-<creature>-<seed>.png)
    sheets/                 turnarounds + fitted 256x512 frames (after owner review)

  _scripts/                 all pipeline scripts + the keying library
  _generated/               legacy home of cleaned game sprites (see below)
  _packs/                   third-party sprite packs (Kenney, Grab3D) - do not touch
```

## Naming conventions

- `comfy-<building>-<seed>.png` — raw t2i/edit rolls (green screen).
- `<building>-view1..4.png` — keyed full-resolution rotation views.
- `<building>-detail-<part>.png` — keyed detail crops from the canonical roll.
- `comfy-<building>-turnaround.png` — the gospel sheet (views + details + labels).
- `_`-prefixed files — debug output (diff maps, zooms, grid checks, probes).
  They live in `_scratch/` and are never deliverables.
- Sprite contract: 256x512 RGBA, feet at y=480, tile diamonds 256x139 at y=373.

## Which script writes where

| Script (art/_scripts/) | Reads | Writes |
|---|---|---|
| `cleanup.py` | `_generated/raw/media-generation-*` | `_generated/clean/` (+ library `key_out`) |
| `make_workshop_sheet.py` | `buildings/workshop/raw/` | `buildings/workshop/views/`, `.../sheets/` (library: `key_and_clean`, `fit`) |
| `make_barn_sheet.py` | `buildings/barn/raw/` | `buildings/barn/views/`, `.../sheets/` |
| `make_blacksmith_sheet.py` | `buildings/blacksmith/raw/` | `buildings/blacksmith/views/`, `.../sheets/` |
| `make_barn_layer_poc.py` | barn roll pair (CLI args) | `buildings/barn/views/barn-layered-*.png`, zooms to `.../_scratch/` |
| `make_tracer_ref_sheet.py` | `characters/refs/overwatch/tracer-fullbody.png` | `characters/sheets/tracer-ref-sheet.png` |
| `make_tracer_turnaround_sheet.py` | CLI `--view` paths | CLI `<out.png>` (run from repo root) |
| `make_ground_tile.py` | `terrain/raw/` full-bleed textures | `terrain/views/` tile frames (CLI: in.png out.png); flattens baked vignette/gradient by default (`flatten_lighting`, 2026-12-16) |
| `make_iso_sprites.py` | `%TEMP%` zip downloads | `_generated/clean/`, `_generated/candidates/` (historical) |

Gospel docs for each building live in `docs/art/<building>-building.md` and cite
the paths above.

## _generated/ (legacy)

Holds the cleaned, game-ready sprite slice that predates the category split:
`clean/` (villagers, critters, android, ground tiles — loaded via
`res://art/_generated/clean/...`), its `raw/` media-generation sources, and the
`iso-sprite-review.png` review sheet. Kept in place so Godot `.import` files and
documented plans stay valid. New category assets do NOT go here.

## Copyrighted reference material — NEVER commit

`art/characters/refs/` is gitignored (repo-root `.gitignore`): it holds
Blizzard/Overwatch renders, official PDFs, and derived sheets. Nothing under it
may be `git add`ed. `art/characters/sheets/*.png` (sheets derived from those
refs) is gitignored for the same reason. `art/objects/refs/` follows the same
rule if copyrighted material ever lands there.

## Viewer rule (in-app browser)

Images must sit in or below the viewer HTML's folder. That is why the viewers
(`preview.html`, `compare-*.html`) live at `art/` root: every asset folder is
below it. `references.html` lives in `characters/refs/` above the overwatch refs.
