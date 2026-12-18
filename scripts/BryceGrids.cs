using Godot;

// Wave-B integration notes (staging handoff, resolved):
// - One root node owns both families (the Accent/Tick contract is a single
//   object): the grid + the recycled checkerboard tunnel.
// - Grid Y watch-item RESOLVED: the staged y=-3.3 sat inside the water
//   displacement band (BryceWater surface spans y -3.295..-3.065: -3.34 rest
//   + 0.045..0.275 Gerstner displacement), and the water is OPAQUE - a grid
//   at or below the band is hidden wherever the 40x40 water plane covers it
//   (x +/-20, z -26..14), i.e. everywhere the receding grid should read.
//   GridY is raised above the highest crest so the glowing grid reads as a
//   sheet just over the mirror water, never intersecting it. The water-reads-
//   as-water round widened the swell band (BryceWater surface now -3.29..
//   -2.97), so GridY followed to -2.88 - 0.09 over the new crest, the same
//   never-intersect relationship as the original -3.0/-3.065 pairing.
// - Tunnel: 8 recycled segments, 2 units each, spanning local z in [-16, 0]
//   (axis along Z, centered on the root origin), 14x9 cross-section (halfW 7
//   / halfH 4.5), plus a static dark "EndCap" quad at z = -16. The root sits
//   at the LayerRoot origin, so the near mouth is 9.4 units in front of the
//   menu camera - behind the menu, as specified.
// - Scroll mechanics: the grid "scrolls toward camera" by translating the
//   grid node +Z in whole-cell steps (PosMod over one 1.0-unit cell) - a
//   shader UV offset cannot move solid-color lines, so the scroll rides the
//   node transform (same visual, zero allocations). The tunnel advances +Z at
//   1.4 u/s and recycles via PosMod.
// - APIs verified against GodotSharp.xml 4.7.2: the line primitive is
//   Mesh.PrimitiveType.Lines ("LineList" does NOT exist in 4.x);
//   ArrayMesh.AddSurfaceFromArrays takes a Godot.Collections.Array resized to
//   (int)Mesh.ArrayType.Max with arrays[(int)Mesh.ArrayType.Vertex] assigned.
//   GL line width is fixed at 1px on every backend.
// - Uniforms: GridShaderCode declares accent:source_color vec3 and time:float,
//   pushed from Tick. The tunnel uses StandardMaterial3D only (AlbedoColor
//   written from Tick). Unshaded-mode EMISSION is ignored (repo round-3
//   probe), so all glow rides ALBEDO/AlbedoColor.
// - Contract: MenuBryce pushes Accent and calls Tick(t) every frame while
//   enabled; Tick is allocation-free (struct writes + string-keyed uniform
//   pushes only).

/// <summary>
/// BRYCE 90s demo shapes: a glowing wireframe floor grid receding to the
/// horizon (60x60, 60 divisions, slow scroll toward the camera) and a
/// checkerboard tunnel of alternating accent-tinted/dark quads advancing on
/// a recycled loop. One shared line mesh + one shared segment mesh for the
/// whole family (60fps constraint); Accent rides in from MenuBryce.
/// </summary>
public partial class BryceGrids : Node3D
{
	// Grid constants: 60x60 units, 60 divisions (cell 1.0), scroll
	// 0.8 units/s toward the camera. GridY -2.88 clears the water
	// displacement band (surface -3.29..-2.97, BryceWater water-round amps)
	// by 0.09 at the highest crest: the opaque mirror water can never hide
	// or fight the grid, and the grid reads as a glowing sheet just over the
	// water (integration ruling).
	private const float GridSize = 60f;
	private const int GridDivisions = 60;
	private const float GridCell = GridSize / GridDivisions;   // 1.0
	private const float GridY = -2.88f;
	private const float GridScrollSpeed = 0.8f;

	// Tunnel constants: 8 segments x 2 units, 14x9 cross-section, advance
	// 1.4 units/s; the dark end cap seals the wrap boundary.
	private const int TunnelSegments = 8;
	private const float TunnelSegLen = 2f;
	private const float TunnelDepth = TunnelSegments * TunnelSegLen;   // 16
	private const float TunnelHalfW = 7f;
	private const float TunnelHalfH = 4.5f;
	private const float TunnelSpeed = 1.4f;
	private const float TunnelAccentLevel = 0.5f;

	/// <summary>Live accent, pushed in from MenuBryce._Process every frame
	/// while enabled. Tick tints the grid shader and the tunnel's accent
	/// walls from it - no per-frame allocations.</summary>
	public Color Accent { get; set; }

	private MeshInstance3D _grid = null!;
	private ShaderMaterial _gridMat = null!;

	// Tunnel: shared segment mesh, per-instance recycling state, the one
	// accent material (the dark material is static, local to _Ready).
	private readonly MeshInstance3D[] _tunnelSegs = new MeshInstance3D[TunnelSegments];
	private readonly float[] _tunnelBaseZ = new float[TunnelSegments];
	private StandardMaterial3D _tunnelAccentMat = null!;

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

