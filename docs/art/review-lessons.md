# Review Lessons — recurring generation mistakes and their fixes

Log entries as they're found (owner-mandated loop, 2026-12-16). Each entry:
**Mistake → where it showed up → prompt/pipeline fix**. Fixes that belong
to a family get folded into `docs/art/style-bibles.md` prompt blocks or
negatives so future rolls start smarter.

## Known from the toolkit (pre-existing, see comfy_tools_export/LESSONS.md)

- Chained edits drift warm/saturated → keep chains to 1-2 hops from a clean
  canon base; rescue with `match_colors.ps1`.
- Graph rounds dimensions up to multiples of 32 → 8MP request returns
  ~8.29MP; that ships as-is, never resize.

## Family-roll lessons

- **Ground-placed objects must be rolled with the ISO camera pinned early**
  (owner correction 2026-12-16: the first trees/props pass came back as
  front elevations — flat billboards that read "pasted cutout" on the iso
  ground plane, while the accepted Kenney props show top faces). Fix: state
  the camera in the opening sentence of every object caption — "isometric
  game asset seen from a high front-left camera at roughly 30 degrees over
  a 2:1 isometric ground plane with top surfaces clearly visible" — plus
  per-subject iso cues (canopy "dome read from above", log "ends and top
  faces visible"). Side-view BILLBOARDS (critters, crops on tiles) are a
  separate approved contract and stay side-on.
- **Repeated stamp motifs** (ground-farm cute, roll 1: clover sprouts tiled in
  a regular grid) → at game scale a repeated motif reads as fake instantly.
  Fix: prompt "scattered in a natural irregular random pattern with varied
  spacing and no repetition, no repeated motifs, no grid pattern". Fold into
  Cute bible negatives when the roll-2 result confirms.
- **"Preserve the character's appearance" is NOT enough for skin tone**
  (B2: Tracer rendered dark-skinned twice — once in the Cute set, once in
  the fantasy set — from identity-only prompts; root cause: the captioner
  wrote "warm brown skin" from a wrong identity assumption instead of
  reading the ref). Fix: READ the reference render first, then pin its
  actual skin/eye/hair-color terms explicitly ("fair porcelain white skin,
  light freckles, blue eyes") plus a negative for the drift class ("dark
  skin, brown skin"). Identity preservation means every visible trait, not
  just hair color and palette accents.
- **Medium fails need the medium pinned in the FIRST words** (A1 silo:
  photographic despite "hand-painted texture detail" mid-caption; prefixing
  the medium sentence + trailing no-photo negatives fixed roll 1). Metal
  and cylindrical subjects drift photographic most.
- **Camera orientation must be stated early and verbatim, with mirrored
  negatives** (A1 farmhouse: "long eave wall facing front-left, narrow
  gable end on the right" as the OPENING sentence + "no gable-facing-front-
  left, no mirrored orientation" produced an anchor-matched roll after two
  failures without it).
- **Storey count is a separate weak signal from roof style** (A1 farmhouse
  roll 2 collapsed to 1.5 storeys while fixing camera); pin "tall with two
  full storeys … a row of second-floor windows above the porch" explicitly.
- **Style direction for IP-based character sets must describe the source's
  render language, not the project's asset-family block** (B2 fantasy set
  v1: High Fantasy "painterly storybook" sentence read cutesy/wrong for
  Overwatch characters). Fix: "official Overwatch-style character render,
  stylized 3D hero art, smooth semi-realistic surfaces, heroic adult
  proportions, clean vibrant hero-shot lighting" + negatives (cute, chibi,
  toon, cartoon outlines, storybook, painterly, anime). Family bibles stay
  correct for buildings/props — this was scope, not bible.
- **Pin face maturity explicitly for adult characters in stylized 3D**
  (B2: Tracer came back with a child/teen face at the correct render
  style). Fix: "mature adult facial features with defined cheekbones and
  jawline, adult face proportions" + negatives "no child face, no teen
  face, no baby face".
