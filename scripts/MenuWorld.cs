using System.Collections.Generic;
using Godot;

/// <summary>
/// Procedural Y2K menu environment: starfield backdrop, scrolling cyber-green
/// grid horizon, drifting iridescent blobs, chrome rings, and an idle camera
/// drift with punch-in/out and a showcase orbit. Everything is primitives +
/// shaders - no external assets. In the real build this hosts inside a
/// SubViewport; the prototype runs it as a standalone scene root child.
/// </summary>
public partial class MenuWorld : Node3D
{
	private Camera3D _camera = null!;
	private Node3D _focus = null!;
	private MeshInstance3D _ringA = null!;
	private MeshInstance3D _ringB = null!;

	private readonly List<(MeshInstance3D Blob, Vector3 Origin, float Phase, float Speed)> _blobs = new();

	private Vector3 _camBase = new(0, 0, 8);
	private float _punch;          // 0 = parked, 1 = punched in
	private float _punchTarget;
	private float _orbit;          // showcase orbit angle

	/// <summary>Where tile layouts are parented (world origin, in front of camera).</summary>
	public Node3D TileAnchor { get; private set; } = null!;

	/// <summary>When true the camera slowly orbits the scene and rings spin up.</summary>
	public bool ShowcaseActive { get; set; }

	public override void _Ready()
	{
		TileAnchor = new Node3D { Name = "TileAnchor" };
		AddChild(TileAnchor);

		_focus = new Node3D { Name = "Focus", Position = new Vector3(0, 0.1f, 0) };
		AddChild(_focus);

		_camera = new Camera3D { Name = "Camera", Position = _camBase };
		AddChild(_camera);
		_camera.LookAt(_focus.GlobalPosition);

		// Starfield backdrop plane (faces the camera at +Z).
		var sky = new MeshInstance3D
		{
			Name = "Starfield",
			Mesh = new PlaneMesh { Size = new Vector2(240, 140) },
			Position = new Vector3(0, 0, -60),
			RotationDegrees = new Vector3(90, 0, 0),
			MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_starfield.gdshader") },
		};
		AddChild(sky);

		// Grid horizon floor (PlaneMesh faces +Y by default - no rotation).
		var grid = new MeshInstance3D
		{
			Name = "GridHorizon",
			Mesh = new PlaneMesh { Size = new Vector2(240, 240) },
			Position = new Vector3(0, -1.6f, 0),
			MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_grid.gdshader") },
		};
		AddChild(grid);

		// Drifting iridescent blobs, kept clear of the tile zone near origin.
		AddBlob(new Vector3(-3.4f, 1.5f, -4.5f), 0.9f, 0.0f);
		AddBlob(new Vector3(3.8f, -0.9f, -5.5f), 1.2f, 2.1f);
		AddBlob(new Vector3(-2.4f, -1.2f, -2.8f), 0.5f, 4.0f);
		AddBlob(new Vector3(2.9f, 1.9f, -3.2f), 0.65f, 1.3f);
		AddBlob(new Vector3(0.6f, -1.9f, -7.0f), 1.4f, 5.2f);

		// Chrome rings framing the tile area.
		var chrome = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_chrome.gdshader") };
		_ringA = new MeshInstance3D
		{
			Name = "Rings",
			Mesh = new TorusMesh { InnerRadius = 1.6f, OuterRadius = 1.85f },
			Position = new Vector3(0, 0.15f, -2.6f),
			RotationDegrees = new Vector3(70, 0, 10),
			MaterialOverride = chrome,
		};
		AddChild(_ringA);
		_ringB = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 2.6f, OuterRadius = 2.8f },
			Position = new Vector3(0, 0, -5.5f),
			RotationDegrees = new Vector3(105, 0, -15),
			MaterialOverride = chrome,
		};
		AddChild(_ringB);
	}

	private void AddBlob(Vector3 origin, float radius, float phase)
	{
		var blob = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = radius, Height = radius * 2, RadialSegments = 48 },
			Position = origin,
			MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/menu_iridescent.gdshader") },
		};
		AddChild(blob);
		_blobs.Add((blob, origin, phase, 0.4f + phase * 0.11f));
	}

	public void PunchIn() => _punchTarget = 1f;
	public void PunchOut() => _punchTarget = 0f;

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		float t = (float)Time.GetTicksMsec() / 1000f;

		_punch = Mathf.Lerp(_punch, _punchTarget, 1f - Mathf.Exp(-8f * dt));
		_camBase.Z = 8f - 1.7f * _punch;

		Vector3 target;
		if (ShowcaseActive)
		{
			_orbit += dt * 0.35f;
			target = new Vector3(
				Mathf.Sin(_orbit) * 9.5f,
				1.6f + Mathf.Sin(t * 0.2f) * 0.4f,
				Mathf.Cos(_orbit) * 9.5f);
		}
		else
		{
			target = _camBase + new Vector3(
				Mathf.Sin(t * 0.31f) * 0.30f,
				Mathf.Sin(t * 0.23f) * 0.18f,
				0);
		}

		// Smooth follow handles punch impulses, orbit handoff, and drift alike.
		_camera.GlobalPosition = _camera.GlobalPosition.Lerp(target, 1f - Mathf.Exp(-6f * dt));
		_camera.LookAt(_focus.GlobalPosition);

		foreach (var (blob, origin, phase, speed) in _blobs)
		{
			blob.GlobalPosition = origin + new Vector3(
				Mathf.Sin(t * speed + phase) * 0.5f,
				Mathf.Sin(t * speed * 0.7f + phase * 2f) * 0.4f,
				Mathf.Cos(t * speed * 0.8f + phase) * 0.3f);
		}

		float spin = ShowcaseActive ? 3f : 1f;
		_ringA.Rotate(Vector3.Up, 0.20f * spin * dt);
		_ringA.Rotate(Vector3.Right, 0.05f * spin * dt);
		_ringB.Rotate(Vector3.Up, -0.14f * spin * dt);
		_ringB.Rotate(Vector3.Right, 0.05f * spin * dt);
	}
}
