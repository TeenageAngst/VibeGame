# Y2K Menu Reference Spec (from `.superpowers/y2k-menu-demo.html`)

> Extracted from the owner's HTML reference demo. The menu bars and orbs in the
> reference are **3D meshes in a Three.js scene** (r186), not DOM — the DOM is
> only HUD/panel/boot chrome. All values below are verbatim from the reference.

## 1. Overall Layout

Full-viewport, no fixed design resolution. Everything is either fixed-position
DOM (`vw/vh/px + clamp()`) or 3D world space positioned relative to the camera
frustum.

**Layer stack (z-index):**

| Layer | z | Contents |
|---|---|---|
| `<canvas id="scene">` | base | Three.js WebGL canvas, `position:fixed; inset:0`, cursor:pointer, touch-action:none |
| `#vignette`, `#crt`, `#flash` | (overlay, `inset:0`, `pointer-events:none`) | full-screen post overlays |
| `#titleBlock` / `#screenHead` | 4 | screen headings (top-left) |
| `#panel` | 4 | right-side info panel (credits/about only) |
| `#hud` | 5 | top status bar |
| `#footer` | 7 | bottom button bar |
| `#toast` | 8 | transient message pill |
| `#loading` | 15 | fake load overlay |
| `#boot` | 20 | PRESS START splash |
| `#err` | 50 | error banner |

**HUD** (`#hud`): flex row, `justify-content:space-between`, `gap:12px`,
`padding: calc(10px + env(safe-area-inset-top,0px)) 16px 0`. Left:
`● MEMORY CARD · 8 MB` (dot color `#3dff8f`). Right: `#hudRight` =
`"<SCREEN NAME> · 60Hz"` (updated per screen).

**Title block** (main screen only): `position:fixed; left:4.5vw; top:7.5vh`.
"VIBEGAME" chrome title + subtitle "Y2K Menu System · Demo Disc". Hidden on
other screens: `.hidden{opacity:0; transform:translateX(-30px)}`, transition
`.35s`.

**Screen head** (all non-main screens): `fixed; left:4.5vw; top:8vh`; screen
name (chrome text) + tagline; hidden by default (`translateX(-24px)`), shown via
`.show`, transition `.35s`.

**Panel**: `fixed; right:4vw; top:24vh; width:min(430px,42vw); max-height:52vh`.
Enter animation: from `translateY(18px) rotateX(6deg)` → none,
`transition: opacity .4s, transform .4s`.

**3D layout** (computed in `layout()`): camera
`PerspectiveCamera(fov 55)`, position `(0, 0.4, 9.4)` landscape. Menu bars sit
on the **left**: `barX = -min(2.55, visW/2 − BAR_W/2 − 0.55)`; hero decor on
the **right**: `x = min(3.35, visW/2 − 2.2)`, `y = 0.15`, `z = −0.6`; corner
orbs at `±min(visW/2−0.85, 6.4)`, `y = −2.92`. Bar spacing `0.84` if >4 items
else `0.92`; first bar `topY = 1.05`.

## 2. Color Palette Per Screen

Base: `body` background `#020617`, base text `#eaf6ff`. Sky is a shader sphere
lerping `top`→`horizon`; fog, floor tint, accent materials and accent light all
swap per screen (lerped per-frame for sky, instant set for the rest).

`PALETTES` (exact):

| Screen | sky top | sky horizon | accent | floor tint | fog | tagline |
|---|---|---|---|---|---|---|
| **main** | `#06164a` | `#1fb6ff` | `#00e5ff` | `#9fd8ff` | `#0a2a66` | — |
| **newgame** | `#02180a` | `#1fe05a` | `#52ff6a` | `#b6ffc4` | `#063d1c` | Choose your punishment |
| **load** | `#1c0538` | `#9b3dff` | `#c86bff` | `#e2c2ff` | `#2c0a52` | Memory card · slot 1 |
| **settings** | `#2e1002` | `#ff8a1a` | `#ffb02e` | `#ffd9a3` | `#4a2004` | Adjust the machine |
| **credits** | `#2b0a3d` | `#ff7a3c` | `#ffc84d` | `#ffe3ae` | `#47184a` | The beautiful people |
| **about** | `#012a33` | `#00c9b8` | `#2ee6d6` | `#b2fff4` | `#06424a` | What is this thing |

