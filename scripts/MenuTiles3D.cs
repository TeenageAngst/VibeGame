using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// One menu element. Bar style follows §4 exactly: rounded-box chrome body
/// 4.7 x 0.64 x 0.34 (segments 3, radius 0.09) in dark chrome 0x5d7d99
/// r.22 m1.0, baked face plane 4.58 x 0.54 at z+0.185 (r.24 m.55), chrome
/// end-cap spheres r0.21, accent selection glow plate 5.45 x 1.26 at z-0.28,
/// emissive under-light strip 4.2 x 0.055 x 0.055. Motion: selAmt lerp dt*11,
/// selected slide +0.38x/+0.55z scale 1.055 rotY -0.07, idle bob/sway, and
/// the easeOutBack (c=1.70158) 0.55s entry staggered i*0.09s from
/// (x-7, y-0.6, rotY-0.9). Grid style keeps the navy face + icon.
/// Root scale/position/rotation are driven from _Process so click bounce and
/// selection never fight tweens.
/// </summary>
public partial class Tile3D : StaticBody3D
{
	// §4 bar dimensions (BAR_W/BAR_H) and face plane.
	public const float BarW = 4.7f, BarH = 0.64f, BarD = 0.34f;
	public static readonly Vector2 BarFaceSize = new(4.58f, 0.54f);

	private static ImageTexture? _glowTex;

	private StandardMaterial3D _faceMat = null!;
	private StandardMaterial3D? _glowMat;
	private StandardMaterial3D? _stripMat;
	private MeshInstance3D? _glowPlate;
	private Vector3 _basePos;
	private float _selAmt;
	private float _bounce;
	private float _flash;
	private float _slideT = 10f;
	private float _settleAt; // wall-sec deadline forcing the entry to finish
	private bool _bar;

	public string LabelText { get; private set; } = "";
	public bool Disabled { get; set; }
	public bool Focused => _focused;
	private bool _focused;

	/// <summary>Row index - drives the §4 idle bob/sway phases (i*0.85 etc.).</summary>
	public int Index { get; set; }

	/// <summary>Current palette accent, pushed each frame by the manager.</summary>
	public Color Accent { get; set; } = new(0f, 0.898f, 1f);

	/// <summary>Optional click behavior.</summary>
	public Action? ClickAction { get; set; }

	/// <summary>§4 bar value text (e.g. radio ●/○, ▶) - baked into the face
	/// texture by MenuBaker; kept here for label regeneration callers.</summary>
	public string? Value { get; private set; }
	public bool HasValue { get; private set; }

	/// <summary>value/hasValue/accent are optional additions; the original
	/// five-argument calls (MenuDemo) still compile unchanged.</summary>
	public void Build(string label, Texture2D faceTex, Texture2D? iconTex, bool bar = false,
		Vector2 faceSize = default, string? value = null, bool hasValue = false, Color accent = default)
	{
		LabelText = label;
		Value = value;
		HasValue = hasValue;
		if (accent != default) Accent = accent;
		_bar = bar;
		if (faceSize == default)
			faceSize = bar ? BarFaceSize : new Vector2(1.6f, 0.8f);

		if (bar)
		{
			// §4 body: rounded box, body = face + 0.12 x 0.10 margin so the
			// spec face size (4.58, 0.54) yields the exact 4.7 x 0.64 x 0.34.
			Vector3 body = new(faceSize.X + 0.12f, faceSize.Y + 0.10f, BarD);
			// Per-tile copies of the shared dark-chrome/chrome materials
			// (§5 params) - MenuTiles3D has no handle on MenuWorld's instances.
			var bodyMat = new StandardMaterial3D
			{
				AlbedoColor = MenuPalette.Hex(0x5d7d99),
				Roughness = 0.22f,
				Metallic = 1.0f,
			};
			var capMat = new StandardMaterial3D
			{
				AlbedoColor = MenuPalette.Hex(0xf2f8ff),
				Roughness = 0.08f,
				Metallic = 1.0f,
			};
			AddChild(new MeshInstance3D
			{
				Mesh = RoundedBoxMesh.Build(body, 0.09f, 3),
				MaterialOverride = bodyMat,
			});

			// §4 end-cap chrome spheres r0.21 at both bar ends.
			foreach (float sx in new[] { -1f, 1f })
				AddChild(new MeshInstance3D
				{
					Mesh = new SphereMesh { Radius = 0.21f, Height = 0.42f, RadialSegments = 32 },
					Position = new Vector3(sx * body.X / 2f, 0, 0),
					MaterialOverride = capMat,
				});

			// §4 selection glow plate 5.45 x 1.26 at z=-0.28, accent-tinted
			// radial glow; scaled with the face for non-spec bar sizes.
			_glowTex ??= MenuWorld.MakeGlowTexture();
			_glowMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = _glowTex,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, 0f),
				// Transparent quads must not write depth, or the plate can
				// occlude stars/floaters behind it with sort-dependent pops.
				DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
			};
			_glowPlate = MakeQuad(5.45f * faceSize.X / BarFaceSize.X, 1.26f * faceSize.Y / BarFaceSize.Y,
				new Vector3(0, 0, -0.28f), _glowMat);
			AddChild(_glowPlate);

