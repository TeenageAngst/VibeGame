using System;
using Godot;

/// <summary>
/// Owner addition ("a crystal clock on the screen that tells actual time in
/// and out of Bryce mode would be sick"): a crystal wall clock showing REAL
/// local system time, hosted at MenuBryce level as a sibling of LayerRoot -
/// NOT under the hidden layer root - so it survives the BRYCE toggle in BOTH
/// states (the same hosting pattern the toggle itself uses).
///
/// Look: the crystal-button language - a glassy unshaded face disc (alpha
/// 0.30, accent-tinted white), a chrome mirror rim torus (the layer's
/// Metallic 1 / Roughness 0.06 recipe; MenuDemo is untouched so the material
/// is this node's own instance), 12 chrome tick boxes, three hands pivoting
/// at the face center (hour/minute chrome mirror, second a thin accent-gel
/// blade) and a mirror cap sphere. Faceted/clean rather than ornate: it must
/// read as menu furniture, not as BRYCE content - which is also why it keeps
/// the SAME crystal look in both states (the owner allowed a BRYCE treatment
/// upgrade; the capture showed the off-state look already harmonizes with the
/// on-state chrome swarm, so no state split).
///
/// Time: DateTime.Now read once per Tick (struct, no allocations, nothing
/// cached); second hand sweeps continuously (second + ms/1000), minute and
/// hour advance with their own fractions. Hand rotations are pure struct
/// math - zero per-frame heap allocations, same contract as the Bryce
/// families.
///
/// Placement / keep-out: static at (3.92, 0.77, 2.2) - the z=2.2 furniture
/// plane, right-middle sky on the main screen (measured against the
/// 03-main/bryce-09 captures: clear of the bar column, the footer row, the
/// MEMORY CARD line, the EXIT button, the status row, the VIBEGAME title and
/// the toggle anchor). MenuKeepOut is a no-op here by construction: x 3.92
/// is outside the bar column x [-6.0, 0.9] and y 0.77 is outside the footer
/// band y [-3.0, -0.9], so no per-frame guard is needed (static furniture,
/// columns precedent - capture proof in bryce-04-off / bryce-09-meta).
///
/// Interop: mesh-only, no Area3D/CollisionShape - the same mechanism every
/// BRYCE visual and the decor use, so MenuDemo.Raycast (no collision mask)
/// can never eat a click on it or on anything behind it.
///
/// Purity gate: the clock is present in BOTH 03-main and bryce-04-off, so it
/// cancels out of the off-state comparison except for the hand arc swept
/// between the two shots (seconds elapse during the run): a thin band of a
/// few thousand pixels, orders of magnitude under the 0.14 threshold. The
/// region is NOT masked - the owner's ruling: report, do not weaken.
/// </summary>
public partial class BryceClock : Node3D
{
	// Face radius in world units on the z=2.2 plane (~0.45 rim outer): ~170 px
	// diameter at the punched-in main camera, ~130 px on the un-punched
	// sub-screen cameras - readable but furniture-sized, never dominant.
	private const float FaceRadius = 0.45f;

	// Hand lengths: hour short, minute long, second a hair longer and thin.
	private const float HourLen = 0.20f;
	private const float MinLen = 0.30f;
	private const float SecLen = 0.33f;

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame in
	/// BOTH states (the accent source runs unconditionally). Tints the glass
	/// face and the second-hand gel.</summary>
	public Color Accent { get; set; }

	// Hand pivots (rotation.z is the only per-frame transform; the hand blade
	// is a child offset along +Y so the pivot is the face center).
	private Node3D _hourHand = null!;
	private Node3D _minuteHand = null!;
	private Node3D _secondHand = null!;

	private StandardMaterial3D _mirrorMat = null!; // rim, ticks, hour/minute, cap
	private StandardMaterial3D _glassMat = null!;  // face disc (accent-tinted white)
	private StandardMaterial3D _secMat = null!;    // second-hand gel (accent)

	public override void _Ready()
	{
		// Shared geometry: one mesh per role (ticks share one box, hands one
		// per length, rim/face/cap single instances).
		var tickMesh = new BoxMesh { Size = new Vector3(0.028f, 0.085f, 0.028f) };
		var rimMesh = new TorusMesh { InnerRadius = FaceRadius - 0.07f, OuterRadius = FaceRadius, Rings = 36, RingSegments = 8 };
		var faceMesh = new CylinderMesh
		{
			TopRadius = FaceRadius - 0.06f,
			BottomRadius = FaceRadius - 0.06f,
			Height = 0.04f,
			RadialSegments = 28,
		};
		var capMesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 12 };