Other fixed colors:
- **Orbs**: BACK `#ff2e88` (pink), MUSIC `#00c8ff` (cyan).
- **HUD dot** `#3dff8f`; **pad button glyphs** `#c4006b`; bar **value text**
  `#8a0050` (magenta); label text `#06263f`.
- **Sky shader**: `c = mix(horizon, top, pow(h,0.75))` where
  `h = clamp(normalize(vP).y*1.6 + 0.28, 0, 1)`, plus a horizon glow band
  `+0.35 * smoothstep(0.035,0,|y+0.06|)`.
- **Environment map** (painted 512×256 canvas): vertical gradient
  `#0a2a7a` → `#37c8ff` (42%) → `#ffffff` (52%) → `#123a66` (58%) → `#04102e`;
  radial white sun at (370,105) r 90; pink streak `rgba(255,46,136,.55)`
  rect(40,118,90,10); cyan streak `rgba(0,229,255,.6)` rect(300,132,150,8).
- **Lights**: key `DirectionalLight(0xffffff, 2.6)` @(5,8,7); accent
  `PointLight(accent, 60, dist 26, decay 1.6)` @(3.4,2.2,3.5), intensity
  pulsing `52 + sin(t*2.4)*14`; fill `PointLight(0x88bbff, 22, 24, 1.8)`
  @(−6,−1,5); ambient `0x8899bb, 0.55`.
- **Renderer**: ACESFilmic tone mapping, exposure `1.12`, sRGB output,
  `pixelRatio = min(dpr, 1.75)`; `Fog(color, near 14, far 34)`.

## 3. Typography

- **Body/UI font**: `Verdana, Tahoma, Arial, sans-serif`.
- **Display font**: `"Arial Black", Impact, Arial, sans-serif`, always
  `font-style: italic` — chrome title, screen name, panel h2, toast, pad
  buttons, loading label, canvas-drawn bar/orb labels.
- **`.chromeText`** (title + screen name): gradient text via
  `linear-gradient(180deg, #ffffff 0%, #d9f3ff 28%, #5f87a3 49%, #eaf9ff 53%,
  #7fb6d9 72%, #ffffff 100%)` + `background-clip:text; color:transparent`;
  `letter-spacing:.01em; line-height:.92`; effect
  `drop-shadow(0 2px 0 #0b2c4d) drop-shadow(0 5px 10px rgba(0,180,255,.45))`.
- Sizes/tracking:

| Element | Size | Extra |
|---|---|---|
| `#gameTitle` | `clamp(44px, 7.2vw, 96px)` | chromeText |
| `#gameSub` | `clamp(10px, 1.25vw, 15px)` | ls `.52em`, `#aee9ff`, glow `0 0 14px rgba(0,210,255,.9)`, `0 2px 3px #000`, uppercase |
| `#screenName` | `clamp(34px, 5.4vw, 68px)` | chromeText |
| `#screenTag` | 11px | ls `.42em`, `#dff4ff`, glow `0 0 12px rgba(0,200,255,.8)` |
| `#hud` | 11px | ls `.18em`, uppercase, `#cfefff`, shadow `0 1px 3px #000, 0 0 12px rgba(0,200,255,.65)` |
| `#panel h2` | 22px | ls `.04em`, `#fff`, glow `0 0 14px rgba(0,210,255,.8)` |
| `#panel p` | 14px, lh 1.65 | `#d8efff` |
| `.creditRole` | 10px | ls `.34em`, uppercase, `#8fd8ff` |
| `.creditName` | 19px | `#fff` |
| `#toast` | 14px | ls `.06em`, `#06263f` |
| `.padBtn` | 12px | ls `.08em`, `#06263f` |
| `#pressStart` | `clamp(18px, 3vw, 26px)` | ls `.14em`, `#04263f` |
| `#bootNote` | 11px | ls `.34em`, uppercase, lh 2 |
| `.loadLabel` | 16px | ls `.22em`, `#fff`, glow `0 0 16px rgba(0,210,255,.9)` |

