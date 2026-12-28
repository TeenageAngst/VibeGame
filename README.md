# VibeGame

A small local desktop farming sim built with **Godot 4 + C#**.
Stardew Valley meets Diablo: farm at home, fight at the edges, and watch
the farm start to reflect the strange stuff you bring back.

> Branch note: this is the `farm-expansion` branch, built as a sandbox
> fork in the Muse VM off `TeenageAngst/VibeGame`. It carries the wild
> expansion (farm loop, biomes, NPCs, crafting, automation), the
> targeting/Android/unified-corn pass, and this slice: a 20x20 farm, a
> village beyond the forest, free tilling, and five placeable buildings.
> See `playtest/PLAYTEST.md` and `NOTES.md` for the slice notes.

## Vision (big picture)
- Farm-as-home-base: build it up, head out while it keeps ticking, come back to maintain/unlock.
- Tiered world areas (forest/plains -> mines/mountains -> exotic) gated by resources and upgrades.
- Real-time combat that starts rough (farm tools) and improves.
- Tame/study monsters that can live on the farm and produce resources or do jobs.
- Busywork/social are optional; chores should become automatable over time.

## First playable slice (what is in this fork)
- **Multi-plot farming:** six plots in a 3x2 block (grid rows 1-2, columns
  0-2). Each plot has its own Empty / Growing / Ready state. A highlight
  snaps to the interactable nearest your character and facing; press E to
  plant or harvest the highlighted plot.
- **Economy:** gold is in the HUD. Sell corn with Q, buy corn with B (10g).
  Corn is one item: it plants, is eaten, sold, cooked and quested with.
- **First Diablo touch:** a wild critter wanders the dark thicket at the
  north-east corner of the farm (dark tile + tall fence). A highlight locks
  onto it in range; press E or Space to swing the farm tool. It has 3 HP,
  gets knocked back a little per hit, and on defeat it drops strange corn
  and respawns after 20 seconds.
- **Strange corn:** planting strange corn grows a dark purple exotic corn
  (Kenney `cornDouble` sprite, tinted via `modulate` — no invented sprite
  files). Harvesting exotic corn raises Influence. Hold Shift while
  pressing E on an empty plot to plant strange corn when you also carry
  normal corn.
- **Influence:** 0-100, shown in the HUD. Harvesting exotic corn gives
  +10. As it rises the farm itself changes — title, ground/plot/home tint,
  and a message at each threshold:
  - 0-24 **Sunny Acres** — cheery, untinted.
  - 25-49 **Something stirs** — faint purple tint, "The corn hums faintly at dusk."
  - 50-74 **The farm is changing** — stronger purple, "Shadows linger a little longer here now."
  - 75-100 **Gloom Hollow** — deep purple, "The farm hums with strange light. The village will notice."
- **Energy:** farm actions cost energy; eating restores energy (unchanged).
- **Villagers:** five NPCs live in the village west beyond the forest —
  Tracer (farmer), D.Va (farmhand), Sombra (apothecary), Mercy (healer),
  Widowmaker (seamstress). They wander their home patches and have floating
  name tags. Walk up and press E to talk; each has a few lines, and their
  openers change as Influence rises (the farm changing is village news).
  Talking to Sombra opens her apothecary instead of a dialogue.
- **Sombra's apothecary:** 1 buys corn (10g), 2 buys strange corn (30g).
  S sells: corn 8g, strange corn 24g, then wood 3g, berries 2g, stone 3g,
  ore 6g. While the shop is open, Esc closes it (it does not quit the
  game) and Q/B/R/E/Space and movement do nothing until it is closed.
- **Crafting:** press C to open the workbench panel. Three recipes,
  all from things you already gather: 1 — hearty meal (1 corn +
  2 berries), eat it with F for +60 energy; 2 — strange fertiliser
  (1 strange corn + 1 ore), use it with G on the highlighted growing plot
  and the crop is ready at once; 3 — sturdy hoe (2 ore + 3 wood, one-time),
  every harvest yields +1 from then on. Refusals cost nothing.
  Sombra does not sell tools — crafting is your own workbench.
- **Automation:** press T while a living wild critter is highlighted and
  you carry strange corn to tame it (consumes 1, one helper at a time). The
  tamed critter (gold-tinted) walks to the nearest ready plot and
  harvests it, at most once per 10s, and cannot be hit by Space
  swings. Its status shows in the HUD Helper line.
- **Farm expansion:** the farm is a 20x20 field now (the starter six
  plots still sit in the old 3x2 block), with a forest trail west to a
  village of three static homes. The mines and exotic gate are unchanged.
- **Tilling:** any plain farm-dirt cell can be tilled. Face "Bare
  ground", press E (5 energy), and a new plot appears there; it plants
  and harvests exactly like the starter six. Plots remember their grid
  cell in saves.
- **Buildings:** five placeable buildings — Well (3 wood, 2 stone),
  Workshop (4/3), Coop (6/3), Blacksmith (8/6/2 ore), Mini datacenter
  (5/8/4 ore). Each has a fixed footprint; solid cells block walking,
  yard cells only reserve the ground. Interactions are inspection only
  for now. Demolish refunds half the cost (floored).