		_mirrorMat = new StandardMaterial3D
		{
			Metallic = 1.0f,
			Roughness = 0.06f,
			AlbedoColor = new Color(0.85f, 0.92f, 1.0f),
		};
		_glassMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled, // sort-lock: glass over water/chrome
			AlbedoColor = new Color(0.9f, 0.97f, 1.0f, 0.30f),
		};
		_secMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
		};

		// Face plane: everything lives in the local XY plane facing +Z (the
		// camera side); the cylinder/torus primitives lie along Y, so rotX 90
		// puts their axes on Z (MenuDemo/MenuDecor precedent).
		AddChild(new MeshInstance3D
		{
			Name = "Rim",
			Mesh = rimMesh,
			MaterialOverride = _mirrorMat,
			Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
		});
		AddChild(new MeshInstance3D
		{
			Name = "Face",
			Mesh = faceMesh,
			MaterialOverride = _glassMat,
			Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f),
			Position = new Vector3(0f, 0f, -0.01f),
		});

		// 12 ticks on the rim (shared box, radial long axis, MenuDecor gear
		// tooth precedent); every fourth tick a touch longer via scale.
		for (int i = 0; i < 12; i++)
		{
			float a = i * Mathf.Tau / 12f;
			AddChild(new MeshInstance3D
			{
				Name = $"Tick{i}",
				Mesh = tickMesh,
				MaterialOverride = _mirrorMat,
				Position = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * (FaceRadius - 0.11f),
				Rotation = new Vector3(0f, 0f, a - Mathf.Pi / 2f),
				Scale = new Vector3(1f, i % 3 == 0 ? 1.45f : 1f, 1f),
			});
		}

		// Hands: pivot node at the face center, blade offset +Y by half its
		// length so rotation.z sweeps the blade about the center. +Z stack:
		// hour under minute under second under the cap (no sort ties: the gel
		// second hand and the glass face are the only alpha surfaces and the
		// cap/hands are opaque mirror).
		_hourHand = AddHand("Hour", HourLen, 0.045f, _mirrorMat, 0.05f);
		_minuteHand = AddHand("Minute", MinLen, 0.034f, _mirrorMat, 0.08f);
		_secondHand = AddHand("Second", SecLen, 0.018f, _secMat, 0.11f);
		AddChild(new MeshInstance3D
		{
			Name = "Cap",
			Mesh = capMesh,
			MaterialOverride = _mirrorMat,
			Position = new Vector3(0f, 0f, 0.13f),
		});
	}

	/// <summary>One hand: pivot node + blade child offset along +Y.</summary>
	private Node3D AddHand(string name, float len, float width, Material mat, float z)
	{
		var pivot = new Node3D { Name = name, Position = new Vector3(0f, 0f, z) };
		AddChild(pivot);
		pivot.AddChild(new MeshInstance3D
		{
			Name = "Blade",
			Mesh = new BoxMesh { Size = new Vector3(width, len, 0.02f) },
			MaterialOverride = mat,
			Position = new Vector3(0f, len * 0.5f - 0.03f, 0f), // tail bites the cap
		});
		return pivot;
	}

	/// <summary>Swing the hands to the REAL local system time. Called every
	/// frame from MenuBryce._Process in BOTH states. DateTime.Now is a struct
	/// read; rotations are struct writes - zero per-frame allocations.</summary>
	public void Tick()
	{
		DateTime now = DateTime.Now;
		float sec = now.Second + now.Millisecond / 1000f;   // smooth sweep
		float min = now.Minute + now.Second / 60f;
		float hour = now.Hour % 12 + now.Minute / 60f;
		// Clockwise on screen = negative Z rotation (faces +Z, camera side).
		_secondHand.Rotation = new Vector3(0f, 0f, -sec / 60f * Mathf.Tau);
		_minuteHand.Rotation = new Vector3(0f, 0f, -min / 60f * Mathf.Tau);
		_hourHand.Rotation = new Vector3(0f, 0f, -hour / 12f * Mathf.Tau);

		// Accent-aware: glass face tints toward the live palette, the second
		// hand IS the accent (struct writes only).
		_glassMat.AlbedoColor = new Color(
			Mathf.Lerp(0.90f, Accent.R, 0.35f),
			Mathf.Lerp(0.97f, Accent.G, 0.35f),
			Mathf.Lerp(1.00f, Accent.B, 0.35f), 0.30f);
		_secMat.AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, 0.9f);
		_mirrorMat.AlbedoColor = new Color(
			Mathf.Lerp(0.85f, Accent.R, 0.22f),
			Mathf.Lerp(0.92f, Accent.G, 0.22f),
			Mathf.Lerp(1.00f, Accent.B, 0.22f));
	}
}