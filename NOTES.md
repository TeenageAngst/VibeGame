# VibeGame fork — farm-expansion slice notes (2026-12-13)

Branch `farm-expansion`, 21 commits on top of `master` (`e67f933`).
This slice grows the farm and gives the player somewhere to build: a
20x20 field, a village west beyond the forest, free tilling, five
placeable buildings with a mouse-driven build mode, and save v3. The
owner played the slice and confirmed it working. No new art or videos
were made beyond the five placeholder building scenes.

## What changed

- **World:** the farm is 20x20 centred on the old 10x10. A forest
  corridor west (gx -13..-9) leads to a 7x10 village (gx -30..-24) with
  a dirt path and three static 2x2 village-home footprints. The mines
  and exotic gate are unchanged. `scripts/Main.World.cs`.
- **Tilling:** ordinary farm dirt can be tilled into a plot for 5
  energy (`IsTillableCell` / `TryTill`). Plots are runtime-created with
  grid positions; the starter six stay at rows 1-2, columns 0-2.
  `scripts/Main.Plots.cs`.
- **Buildings:** `BuildingCatalog` defines Well, Workshop, Coop,
  Blacksmith and Mini datacenter (footprint, solid mask, wood/stone/ore
  cost, scene path, placeholder interaction). `Main.Buildings.cs`
  handles validation, material spending, placement, demolition at half
  refund, and the save hooks. Only solid-mask cells block the player;
  yard cells reserve the ground. `scripts/BuildingCatalog.cs`,
  `scripts/Main.Buildings.cs`.
- **Build mode:** bottom-left palette, mouse-follow ghost, demolish
  tool and a status line. N opens; 1-5 picks; click places; right
  click / Esc cancels the tool; Esc closes the mode; X demolishes.
  WASD still moves and the world keeps ticking.
  `scripts/Main.BuildMode.cs`.
- **Targeting:** plots, NPCs, gather nodes, critters, buildings and
  bare dirt are one scored target list. A building highlights its whole
  footprint; bare dirt offers "till". `scripts/Main.Targeting.cs`,
  `scripts/Main.Highlight.cs`.
- **Save v3:** plots keep `Gx`/`Gy`; a `Buildings` list is added.
  Version-2 saves migrate: old indexed plots get the starter cells and
  the building list starts empty. `scripts/SaveData.cs`,
  `scripts/Main.Menu.Save.cs`.
- **Final review fixes:** a building saved over the scene spawn cell
  restores on load (the player-cell refusal is skipped only for
  restore), and build mode no longer reports success when
  `SpendMaterials` refuses.

## Left rough (not this slice)

- Buildings have no gameplay effect yet: interacting only prints
  "not yet operational".
- Building art is placeholder (simple sprite assemblies in the five
  scenes).
- No automated test suite; verification is `dotnet build`, a headless
  smoke run, and the owner playtest.

# VibeGame fork — fix/ui-pass slice notes (2026-12-09)

Branch `fix/ui-pass`, merged to fork master 2026-12-09 (see
PLAYTEST.md "fix/ui-pass" sections for the evidence). Darnell
playtested the wild-expansion branch himself and his top complaint
was the UI: too many text boxes, tiny font, hard to track what is
going on — "like dwarf fortress but worse." This slice is
presentation only: no gameplay or mechanic changes — same keys,
prices, recipes, ranges, quests, dialogue content. No images or
videos made in this slice (0).

## What changed

- One consolidated status bar (Main.cs `_Ready` rebuilds the scene
  HUD in code; the scene file is untouched): a single top-wide
  panel, four compact rows at 20–22px. Row A: title "Sunny Acres",
  area, Influence label + bar. Row B: energy, bag (gold / corn /
  strange corn / seeds / strange seeds), plots ready/growing. Row C:
  gathered resources + consumables. Row D: helper / hoe, swing.
  The old 10-row stack (Title, Energy, Area, Influence, bar,
  Resources, Helper, Status, Swing, Hint) and the permanent hint
  line are gone.
- One fading message feed (Main.Ui.cs `BuildMessageFeed` /
  `Flash`): top-right under the bar, at most 3 entries, 18px
  right-aligned with outline, 5s TTL fading over the last 1.5s.
  Every Flash in the game — gathers, sales, quests, tier unlocks —
  lands here. The old `_lastMessage` glued onto the status line is
  gone.
- Controls behind a help overlay on H (Main.Ui.cs
  `BuildHelpOverlay`): centred panel, full controls list, footer
  "H — close · Esc — close". Modal like the shop (owns keys,
  blocks movement, Esc closes before quitting). The only
  instructional text left on screen is a tiny "H — help"
  affordance, bottom-right, 16px at 60% opacity.
- Shop / craft / dialogue are distinct panels with clear headers
  and larger type: shop "Bram's Shop" + quote subtitle, craft
  "Crafting — Workbench" + quote subtitle, both 24px titles /
  20px body, centred; dialogue bottom-centre with a 22px name,
  20px text, and an in-panel "E — next line · Esc — close"
  footer. PanelStyle gained rounded corners (8) and content
  margins (16). The old shop-panel overlap with the HUD status
  line is gone — all three panels clear the bar.
