using Godot;

/// <summary>
/// BRYCE marble colonnade: six fake-lit columns ringing the scene at radius
/// 5.5, each a CylinderMesh shaft capped by two TorusMesh rings (base +
/// capital) standing on the y=-3.35 checker floor so the bases sit in the
/// Task 2 water. The marble is a value-noise vein shader darkening a
/// white-gray albedo toward an ACCENT-TINTED gray (structural accent: the
/// scene behind the stone is the same cyan, so glint-only accents
/// camouflage), lit entirely in-shader (no engine lights): a wrapped
/// half-lambert from a fixed key direction, a broad multiplicative accent
/// sheen band on the key-lit side, and a view-dependent polished specular
/// (tight clipped core + vein-gated gloss lobe) added on top of the veined
/// albedo for the 90s tech-demo marble read - MenuBryce pushes the live
/// Accent into the lightTint uniform every frame, so all of it rides the
/// screen palette. The lobes ride the ALBEDO write because unshaded-mode
/// EMISSION is ignored on this path (round-3 probe). A 4x4 Bayer ordered
/// dither (same as the water) keeps the fake-lit gradients banding-free.
///
/// Placement note: the ring center is pushed +0.4 toward the camera.
/// Measured against the live camera (the main screen sits punched in at
/// z=7.7, not 9.4): at +0.4 the side pair frames the screen edges fully
/// on-screen (~px 180/1740, clear of the menu bar's left edge at ~px 260),
/// the near pair reads as ~60px foreground slivers at the very edges, and
/// the far pair adds depth behind the menu. At radius 5.5 centered on the
/// origin the side columns would land inside the menu bar plane. The radius
/// is clamped by the camera frustum width so narrower windows pull the ring
/// in instead of pushing columns off-frame.
///
/// One shared shaft Mesh + one shared cap Mesh + one shared MarbleMat for the
/// whole family (60fps constraint); no per-frame work at all - the columns
/// are static, only the lightTint uniform moves.
/// </summary>
public partial class BryceColumns : Node3D
{
	// Brief constants: ring radius 5.5, column height 3.5.
	private const float RingRadius = 5.5f;
	private const float ColumnHeight = 3.5f;
	private const float FloorY = -3.35f;      // checker floor / water bed
	private const float RingCenterZ = 0.4f;    // ring pushed toward the camera (see class doc)

	/// <summary>The columns' shader material: uniform lightTint:Vector3
	/// (sRGB accent components passed through as-is, CrystalButton precedent),
	/// pushed from MenuBryce._Process.</summary>
	public ShaderMaterial MarbleMat { get; private set; } = null!;

	public override void _Ready()
	{
		MarbleMat = new ShaderMaterial { Shader = new Shader { Code = MarbleShaderCode } };

		// Shared geometry for all six columns: smooth-normaled cylinder shaft
		// (slight taper, entasis-style) + torus base/capital rings. Godot's
		// TorusMesh lies flat in XZ (hole along +Y) like MenuDemo's chrome
		// ring, so the caps need no rotation.
		var shaft = new CylinderMesh
		{
			TopRadius = 0.24f,
			BottomRadius = 0.28f,
			Height = ColumnHeight,
			RadialSegments = 24,
		};
		var cap = new TorusMesh { InnerRadius = 0.30f, OuterRadius = 0.48f, Rings = 28, RingSegments = 10 };
		float capTube = (0.48f - 0.30f) * 0.5f; // 0.09

		float radius = PlacementRadius();
		for (int i = 0; i < 6; i++)
		{
			float a = i * Mathf.Tau / 6f;
			var column = new Node3D
			{
				Name = $"Column{i}",
				Position = new Vector3(Mathf.Cos(a) * radius, 0f, RingCenterZ + Mathf.Sin(a) * radius),
			};
			AddChild(column);
			column.AddChild(new MeshInstance3D
			{
				Name = "Shaft",
				Mesh = shaft,
				MaterialOverride = MarbleMat,
				// Shaft spans the full 3.5 from the floor up.
				Position = new Vector3(0f, FloorY + ColumnHeight * 0.5f, 0f),
			});
			column.AddChild(new MeshInstance3D
			{
				Name = "Base",
				Mesh = cap,
				MaterialOverride = MarbleMat,
				// Base ring half-sunk at the waterline: the opaque water
				// (surface -3.30..-3.07 with the Task 2 trough bias) hides the
				// lower half and the crests wash over it - no z-fight, the
				// crossing is a clean opaque-vs-opaque intersection.
				Position = new Vector3(0f, FloorY + capTube + 0.01f, 0f),
			});
			column.AddChild(new MeshInstance3D
			{
				Name = "Capital",
				Mesh = cap,
				MaterialOverride = MarbleMat,
				// Capital ring centered on the shaft top so it overhangs it.
				Position = new Vector3(0f, FloorY + ColumnHeight - capTube * 0.5f, 0f),
			});
		}
	}

