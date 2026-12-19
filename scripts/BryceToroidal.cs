using Godot;

/// <summary>
/// BRYCE Task 5 hovering toroidals: six chrome-white tori drifting on
/// slow sine paths, each cradling a small inverted-cone fluid bowl whose
/// surface sloshes against the container's motion via BryceShapes.SloshSim
/// (spring 26 / damper 5.5 / tilt clamp +/-0.35, dt clamped <= 0.05 inside
/// Step - review focus #4's anti-pop guard, verbatim CrystalButton physics).
///
/// Per toroidal i: center drifts around its OWN show-zone anchor
/// (ShowZones[i]): x = zone.X + sin(t*0.35 + i*2.1) * 0.55,
/// y = zone.Y + sin(t*0.9 + i) * 0.15, z = zone.Z.
///
/// Owner complaint round ("I want toroidals"): the first cut drifted all
/// six on one column (x = sin*1.6 around 0, y 0.6, z -1) - BEHIND the menu
/// bar column and buried among the crystals, so the family was invisible
/// in practice. The six now spread across the zones the owner actually
/// looks at - the EMPTY right half (x ~ +2.5..+5.5) and upper volume
/// (y ~ 0.5..3) - interleaved with the right-half chrome balls (which
/// mostly live nearer the camera, z >= 0.2, so the toroidals layer behind
/// them) and scaled 1.4x so the ring + sloshing bowl read at menu
/// distance. The shell is one shared TorusMesh
/// (inner 0.5, outer 0.72 - the MenuDemo chrome-ring proportions) under one
/// shared OPAQUE real-mirror material (shaded StandardMaterial3D, Metallic 1
/// / Roughness 0.06 - the engine IBL on it samples MenuBryce's live
/// ReflectionProbe; the mirror-chrome upgrade replaced the fake-chrome env
/// shader, which only ever painted a sky ramp) plus a 1.03x inline
/// ChromeShaderCode style veil (ramp + sun + accent + fresnel + dither, low
/// alpha) over it. Opaque means default depth write, and the water/bowl
/// stack still can't blend-order-swap: the bowl blends over the opaque
/// depth-writing mirror shell (and over the depth-draw-never veil).
/// The bowl is the shared ConeMesh(0.45, 0.3) rotated
/// tip-down, carrying the FluidShaderCode with fillUp=0 so the liquid pools
/// at the tip end - the bottom of the inverted bowl - and a per-toroidal
/// tilt uniform from its own SloshSim. The bowl sits +0.05 toward the
/// camera of its shell so the transparent sort distance is unambiguous
/// frame-to-frame (halo precedent).
///
/// Slosh axis + gain (documented deviation, see task report): the brief
/// names the node's y, but the verification gate is "surface leans OPPOSITE
/// the DRIFT direction" and the drift is on x; a y-fed tilt oscillates at
/// the bob frequency with zero correlation to drift direction. The drift
/// axis (x) is fed into the UNMODIFIED SloshSim instead, keeping its sign
/// convention (target = -acc * 0.02: the surface leans against container
/// acceleration, like liquid in a moving cup). TiltGain scales the pushed
/// Tilt because SloshSim's raw target for a pure sinusoid peaks at ~0.001 -
/// sub-perceptual in-shader (CrystalButton's visible slosh rides click
/// jolts, which toroidals don't have); x115 lands the peak lean at ~0.16,
/// ~4x the shader's base surface ripple (+/-0.035), still well under the
/// +/-0.35 clamp so nothing clips.
///
/// Perf (60fps constraint): meshes + shell material shared across the
/// family, motion constants precomputed, Tick writes struct transforms and
/// uniform floats/structs only - zero per-frame heap allocations.
/// </summary>
public partial class BryceToroidal : Node3D
{
	private const int Count = 6;

	// Show-zone motion constants: each toroidal drifts around its own
	// ShowZones anchor (x amp/speed/phase step, y base/amp/speed). DriftAmp
	// shrank 1.6 -> 0.55 so the family stays inside its right-half zone
	// instead of sweeping the bar column (TiltGain compensates - see below).
	private const float DriftAmp = 0.55f;
	private const float DriftSpeed = 0.35f;
	private const float DriftPhaseStep = 2.1f;
	private const float BobAmp = 0.15f;
	private const float BobSpeed = 0.9f;

