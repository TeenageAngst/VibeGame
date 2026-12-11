using System.Collections.Generic;
using Godot;

namespace VibeGame;

// Farm-expansion building core (task 4): placement validation, placement,
// demolition with a half-cost refund, interaction flashes, and the save
// hooks ClearBuildings / RestoreBuildings. A building occupies a
// Width x Depth footprint anchored at its origin cell (see
// BuildingCatalog); every footprint cell is reserved, and only the solid
// mask cells additionally block the player. Open yard cells reserve the
// ground only — demolition releases the whole footprint, so yard cells
// become ordinary farm dirt again. Paths, static decor, plots and village
// homes were never part of a footprint and stay reserved.
public partial class Main : Node2D
{
	// One standing building: its catalog kind, the origin cell of its
	// footprint, and the scene instance hanging under World.
	private sealed class PlacedBuilding
	{
		public BuildingKind Kind;
		public Vector2I Origin;
		public Node2D Visual = null!;
	}

	private readonly List<PlacedBuilding> _buildings = new();
	// Every footprint cell of every standing building -> its owner.
	private readonly Dictionary<Vector2I, PlacedBuilding> _buildingCells = new();

	// What demolition hands back: half of each build cost (floor).
	private readonly record struct BuildingRefund(int Wood, int Stone, int Ore);

	private PlacedBuilding? BuildingAt(Vector2I cell)
		=> _buildingCells.TryGetValue(cell, out var building) ? building : null;

	// A footprint cell is buildable when it is farm ground (area 0),
	// not a path, not reserved (plot / decor / another building) and not
	// solid (player / village home). A solid footprint cell may not be
	// the player's own cell — placement under the player is refused so
	// the player cannot be trapped. ignorePlayerCell skips ONLY that one
	// refusal (save restore needs it: the player still sits at the scene
	// spawn while RestoreBuildings runs); every other check — ground,
	// area 0, path, reserved, footprint overlap — still applies. This
	// pass builds only on the farm (area 0); off-farm placement is
	// refused with the same reasons.
	private bool CanPlaceBuilding(BuildingKind kind, Vector2I origin, bool ignorePlayerCell = false)
		=> CanPlaceBuilding(kind, origin, out _, ignorePlayerCell);

	private bool CanPlaceBuilding(BuildingKind kind, Vector2I origin, out string reason, bool ignorePlayerCell = false)
	{
		reason = "";
		var def = BuildingCatalog.Get(kind);
		var playerGrid = IsoGrid.WorldToGrid(_player.Position);
		var playerCell = new Vector2I(
			Mathf.RoundToInt(playerGrid.X),
			Mathf.RoundToInt(playerGrid.Y));
		foreach (var cell in def.Cells(origin))
		{
			if (!_groundCells.Contains(cell))
			{
				reason = "Not enough room.";
				return false;
			}
			if (_cellArea[cell] != 0)
			{
				reason = "That spot is taken.";
				return false;
			}
			if (_pathCells.Contains(cell) || IsCellReserved(cell) || IsSolidBlockedCell(cell))
			{
				reason = "That spot is taken.";
				return false;
			}
			if (!ignorePlayerCell && def.IsSolid(origin, cell) && cell == playerCell)
			{
				reason = "You are standing there.";
				return false;
			}
		}
		return true;
	}

	// Building costs use wood, stone and ore only (no new resources).
	// There is no shared spend helper in the project, so this is the
	// building-local one: all-or-nothing, flashing the first shortfall.
	private bool SpendMaterials(BuildingDef def)
	{
		if (_wood < def.WoodCost)
		{
			Flash($"Need {def.WoodCost - _wood} more wood.");
			return false;
		}
		if (_stone < def.StoneCost)
		{
			Flash($"Need {def.StoneCost - _stone} more stone.");
			return false;
		}
		if (_ore < def.OreCost)
		{
			Flash($"Need {def.OreCost - _ore} more ore.");
			return false;
		}
		_wood -= def.WoodCost;
		_stone -= def.StoneCost;
		_ore -= def.OreCost;
		return true;
	}