			// §4 under-light strip 4.2 x 0.055 x 0.055 under the body front.
			_stripMat = new StandardMaterial3D
			{
				AlbedoColor = Accent,
				EmissionEnabled = true,
				Emission = Accent * 0.7f,
			};
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(4.2f * faceSize.X / BarFaceSize.X, 0.055f, 0.055f) },
				Position = new Vector3(0, -body.Y / 2f - 0.045f, 0.1f),
				MaterialOverride = _stripMat,
			});
		}

		// §4 front face plane 4.58 x 0.54 at z=+0.185. The face is the baked
		// 2D canvas texture - the reference draws it flat with no 3D shading,
		// so it stays Unshaded (as the pre-parity build had it). A shaded
		// face (m.55 r.24) picked up light/reflection terms that washed the
		// dark label text to pale cyan on some rows.
		_faceMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoTexture = faceTex,
		};
		var faceQuad = MakeQuad(faceSize.X, faceSize.Y, new Vector3(0, 0, _bar ? 0.185f : 0f), _faceMat);
		AddChild(faceQuad);

		if (iconTex != null)
		{
			float aspect = iconTex.GetWidth() / (float)iconTex.GetHeight();
			float iconH = faceSize.Y * 0.7f;
			float iconW = Mathf.Min(iconH * aspect, faceSize.X * 0.4f);
			var iconMat = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				AlbedoTexture = iconTex,
				Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor,
				AlphaScissorThreshold = 0.5f,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			AddChild(MakeQuad(iconW, iconH, new Vector3(-faceSize.X / 2f + iconW / 2f + 0.12f, 0, 0.02f), iconMat));
		}

		AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(faceSize.X + 0.3f, faceSize.Y + 0.2f, 0.5f) },
		});
	}

	public void SetBase(Vector3 position) => _basePos = position;

	public void SetFocused(bool on)
	{
		if (Disabled && on) return;
		_focused = on;
	}

	/// <summary>Click feedback: a decaying scale spike.</summary>
	public void Bounce() => _bounce = 1f;

	/// <summary>Disabled click: decaying red tint on the face.</summary>
	public void FlashDisabled() => _flash = 1f;

	/// <summary>Reference slide-in: bars enter from the left with easeOutBack.</summary>
	public void BeginSlide(float delay) => _slideT = -delay;

	/// <summary>Start the entry at an absolute phase of the stagger timeline
	/// (seconds since the row build began): negative = still waiting for the
	/// bar's i*0.09s stagger slot, >= 1 = already settled. Lets late-baked
	/// rows catch up instead of stacking the stagger on top of bake latency.</summary>
	public void BeginEntry(float slideT) => _slideT = slideT;

	/// <summary>Wall-clock second by which the entry must be finished. The
	/// sequential SubViewport bakes push late rows' 0.91s spec cascade past
	/// the point where screens are observed; past this deadline the entry
	/// fast-forwards so every row ends axis-aligned in the column. Set per
	/// bar relative to its own add time, so the deadline is robust to both
	/// fast (cached) and slow (fresh) bake runs.</summary>
	public void SettleBy(float wallSec) => _settleAt = wallSec;

	private static float BackOut(float p)
	{
		const float c1 = 1.70158f; // §4 easeOutBack overshoot constant
		const float c3 = c1 + 1f;
		float q = p - 1f;
		return 1f + c3 * q * q * q + c1 * q * q;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		float t = (float)Time.GetTicksMsec() / 1000f;

		// §4: selAmt lerps toward the selection target at dt*11.
		_selAmt = Mathf.Lerp(_selAmt, _focused ? 1f : 0f, Mathf.Clamp(dt * 11f, 0f, 1f));
		_bounce = Mathf.Lerp(_bounce, 0f, 1f - Mathf.Exp(-6f * dt));
		_flash = Mathf.Lerp(_flash, 0f, 1f - Mathf.Exp(-4f * dt));

		// §4 entry: easeOutBack over 0.55s from (x-7, y-0.6, rotY-0.9);
		// stagger (delay = i*0.09s) is applied by BeginSlide.
		Vector3 entry = Vector3.Zero;
		float entryRotY = 0f;
		if (_slideT < 1f)
		{
			// Past the settle deadline, fast-forward the tail (4x) instead of
			// snapping: rows always end axis-aligned, without a visible pop.
			if (_settleAt > 0f && t > _settleAt)
				_slideT += dt * 4f;
			else
				_slideT += dt;
			float p = Mathf.Clamp(_slideT / 0.55f, 0f, 1f);
			float e = 1f - BackOut(p); // 1 -> 0 with overshoot
			entry = new Vector3(-7f * e, -0.6f * e, 0);
			entryRotY = -0.9f * e;
		}

		// §4 idle motion: bob sin(t*1.7+i*0.85)*0.045; sway sin(t*0.9+i)*0.035
		// (rotY) and sin(t*1.2+i*1.3)*0.02 (rotX). Angles are radians, as in
		// the reference.
		float bob = Mathf.Sin(t * 1.7f + Index * 0.85f) * 0.045f;
		float swayY = Mathf.Sin(t * 0.9f + Index) * 0.035f;
		float swayX = Mathf.Sin(t * 1.2f + Index * 1.3f) * 0.02f;

		// §4 selected state: slide x+0.38, z+0.55, scale 1.055, rotY -0.07.
		Position = _basePos + entry + new Vector3(0.38f * _selAmt, bob, 0.55f * _selAmt);
		Rotation = new Vector3(swayX, swayY - 0.07f * _selAmt + entryRotY, 0);
		Scale = Vector3.One * (1f + 0.055f * _selAmt + 0.15f * _bounce);

		// Face tint: selection brighten, disabled flash red.
		float bright = 1f + 0.35f * _selAmt;
		Color face = new(bright, bright, bright, 1f);
		if (_flash > 0.01f)
			face = face.Lerp(new Color(1.6f, 0.7f, 0.7f, 1f), _flash);
		_faceMat.AlbedoColor = face;

		if (_glowMat != null)
		{
			// §4: opacity selAmt * (0.62 + sin(t*5)*0.14).
			float a = _selAmt * (0.62f + Mathf.Sin(t * 5f) * 0.14f);
			_glowMat.AlbedoColor = new Color(Accent.R, Accent.G, Accent.B, a);
			// The selection slide (z+0.55) would carry the plate in front of
			// the face, washing the next row's label; pull it back with the
			// slide so the halo stays behind the bar as §4 intends.
			if (_glowPlate != null)
				_glowPlate.Position = new Vector3(0, 0, -0.28f - 0.55f * _selAmt);
		}
		if (_stripMat != null)
		{
			// §4: emissive 0.7 idle -> 2.8 selected. Godot's unshaded emission
			// reads much hotter than Three.js emissiveIntensity at the same
			// value, so idle is dialed to 0.25 to match the reference's subtle
			// under-glow (selected still reaches 2.8).
			float e = 0.25f + 2.55f * _selAmt;
			_stripMat.AlbedoColor = Accent;
			_stripMat.Emission = Accent * e;
		}
	}

	private static MeshInstance3D MakeQuad(float w, float h, Vector3 pos, StandardMaterial3D mat)
	{
		var mi = new MeshInstance3D
		{
			Mesh = new PlaneMesh { Size = new Vector2(w, h) },
			Position = pos,
			RotationDegrees = new Vector3(90, 0, 0), // face +Z (toward camera)
		};
		mi.MaterialOverride = mat;
		return mi;
	}
}