	// "I want toroidals man": the six anchors spread across the frame's
	// EMPTY right half + upper volume - the menu bars own the left-center
	// column (keep-out x [-6.0, 0.9]) and the footer the bottom band, so
	// x ~ 2.7..5.1 / y ~ 0.8..2.9 is the ground the owner's eye actually
	// travels. Varied heights + staggered z (-0.7..-2.0, behind every bar
	// face and interleaved with the chrome balls, which sit mostly at
	// z >= 0.2 - nearer the camera, so the pair reads layered, never
	// z-fighting: spheres vs tori share no coplanar surface). Drift ranges:
	// x [2.15, 5.65], y [0.65, 3.05] - every position stays clear of both
	// keep-out rectangles, and MenuKeepOut still guards every frame.
	private static readonly Vector3[] ShowZones =
	{
		new(2.7f, 0.8f, -1.0f),   // low right, the near garnish
		new(3.5f, 1.7f, -1.7f),   // mid right, deep
		new(4.3f, 2.5f, -0.7f),   // high right, near
		new(5.1f, 1.2f, -1.4f),   // far right, mid-low
		new(3.1f, 2.9f, -2.0f),   // upper middle-right, deepest
		new(4.7f, 2.0f, -1.1f),   // right of the headline ball, mid
	};

	// "Bigger where they read": 1.4x on the root scales ring + bowl + sort
	// bias together (shared meshes untouched): outer ring radius 0.72 ->
	// ~1.0, bowl rim 0.45 -> 0.63 - unmistakable at menu distance.
	private const float FamilyScale = 1.4f;

	// Chrome treatment pass (owner feedback: "I don't see the chrome"): the
	// shell is OPAQUE fake chrome now (BryceShapes.ChromeShaderCode) - the
	// old alpha-0.5 ghost ring never read as metal. No alpha constant left.

	// Depth band: every anchor z sits in [-2.0, -0.7] - behind the bars'
	// back plane (z >= -0.25) and behind most chrome balls, so depth
	// occlusion - not luck - keeps the furniture legible and the family
	// layered behind the near swarm.

	// Presentation tilt: the camera sits below most of the show-zone anchors
	// (y 0.65..3.05 vs camera y 0.4), so the OLD 0.85 rad (~49 deg) left the
	// bowl's liquid mass (pooled at the tip end) hidden behind the ring's
	// lower tube - the captures showed hollow rings with only a thin liquid
	// crescent (task-5 report's own Concern #1). 1.12 rad (~64 deg) tips the
	// hole axis 26 deg above horizontal toward the camera: the ring reads as
	// a more open ellipse AND the camera looks ~40 deg straight into the
	// bowl, so the liquid mass shows through the opening. Still short of
	// "hole axis all the way at the camera" (~90 deg), the angle the task-5
	// isolation capture proved makes the liquid walls read edge-on. rotX
	// leaves world X untouched, so the shader's UV.x lean maps to world-x
	// drift.
	private const float FaceTilt = 1.12f;

	// Bowl presence: 1.15x on the bowl node (effective 1.61x with the root)
	// nests the rim (0.45 -> 0.725 vs the ring's 0.7 hole radius) into the
	// tube - a basin cradled IN the ring, not floating loose inside it -
	// and grows the liquid silhouette enough to read at menu distance.
	private const float BowlScale = 1.15f;

	// Sort-lock bias: bowl +0.05 toward the camera of its shell so the pair
	// never trades blend order frame-to-frame (Task 4 halo precedent).
	private const float BowlZBias = 0.05f;

	// See class doc: SloshSim's raw sinusoidal tilt is sub-perceptual, so the
	// pushed Tilt is gained. The drift amp shrank 1.6 -> 0.55 (show-zone
	// anchors), which cuts the peak drift acceleration 0.196 -> 0.067, so the
	// gain rose 40 -> 115 to land the SAME peak lean ~0.16 - clearly
	// asymmetric across the bowl (base surface ripple +/-0.035) and well
	// under the +/-0.35 clamp, so nothing clips and the lean stays
	// perceptible.
	private const float TiltGain = 115f;

	// Ruled fix (reviewer Minor #1): the GAINED value pushed to the shader is
	// clamped to +/-0.3 as cheap insurance - a dt hitch the sim's internal
	// clamp can't fully absorb must never hand the bowl a wild lean.
	private const float TiltPushClamp = 0.3f;

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled (struct property, no allocations). Tick passes the
	/// components through as-is into each bowl's fluid material.</summary>
	public Color Accent { get; set; }

	// Shared geometry: one torus + one bowl cone across all six.
	private Mesh _torusMesh = null!;
	private Mesh _bowlMesh = null!;

