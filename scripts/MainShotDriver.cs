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

	public override void _Ready() => System.IO.Directory.CreateDirectory(OutDir);

	public override void _Process(double delta)
	{
		// Scripted sequence (~2s at 60fps):
		//  20  Enter   — confirm New Game on the boot menu
		//  30  W hold  — walk north-west onto the plot block
		//  75  W up    — stop on a plot cell
		//  85  E       — act on the highlighted target (plant or till)
		// 110  capture + quit
		_frames++;
		if (_frames == 20) Tap(Key.Enter);
		if (_frames == 30) Hold(Key.W, true);
		if (_frames == 75) Hold(Key.W, false);
		if (_frames == 85) Tap(Key.E);
		if (_frames < 110) return;

		var name = OS.GetEnvironment("VIBE_MAIN_SHOT_NAME");
		if (name == "") name = "shot";
		GetViewport().GetTexture().GetImage().SavePng($"{OutDir}/alignment-{name}.png");
		GD.Print($"MainShotDriver: wrote alignment-{name}.png");
		GetTree().Quit();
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