/// <summary>Rounded box via the cube-surface mapping
/// p -> clamp(p, inner) + r * normalize(p - clamp(p, inner)): flat faces
/// stay flat, edges become cylinder patches (segments per corner arc) and
/// corners sphere patches - the reference's RoundedBoxGeometry equivalent.
/// Godot ships no rounded-box primitive.</summary>
public static class RoundedBoxMesh
{
	public static Mesh Build(Vector3 size, float radius, int segments)
	{
		Vector3 half = size * 0.5f;
		radius = Mathf.Min(radius, Mathf.Min(half.X, Mathf.Min(half.Y, half.Z)) * 0.98f);
		Vector3 inner = half - new Vector3(radius, radius, radius);

		// Per-axis coordinates: segments+1 points across each rounding zone,
		// segments-1 across the flat middle.
		float[] Axis(float h)
		{
			var a = new List<float>(3 * segments + 1);
			for (int i = 0; i <= segments; i++) a.Add(-h + radius * i / segments);
			for (int i = 1; i < segments; i++) a.Add(-h + radius + (2f * h - 2f * radius) * i / segments);
			for (int i = 0; i <= segments; i++) a.Add(h - radius + radius * i / segments);
			return a.ToArray();
		}

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		// (normal axis, u axis, v axis) with u x v = normal so the quad
		// winding (i,j),(i+1,j),(i+1,j+1) faces outward.
		(Vector3 N, Vector3 U, Vector3 V)[] faces =
		{
			(Vector3.Back, Vector3.Right, Vector3.Up),          // +Z
			(Vector3.Forward, Vector3.Up, Vector3.Right),       // -Z
			(Vector3.Right, Vector3.Forward, Vector3.Up),       // +X
			(Vector3.Left, Vector3.Up, Vector3.Forward),        // -X
			(Vector3.Up, Vector3.Right, Vector3.Forward),       // +Y
			(Vector3.Down, Vector3.Forward, Vector3.Right),     // -Y
		};
		foreach (var (n, u, v) in faces)
		{
			int ai = Mathf.Abs(n.X) > 0.5f ? 0 : Mathf.Abs(n.Y) > 0.5f ? 1 : 2;
			float hn = half[ai];
			float[] us = Axis(Mathf.Abs(u.X) > 0.5f ? half.X : Mathf.Abs(u.Y) > 0.5f ? half.Y : half.Z);
			float[] vs = Axis(Mathf.Abs(v.X) > 0.5f ? half.X : Mathf.Abs(v.Y) > 0.5f ? half.Y : half.Z);

			var pos = new Vector3[us.Length, vs.Length];
			var nrm = new Vector3[us.Length, vs.Length];
			for (int i = 0; i < us.Length; i++)
				for (int j = 0; j < vs.Length; j++)
				{
					Vector3 p = n * hn + u * us[i] + v * vs[j];
					Vector3 c = new(
						Mathf.Clamp(p.X, -inner.X, inner.X),
						Mathf.Clamp(p.Y, -inner.Y, inner.Y),
						Mathf.Clamp(p.Z, -inner.Z, inner.Z));
					Vector3 d = p - c;
					if (d.LengthSquared() < 1e-8f) d = n;
					d = d.Normalized();
					pos[i, j] = c + d * radius;
					nrm[i, j] = d;
				}
			for (int i = 0; i < us.Length - 1; i++)
				for (int j = 0; j < vs.Length - 1; j++)
				{
					Emit(st, pos[i, j], nrm[i, j]);
					Emit(st, pos[i + 1, j], nrm[i + 1, j]);
					Emit(st, pos[i + 1, j + 1], nrm[i + 1, j + 1]);
					Emit(st, pos[i, j], nrm[i, j]);
					Emit(st, pos[i + 1, j + 1], nrm[i + 1, j + 1]);
					Emit(st, pos[i, j + 1], nrm[i, j + 1]);
				}
		}
		return st.Commit();
	}