	// Shared mirror-chrome pair (the rings have no per-toroidal variation):
	// _shellMat is the OPAQUE mirror core - shaded StandardMaterial3D
	// (Metallic 1 / Roughness 0.06) whose engine IBL samples MenuBryce's
	// live ReflectionProbe (Godot 4.7 feeds probes only through the
	// standard-material path). _styleMat is the inline ChromeShaderCode
	// veil (ramp + sun + accent + fresnel + dither, low alpha,
	// depth_draw_never) on a 1.03x shell node over each ring. One instance
	// of each across all six.
	private StandardMaterial3D _shellMat = null!;
	private ShaderMaterial _styleMat = null!;

	// Per-toroidal state: drift root + own fluid material (each bowl's tilt
	// uniform differs) + own SloshSim (lazily seeded on first Tick so the
	// first Step can't spike - BryceShapes.SloshSim seeding contract).
	private readonly Node3D[] _roots = new Node3D[Count];
	private readonly ShaderMaterial[] _bowlMats = new ShaderMaterial[Count];
	private readonly BryceShapes.SloshSim?[] _slosh = new BryceShapes.SloshSim?[Count];

	// Tick clock for the SloshSim dt (SloshSim itself clamps <= 0.05).
	private float _lastT;
	private bool _haveLastT;