- **Canvas-drawn bar labels** (1024×140 texture): label `italic 900 56px
  "Arial Black"` with emboss (white `rgba(255,255,255,.9)` at y+4, then
  `#06263f` on top); sub `700 25px Verdana` `rgba(6,38,63,.78)`; value
  `italic 900 40px "Arial Black"` right-aligned, emboss white then `#8a0050`;
  when no value, right-side `›` chevron `900 58px Arial` in accent color. Orb
  label sprites: `italic 900 62px "Arial Black"` white with `shadowBlur:22`
  glow in orb color.

## 4. Menu Bar / Button Design (3D bars)

Dimensions: **4.7 × 0.64 × 0.34** world units (`BAR_W=4.7, BAR_H=0.64`); body
is a rounded box (segments 3, radius 0.09), fallback plain box.

- **Body material** (`darkChromeMat`): color `0x5d7d99`, roughness 0.22,
  metalness 1.0.
- **Front face**: plane `4.58 × 0.54` at `z=+0.185`, MeshStandardMaterial
  (roughness .24, metalness .55) with the 1024×140 canvas texture described
  above. Texture composition: chrome vertical gradient `#ffffff → #c3d9e8(30%)
  → #6d8aa3(49%) → #eef9ff(53%) → #93b4ca(78%) → #e6f5ff`; accent wash over
  everything at 16% alpha; accent stripe 18px wide on the left edge + 3px white
  highlight line; two radial-gradient rivets (white→`#8fb2c9`→`#3d5a73`, r 16)
  at x=52 and x=972; rotated-45° diamond glyph (30×30, accent fill,
  `rgba(4,32,56,.75)` 4px stroke) at (112,70).
- **End caps**: chrome spheres r 0.21 at both bar ends.
- **Selection glow plate**: plane `5.45 × 1.26` at `z=−0.28`, radial glow
  texture tinted with screen accent, opacity animates
  `selAmt * (0.62 + sin(t*5)*0.14)`.
- **Under-light strip**: box `4.2 × 0.055 × 0.055` at
  `y = −BAR_H/2 − 0.045, z = 0.1`, accent color emissive; intensity `0.7` idle
  → `2.8` selected.
- **Selected state** (`selAmt` lerps toward 1 at `dt*11`): slide `x +0.38`,
  `z +0.55` toward camera, scale `1.055`, `rotation.y −0.07`. Hover (raycast)
  sets selection and plays tick sound. Cursor becomes `pointer` over
  interactive objects.
- **Idle motion**: bob `sin(t*1.7 + i*0.85) * 0.045`; slight rotation sway
  `sin(t*0.9+i)*0.035` (y), `sin(t*1.2+i*1.3)*0.02` (x).
- **Entry animation**: per bar `easeOutBack` (c=1.70158) over **0.55s**,
  staggered `delay = index * 0.09s`; slides in from `x−7`, `y−0.6`,
  `rotY −0.9`.
- **Sounds**: selection change = `sfxTick`; activate/navigate screens =
  `sfxForward` (see §7).

## 5. Decorative Elements

- **Checkerboard floor**: 256×256 canvas, `#e8f4ff` base with `#10233f`
  squares (top-left + bottom-right), repeat 16×16; plane `60 × 44` at
  `y=−3.35, z=−6`, `rotation.x=−π/2`; roughness .28 metalness .55, color =
  per-screen floor tint.
