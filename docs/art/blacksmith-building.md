# Blacksmith building - gospel doc

Sprite pipeline reference for the Blacksmith (BuildingKind.Blacksmith, 2x3
footprint, costs 8 wood / 6 stone / 2 ore, solid mask = 4 cells).

## Views

| View | File (raw/) | Seed | Shows |
|------|-------------|------|-------|
| 1 canonical | `comfy-blacksmith-725298253427.png` | 725298253427 | forge bay front-left, door wall front-right |
| 2 | `comfy-blacksmith-v2-612122531903.png` | 612122531903 | door wall front-left, forge corner front-right |
| 3 rear | `comfy-blacksmith-v3-431600318970.png` | 431600318970 | chimney front-left, blind wall front-right |
| 4 | `comfy-blacksmith-v4-341511595171.png` | 341511595171 | door + blind gable, forge posts at far edge |

Sheet: `art/buildings/blacksmith/sheets/comfy-blacksmith-turnaround.png` (builder:
`art/_scripts/make_blacksmith_sheet.py`; keyed views in `art/buildings/blacksmith/views/`).
View 4 rotated slightly differently than prompted
(door wall rather than forge edge-on) but is kept: it is the only view showing
the blind gable face.

## Design canon

- **Form:** single-storey rectangular smithy, gable roof; ridge beam overhangs
  both gable ends with black iron straps; tall rough grey STONE CHIMNEY at the
  rear ridge (the silhouette's landmark).
- **Roof:** weathered grey slate/stone-tile shingles with moss tufts in the
  seams, broken edges. (Deviation from the oxblood mix used by Workshop/Barn -
  the smithy reads charcoal/slate. Do not "fix" it.)
- **Walls:** cracked ash-brown plank siding, black iron strap bands with rivets
  at eave line and mid-height; rough grey stone foundation, moss in the joints.
- **Forge bay (front-left, canon):** low shed roof on posts; stone forge hearth
  with warm amber fire - the ONLY warm light source - battered anvil on a stump,
  hanging iron lantern, rack of tongs and hammers, ore crate, coal pile,
  quenching barrels, stone apron.
- **Openings:** one single plank door with black iron hinges and latch on the
  door wall (front-right in canon); quenching barrel beside it. Gable ends:
  blind.
- **Stone apron:** the canon includes a stone terrace/apron under the building.
  Green-screen contract says no ground plane; the apron reads as part of the
  building's base (like the Workshop bay floor) and is KEPT - logged deviation.
- **Render style:** dark fantasy, Diablo II painterly; desaturated earth tones
  (ash brown, charcoal, slate grey, moss green); moody low-key directional light
  with cold rim light. Never cute, never saturated.
- **In engine:** sprites tint via `modulate` for Influence stages; when cut,
  the 256x512 RGBA contract applies (feet on y=480).

## Regeneration rules

Same as Workshop/Barn: canonical base = view 1 raw file; new angles = single
edit hops from it, max 2 hops per chain (LESSONS law 1); iterate at 4MP, hero
at 8MP, never resize outputs; flat pure #00FF00, no ground plane (apron excepted,
above), no cast shadow, no text.

## Known deviations (do not propagate silently)

- No soot darkening around the chimney (prompt asked for it; roll came clean).
- Stone apron under the building (see above).
- **Open-bay keying:** background seen THROUGH the open forge bay is an enclosed
  component `flood_bg` cannot reach, and drifted green sits under the 115 snap.
  `make_blacksmith_sheet.py`'s `key_view` repaints any pixel with green
  dominance > 90 pure green before keying - safe because the smithy has no true
  green (forge glow is amber, moss dominance < 60). Reuse this for any building
  with see-through openings.