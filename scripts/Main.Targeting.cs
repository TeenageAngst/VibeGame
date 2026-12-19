using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Targeting: one registry of everything the player could act on, scored
/// by distance and facing, with a little stickiness so the target does
/// not flicker when two things are equidistant. The highlight (Task 5)
/// reads _currentTarget, and E / Space act on it.
public partial class Main : Node2D
{
	private enum TargetKind { Plot, Npc, Gather, Critter, Building, Dirt }

	private sealed class InteractTarget
	{
		public TargetKind Kind;
		public Plot? Plot;
		public Npc? Npc;
		public GatherNode? Gather;
		public Critter? Critter;
		public PlacedBuilding? Building;
		public Vector2I Cell;
		public Vector2 GroundPos;
		public float Range;
		public int Tier;
		public float Score;
	}

	private const float TargetFrontBias = 70f;
	private const float TargetStickiness = 25f;
	private const float UnderfootPlotBonus = 1000f;

	private Vector2I PlayerCell()
	{
		var grid = IsoGrid.WorldToGrid(_player.Position);
		return new Vector2I(Mathf.RoundToInt(grid.X), Mathf.RoundToInt(grid.Y));
	}

	private InteractTarget? _currentTarget;

	private List<InteractTarget> BuildCandidates()
	{
		var candidates = new List<InteractTarget>();
		var playerPos = _player.GlobalPosition;

		foreach (var plot in _plots)
		{
			var pos = plot.Sprite.GlobalPosition;
			var dist = playerPos.DistanceTo(pos);
			if (dist > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Plot,
				Plot = plot,
				GroundPos = pos,
				Range = InteractRange,
				Tier = plot.State == PlotState.Growing ? 2 : 1
			});
		}

