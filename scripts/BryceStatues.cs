using Godot;

/// <summary>
/// BRYCE wave-B SMK statues: the two CC0 classical scans (Polykleitos'
/// Doryphoros, ca. 450 BCE, and the Zeus/Artemision, ca. 460-450 BCE - see
/// assets/models/bryce/CREDITS.md) standing in the mirror water, one left
/// and one right of the crystal staircase, framing it. Both GLBs are
/// material-less scans, so every MeshInstance carries the colonnade's marble
/// shader (BryceColumns.MarbleShaderCode is a public const - reused verbatim,
/// no duplication) under ONE shared material instance; MenuBryce pushes the
/// accent lightTint into it every frame exactly like the columns.
///
/// Placement is computed from the instantiated mesh bounds, not hardcoded:
/// the scans are ~130 units tall with off-origin footprints (doryphoros'
/// AABB starts at the origin corner, zeus' is wider than it is tall), so
/// each instance is scaled to TargetHeight on its vertical axis (glTF is
/// Y-up like Godot, verified against the Blender import) and re-anchored so
/// the bounds' bottom-center sits on the water plane at the placement spot.
/// The scans face opposite horizontal directions in their source space, so
/// the yaws differ - both tuned from the bryce-06 captures to face the menu
/// camera. If a GLB ever fails to import the statue is skipped with an error
/// print rather than hacking the mesh (integration ruling).
/// </summary>
public partial class BryceStatues : Node3D
{
	// Target statue height in world units, and the water plane the feet stand
	// on: BryceWater rests at y=-3.34 with troughs to -3.29 and crests to
	// -2.97 (water-reads-as-water round), so feet at -3.30 sit just under
	// the lowest trough - the ankles stay just inside the waterline, the
	// columns' half-sunk base ring treatment, same as the colonnade.
	private const float TargetHeight = 2.6f;
	private const float WaterY = -3.30f;

	// Flanking the spiral staircase (radius 2.2 around the origin): one left,
	// one right, a touch behind the staircase's near edge so the spiral reads
	// between them and the prism field (ring radius 3.6..5.4, y 0.45+) crowns
	// above their heads (2.6 tall from -3.30 tops out at -0.70).
	private const float FlankX = 4.2f;
	private const float FlankZ = -0.5f;

	// Per-statue yaw so each figure faces the menu camera (+Z). The scans face
	// opposite directions in their source space (doryphoros +Y, zeus -Y in
	// Blender), so one of the two needs the half turn; values tuned against
	// the bryce-06-swarm captures.
	private const float DoryYaw = Mathf.Pi;
	private const float ZeusYaw = 0f;

	/// <summary>The statues' shared marble material: uniform lightTint:Vector3
	/// (sRGB accent components passed through as-is, CrystalButton precedent),
	/// pushed from MenuBryce._Process exactly like the columns' MarbleMat.</summary>
	public ShaderMaterial MarbleMat { get; private set; } = null!;

	public override void _Ready()
	{
		MarbleMat = new ShaderMaterial { Shader = new Shader { Code = BryceColumns.MarbleShaderCode } };
		Place("doryphoros", new Vector3(-FlankX, WaterY, FlankZ), DoryYaw);
		Place("zeus_artemision", new Vector3(FlankX, WaterY, FlankZ), ZeusYaw);
	}

	/// <summary>Load one scan, scale it to TargetHeight, anchor its
	/// bottom-center on `spot` (the water plane), yaw it, and override every
	/// mesh with the shared marble. A holder node carries the spot+yaw so the
	/// yaw pivots about the feet, not the scan's off-origin mesh origin.</summary>
	private void Place(string file, Vector3 spot, float yaw)
	{
		var scene = ResourceLoader.Load<PackedScene>($"res://assets/models/bryce/{file}.glb");
		if (scene == null)
		{
			GD.PrintErr($"[BryceStatues] {file}.glb failed to load - statue skipped");
			return;
		}

		var holder = new Node3D { Name = file, Position = spot, Rotation = new Vector3(0f, yaw, 0f) };
		AddChild(holder);
		// glTF scene roots are normally Node3D, but Instantiate() only
		// guarantees Node - the scale/anchor transform lives on this adapter
		// layer so ANY root type places correctly (integration adaptation).
		var xform = new Node3D { Name = "Inst" };
		holder.AddChild(xform);
		var inst = scene.Instantiate();
		xform.AddChild(inst);

		// Bounds in holder space (xform still at identity): the scans' meshes
		// are ~130 units tall with off-origin footprints, so scale + re-anchor
		// from the measured bounds instead of magic numbers.
		var bounds = LocalBounds(xform);
		Vector3 center = bounds.GetCenter();
		float scale = TargetHeight / bounds.Size.Y;
		xform.Scale = Vector3.One * scale;
		xform.Position = new Vector3(
			-center.X * scale,
			-bounds.Position.Y * scale,
			-center.Z * scale);

		OverrideMarble(inst, MarbleMat);
	}

	/// <summary>Combined AABB of every mesh under `node`, in `node`'s local
	/// space. Walked manually (plain Nodes pass their identity transform
	/// through; only Node3D links contribute transforms) because the glTF
	/// import chain's node types are not guaranteed and the bounds drive the
	/// scale/anchor math above.</summary>
	private static Aabb LocalBounds(Node node)
	{
		float minX = float.MaxValue, minY = float.MaxValue, minZ = float.MaxValue;
		float maxX = float.MinValue, maxY = float.MinValue, maxZ = float.MinValue;
		Walk(node, Vector3.Zero, Basis.Identity,
			ref minX, ref minY, ref minZ, ref maxX, ref maxY, ref maxZ);
		return new Aabb(
			new Vector3(minX, minY, minZ),
			new Vector3(maxX - minX, maxY - minY, maxZ - minZ));
	}

	private static void Walk(Node node, Vector3 pos, Basis basis,
		ref float minX, ref float minY, ref float minZ,
		ref float maxX, ref float maxY, ref float maxZ)
	{
		if (node is MeshInstance3D mi && mi.Mesh != null)
		{
			var a = mi.Mesh.GetAabb(); // mesh-local; the corner walk maps it
			for (int i = 0; i < 8; i++)
			{
				var corner = new Vector3(
					(i & 1) == 0 ? a.Position.X : a.End.X,
					(i & 2) == 0 ? a.Position.Y : a.End.Y,
					(i & 4) == 0 ? a.Position.Z : a.End.Z);
				var w = pos + basis * corner;
				minX = Mathf.Min(minX, w.X); maxX = Mathf.Max(maxX, w.X);
				minY = Mathf.Min(minY, w.Y); maxY = Mathf.Max(maxY, w.Y);
				minZ = Mathf.Min(minZ, w.Z); maxZ = Mathf.Max(maxZ, w.Z);
			}
		}
		foreach (Node child in node.GetChildren())
		{
			if (child is Node3D c3)
				Walk(child, pos + basis * c3.Position, basis * c3.Basis,
					ref minX, ref minY, ref minZ, ref maxX, ref maxY, ref maxZ);
			else
				Walk(child, pos, basis,
					ref minX, ref minY, ref minZ, ref maxX, ref maxY, ref maxZ);
		}
	}

	/// <summary>The scans ship material-less; a raw GLB material (or the
	/// engine default) would fight the fake-lit look, so every mesh in the
	/// instance carries the shared marble override.</summary>
	private static void OverrideMarble(Node node, Material mat)
	{
		if (node is MeshInstance3D mi) mi.MaterialOverride = mat;
		foreach (Node child in node.GetChildren()) OverrideMarble(child, mat);
	}
}