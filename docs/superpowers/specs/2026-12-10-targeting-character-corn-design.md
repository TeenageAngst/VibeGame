# Targeting, Porcelain Android, and Unified Corn — Design

Date: 2026-12-10
Branch: `wild-expansion`
Status: awaiting approval

## Intent

The game plays, but three things make it feel janky:

1. **Acting is a guess.** E uses a fixed category cascade (villager →
   plot → gather node) with plain radius checks. Standing between two
   plots, or near a villager and a plot, gives no indication of what
   will happen. There is no target highlight.
2. **The player is a static realistic farmer** dropped into a chunky
   low-poly world. The eight directional stills and a 2px bob do not
   read as a character.
3. **Corn and seeds are separate counters.** You plant a seed, eat corn,
   and eating corn magically produces a new seed. The same plant should
   be one object.

This slice fixes those three things. The goal is legibility and feel,
not new content.

## Goals

- One universal act key (E) that acts on the single object the player is
  attending to. Attention is chosen from position **and** facing.
- A target highlight showing which object is locked and what E will do.
  The highlight can be toggled; it defaults on.
- Replace the farmer with the **Porcelain Android** from Grab3D's
  "Character Sprites, 8 Directions" pack, with its real 8-direction
  12-frame walk cycle and idle frame.
- Make normal corn a single object: plant it, eat it, sell it, cook it,
  quest with it. Remove the seed item.
- Save the full Grab3D character pack locally so other characters can be
  swapped in later.

## Non-goals

- No mouse aiming, click-to-move, or click-to-interact.
- No auto-walk to a target. The player still walks into range.
- No combat redesign beyond "E strikes the highlighted critter".
- No new enemies, NPCs, quests, biomes, or crops.
- No animation for villagers or critters in this slice (they keep their
  current static frames).
- No player classes, stats, equipment, or Diablo-style skills. The
  "Diablo II feel" here means a dark-fantasy-looking, properly animated
  isometric character, not a new game system.
- No economy rebalance beyond removing seeds and applying the 80%
  merchant buy-back rule to items the shop also sells.
- No tests until the user playtests and confirms behaviour (DDT).

## Anti-goals

- A highlight that lies: if the ring says "Harvest corn", E must harvest
  that plot.
- Falling back to a radial "nearest anything" when nothing is in front;
  that recreates the ambiguity this slice exists to remove.
- Blocking movement while targeting.
- Adding a cursor or a second action key that competes with E.

## Constraints

- Godot 4.7 .NET/C#. One `Main` scene and a partial-class split under
  `scripts/`.
- No `[input]` section in `project.godot`; keys are literal `Keycode`
  checks in `Main._UnhandledInput`.
- `World` sits at the origin, but existing interaction code mixes local
  and global positions. New targeting uses `GlobalPosition` everywhere.
- `SaveData.CurrentVersion` is 1. Changing the inventory schema needs a
  version bump and migration for old slot files.
- Existing player contract: 256×512 character textures, feet at y=480,
  `centered=false`, offset `(-128,-480)`. The new pack uses 256×256
  frames with pivot (128,208) at 2x.
- Grab3D 2x is 78.4 px per metre. The game's current farmer is scaled
  1.45, effectively 113.7 px per metre. Keep that scale for the new
  character.
- The Android's walk clip is 1.51 m/s; at 1.45 scale that is about
  **172 px/s**, against the current movement speed of **180 px/s**. Foot
  slide should be negligible.
- The working tree already has uncommitted edits
  (`project.godot`, `scenes/Main.tscn`, `scripts/Main.cs`,
  `scripts/Main.Critters.cs`) and untracked art. They are the current
  state of the game; do not revert or overwrite them.

## Approaches considered

### Targeting

1. **Central candidate registry — chosen.** A new
   `scripts/Main.Targeting.cs` partial rebuilds a candidate list from
   `_plots`, `_critters`, `_gatherNodes`, `_npcs`, scores every candidate
   with one formula, and dispatches E by candidate kind. Fixes the
   category cascade, gives the marker and the action one source of truth,
   and is easy to extend.
