using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Unified context-weighted interaction targeting for E (and G fertilise).
/// Replaces strict tier lockouts so underfoot plots (including growing plots
/// for fertilising) and faced bare dirt are cleanly selectable without
/// distant targets hijacking focus.
public partial class Main : Node2D
{
	private enum TargetKind { Plot, Npc, Gather, Building, Dirt }

	private sealed class InteractTarget
	{
		public TargetKind Kind;
		public Plot? Plot;
		public Npc? Npc;
		public GatherNode? Gather;
		public PlacedBuilding? Building;
		public Vector2I Cell;
		public Vector2 GroundPos;
		public float Range;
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
			if (playerPos.DistanceTo(pos) > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Plot,
				Plot = plot,
				Cell = plot.Grid,
				GroundPos = pos,
				Range = InteractRange
			});
		}

		foreach (var building in _buildings)
		{
			var pos = BuildingInteractPoint(building);
			if (playerPos.DistanceTo(pos) > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Building,
				Building = building,
				Cell = building.Origin,
				GroundPos = pos,
				Range = InteractRange
			});
		}

		foreach (var npc in _npcs)
		{
			var pos = npc.Node.GlobalPosition;
			if (playerPos.DistanceTo(pos) > TalkRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Npc,
				Npc = npc,
				GroundPos = pos,
				Range = TalkRange
			});
		}

		foreach (var node in _gatherNodes)
		{
			if (!node.Available) continue;
			var pos = node.Sprite.GlobalPosition;
			if (playerPos.DistanceTo(pos) > InteractRange) continue;
			candidates.Add(new InteractTarget
			{
				Kind = TargetKind.Gather,
				Gather = node,
				Cell = node.Grid,
				GroundPos = pos,
				Range = InteractRange
			});
		}

		// Bare tillable dirt — strictly obeys InteractRange (165px) so
		// diagonal cells ~256px away can never be tilled from afar.
		var playerCell = PlayerCell();
		for (var dy = -2; dy <= 2; dy++)
		{
			for (var dx = -2; dx <= 2; dx++)
			{
				var cell = playerCell + new Vector2I(dx, dy);
				if (!IsTillableCell(cell)) continue;
				var pos = IsoGrid.GridToWorld(cell.X, cell.Y);
				if (playerPos.DistanceTo(pos) > InteractRange) continue;
				candidates.Add(new InteractTarget
				{
					Kind = TargetKind.Dirt,
					Cell = cell,
					GroundPos = pos,
					Range = InteractRange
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

	private InteractTarget? SelectBest(List<InteractTarget> candidates)
	{
		InteractTarget? best = null;
		var playerPos = _player.GlobalPosition;
		var playerCell = PlayerCell();
		var facing = FacingVector(_playerFacing);

		foreach (var candidate in candidates)
		{
			var dist = playerPos.DistanceTo(candidate.GroundPos);
			var dot = dist > 0.001f
				? ((candidate.GroundPos - playerPos) / dist).Dot(facing)
				: 0f;
			var score = dist - TargetFrontBias * dot;

			switch (candidate.Kind)
			{
				case TargetKind.Plot:
					var plot = candidate.Plot!;
					if (plot.Grid == playerCell)
					{
						// Standing on a plot (empty, ready, OR growing) strongly wins.
						score -= UnderfootPlotBonus;
					}
					else if (plot.State == PlotState.Growing)
					{
						// Growing plots are cleanly targetable when faced (e.g. for G fertilise)
						// without stealing focus from an adjacent ready/empty plot.
						score += dot > 0.55f ? -20f : 25f;
					}
					else
					{
						score -= 45f;
					}
					break;

				case TargetKind.Npc:
				case TargetKind.Gather:
				case TargetKind.Building:
					score -= 45f;
					break;

				case TargetKind.Dirt:
					if (candidate.Cell == playerCell)
						score += 0f;
					else if (dot > 0.65f && dist < 130f)
						score += 35f;
					else
						score += 75f;
					break;
			}

			candidate.Score = score;
			if (best == null || candidate.Score < best.Score)
				best = candidate;
		}

		if (best == null || _currentTarget == null)
			return best;

		foreach (var candidate in candidates)
		{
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
		_currentTarget = SelectBest(candidates);
	}

	private static bool SameTarget(InteractTarget a, InteractTarget b)
	{
		if (a.Kind != b.Kind) return false;
		return a.Kind switch
		{
			TargetKind.Plot => ReferenceEquals(a.Plot, b.Plot),
			TargetKind.Npc => ReferenceEquals(a.Npc, b.Npc),
			TargetKind.Gather => ReferenceEquals(a.Gather, b.Gather),
			TargetKind.Building => ReferenceEquals(a.Building, b.Building),
			TargetKind.Dirt => a.Cell == b.Cell,
			_ => false
		};
	}

	private void ActOnTarget()
	{
		var target = _currentTarget;
		if (target == null) return;
		FaceToward(target.GroundPos);
		switch (target.Kind)
		{
			case TargetKind.Npc:
				TalkTo(target.Npc!);
				break;
			case TargetKind.Gather:
				TryGather(target.Gather!);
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
					? $"[E] {target.Npc.Name} · shop"
					: $"[E] {target.Npc.Name} · talk";
			case TargetKind.Gather:
				return $"[E] {target.Gather!.Label} · gather";
			case TargetKind.Building:
				return $"[E] {BuildingCatalog.Get(target.Building!.Kind).Name} · interact";
			case TargetKind.Dirt:
				return "[E] Bare ground · till";
			case TargetKind.Plot:
				var plot = target.Plot!;
				switch (plot.State)
				{
					case PlotState.Ready:
						return $"[E] {CropCatalog.Get(plot.Kind).Name} · harvest";
					case PlotState.Growing:
						return _fertiliser > 0
							? $"[G] Growing · {plot.Timer:0.0}s · fertilise"
							: $"Growing · {plot.Timer:0.0}s";
					default:
						var seed = CropCatalog.Get(_selectedCrop);
						return _cropCounts[(int)_selectedCrop] > 0
							? $"[E] Empty plot · plant {seed.Name} (Z)"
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
			case TargetKind.Building:
			case TargetKind.Dirt:
				return true;
			case TargetKind.Plot:
				var plot = target.Plot!;
				if (plot.State == PlotState.Ready) return true;
				if (plot.State == PlotState.Growing) return _fertiliser > 0;
				return plot.State == PlotState.Empty
					&& _cropCounts[(int)_selectedCrop] > 0;
		}
		return false;
	}
}
