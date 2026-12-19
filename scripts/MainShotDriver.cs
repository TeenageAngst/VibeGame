using Godot;

namespace VibeGame;

/// One-shot capture driver for the main scene, gated behind
/// VIBE_MAIN_SHOTS=1 — follows the VIBE_MENU_SHOTS / MenuShotDriver
/// precedent: the game runs windowed (Main._Ready gates fullscreen on
/// the same env), plays a short scripted input sequence so the shot
/// shows a LIVE world (boot menu confirmed, walked onto the plots,
/// one action taken), saves a viewport PNG to
/// playtest/shots/alignment-<VIBE_MAIN_SHOT_NAME>.png and quits.
/// Inert in normal runs. Added for the owner-reported alignment
/// investigation (2026-12-19): before/after evidence for the
/// critter/plot/player ground-point unification.
public partial class MainShotDriver : Node
{
	private static readonly string OutDir =
		ProjectSettings.GlobalizePath("res://playtest/shots");

	private int _frames;
	private Node2D _player = null!;
	private bool _debug;
	private string _teleport = "";

	public override void _Ready()
	{
		System.IO.Directory.CreateDirectory(OutDir);
		_player = GetParent().GetNodeOrNull<Node2D>("World/Player")!;
		_debug = OS.GetEnvironment("VIBE_MAIN_SHOT_DEBUG") != "";
		_teleport = OS.GetEnvironment("VIBE_MAIN_SHOT_TELEPORT");
	}

	public override void _Process(double delta)
	{
		// Scripted sequence (~2s at 60fps):
		//  20  Enter   — confirm New Game on the boot menu
		//  25  teleport (VIBE_MAIN_SHOT_TELEPORT=x,y) + debug markers
		//      (VIBE_MAIN_SHOT_DEBUG=1); teleport skips the walk so the
		//      shot stays on the chosen cell
		//  30  W hold  — walk north-west onto the plot block
		//  75  W up    — stop on a plot cell
		//  85  E       — act on the highlighted target (plant or till)
		// 110  capture + quit
		_frames++;
		if (_frames == 20) Tap(Key.Enter);
		if (_frames == 25 && _teleport != "")
		{
			var parts = _teleport.Split(',');
			if (parts.Length == 2
				&& float.TryParse(parts[0], out var gx)
				&& float.TryParse(parts[1], out var gy))
			{
				_player.Position = IsoGrid.GridToWorld((int)gx, (int)gy);
			}
		}
		if (_frames == 25 && _debug)
		{
			var shadow = GetNodeOrNull<Polygon2D>("../World/Player/Shadow");
			if (shadow != null) shadow.Color = new Color(1f, 0f, 0f, 0.85f);
			_player.AddChild(Dot(new Vector2(0, IsoGrid.TileDiamondDrop), Colors.Cyan));
			_player.AddChild(Dot(Vector2.Zero, Colors.Orange));
			GD.Print($"driver: player={_player.Position} shadow={shadow?.GlobalPosition}");
		}
		// Calibration hook: override the Body offset for one capture so a
		// known delta measures the sprite offset/scale mapping (see the
		// alignment investigation, 2026-12-19).
		var bodyOffset = OS.GetEnvironment("VIBE_MAIN_SHOT_BODYOFFSET");
		if (_frames == 25 && bodyOffset != ""
			&& float.TryParse(bodyOffset, out var bodyY))
		{
			GetNodeOrNull<AnimatedSprite2D>("../World/Player/Body")!
				.Offset = new Vector2(0, bodyY);
			GD.Print($"driver: body offset -> {bodyY}");
		}
		if (_teleport == "")
		{
			if (_frames == 30) Hold(Key.W, true);
			if (_frames == 75) Hold(Key.W, false);
			if (_frames == 85) Tap(Key.E);
		}
		if (_frames < 110) return;

		var name = OS.GetEnvironment("VIBE_MAIN_SHOT_NAME");
		if (name == "") name = "shot";
		GetViewport().GetTexture().GetImage().SavePng($"{OutDir}/alignment-{name}.png");
		GD.Print($"MainShotDriver: wrote alignment-{name}.png");
		GetTree().Quit();
	}

	// Small solid disc debug marker, drawn over the sprite.
	private static Polygon2D Dot(Vector2 at, Color color)
	{
		const int n = 12;
		var pts = new Vector2[n];
		for (var i = 0; i < n; i++)
		{
			var a = Mathf.Tau * i / n;
			pts[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 6f + at;
		}
		return new Polygon2D { Polygon = pts, Color = color, ZIndex = 200 };
	}

	private static void Tap(Key key)
	{
		Hold(key, true);
		Hold(key, false);
	}

	// PhysicalKeycode AND Keycode both set so the physical-key paths
	// (IsPhysicalKeyPressed) and the action/keycode paths (ui_accept,
	// menu handling) all see the event.
	private static void Hold(Key key, bool down) =>
		Input.ParseInputEvent(new InputEventKey
		{
			Keycode = key,
			PhysicalKeycode = key,
			Pressed = down,
		});
}