2. **Add facing bias to each existing selector.** Smallest diff, but the
   E cascade remains (villager beats plot beats bush) and the marker
   would have to reproduce the cascade by hand. Rejected.
3. **Component-based interactables.** Every interactable node gets a
   script and registers itself in a group. Cleaner long-term, but all
   plots/critters/NPCs/gather nodes are built at runtime in `Main`; this
   is a large refactor for a prototype. Rejected for now.

### Animation

1. **AnimatedSprite2D with runtime SpriteFrames — chosen.** Use the
   pack's 2x walk sheet (3072×2048: 12 columns × 8 rows) and idle sheet
   (256×2048: 1 column × 8 rows). Build eight walk clips and eight idle
   clips at startup. No 104 loose files, standard Godot animation.
2. **Pre-bake each frame onto the 256×512 canvas.** Matches the current
   texture contract exactly, but commits 104 PNGs and needs a custom
   frame driver. Rejected.
3. **Keep static frames, improve the bob.** Cheapest, but does not meet
   the animation request. Rejected.

### Highlight

1. **Ground diamond ring + action label — chosen.** Matches the
   isometric floor, works for plots, NPCs, critters and gather nodes,
   and can state the exact action.
2. **Tint/outline the target sprite.** Simple, but fights the Influence
   tint and the tamed-critter gold tint, and cannot state an action.
   Rejected.
3. **Flash only on action.** No persistent lock indicator; does not solve
   the complaint. Rejected.

## The design

### 1. Snap targeting and the universal act key

**Facing.** `_playerFacing` already indexes eight screen directions
clockwise from east: 0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE. Derive a
unit vector from that index. Facing comes from the last movement
direction and persists when standing. The character does **not**
auto-turn to the target.

**Candidate.** A private struct/record in `Main.Targeting.cs`:

- kind: `Plot`, `Npc`, `Gather`, `Critter`
- the underlying object reference (`Plot`, `Critter`, `GatherNode`, `Npc`)
- world ground position (`GlobalPosition`)
- action label and whether the action is currently possible
- per-kind range
- score (filled during selection)

`_plots`, `_critters`, `_gatherNodes` and `_npcs` are the only sources.
Tamed critters and unavailable gather nodes are excluded. Growing plots
are non-actionable: a growing plot is considered **only when no
actionable candidate is in range**. That is a two-tier selection, not a
soft penalty — a ready plot or a villager always beats a growing plot,
even one underfoot. When a growing plot is the only candidate, show
"Growing…" and E reports that it is still growing.

**Selection (every frame while not in a modal menu):**

- build the usable candidates (plot/gather/ NPC/critter in range,
  excluding growing plots for tier 1)
- if tier 1 is empty, consider growing plots in range as tier 2
- within the chosen tier:
  - `dist = (target.GroundPos - player.GlobalPosition).Length()`
  - skip if `dist > target.Range`
  - `dot = directionToTarget.Dot(facingVector)`
  - `score = dist - 70 * dot`
- keep the previous target if it is still valid and its **recomputed**
  score this frame is `<= bestScore + 25` (stickiness, prevents flicker
  between two close plots; it never holds a target using last frame's
  position)
- lower score wins; ties resolve deterministically by kind/order

The generous `-70 * dot` term means front targets beat nearer side
targets, and targets behind the player only win when nothing else is in
range. There is no hard cone cutoff, so E is never dead when something
is genuinely in range.

**Ranges** (existing values unless noted):

| Kind | Range | Notes |
|---|---|---|
| NPC | 150 | talk / open Bram's shop |
| Plot | 165 | plant / harvest / inspect growing |
| Gather node | 165 | gather when available |
| Critter | 165 | attack; swing range becomes 165 to match the marker |

**Universal E dispatch:**

- NPC → `TalkTo(npc)` (Bram still opens his shop).
- Plot `Empty` → plant; `Ready` → harvest; `Growing` → flash
  "It's still growing…".
- Gather node → gather.
- Critter (alive, untamed) → swing at **that** critter only, with the
  existing 0.4s cooldown, damage, knockback and drops.