	private static void Emit(SurfaceTool st, Vector3 p, Vector3 n)
	{
		st.SetUV(Vector2.Zero);
		st.SetNormal(n);
		st.AddVertex(p);
	}
}

/// <summary>
/// Builds and navigates tile layouts under a MenuWorld anchor: chrome bars
/// (rows) or navy grid tiles. Faces are baked async; tiles cascade in with
/// the reference's 0.09s stagger and easeOutBack. Rows hang from the anchor
/// (positioned at barX/topY by MenuWorld) straight down with §4 spacing.
/// </summary>
public partial class MenuTiles3D : Node3D
{
	private readonly List<Tile3D> _tiles = new();
	private int _selected = -1;
	private int _columns; // 0 = rows layout
	private Color _accent = new(0f, 0.898f, 1f); // last SetAccent value (MenuWorld accent)

	public IReadOnlyList<Tile3D> Tiles => _tiles;

	public Tile3D? Focused =>
		_selected >= 0 && _selected < _tiles.Count ? _tiles[_selected] : null;

	public int IndexOf(Tile3D tile) => _tiles.IndexOf(tile);

	public void SetAccent(Color accent)
	{
		_accent = accent;
		foreach (var t in _tiles) t.Accent = accent;
	}

	public void Clear()
	{
		foreach (var t in _tiles) t.QueueFree();
		_tiles.Clear();
		_selected = -1;
		_columns = 0;
	}

