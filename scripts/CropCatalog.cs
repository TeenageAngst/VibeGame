using System.Collections.Generic;

namespace VibeGame;

/// <summary>
/// The seven plantable crops. Enum order is the save-format contract:
/// Corn = 0 and StrangeCorn = 1 must keep their version-1..3 values so
/// old saves decode unchanged (PlotSaveData.Kind). The harvest item IS
/// the seed for that kind (the corn model: harvest corn, plant corn),
/// so one per-kind counter drives both planting and the bag.
/// Starbloom is deliberately NOT here: it stays a gather-node plant.
/// </summary>
public enum CropKind { Corn, StrangeCorn, Wheat, Pumpkin, Tomato, Potato, Sunflower }

public sealed class CropDef
{
	public CropKind Kind { get; init; }
	public string Name { get; init; } = "";
	// Raw stage-crop stem in art/objects/raw; the fitted 256x512 frames
	// live in art/_generated/clean as <stem>-stage1..4.png (fit_sprite.py).
	public string StageStem { get; init; } = "";
	// Only strange corn feeds Influence on harvest (as before the catalog).
	public bool FeedsInfluence { get; init; }
}

public static class CropCatalog
{
	public static readonly List<CropDef> All = new()
	{
		new() { Kind = CropKind.Corn, Name = "Corn", StageStem = "comfy-crop-corn" },
		new() { Kind = CropKind.StrangeCorn, Name = "Strange corn", StageStem = "comfy-crop-strange-corn", FeedsInfluence = true },
		new() { Kind = CropKind.Wheat, Name = "Wheat", StageStem = "comfy-crop-wheat" },
		new() { Kind = CropKind.Pumpkin, Name = "Pumpkin", StageStem = "comfy-crop-pumpkin" },
		new() { Kind = CropKind.Tomato, Name = "Tomato", StageStem = "comfy-crop-tomato" },
		new() { Kind = CropKind.Potato, Name = "Potato", StageStem = "comfy-crop-potato" },
		new() { Kind = CropKind.Sunflower, Name = "Sunflower", StageStem = "comfy-crop-sunflower" },
	};

	public static CropDef Get(CropKind kind) => All[(int)kind];

	public static CropDef Get(int kind) =>
		All[kind >= 0 && kind < All.Count ? kind : 0];
}