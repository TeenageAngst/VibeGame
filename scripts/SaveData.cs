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
	public const int CurrentVersion = 3;

	public int Version { get; set; } = CurrentVersion;
	public string SavedAt { get; set; } = "";
	// Summary fields, used by the slot picker without applying the save.
	public string Area { get; set; } = "";

	public int Energy { get; set; }
	public int Gold { get; set; }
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
	public int MabelQuest { get; set; }
	public int PipQuest { get; set; }
	public int BramQuest { get; set; }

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