		// ---- Checkerboard tunnel --------------------------------------------
		// Opaque unshaded quads (no blend-order surface against the halos);
		// CullMode.Disabled so the inward-facing tube reads from any winding
		// slip (MenuTiles3D precedent).
		_tunnelAccentMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
		};
		var tunnelDarkMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			AlbedoColor = new Color(0.02f, 0.02f, 0.035f),
		};
		var segMesh = BuildTunnelSegmentMesh();
		for (int i = 0; i < TunnelSegments; i++)
		{
			// Fixed accent/dark alternation per segment index: the wrap shift
			// is exactly one full depth (8 slots = even), so the alternation
			// survives every recycle without reassignment.
			_tunnelBaseZ[i] = -i * TunnelSegLen;
			_tunnelSegs[i] = new MeshInstance3D
			{
				Name = $"Seg{i}",
				Mesh = segMesh,
				MaterialOverride = i % 2 == 0 ? _tunnelAccentMat : tunnelDarkMat,
				Position = new Vector3(0f, 0f, _tunnelBaseZ[i]),
			};
			AddChild(_tunnelSegs[i]);
		}
		// Dark end cap at the wrap boundary: the far opening never moves, so
		// one static quad seals the tube. QuadMesh faces +Z (camera side).
		AddChild(new MeshInstance3D
		{
			Name = "EndCap",
			Mesh = new QuadMesh { Size = new Vector2(TunnelHalfW * 2f, TunnelHalfH * 2f) },
			MaterialOverride = tunnelDarkMat,
			Position = new Vector3(0f, 0f, -TunnelDepth),
		});
	}

	/// <summary>Advance both families: the grid accent/pulse uniforms and a
	/// whole-cell +Z slide (periodic, reads as endless scroll), the tunnel
	/// accent tint and per-segment recycling. Called every frame from
	/// MenuBryce._Process while enabled; struct writes and uniform pushes
	/// only, no per-frame allocations.</summary>
	public void Tick(float t)
	{
		// Grid: accent (sRGB components passed through as-is, CrystalButton
		// precedent) + the pulse clock; the node slide wraps at one cell.
		_gridMat.SetShaderParameter("accent", new Vector3(Accent.R, Accent.G, Accent.B));
		_gridMat.SetShaderParameter("time", t);
		_grid.Position = new Vector3(0f, GridY, Mathf.PosMod(t * GridScrollSpeed, GridCell));

		// Tunnel: accent walls ride the live accent; segments advance +Z and
		// wrap at -TunnelDepth.
		_tunnelAccentMat.AlbedoColor = new Color(
			Accent.R * TunnelAccentLevel,
			Accent.G * TunnelAccentLevel,
			Accent.B * TunnelAccentLevel);
		for (int i = 0; i < TunnelSegments; i++)
		{
			float z = Mathf.PosMod(_tunnelBaseZ[i] + t * TunnelSpeed, TunnelDepth) - TunnelDepth;
			_tunnelSegs[i].Position = new Vector3(0f, 0f, z);
		}
	}

	// ---- Mesh builders ------------------------------------------------------

	/// <summary>60x60 line grid: (GridDivisions+1) lines per axis, two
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

	/// <summary>One tunnel segment: four inward-facing quads (floor, ceiling,
	/// left, right) spanning local z in [-TunnelSegLen, 0]. Winding is
	/// irrelevant (materials are CullMode.Disabled); no normals needed -
	/// unshaded.</summary>
	private static Mesh BuildTunnelSegmentMesh()
	{
		float hw = TunnelHalfW, hh = TunnelHalfH, z0 = 0f, z1 = -TunnelSegLen;
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
		{
			st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
			st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
		}
		Quad(new Vector3(-hw, -hh, z0), new Vector3(hw, -hh, z0), new Vector3(hw, -hh, z1), new Vector3(-hw, -hh, z1));
		Quad(new Vector3(-hw, hh, z0), new Vector3(hw, hh, z0), new Vector3(hw, hh, z1), new Vector3(-hw, hh, z1));
		Quad(new Vector3(-hw, -hh, z0), new Vector3(-hw, hh, z0), new Vector3(-hw, hh, z1), new Vector3(-hw, -hh, z1));
		Quad(new Vector3(hw, -hh, z0), new Vector3(hw, hh, z0), new Vector3(hw, hh, z1), new Vector3(hw, -hh, z1));
		return st.Commit();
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
	// Radial distance from the grid center, normalized by the 30-unit half
	// extent (matches GridSize/2 in BryceGrids).
	v_dist = length(VERTEX.xz) / 30.0;
}

void fragment()
{
	// Lines dissolve past ~0.55 of the half extent - the horizon band - so
	// the far edge never reads as a hard rectangle rim.
	float fade = 1.0 - smoothstep(0.55, 1.05, v_dist);
	float pulse = 0.85 + 0.15 * sin(time * 0.8);
	ALBEDO = accent * pulse * mix(0.10, 1.0, fade);
}
";
}