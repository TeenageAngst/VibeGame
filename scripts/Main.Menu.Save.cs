using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Godot;

namespace VibeGame;

/// <summary>
/// Manual save slots: three JSON files under user://saves, the slot
/// picker (save + load modes), overwrite confirmation, and the
/// capture / apply of the full persistent state.
/// </summary>
public partial class Main : Node2D
{
	private const int SlotCount = 3;

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = true
	};

	// Read summaries are cached while the picker is open, so drawing
	// the rows never applies a save and never touches the game state.
	private sealed class SlotInfo
	{
		public bool HasFile;
		public string Summary = "";
	}

	private readonly SlotInfo[] _slots =
	{
		new SlotInfo(), new SlotInfo(), new SlotInfo()
	};

	private bool _slotLoadMode;
	private string _slotMessage = "";
	private string _slotError = "";

	private static string SlotPath(int slot) => $"user://saves/slot-{slot}.json";

	private static string SlotGlobalPath(int slot) => ProjectSettings.GlobalizePath(SlotPath(slot));

	private void OpenSlotPicker(bool loadMode)
	{
		_slotLoadMode = loadMode;
		_menuReturnMode = _uiMode;
		_slotMessage = "";
		_slotError = "";
		_uiMode = UiMode.SlotPicker;
		_menuIndex = 0;
		RefreshSlotSummaries();
		RefreshMenu();
	}

	private void BackOutOfSlotPicker()
	{
		_slotMessage = "";
		_slotError = "";
		_uiMode = _menuReturnMode;
		_menuIndex = 0;
		RefreshMenu();
	}

	private void HandleSlot(int index)
	{
		var slot = index + 1;
		if (_slotLoadMode)
		{
			LoadSlot(slot);
			return;
		}

		if (_slots[index].HasFile)
		{
			_confirmOverwrite = true;
			_pendingSlot = slot;
			_confirmReturnMode = UiMode.SlotPicker;
			_uiMode = UiMode.ConfirmNewGame;
			_menuIndex = 1; // default to No — destructive
			RefreshMenu();
			return;
		}

		if (SaveToSlot(slot))
		{
			_slotMessage = $"Saved to slot {slot}.";
			_slotError = "";
		}
		else
		{
			_slotError = $"Could not write slot {slot}.";
		}
		RefreshSlotSummaries();
		RefreshMenu();
	}

	private void LoadSlot(int slot)
	{
		var info = _slots[slot - 1];
		if (!info.HasFile)
		{
			_slotMessage = "";
			_slotError = $"Slot {slot} is empty.";
			RefreshMenu();
			return;
		}

		var save = ReadSlot(slot);
		if (save == null)
		{
			_slotMessage = "";
			_slotError = $"Slot {slot} could not be read.";
			RefreshMenu();
			return;
		}

		_slotError = "";
		_pendingLoad = save;
		_pendingNewGame = false;
		_bootError = "";
		GD.Print($"[save] Loading slot {slot}.");
		GetTree().ReloadCurrentScene();
	}

	// ConfirmNewGame is shared by "start over" and "overwrite this slot".
	private void HandleConfirmYes()
	{
		if (_confirmOverwrite)
		{
			var slot = _pendingSlot;
			_confirmOverwrite = false;
			_pendingSlot = -1;
			if (SaveToSlot(slot))
			{
				_slotMessage = $"Saved to slot {slot}.";
				_slotError = "";
			}
			else
			{
				_slotError = $"Could not write slot {slot}.";
			}
			_uiMode = UiMode.SlotPicker;
			RefreshSlotSummaries();
			RefreshMenu();
			return;
		}
		StartNewGame();
	}

	private void CancelConfirm()
	{
		var returnMode = _confirmReturnMode;
		_confirmOverwrite = false;
		_pendingSlot = -1;
		_uiMode = returnMode;
		_menuIndex = 0;
		RefreshMenu();
	}

	private bool HasAnySave()
	{
		for (var slot = 1; slot <= SlotCount; slot++)
		{
			if (ReadSlot(slot, logErrors: false) != null) return true;
		}
		return false;
	}

	private void RefreshSlotSummaries()
	{
		for (var i = 0; i < SlotCount; i++)
			_slots[i] = ReadSlotInfo(i + 1);
	}

	private SlotInfo ReadSlotInfo(int slot)
	{
		var info = new SlotInfo();
		try
		{
			if (!File.Exists(SlotGlobalPath(slot)))
			{
				info.Summary = "Empty";
				return info;
			}
			info.HasFile = true;
			var save = ReadSlot(slot);
			if (save == null)
			{
				info.Summary = "(unreadable save)";
				return info;
			}
			info.Summary = $"{save.Area} · {save.Gold}g · Influence {save.Influence} · {FormatTimestamp(save.SavedAt)}";
		}
		catch (Exception e)
		{
			GD.PrintErr($"[save] Could not read slot {slot}: {e.Message}");
			info.Summary = "(unreadable save)";
		}
		return info;
	}

	private static string FormatTimestamp(string iso)
	{
		if (DateTime.TryParse(iso, CultureInfo.InvariantCulture,
			DateTimeStyles.RoundtripKind, out var time))
			return time.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
		return "unknown time";
	}

	private bool SaveToSlot(int slot)
	{
		try
		{
			var path = SlotGlobalPath(slot);
			var dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir))
				Directory.CreateDirectory(dir);
			var json = JsonSerializer.Serialize(CaptureSave(), JsonOptions);
			File.WriteAllText(path, json);
			GD.Print($"[save] Saved slot {slot}.");
			return true;
		}
		catch (Exception e)
		{
			GD.PrintErr($"[save] Failed to write slot {slot}: {e.Message}");
			return false;
		}
	}

	private SaveData? ReadSlot(int slot, bool logErrors = true)
	{
		try
		{
			var path = SlotGlobalPath(slot);
			if (!File.Exists(path)) return null;
			var json = File.ReadAllText(path);
			var save = JsonSerializer.Deserialize<SaveData>(json, JsonOptions);
			if (save == null || save.Version > SaveData.CurrentVersion) return null;
			return save;
		}
		catch (Exception e)
		{
			if (logErrors)
				GD.PrintErr($"[save] Failed to read slot {slot}: {e.Message}");
			return null;
		}
	}

	// Capture every persistent field. Transient state (feed, swing,
	// wander targets, gate flash, NPC positions) is intentionally not
	// written; a dead critter's remaining respawn time is now saved.
	private SaveData CaptureSave()
	{
		var save = new SaveData
		{
			Version = SaveData.CurrentVersion,
			SavedAt = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
			Area = CurrentAreaName(),
			Energy = _energy,
			Gold = _gold,
			Crops = new List<int>(_cropCounts),
			Corn = _corn,
			ExoticCorn = _exoticCorn,
			Wood = _wood,
			Berries = _berries,
			Stone = _stone,
			Ore = _ore,
			Meals = _meals,
			Fertiliser = _fertiliser,
			Preserves = _preserves,
			HasSturdyHoe = _hasSturdyHoe,
			HasStoneMill = _hasStoneMill,
			Influence = _influence,
			TracerQuest = _tracerQuest,
			DvaQuest = _dvaQuest,
			SombraQuest = _sombraQuest,
			PlayerX = _player.Position.X,
			PlayerY = _player.Position.Y
		};

		foreach (var plot in _plots)
		{
			save.Plots.Add(new PlotSaveData
			{
				State = (int)plot.State,
				Kind = (int)plot.Kind,
				Timer = plot.Timer,
				Gx = plot.Grid.X,
				Gy = plot.Grid.Y
			});
		}
		foreach (var critter in _critters)
		{
			save.Critters.Add(new CritterSaveData
			{
				Alive = critter.Alive,
				Hp = critter.Hp,
				Tamed = critter.Tamed,
				RespawnTimer = critter.RespawnTimer
			});
		}
		foreach (var node in _gatherNodes)
		{
			save.GatherNodes.Add(new GatherSaveData
			{
				Available = node.Available,
				RespawnTimer = node.RespawnTimer
			});
		}
		foreach (var building in _buildings)
		{
			save.Buildings.Add(new BuildingSaveData
			{
				Kind = (int)building.Kind,
				Gx = building.Origin.X,
				Gy = building.Origin.Y
			});
		}
		return save;
	}

	// Apply a save to the freshly built world. Everything persistent is
	// restored; every transient bit is reset deliberately (see below).
	private void ApplySave(SaveData save)
	{
		_shopOpen = false;
		_talkingNpc = null;
		_shopPanel.Visible = false;
		_dialoguePanel.Visible = false;

		_energy = Mathf.Clamp(save.Energy, 0, MaxEnergy);
		_gold = Mathf.Max(0, save.Gold);
		// Version 4 saves carry the full per-kind list; older saves
		// only know corn and strange corn (with the version-1 seeds
		// folded in), so the other kinds start at zero.
		if (save.Crops != null && save.Crops.Count >= _cropCounts.Length)
		{
			for (var i = 0; i < _cropCounts.Length; i++)
				_cropCounts[i] = Mathf.Max(0, save.Crops[i]);
		}
		else
		{
			_cropCounts[(int)CropKind.Corn] = Mathf.Max(0, save.Corn)
				+ (save.Version < 2 ? Mathf.Max(0, save.Seeds) : 0);
			_cropCounts[(int)CropKind.StrangeCorn] = Mathf.Max(0, save.ExoticCorn)
				+ (save.Version < 2 ? Mathf.Max(0, save.StrangeSeeds) : 0);
		}
		_selectedCrop = CropKind.Corn;
		_wood = Mathf.Max(0, save.Wood);
		_berries = Mathf.Max(0, save.Berries);
		_stone = Mathf.Max(0, save.Stone);
		_ore = Mathf.Max(0, save.Ore);
		_meals = Mathf.Max(0, save.Meals);
		_fertiliser = Mathf.Max(0, save.Fertiliser);
		_preserves = Mathf.Max(0, save.Preserves);
		_hasSturdyHoe = save.HasSturdyHoe;
		_hasStoneMill = save.HasStoneMill;

		_influence = Mathf.Clamp(save.Influence, 0, Influence.Max);
		_influenceTier = Influence.Tier(_influence);

		if (save.Version < 5)
		{
			_tracerQuest = Mathf.Clamp(save.MabelQuest, 0, 2);
			_dvaQuest = Mathf.Clamp(save.PipQuest, 0, 2);
			_sombraQuest = Mathf.Clamp(save.BramQuest, 0, 2);
		}
		else
		{
			_tracerQuest = Mathf.Clamp(save.TracerQuest, 0, 2);
			_dvaQuest = Mathf.Clamp(save.DvaQuest, 0, 2);
			_sombraQuest = Mathf.Clamp(save.SombraQuest, 0, 2);
		}

		// Shared State/Kind/Timer mapping: the indexed migration loop
		// and the positioned version-3 loop must decode identically.
		// Kind is a CropCatalog index; clamped so a corrupt or future
		// value can never index past the catalog. Old saves only ever
		// wrote 0 (corn) or 1 (strange corn), which map unchanged.
		(PlotState State, CropKind Kind, double Timer) MapPlot(PlotSaveData? saved)
		{
			if (saved == null) return (PlotState.Empty, CropKind.Corn, 0);
			var state = saved.State switch
			{
				1 => PlotState.Growing,
				2 => PlotState.Ready,
				_ => PlotState.Empty
			};
			var kind = (CropKind)Math.Clamp(saved.Kind, 0, CropCatalog.All.Count - 1);
			return (state, kind, Math.Max(0, saved.Timer));
		}

		if (save.Version >= 3)
		{
			// Version 3: plots restore at their saved grid cells;
			// entries outside the farm rect are ignored.
			ClearPlots();
			if (save.Plots != null)
			{
				foreach (var p in save.Plots)
				{
					var cell = new Vector2I(p.Gx, p.Gy);
					if (!FarmRect.HasPoint(cell)) continue;
					var (state, kind, timer) = MapPlot(p);
					RestorePlot(cell, state, kind, timer);
				}
			}
			// Buildings restore BEFORE the player is repositioned below:
			// RestoreBuildings runs full placement validation including
			// the player-position check, so restoring while the player
			// still sits at the scene spawn keeps a saved player standing
			// on a solid footprint cell from refusing (and losing) that
			// building.
			ClearBuildings();
			RestoreBuildings(save.Buildings);
		}
		else
		{
			// Migration (version 2 and 1): the six starter plots from
			// BuildPlots stay in place; saved states apply by index.
			for (var i = 0; i < _plots.Count; i++)
			{
				PlotSaveData? saved = save.Plots != null && i < save.Plots.Count ? save.Plots[i] : null;
				var (state, kind, timer) = MapPlot(saved);
				var plot = _plots[i];
				plot.State = state;
				plot.Kind = kind;
				plot.Timer = timer;
			}
			ClearBuildings(); // old saves carry no buildings
		}
		SyncAllPlots();
		ApplyInfluenceVisuals();

		// Player: clamp back into the walkable union (the gate state
		// may have changed with the Influence restore). This is the final
		// player repositioning: plot and building restoration has run.
		var grid = ClampToWalkable(IsoGrid.WorldToGrid(new Vector2(save.PlayerX, save.PlayerY)));
		_player.Position = IsoGrid.GridToWorld(grid.X, grid.Y);

		var helperKept = false;
		for (var i = 0; i < _critters.Count; i++)
		{
			var critter = _critters[i];
			CritterSaveData? saved = save.Critters != null && i < save.Critters.Count ? save.Critters[i] : null;
			critter.Alive = saved == null || saved.Alive;
			critter.Hp = saved == null ? critter.MaxHp : Mathf.Clamp(saved.Hp, 0, critter.MaxHp);
			critter.Tamed = saved != null && saved.Tamed && critter.Alive;
			// Invariant: at most one tamed helper. First saved one
			// wins; any later tamed entry is cleared and untinted.
			if (critter.Tamed)
			{
				if (helperKept) critter.Tamed = false;
				else helperKept = true;
			}
			if (critter.Alive && critter.Hp <= 0) critter.Hp = critter.MaxHp;
			// Wander targets are transient: back home, idle. A dead
			// critter keeps its saved remaining respawn time.
			critter.Node.Position = critter.Home;
			critter.Node.Visible = critter.Alive;
			critter.Target = critter.Home;
			critter.WanderTimer = 0;
			if (critter.Alive)
			{
				critter.RespawnTimer = 0;
			}
			else
			{
				var remaining = saved?.RespawnTimer ?? -1;
				critter.RespawnTimer = remaining < 0
					? CritterRespawnSeconds
					: Math.Clamp(remaining, 0, CritterRespawnSeconds);
			}
			critter.HarvestCooldown = 0;
			critter.TargetPlot = null;
			if (critter.Visual is CanvasItem visual)
				visual.Modulate = critter.Tamed ? new Color(1f, 0.85f, 0.3f) : Colors.White;
		}

		for (var i = 0; i < _gatherNodes.Count; i++)
		{
			var node = _gatherNodes[i];
			GatherSaveData? saved = save.GatherNodes != null && i < save.GatherNodes.Count ? save.GatherNodes[i] : null;
			node.Available = saved == null || saved.Available;
			node.RespawnTimer = saved == null ? 0 : Math.Max(0, saved.RespawnTimer);
			node.Sprite.Visible = node.Available;
		}

		// NPCs rebuild at their homes (positions are not persisted).
		foreach (var npc in _npcs)
		{
			npc.Node.Position = npc.Home;
			npc.Target = npc.Home;
			npc.WanderTimer = 0;
		}

		// Transient UI/gameplay state resets.
		_playerVelocity = Vector2.Zero;
		_swingCooldown = 0;
		_swingCooldownPulse = 0;
		_swingArcTimer = 0;
		_hitstopTimer = 0;
		_shakeTimer = 0;
		if (_camera != null) _camera.Offset = Vector2.Zero;
		if (_swingArc != null) _swingArc.Visible = false;
		_gateFlashTimer = 0;
		_craftStatus = "";
		ClearFeed();
		UpdateUi();
	}
}
