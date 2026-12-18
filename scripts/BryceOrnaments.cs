using Godot;

/// <summary>
/// BRYCE Task 4 ornaments: sixteen hue-shifted gel orbs on tilted orbits and
/// a 32-slab spiral crystal staircase, both living under the MenuBryce
/// LayerRoot so they inherit enabled-visibility.
///
/// ORBS: each orb i rides a ring of radius 3.0 + (i%3)*0.8 tilted by rotZ
/// of i*0.4 rad, at speed 0.25 + i*0.05 and phase i*0.9 (brief). Every orb
/// is the same three-piece stack: a gel sphere (r=0.3, unshaded alpha 0.9,
/// no depth write), a chrome core (r=0.12, unshaded white, OPAQUE so it
/// renders in the opaque pass and can never blend-order-swap), and a 1.4
/// halo quad carrying the shared radial-glow texture. The gel/halo colors
/// are the live MenuBryce Accent hue-rotated by i*0.13 per orb via
/// Color.ToHsv/FromHsv - full-strength accent value/saturation, so the
/// orbs read saturated rather than pastel under Filmic (review focus #3);
/// unshaded-mode EMISSION is ignored (BryceColumns round-3 probe), so the
/// saturation rides the albedo itself. The halo sits +0.05 toward the
/// camera of its gel so the transparent sort distance is unambiguous
/// frame-to-frame (halo always blends over gel), and BOTH gel and halo
/// carry DepthDrawMode.Disabled (sort-lock, review focus #2): with the
/// water OPAQUE, halos over water can never swap blend order.
///
/// STAIRCASE: 32 quartz slabs (BryceShapes.QuartzMesh(0.35, 0.5)) spiral
/// up at angle i*0.55, radius 2.2, y = -1.8 + i*0.16, yaw = angle; the
/// whole group spins 0.05 rad/s and each slab bobs sin(t*1.2 + i*0.3)*0.06
/// around its stored base y (brief). One shared Mesh + one shared fluid
/// Material (fillUp=1, low boost) across all 32 slabs - the fluid's own
/// meniscus/sparkle/flow shading plus the ordered-dither-free accent fill
/// keeps the slabs reading as disjointed faceted crystals, not a blob,
/// because the spiral gaps (0.55 rad at r=2.2 ~= 1.2 units between slab
/// centers vs 0.7 slab width) stay open at every height.
///
/// Perf (60fps constraint): all meshes shared across the family, all
/// orbit/spiral parameters precomputed once in _Ready, and Tick only
/// writes struct transforms + material colors/uniforms - zero per-frame
/// heap allocations.
/// </summary>
public partial class BryceOrnaments : Node3D
{
	private const int OrbCount = 16;
	private const int SlabCount = 32;

	// Brief motion constants (orbs): radius 3.0 + (i%3)*0.8, speed
	// 0.25 + i*0.05, phase i*0.9, tilt rotZ of i*0.4 rad.
	private const float OrbRadiusBase = 3.0f;
	private const float OrbRadiusStep = 0.8f;
	private const float OrbSpeedBase = 0.25f;
	private const float OrbSpeedStep = 0.05f;
	private const float OrbPhaseStep = 0.9f;
	private const float OrbTiltStep = 0.4f;

	// Brief material constants: gel alpha 0.9, hue shift i*0.13, halo
	// alpha (soft bloom, not a solid card), staircase spin/bob.
	private const float GelAlpha = 0.9f;
	private const float OrbHueStep = 0.13f;
	private const float HaloAlpha = 0.55f;
	private const float StairSpin = 0.05f;    // rad/s around Y
	private const float BobSpeed = 1.2f;
	private const float BobAmp = 0.06f;
	private const float BobPhase = 0.3f;

	// Brief staircase constants: radius 2.2, angle step 0.55, y = -1.8 + i*0.16.
	private const float StairRadius = 2.2f;
	private const float StairAngleStep = 0.55f;
	private const float StairBaseY = -1.8f;
	private const float StairRiseStep = 0.16f;

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled (struct property, no allocations). Tick hue-rotates it
	/// per orb and writes the shared fluid accent uniform.</summary>
	public Color Accent { get; set; }