- **Mountains**: 9 flat-shaded cones, color `0x0d2148`, roughness .9,
  metalness .05; heights 2.6–5.8, bases at `y=−3.35`, spread x −15→+15.4 step
  3.8, z ≈ −11 to −14.
- **Stars/dust**: 420 points, size 0.16, radial-glow sprite (64×64 white
  radial), color `0xcfeaff`, opacity .85, depthWrite false; positions x ±22,
  y −2…11, z −8…−22.
- **Shared materials**: `chromeMat` `0xf2f8ff` r.08 m1.0; `darkChromeMat`
  `0x5d7d99` r.22 m1.0; `accentMat` accent color, r.18 m.35, emissive accent
  @0.55; `gelMat` accent, transparent opacity **0.62**, r.12, emissive @0.28;
  `wireMat` accent, wireframe, opacity 0.5. Accent/gel/wire colors and accent
  light re-tinted on every screen change.
- **Per-screen hero decor** (group at right side, each mesh spins at
  `userData.spin` rad/s and floats `sin(t*1.25+phase)*0.13`):
  - *main*: chrome torus knot (1.05, 0.34) spinning 0.55; accent torus ring
    (1.95, 0.07) rotX 1.15; gel sphere r0.52 @(−1.95,1.75); chrome cone
    (0.62,1.5,4 segs) @(2,−1.35); accent icosahedron r0.42 @(1.9,1.8).
  - *newgame*: gel icosahedron r1.35 (detail 1) + concentric wireframe
    icosahedron r1.62 counter-spinning; 4 capsules (0.24,0.85) alternating
    chrome/accent on a circle r≈2.15; dark-chrome cone @(−2.1,−1.5).
  - *load*: 5 "crystals" = octahedra scaled `y×1.9` alternating gel/chrome
    across x −1.9…1.9; "memory card" box `1.7×2.3×0.16` dark chrome tilted
    `rotZ 0.12` with accent face plane; wireframe torus ring (2.0, 0.06)
    rotX 1.3.
  - *settings*: gear = chrome torus rim (1.25, 0.30) + 9 dark-box teeth at
    r1.62 + accent sphere hub r0.52; 3 cylinder dials (r0.42) below, middle
    one accent.
  - *credits*: emissive sun sphere r1.15 (color `0xffb84d`, emissive `0xff7a1a`
    @0.75) + halo torus (1.8, 0.08) emissive `0xff9a2e` @0.5 rotX 1.25 +
    chrome/dark cones + accent octahedron.
  - *about*: wireframe sphere r1.35 + inner gel sphere r0.85 counter-rotating
    + 3 orbit torus rings (r 1.85/2.13/2.41, tube .035) at varied tilts +
    small chrome sphere @(2.25,1.9).
  - *All screens* also get 7 ambient floaters cycling sphere/octahedron/torus/
    cone in accent/chrome/gel, x −6.4…+6.4 step 2.05, y ≈ 2.7+,
    z −3.4…−5.4, spin 0.9.
- **Corner orbs** (BACK left / MUSIC right; BACK hidden on main): sphere r0.42
  (color, opacity .92, emissive .45) + chrome icosahedron core r0.2 (spins
  2.2/1.3) + chrome torus ring (0.62, 0.045, rotX 1.25, spins z 1.6) + 1.9×1.9
  glow halo plane (base opacity 0.55) + text sprite (1.55×0.39) offset
  `x ±1.18` (label on the inward side). Idle bob `sin(t*2.1 + i*2.4)*0.09`;
  hover: z `+0.4`, scale `+0.22`, halo opacity `+0.45`, emissive `0.4→1.3`.
- **Scanlines** (`#crt`): `repeating-linear-gradient(0deg, rgba(0,0,10,.22) 0
  1px, transparent 1px 3px)`, `opacity:.85`; toggled off via Settings → CRT
  FILTER.
