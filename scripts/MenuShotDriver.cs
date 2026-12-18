using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>DEBUG-ONLY verification harness. Boots MenuDemo windowed at
/// 1920x1080, replays a fixed input script, and saves one PNG per state to
/// playtest/menu-shots/godot/ so changes can be visually verified without a
/// human at the keyboard. Not referenced by any game scene.</summary>
public partial class MenuShotDriver : Node3D
{
	// Project-relative (controller ruling): captures must land inside the
	// repo running the driver, not a hardcoded absolute path.
	private static readonly string OutDir = ProjectSettings.GlobalizePath("res://playtest/menu-shots/godot");

	public override async void _Ready()
	{
		System.IO.Directory.CreateDirectory(OutDir);
		var demo = GD.Load<PackedScene>("res://scenes/menu/MenuDemo.tscn").Instantiate();
		AddChild(demo);

		await Settle(2.5f); // title/banner/footer bakes + boot screen
		await Shoot("01-boot");

		Press(Key.Enter); // boot gate -> loading bar
		await Shoot("02-loading", 0.35f);
		await Settle(2.8f); // load fill + transition + main bars bake
		await Shoot("03-main");

		// BRYCE toggle (Task 1): synthetic-click the in-world toggle through
		// the same _UnhandledInput path a real mouse press takes; MenuBryce
		// must print [MenuBryce] state=on.
		var bryce = demo.GetNodeOrNull<MenuBryce>("World/Bryce");
		if (bryce?.Toggle == null)
		{
			GD.PrintErr("[MenuShotDriver] BRYCE toggle missing - layer toggle untested");
		}
		else
		{
			Vector2 brycePos = bryce.Toggle.ScreenPosition();
			GD.Print($"[MenuShotDriver] bryce toggle screen pos: {brycePos}");
			Click(brycePos);
		}
		await Settle(0.6f);
		await Shoot("bryce-01-main-on");

		// Task 2: the water element itself (toggle on, main screen), plus the
		// flicker probe later tasks re-assert (review focus #2): three frames
		// 120 ms apart while the water runs - no blend-order swap allowed.
		// Shoot() records each name, so all four land in the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-02-water");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-flicker{f}");
		}

		// Task 3: the marble colonnade itself (toggle on, main screen): six
		// fake-lit columns ringing the scene, accent-tinted speculars.
		await Settle(0.15f);
		await Shoot("bryce-03-columns");

