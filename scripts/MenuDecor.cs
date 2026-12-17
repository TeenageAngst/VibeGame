using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// MenuWorld partial: §5 shared materials (chrome / dark chrome / accent /
/// gel / wire, retinted on every palette change), the per-screen hero decor
/// sets, and the 7 ambient floaters present on all screens. Godot primitives
/// stand in for the reference's Three.js geometries: TorusMesh for tori,
/// TorusKnotMesh.cs for the knot, generated icosahedra/octahedra (Godot has
/// no such primitive), CylinderMesh/CapsuleMesh for cones and capsules.
/// Approximations are noted at each use site.
/// </summary>
public partial class MenuWorld : Node3D
{
	/// <summary>One §5 decor item: spins at Spin rad/s around Axis, floats
	/// sin(t*1.25 + Phase) * 0.13 on Y around Base.</summary>
	private readonly record struct DecorItem(Node3D Node, Vector3 Axis, float Spin, float Phase, Vector3 Base);

	private void BuildSharedMaterials()
	{
		_chromeMat = new StandardMaterial3D { AlbedoColor = MenuPalette.Hex(0xf2f8ff), Roughness = 0.08f, Metallic = 1.0f };
		_darkChromeMat = new StandardMaterial3D { AlbedoColor = MenuPalette.Hex(0x5d7d99), Roughness = 0.22f, Metallic = 1.0f };
		_accentMat = new StandardMaterial3D
		{
			AlbedoColor = Main.Accent,
			Roughness = 0.18f,
			Metallic = 0.35f,
			EmissionEnabled = true,
			Emission = Main.Accent * 0.55f,
		};
		_gelMat = new StandardMaterial3D
		{
			AlbedoColor = new Color(Main.Accent, 0.62f),
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			Roughness = 0.12f,
			EmissionEnabled = true,
			Emission = Main.Accent * 0.28f,
			DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
		};
		_wireMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_wire.gdshader") };
	}

	/// <summary>§6: accent/gel/wire materials snap to the new palette accent
	/// on every screen change (only the sky crossfades).</summary>
	private void RetintAccentMaterials()
	{
		Color a = _current.Accent;
		_accentMat.AlbedoColor = a;
		_accentMat.Emission = a * 0.55f;
		_gelMat.AlbedoColor = new Color(a, 0.62f);
		_gelMat.Emission = a * 0.28f;
		_wireMat.SetShaderParameter("wire_color", a);
	}

	public void SetSignature(string key)
	{
		if (!_signatures.ContainsKey(key)) return;
		_activeSignature = key;
		foreach (var (k, v) in _signatures)
			v.Group.Visible = k == key;
	}

	private void AnimateDecor(float t, float dt)
	{
		if (_signatures.TryGetValue(_activeSignature, out var sig))
			sig.Animate(t, dt);
	}

	// ---------------------------------------------------------------- builders

	private void BuildDecor()
	{
		_decorRoot = new Node3D { Name = "DecorRoot" };
		AddChild(_decorRoot);

		_signatures["main"] = BuildMainDecor();
		_signatures["newgame"] = BuildNewGameDecor();
		_signatures["load"] = BuildLoadDecor();
		_signatures["settings"] = BuildSettingsDecor();
		_signatures["credits"] = BuildCreditsDecor();
		_signatures["about"] = BuildAboutDecor();
	}

	private MeshInstance3D Item(List<DecorItem> items, Node3D parent, Mesh mesh, Material mat,
		Vector3 pos, Vector3 axis, float spin, float phase)
	{
		var mi = new MeshInstance3D { Mesh = mesh, Position = pos, MaterialOverride = mat };
		parent.AddChild(mi);
		items.Add(new DecorItem(mi, axis, spin, phase, pos));
		return mi;
	}

	/// <summary>Generic §5 animator: spin rad/s around each item's axis,
	/// float sin(t*1.25+phase)*0.13 on Y.</summary>
	private static Action<float, float> SpinFloat(List<DecorItem> items) =>
		(t, dt) =>
		{
			foreach (var it in items)
			{
				it.Node.Rotate(it.Axis, it.Spin * dt);
				it.Node.Position = it.Base + new Vector3(0, Mathf.Sin(t * 1.25f + it.Phase) * 0.13f, 0);
			}
		};