- **Vignette**: `radial-gradient(ellipse at 50% 42%, transparent 52%,
  rgba(0,0,10,.55) 100%)`.
- **Flash transition**: `radial-gradient(circle at 50% 50%,
  rgba(255,255,255,.9), rgba(120,220,255,.25) 45%, transparent 72%)`. On every
  screen change: opacity snapped to **0.55**, then `transition: opacity .45s`
  back to 0.
- **Boot screen**: full overlay, flex column centered,
  `justify-content:flex-end; padding-bottom:15vh`; background
  `linear-gradient(180deg, rgba(0,2,18,.08) 40%, rgba(0,2,18,.55))`; fade-out
  `.55s`. PRESS START button: chrome gradient `#ffffff → #a9cddd(46%) →
  #f2fcff(52%) → #7198b2`, border `1px #eaf9ff`, `min-height:58px`,
  `padding:14px 42px`, shadow `0 14px 40px rgba(0,0,0,.6), 0 0 34px
  rgba(0,210,255,.65), inset 0 2px 0 #fff`, pulsing brightness 1→1.18 over
  **1.15s** infinite. Note text below: "Sound on · Headphones recommended /
  Click the chrome bars · Arrow keys + Enter work too".
- **Loading overlay**: `background: rgba(0,2,16,.72)`; label + track; track
  `min(420px, 78vw) × 18px`, border `1px #bfeaff`, bg `rgba(0,20,50,.8)`; fill
  = `repeating-linear-gradient(90deg, #19e3ff 0 18px, #0a7fd6 18px 24px)` with
  glow `0 0 18px rgba(0,210,255,.8)`. Fake progress: every **70ms** add
  `4 + random*11` %, hold 260ms at 100%, then hide.
- **Toast**: `fixed; left:50%; bottom:104px`; chrome gradient `#f4fbff →
  #9fc6dc(48%) → #e8f7ff(52%) → #6f93ad`; text `#06263f`; padding `11px 22px`;
  border `1px #eaf9ff`; shadow `0 10px 30px rgba(0,0,0,.55), 0 0 24px
  rgba(0,210,255,.5)`; show/hide `transition: opacity .25s, transform .25s`
  (from `translate(-50%,16px)`); auto-hides after **2400ms**.

## 6. Screen Flow & Interaction

**Boot**: PRESS START click *or any key* → init audio, play `sfxStart`, fade
boot out (`.55s`), toast `WELCOME TO VIBEGAME`. Initial screen
`go('main', silent, instant)` builds everything without sound.

**Screen change** (`go(screen, silent, instant)`): reset selection/hover → set
target palette → clear + rebuild bars (entry anim; `instant` skips it) →
rebuild hero decor → retint accent/gel/wire materials + accent light + fog +
floor → toggle titleBlock (hidden when ≠ main) and screenHead (show when ≠
main, name/tag from palette) → update `hudRight` to `"<NAME> · 60Hz"` → fill
panel (credits/about only) → hide BACK orb on main → flash → `sfxForward()`
unless silent. Sky top/horizon colors lerp toward target at **0.045/frame**;
everything else snaps.

**Items per screen**:
- **main**: NEW GAME / LOAD GAME / SETTINGS / CREDITS / ABOUT — each navigates.
  Subs: "start a fresh save", "memory card · slot 1", "sound · picture · sway",
  "who made this", "what is this thing".
- **newgame**: EASY (sub "cozy mode"), NORMAL, HARD, INSANE (sub "you will die
  farming") as radio-style values `●`/`○` (select plays `sfxForward` + toast
  `DIFFICULTY · <d>` + refreshes labels); START GAME (value `▶`, sub
  `difficulty · <current>`) → fake load "GENERATING WORLD…" → toast
  `DEMO ENDS HERE · INSERT DISC 2`.