	/// <summary>Ring radius from the live camera frustum: the brief's 5.5 at
	/// 16:9, clamped inward (never outward) on narrower viewports so the side
	/// columns stay on screen. Same frustum-width construction as
	/// MenuWorld.ComputeLayout.</summary>
	private float PlacementRadius()
	{
		var cam = GetViewport().GetCamera3D();
		if (cam == null) return RingRadius;
		var rect = GetViewport().GetVisibleRect();
		float aspect = rect.Size.Y > 0.5f ? rect.Size.X / rect.Size.Y : 16f / 9f;
		float visW = 2f * Mathf.Tan(Mathf.DegToRad(cam.Fov) * 0.5f) * cam.Position.Z * aspect;
		return Mathf.Min(RingRadius, visW * 0.5f - 2.9f);
	}

	/// <summary>Marble shader. Fragment-only logic on world-space varyings:
	/// value-noise veins (brief formula, verbatim thresholds) darken the
	/// albedo toward gray; wrapped half-lambert fake key light; tight
	/// view-dependent specular (warm-white clipped core + accent-tinted
	/// vein-gated gloss) added on the veined albedo; 4x4 Bayer ordered
	/// dither. No engine lights, no time uniform - the stone is static.</summary>
	public const string MarbleShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_back;

uniform vec3 lightTint : source_color = vec3(0.0, 0.898, 1.0);

varying vec3 v_normal_w;
varying vec3 v_pos_w;

// Same value-noise pair as BryceShapes.FluidShaderCode / the water family.
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p)
{
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x),
	           mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

// 4x4 Bayer ordered dither (branchless, verbatim from BryceWater) - kills
// banding on the fake-lit cylinder gradients.
float bayer4(vec2 p)
{
	vec2 q = floor(p);
	float x0 = mod(q.x, 2.0), y0 = mod(q.y, 2.0);
	float x1 = mod(floor(q.x * 0.5), 2.0), y1 = mod(floor(q.y * 0.5), 2.0);
	float h0 = mod(2.0 * x0 + 3.0 * y0, 4.0);
	float h1 = mod(2.0 * x1 + 3.0 * y1, 4.0);
	return (4.0 * h0 + h1) / 16.0;
}