- No candidate → nothing happens (no radial fallback).

**Planting rule.** Normal corn is the default. On an empty plot:

- E plants normal corn if `_corn > 0`.
- If only strange corn is held, E plants strange corn.
- **Shift+E** plants strange corn when `_exoticCorn > 0`, even if normal
  corn is also held. This keeps rare stock from being auto-spent.
- If neither is held, flash "No corn to plant. Buy corn (10g)."

**Special actions keep their own keys but use the selected target:**

- `T` tames the highlighted wild critter (needs 1 strange corn; 165
  range).
- `G` fertilises the highlighted growing plot (needs 1 strange
  fertiliser; 165 range).
- If the highlighted target is the wrong kind or there is no target,
  flash a short hint instead of silently doing nothing.

`Space` stays as an alias for E (acts on the highlighted target) so the
old combat key still works. `R`, `Q`, `B`, `F`, `C`, `H`, `M`, `Tab` and
`Esc` keep their existing meanings.

**Highlight marker.**

- A diamond `Line2D` on the ground under the selected target, roughly
  the plot diamond shape, pulsing alpha; a small outlined `Label` above
  the target with the action.
- Colors: gold for actionable, grey for locked/growing, red for a wild
  critter.
- Examples: "Mabel · talk", "Bram · shop", "Empty plot · plant corn",
  "Empty plot · plant corn (Shift: strange)", "Corn · harvest",
  "Strange corn · harvest", "Berry bush · gather", "Thicket critter ·
  strike", "Growing · 3s".
- Hidden when there is no target and while the shop or a full-screen
  menu is open.
- **V toggles the highlight.** Default on. This is a session preference
  (no save field needed). E keeps snapping when the highlight is off.
- The help overlay (`H`) gains "V — toggle target highlight" and the E
  line changes to "act on the highlighted target".

**Interaction with menus/dialogue.** Shop, pause/start menu, crafting tab
and help stay modal as they are. The marker hides while they are open.
Dialogue does not block movement today; the marker may stay visible
during dialogue.

### 2. Porcelain Android player

**Source.** Grab3D "Character Sprites, 8 Directions", character
`android` (Porcelain Android), CC0. The Android ZIP was downloaded to
temp during design and inspected; the implementation will download and
vendor the full pack from the source page (network access was available
during design) and extract the runtime sheets:

- walk sheet: 2x, 3072×2048, 12 frames × 8 rows, row order
  S, SW, W, NW, N, NE, E, SE
- idle sheet: 2x, 256×2048, 1 frame × 8 rows, same row order
- scale: 2x is 78.4 px/m; pivot (128,208); no baked shadow
- animation: walk 12 fps, idle still

**Runtime asset layout.**

- `art/_generated/clean/android/android_iso_walk.png`
- `art/_generated/clean/android/android_iso_idle.png`
- `art/_generated/clean/android/README.md` and `LICENSE.txt`
- The full source ZIP stays in the vendored pack (below).

**Loader.** Add a small helper (e.g. `LoadGrab3dCharacter(slug, folder)`)
that builds a `SpriteFrames`:

- for each of the eight directions, create a `walk_<dir>` animation with
  12 `AtlasTexture` frames from the walk sheet (256×256 regions)
- create `idle_<dir>` with one `AtlasTexture` from the idle sheet
- loop walk, no loop on idle, 12 fps
- direction names map to the existing facing index (`e, se, s, sw, w,
  nw, n, ne`)

The helper takes a slug so another pack character can be swapped in by
extracting its sheets and changing one string.

**Scene / node.** Replace `World/Player/Body` (`Sprite2D`) with an
`AnimatedSprite2D`:

- `Centered = true`
- `Scale = 1.45`
- `Offset = (0, -80)` (local; pivot is 80px below the cell centre)
- keep the existing shadow polygon and camera

The existing `_texPlayer` array and texture-swap code are removed.
`_playerFacing` stays; switch the current animation to `idle_<dir>` when
velocity is zero and `walk_<dir>` when moving. Do not restart the walk
clip on every frame; only when direction changes or when leaving idle.
Remove the sine bob.

