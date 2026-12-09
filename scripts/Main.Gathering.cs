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
		// Forest: wood (plank piles) and berries (green-tinted hay
		// bushes). Mines: stone (grey hay bales) and ore (a crate).
		// Exotic: starblooms — the rare plant, gathered for strange
		// seeds, feeding the strange-seed / exotic-corn / Influence
		// chain without needing a critter kill.
		AddGatherNode(-8, 0, _texPlanks, Colors.White, "wood", "wood");
		AddGatherNode(-10, 3, _texPlanks, Colors.White, "wood", "wood");
		AddGatherNode(-7, 4, _texHay, new Color(0.35f, 0.65f, 0.3f), "berries", "berries");
		AddGatherNode(-9, -1, _texHay, new Color(0.35f, 0.65f, 0.3f), "berries", "berries");
		AddGatherNode(0, -8, _texHayBales, new Color(0.55f, 0.55f, 0.6f), "stone", "stone");
		AddGatherNode(-1, -11, _texHayBales, new Color(0.55f, 0.55f, 0.6f), "stone", "stone");
		AddGatherNode(4, -10, _texCrate, new Color(0.75f, 0.7f, 0.55f), "ore", "ore");
		AddGatherNode(0, 11, _texExoticPlant, Colors.White, "starbloom", "a rare starbloom");
		AddGatherNode(3, 13, _texExoticPlant, Colors.White, "starbloom", "a rare starbloom");
		AddGatherNode(1, 15, _texExoticPlant, Colors.White, "starbloom", "a rare starbloom");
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
			Offset = IsoGrid.TileOffset()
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

	private GatherNode? NearestGatherNode()
	{
		GatherNode? best = null;
		var bestDist = InteractRange;
		foreach (var node in _gatherNodes)
		{
			if (!node.Available) continue;
			var d = _player.GlobalPosition.DistanceTo(node.Sprite.Position);
			if (d < bestDist)
			{
				bestDist = d;
				best = node;
			}
		}
		return best;
	}

	private void TryGather()
	{
		var node = NearestGatherNode();
		if (node == null)
		{
			Flash("Nothing to gather here.");
			return;
		}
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
				// A rare plant folds into a strange seed — the exotic
				// chain without a critter kill.
				_strangeSeeds++;
				Flash("Gathered a rare starbloom. It folds into a strange seed.");
				return;
		}
		Flash($"Gathered {node.Label}.");
	}
}