	// Shared geometry: one mesh per family (60fps constraint).
	private Mesh _gelMesh = null!;          // sphere r=0.3, all 16 orbs
	private Mesh _coreMesh = null!;         // sphere r=0.12, all 16 orbs
	private Mesh _haloMesh = null!;         // 1.4 quad, all 16 orbs
	private ArrayMesh _quartzMesh = null!;  // BryceShapes.QuartzMesh(0.35, 0.5), all 32 slabs

	// Shared materials: chrome core (opaque white) + the fluid crystal fill.
	private StandardMaterial3D _coreMat = null!;
	private ShaderMaterial _fluidMat = null!;

	// Per-orb state: root holder + precomputed orbit parameters + the
	// per-orb gel/halo materials (each orb's hue shift differs).
	private readonly Node3D[] _orbRoots = new Node3D[OrbCount];
	private readonly float[] _orbRadius = new float[OrbCount];
	private readonly float[] _orbSpeed = new float[OrbCount];
	private readonly float[] _orbPhase = new float[OrbCount];
	private readonly Basis[] _orbTilt = new Basis[OrbCount];
	private readonly StandardMaterial3D[] _gelMats = new StandardMaterial3D[OrbCount];
	private readonly StandardMaterial3D[] _haloMats = new StandardMaterial3D[OrbCount];

	// Per-slab state: the spinning group root, the slab instances and their
	// precomputed base positions (bob is a slab-local y offset).
	private Node3D _stairRoot = null!;
	private readonly MeshInstance3D[] _slabs = new MeshInstance3D[SlabCount];
	private readonly Vector3[] _slabBase = new Vector3[SlabCount];

	// Glow texture cached once (MenuTiles3D pattern) - never per-node.
	private static ImageTexture? _glowTex;

	public override void _Ready()
	{
		_glowTex ??= MenuWorld.MakeGlowTexture();

		// ---- Shared geometry -------------------------------------------------
		_gelMesh = new SphereMesh { Radius = 0.3f, Height = 0.6f, RadialSegments = 24 };
		_coreMesh = new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 12 };
		_haloMesh = new QuadMesh { Size = new Vector2(1.4f, 1.4f) }; // faces +Z (camera side)
		_quartzMesh = BryceShapes.QuartzMesh(0.35f, 0.5f);

