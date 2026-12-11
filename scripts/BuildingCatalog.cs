using System;
using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// <summary>
/// The five farm buildings and their static definitions. A building
/// occupies a Width x Depth footprint anchored at its origin cell; the
/// solid mask is row-major (index = dy * Width + dx) and marks which
/// footprint cells also block the player. Open yard cells are part of
/// the footprint but never solid — they reserve the ground only.
/// Task 1 stores the contracts; nothing builds or places these yet.
/// </summary>
public enum BuildingKind { Well, Workshop, Coop, Blacksmith, MiniDatacenter }

public sealed class BuildingDef
{
	public BuildingKind Kind { get; init; }
	public string Name { get; init; } = "";
	public int Width { get; init; }
	public int Depth { get; init; }
	// Row-major, Width*Depth, index = dy*Width+dx.
	public bool[] SolidMask { get; init; } = Array.Empty<bool>();
	public int WoodCost { get; init; }
	public int StoneCost { get; init; }
	public int OreCost { get; init; }
	public string ScenePath { get; init; } = "";
	public string InteractMessage { get; init; } = "";

	public bool IsSolid(int dx, int dy)
	{
		if (dx < 0 || dy < 0 || dx >= Width || dy >= Depth) return false;
		return SolidMask[dy * Width + dx];
	}

	public bool IsSolid(Vector2I origin, Vector2I cell)
	{
		return IsSolid(cell.X - origin.X, cell.Y - origin.Y);
	}

	public IEnumerable<Vector2I> Cells(Vector2I origin)
	{
		for (var dy = 0; dy < Depth; dy++)
			for (var dx = 0; dx < Width; dx++)
				yield return new Vector2I(origin.X + dx, origin.Y + dy);
	}

	public IEnumerable<Vector2I> SolidCells(Vector2I origin)
	{
		for (var dy = 0; dy < Depth; dy++)
			for (var dx = 0; dx < Width; dx++)
				if (SolidMask[dy * Width + dx])
					yield return new Vector2I(origin.X + dx, origin.Y + dy);
	}
}

public static class BuildingCatalog
{
	private static readonly BuildingDef[] Defs =
	{
		new()
		{
			Kind = BuildingKind.Well,
			Name = "Well",
			Width = 1,
			Depth = 1,
			SolidMask = new[] { true },
			WoodCost = 3,
			StoneCost = 2,
			OreCost = 0,
			ScenePath = "res://scenes/buildings/Well.tscn",
			InteractMessage = "You inspect the Well. It is not yet operational."
		},
		new()
		{
			Kind = BuildingKind.Workshop,
			Name = "Workshop",
			Width = 2,
			Depth = 1,
			SolidMask = new[] { true, false },
			WoodCost = 4,
			StoneCost = 3,
			OreCost = 0,
			ScenePath = "res://scenes/buildings/Workshop.tscn",
			InteractMessage = "You inspect the Workshop. It is not yet operational."
		},
		new()
		{
			Kind = BuildingKind.Coop,
			Name = "Coop",
			Width = 2,
			Depth = 2,
			SolidMask = new[] { true, true, true, false },
			WoodCost = 6,
			StoneCost = 3,
			OreCost = 0,
			ScenePath = "res://scenes/buildings/Coop.tscn",
			InteractMessage = "You inspect the Coop. It is not yet operational."
		},
		new()
		{
			Kind = BuildingKind.Blacksmith,
			Name = "Blacksmith",
			Width = 2,
			Depth = 3,
			SolidMask = new[] { true, true, true, true, false, false },
			WoodCost = 8,
			StoneCost = 6,
			OreCost = 2,
			ScenePath = "res://scenes/buildings/Blacksmith.tscn",
			InteractMessage = "You inspect the Blacksmith. It is not yet operational."
		},
		new()
		{
			Kind = BuildingKind.MiniDatacenter,
			Name = "Mini datacenter",
			Width = 1,
			Depth = 4,
			SolidMask = new[] { true, true, true, false },
			WoodCost = 5,
			StoneCost = 8,
			OreCost = 4,
			ScenePath = "res://scenes/buildings/MiniDatacenter.tscn",
			InteractMessage = "You inspect the Mini datacenter. It is not yet operational."
		}
	};

	public static IReadOnlyList<BuildingDef> All { get; } = Defs;

	public static BuildingDef Get(BuildingKind kind)
	{
		foreach (var def in Defs)
			if (def.Kind == kind) return def;
		throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown building kind.");
	}
}