		// Task 4: orbiting orbs + spiral crystal staircase (toggle on, main
		// screen), plus the re-asserted flicker probe (review focus #2):
		// three frames 120 ms apart - the halos over the water must not
		// blend-order swap. Shoot() records each name, so all four land in
		// the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-05-ornaments");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-05-flicker{f}");
		}

		// Task 5: the hovering toroidals mid-drift (toggle on, main screen),
		// plus the re-asserted flicker probe (review focus #2) and the dt-
		// spike slosh guard re-assert (review focus #4): four frames 120 ms
		// apart - no blend-order swap and no bowl surface pop allowed.
		// Shoot() records each name, so all four land in the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-05-slosh");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-05-slosh-flicker{f}");
		}

		// Wave B: the whole swarm live at once (grid + tunnel + prisms +
		// statues + density-bumped orbs/slabs/toroidals), main screen with
		// BRYCE on, plus the re-asserted flicker probe (review focus #2).
		// Shoot() records each name, so all four land in the VERIFY gate.
		await Settle(0.15f);
		await Shoot("bryce-06-swarm");
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"bryce-06-flicker{f}");
		}

		// FPS probe (wave-B task 6): average Engine.GetFramesPerSecond() over
		// ~2 s and print once. Placed HERE - right after the swarm captures,
		// while BRYCE is on and everything is live - because the <55 fps cut
		// rule (orbs/slabs) is about this layer; at the end of the run BRYCE
		// is toggled off and the measurement would be of an empty scene.
		double fpsSum = 0.0;
		const int fpsSamples = 20;
		for (int i = 0; i < fpsSamples; i++)
		{
			await Settle(0.1f);
			fpsSum += Engine.GetFramesPerSecond();
		}
		GD.Print($"[MenuShotDriver] fps={fpsSum / fpsSamples:F1}");

		// GUI routing probe: synthetic click on the DnB pad button (index 4,
		// bottom center). If [PadDbg] fires, synthetic GUI input reaches the
		// controls and the bug is real-mouse-specific; if not, the whole GUI
		// input path is dead.
		GD.Print("[MenuShotDriver] GUI probe: clicking DnB pad");
		Click(new Vector2(1550, 1032));
		await Settle(0.4f);

		// Flicker probe: three frames 120ms apart while the camera sways.
		for (int f = 0; f < 3; f++)
		{
			await Settle(0.12f);
			await Shoot($"flicker{f}");
		}

		Press(Key.Down);
		await Settle(0.5f);
		await Shoot("04-main-sel2");

		Press(Key.Up); // selection back to index 0 so Enter = NEW GAME
		await Settle(0.3f);
		Press(Key.Enter); // NEW GAME
		await Settle(2.8f);
		await Shoot("05-newgame");
		Press(Key.Down);
		await Settle(0.4f);
		await Shoot("06-newgame-diff2");

		Press(Key.Escape); // back to main
		await Settle(2.8f);
		await Shoot("07-back-main");

		// BRYCE off again: same click path; MenuBryce must print state=off.
		if (bryce?.Toggle != null) Click(bryce.Toggle.ScreenPosition());
		await Settle(0.6f);
		await Shoot("bryce-04-off");

		// SETTINGS is the 3rd bar (index 2).
		Press(Key.Down); Press(Key.Down);
		await Settle(0.5f);
		await Shoot("08-main-sel-settings");
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("09-settings");

		Press(Key.Enter); // toggle MUSIC row
		await Settle(0.6f);
		await Shoot("10-settings-toggled");

		Press(Key.Escape);
		await Settle(2.8f);

		// LOAD GAME is the 2nd bar (index 1).
		Press(Key.Down);
		await Settle(0.4f);
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("11-load");

		Press(Key.Enter); // SLOT 1 -> toast
		await Settle(0.5f);
		await Shoot("12-load-toast");

		Press(Key.Escape);
		await Settle(2.8f);

		// CREDITS is the 4th bar (index 3).
		Press(Key.Down); Press(Key.Down); Press(Key.Down);
		await Settle(0.4f);
		Press(Key.Enter);
		await Settle(1.5f);
		await Shoot("13-credits");
		await Settle(3.0f); // let the scroll run
		await Shoot("14-credits-scrolled");

		Press(Key.Escape);
		await Settle(2.8f);

		// ABOUT is the 5th bar (index 4).
		Press(Key.Down); Press(Key.Down); Press(Key.Down); Press(Key.Down);
		await Settle(0.4f);
		Press(Key.Enter);
		await Settle(2.8f);
		await Shoot("15-about");

		GD.Print("[MenuShotDriver] done");
		if (GetNodeOrNull<MenuDemo>("MenuDemo") is MenuDemo demoNode)
			demoNode.GetNodeOrNull<MenuAudio>("Audio")?.ExportWavs(ProjectSettings.GlobalizePath("res://playtest/menu-shots/audio"));

		// Lock-in gate (DDT): every state we claimed to capture must exist and
		// be a real frame. Godot's process exit code is unreliable here (benign
		// teardown noise makes it non-zero even on clean runs), so the gate is
		// the printed VERIFY PASS/FAIL marker.
		bool ok = true;
		foreach (var name in _shots)
		{
			var path = $"{OutDir}/{name}.png";
			var fi = new System.IO.FileInfo(path);
			if (!fi.Exists || fi.Length < 1024)
			{
				ok = false;
				GD.PrintErr($"[MenuShotDriver] VERIFY FAIL: missing or blank {path}");
			}
		}
		GD.Print(ok ? "[MenuShotDriver] VERIFY PASS" : "[MenuShotDriver] VERIFY FAIL");
		GetTree().Quit(ok ? 0 : 1);
	}

	private readonly List<string> _shots = new();

	private async Task Settle(float seconds) =>
		await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

	private async Task Frames(int n)
	{
		for (int i = 0; i < n; i++)
			await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
	}

	private async Task Shoot(string name, float settle = 0f)
	{
		if (settle > 0f) await ToSignal(GetTree().CreateTimer(settle), SceneTreeTimer.SignalName.Timeout);
		await Frames(2);
		var img = GetViewport().GetTexture().GetImage();
		img.SavePng($"{OutDir}/{name}.png");
		_shots.Add(name);
		GD.Print($"[MenuShotDriver] captured {name}");
	}

	private static void Press(Key keycode)
	{
		Input.ParseInputEvent(new InputEventKey { Keycode = keycode, Pressed = true });
		Input.ParseInputEvent(new InputEventKey { Keycode = keycode, Pressed = false });
	}

	private static void Click(Vector2 pos)
	{
		Input.ParseInputEvent(new InputEventMouseButton
		{
			ButtonIndex = MouseButton.Left, Pressed = true, Position = pos, GlobalPosition = pos,
		});
		Input.ParseInputEvent(new InputEventMouseButton
		{
			ButtonIndex = MouseButton.Left, Pressed = false, Position = pos, GlobalPosition = pos,
		});
	}
}