		foreach (var building in _buildings)
		{
			var pos = BuildingInteractPoint(building);
			var dist = playerPos.DistanceTo(pos);
			if (dist > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Building,
				Building = building,
				Cell = building.Origin,
				GroundPos = pos,
				Range = InteractRange,
				Tier = 1
			});
		}

		foreach (var npc in _npcs)
		{
			var pos = npc.Node.GlobalPosition;
			var dist = playerPos.DistanceTo(pos);
			if (dist > TalkRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Npc,
				Npc = npc,
				GroundPos = pos,
				Range = TalkRange,
				Tier = 1
			});
		}

		foreach (var node in _gatherNodes)
		{
			if (!node.Available) continue;
			var pos = node.Sprite.GlobalPosition;
			var dist = playerPos.DistanceTo(pos);
			if (dist > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Gather,
				Gather = node,
				GroundPos = pos,
				Range = InteractRange,
				Tier = 1
			});
		}

		foreach (var critter in _critters)
		{
			if (!critter.Alive || critter.Tamed) continue;
			var pos = critter.Node.GlobalPosition;
			var dist = playerPos.DistanceTo(pos);
			if (dist > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Critter,
				Critter = critter,
				GroundPos = pos,
				Range = InteractRange,
				Tier = 1
			});
		}

		// Bare farm dirt within +/-2 cells of the player's rounded cell
		// (25 lookups): tier 3, so it loses to any plot / NPC / gather /
		// critter candidate. Building footprint cells fail IsTillableCell
		// (they are reserved), so they never appear as dirt.
		var playerGrid = IsoGrid.WorldToGrid(_player.Position);
		var playerCell = new Vector2I(
			Mathf.RoundToInt(playerGrid.X),
			Mathf.RoundToInt(playerGrid.Y));
		for (var dy = -2; dy <= 2; dy++)
		{
			for (var dx = -2; dx <= 2; dx++)
			{
				var cell = playerCell + new Vector2I(dx, dy);
				if (!IsTillableCell(cell)) continue;
				candidates.Add(new InteractTarget
				{
					Kind = TargetKind.Dirt,
					Cell = cell,
					GroundPos = IsoGrid.GridToWorld(cell.X, cell.Y),
					Range = InteractRange,
					Tier = 3
				});
			}
		}

		return candidates;
	}

	private Vector2 FacingVector(int facing)
	{
		var a = facing * Mathf.Pi / 4f;
		return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
	}

	private InteractTarget? SelectBest(List<InteractTarget> candidates, int tier)
	{
		InteractTarget? best = null;
		var facing = FacingVector(_playerFacing);

		foreach (var candidate in candidates)
		{
			if (candidate.Tier != tier) continue;
			var dist = _player.GlobalPosition.DistanceTo(candidate.GroundPos);
			var dot = dist > 0.001f
				? ((candidate.GroundPos - _player.GlobalPosition) / dist).Dot(facing)
				: 0f;
			candidate.Score = dist - TargetFrontBias * dot;
			// The plot the player is standing on wins over anything else in
			// range (including the stickiness margin), so E on an empty plot
			// never locks onto a nearby critter. Only that plot is affected:
			// every other candidate keeps plain distance + facing scoring.
			if (candidate.Kind == TargetKind.Plot && candidate.Plot != null
				&& candidate.Plot.Grid == PlayerCell())
				candidate.Score -= UnderfootPlotBonus;
			// Ties keep the first candidate in build order.
			if (best == null || candidate.Score < best.Score)
				best = candidate;
		}

		if (best == null || _currentTarget == null || _currentTarget.Tier != tier)
			return best;

		foreach (var candidate in candidates)
		{
			if (candidate.Tier != tier) continue;
			if (!SameTarget(candidate, _currentTarget)) continue;
			if (candidate.Score <= best.Score + TargetStickiness)
				return candidate;
			break;
		}

		return best;
	}

	private void UpdateTarget()
	{
		var candidates = BuildCandidates();
		// Tier order keeps dirt last: it only becomes the target when no
		// tier-1 or tier-2 candidate exists.
		_currentTarget = SelectBest(candidates, 1)
			?? SelectBest(candidates, 2)
			?? SelectBest(candidates, 3);
	}

	private static bool SameTarget(InteractTarget a, InteractTarget b)
	{
		if (a.Kind != b.Kind) return false;
		return a.Kind switch
		{
			TargetKind.Plot => ReferenceEquals(a.Plot, b.Plot),
			TargetKind.Npc => ReferenceEquals(a.Npc, b.Npc),
			TargetKind.Gather => ReferenceEquals(a.Gather, b.Gather),
			TargetKind.Critter => ReferenceEquals(a.Critter, b.Critter),
			TargetKind.Building => ReferenceEquals(a.Building, b.Building),
			TargetKind.Dirt => a.Cell == b.Cell,
			_ => false
		};
	}

	private void ActOnTarget()
	{
		var target = _currentTarget;
		if (target == null) return;
		switch (target.Kind)
		{
			case TargetKind.Npc:
				TalkTo(target.Npc!);
				break;
			case TargetKind.Gather:
				TryGather(target.Gather!);
				break;
			case TargetKind.Critter:
				TrySwingAt(target.Critter!);
				break;
			case TargetKind.Building:
				InteractWithBuilding(target.Building!);
				break;
			case TargetKind.Dirt:
				TryTill(target.Cell);
				break;
			case TargetKind.Plot:
				var plot = target.Plot!;
				switch (plot.State)
				{
					case PlotState.Empty: TryPlant(plot); break;
					case PlotState.Ready: TryHarvest(plot); break;
					default: Flash("It's still growing..."); break;
				}
				break;
		}
	}

	private string TargetLabel(InteractTarget target)
	{
		switch (target.Kind)
		{
			case TargetKind.Npc:
				return target.Npc!.IsTrader
					? $"{target.Npc.Name} · shop"
					: $"{target.Npc.Name} · talk";
			case TargetKind.Gather:
				return $"{target.Gather!.Label} · gather";
			case TargetKind.Critter:
				return $"{target.Critter!.Name} · strike";
			case TargetKind.Building:
				return $"{BuildingCatalog.Get(target.Building!.Kind).Name} · interact";
			case TargetKind.Dirt:
				return "Bare ground · till";
			case TargetKind.Plot:
				var plot = target.Plot!;
				switch (plot.State)
				{
					case PlotState.Ready:
						return $"{CropCatalog.Get(plot.Kind).Name} · harvest";
					case PlotState.Growing:
						return $"Growing · {plot.Timer:0.0}s";
					default:
						// E plants the SELECTED seed; Z cycles it.
						var seed = CropCatalog.Get(_selectedCrop);
						return _cropCounts[(int)_selectedCrop] > 0
							? $"Empty plot · plant {seed.Name} (Z: cycle)"
							: $"Empty plot · no {seed.Name.ToLowerInvariant()}";
				}
		}
		return "";
	}

	private bool TargetIsActionable(InteractTarget target)
	{
		switch (target.Kind)
		{
			case TargetKind.Npc:
			case TargetKind.Gather:
			case TargetKind.Critter:
			case TargetKind.Building:
			case TargetKind.Dirt:
				return true;
			case TargetKind.Plot:
				var plot = target.Plot!;
				if (plot.State == PlotState.Ready) return true;
				return plot.State == PlotState.Empty
					&& _cropCounts[(int)_selectedCrop] > 0;
		}
		return false;
	}
}
