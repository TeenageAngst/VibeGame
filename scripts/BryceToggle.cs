using System;
using Godot;

/// <summary>
/// MORE BRYCE / LESS BRYCE toggle: a clickable faceted crystal floating in
/// the 3D world, top-left under the MEMORY CARD line. Self-contained input:
/// it raycasts its own _UnhandledInput press and only acts when the ray hits
/// its own collider, so the layer toggle works without MenuDemo knowing it
/// exists (zero-touch constraint). Click flips Enabled, raises Toggled and
/// pulses the scale. The label sits below the crystal and reads what the
/// NEXT click will do: MORE BRYCE while the layer is off, LESS BRYCE while
/// it is on.
/// </summary>
public partial class BryceToggle : StaticBody3D
{
	private Label3D _label = null!;
	private bool _enabled;

	/// <summary>Layer state this toggle reflects. Setting it only updates the
	/// label; the Toggled event is raised by the click path, never here, so
	/// MenuBryce can sync the label without recursion.</summary>
	public bool Enabled
	{
		get => _enabled;
		set
		{
			_enabled = value;
			if (_label != null) _label.Text = value ? "LESS BRYCE" : "MORE BRYCE";
		}
	}

	/// <summary>Raised after a successful click has flipped Enabled.</summary>
	public event Action? Toggled;

	public override void _Ready()
	{
		// Faceted crystal body: unshaded, alpha 0.35 - a frosted ghost that
		// reads as clickable without competing with the menu chrome.
		AddChild(new MeshInstance3D
		{
			Mesh = BryceShapes.QuartzMesh(0.22f, 0.5f),
			MaterialOverride = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				AlbedoColor = new Color(1f, 1f, 1f, 0.35f),
			},
		});

		_label = new Label3D
		{
			Text = "MORE BRYCE",
			Position = new Vector3(0f, -0.55f, 0f),
			Modulate = Colors.White,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
		};
		_label.FontSize = 40;
		AddChild(_label);

		// Collision for the self-raycast (same pattern as MenuDemo's orbs and
		// crystal buttons).
		AddChild(new CollisionShape3D { Shape = new SphereShape3D { Radius = 0.45f } });
	}

	/// <summary>Where this toggle currently is on screen - the driver aims
	/// synthetic clicks here, and the owner's cursor lands on the same spot.</summary>
	public Vector2 ScreenPosition()
	{
		var cam = GetViewport().GetCamera3D();
		return cam != null ? cam.UnprojectPosition(GlobalPosition) : Vector2.Zero;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click) return;

		// Same ray construction as MenuDemo.Raycast: camera -> screen point.
		// Only our own collider counts, so clicks anywhere else fall through
		// to MenuDemo untouched.
		var cam = GetViewport().GetCamera3D();
		if (cam == null) return;
		var from = cam.ProjectRayOrigin(click.Position);
		var to = from + cam.ProjectRayNormal(click.Position) * 100f;
		var query = PhysicsRayQueryParameters3D.Create(from, to);
		query.CollideWithBodies = true;
		var hit = GetViewport().GetWorld3D().DirectSpaceState.IntersectRay(query);
		if (hit.Count == 0 || hit["collider"].AsGodotObject() != this) return;

		Enabled = !Enabled;
		Toggled?.Invoke();
		Scale = Vector3.One * 1.3f; // click pulse; _Process eases it back
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		Scale = Scale.Lerp(Vector3.One, 1f - Mathf.Exp(-8f * dt));
	}
}