	/// <summary>spacing 0 (default) = §4 rule: 0.84 when more than 4 items,
	/// else 0.92. Tiles hang from TileAnchor (barX, topY) downward. The entry
	/// stagger (i*0.09s) is anchored to the build start, not each tile's bake
	/// completion, so rows baked late still finish their 0.55s easeOutBack on
	/// schedule instead of sticking mid-animation.</summary>
	public async Task BuildRowsAsync(MenuBaker baker, (string Label, bool Disabled, string Sub, Action Action)[] rows, float spacing = 0f)
	{
		Clear();
		if (spacing <= 0f) spacing = rows.Length > 4 ? 0.84f : 0.92f;
		float t0 = Now();
		for (int i = 0; i < rows.Length; i++)
		{
			var face = await baker.BakeAsync(rows[i].Label, FaceStyle.BarLabel, rows[i].Sub);
			var tile = new Tile3D();
			tile.Build(rows[i].Label, face, null, bar: true, faceSize: Tile3D.BarFaceSize);
			tile.Index = i;
			tile.Disabled = rows[i].Disabled;
			tile.ClickAction = rows[i].Action;
			tile.Position = new Vector3(0, -i * spacing, 0);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_tiles.Add(tile);
			CascadeIn(i, t0);
		}
		SetSelected(FirstEnabled(0));
	}