void vertex()
{
	// World-space normal + position for the fake light, view vector and vein
	// coordinates: same construction as BryceWater's vertex().
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_pos_w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment()
{
	vec3 n = normalize(v_normal_w);

	// Vein coordinates: world XZ plus a y-shear so shaft veins run (mostly)
	// vertical like poured stone and the cap rings get a radial pattern.
	vec2 p = v_pos_w.xz + v_pos_w.y * vec2(0.35, 0.21);
	float veins = smoothstep(0.02, 0.0, abs(noise(p * 3.0) + noise(p * 7.0) * 0.5 - 0.6));

	// White-gray marble darkened along the veins toward an ACCENT-TINTED
	// gray. Structural accent (review fix #1): the scene behind the marble is
	// the same cyan as the accent, so a glint-only accent camouflages;
	// accent-colored veins read as stone pigment at a glance instead.
	vec3 veinCol = mix(vec3(0.42, 0.43, 0.46), lightTint * 0.45, 0.85);
	vec3 col = mix(vec3(0.84, 0.84, 0.87), veinCol, veins * 1.0);

	// Fake-lit (brief formula): wrapped half-lambert key from the fixed world
	// direction - the 0.55 floor keeps the away faces readable, not washed
	// out. Roughness reads from the specular alone; no engine lights in play.
	vec3 L = normalize(vec3(0.4, 0.8, 0.45));
	float ndl = dot(n, L) * 0.5 + 0.5;
	col *= 0.55 + 0.45 * ndl;
	// Broad accent sheen on the key-lit side of every shaft/cap (review fix
	// #1, round 1 - kept): multiplicative hue shift (drops R, keeps G/B),
	// because additive cyan on near-white albedo compresses away under
	// Filmic. Wide and soft by design; the tight polished response below is
	// view-dependent.
	float sheen = pow(max(dot(n, L), 0.0), 3.0);
	col *= mix(vec3(1.0), lightTint * 1.2, sheen * 0.8);

	// Ordered dither (FRAGCOORD is Godot's gl_FragCoord).
	col += (bayer4(FRAGCOORD.xy) - 0.5) * 0.04;

	// Polished gloss (owner: polished and shiny - 90s tech-demo marble):
	// view-dependent half-vector specular ADDED on top of the veined albedo
	// inside the single pure ALBEDO write. Calibrated against the MEASURED
	// ndh field (round-3 probe: shaft normals cap ndh at ~0.975, peaking at
	// x~166/1772 on the side pillars), not the ideal 1.0 - a pow-160+ core
	// evaluates to <0.02 at that ceiling and can never clip. The world
	// environment tonemaps FILMIC at 1.12 exposure (MenuWorld), capping
	// linear 1.0 near ~218/255 sRGB, so the core drives ~13 linear
	// (gain 64 x peak 0.20) for a tight clipped >=240 stripe that tracks the
	// shaft curvature on every pillar; the pow-24 gloss is vein-gated so the
	// far column's stone stays legible under it. EMISSION is ignored by this
	// unshaded path (constant-0.5 probe: byte-identical output), so the
	// lobes ride ALBEDO; the additive form keeps the teal veins legible
	// off-stripe.
	// Polished gloss (owner: polished and shiny - 90s tech-demo marble):
	// view-dependent half-vector specular ADDED on top of the veined albedo
	// inside the single pure ALBEDO write. Calibrated against the MEASURED
	// response curves (round-3 ramp probe): shaft normals cap ndh at ~0.95,
	// and this scene's stack - Filmic shoulder at 1.12 exposure plus the
	// side pillars' thin bright-fog blend - maps ANY albedo above ~1.0 to the
	// same ~202/255 sRGB ceiling (albedo 1.0 -> 203, 2.0 -> 201, 3.7 -> 199;
	// only fog-heavy far content reaches 255). So the core drives albedo to
	// ~2 (gain 64 x pow-64 peak) for the tightest, brightest stripe this
	// stack physically allows, tracking the shaft curvature on every pillar;
	// the pow-24 gloss is vein-gated so the fog-bright far column keeps its
	// stone legible. EMISSION is ignored by this unshaded path (constant-0.5
	// probe: byte-identical output), so both lobes ride ALBEDO; the additive
	// form keeps the teal veins legible off-stripe.
	vec3 H = normalize(vec3(0.35, 0.10, 0.93) + vec3(0.0, 0.0, 1.0));
	float ndh = max(dot(n, H), 0.0);
	float core = pow(ndh, 64.0);
	float gloss = pow(ndh, 24.0) * (1.0 - veins * 0.75);
	ALBEDO = max(col, vec3(0.0))
		+ vec3(1.0, 0.97, 0.92) * core * 64.0
		+ mix(lightTint, vec3(1.0, 0.97, 0.92), 0.5) * gloss * 0.45;
}
";
}