	private static readonly Vector3 YAxis = Vector3.Up;
	private static readonly Vector3 ZAxis = Vector3.Forward;

	private (Node3D, Action<float, float>) BuildMainDecor()
	{
		var g = new Node3D { Name = "Main" };
		var items = new List<DecorItem>();
		Item(items, g, TorusKnotMesh.Build(1.05f, 0.34f), _chromeMat, Vector3.Zero, YAxis, 0.55f, 0.0f);   // §5 knot (1.05, 0.34) spin 0.55
		Item(items, g, new TorusMesh { InnerRadius = 1.88f, OuterRadius = 2.02f }, _accentMat,
			Vector3.Zero, YAxis, 0.25f, 1.1f).RotationDegrees = new Vector3(Mathf.RadToDeg(1.15f), 0, 0);   // ring (1.95, 0.07) rotX 1.15
		Item(items, g, new SphereMesh { Radius = 0.52f, Height = 1.04f, RadialSegments = 32 }, _gelMat,
			new Vector3(-1.95f, 1.75f, 0), YAxis, 0.4f, 2.2f);                                              // gel sphere r0.52
		Item(items, g, new CylinderMesh { TopRadius = 0f, BottomRadius = 0.62f, Height = 1.5f, RadialSegments = 4 },
			_chromeMat, new Vector3(2f, -1.35f, 0), YAxis, 0.35f, 3.3f);                                    // chrome cone (0.62, 1.5, 4)
		Item(items, g, IcosahedronMesh.Build(0.42f, 0), _accentMat,
			new Vector3(1.9f, 1.8f, 0), YAxis, 0.6f, 4.4f);                                                 // accent icosahedron r0.42
		return (g, SpinFloat(items));
	}

	private (Node3D, Action<float, float>) BuildNewGameDecor()
	{
		var g = new Node3D { Name = "NewGame" };
		var items = new List<DecorItem>();
		// Gel icosahedron r1.35 (detail 1) + concentric wireframe r1.62 counter-spinning.
		Item(items, g, IcosahedronMesh.Build(1.35f, 1), _gelMat, Vector3.Zero, YAxis, 0.35f, 0.0f);
		Item(items, g, IcosahedronMesh.Build(1.62f, 1), _wireMat, Vector3.Zero, YAxis, -0.35f, 0.6f);
		// 4 capsules (0.24, 0.85) alternating chrome/accent on a circle r≈2.15
		// (equatorial XZ ring - the reference does not pin the plane).
		for (int i = 0; i < 4; i++)
		{
			float a = Mathf.Tau * i / 4f + Mathf.Pi / 4f;
			Item(items, g, new CapsuleMesh { Radius = 0.24f, Height = 0.85f },
				i % 2 == 0 ? _chromeMat : _accentMat,
				new Vector3(Mathf.Cos(a) * 2.15f, 0, Mathf.Sin(a) * 2.15f), YAxis, 0.5f, i * 1.3f);
		}
		// Dark-chrome cone @(-2.1, -1.5); size unspecified in the reference.
		Item(items, g, new CylinderMesh { TopRadius = 0f, BottomRadius = 0.5f, Height = 1.2f, RadialSegments = 4 },
			_darkChromeMat, new Vector3(-2.1f, -1.5f, 0), YAxis, 0.3f, 5.1f);
		return (g, SpinFloat(items));
	}

