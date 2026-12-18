using System;
using Godot;

/// <summary>
/// MORE BRYCE / LESS BRYCE toggle: a clickable faceted crystal floating in
/// the 3D world, top-left under the MEMORY CARD line. Self-contained input:
/// it raycasts its own _UnhandledInput press and only acts when the ray hits
/// its own collider, so the layer toggle works without MenuDemo knowing it
/// exists (zero-touch constraint). Click flips Enabled, raises Toggled,
/// pulses the scale and plays the spec'd descending whoa SFX (MenuAudio's
/// PlayBack glissando), located by a one-shot type-scan since MenuDemo is
/// zero-touch. The label sits below the crystal, left-aligned from the node
/// origin so it never clips the left screen edge, and reads what the NEXT
/// click will do: MORE BRYCE while the layer is off, LESS BRYCE while it is
/// on.
/// </summary>
public partial class BryceToggle : StaticBody3D
{
	private Label3D _label = null!;
	private bool _enabled;
	private MenuAudio? _audio;      // cached on first click (incl. null)
	private bool _audioSearched;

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
			// Left-aligned (was the Center default): centered text at the
			// top-left anchor overflowed the left screen edge ("S BRYCE" in
			// captures). Left keeps the text inside the screen from the node
			// origin rightward; the anchor nudge in MenuBryce keeps the
			// crystal itself fully on-screen.
			HorizontalAlignment = Godot.HorizontalAlignment.Left,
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

		// Spec'd toggle SFX: the descending whoa glissando, reusing
		// MenuAudio.PlayBack(). MenuAudio lives under MenuDemo's "Audio"
		// child and MenuDemo is zero-touch (no direct path from here, and
		// MenuAudio joins no group), so locate it with a one-shot depth-
		// first type-scan of the scene tree, cached on first click - the
		// tree is fully built by the time any click can arrive. Garnish,
		// not a dependency: if the node is missing the lookup caches null
		// and the click stays silent instead of crashing.
		if (!_audioSearched)
		{
			_audioSearched = true;
			_audio = FindMenuAudio(GetTree().Root);
		}
		_audio?.PlayBack();
	}

	/// <summary>Depth-first scan for the MenuAudio node (MenuDemo's "Audio"
	/// child). Called at most once per toggle instance - the caller caches
	/// the result, null included.</summary>
	private static MenuAudio? FindMenuAudio(Node n)
	{
		if (n is MenuAudio audio) return audio;
		foreach (Node child in n.GetChildren())
		{
			MenuAudio? found = FindMenuAudio(child);
			if (found != null) return found;
		}
		return null;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		Scale = Scale.Lerp(Vector3.One, 1f - Mathf.Exp(-8f * dt));
	}
}