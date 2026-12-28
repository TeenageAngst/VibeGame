using System.Collections.Generic;

namespace VibeGame;

/// <summary>
/// The on-disk save format (3 manual slots). Plain DTO: public settable
/// properties only, no Godot types, positions as floats — serialized
/// with System.Text.Json by Main.Menu.Save.cs. Keep this stable: bump
/// <see cref="CurrentVersion"/> if the shape changes.
/// </summary>
public class SaveData
{
	// Version 4: per-crop-kind counts (Crops) + the seven-kind plot
	// enum. Kind values 0 (corn) and 1 (strange corn) are unchanged
	// from versions 1-3, and Crops falls back to Corn/ExoticCorn when
	// absent, so old saves load as-is.
	// Version 5: recast villagers — quests are TracerQuest/DvaQuest/
	// SombraQuest. Legacy MabelQuest/PipQuest/BramQuest are kept only
	// so v1-4 saves can migrate; v5 writes them as 0.
	public const int CurrentVersion = 5;

	public int Version { get; set; } = CurrentVersion;
	public string SavedAt { get; set; } = "";
	// Summary fields, used by the slot picker without applying the save.
	public string Area { get; set; } = "";

	public int Energy { get; set; }
	public int Gold { get; set; }
	// Version 4: per-kind crop/seed counts in CropCatalog order
	// (Corn, StrangeCorn, Wheat, Pumpkin, Tomato, Potato, Sunflower).
	// Written alongside Corn/ExoticCorn (kept in sync with indices 0/1
	// for the slot-summary and legacy readers); absent on old saves,
	// which migrate through the Corn/ExoticCorn fields below.
	public List<int> Crops { get; set; } = new();
	public int Corn { get; set; }
	public int ExoticCorn { get; set; }
	// Legacy version-1 fields: seeds became corn in version 2. Older
	// saves are migrated by adding these into the corn counters;
	// version-2 saves write 0 here.
	public int Seeds { get; set; }
	public int StrangeSeeds { get; set; }
	public int Wood { get; set; }
	public int Berries { get; set; }
	public int Stone { get; set; }
	public int Ore { get; set; }
	public int Meals { get; set; }
	public int Fertiliser { get; set; }
	public int Preserves { get; set; }

	public bool HasSturdyHoe { get; set; }
	public bool HasStoneMill { get; set; }

	public int Influence { get; set; }
	// Version 5: recast villager quests. Legacy v1-4 fields below are
	// read only when Version < 5 and written as 0 by v5.
	public int MabelQuest { get; set; }
	public int PipQuest { get; set; }
	public int BramQuest { get; set; }
	public int TracerQuest { get; set; }
	public int DvaQuest { get; set; }
	public int SombraQuest { get; set; }

	public float PlayerX { get; set; }
	public float PlayerY { get; set; }

	// Stable order: the same order BuildPlots / BuildCritters /
	// BuildGatherNodes create them in.
	public List<PlotSaveData> Plots { get; set; } = new();
	public List<CritterSaveData> Critters { get; set; } = new();
	public List<GatherSaveData> GatherNodes { get; set; } = new();
	// Version 3: standing farm buildings. Migrated version-2 saves
	// deserialize this as an empty list.
	public List<BuildingSaveData> Buildings { get; set; } = new();
}

public class PlotSaveData
{
	public int State { get; set; }
	// CropCatalog order; 0 = corn and 1 = strange corn keep their
	// version-1..3 values, so old plot entries decode unchanged.
	public int Kind { get; set; }
	public double Timer { get; set; }
	// Version 3: the plot's grid position. Version-2 saves have no
	// value here; the version-3 migration assigns the starter
	// positions, so a missing value is not a valid position by itself.
	public int Gx { get; set; }
	public int Gy { get; set; }
}

public class BuildingSaveData
{
	public int Kind { get; set; }
	public int Gx { get; set; }
	public int Gy { get; set; }
}

public class CritterSaveData
{
	public bool Alive { get; set; } = true;
	public int Hp { get; set; }
	public bool Tamed { get; set; }
	// Remaining seconds before a dead critter respawns. -1 marks a
	// legacy save with no timer written; apply grants a full timer.
	public double RespawnTimer { get; set; } = -1;
}

public class GatherSaveData
{
	public bool Available { get; set; } = true;
	public double RespawnTimer { get; set; }
}
