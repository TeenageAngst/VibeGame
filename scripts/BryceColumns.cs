using Godot;

/// <summary>
/// BRYCE marble colonnade: six fake-lit columns ringing the scene at radius
/// 5.5, each a CylinderMesh shaft capped by two TorusMesh rings (base +
/// capital) standing on the y=-3.35 checker floor so the bases sit in the
/// Task 2 water. The marble is a value-noise vein shader darkening a
/// white-gray albedo toward gray, lit entirely in-shader (no engine lights):
/// a wrapped half-lambert from a fixed key direction plus a tight accent-
/// tinted specular - MenuBryce pushes the live Accent into the lightTint
/// uniform every frame, so the highlights ride the screen palette. A 4x4
/// Bayer ordered dither (same as the water) keeps the fake-lit gradients
/// banding-free.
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
	/// albedo toward gray; wrapped half-lambert fake key light; tight pow-64
	/// specular tinted by the live accent; 4x4 Bayer ordered dither. No
	/// engine lights, no time uniform - the stone is static.</summary>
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
	vec3 v = normalize(INV_VIEW_MATRIX[3].xyz - v_pos_w); // fragment -> eye

	// Vein coordinates: world XZ plus a y-shear so shaft veins run (mostly)
	// vertical like poured stone and the cap rings get a radial pattern.
	vec2 p = v_pos_w.xz + v_pos_w.y * vec2(0.35, 0.21);
	float veins = smoothstep(0.02, 0.0, abs(noise(p * 3.0) + noise(p * 7.0) * 0.5 - 0.6));

	// White-gray marble darkened toward gray along the veins.
	vec3 col = mix(vec3(0.84, 0.84, 0.87), vec3(0.42, 0.43, 0.46), veins * 0.8);

	// Fake-lit (brief formula): wrapped half-lambert key from the fixed world
	// direction - the 0.55 floor keeps the away faces readable, not washed
	// out. Roughness reads from the specular alone; no engine lights in play.
	vec3 L = normalize(vec3(0.4, 0.8, 0.45));
	float ndl = dot(n, L) * 0.5 + 0.5;
	col *= 0.55 + 0.45 * ndl;
	// Specular: same pow-64 reflect(-L,N).V lobe as the brief, but keyed off
	// a low near-horizontal direction - the brief's steep key (y=0.8) reflects
	// ~40 degrees below the horizon, so on a vertical cylinder wall (all
	// normals horizontal) its pow-64 lobe is mathematically zero and the
	// accent specular the verification bar demands would never show. The low
	// key keeps the lobe on the wall normals facing the camera.
	vec3 Ls = normalize(vec3(0.35, 0.10, 0.93));
	float spec = pow(max(dot(reflect(-Ls, n), v), 0.0), 64.0);
	// Glossy accent glint: purely additive at modest strength clips
	// white-on-white (the marble albedo is already near 1 in G/B) and a
	// pow-64 lobe is narrow, so the gain is high and the lobe also eats some
	// diffuse underneath - energy-conserving-ish glossy that keeps the stripe
	// reading in the accent's hue at any lobe strength instead of clipping to
	// white or vanishing into the albedo.
	col = col * (1.0 - spec * 0.35) + spec * lightTint * 6.0;

	// Fresnel accent rim (menu_chrome/water fresnel precedent): grazing angles
	// catch the accent across the outer thirds of every shaft and cap ring, so
	// the accent specular reads on every column even where the tight pow-64
	// lobe falls off. Same n/v the lobe uses.
	col += pow(1.0 - abs(dot(n, v)), 1.5) * lightTint * 0.9;

	// Ordered dither (FRAGCOORD is Godot's gl_FragCoord).
	col += (bayer4(FRAGCOORD.xy) - 0.5) * 0.04;

	ALBEDO = max(col, vec3(0.0));
	// Small emission lift so Filmic + 8-bit don't crush the shadow side
	// toward pastel (same concern the water's emission floor addresses).
	EMISSION = ALBEDO * 0.08;
}
";
}