	// The scene is loaded at placement time (GD.Load), not in _Ready:
	// the five building scenes land with task 5, and startup must not
	// depend on them existing.
	private bool TryPlaceBuilding(BuildingKind kind, Vector2I origin, bool spendMaterials = true, bool ignorePlayerCell = false)
	{
		if (!CanPlaceBuilding(kind, origin, ignorePlayerCell)) return false;
		var def = BuildingCatalog.Get(kind);
		if (spendMaterials && !SpendMaterials(def)) return false;
		var visual = GD.Load<PackedScene>(def.ScenePath).Instantiate<Node2D>();
		visual.Position = IsoGrid.GridToWorld(origin.X, origin.Y);
		GetNode<Node2D>("World").AddChild(visual);
		var building = new PlacedBuilding { Kind = kind, Origin = origin, Visual = visual };
		foreach (var cell in def.Cells(origin))
		{
			ReserveCell(cell);
			_buildingCells[cell] = building;
		}
		foreach (var cell in def.SolidCells(origin))
		{
			BlockCell(cell); // also reserves — harmless double-add
		}
		_buildings.Add(building);
		Flash($"Built the {def.Name}.");
		return true;
	}

	// Demolition: refund half of each cost (floor), free the visual, and
	// release every footprint cell from both the reserved and solid sets,
	// so solid cells and yard cells alike become ordinary farm dirt.
	// Cells that were never part of a footprint (paths, static decor,
	// village homes) stay reserved.
	private bool TryRemoveBuildingAt(Vector2I cell, out BuildingRefund refund, out BuildingDef? removed)
	{
		refund = default;
		removed = null;
		var building = BuildingAt(cell);
		if (building == null) return false;
		var def = BuildingCatalog.Get(building.Kind);
		refund = new BuildingRefund(def.WoodCost / 2, def.StoneCost / 2, def.OreCost / 2);
		_wood += refund.Wood;
		_stone += refund.Stone;
		_ore += refund.Ore;
		building.Visual.QueueFree();
		foreach (var footprint in def.Cells(building.Origin))
		{
			_buildingCells.Remove(footprint);
			UnblockCell(footprint);
		}
		_buildings.Remove(building);
		removed = def;
		return true;
	}

	// The world-space centre of the footprint cell nearest the player.
	private Vector2 BuildingInteractPoint(PlacedBuilding building)
	{
		var def = BuildingCatalog.Get(building.Kind);
		var playerGrid = IsoGrid.WorldToGrid(_player.Position);
		var playerCell = new Vector2I(
			Mathf.RoundToInt(playerGrid.X),
			Mathf.RoundToInt(playerGrid.Y));
		var best = building.Origin;
		var bestDist = float.MaxValue;
		foreach (var cell in def.Cells(building.Origin))
		{
			var dist = (cell - playerCell).Length();
			if (dist < bestDist)
			{
				bestDist = dist;
				best = cell;
			}
		}
		return IsoGrid.GridToWorld(best.X, best.Y);
	}

	private void InteractWithBuilding(PlacedBuilding building)
	{
		Flash(BuildingCatalog.Get(building.Kind).InteractMessage);
	}

	// Wipe every standing building: free the visuals, clear both
	// lookups, and release every footprint cell.
	private void ClearBuildings()
	{
		foreach (var building in _buildings)
		{
			var def = BuildingCatalog.Get(building.Kind);
			foreach (var cell in def.Cells(building.Origin))
			{
				UnblockCell(cell);
			}
			building.Visual.QueueFree();
		}
		_buildings.Clear();
		_buildingCells.Clear();
	}

	// Save hook: start from empty (ClearBuildings), then re-place each
	// saved building without charging materials. Entries whose kind is
	// out of range are ignored. The player-position refusal is skipped
	// (ignorePlayerCell): the player is still at the scene spawn (3,3)
	// here, so a saved building covering the spawn cell must restore,
	// not vanish. Every other validity check still runs.
	private void RestoreBuildings(List<BuildingSaveData>? saved)
	{
		ClearBuildings();
		if (saved == null) return;
		foreach (var entry in saved)
		{
			if (entry.Kind < 0 || entry.Kind > (int)BuildingKind.MiniDatacenter) continue;
			TryPlaceBuilding((BuildingKind)entry.Kind, new Vector2I(entry.Gx, entry.Gy), spendMaterials: false, ignorePlayerCell: true);
		}
	}

	// "Refunded 4 wood, 3 stone." — zero amounts are skipped.
	private static string RefundText(BuildingDef def, BuildingRefund refund)
	{
		var parts = new List<string>();
		if (refund.Wood > 0) parts.Add($"{refund.Wood} wood");
		if (refund.Stone > 0) parts.Add($"{refund.Stone} stone");
		if (refund.Ore > 0) parts.Add($"{refund.Ore} ore");
		if (parts.Count == 0) return "No refund.";
		return $"Refunded {string.Join(", ", parts)}.";
	}
}