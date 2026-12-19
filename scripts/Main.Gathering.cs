using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Gather nodes: wood / berries / stone / ore / starblooms. E near a
/// node collects it; it hides and regrows after a delay.
public partial class Main : Node2D
{
	// A gatherable resource node: E near it collects it, it hides and
	// regrows after GatherRespawnSeconds.
	private class GatherNode
	{
		public Sprite2D Sprite = null!;
		public Vector2I Grid;
		public string Kind = ""; // wood, berries, stone, ore, starbloom
		public string Label = ""; // "wood", "berries", ... for messages
		public bool Available = true;
		public double RespawnTimer;
	}

	private void BuildGatherNodes()
	{
		// Comfy gather props: wood logs and berry bush in the forest,
		// stone pile and ore node in the mines. Pre-colored art, so the
		// nodes take no tint.
		// Exotic: starblooms — the rare plant, gathered for strange
		// corn, feeding the strange-corn / exotic-corn / Influence
		// chain without needing a critter kill.
		// Comfy gather props (pre-colored; the old Kenney tints were
		// placeholder recolors and would double-tint the new art).
		AddGatherNode(-16, 0, _texObjectWoodLogs, Colors.White, "wood", "wood");
		AddGatherNode(-18, 3, _texObjectWoodLogs, Colors.White, "wood", "wood");
		AddGatherNode(-15, 4, _texObjectBerryBush, Colors.White, "berries", "berries");
		AddGatherNode(-17, -1, _texObjectBerryBush, Colors.White, "berries", "berries");
		AddGatherNode(0, -14, _texObjectStonePile, Colors.White, "stone", "stone");
		AddGatherNode(-1, -17, _texObjectStonePile, Colors.White, "stone", "stone");
		AddGatherNode(4, -16, _texObjectOreNode, Colors.White, "ore", "ore");
		AddGatherNode(0, 17, _texExoticPlant, Colors.White, "starbloom", "a rare starbloom");
		AddGatherNode(3, 19, _texExoticPlant, Colors.White, "starbloom", "a rare starbloom");
		AddGatherNode(1, 21, _texExoticPlant, Colors.White, "starbloom", "a rare starbloom");
	}

	private void AddGatherNode(int gx, int gy, Texture2D texture, Color modulate,
		string kind, string label)
	{
		var sprite = new Sprite2D
		{
			Name = $"Gather_{kind}_{gx}_{gy}",
			Texture = texture,
			Modulate = modulate,
			Position = IsoGrid.GridToWorld(gx, gy),
			Centered = false,
			Offset = IsoGrid.FootOffset()
		};
		GetNode<Node2D>("World").AddChild(sprite);
		_gatherNodes.Add(new GatherNode
		{
			Sprite = sprite,
			Grid = new Vector2I(gx, gy),
			Kind = kind,
			Label = label
		});
	}

	private void HandleGatherRespawn(double delta)
	{
		foreach (var node in _gatherNodes)
		{
			if (node.Available) continue;
			node.RespawnTimer -= delta;
			if (node.RespawnTimer <= 0)
			{
				node.Available = true;
				node.Sprite.Visible = true;
			}
		}
	}

	private void TryGather(GatherNode node)
	{
		if (!SpendEnergy(GatherEnergyCost)) return;
		node.Available = false;
		node.RespawnTimer = GatherRespawnSeconds;
		node.Sprite.Visible = false;
		switch (node.Kind)
		{
			case "wood": _wood++; break;
			case "berries": _berries++; break;
			case "stone": _stone++; break;
			case "ore": _ore++; break;
			case "starbloom":
				// A rare plant folds into strange corn — the exotic
				// chain without a critter kill.
				_exoticCorn++;
				Flash("Gathered a rare starbloom. It folds into strange corn.");
				return;
		}
		Flash($"Gathered {node.Label}.");
	}
}
