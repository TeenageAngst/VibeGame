using System;
using Godot;

namespace VibeGame;

/// <summary>
/// Builds a SpriteFrames from a Grab3D character's 2x sheets. The pack's
/// walk sheet is 12 columns x 8 rows (256 px cells, rows S, SW, W, NW, N,
/// NE, E, SE); the idle sheet is 1 column x 8 rows. FacingNames indexes
/// clockwise from east so it matches Main._playerFacing.
/// </summary>
public static class Grab3dCharacter
{
	public static readonly string[] FacingNames =
		{ "e", "se", "s", "sw", "w", "nw", "n", "ne" };

	private static readonly string[] SheetRows =
		{ "s", "sw", "w", "nw", "n", "ne", "e", "se" };

	public static SpriteFrames Build(string slug)
	{
		var walk = GD.Load<Texture2D>(
			$"res://art/_generated/clean/{slug}/{slug}_iso_walk.png");
		var idle = GD.Load<Texture2D>(
			$"res://art/_generated/clean/{slug}/{slug}_iso_idle.png");
		if (walk == null || idle == null)
			throw new InvalidOperationException(
				$"Grab3D character '{slug}' is missing its walk or idle sheet.");

		var frames = new SpriteFrames();
		if (frames.HasAnimation("default"))
			frames.RemoveAnimation("default");

		foreach (var direction in FacingNames)
		{
			var row = Array.IndexOf(SheetRows, direction);
			if (row < 0)
				throw new InvalidOperationException(
					$"No Grab3D sheet row for direction '{direction}'.");

			var walkName = $"walk_{direction}";
			frames.AddAnimation(walkName);
			frames.SetAnimationSpeed(walkName, 12);
			frames.SetAnimationLoopMode(walkName, SpriteFrames.LoopMode.Linear);
			for (var col = 0; col < 12; col++)
			{
				frames.AddFrame(walkName, new AtlasTexture
				{
					Atlas = walk,
					Region = new Rect2(col * 256, row * 256, 256, 256)
				});
			}

			var idleName = $"idle_{direction}";
			frames.AddAnimation(idleName);
			frames.SetAnimationSpeed(idleName, 12);
			frames.SetAnimationLoopMode(idleName, SpriteFrames.LoopMode.None);
			frames.AddFrame(idleName, new AtlasTexture
			{
				Atlas = idle,
				Region = new Rect2(0, row * 256, 256, 256)
			});
		}

		return frames;
	}
}