**Speed.** Keep `Speed = 180` for now (natural walk is ~172); the ~4%
difference should be invisible. Tune only after playtest.

**Cleanup.** Remove the `farmer` load block and the texture-swap code
once nothing references them. Search the whole repo for `farmer-` before
deleting anything. The eight `farmer-*.png` files are untracked local
art, so **leave them on disk** (or move them to an `art/_generated/clean/
retired/` folder) unless the user explicitly asks for them to be
deleted. Leave the untracked `art/_generated/make_iso_sprites.py`
historical generator untouched; it still names the farmer files and is
not part of the runtime. A `farmer-` grep will hit that script by design.
Do **not** remove the generated villager / critter art.

### 3. Unified corn

**Inventory.**

- Remove `_seeds` and `_strangeSeeds`.
- Keep `_corn` and `_exoticCorn`.
- Start with `_corn = 1`, `_exoticCorn = 0`, `_gold = 10`.

**Planting.** Empty plot, 5 energy:

- E: normal corn if available, else strange corn.
- Shift+E: strange corn if available.
- Consume 1 of the chosen kind, set `Plot.Kind`, `Growing`, timer.
- Flash "Planted corn." or "Planted strange corn. The soil darkens a
  little."

**Harvest.**

- Normal: `_corn += 2 + (sturdy hoe ? 1 : 0)`.
- Exotic: `_exoticCorn += 1 + (sturdy hoe ? 1 : 0)`; +10 Influence.
- Two normal corn per harvest preserves the old loop, where one corn
  eaten produced one seed. Exotic corn stays scarce on purpose.

**Eating.** `R` consumes 1 `_corn`, restores 25 energy. It no longer
grants a seed. Strange corn is not edible in this slice.

**Selling / buying.**

**Merchant pricing rule.** The merchant buys any item they also sell at
**80% of their selling price** (a 20% markdown), rounded to the nearest
gold. This prevents instant buy/sell profit while keeping the shop
honest:

| Item | Merchant sells | Merchant buys (80%) |
|---|---|---|
| Corn | 10g | 8g |
| Strange corn | 30g | 24g |

Items the merchant only buys (wood 3g, berries 2g, stone 3g, ore 6g)
keep their current prices because there is no competing shop price.
Future stock follows the same 80% rule.

- Q and shop S sell normal corn 8g (10g with the stone mill, which is
  the mill's special upside), strange corn 24g (+ Bram's one-off bonus).
- B buys 1 corn for 10g.
- Bram's shop buys become: **1 — corn 10g**, **2 — strange corn 30g**.
  The old 10g "corn to eat" listing is removed; key 3 is removed and the
  panel text lists two buys.
- Shop/bag/craft/menu text drops all seed wording.

**Other corn sinks and sources (same item, renamed):**

- Mabel's quest: 3 corn (unchanged count).
- Pip's quest reward: 1 strange **corn** (was strange seed).
- Critter kill drop: 1 strange **corn** (was strange seed).
- Starbloom gather: 1 strange **corn** (was strange seed).
- Taming: 1 strange corn (unchanged kind, now the plantable object).
- Hearty meal: 1 corn + 2 berries (unchanged).
- Strange fertiliser: 1 strange corn + 1 ore (unchanged).
- Preserves: 1 strange corn + 2 berries (unchanged).

**Saves.**

- Bump `SaveData.CurrentVersion` to 2.
- Keep the old `Seeds` / `StrangeSeeds` fields readable for version-1
  files.
- On load of a version-1 save: `Corn += Seeds`,
  `ExoticCorn += StrangeSeeds`, then apply normally.
- New saves write only `Corn` / `ExoticCorn` (the old fields can stay in
  the DTO for compatibility but are not written meaningfully).
- Update `CaptureSave` / `ApplySave` and the slot UI if it shows seed
  counts.

### 4. Vendored Grab3D pack