	public override void _Ready()
	{
		// ---- Shared geometry -------------------------------------------------
		// TorusMesh lies flat in XZ (hole along +Y, MenuDecor/BryceColumns
		// precedent), MenuDemo chrome-ring segment counts.
		_torusMesh = new TorusMesh { InnerRadius = 0.5f, OuterRadius = 0.72f, Rings = 24, RingSegments = 8 };
		_bowlMesh = BryceShapes.ConeMesh(0.45f, 0.3f);

		// ---- Shared materials ------------------------------------------------
		// Mirror chrome (owner decision "Upgrade to real mirrors"): the ring
		// is an OPAQUE shaded StandardMaterial3D - Metallic 1 / Roughness
		// 0.06 - whose engine IBL samples the layer's live ReflectionProbe
		// (no Transparency, default depth write: real metal reads only with
		// nothing blending over it, and the bowl can never blend-order-swap
		// against a depth-writing opaque). The style veil (_styleMat, inline
		// ChromeShaderCode, low alpha, depth_draw_never) rides a 1.03x shell
		// node over the ring; its +0 sort bias is the root's own, and the
		// bowl's +0.05 bias keeps the bowl last in the transparent pass.
		_shellMat = new StandardMaterial3D
		{
			Metallic = 1.0f,
			Roughness = 0.06f,
			AlbedoColor = new Color(0.85f, 0.92f, 1.0f),
		};
		_styleMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.ChromeShaderCode } };

		for (int i = 0; i < Count; i++)
		{
			var root = new Node3D { Name = $"Toroidal{i}", Scale = Vector3.One * FamilyScale };
			_roots[i] = root;
			AddChild(root);

			// Shell: shared mesh + shared mirror material, centered on the
			// root, tilted toward the camera (FaceTilt). The style veil is a
			// 1.03x node over it with the same tilt; both ride the root's
			// drift, so no per-frame sync is needed.
			root.AddChild(new MeshInstance3D
			{
				Name = "Shell",
				Mesh = _torusMesh,
				MaterialOverride = _shellMat,
				Rotation = new Vector3(FaceTilt, 0f, 0f),
			});
			root.AddChild(new MeshInstance3D
			{
				Name = "StyleShell",
				Mesh = _torusMesh,
				MaterialOverride = _styleMat,
				Rotation = new Vector3(FaceTilt, 0f, 0f),
				Scale = Vector3.One * 1.03f,
			});

			// Bowl: shared cone mesh, inverted (tip down) then tilted with
			// the shell so it reads as a basin cradled in the ring; own
			// fluid material per toroidal because the tilt uniform is
			// per-sim. fillUp=0 pools the liquid at the UV.y=1 (tip) end -
			// the bottom of the inverted bowl. The +z sort bias is applied
			// on the unrotated root, so it stays a true camera-side offset.
			var bowlMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.FluidShaderCode } };
			bowlMat.SetShaderParameter("fillUp", 0.0f);
			bowlMat.SetShaderParameter("boost", 0.0f);
			_bowlMats[i] = bowlMat;
			root.AddChild(new MeshInstance3D
			{
				Name = "Bowl",
				Mesh = _bowlMesh,
				MaterialOverride = bowlMat,
				Rotation = new Vector3(FaceTilt + Mathf.Pi, 0f, 0f), // invert + face camera
				Scale = Vector3.One * BowlScale,
				Position = new Vector3(0f, 0f, BowlZBias),
			});
		}
	}

	/// <summary>Advance the toroidals: drift transforms, per-bowl SloshSim
	/// integration of the drift axis, and the fluid time/accent/tilt
	/// uniforms. Called every frame from MenuBryce._Process while Enabled;
	/// struct writes and uniform pushes only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// dt for the sim from the shared clock; SloshSim.Step clamps to
		// <= 0.05 internally (review focus #4), and the first frame seeds
		// instead of stepping so there is no startup spike.
		float dt = _haveLastT ? t - _lastT : 0f;
		_lastT = t;
		_haveLastT = true;
		if (dt <= 0f) dt = 1f / 60f;

		// Mirror chrome: tint the metallic albedo (the rings' reflection
		// color) and the style veil's accent streak / fresnel rim with the
		// live accent (pass-as-is, CrystalButton precedent). Struct Color /
		// uniform writes only; materials are shared by all six rings.
		_shellMat.AlbedoColor = new Color(
			Mathf.Lerp(0.85f, Accent.R, 0.22f),
			Mathf.Lerp(0.92f, Accent.G, 0.22f),
			Mathf.Lerp(1.00f, Accent.B, 0.22f));
		_styleMat.SetShaderParameter("accent_tint", new Vector3(Accent.R, Accent.G, Accent.B));

		// Loop-invariant: the bowl tint depends only on the live accent, so
		// compute it once per Tick instead of six times (hoisted out of the
		// loop; struct math, still allocation-free).
		Vector3 bowlAccent = BowlTint(Accent);

		for (int i = 0; i < Count; i++)
		{
			Vector3 zone = ShowZones[i];
			float x = zone.X + Mathf.Sin(t * DriftSpeed + i * DriftPhaseStep) * DriftAmp;
			float y = zone.Y + Mathf.Sin(t * BobSpeed + i) * BobAmp;
			// Menu keep-out guard, every frame (owner rule): the show zones
			// sit clear of both keep-out rectangles by construction, so this
			// is a no-op today - it only fires if the anchors or drift
			// constants ever move a bowl toward the furniture column.
			_roots[i].Position = BryceShapes.MenuKeepOut(new Vector3(x, y, zone.Z));

			// Slosh: feed the DRIFT axis (see class doc) into the verbatim
			// spring-damper; the surface leans against container acceleration.
			if (_slosh[i] == null)
			{
				_slosh[i] = new BryceShapes.SloshSim(x); // seed with the start position
			}
			else
			{
				_slosh[i]!.Step(x, dt);
			}

			// Fluid uniforms: shared clock, gained tilt, and the DEEP-WATER
			// bowl tint (see BowlTint, hoisted above the loop). Pass-as-is
			// vector writes; materials are per-toroidal because the tilt
			// differs.
			_bowlMats[i].SetShaderParameter("time", t);
			_bowlMats[i].SetShaderParameter("accent", bowlAccent);
			_bowlMats[i].SetShaderParameter("tilt", Mathf.Clamp(_slosh[i]!.Tilt * TiltGain, -TiltPushClamp, TiltPushClamp));
		}
	}

	/// <summary>Bowl liquid tint: the live accent darkened to 40% and pulled
	/// 30% toward deep indigo. The isolation probe proved the bowl renders
	/// and the 1.12 rad FaceTilt shows its liquid - but scene-side the
	/// undarkened liquid camouflaged into the bright accent-cyan prisms,
	/// crystals and water (task-5 Concern #1's blend camouflage, prism-field
	/// edition: hollow-looking rings in every committed capture). Deep-water
	/// indigo inside the bright chrome ring is the luminance contrast that
	/// makes the bowl + its meniscus lean unmistakable, and it stays derived
	/// from the live accent so the family rides the palette (settings screen
	/// -> dark amber bowls). Struct math only, allocation-free.</summary>
	private static Vector3 BowlTint(Color accent) => new(
		Mathf.Lerp(accent.R * 0.40f, 0.08f, 0.30f),
		Mathf.Lerp(accent.G * 0.40f, 0.18f, 0.30f),
		Mathf.Lerp(accent.B * 0.40f, 0.55f, 0.30f));
}