	private (Node3D, Action<float, float>) BuildLoadDecor()
	{
		var g = new Node3D { Name = "Load" };
		var items = new List<DecorItem>();
		// 5 "crystals": octahedra scaled y*1.9 alternating gel/chrome, x -1.9..1.9.
		for (int i = 0; i < 5; i++)
		{
			var crystal = Item(items, g, OctahedronMesh.Build(0.42f), i % 2 == 0 ? _gelMat : _chromeMat,
				new Vector3(-1.9f + i * 0.95f, 0, 0.3f), YAxis, 0.6f, i * 0.9f);
			crystal.Scale = new Vector3(1f, 1.9f, 1f);
		}
		// "Memory card" box 1.7x2.3x0.16 dark chrome, rotZ 0.12, accent face
		// plane in front (face inset 1.5x2.1 - reference gives no inset size).
		var card = new Node3D { Position = new Vector3(0, 0, -0.55f), RotationDegrees = new Vector3(0, 0, Mathf.RadToDeg(0.12f)) };
		g.AddChild(card);
		card.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.7f, 2.3f, 0.16f) }, MaterialOverride = _darkChromeMat });
		card.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(1.5f, 2.1f) }, Position = new Vector3(0, 0, 0.09f), RotationDegrees = new Vector3(90, 0, 0), MaterialOverride = _accentMat });
		items.Add(new DecorItem(card, ZAxis, 0.25f, 2.6f, card.Position));
		// Wireframe torus ring (2.0, 0.06) rotX 1.3.
		Item(items, g, new TorusMesh { InnerRadius = 1.94f, OuterRadius = 2.06f }, _wireMat,
			Vector3.Zero, YAxis, 0.4f, 3.4f).RotationDegrees = new Vector3(Mathf.RadToDeg(1.3f), 0, 0);
		return (g, SpinFloat(items));
	}

	private (Node3D, Action<float, float>) BuildSettingsDecor()
	{
		var g = new Node3D { Name = "Settings" };
		var items = new List<DecorItem>();
		// Gear: chrome torus rim (1.25, 0.30) + 9 dark-box teeth at r1.62 +
		// accent sphere hub r0.52. Tooth size unspecified - 0.28x0.5x0.28.
		var gear = new Node3D { Position = new Vector3(0, 0.5f, 0) };
		g.AddChild(gear);
		gear.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.95f, OuterRadius = 1.55f },
			RotationDegrees = new Vector3(90, 0, 0), // face the camera
			MaterialOverride = _chromeMat,
		});
		for (int i = 0; i < 9; i++)
		{
			float a = Mathf.Tau * i / 9f;
			gear.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(0.28f, 0.5f, 0.28f) },
				Position = new Vector3(Mathf.Cos(a) * 1.62f, Mathf.Sin(a) * 1.62f, 0),
				RotationDegrees = new Vector3(0, 0, Mathf.RadToDeg(a) - 90f), // long axis radial
				MaterialOverride = _darkChromeMat,
			});
		}
		gear.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.52f, Height = 1.04f, RadialSegments = 32 }, MaterialOverride = _accentMat });
		items.Add(new DecorItem(gear, ZAxis, 0.5f, 0.0f, gear.Position)); // spins face-on
		// 3 cylinder dials (r0.42) below, middle one accent. Positions and
		// height (0.18) unspecified in the reference. Spin axis is the dial
		// face normal (local Y of the rotX-90 cylinder).
		for (int i = 0; i < 3; i++)
		{
			Item(items, g, new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.18f, RadialSegments = 24 },
				i == 1 ? _accentMat : _chromeMat,
				new Vector3((i - 1) * 1.1f, -2.3f, 0), YAxis, 0.2f, 1.0f + i).RotationDegrees = new Vector3(90, 0, 0);
		}
		return (g, SpinFloat(items));
	}

	private (Node3D, Action<float, float>) BuildCreditsDecor()
	{
		var g = new Node3D { Name = "Credits" };
		var items = new List<DecorItem>();
		// Emissive sun sphere r1.15 (0xffb84d, emissive 0xff7a1a @0.75).
		Item(items, g, new SphereMesh { Radius = 1.15f, Height = 2.3f, RadialSegments = 32 },
			new StandardMaterial3D
			{
				AlbedoColor = MenuPalette.Hex(0xffb84d),
				EmissionEnabled = true,
				Emission = MenuPalette.Hex(0xff7a1a) * 0.75f,
			},
			Vector3.Zero, YAxis, 0.15f, 0.0f);
		// Halo torus (1.8, 0.08) emissive 0xff9a2e @0.5, rotX 1.25.
		Item(items, g, new TorusMesh { InnerRadius = 1.72f, OuterRadius = 1.88f },
			new StandardMaterial3D
			{
				AlbedoColor = MenuPalette.Hex(0xff9a2e),
				EmissionEnabled = true,
				Emission = MenuPalette.Hex(0xff9a2e) * 0.5f,
			},
			Vector3.Zero, YAxis, 0.3f, 0.8f).RotationDegrees = new Vector3(Mathf.RadToDeg(1.25f), 0, 0);
		// Chrome/dark cones + accent octahedron (placement unspecified).
		Item(items, g, new CylinderMesh { TopRadius = 0f, BottomRadius = 0.5f, Height = 1.3f, RadialSegments = 4 },
			_chromeMat, new Vector3(-1.9f, -1.4f, 0), YAxis, 0.3f, 1.6f);
		Item(items, g, new CylinderMesh { TopRadius = 0f, BottomRadius = 0.45f, Height = 1.1f, RadialSegments = 4 },
			_darkChromeMat, new Vector3(2.0f, -1.5f, 0), YAxis, 0.25f, 2.4f);
		Item(items, g, OctahedronMesh.Build(0.4f), _accentMat, new Vector3(1.6f, 1.9f, 0), YAxis, 0.7f, 3.2f);
		return (g, SpinFloat(items));
	}

	private (Node3D, Action<float, float>) BuildAboutDecor()
	{
		var g = new Node3D { Name = "About" };
		var items = new List<DecorItem>();
		// Wireframe sphere r1.35 + inner gel sphere r0.85 counter-rotating.
		Item(items, g, new SphereMesh { Radius = 1.35f, Height = 2.7f, RadialSegments = 24, Rings = 12 }, _wireMat, Vector3.Zero, YAxis, 0.3f, 0.0f);
		Item(items, g, new SphereMesh { Radius = 0.85f, Height = 1.7f, RadialSegments = 32 }, _gelMat, Vector3.Zero, YAxis, -0.3f, 0.5f);
		// 3 orbit torus rings (r 1.85/2.13/2.41, tube .035) at varied tilts.
		float[] radii = { 1.85f, 2.13f, 2.41f };
		Vector3[] tilts = { new(1.2f, 0.4f, 0), new(0.6f, 0, 0.9f), new(1.5f, -0.5f, 0.3f) };
		for (int i = 0; i < 3; i++)
		{
			var ring = Item(items, g, new TorusMesh { InnerRadius = radii[i] - 0.035f, OuterRadius = radii[i] + 0.035f },
				_accentMat, Vector3.Zero, YAxis, 0.2f + i * 0.05f, 1.0f + i);
			ring.RotationDegrees = new Vector3(Mathf.RadToDeg(tilts[i].X), Mathf.RadToDeg(tilts[i].Y), Mathf.RadToDeg(tilts[i].Z));
		}
		// Small chrome sphere @(2.25, 1.9); radius unspecified - 0.18.
		Item(items, g, new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 16 }, _chromeMat,
			new Vector3(2.25f, 1.9f, 0), YAxis, 0.5f, 4.0f);
		return (g, SpinFloat(items));
	}

	// ---------------------------------------------------------------- floaters

	/// <summary>§5: 7 ambient floaters on every screen, cycling
	/// sphere/octahedron/torus/cone in accent/chrome/gel, x -6.4..+6.4 step
	/// 2.05, y ≈ 2.7+, z -3.4..-5.4, spin 0.9. Sizes/plane variations are
	/// unspecified in the reference; these keep them small and readable.</summary>
	private void AddFloaters()
	{
		for (int i = 0; i < 7; i++)
		{
			Mesh mesh = (i % 4) switch
			{
				0 => new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 24 },
				1 => OctahedronMesh.Build(0.26f),
				2 => new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.32f },
				_ => new CylinderMesh { TopRadius = 0f, BottomRadius = 0.2f, Height = 0.45f, RadialSegments = 6 },
			};
			Material mat = (i % 3) switch { 0 => _accentMat, 1 => _chromeMat, _ => _gelMat };
			var pos = new Vector3(-6.4f + i * 2.05f, 2.7f + 0.4f * (i % 3), -3.4f - 1.0f * (i % 3));
			var node = new MeshInstance3D { Mesh = mesh, Position = pos, MaterialOverride = mat };
			AddChild(node);
			_floaters.Add((node, pos, i * 1.7f));
		}
	}

	private void AnimateFloaters(float t, float dt)
	{
		foreach (var (node, origin, phase) in _floaters)
		{
			node.Rotate(YAxis, 0.9f * dt); // §5 floater spin 0.9
			node.Position = origin + new Vector3(0, Mathf.Sin(t * 1.25f + phase) * 0.13f, 0);
		}
	}

	// ---------------------------------------------------------------- mesh generators

	/// <summary>Regular icosahedron, optionally subdivided (detail 1 = 80
	/// faces, three.js IcosahedronGeometry-style midpoint projection), flat
	/// shaded. Godot ships no icosahedron primitive.</summary>
	private static class IcosahedronMesh
	{
		public static Mesh Build(float radius, int detail)
		{
			float gg = (1f + Mathf.Sqrt(5f)) / 2f;
			var verts = new List<Vector3>
			{
				new(-1, gg, 0), new(1, gg, 0), new(-1, -gg, 0), new(1, -gg, 0),
				new(0, -1, gg), new(0, 1, gg), new(0, -1, -gg), new(0, 1, -gg),
				new(gg, 0, -1), new(gg, 0, 1), new(-gg, 0, -1), new(-gg, 0, 1),
			};
			var faces = new List<(int A, int B, int C)>
			{
				(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11),
				(1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
				(3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9),
				(4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
			};
			for (int d = 0; d < detail; d++)
			{
				var cache = new Dictionary<(int, int), int>();
				var next = new List<(int, int, int)>(faces.Count * 4);
				int Mid(int a, int b)
				{
					var key = a < b ? (a, b) : (b, a);
					if (cache.TryGetValue(key, out int idx)) return idx;
					verts.Add((verts[a] + verts[b]) * 0.5f);
					cache[key] = verts.Count - 1;
					return verts.Count - 1;
				}
				foreach (var (a, b, c) in faces)
				{
					int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
					next.Add((a, ab, ca));
					next.Add((b, bc, ab));
					next.Add((c, ca, bc));
					next.Add((ab, bc, ca));
				}
				faces = next;
			}
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			foreach (var (a, b, c) in faces) EmitFlat(st, verts[a].Normalized() * radius, verts[b].Normalized() * radius, verts[c].Normalized() * radius);
			return st.Commit();
		}
	}

	/// <summary>Octahedron (6 verts / 8 faces), flat shaded - used for the
	/// load-screen crystals and accent trinkets.</summary>
	private static class OctahedronMesh
	{
		public static Mesh Build(float radius)
		{
			var v = new[]
			{
				new Vector3(radius, 0, 0), new Vector3(-radius, 0, 0),
				new Vector3(0, radius, 0), new Vector3(0, -radius, 0),
				new Vector3(0, 0, radius), new Vector3(0, 0, -radius),
			};
			var f = new (int, int, int)[]
			{
				(0, 2, 4), (2, 1, 4), (1, 3, 4), (3, 0, 4),
				(2, 0, 5), (1, 2, 5), (3, 1, 5), (0, 3, 5),
			};
			var st = new SurfaceTool();
			st.Begin(Mesh.PrimitiveType.Triangles);
			foreach (var (a, b, c) in f) EmitFlat(st, v[a], v[b], v[c]);
			return st.Commit();
		}
	}

	/// <summary>One flat-shaded triangle with an outward normal.</summary>
	private static void EmitFlat(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c)
	{
		Vector3 n = (b - a).Cross(c - a).Normalized();
		if (n.Dot((a + b + c) / 3f) < 0) { (b, c) = (c, b); n = -n; }
		st.SetNormal(n); st.AddVertex(a);
		st.SetNormal(n); st.AddVertex(b);
		st.SetNormal(n); st.AddVertex(c);
	}
}