- Download all 20 character ZIPs and the pack license from
  `https://grab3d.com/sprites/character-sprites/` into
  `art/_packs/grab3d-character-sprites/`, one ZIP per character, plus
  `LICENSE.txt` and a short `README.md` (source URL, CC0, how to swap a
  character).
- Total about 262 MB; each ZIP is under 20 MB. Commit the ZIPs so the
  pack survives worktrees and clones of this local repo. (If repo size
  becomes a problem later, the pack is CC0 and re-downloadable.)
- Extract only the Android 2x walk/idle sheets, README and LICENSE into
  `art/_generated/clean/android/` for runtime loading.
- To use another character later: unzip its folder, copy its 2x walk and
  idle sheets into `art/_generated/clean/<slug>/`, and change the slug
  passed to the loader.

## Verification and playtest (DDT)

No automated tests are written before the user confirms behaviour.

Build checks (Godot 4.7.2 Mono is installed locally at
`C:\Users\wooho\Downloads\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\`):

- `dotnet build` succeeds with 0 warnings / 0 errors.
- Headless run (`Godot_v4.7.2-stable_mono_win64.exe --headless --path . --quit-after 180`) loads the scene with no error lines.
- Launch the game normally for the user's playtest.

Playtest script for the user:

1. **Character.** Walk in all eight directions: the walk cycle loops,
   stops into idle, and the feet stay on the shadow line. No farmer
   anywhere.
2. **Two plots.** Stand between two plots and face one; the gold diamond
   and label should pick the one in front, not the nearer one behind.
   E plants/harvests exactly that plot.
3. **Villager vs plot.** Stand where a villager and a plot are both in
   range; facing the villager talks, facing the plot plants. The label
   changes with facing.
4. **Growing plot.** Face an empty plot with no corn: the label says so.
   Face a growing plot with a ready plot nearby: the ready one wins;
   with only the growing plot, it says "Growing…" and E reports it.
5. **Critter.** Approach a wild critter: red ring at the new 165 range;
   E strikes only it. Space does the same.
6. **T / G.** With a strange corn and a wild critter highlighted, T
   tames it. With fertiliser and a growing plot highlighted, G readies
   it.
7. **Highlight toggle.** V hides the ring/label; E still snaps. V shows
   it again.
8. **Corn.** Start with 1 corn: plant it. Harvest gives 2. Eat one
   (+25 energy, count drops, no seed appears). Plant the other.
   Buy corn (B / shop 1) for 10g; sell for 8g.
9. **Strange corn.** Get a strange corn from a critter/starbloom; plant
   it with Shift+E while holding normal corn. Harvest gives strange
   corn; sell 24g / tame / craft still work.
10. **Quests.** Mabel still takes 3 corn; Pip gives strange corn.
11. **Save/load.** Save, reload, counts are intact. Load a pre-change
    slot: its seeds appear as corn.

## Decisions left to the builder

- Exact score weights (the 70 front-bias and 25 stickiness are starting
  values; tune only if the first playtest shows flicker or bad picks).
- Marker pulse timing, line width and label font/offset.
- Whether to keep the run sheet extracted for later (not used now).
- Save-migration code shape (new DTO fields vs tolerant reader).
- Whether the old farmer PNGs are deleted or kept unused (delete unless
  something still references them).

## Risks

- **Target feel** is subjective; the first playtest may want a narrower
  or wider facing bias. Only tune after the user plays.
- **Feet/scale mismatch**: the pack pivot is (128,208), not the old
  256×512 contract. Verify the Android's feet sit on the shadow; adjust
  offset/scale if needed.
- **Foot slide**: 180 px/s vs ~172 px/s natural walk. If visible, set
  Speed to 172 or SpeedScale to 0.96.
- **Save migration** must not reject the user's existing slots.
- **Dirty working tree**: uncommitted edits are the current game state.
  Do not reset them.
- **Pack size**: 262 MB of ZIPs makes the local repo heavy. They are
  CC0 and can be removed later if needed.
- **Removing seeds** touches every UI line that mentions them; a grep
  for `seeds` / `Seeds` must come back clean except save-compat fields
  and the historical `make_iso_sprites.py`.