- **Build mode:** N toggles the bottom-left palette and a mouse-follow
  ghost. 1–5 selects a building, left click places, right click or Esc
  cancels the tool, another Esc closes the mode. X selects demolish.
  WASD still moves; the world keeps ticking.
- **Save v3:** tilled plots store their grid cell and standing buildings
  persist across save/load. Version-2 saves migrate: old indexed plots
  get the starter positions, and the building list starts empty.

## Controls
- Arrows / WASD — move. (Blocked while a full-screen menu or Sombra's
  apothecary is open.)
- E — act on the highlighted target: talk, shop, plant, harvest, gather,
  till bare ground, inspect a building, or strike a wild critter. Space
  is an alias for E.
- Shift+E — on an empty plot, plant strange corn even while normal corn is
  held. (Without strange corn, nothing is planted and no corn is spent.)
- V — toggle the target highlight (the ring and action label).
- Q — sell one corn for 8g (normal corn first; strange corn sells for 24g
  once the ordinary stock is gone).
- B — buy one corn for 10g.
- R — eat one corn: +25 energy.
- F — eat a hearty meal (+60 energy) or starlight preserves (full restore).
- G — use one strange fertiliser on the highlighted growing plot: it
  becomes Ready at once.
- T — tame the highlighted wild critter, if you carry strange corn
  (consumes 1). One helper at a time.
- N — build mode: 1–5 pick a building, left click places it, right click
  or Esc cancels the tool (another Esc closes the mode); X picks the
  demolish tool (half-cost refund). WASD still moves while building.
- Space — act on the highlighted target (same as E).
- Tab — menu (Bag / Craft / Quests / Help). C opens the Craft tab, H the
  Help tab, M the pause menu. Esc closes a panel or pauses; with nothing
  open, it quits the game.

## Tuning (first slice, tune after playtesting)
- Start: 100 energy, 1 corn, 10 gold.
- Plant / harvest: 5 energy each. Corn grows in 5s.
- Eat: +25 energy.
- Harvest: normal corn 2 (3 with the sturdy hoe); strange corn 1 (2 with
  the hoe).
- Shop: buy corn 10g, sell 8g; buy strange corn 30g, sell 24g.
- Critter: 3 HP, wanders at ~40 px/s around the thicket, respawns 20s after defeat.
- Exotic harvest: +10 Influence.
- Crafting: hearty meal 1 corn + 2 berries (F eat: +60 energy);
  strange fertiliser 1 strange corn + 1 ore (G: highlighted growing plot
  becomes Ready at once); sturdy hoe 2 ore + 3 wood,
  one-time, +1 yield on every harvest.
- Automation: taming costs 1 strange corn per critter, one helper at a
  time; helper harvests the nearest ready plot at most once per 10s,
  walks at 120 px/s, cannot be hit by Space swings.
- Tilling: 5 energy per cell. Buildings: Well 3 wood + 2 stone, Workshop
  4 + 3, Coop 6 + 3, Blacksmith 8 + 6 + 2 ore, Mini datacenter 5 + 8 + 4
  ore. Demolition refunds half of each cost, rounded down.

## Dev notes
- Engine: Godot 4.7 (.NET/C#)
- Run: open the project in Godot 4 Mono, then Play.
- Build: `dotnet build` (after Godot has generated .NET project files/assemblies).
- The game is one `Main` scene (`scenes/Main.tscn`) with the code split
  into `scripts/Main.*.cs` partials (world, plots, buildings, build mode,
  targeting, highlight, menu, save, NPCs, critters, crafting). The five
  building scenes live under `scenes/buildings/`; world decor, plots and
  critters are still built at runtime so the scene file stays small.
- Sprites: only files that actually exist in the Kenney isometric miniature
  farm pack (`art/_packs/kenney-isometric-miniature-farm/Isometric/`).
  The player is the animated Porcelain Android from Grab3D's CC0
  "Character Sprites, 8 Directions" pack (pack ZIPs vendored under
  `art/_packs/grab3d-character-sprites/`). The critter has no sprite in
  either pack, so it is a dark `Polygon2D` with pale eyes.

## Playtest status
The owner confirmed the farm-expansion slice works (2026-12-13): the
expanded farm and village, tilling, build mode / placement / demolish,
and save v3. Regression checks still worth a pass on a machine with
Godot:
- Open in Godot 4.7 Mono and Play: does it compile, do the six starter
  plots appear, does the Android animate in all eight directions, does the
  critter wander, does E/Space strike it, does the strange corn ->
  exotic corn -> Influence chain work end to end?
- Walk between two plots and face one: does the highlight pick the front
  plot even when the other is closer? Does a villager win when faced?
- Hold Shift on an empty plot: does the label switch to the strange-corn
  wording, and does Shift+E plant it while normal corn is held?
- Check the HUD status line is not too long / clipped at 1280x720
  (the Panel is 520px wide in the scene).
- Check Space reaches `_UnhandledInput` (it can be swallowed if a UI
  control ever takes focus).
- Check the Influence tint reads well and the exotic corn is visibly
  different from normal corn at 0.75 camera zoom.
- Till a cell, place a building, save, quit and load: plots and buildings
  should return at their grid cells.

Status: farm-expansion slice complete and playtested — buildings are
placement-only for now, and their art is placeholder.
