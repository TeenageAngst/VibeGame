using Godot;

// Wave-B integration notes (staging handoff, resolved; tunnel demolished by
// the open-air vista pass):
// - One root node owns the wireframe grid horizon. The recycled
//   checkerboard tunnel that shared this root was DEMOLISHED in the
//   open-air vista pass: seen from outside it read as interior walls (the
//   dark striped bands in the captures) and boxed the vista into a room.
// - Grid Y watch-item RESOLVED: the staged y=-3.3 sat inside the water
//   displacement band (at staging time the BryceWater surface spanned
//   y -3.295..-3.065: -3.34 rest + 0.045..0.275 Gerstner displacement),
//   and the water is OPAQUE - a grid at or below the band is hidden
//   wherever the water plane covers it (x +/-60, z -26..14), i.e.
//   everywhere the receding grid should read. GridY is raised above the
//   highest crest so the glowing grid reads as a sheet just over the
//   mirror water, never intersecting it. The water-reads-as-water round
//   widened the swell band (BryceWater surface now -3.29..-2.97), so
//   GridY followed to -2.88 - 0.09 over the new crest, the same
//   never-intersect relationship as the original -3.0/-3.065 pairing.
// - Scroll mechanics: the grid "scrolls toward camera" by translating the
//   grid node +Z in whole-cell steps (PosMod over one 1.0-unit cell) - a
//   shader UV offset cannot move solid-color lines, so the scroll rides
//   the node transform (same visual, zero allocations).
// - APIs verified against GodotSharp.xml 4.7.2: the line primitive is
//   Mesh.PrimitiveType.Lines ("LineList" does NOT exist in 4.x);
//   ArrayMesh.AddSurfaceFromArrays takes a Godot.Collections.Array resized
//   to (int)Mesh.ArrayType.Max with arrays[(int)Mesh.ArrayType.Vertex]
//   assigned. GL line width is fixed at 1px on every backend.
// - Uniforms: GridShaderCode declares accent:source_color vec3 and
//   time:float, pushed from Tick. Unshaded-mode EMISSION is ignored (repo
//   round-3 probe), so all glow rides ALBEDO.
// - Contract: MenuBryce pushes Accent and calls Tick(t) every frame while
//   enabled; Tick is allocation-free (struct writes + string-keyed uniform
//   pushes only).

/// <summary>
/// BRYCE 90s demo shapes: the glowing wireframe floor horizon - a 120x120
/// grid (120 divisions, cell 1.0) scrolling slowly toward the camera, its
/// lines dissolving radially well before the fog/sky vanishing line so the
/// floor reads as an endless open plain (the open-air vista pass removed
/// the checkerboard tunnel that boxed it into a room and doubled the
/// extent so no grid boundary can ever read on screen). One shared line
/// mesh for the whole family (60fps constraint); Accent rides in from
/// MenuBryce.
/// </summary>
public partial class BryceGrids : Node3D
{
	// Grid constants: 120x120 units, 120 divisions (cell 1.0), scroll
	// 0.8 units/s toward the camera. GridY -2.88 clears the water
	// displacement band (surface -3.29..-2.97, BryceWater water-round
	// amps) by 0.09 at the highest crest: the opaque mirror water can
	// never hide or fight the grid, and the grid reads as a glowing sheet
	// just over the water (integration ruling). The extent grew 60 -> 120
	// in the open-air vista pass: the far edge now sits ~25 units past the
	// fog end (depth 34) and the side edges only enter the frustum past
	// full fog, so the grid dissolves into the horizon with no visible
	// boundary anywhere.
	private const float GridSize = 120f;
	private const int GridDivisions = 120;
	private const float GridCell = GridSize / GridDivisions;   // 1.0
	private const float GridY = -2.88f;
	private const float GridScrollSpeed = 0.8f;

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled. Tick tints the grid shader from it - no per-frame
	/// allocations.</summary>
	public Color Accent { get; set; }

	private MeshInstance3D _grid = null!;
	private ShaderMaterial _gridMat = null!;

	public override void _Ready()
	{
		// ---- Wireframe grid -------------------------------------------------
		_gridMat = new ShaderMaterial { Shader = new Shader { Code = GridShaderCode } };
		_grid = new MeshInstance3D
		{
			Name = "Grid",
			Mesh = BuildGridMesh(),
			MaterialOverride = _gridMat,
			Position = new Vector3(0f, GridY, 0f),
		};
		AddChild(_grid);
	}

	/// <summary>Advance the grid: accent/pulse uniforms and a whole-cell +Z
	/// slide (periodic, reads as endless scroll). Called every frame from
	/// MenuBryce._Process while enabled; struct writes and uniform pushes
	/// only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// Grid: accent (sRGB components passed through as-is, CrystalButton
		// precedent) + the pulse clock; the node slide wraps at one cell.
		_gridMat.SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));
		_gridMat.SetShaderParameter("time", t);
		_grid.Position = new Vector3(0f, GridY, Mathf.PosMod(t * GridScrollSpeed, GridCell));
	}

	// ---- Mesh builder --------------------------------------------------------

	/// <summary>120x120 line grid: (GridDivisions+1) lines per axis, two
	/// endpoints each, one Lines surface via AddSurfaceFromArrays (no
	/// LineMesh primitive exists in Godot 4). Y=0 plane, centered on the
	/// origin; the instance carries the hover height.</summary>
	private static Mesh BuildGridMesh()
	{
		int lines = GridDivisions + 1;
		float half = GridSize * 0.5f;
		var verts = new Vector3[lines * 4];
		int v = 0;
		for (int i = 0; i < lines; i++)
		{
			float c = -half + i * GridCell;
			// Line along X at z = c, then line along Z at x = c.
			verts[v++] = new Vector3(-half, 0f, c);
			verts[v++] = new Vector3(half, 0f, c);
			verts[v++] = new Vector3(c, 0f, -half);
			verts[v++] = new Vector3(c, 0f, half);
		}
		var mesh = new ArrayMesh();
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts;
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
		return mesh;
	}

	// ---- Grid shader ---------------------------------------------------------

	/// <summary>Wireframe grid glow. Vertex passes the radial distance from
	/// the grid center; fragment tints accent x slow pulse with a dissolve
	/// toward the grid rim so the floor reads as endless at the horizon. No
	/// EMISSION write - unshaded-mode EMISSION is ignored on this path (repo
	/// probe), the glow rides ALBEDO.</summary>
	public const string GridShaderCode = @"
shader_type spatial;
render_mode unshaded;

uniform vec3 accent : source_color = vec3(0.77, 0.0, 0.42);
uniform float time = 0.0;

varying float v_dist;

void vertex()
{
	// Radial distance from the grid center, normalized by the 60-unit half
	// extent (matches GridSize/2 in BryceGrids).
	v_dist = length(VERTEX.xz) / 60.0;
}

void fragment()
{
	// Lines dissolve past 0.275 of the half extent (16.5 units - the same
	// absolute band as the old 60-unit grid) and reach the 10% floor by
	// 0.525 (31.5 units, past the fog end at depth 34): the far edge never
	// reads as a hard rectangle rim, the fog owns the vanishing line.
	float fade = 1.0 - smoothstep(0.275, 0.525, v_dist);
	float pulse = 0.85 + 0.15 * sin(time * 0.8);
	ALBEDO = accent * pulse * mix(0.10, 1.0, fade);
}
";
}