- **Count ceilings control QUANTITY, not REPETITION** (fantasy/scifi v2
  pass): "no more than N rune specks, each a different shape" still
  rendered N+ IDENTICAL glyphs on a loose grid; "no more than three amber
  LEDs" came back as dozens of gold dots. To stop motif-stamping use the
  D1 irregular-scatter phrasing ("no two alike, varied sizes/rotation/
  tone, irregular placement") or drop the accent entirely.
- **The brightness keeper gate needs a STATED metric + measurement
  window**: corner-block ratios read previously-approved v1 keepers at
  0.770-1.000, so a bare ">=0.9 after rescue" was not uniformly applied
  at v1 time. Two v2 rolls at 0.895/0.896 were accepted against the v1
  baseline (diamond mask crops the dark corners) — restate the gate with
  its measurement window before the next batch.
- **Furrow direction: the +/-45-degree rotation test (row-mean std vs
  col-mean std after rotation) settles it** where diagonal-autocorrelation
  and gradient-histogram signals are each individually ambiguous — and it
  caught two wrong eyeball reads.
- **Mirror symmetry is a scifi-specific ground failure mode** (mine-stone
  r1+r2, forest-floor r2 balance compositions around the vertical axis).
  Pin "asymmetric layout, no mirrored halves" in scifi ground captions.
- **Sci-fi negative "organic decay" can be dropped family-wide** (it fights
  moss/leaf captions); no roll showed organic-decay bleed-in without it.
- **Anti-stamp pins work on clod/pebble motifs but NOT on leaf litter**
  (v2 variation pass): "every pebble a different size, shape and tone, no
  polka-dot arrangement" fixed a clod lattice cleanly; same-strength
  "no wallpaper repeat, no identical leaf stamps" did not stop a ~1000px
  lattice on forest-floor. Coarse-period repeats survive pins; only
  fine-grain scatter (~100px period) reads as natural grain at tile scale.
- **Tessellation is only a defect when it contradicts the type's v1 look**
  (cute mine-stone v1 IS flagstone rows; cute forest v1 IS a debris
  lattice). Check the v1 keeper before rejecting a variation roll for
  repeat structure — the model's prior for cute stone floors and leaf
  litter is tileable pattern regardless of anti-repeat pins.
- **Furrow direction: use a gradient-orientation histogram (Sobel angle
  peak), not a successive-diff test** — diff gave a 1.14x margin (too weak
  to trust); the Sobel peak (47.5 deg -> "/" rows) was unambiguous.
- **Vignette prior is per-roll, not per-family**: diablo grass came back
  1.004 pre-flatten while diablo mine/gravel sat 0.53-0.60. Flatten
  rescue stays necessary (10/12 v2 rolls needed it) but can't be assumed
  mandatory per family — always probe.
- **Palette-band keeper selection anchors on the same type's v1 keeper**,
  not the family-wide range (cute gravel v1 150 pale vs v2 130 gold; cute
  mine v1 158 vs v2 194 — both flagged for owner review as hue/brightness
  drift within alternation pairs).
- **Hand-painted outline must be pinned in the MEDIUM sentence for wood/prop
  sets** (fence re-roll): all three roll-1s came back smooth/outline-less
  (3D-ish) despite the style sentence's "plump hand-painted cartoon
  outlines". Adding "a bold dark-brown painted outline drawn around every
  post and board" to the opening medium pin produced the anchors' outlined
  look on all roll-2s. The style-sentence phrase alone is not enough.
- **A "fence corner" is unsolvable by t2i OR masked edit — all paths dead.**
  T2i: 3 reworked captions (count pins, direction pins, rail-anchor ref)
  every roll radiated four rail boards. Masked edit: both 4-arm bases have
  ALL FOUR BEAMS DESCENDING OUTWARD with a pointed post tail (a descending-
  beam star, impossible in true iso), so deleting two arms cannot yield the
  keeper's ascending V — verified numerically via row/column run profiles.
  Both rolls share the identical descending config, so re-rolls reproduce
  it. Remaining path is compositing two rail pieces around a post, or
  keeping the reverted 2-rail corner (status quo, the lesser defect). The
  outline-pin lesson held on all rolls — style is caption-solvable, corner
  geometry is not.
- **Verify beam direction NUMERICALLY before planning any mask** — 3D
  top-face shading makes descending beams easy to misread as ascending;
  row/column run profiles settle it in seconds.
- **Chroma-key backdrop drifts dim across rolls** (crops/fences track:
  backdrop dom 175-247 over 7 rolls, only 1 pure green; `key_out()` leaves
  a 13-45% veil below dom 246 and fails outright at 175). Integration
  rule: probe the border-dom median first; below 246 use
  `key_out_tolerant()`. Never assume the backdrop is keyable. Wood/prop
  sets drift even lower (dom 136-180, 0% pure green) — `key_out_tolerant`
  is mandatory on every fence/prop roll.
- **Wide soft glows on chroma-green always bleed green at the gradient
  edge, whatever hue is named** (strange-corn r1 green shimmer, r2 teal
  remnants despite "all glows blue/violet" pins). Fix: confine glow to
  plant surfaces — "a tiny bright blue point of light right at the tip and
  no halo around it", "sheen painted on the kernels themselves" + negatives
  "no glow halos, no auras, no light rays".
- **key_out_tolerant tol must be chosen from measured distances when the
  backdrop drifts dark** (dom ~173): default tol=60 left glow/backdrop
  blend pixels as fringe; nearest subject color measured ~185 away, so
  tol=110 was safe. Probe border-dom median AND subject-vs-border distance
  before picking tol.
- **Fruit-bearing crops stamp ripe fruit into EVERY stage unless pinned
  negatively** (pumpkin r1 drew ripe pumpkins in stages 2-4; potato r1
  leaked dug potatoes early). Fix: per-stage negative ("NO pumpkins at
  all", "no potatoes lying around") + exact counts + an explicit
  progression sentence ("appear ONLY in the final stage as a harvest
  reveal"). Positive-only stage descriptions read as "draw the harvest".
- **Medium pin must open the caption with material-class negation**
  (sunflower r1 plasticine despite mid-caption "not a 3d render"): first
  sentence = "Flat matte hand-painted storybook illustration with visible
  soft brushstroke texture … absolutely not a 3d render, not CGI, not
  glossy, no plastic surfaces".
- **Count pins work as total + placement** ("exactly two leaf pairs, four
  leaves total, one pair low and one pair higher up" → exactly 4). Fruit
  counts still overshoot softly (~7-8 vs 5-6) — acceptable richness.
- **"Exactly N" count pins get ignored** (corn stage 2 rendered 4 leaves
  against a pinned 3, both rolls). Use ceilings plus per-element
  diversity: "no more than N" + "each one different / no two alike".
- **Piece sets drift in shared design** (fence rail's end posts round logs
  vs square chamfer-capped posts/corner/gates; corner carries 2 rails
  against the rail piece's 1; gate-open grew picket stubs gate-closed
  lacks). Pin the shared design vocabulary in EVERY caption of a set
  (post cap shape, rail count, brace layout, hardware), and review the
  set as one sheet, not piece by piece.
- **The model vignettes ground rolls ~always** (scifi track 5/5, diablo
  track 10/10 rolls showed radial falloff 0.32-0.75 corner/center despite
  the verbatim no-vignette block — it is a MODEL PRIOR, not a prompt bug).
  Caption wording cannot fix it. Standing rescue: flat-field (divide each
  channel by its Gaussian-blurred, mean-normalized luminance field, no
  resize, gain clipped) — now built into `make_ground_tile.py` as
  `flatten_lighting()`; restores 0.86-0.96 with zero detail loss and zero
  extra rolls. Keeper gate: corner/center luminance ratio >= 0.9 after
  rescue.
- **"No grid pattern" did not stop a cobblestone grid** (diablo mine r1):
  needed positive framing ("one continuous bedrock surface, absolutely no
  rows of tiles") plus grid-specific negatives (cobblestone pattern,
  uniform square tiles, regular tile grid).
- **Direction cues are coin-flips** (diablo tilled furrows hit the pinned
  diagonal on r1 and mirrored on r2): verify per roll, never assume.
- **Tone words shift exposure** (diablo "bright dusty" pushed gravel r2 to
  center-151 vs the family's 80-100 band): pick keepers by palette band,
  not just content.
- **Metal edging in ground captions routes through the center** (scifi
  grass r1 glowing cross, gravel r2 steel cross, gravel r1 border frame).
  Fix: omit metal-edge language on ground tiles, or pin "no cross or plus
  layout, metal only as isolated small plates away from center lines".
- **"Barely visible" seams invert into big glowing frames** (scifi forest
  r1 giant hexagon frames); the hairline fix then starved leaf debris. Pin
  debris counts explicitly ("~15 dry leaves, ~5 twigs, irregular scatter")
  when suppressing seam relief.
- **Seam RELIEF and emission kill a tile, not seam position** (scifi grass
  r2's flat hairline cross survived the diamond mask cleanly; r1's raised
  glowing channel would not have). Flat + non-emissive seams are mask-safe.
- **t2i bakes vignette/gradient into texture rolls even with lighting
  pins** (scifi farm-dirt: roll 1 edge/center 0.921, roll 2 with "flat even
  lighting, no vignette" pins 0.740 — pins alone do not hold). Fix is
  PIPELINE, not prompt: `make_ground_tile.py` now runs `flatten_lighting()`
  by default (divide by the image's own low-pass luminance field, renormalize
  to global mean, clip 0.7-1.3) — high-frequency detail untouched, slow
  lighting field flattened. Verified 0.740 → 0.965 on the scifi roll.
- **"Varied clusters" foliage phrasing invites motif-stamping** (D1
  farm-tree re-roll 1: "foliage clustered in irregular natural groups"
  rendered identical flower-shaped leaf stamps at regular density). Fix:
  describe ONE dense organic mass with internal painterly variation — "no
  two shapes alike, varied leaf sizes/rotation/tone" — not grouped clusters.
  Re-roll 2 with that phrasing passed the 220px shrink test.
- **Hair/accessory length and scale need landmarks + ceilings** (D.Va
  fantasy: "twin braids" → knee-length with balloon pom-poms → owner called
  it goofy). Fix: body landmark + explicit ceiling ("shoulder-to-chest-
  length twin-tails ending at shoulder-blade length" + "no knee-length
  braids") and accessory scale pins ("small simple thin ribbons" + "no
  oversized ribbon bows, no balloon hair"). At shoulder length, smooth
  twin-tails render cleaner than braid phrasing — braids invited the
  pom-pom interpretation.
- **"Elven-craftsmanship detail" grows pointed elf ears on human faces**
  (B2: dva r1, widowmaker r1) — it's a family cue that reads as SPECIES on
  characters. Fix: drop from character captions; use "ornate hand-stitched
  fantasy costume detail" + pin "human face with round human ears, not
  pointed elf ears" + negative. Keep the elven phrasing for buildings only.
- **Characters drift to glossy 3D-cartoon default without early medium
  pinning** (B2: all five r1s came back 3D renders). Same fix as C1's
  starling lesson: "Hand-painted fantasy storybook illustration, visible
  brushstroke texture, matte paint surface… not a 3d render, not cgi, not
  a photograph" EARLY + negatives → 5/5 painterly on r2.
- **Braids/hair elements drift in count like props** (B2 dva: "twin braids"
  → 3 braids → 1 long + 1 short). Pin: "exactly two long braids, both
  reaching the waist, symmetric, no third braid".
- **Roof/prop studies must forbid building content** (D2: fantasy roof r1
  grew a wall panel + lit lantern in the gable; cute roof r1 grew one flat
  plane + protruding ridge pole). Fix: "the gable end open showing only
  exposed roof timbers, no wall infill" + negatives (wall panels, doors,
  windows, lanterns, single flat plane, protruding ridge pole).
- **Ore/gem nodes drift to beige marshmallow + confetti glitter** (D2 ore
  r1). Fix: "warm medium-grey matte faceted rock, only a few small bright
  glints on the ore seams" + negatives (glitter texture, confetti, sparkle
  overload, glossy plastic, beige cream).
- **ComfyUI pipeline: empty /history is NOT a lost job** (D2: shared FIFO
  queue ~1 min/prompt under concurrent agents; history gains entries only
  after execution; 7 pollers were killed early and the jobs completed
  anyway). Verify against the server log (`got prompt` / `Prompt executed`)
  before killing pollers; killed-poller outputs recover via /history +
  /view. Reliable completion signal = the `Saved:` line / the png on disk.
- **Expect ~10 min wall time per roll under concurrent-agent load** even
  though GPU time is ~1 min; poller 30-min deadlines hold with little
  margin.
- **Gender read drifts young/androgynous in Cute style** (B: tracer r1 and
  sombra r1 both rendered as a boy off "young woman" alone). Fix: name the
  character, spell out feminine features ("soft round female face, rosy
  cheeks, long eyelashes, slim waist"), and put "Woman, female, not a man,
  not a boy, not a child" near the negatives.
- **Mature characters drift off-family in Cute style** (B: widowmaker r1 came
  out sharp/seductive with thin linework). Fix: "soft rounded cheerful
  cartoon face, big friendly eyes, gentle warm smile" + negatives "not
  scary, not seductive" — family read beats source accuracy.
- **REF-FOLDER MISLABEL:** `art/characters/refs/overwatch/dva.png` actually
  contains a brown-ponytail Widowmaker-like figure, not D.Va. Trust the
  spec/README color notes (#92baf4 blue / #ee4bb5 pink), not that image.
  (B verified all five keepers against the spec instead.)
- **Glossy subjects need the medium named AND the geometry pinned together**
  (C1 starling, 3 rolls): generic "gritty painterly" gave a photographic
  render (roll 1); "painterly" alone flipped the pose to flat side profile
  with a short forked tail (roll 2). Roll 3 passed by combining "hand-painted
  oil painting, visible rough brushstrokes, matte paint texture, NOT a
  photograph" + negatives (photograph, photorealistic, glossy studio render)
  WITH pinned geometry ("body angled three-quarter view toward the viewer",
  "very long pointed tail feathers" + negative "flat side profile, forked
  short tail"). Applies to any iridescent/metallic-feather/scale subject.
- **Beast bodies hit grit + clean green on roll 1** with the Diablo bible
  style sentence as-is (C1: 3/4 first-roll) — the style sentence needs no
  reinforcement for fur/chitin subjects; only glossy ones need the above.
- **Camera phrasing must be explicit and pinned** (A2: workshop/blacksmith
  canons rolled gable-left, mirrored vs the barn anchor; stating "front-left
  face and the right gable end" in the caption landed correctly on the
  datacenter roll). Keep that exact phrasing in every building prompt.
- **"Wall-mounted" renders as roof-mounted** (A2 datacenter cooling units):
  if placement matters, say "mounted on the exterior wall below the
  roofline".
- **Reusing an existing canon is right when step-2 work is anchored on it**
  (A2 workshop/blacksmith: turnaround + keyed views + style tests already
  anchored — re-rolling would orphan them). Flag honest deviations
  (mirrored camera, extra lantern glow) to the owner instead of silently
  re-rolling.
- **Fruit/pebble counts need explicit numbers** (D1 farm-tree roll 1: "a few
  red apples" rendered ~12 oversized apples — the model reads fruit mentions
  as "feature fruit prominently"). Fix: exact count + size in the caption
  ("only three or four small red apples nestled among the leaves" → exactly
  4 on re-roll). Applies to any repeated small element (pebbles, flowers,
  straw tufts, berries on bushes).
- **Subject-list framing gives clean keyable backgrounds** (A1 buildings,
  4/4 first-roll clean greens): the verbatim block "isolated game building
  asset ... standing alone centered on a completely flat pure green
  chroma-key background color 00FF00 filling the entire frame, no ground,
  no shadow cast on the background, no vignette, no speckles, single object
  only" belongs in every family prompt template.
- **Pre-negative the subject's implied extras** (coop drew chickens despite
  "no animals"; risk correlates with what the subject implies): add an
  explicit "no <obvious occupant/emission>" per subject type (coops→chickens,
  chimney→smoke, forge→fire beyond the one glow, well→water).
- **Metal subjects drift photoreal** (silo roll 1 slightly photographic):
  re-assert "hand-painted texture detail, painterly" EARLY in the caption,
  not only in the trailing negatives.
- **Moody lighting drags the chroma key down with it** (C2 enemies, roll 1:
  "heavy overcast moody lighting" rendered the backdrop at RGB(0,160,7) /
  (0,207,11) / (0,163,39) — uniform but dim, dom spanning 124-160). No
  fixed dom ramp can key those without eating the gardener's tunic
  (dom <=120). Fixed two ways: `cleanup.py` gains `key_out_tolerant()`
  (border-connected color-tolerance flood, 1px feather + despill —
  verified clean on all 7 C1/C2 rolls and the legacy villager sheet),
  and captions now require a neutrally-lit #00FF00 backdrop
  (style-bibles universal rule) so future rolls don't need the rescue.
- **Undead glow reads weak without a named color** (rot-husk "hollow glowing
  eyes" came back pale/faint; scarecrow's "glowing orange eyes" popped).
  Fix: always name the glow hue ("faintly glowing pale-yellow eyes").
- **One roll suffices when the caption carries the full spec** (C2: anatomy
  + pose + materials + style sentence + explicit negatives, all in one
  caption → 3/3 keepers on roll 1). Front-load the spec; re-rolls are for
  defects, not for adding detail the first caption omitted.
- **Structured panel grids die under the diamond mask + iso squash**
  (ground-farm scifi, roll 1: big panel seams cut by the diamond produced a
  kaleidoscope X at the center; edge accents became random vertex blobs).
  Fix: for ground textures request *fine small uniform* plating so the diamond
  cut reads as natural paneling; keep large seams/glow strips off ground
  textures entirely (they belong on buildings, where the mask is not applied).