- Influence label omits the tier name at tier 0 (it is "Sunny
  Acres", same as the title); the tier name appears from tier 1.
  The helper line is status only now ("Helper: none · Hoe:
  plain") — the how-to lives in the help overlay.

## Round-1 defect, fixed on the same branch before merge

The first playtest (ui5) showed the bar and the shop/craft panels
wider than the 1280px viewport: row C ran off the right edge and
dragged the whole panel (and the Influence bar) with it, and the
shop/craft bag lines were cut after "Ore:". Cause: HBox rows do
not wrap or shrink, and a panel sizes to its widest child. Fix:
bar split from three rows into four with a shorter helper line;
shop gold line split in two, craft bag line in three; shop/craft/
help panels shifted down to clear the taller bar. Re-playtest
(ui5b) passed all 5 checks — all four rows and all split bag
lines fully inside the window, Influence bar track ending 18px
inside the right edge, no panel overlapping the bar.

## Left rough (not this slice)

- NPC name tags float well above their sprites and can render on
  top of the translucent status bar when an NPC walks near the top
  of the screen — pre-existing cosmetic.
- The feed sits top-right under the bar; at wider windows it stays
  pinned to the right edge, which is fine, but it has no panel
  background — it relies on the text outline to read over the
  world. Fine at 1280x720; re-check if the art gets busier.
- The window-close SIGSEGV under llvmpipe persists (known VM
  teardown artifact; Esc quits clean, exit 0). Still needs a real
  Windows check, like before.

# VibeGame fork — feat/villagers slice notes (2026-12-09)

Branch `feat/villagers`, merged to fork master 2026-12-09 (see
PLAYTEST.md "feat/villagers" section for the evidence). Spreads the
three villagers' homes apart so they stop intercepting each other,
and gives each one a simple quest / memory — one fetch quest per
NPC, paid on talk, with a memory line after it is done. No images
or videos made in this slice (0).

## New homes (Main.Npcs.cs `BuildNpcs`)

- Mabel (elder farmer): grid (-2,-1), by the house. HomeRect
  (-3..-1, -2..0).
- Bram (shopkeeper): grid (5,3), unchanged — his old shop spot
  east of the plots. HomeRect (4..6, 2..4).
- Pip (gardener): grid (4,6), by the grove gate, two cells east of
  the gate mouth (1..2,7). HomeRect (3..5, 5..7).
- Homes are 500+px apart in world space (talk range is 150px,
  wander is ±70px), so standing at one villager can no longer put a
  neighbour in talk range. All patches sit inside the farm rect,
  clear of plots (gx <= 2), corridors, and fences; the gate cells
  (1,7),(2,7) are not in Pip's patch. The talk-range hint was
  re-checked at each new home: each villager answers only for
  themselves now.

## The quest / memory system (state: `_mabelQuest`, `_pipQuest`,
## `_bramQuest`; 0 = not offered, 1 = offered/active, 2 = done)

No friendship meter, no quest-log UI. Delivery is automatic on
talk: the first talk is the offer, the next talk while carrying the
goods is the delivery (the completion check runs before the offer,
so a first talk with goods in hand does not auto-complete). The
quest line sits second in dialogue, after the opener. Every reward
is deliberately better than the plain sale, so a quest is never a
loss — it is a reason to talk, not a tax.

- **Mabel — bring 3 corn, reward 30g** (shop food price is 10g
  each, so delivery beats selling at 8g). Offered on first talk.
  Delivery flash: `Mabel beams: "Three good corn — the pantry's
  full, dear." +30g.` Memory line after done: "You brought the
  corn — the pantry's full, dear. This farm feeds us because you
  feed it." She also has a tier-2 opener (Influence >= 50): "The
  farm hums different now — deeper, like a held breath. Whatever
  you're growing, dear, it's listening back."
- **Pip — bring 2 berries, reward 1 strange seed.** Same
  talk-delivery pattern. Delivery flash: `Pip grins: "Fine
  cuttings, these. Here's the strange seed I saved." +1 strange
  seed.` Memory line after done: "Those berries made fine
  cuttings, thanks. The grove remembers kindness, and so do I."
- **Bram — sell him the first strange corn, reward +10g bonus
  (35g total vs 25g).** Offered on first shop open (shop message:
  `Bram: "First strange corn of the season — sell me one and
  I'll pay 10g over the rate."`). Completion runs through the
  shared helper `BramStrangeCornBonus()` (Main.cs), called from
  BOTH sale paths — Q (`TrySell`) and shop S (`ShopSell`) — so
  either completes it; flipping the quest to done is also how Bram
  "remembers". The shop item list is now dynamic (`ShopItemsText()`
  in Main.Shop.cs, rebuilt on every `UpdateShopUi`): quest active
  shows `Bram wants: 1 strange corn (sell with S) — pays 10g
  extra.`; done shows `Bram remembers your first strange corn.`
  Lines are kept short because the 660px shop panel labels do not
  wrap.

## Why this shape

- One quest per NPC, each reusing an existing system (gather, sell,
  Influence, crafting) and existing UI (dialogue panel, shop panel,
  flash messages) — no new art, no new input system, no new panel.
- The memory is the quest state itself: a completed quest swaps its
  dialogue line (Mabel, Pip) or its shop line (Bram) permanently,
  so the NPC "remembers" without a second system.
- Bram's quest is a sale, not a handover, because his whole role
  is the shop — asking him to take corn by hand would bypass the
  economy the shop exists for. The shared bonus helper exists so
  the Q and S sale paths cannot drift apart.

## Tradeoffs

- Delivery is automatic on talk, not a choice: if you walk up to
  Mabel carrying 3 corn, the quest completes whether or not you
  meant to. That is the documented quest contract (offer first,
  deliver on the next talk), and the reward always beats selling,
  so the failure mode is a free 30g, not a loss.
- The quest state lives only in the run — there is no save system,
  so quests reset on a fresh game, like everything else.
- Bram's quest can only complete once, by design: it is the
  *first* strange corn of the season, and the +10g is a one-off
  bonus, not a standing price change.

## Open questions for Darnell / slice 4

- Are the rewards right? Mabel's 30g and Bram's +10g are small
  nudges; Pip's strange seed is the valuable one (a whole exotic
  cycle). If quests should stay minor, this is the shape. If they
  should grow into a real quest chain, the next slice needs a
  quest-log UI — deliberately not built here.
- Should a second quest per NPC exist (e.g. Mabel at tier 2, Pip
  after the gate opens)? The hooks are there (`_mabelQuest == 2`
  is a stable "done" state to branch from).
- The helper now harvests strange corn too (it uses the same
  harvest path) — confirmed in run 2. Is that intended, or should
  the helper stick to plain corn?

## Deliberately not done

- No friendship meter, no quest-log UI, no new art, no new input
  system, no change to gather/swing ranges (slice 4), no stone
  recipe (slice 4), no decor-vs-gatherable starbloom distinction
  (slice 4), no HUD redesign (craft panel overflow at 1280x720
  and long-flash truncation are pre-existing).
- No change to critter wander, respawn, growth time, prices, or
  Influence tuning.

## Playtest tooling lessons (for the next slice)

- **VM restart mid-playtest (2026-12-09, ~19:15).** Xvfb:99 and
  the game died between screenshots; xdotool/scrot vanished from
  /usr/bin (they were apt-installed outside the home directory,
  which does not survive a restart). The game has no save system,
  so run-1 progress was lost. Reinstalled via apt (a concurrent
  apt process held the dpkg lock at first — wait and retry), Xvfb
  relaunched, and the remaining items were verified in a fresh
  run 2. Run 1's log was preserved as `playtest/vill3-godot-run1.log`
  before relaunching; run 2's as `vill3-godot-run2.log`.
- **The purple bird by the showcase plant is decor, not a
  critter.** `AddShowcaseSprite(world, _texAnimalStrange, 5, 0)` —
  a static art showcase. The real thicket critter is the small
  dark polygon blob (~24 screen px) at its home (3,0), often
  hidden behind the showcase sprites. Swinging at the bird wastes
  swings; look for the blob.
- **Screenshot capture race, again.** A screenshot taken
  immediately after E can show no dialogue panel while the log
  proves the dialogue opened (run 1 vill3-30, run 2 vill3b-30).
  The panel renders a frame later; trust the log + the following
  screenshot, and add a short sleep after E before screenshotting
  a dialogue.
- **Corridor mouths pin the player at convex corners** (known):
  slide along the edge to change gy, then push through; the
  Down+Right diagonal works for the forest exit, Up/Right pairs
  for the grove gate.

## Next steps

- Slice 4: ranges, stone recipe, decor-vs-gatherable starblooms
  (per the task's standing list).
- Still untested on a real machine: feel at real frame rates
  (swing range, critter wander, Influence tiers 2–3 tint), the
  window-close quit on Windows, and whether the quest rewards feel
  right in a full play session rather than a grind.

# VibeGame fork — feat/tier2 slice notes (2026-12-09)

Branch `feat/tier2`, merged to fork master 2026-12-09 (see
PLAYTEST.md "feat/tier2" section for the evidence). Gives Influence
tier 2 (50) its first real gameplay unlock. No images or videos made
in this slice (0).

## The unlock: starlight preserves (recipe 4)

- New recipe, craft panel key 4: 1 strange corn + 2 berries → 1
  starlight preserves. Press F to eat: restores energy to full (100).
  Preserves are eaten before hearty meals (F fallback: preserves
  first, then meal).
- Locked until Influence tier 2 (50): the panel shows "4 ??? the farm
  must change first (Influence 50)" and pressing 4 is refused ("The
  farm hasn't changed enough yet — reach Influence 50."), nothing
  charged.
- The tier-2 tier-up flash announces it: "Shadows linger a little
  longer here now. New recipe: starlight preserves (craft with C,
  key 4)."
- Pip gets a tier-2 dialogue line pointing at it: "The strange corn
  keeps now — mash it with berries and it glows like bottled dusk.
  Eat it when you're dead on your feet."

## Why a recipe, and why this one

- One unlock, not every possible unlock. A recipe reuses the tested
  crafting panel + the F-eat path, so it needs no new UI, art, or
  input scheme — and it is fully verifiable in screenshots (locked
  line → unlocked line → craft → count → F-eat energy jump).
- Thematic: the village learns to keep the strange crop — the farm
  reflecting the exotic influence, not a new system bolted on.
- Cost is meaningful: strange corn is the scarce exotic resource (one
  kill + one grow cycle per corn, or 25g a sale), so preserves are a
  deliberate spend, not a free full heal. Berries keep the forest
  gathering loop relevant at tier 2.
- It does not touch stone (slice 4's job), ranges (feel work), or add
  a quest system.

## Tier 3 (75): stays flavour

- No cheap tier-3 hook was obvious that wouldn't dilute tier 2's
  moment or pre-empt slice 3/4 work. Tier 3 remains tint + title
  only. Documented here so the next slice can decide with a clean
  slate.

## What changed (code)

- `scripts/Influence.cs`: `PreservesTier = 2` const.
- `scripts/Main.Crafting.cs`: `CraftItemsText()` line 4 (locked /
  unlocked), `CraftRecipe` case 4 with tier gate (refused, not
  charged) + cost check, `UpdateCraftUi` Preserves line, `TryEatMeal`
  eats preserves first (full restore) then meals (+60).
- `scripts/Main.cs`: `_preserves` field; `Key4` → `CraftRecipe(4)`;
  tier-2 flash announces the unlock; hint "F meal" → "F eat".
- `scripts/Main.Ui.cs`: resources line adds `Preserves:
  {_preserves}`; craft hint is tier-dependent ("1 / 2 / 3 / 4 craft"
  when unlocked).
- `scripts/Main.Npcs.cs`: Pip tier-2 line.

## Behaviour notes

- The craft panel overflows the right screen edge at 1280x720 (long
  bag line) — check `split1-69-craft-open.png`; appears pre-existing,
  not introduced by this slice (the panel was already wide with 3
  recipes; line 4 makes it longer).
- Long status flashes run past the HUD panel's right edge (the tier-2
  flash is truncated on screen; full text is in the log).
  Pre-existing HUD width behaviour.
- E-priority (NPC > plot > gather) plus NPCs clustering near plots
  still makes harvesting fiddly; the mines E-sweep still drifts out
  of the mines into the farm and can accidentally plant a seed or
  open Bram's shop with stray E taps (playtest tooling behaviour,
  not a game bug).
- A service restart mid-playtest (2026-12-09, during the third ore
  gather) killed Xvfb and the game; the game has no save system, so
  session 1's state was lost. Code on disk was unaffected. Session
  1's tier-2 unlock evidence stands; session 2 re-verified the
  remaining regression items from a fresh game.
- The helper harvests both ready plots within one 12s window (two
  `[helper]` log lines); the 10s timer is per-harvest-cycle, not
  per-plot — the helper cleared 2 plots in 12s.
- Hoe bonus applies to exotic harvests too (1 strange seed → 2
  strange corn).

## Deliberately not done

- No stone recipe (slice 4's job). No quest system. No tier-3 hook.
  No range/feel tuning. No new art.

# VibeGame fork — refactor/split-main slice notes (2026-12-09)

Branch `refactor/split-main`, merged to fork master 2026-12-09 (see
PLAYTEST.md "refactor/split-main" section for the evidence). No gameplay,
balance, key, price, or range changes — behaviour is identical by design
and by playtest. No images or videos made in this slice.

## Why a partial-class split

`scripts/Main.cs` was 2163 lines carrying every system in one file, all
sharing one mutable game state (inventory, energy, gold, Influence).
A full node-per-system refactor would have needed shared-state wiring
for every cross-system call (helper harvests plots, shop sells
inventory, dialogue reads Influence tier) — wiring that itself risks
behaviour change. So this slice splits by **partial class per system**
(all files `public partial class Main : Node2D` in namespace `VibeGame`)
plus two genuinely separate real classes for pure logic. A full
node-per-system refactor remains a possible later step.

## New file layout (`scripts/`)

| File | Lines | Contents |
|---|---|---|
| `Main.cs` | 478 | All state fields + tuning constants; `_Ready`, `_PhysicsProcess`, `_UnhandledInput`, `HandleMove`; economy actions (`TryEat`, `TrySell`, `TryBuySeed`); `SpendEnergy`, `Flash`, `AddInfluence` |
| `Main.Plots.cs` | 237 | `Plot`/`PlotState`/`CropKind`, `PlotGrids`, `BuildPlots`, growth, plant/harvest, visuals |
| `Main.Critters.cs` | 356 | `Critter`, wander, swing, tame, helper |
| `Main.Npcs.cs` | 245 | `Npc`, wander, talk range, tier-conditional dialogue, dialogue panel |
| `Main.Shop.cs` | 118 | Bram's shop buy/sell |
| `Main.Crafting.cs` | 173 | Workbench, meal/fertiliser/hoe, F/G |
| `Main.Gathering.cs` | 121 | `GatherNode`, gather/respawn |
| `Main.World.cs` | 366 | `GroundTile`, area rects, ground/fences/gate/decor, walkable union + clamp, area readout, Influence tint pass |
| `Main.Ui.cs` | 66 | HUD refresh, panel style |
| `IsoGrid.cs` | 63 | Isometric grid math + rect clamp helpers (new real class) |
| `Influence.cs` | 48 | Tier/name/message/tint lookups + `Max`/`PerExoticHarvest`/`GateTier` consts (new real class) |

Total 2271 lines vs the original 2163 — the extra lines are file
headers, wrappers, and the two new files. Every moved method (70+)
exists exactly once across the files; no unqualified references to
`GridToWorld`/`WorldToGrid`/`TileOffset`/`ClampToRect`/`ContainsGridPoint`
or the `Influence*` helpers remain outside `IsoGrid.cs`/`Influence.cs`.
Call sites use qualified names (`IsoGrid.GridToWorld(`, `Influence.Tier(`,
etc.).

## What stayed in Main.cs and why

All mutable state fields and tuning constants stayed in `Main.cs`
(they are the shared state every system reads and writes), plus the
Godot lifecycle (`_Ready`, `_PhysicsProcess`, `_UnhandledInput`),
movement, and the three economy actions (`TryEat`/`TrySell`/`TryBuySeed`)
that sit closest to the input/hint loop. Nothing was split out that
would have needed a new shared-state channel.

## Behaviour-risk notes

- The split is mechanical: methods moved verbatim; only the helper
  declarations were touched (the 10 pure helpers were deleted from
  `Main.cs` once `IsoGrid`/`Influence` owned them). No logic edits.
- Playtest found **zero behaviour differences** (full loop re-verified,
  see PLAYTEST.md): every message, price, range, cooldown, and
  Influence number matched the pre-split game exactly.
- One verification mishap, not a game issue: a relaunch for the Esc-quit
  exit-code check was run without `dotnet` on PATH, so Godot could not
  load the .NET runtime and aborted (exit 134, signal 11 at startup).
  Relaunched with `DOTNET_ROOT="$HOME/.dotnet"` on PATH, Esc quit exits
  0 as before.

## Pre-existing rough edges confirmed again in this slice (not regressions)

- Corridor mouths are 2 cells wide and the nearest-point clamp pins the
  player at convex corners: entering the forest, mines, and grove
  corridors repeatedly took slide-along-the-edge + re-approach
  manoeuvres. The grove entry took ~10 attempts from the farm's south
  edge before the long west slide + south probe found the mouth.
- Gather/swing ranges (140px/120px) still feel tight: several E presses
  and swings missed at apparent ~140–180px; the thicket critter took
  ~15 swings across two kills, mostly knockback + wander pushing it just
  out of range, and it hides behind the exotic-plant sprite at its home.
- Wood nodes are the flat plank platforms (`_texPlanks`), not the green
  hay-bale stacks (those are berries nodes/decor) — easy to chase the
  wrong sprite; the ore node is the crate *with* the yellow sack, while
  the grey hay-bale stacks are stone nodes and one decor bale.
- The craft/shop panels overlap the HUD while open (pre-existing).
- E priority is NPC (150px) → plot (140px) → gather node, so standing
  near both a villager and a plot talks to the villager — but the NPCs
  cluster and wander, so reaching a *specific* NPC (Pip) took several
  tries; Mabel's and Bram's shop kept intercepting.
- Game time runs noticeably faster than real time under llvmpipe (a
  5s crop was Ready ~4s after planting), which once made a fertiliser
  G-test inconclusive — the clean retest (G 0.3s after planting) proved
  the instant-ready effect.
- The helper can harvest a ready exotic plot before the player reaches
  it (observed: Influence 20→30 and strange corn 1→3 via helper
  harvest, hoe +1 applying). That is correct behaviour, just worth
  knowing when reading the status line.

# VibeGame fork — fix/feel slice notes (2026-12-09)

Branch `fix/feel`, merged to fork master 2026-12-09. Last slice of the
second build-out. All changes in `scripts/*.cs` only (96 insertions,
27 deletions, 8 files); no new art, no images or videos made in this
slice. **This slice's playtest was stopped early at Darnell's
direction** (15:41 EST, coordinator closed, Godot + Xvfb stopped
mid-run), so verification below is partial — see "What the stopped
playtest did and did not prove". The coordinator's own completion
handoff arrived with no result (cancelled), so these notes are written
from the diff, the log, and the screenshots, not from a coordinator
report.

## What changed

1. **Reach tuning.** Swing range 120px → 145px. One shared
   `InteractRange` of 165px (was 140px) for every "am I close enough
   to touch it" check: plots (E), gather nodes (E), fertilising (G),
   taming (T). Talk range stays its own 150px and E still checks the
   NPC first, so a villager within 150px wins over a plot; only past
   150px does the plot take over. Plots are 143px apart, so 165px
   reaches a neighbouring plot from a plot centre — but the nearest
   plot wins, and the plot underfoot is ~0px away, so standing on a
   plot always picks that plot. No dead zone between plots any more.
2. **Stone's use: the stone mill (recipe 5).** 2 stone + 2 wood,
   one-time (a second mill is refused, not charged). Ordinary corn
   sells for +2g forever; strange corn is never milled. Both sell
   paths (Q and the shop's S) share `CornSellPrice()`, so the shop
   label shows the live corn price. Craft panel line 5, HUD hint
   ("1 / 2 / 3 / 5 craft", "1 / 2 / 3 / 4 / 5" at tier 2+), and a
   Mill line in the craft panel's bag readout.
3. **Decor starblooms can no longer read as gatherable.**
   Gatherable starblooms stay full-size and full-bright; decor ones
   are now 0.6x scale and dimmed to a dull grey-violet
   (0.4, 0.35, 0.55). Before this the dim was only (0.7, 0.6, 0.9)
   at full size, which read as identical at 0.75 zoom — the
   confusion the playtests kept tripping over.

## What the stopped playtest did and did not prove

Verified in the `feel4` run (392 screenshots, log
`playtest/feel4-godot.log`): stone gathering (`feel4-115`,
`feel4-124`–`127`, "Gathered stone." in the HUD); stone mill
crafted (log "[craft] Crafted stone mill. Corn now sells +2g.",
`feel4-133`/`152`/`358`); Bram's quest done in the same run
("[quest] Bram's quest done: first strange corn sold (+10g bonus).",
sold for 35g, gold 48g); the farm loop at Influence 30 with the
villagers visibly spread apart (`feel4-392`: Pip by the plots,
Bram east of them, no knot); fenced south-area ground in the Mines
(`feel4-361`: player at the fence, "Gathered stone.").

NOT verified, because the run was stopped early: a full end-to-end
regression of the 165px range (the E-priority edge case at spawn —
NPC at 150px vs plot at 165px — was not exercised); a decor-vs-
gatherable starbloom side-by-side in the grove itself (no grove
screenshot pair in this run); the exotic grove south-edge pin
specifically (the south screenshots are the Mines, not the grove).
These are the things Darnell's own playtest should cover, along
with the standing real-machine checks (feel at real frame rates,
window-close quit on Windows).

## Corrections needed — none found in the code from this run

No game bug surfaced in the stopped playtest. The log's 13 ERROR
lines are environment/teardown noise, not game errors: a Vulkan
`VK_KHR_surface` extension missing at startup under llvmpipe (the
game still ran), plus the usual exit-time unreferenced-static-string
/ thread-destroyed / RID-leak / PagedAllocator lines — the same VM
teardown artifact as every earlier slice. The window-close SIGSEGV
question still stands for a real Windows machine, unchanged.
The corrections this slice makes (ranges, the mill, the decor
blooms) are themselves the corrections owed from the earlier
playtests; nothing in this run added a new one.

## Deliberately not done

- No new art, images, or videos. No change to prices (other than
  the mill's +2g on corn), Influence tuning, growth time, critter
  or gather behaviour, or the map.
- No full regression pass — stopped early by direction, see above.

---

# VibeGame fork — feat/loop slice notes (2026-12-09) — FINAL EXPANSION SUMMARY

Branch `feat/loop`, merged to fork master 2026-12-09 (see PLAYTEST.md
"feat/loop" section for the evidence). All changes in `scripts/Main.cs`
only; scene/project files untouched. No images or videos made in this
slice. This is the last slice of the wild expansion, so this note also
summarises the whole expansion (slices 1–5) below.

## Crafting (C panel)

Press **C** to open a small workbench panel (modal, same shape as
Bram's shop: labels only, movement blocked, Esc closes, keys 1/2/3
craft). Three recipes, all from resources the player already gathers:

1. **Hearty meal — 1 corn + 2 berries.** Press **F** to eat it:
   +60 energy (raw corn via R is +25). Crafted, then eaten, in the
   playtest: Energy 25 → 85, Meals 1 → 0.
2. **Strange fertiliser — 1 strange corn + 1 ore.** Press **G** near a
   growing plot: that plot becomes Ready instantly. Crafted, then used,
   in the playtest: "Strange fertiliser! The crop ripens all at once.",
   Fertiliser 1 → 0, plot Ready the same second.
3. **Sturdy hoe — 2 ore + 3 wood, one-time.** Every harvest yields +1
   (normal and strange corn) from then on. A second attempt is refused
   ("You already have the sturdy hoe.") and nothing is charged.

Refusals never consume ingredients ("Strange fertiliser needs 1 strange
corn and 1 ore."). Bram does NOT sell tools — he stays a seed/food
shop; crafting is the player's own workbench. That was the slice-4 open
question, decided here: the shop gives gatherables a gold floor, the
workbench gives them a use.

## Automation (tame a critter)

Press **T** near a living wild critter while carrying ≥1 strange corn
(consumes 1). One helper at a time. The tamed critter (tinted gold) walks
to the nearest ready plot and harvests it, at most once per 10s
(cooldown), at 120 px/s; exotic harvests still give Influence and the
hoe bonus applies. It drifts home between runs and cannot be hit by
Space swings. Status shows in a new HUD line ("Helper: tamed thicket
critter — harvests ready plots (every 10s) · Hoe: plain").

Verified in the playtest: tamed the thicket critter with the last
strange corn ("The thicket critter eats the strange corn... and stays."),
planted a corn, waited without pressing E, and the log/HUD confirmed
"Your helper harvested corn." (Bag 0 → 1, plots empty). Space swung at
the tamed critter at ~80px range and correctly missed ("Swung at empty
air.", Critters still 4/4 alive).

## Keys added (no conflicts)

C craft panel, F eat meal, G fertilise, T tame. Esc order is now
shop → craft → dialogue → quit. Movement is blocked while the shop OR
the craft panel is open. The HUD gains a Helper line and Meals/
Fertiliser counts on the Resources line; the hint line lists C/F/G/T.
Everything still fits at 1280x720 without clipping.

## What this slice also closed (slice 4 leftovers)

- **Influence tier-1+ dialogue, verified.** Grew exotic corn to
  Influence 30 ("Something stirs", gate message "The way south stands
  open now — the exotic grove awaits."). Mabel's tier-1 opener
  ("The farm hums at dusk now — I feel it in my knees...") and Pip's
  third line ("See? The gate stands open. Mind the starling...") both
  screenshot-verified. (Cycle 3's strange seed was bought from Bram
  for 30g after selling corn + strange corn — the shop's strange-seed
  price is the fallback when a critter hunt fails.)
- **E-priority away from spawn, verified.** Standing at the plots with
  Mabel in range, E opened her dialogue instead of interacting with
  the plot.
- **Berries gathered individually** (forest green hay bales, node
  regrow 20s game time ≈ 65s real under llvmpipe) and **ore gathered**
  (mines crate) — both were owed from slice 3.
- Stone gathering is STILL unverified (stone nodes are grey hay bales
  in the mines and read as decor/crates; E gave "Nothing to gather
  here." in slice 5 session 1). Stone has no use in any recipe, so
  this is a playtest gap, not a gameplay gap.

## Whole-expansion summary (slices 1–5)

| Slice | Branch | What it added |
|---|---|---|
| 1 rough edges | `fix/rough-edges` | 10x10 ground + clamp + fence ring, plot readability (dark soil + diamond outline), swing ring + range 95→120px, Esc quit, HUD split + Influence bar, E radius 120→140px |
| 2 art | `art/pass` | 8 cleaned placeholder sprites (3 villagers, exotic plant, strange animal, 3 ground tiles), showcase wiring only |
| 3 biomes | `feat/map-biomes` | Forest (wood, berries, mossback), Mines (stone, ore, pebbleback), Exotic grove (starblooms, starling) gated at Influence 25; Area HUD readout; gate message + gate sprites |
| 4 NPCs | `feat/npcs` | Mabel / Bram / Pip with names, wander, tier-conditional dialogue, E-priority (NPC > plot > gather), Bram's shop (seeds/food buy, everything sell) |
| 5 loop | `feat/loop` | Crafting (meal / fertiliser / hoe), tamed-critter automation, HUD Helper line |

The loop now closes: farm → sell → buy seed → plant → harvest → eat
(or craft a meal) → gather wood/berries/ore → craft fertiliser/hoe →
tame a critter → it harvests for you → exotic corn → Influence → the
gate opens → the grove's starblooms feed the strange-seed chain without
a critter kill. Gold is the bridge (shop prices), Influence is the
progression (tiers + gate), and the helper is the first automation.

## Placeholder art list (whole expansion)

- Kenney CC0 isometric miniature farm pack
  (`art/_packs/kenney-isometric-miniature-farm/Isometric/`) — base
  style, all ground/plot/home/fence/corn sprites.
- Cleaned generated placeholders (`art/_generated/clean/`, 256x512
  RGBA, cleanup script `art/_generated/cleanup.py`): villager-1/2/3
  (now real NPCs), exotic-plant (showcase by the thicket + grove
  starbloom gatherables), animal-strange (starling critter in the
  grove + showcase bird by the thicket), ground-forest / ground-mine /
  ground-exotic (biome floors).
- Polygon blobs (no sprite): thicket critter (dark purple), mossback
  (green), pebbleback (grey), player (yellow). The starling is the
  only critter with a real sprite.
- Deliberately still placeholders: forest bushes are green-tinted hay
  bales, mine stone is grey hay bales, the ore node is a crate, the
  purple bird by the thicket is a decor showcase using the starling
  sprite (it is NOT a critter — swings at it always miss).

## Tradeoffs (whole expansion)

- One file carries everything: `scripts/Main.cs` is now ~2,000 lines
  with all systems in one class. It was the right call for a wild
  expansion (no cross-file wiring to get wrong), but the next real
  step — quests, more automation, a second helper — wants a split
  (plots / critters / NPCs / shop / crafting as separate nodes or
  classes) before it grows further.
- No collision anywhere: the clamp is the only boundary, NPCs and
  critters have no physics bodies, the player walks through villagers
  and bushes. It reads fine at this scale; a real blocking system is
  a separate slice.
- Gather/swing ranges (140px / 120px world = 105 / 90 screen px at
  0.75 zoom) still feel tight — targets that look close are often
  just out of range. Left as-is across all slices; a tuning pass may
  widen both, but it changes the feel of every E/Space interaction,
  so it is Darnell's call.
- The helper is deliberately weak: one critter, one plot per 10s,
  walks at 120 px/s. It is a first automation hook, not a farmhand
  army — the point is to prove the loop, not to remove the player
  from it.
- The shop's strange-seed price (30g) vs strange-corn sell (25g)
  means a player can always convert a harvest back into a seed at a
  5g loss. That is the intended fallback (it saved the tier-1 run
  when the critter hunt stalled), but it also means strange seeds
  are never truly scarce once you can sell strange corn.

## Open questions for Darnell

- NPC homes: the three villagers still cluster into one knot east of
  the plots (homes one cell apart). Spread them out (Mabel by the
  home, Pip by the grove gate) or keep the village knot?
- The helper: one tamed critter, or should more be tameable (a second
  for gold, or a starling for the grove)? And should a tamed critter
  ever leave / need feeding again, or is one strange corn forever?
- Crafting: three recipes is the set. A fourth (wood + stone → ?)
  would need a reason — a fence, a second plot row, a scarecrow?
  Stone still has no use; either it gets one or it stays sell-only.
- Influence tiers 2–3 (50/75) have flavour lines and tints but no
  gameplay consequence yet ("the village will notice" is still a
  promise). What should tier 2 unlock — a new NPC line, a new area,
  a new recipe?
- The exotic grove is open now (tier 1). Should its starblooms feed
  a recipe of their own, or stay a strange-seed source?
- Swing/gather ranges: widen them ~20–30px, or keep the tight feel?
- Window-close still segfaults under llvmpipe in this VM (Esc quit
  is clean, exit 0). Needs one clean-quit check on a real machine.

## Deliberately not done (whole expansion)

- No new art, images, or videos in this slice (0 made). All sprites
  are the art/pass placeholders or Kenney pack tiles.
- No NPC schedules, quests, gifts, or friendship meters.
- No collision, facing/directional combat, minimap, fast travel,
  pause menu, or settings.
- No second helper, no helper feeding/upkeep, no automation beyond
  harvest (the helper does not plant, gather, or sell).
- No change to prices, Influence tuning, growth time (5s), critter
  or gather behaviour, or the map — except the E-priority `if` and
  modal input gating that slice 4 already introduced.
- No push, no remote, no GitHub fork: everything is local in
  `~/workspace/vibegame-fork` on branch `feat/loop`, merged to fork
  master locally.

## Next steps

- Darnell's call on the questions above; the most load-bearing are
  the NPC spread, the tier-2 unlock, and the range tuning.
- If the helper grows: split `Main.cs` first (critters/NPCs/shop/
  crafting), then add a second helper type.
- Small fixes owed: visual distinction for decor vs gatherable
  starblooms; stone-gather verification (find the grey hay bales in
  the mines and press E); exotic grove south-edge pin test; one
  clean-quit check on a real machine.
- Playtest tooling lessons that still stand: drive interactively
  (screenshot → read → steer) for anything involving a wandering
  NPC/critter; use the HUD hint as the sensor ("E talk to X"); the
  camera follows the player, so read a critter's offset from the
  player icon, not its absolute screen position; `scrot` does not
  overwrite; `pgrep -f` self-matches; Godot stdout is block-buffered,
  so log markers are reliable only in the final log.

---

# VibeGame fork — feat/npcs slice notes (2026-12-09)

Branch `feat/npcs`, merged to fork master 2026-12-09 (see PLAYTEST.md
"feat/npcs" section for the evidence). Files changed: `scripts/Main.cs`
and `README.md` (controls section). No images or videos made; the three
villager sprites are the cleaned art/pass placeholders
(`art/_generated/clean/villager-*.png`, verified on disk, 256x512 RGBA).

## NPCs

Three villagers in the farm area, east of the plots, with floating name
tags above their heads (20px, cream on black outline):

- **Mabel — elder farmer** (villager-1: straw hat, red apron). Home grid
  (4,3). Comments on the farm changing: her opener is the tier-0 line
  ("Sixty years I've tilled this dirt and it never once hummed...") and
  switches to the tier-1+ line ("The farm hums at dusk now — I feel it
  in my knees...") once Influence reaches 25.
- **Bram — shopkeeper** (villager-2: blue vest, coin purse). Home grid
  (5,3). Talking to him opens the shop panel (see below), not a
  dialogue.
- **Pip — gardener** (villager-3: green tunic, watering can). Home grid
  (5,4). Gives the exotic-grove hint: the way south only opens when the
  farm itself changes; starblooms fold into strange seeds. A third line
  appears only at Influence tier 1+ ("See? The gate stands open. Mind
  the starling...").

All three wander slowly (25 px/s, ±70px pick radius, new target every
2–4s, same shape as the critter wander) inside a ±1-cell home patch,
clamped every frame to the farm rect AND the home patch
(`ClampNpcPosition`). The patches never reach the plots (gx <= 2), the
corridors, or a fence, so NPCs cannot walk through a fence or off the
map. In practice the three home patches overlap heavily (homes one cell
apart), so the villagers cluster and drift through each other — they
read as a little village knot, not three spread-out posts.

## Dialogue

- Walk up and press **E**. Talk range is **150px** (a little wider than
  the 140px plot/gather radius).
- **E priority: nearest NPC in talk range first, then nearest plot,
  then nearest gather node.** At spawn both plot (2,2) (128px) and
  Mabel (143px) are in range, and E talks to Mabel — verified in
  playtest run 2. The both-in-range case was only exercised at spawn;
  the priority is one `if` in `_UnhandledInput`, not a separate system.
- Dialogue shows in a bottom-left panel: name + role in gold, line in
  white, 18px, word-wrapped. **E** advances to the next line; after the
  last line E closes the panel. **Esc** closes the panel (does not quit
  the game). Walking more than 220px from the NPC closes it too.
- While a dialogue is open, E/Q/B/R/Space do nothing; movement still
  works (that is how walk-away closing works). The HUD hint line shows
  the live state: "E talk to Mabel (elder farmer) · ..." when one is
  near, "E next line · Esc close · walk away to end the chat" while
  talking.
- Dialogue lines are computed at talk time (`DialogueLines`) so they
  can react to Influence tier — no stored line state beyond the index.
- Every talk / line / shop transaction is also `GD.Print`ed with an
  `[npc]` / `[shop]` tag, so the log is checkable without screenshots.

## Shop (Bram)

Talking to Bram opens a centred panel (labels only — no buttons, so
nothing ever takes input focus from `_UnhandledInput`):

- **1 — Corn seed, 5g.** **2 — Strange seed, 30g.** **3 — Corn (food),
  10g.** Prices chosen so there is no arbitrage: shop corn (10g) costs
  more than the Q sell price (8g); a strange seed (30g) costs more than
  the strange-corn sell price (25g).
- **S — Sell.** Priority mirrors Q: corn 8g, then strange corn 25g,
  then gatherables — wood 3g, berries 2g, stone 3g, ore 6g. This is
  what gives gathered resources a gold value at all; before this slice
  they were counters only.
- A gold/bag line updates live in the panel, plus a green message line
  for the last transaction ("Bought a corn for 10g.", "Not enough gold
  for a strange seed (30g).").
- **While the shop is open it owns every key.** 1/2/3 buy, S sells, Esc
  closes. Q/B/R/E/Space do nothing, and movement is blocked
  (`HandleMove` returns early with zero velocity). Esc closes the shop
  instead of quitting the game. Closing the shop returns to normal play
  immediately — verified by planting right after closing.

## Key-conflict decisions

- E was already plant/harvest/gather. NPC talk takes priority over
  plots/gather (see above) because a villager is the rarer, more
  deliberate interaction; a plot is always there to come back to.
- S as the shop sell key reuses the WASD down key, which is safe only
  because movement is blocked while the shop is open. If the shop ever
  stops blocking movement, S must change.
- Number keys 1/2/3 are free in the farm game (nothing else uses them),
  so the shop owns them only while open.
- Esc is now three-way by modal state: shop open → close shop;
  dialogue open → close dialogue; neither → quit. The order in
  `_UnhandledInput` is shop first, then dialogue, then quit.

## Bug found by this playtest (script-side, not game code)

- Run 1 (blind script `npc4-drive.sh`) died halfway: after Mabel's
  dialogue was closed by E, the script pressed E again expecting a
  re-talk, but Mabel had wandered out of range, so nothing opened and
  the next Esc quit the game. Everything after that ran against a dead
  window. Two lessons, both now in the playtest section: (1) never
  assume an NPC is still in range — use the HUD hint ("E talk to X")
  as the sensor, and (2) `pgrep -f` self-matches the checking shell —
  use `ps aux | grep [G]odot` or `kill -0 $PID`. Run 2 drove the game
  interactively (screenshot → read → steer) and passed everything.
- Also: Godot's stdout is block-buffered when redirected to a file, so
  mid-run `grep` on the log lags behind the game by an unpredictable
  amount. The `[npc]`/`[shop]` markers are reliable in the final log,
  not as live signals.

## Tradeoffs

- No NPC schedules, no gifts, no friendship — dialogue is a fixed
  3-line set per NPC (plus the tier-conditional lines). Slice 5 can
  grow this, but the plumbing (talk range, panel, line index) is the
  reusable part.
- No shop for gatherables as *buys* (wood/stone/ore/berries are
  sell-only). Buying them would need a use first — that is slice 5's
  crafting call.
- NPCs have no collision with the player or each other; they drift
  through each other and the player walks through them. A village knot
  that you can walk through reads fine at this scale; collision would
  need a real blocking system (they are not `CharacterBody2D`s).
- The shop panel overlaps the HUD status line while open (it is
  centred, 660px wide). Acceptable for a modal panel; the panel's own
  gold/bag line carries the numbers that matter while shopping.

## Open questions for Darnell / slice 5

- Do the villagers stay clustered east of the plots, or should their
  home patches spread out (e.g. Mabel by the home, Pip by the grove
  gate) so each has a distinct spot? Spreading them costs nothing in
  code — just home grid coords.
- Should Bram buy strange seeds / exotic goods, or stay a seed-and-food
  shop until crafting gives gatherables a real use?
- Is the 30g strange-seed price right? It is the only way to get a
  strange seed without fighting a critter or gathering a starbloom
  (gated behind Influence 25) — deliberately expensive, but the number
  is a guess.
- Dialogue: fixed lines, or should an NPC remember what you have done
  (e.g. Mabel commenting the first time you sell a strange corn)?

## Deliberately not done

- No new art, no images, no videos. Villager sprites are the art/pass
  cleaned placeholders, wired as real NPCs now instead of the showcase
  sprites (the showcase lines for the villagers were removed;
  `BuildArtShowcase` keeps only the exotic plant and strange animal by
  the thicket).
- No NPC schedules, quests, gifts, or friendship meters.
- No change to prices, Influence tuning, growth time, critter or gather
  behaviour, or the map. The farm loop (plant/harvest/sell/buy/eat/
  swing) is untouched except for the E-priority `if` and the modal
  input gating.
- No collision for NPCs; no facing/directional anything.
- The both-in-range E-priority edge (NPC + plot both in range away from
  spawn) was verified at spawn only; it is one branch, not a system,
  and the code reads plainly.

## Next steps

- Slice 5 (loop/crafting/automation): gatherables need a use — the shop
  now gives them a gold value, which is the floor. Crafting (wood +
  stone → ?), and whatever automation the farm loop grows into, should
  decide whether Bram also buys gatherables or sells tools.
- If NPCs spread out, re-check the talk-range hint at each new home —
  the hint line is the cheapest sensor for "can I talk to this one".
- The blind-drive-script lesson stands: interactive driving (screenshot
  → read → steer) for anything involving a wandering NPC; scripts for
  fixed geometry only.

# VibeGame fork — feat/map-biomes slice notes (2026-12-09)

Branch `feat/map-biomes`, merged to fork master 2026-12-09 (see PLAYTEST.md
"feat/map-biomes" section for the evidence). One file changed:
`scripts/Main.cs` only. No images or videos made; no new art — all
sprites are the cleaned art/pass placeholders or Kenney pack tiles.

## Map layout

Grid extents (2:1 isometric, TileW 256 / TileH 128, `GridToWorld` as before):

| Area | Grid rect | Ground | Corridor to farm |
|---|---|---|---|
| Farm (home base) | gx -3..6, gy -3..6 | Kenney dirt, 6 plots (0..2, 1..2), home, thicket (3,0) | — |
| Forest | gx -12..-6, gy -2..5 | `ground-forest.png` (dark moss, ferns) | gx -5..-4, gy 1..2 (west) |
| Mines | gx -2..5, gy -12..-6 | `ground-mine.png` (grey stone, pebbles) | gx 1..2, gy -5..-4 (north) |
| Exotic grove | gx -2..5, gy 9..16 | `ground-exotic.png` (deep purple, crystals) | gx 1..2, gy 7..8 (south, gated) |

Corridors are 2-wide dirt, with a dirt trail from each mouth into its
area (forest trail west along gy 1..2, mines trail north along gx 1..2,
exotic trail south along gx 1..2). No teleporting: the player walks
everywhere. The walkable set is the union of the seven rects; the
player is clamped to the nearest point in that union after every
`MoveAndSlide`, so no walkable edge leads into void. A fence ring runs
around the whole union boundary, with gaps exactly at the corridor
mouths. Clear colour stays dark green (0.10, 0.17, 0.10).

## Gate

One simple gate, no lock system: the exotic corridor + grove join the
walkable union only once Influence tier 1 is reached (25 Influence —
three exotic-corn harvests at +10 each). Below that, pushing south at
the gate mouth flashes "A strange stillness bars the way south. The
farm must change first (Influence 25)." (throttled to once per 3s).
Two `woodWallGateClosed_E` sprites sit on the corridor mouth cells and
swap to `woodWallGateOpen_E` when the tier is reached; reaching tier 1
flashes "The way south stands open now — the exotic grove awaits."
instead of the tier flavour line. The HUD Area line shows
"Exotic grove: locked (Influence 25)" until the gate opens.

## Resources and critters per area

| Area | Gatherables (E, 5 energy, 20s regrow) | Critter (drops 1 strange seed) |
|---|---|---|
| Farm | — (plots as before) | Thicket critter, 3 HP, speed 40, dark purple blob, home (3,0) |
| Forest | Wood x2 (plank piles at (-8,0), (-10,3)); Berries x2 (green-tinted hay bushes at (-7,4), (-9,-1)) | Mossback, 2 HP, speed 55, green blob, home (-9,2) |
| Mines | Stone x2 (grey hay bales at (0,-8), (-1,-11)); Ore x1 (crate at (4,-10)) | Pebbleback, 4 HP, speed 30, grey blob, home (2,-9) |
| Exotic | Starbloom x3 (`exotic-plant.png` at (0,11), (3,13), (1,15)) — gathers into a strange seed, feeding the strange-seed / exotic-corn / Influence chain without a critter kill | Starling, 5 HP, speed 65, the cleaned `animal-strange.png` sprite, home (2,12) |

Resources show on a new HUD line ("Wood: n · Berries: n · Stone: n ·
Ore: n"). The HUD also gains an "Area: Farm / Forest / Mines /
Exotic" readout. Swing now hits the nearest living critter in range
in any area (was farm-critter-only). Biome floors keep half their
identity under the Influence tint (50% blend toward white), so areas
stay distinct as the farm changes; farm dirt and path dirt take the
full tint.

## Bug found by this playtest

`CurrentAreaName()` rounded the player's fractional grid position to
the nearest cell, but a rect's walkable range extends 0.5 past its
outer cell centres — standing on the mines' east edge (gx ≈ 5.5)
rounded to cell 6, outside `MinesRect`, so the label read "Farm"
while standing on grey mine floor. Fixed in the same slice: area
detection now tests continuous containment against [min − 0.5,
max + 0.5] bounds, the same bounds the clamp uses. The clamp itself
was never wrong, only the label.

## Tradeoffs

- The clamp is still the only collision: fences, bushes, nodes and
  critters have no physics collision, same as before. The player can
  walk through a bush or a gather node sprite; the fence is the only
  thing that visually matches the clamp.
- No biome edge transitions: biome floors butt-joint against farm dirt
  at the corridor mouths and against each other nowhere (areas only
  touch the farm). The dirt trail is the only transition device.
- The Kenney pack has no trees or rocks, so forest bushes are
  green-tinted hay bales, mine stone is grey hay bales, and the ore
  node is a crate. They read as placeholders, which they are.
- Gather/swing ranges unchanged (140px / 120px world). At 0.75 zoom
  that is 105 / 90 screen px, which feels tight — targets that look
  close are often just out of range (see PLAYTEST.md note 2). Left
  as-is for now; a tuning pass may widen both.
- Decor starblooms (dimmed, at (4,10) and (-1,14)) are visually
  almost identical to gatherable ones. They exist to make the grove
  look inhabited, but a player will try to gather them and get
  "Nothing to gather here." Needs a visual distinction (slice 4 or
  a small art tweak).

## Open questions for Darnell / slices 4-5

- Resources have no sink yet: wood/berries/stone/ore accumulate and
  do nothing. Slice 5 (loop) should decide — crafting, selling
  (ore for gold?), villager trade, or building.
- Berries and stone were not individually gathered in the playtest
  (wood and ore were); they share the one `TryGather` path, but a
  quick E-press each is still owed.
- The exotic grove's south edge was not pinned explicitly (fences
  visible, clamp is shared code). One pin test there would close it.
- Should the gate stay Influence-tier-1, or would a gold cost or a
  quest feel better once NPCs exist? The gate code is one constant
  (`ExoticGateTier`) plus the walkable-union check, so swapping the
  condition is cheap.
- Villagers still stand in a row east of the farm with no roles.
  Slice 4 (NPCs) can place them: the shopkeeper (blue vest, coin
  purse) is the obvious seed/ore buyer, the gardener the
  starbloom/exotic teacher, the farmer the quest giver — but that is
  Darnell's call, not decided here.

## Deliberately not done

- No NPC system, dialogue, trading, quests, or villager placement
  changes — slice 4.
- No resource sink, crafting, or selling of wood/stone/ore/berries
  — slice 5.
- No new images or videos; no replacement of the critter polygons
  except the starling, which uses the existing cleaned sprite.
- No minimap, no fast travel, no pause menu, no fence collision.
- `playtest/` stays untracked, same as prior slices.

## Next steps

- Slice 4 (NPCs): give the three villagers roles/names/dialogue and
  place them — the natural homes are the farm (farmer), a stall or
  the mines mouth (shopkeeper), and the forest edge or grove mouth
  (gardener). The gate and the resource counts are the hooks: the
  shopkeeper can buy ore/wood, the gardener can teach starblooms.
- Slice 5 (loop): resource sinks, and the Influence tier 2–3
  consequences the tier messages already promise ("the village will
  notice").
- Small fixes owed: visual distinction for decor vs gatherable
  starblooms; consider +20–30px on gather/swing ranges; berries +
  stone gather check; exotic south-edge pin test.

---

# VibeGame fork — art/pass slice notes (2026-12-09)

Branch `art/pass`, merged to fork master 2026-12-09 (see PLAYTEST.md
"art/pass" section for the visual evidence). 3 image generations used
of the 4-call slice budget; the 4th (reserve) was not needed. No
videos made. No polygon fallbacks were needed — all 8 cleaned sprites
are usable.

## Placeholder art list

All cleaned files are 256x512 RGBA, matching the Kenney frame. Ground
tiles carry the diamond at alpha bbox (0,373,256,512), identical to
Kenney `dirt_E.png`; characters are bottom-anchored at y=480 with
height 230 (villagers), 250 (plant), 169 (animal) — same feet line as
Kenney `corn_E.png` (feet 483). Cleanup script (reproducible):
`art/_generated/cleanup.py`.

| Asset | Raw file | Cleaned file | Size | Usable? |
|---|---|---|---|---|
| Villager 1 — elderly farmer woman, straw hat, red apron | `art/_generated/raw/media-generation-villagers-sheet-0-3be7c02b-ca93-4413-ab7c-eb6cf9b1d445.png` (2736x912) | `art/_generated/clean/villager-1.png` | 47,412 B | Yes |
| Villager 2 — shopkeeper, blue vest, brown cap, coin purse | same sheet | `art/_generated/clean/villager-2.png` | 39,436 B | Yes |
| Villager 3 — gardener, green tunic/hat, watering can | same sheet | `art/_generated/clean/villager-3.png` | 41,037 B | Yes |
| Exotic plant — purple glowing corn stalk | `art/_generated/raw/media-generation-exotic-plant-animal-0-9290d648-8b90-4bf5-9372-c03088744526.png` (1920x1280) | `art/_generated/clean/exotic-plant.png` | 47,624 B | Yes |
| Strange animal — purple horned chicken-like creature | same sheet | `art/_generated/clean/animal-strange.png` | 34,820 B | Yes |
| Forest floor — dark moss green, ferns | `art/_generated/raw/media-generation-biome-tiles-0-36f1e50e-5d4f-4bb5-873b-b13bd4dd5a5f.png` (1920x1280) | `art/_generated/clean/ground-forest.png` | 33,108 B | Yes |
| Mine floor — grey stone, pebbles | same sheet | `art/_generated/clean/ground-mine.png` | 17,831 B | Yes |
| Exotic floor — deep purple, glowing crystals | same sheet | `art/_generated/clean/ground-exotic.png` | 33,008 B | Yes |

Generation prompts all specified flat miniature isometric Kenney-like
style and a plain solid bright-green (#00FF00) background, no text,
no shadows, no scenery. The 4th reserved generation (trader portrait)
was not used — the first three sheets all cleaned up.

## Cleanup — what had to be fixed (two real problems)

1. **Green clothing keyed out.** First pass used a chroma ramp of
   60..200; the gardener's green tunic/hat has greenness (G −
   max(R,B)) ~65–120, so his torso came out with transparent holes
   and a detached arm fragment. Fix: ramp 130..246 (measured the
   tunic's greenness distribution first; subject greens top out
   ~120, background speckle starts at 247).
2. **The "solid" background isn't pure, and brims cross thirds.**
   The generator's green carries speckle at greenness 247–249, and
   the wide straw/gardener hat brims spill across the sheet-third
   boundaries, so a plain bbox crop included slivers of the
   neighbouring character (which also shrank villager-2 by
   width-limiting his crop). Fix: ramp top at 246 to kill the
   speckle, and crop each region to its largest connected component
   (scipy `ndimage.label`), which drops neighbour fragments and
   noise speckles. After the fix all three villagers are exactly 230
   tall, tops at y=250, feet at y=480.
3. **Diamond mask for tiles.** The forest tile has one fern frond
   poking past the diamond's right edge. The tile fitter builds the
   diamond polygon from the median left/right edges of the middle
   rows (not the bbox extremes), so the frond is clipped to the
   diamond instead of widening it. Verified: cleaned tile interiors
   match the raw colours exactly (forest interior 56.8,103.2,50.0 vs
   raw 57.2,103.4,50.4). The pale look in the first preview was a
   misread of the small preview size, not a colour shift.
4. **Edge despill.** Partially transparent edge pixels get their
   green channel capped at max(R,B)+40, so no green fringe survives
   around any sprite (confirmed visually on dark-green preview
   backgrounds and in-game).

## Directions taken

- **Wiring is showcase-only, deliberately minimal.** `BuildGround()`
  swaps three interior NW dirt cells for the biome tiles
  ((-2,-2) forest, (-1,-2) mine, (-2,-1) exotic — interior so they
  keep full brightness; perimeter tiles get a dark edge tint).
  `BuildArtShowcase()` places the three villagers on dirt east of
  the farm ((4,3), (5,3), (5,4)) and the plant/animal by the thicket
  ((4,0), (5,0)), using the same `Centered=false` +
  `TileOffset()` convention as the corn sprites, so feet land on the
  tile exactly like Kenney crops. No behaviour, no names, no
  dialogue, no system redesign — that is slices 3-5.
- **All 8 cleaned assets are placed visibly**, so the playtest
  proves every one imports and renders; nothing is load-only.
- **Raw files kept** under `art/_generated/raw/` (with the
  generator's `.json` metadata) so the cleanup is auditable; the
  script that produced the clean files is committed alongside them.
- **Preview composites deleted** after inspection (they were
  intermediate RGB check images, not game assets).

## Open questions for Darnell / slices 3-5

- Villagers have no names, roles, or dialogue yet. Who are they —
  a shopkeeper who sells seeds, a gardener who teaches, a farmer
  who quests? The blue-vest one was generated holding a coin purse,
  which suggests trader, but that is not decided.
- The strange animal (purple horned chicken) has no role: pet,
  livestock, second critter type? The current critter stays a
  polygon blob; this sprite could replace it or be a separate
  creature.
- The exotic plant sprite is currently decor by the thicket. Should
  it become the grown strange-corn crop sprite (replacing
  `cornDouble`), or stay as a distinct exotic flora?
- Biome tiles are a 3-tile patch. Real biomes need transitions at
  the edges (the generated diamonds butt-joint cleanly on the grid,
  but a forest/mine/exotic region will want border/transition tiles
  or a tint falloff, not a hard 1-tile swap).
- The forest tile's ferns are faint at 0.75 zoom (see PLAYTEST.md).
  If forest floor becomes a real biome, regenerate with bolder ferns
  or a lighter moss base.

## Tradeoffs

- Chroma-key cleanup instead of hand-drawn art: fast and matches
  the Kenney look well, but the sprites are single-facing with no
  walk/idle frames, and the generator's style drifts slightly from
  Kenney (softer shading, rounder forms). Fine for placeholders;
  a real NPC needs either directional variants or acceptance of a
  static facing.
- The 256x512 frame with feet at y=480 matches Kenney crops, but
  the villagers are 230 tall vs Kenney corn at 191 — they read
  slightly larger than crops. Deliberate: people should read bigger
  than plants.
- Ground tiles were scaled to the Kenney diamond (256x139) from the
  generator's squarer diamond (~1.14:1). The vertical squash is
  mild and the pebbles/crystals still read, but the ferns and
  pebbles are slightly flattened vs the source image.

## Deliberately not done

- No NPC system, dialogue, trading, or quests; no biome system,
  transitions, or map expansion; no replacement of the critter
  polygon or the strange-corn crop sprite — all slices 3-5.
- No 4th generation (reserve trader portrait) — the first three
  sheets all worked.
- No polygon fallbacks — none were needed.
- `playtest/` stays untracked, same as prior slices.

## Next steps

- Slices 3-5: give the villagers roles (names/dialogue/trading),
  decide the animal's and plant's roles, and design real biomes
  with transitions using (or replacing) the three ground variants.
- If more art is needed later, reuse `cleanup.py` and its two
  lessons (ramp top 246, largest-component crop); the per-slice
  image budget resets, but keep generations to one sheet per
  subject group so a single failure doesn't burn the budget.

---

# VibeGame fork — fix/rough-edges slice notes

Branch `fix/rough-edges`, merged to fork master 2026-12-09 (see PLAYTEST.md
for the playtest evidence). All changes are in `scripts/Main.cs` only — the
scene file, art, and project files are untouched. No images or videos were
made in this slice.

## Directions taken

- **World bounds.** Ground grew from a 4x4 patch to a 10x10 patch
  (grid −3..6) with the 4x4 farm in the middle. The player is clamped in
  grid space to [−2.5, 5.5] after every `MoveAndSlide`, so they can never
  leave the ground. Perimeter tiles get a darker edge tint, a low/tall
  fence ring (Kenney `fenceLow_E` / `fenceLow_N` front, `fenceHigh_E`
  back) marks the boundary, and the clear colour is now dark green
  (`0.10, 0.17, 0.10`) instead of Godot grey — anywhere the camera can
  see past the ground reads as dark grass, never void.
- **Farmland readability.** Plots now carry a dark rich-brown modulate
  (`0.62, 0.45, 0.30` multiplied over the Influence tint) plus a dark
  diamond outline (`Line2D`, 5px) on every plot. The six plots read as
  tilled soil at 0.75 zoom even with nothing planted.
- **Combat aim.** Gold ring (radius = swing range) shown on every swing,
  swing range 95px → 120px, and a `Swing: READY / 0.3s` HUD line for the
  cooldown. Critter behaviour untouched.
- **Quit key.** Esc calls `GetTree().Quit()`. Q still sells corn.
- **HUD.** Split into separate lines: Energy/Gold/Seeds, Influence label
  + a styled Influence bar (violet fill, bordered track), Plots/Bag/
  Critter status, Swing cooldown, and a one-line controls hint. All of it
  fits at 1280x720 with no clipping.
- **Bonus fix found by playtesting.** The spawn point sits 128px from the
  nearest plot while E only reached 120px, so pressing E at spawn did
  nothing — a new player would think planting was broken. E radius is
  now 140px (plots are 143px apart, so no ambiguity from a plot centre).

## Open questions for Darnell

- The fence ring uses the tall fence on the two back edges and the low
  fence on the two front edges. Does the boundary read right to you, or
  would you rather have open ground with a softer edge (e.g. a path out)?
- Swing arc is a full gold ring for 0.25s. Would you prefer a shorter
  flash, a persistent faint range ring, or an arc that points in the
  player's last move direction?
- Influence bar is violet to match the exotic tint. Fine, or should it
  stay neutral until Influence actually moves?
- The SIGSEGV-on-quit: quitting with Esc exits 0 every time in this VM,
  but closing the window still dies with signal 11 (see below). If it
  also happens on your Windows machine when closing the window, that is
  a Godot/llvmpipe-vs-driver question, not a game-logic one — but worth
  one clean-quit check on your machine.

## Tradeoffs

- The clamp is in grid space, not physics: fences are visual only, there
  is no collision. A player pushing into the fence slides along the
  clamp boundary, which feels fine, but the fence itself never "stops"
  you — the invisible clamp does, a few pixels inside it.
- The ground is bigger but the camera still shows dark-green clear colour
  past the fence at the corners. It reads as grass, but it is flat colour,
  not tiles. A larger tiled apron would fix that at the cost of more
  sprites on screen.
- The arc is a full ring because the player has no facing. A directional
  arc would need a facing system first.
- E radius 140px vs plot spacing 143px is a 3px margin. Standing exactly
  between two plots, E picks the nearer one; that is predictable, but if
  plot spacing ever shrinks, the radius must shrink with it.

## Deliberately not done

- No new art: everything uses sprites already in the Kenney pack
  (verified paths on disk). The critter is still a polygon blob.
- No facing/directional combat, no fence collision, no minimap, no
  settings/pause menu. Esc quits immediately with no confirmation.
- No change to critter wander, respawn, growth time, prices, or
  Influence tuning — this slice was rough edges only.
- The window-close SIGSEGV was investigated, not chased: Esc quit is
  clean (exit 0, three runs), window-close still segfaults on teardown
  under llvmpipe, exactly as in the previous playtest. It looks like a
  VM/teardown artifact; the game logic is unaffected and there is no
  in-game path that triggers it any more.

## Playtest tooling lessons (for the next slice)

- `scrot` does NOT overwrite: when the target file exists it writes
  `<name>_000.png`, `<name>_001.png`, … and exits 0. A bot that reads
  back the name it asked for will silently read a stale file. Always
  `rm` the target first or use unique names per run.
- `pkill -f 'Xvfb :99'` inside a `bash -c` string kills the shell
  itself (the pattern matches its own command line). Put playtest
  drivers in a script file, or pkill from Python.
- `A && B & C` backgrounds the whole `A && B` list — a build raced
  against a game launch loads a stale DLL. Build in the foreground,
  in its own step, then launch.
- `scrot` latency in this VM is ≥0.4s, longer than the 0.25s arc and
  the 0.4s cooldown, so a transient effect cannot be caught by
  "press key, then screenshot". To verify one, temporarily lengthen
  its duration, screenshot, and revert — the show/hide path is what
  is being tested, not the duration.
- Duplicate seam vertices in a ring `Polygon2D` (first point ==
  last point) make Godot's triangulator drop the whole polygon:
  the arc rendered nothing until the seam duplicates were removed.
  A `Polygon2D` child of the player also needed `ZIndex = 100` to
  draw over the y-sorted ground tiles.

## Next steps

- Darnell's call on the questions above (fence feel, arc style, bar
  colour, Windows clean-quit check).
- The expansion work (biomes, NPCs, bigger map) builds on this: the
  clamp/ground code is the obvious place to grow the walkable area,
  and the fence ring is the obvious thing to replace with biome
  transitions.
- Still untested on a real machine: feel at real frame rates (swing
  range, critter wander, Influence tiers 2–3 tint), and the
  window-close quit on Windows.