		// ---- Shared materials ------------------------------------------------
		// Chrome core: opaque unshaded white (MenuDemo orb-core tint) - the
		// opaque pass can't blend-order-swap against anything.
		_coreMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = new Color(0.949f, 0.973f, 1f),
		};
		// Crystal fill: the CrystalButton fluid shader, one shared material
		// for all 32 slabs. fillUp=1 pools at the UV base; boost stays low
		// (brief) - the slabs are ambient garnish, not hover-reactive.
		_fluidMat = new ShaderMaterial { Shader = new Shader { Code = BryceShapes.FluidShaderCode } };
		_fluidMat.SetShaderParameter("fillUp", 1.0f);
		_fluidMat.SetShaderParameter("boost", 0.1f);

		// ---- Orbs ------------------------------------------------------------
		for (int i = 0; i < OrbCount; i++)
		{
			// Precomputed orbit parameters (brief formulas, verbatim).
			_orbRadius[i] = OrbRadiusBase + (i % 3) * OrbRadiusStep;
			_orbSpeed[i] = OrbSpeedBase + i * OrbSpeedStep;
			_orbPhase[i] = i * OrbPhaseStep;
			// Tilt ring: the orbit circle starts in the XZ plane (horizontal);
			// rotZ of i*0.4 rad tips each ring to its own gyroscopic lean.
			_orbTilt[i] = new Basis(new Vector3(0f, 0f, 1f), i * OrbTiltStep);

			var root = new Node3D { Name = $"Orb{i}" };
			_orbRoots[i] = root;
			AddChild(root);

			// Gel shell: unshaded alpha 0.9, depth-write OFF (sort-lock,
			// review focus #2). Per-orb material because the hue shift is
			// per-orb; the mesh is shared.
			var gelMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			};
			_gelMats[i] = gelMat;
			root.AddChild(new MeshInstance3D
			{
				Name = "Gel",
				Mesh = _gelMesh,
				MaterialOverride = gelMat,
			});

			// Chrome core: opaque, shared mesh + material, centered in gel.
			root.AddChild(new MeshInstance3D
			{
				Name = "Core",
				Mesh = _coreMesh,
				MaterialOverride = _coreMat,
			});

			// Halo: shared glow-textured quad, DepthDrawMode.Disabled
			// (sort-lock). +0.05 z bias toward the camera pins the halo's
			// transparent sort distance ahead of its own gel so the pair
			// can never trade blend order frame-to-frame.
			var haloMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
				AlbedoTexture = _glowTex,
			};
			_haloMats[i] = haloMat;
			root.AddChild(new MeshInstance3D
			{
				Name = "Halo",
				Mesh = _haloMesh,
				MaterialOverride = haloMat,
				Position = new Vector3(0f, 0f, 0.05f),
			});
		}

		// ---- Spiral crystal staircase ----------------------------------------
		_stairRoot = new Node3D { Name = "Staircase" };
		AddChild(_stairRoot);
		for (int i = 0; i < SlabCount; i++)
		{
			float angle = i * StairAngleStep;
			var basePos = new Vector3(
				Mathf.Cos(angle) * StairRadius,
				StairBaseY + i * StairRiseStep,
				Mathf.Sin(angle) * StairRadius);
			_slabBase[i] = basePos;
			var slab = new MeshInstance3D
			{
				Name = $"Slab{i}",
				Mesh = _quartzMesh,
				MaterialOverride = _fluidMat,
				Position = basePos,
				Rotation = new Vector3(0f, angle, 0f), // yaw = angle (brief)
			};
			_slabs[i] = slab;
			_stairRoot.AddChild(slab);
		}
	}

	/// <summary>Advance the ornaments: orb positions on their tilted rings,
	/// per-orb hue-shifted gel/halo colors from the live accent, the fluid
	/// time/accent uniforms and the staircase spin + per-slab bob. Called
	/// every frame from MenuBryce._Process while Enabled; struct writes and
	/// uniform pushes only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// Shared fluid material: time + accent (pass-as-is ruling, sRGB
		// components treated as linear per CrystalButton precedent).
		_fluidMat.SetShaderParameter("time", t);
		_fluidMat.SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));

		// Orbs: one HSV decomposition of the accent, then a hue rotate per
		// orb (i*0.13). Full s/v kept from the accent - the gel albedo IS
		// the accent hue at full strength, so nothing washes toward pastel
		// under Filmic (review focus #3).
		Accent.ToHsv(out float h, out float s, out float v);
		for (int i = 0; i < OrbCount; i++)
		{
			float a = _orbPhase[i] + _orbSpeed[i] * t;
			// Menu keep-out (owner rule): orbits sweep z +/-4.6 through the
			// bars' world column; anything in front of the bar plane there is
			// pushed behind it, so the bars stay legible by depth occlusion
			// while the orbit keeps its full radius elsewhere. Struct math,
			// no allocations.
			_orbRoots[i].Position = BryceShapes.MenuKeepOut(_orbTilt[i] *
				new Vector3(Mathf.Cos(a) * _orbRadius[i], 0f, Mathf.Sin(a) * _orbRadius[i]));

			Color shifted = Color.FromHsv(Mathf.PosMod(h + i * OrbHueStep, 1f), s, v);
			_gelMats[i].AlbedoColor = new Color(shifted.R, shifted.G, shifted.B, GelAlpha);
			_haloMats[i].AlbedoColor = new Color(shifted.R, shifted.G, shifted.B, HaloAlpha);
		}

		// Staircase: group spin about Y + per-slab bob around the stored
		// base y (slab-local offset, brief). Slab positions are clamped in
		// WORLD space (the spinning root rotates them): the spiral ring
		// reaches z +/-2.2, so front slabs crossing the bars' column get
		// pushed behind the bar plane via the root's affine inverse. Struct
		// math only - Basis/Transform ops, no per-frame allocations.
		_stairRoot.Rotation = new Vector3(0f, StairSpin * t, 0f);
		// Local Transform (not GlobalTransform: that propagates on tree
		// notification and can read stale mid-frame). The ancestor chain
		// (MenuWorld/MenuBryce/LayerRoot/BryceOrnaments) is all identity at
		// the origin, so local == world here.
		Transform3D stairXform = _stairRoot.Transform;
		for (int i = 0; i < SlabCount; i++)
		{
			Vector3 p = _slabBase[i];
			Vector3 world = stairXform * new Vector3(
				p.X,
				p.Y + Mathf.Sin(t * BobSpeed + i * BobPhase) * BobAmp,
				p.Z);
			_slabs[i].Position = stairXform.AffineInverse() * BryceShapes.MenuKeepOut(world);
		}
	}
}