- **load**: SLOT 01 ("day 42 · corn fields · 12:04") → fake load → back to
  main + toast; SLOT 02 ("— empty —") → `sfxError` + toast `SLOT 02 IS EMPTY`;
  SLOT 03 ("day 07 · barn saved · 03:37") → fake load → main + toast.
- **settings**: MUSIC STYLE (cycles DnB→GABBA→OFF), MUSIC VOLUME (steps +20
  mod 120: 0/20/40/60/80/100), SFX VOLUME (+15 mod 105), CRT FILTER (ON/OFF),
  CAMERA SWAY (LOW→HIGH→OFF). Every change regenerates that bar's label
  texture.
- **credits / about**: no bars at all — panel content only. Credits panel
  scrolls: 16s linear infinite loop. About is static paragraphs.

**Back**: from main → `sfxError` + toast `ALREADY HOME`; otherwise `sfxBack` +
silent `go('main')`.

**Input**: Keyboard (before start, any key = start): `ArrowUp/W` prev,
`ArrowDown/S` next (selection wraps modulo count, plays tick), `Enter/Space`
activate current bar (or goBack if no bars), `Escape/Backspace` back, `M`
cycle music style. Pointer: hover raycasts bars + orbs → hover selects (with
tick) and swaps cursor; click activates bars / clicks orbs (BACK → goBack,
MUSIC → cycleMusic). Footer buttons: `▲ PREV`, `▼ NEXT`, `○ SELECT`, `△ BACK`,
`♪ <DnB|GABBA|OFF>`.

**Camera sway**: `swayAmt` = 0 (OFF/reduced), 0.42 (LOW), 1 (HIGH); camera
`x = mouseNX*0.55*sway + sin(t*0.4)*0.16*sway`, `y = 0.4 − mouseNY*0.34*sway
+ sin(t*0.55)*0.10*sway`, always `lookAt(0, 0.1, 0)`.

## 7. Audio (synthesized live)

- Graph: master gain 0.9 → compressor (threshold −14dB, ratio 6) → output.
  `musicGain = vol/100 × 0.62`, `sfxGain = vol/100`. Delay send:
  `delayTime = 60/174×0.75 s`, feedback 0.34, lowpass 3200Hz, wet 0.5.
- Music sequencer: 16 steps/bar, 64-step loop (4 bars), chords **Am–F–C–G**
  (roots 55.00/43.65/65.41/49.00 Hz). **DnB = 174 BPM** (kick steps 0,10;
  snare 4,12; hats on evens with accents; reese bass stabs; pad; square arp
  through delay). **Gabba = 185 BPM** (four-on-floor distorted kicks via tanh
  waveshaper, hoover stabs at steps 6/11/14).
- SFX (PS2-style): **move tick** = tiny square blip 1560Hz + noise (35ms).
  **Forward** = bandpass sweep 420→2600→1500Hz over an A-major-add9 organ stab
  (440, 554.37, 659.25, 987.77, 1318.5Hz, harmonics 1–6), brass saw edge
  (220/277/329Hz, LP 700→3400), timpani sine 130→62Hz, hi-shimmer noise.
  **Back** = bandpass 2100→320Hz, glissando chords (659→392, 554→330,
  440→262), falling sine 196→82Hz, breathy noise. **Error** = double square
  beat 164.8/155.6Hz at t and t+0.13. **Start** = forward + rising triangle
  arpeggio 880/1108.7/1318.5/1760 at 90ms spacing.

## 8. Responsiveness (reference behavior)

Canvas/renderer resizes to the window on every resize; pixel ratio capped
1.75. No letterboxing, no fixed aspect. Portrait branch (aspect < 0.95):
camera z 9.4→13.1, menu scale 0.94, bars centered `barX=0` starting
`topY=0.55`, decor scaled 0.72 top-center, orbs `y=−3.12`.
`prefers-reduced-motion`: zero bobbing/float/sway, decor spin ×0.25.