	/// <summary>Value/glyph variant (§6 radio ●/○ difficulties, ▶ START GAME):
	/// faces come from MenuBaker.BakeBarFace with the live palette accent that
	/// SetAccent tracks. Same layout/motion rules as the 4-tuple overload.</summary>
	public async Task BuildRowsAsync(MenuBaker baker, (string Label, bool Disabled, string Sub, string? Value, BarGlyph Glyph, Action Action)[] rows, float spacing = 0f)
	{
		Clear();
		if (spacing <= 0f) spacing = rows.Length > 4 ? 0.84f : 0.92f;
		float t0 = Now();
		for (int i = 0; i < rows.Length; i++)
		{
			var face = await baker.BakeBarFace(rows[i].Label, rows[i].Sub, rows[i].Value, rows[i].Glyph, _accent);
			var tile = new Tile3D();
			tile.Build(rows[i].Label, face, null, bar: true, faceSize: Tile3D.BarFaceSize,
				value: rows[i].Value, hasValue: !string.IsNullOrEmpty(rows[i].Value));
			tile.Index = i;
			tile.Disabled = rows[i].Disabled;
			tile.ClickAction = rows[i].Action;
			tile.Position = new Vector3(0, -i * spacing, 0);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_tiles.Add(tile);
			CascadeIn(i, t0);
		}
		SetSelected(FirstEnabled(0));
	}

	public async Task BuildGridAsync(MenuBaker baker, (string Label, string Icon)[] items, int columns = 4, float spacingX = 1.95f, float spacingY = 1.2f)
	{
		Clear();
		_columns = columns;
		int rowCount = (items.Length + columns - 1) / columns;
		for (int i = 0; i < items.Length; i++)
		{
			int col = i % columns;
			int row = i / columns;
			var face = await baker.BakeAsync(items[i].Label, FaceStyle.NavyLabel, null, iconLeft: true);
			var icon = GD.Load<Texture2D>(items[i].Icon);
			var tile = new Tile3D();
			tile.Build(items[i].Label, face, icon);
			tile.Index = i;
			tile.Position = new Vector3(
				(col - (columns - 1) * 0.5f) * spacingX,
				((rowCount - 1) * 0.5f - row) * spacingY,
				0);
			tile.SetBase(tile.Position);
			AddChild(tile);
			_tiles.Add(tile);
			CascadeIn(i, Now());
		}
		SetSelected(0);
	}

	public void SetSelected(int index)
	{
		if (index < 0 || index >= _tiles.Count) return;
		if (_selected >= 0 && _selected < _tiles.Count && _selected != index)
			_tiles[_selected].SetFocused(false);
		_selected = index;
		_tiles[index].SetFocused(true);
	}

	public void MoveVertical(int dir)
	{
		if (_tiles.Count == 0) return;
		int step = _columns > 0 ? _columns : 1;
		SetSelected(FirstEnabled((_selected + dir * step + _tiles.Count * 4) % _tiles.Count));
	}

	public void MoveHorizontal(int dir)
	{
		if (_columns == 0 || _tiles.Count == 0) return;
		SetSelected(FirstEnabled((_selected + dir + _tiles.Count) % _tiles.Count));
	}

	private int FirstEnabled(int start)
	{
		int n = _tiles.Count;
		for (int i = 0; i < n; i++)
		{
			int idx = (start + i) % n;
			if (!_tiles[idx].Disabled) return idx;
		}
		return start;
	}

	private void CascadeIn(int index, float buildStart)
	{
		// Phase of bar i's stagger window at the moment its face finished
		// baking: negative = waiting for the i*0.09s slot, >= 1 = settled.
		_tiles[index].BeginEntry(Mathf.Clamp(Now() - buildStart - 0.09f * index, -1f, 1f));
		// Settle relative to this bar's own add time (not the build start):
		// bake latency varies run to run, and a fixed build-start deadline
		// can land before late bars are even added.
		_tiles[index].SettleBy(Now() + 0.25f);
	}

	private static float Now() => (float)Time.GetTicksMsec() / 1000f;
}