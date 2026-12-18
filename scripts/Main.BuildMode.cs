using System.Collections.Generic;
using Godot;

namespace VibeGame;

// Farm-expansion build mode (task 6): the bottom-left palette, the
// mouse-driven placement ghost, and the demolish tool. Wired into input
// dispatch by task 9: Main.cs routes mouse buttons to HandleBuildModeMouse
// and keys to HandleBuildModeKey while _buildModeOpen, and calls
// UpdateBuildGhost from _PhysicsProcess. Only the building-core APIs from
// Main.Buildings.cs are consumed here.
public partial class Main : Node2D
{
	private PanelContainer? _buildPalette;
	private readonly Dictionary<BuildingKind, Button> _buildButtons = new();
	private Label? _buildStatus;
	private Node2D? _buildGhost;
	private Polygon2D? _demolishOutline;
	private BuildingKind? _buildSelection;
	private bool _demolishMode;
	// Kinds whose scene was reported missing, so PushError fires once.
	private readonly HashSet<BuildingKind> _missingSceneReported = new();

	// Step 1: the palette. One button per catalog entry, a Demolish
	// button, and a status label. Hidden until OpenBuildMode. Built
	// once; later calls are no-ops.
	private void BuildBuildModeUi()
	{
		if (_buildPalette != null) return;
		_buildPalette = new PanelContainer { Name = "BuildPalette", Visible = false };
		_buildPalette.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
		_buildPalette.OffsetLeft = 16;
		_buildPalette.OffsetTop = -280;
		_buildPalette.OffsetRight = 360;
		_buildPalette.OffsetBottom = -16;
		_buildPalette.AddThemeStyleboxOverride("panel", PanelStyle());
		var vbox = new VBoxContainer();
		foreach (var def in BuildingCatalog.All)
		{
			var button = new Button { Name = "Build" + def.Kind, Text = BuildButtonLabel(def) };
			var kind = def.Kind;
			button.Pressed += () => SelectBuild(kind);
			vbox.AddChild(button);
			_buildButtons[kind] = button;
			if (!ResourceLoader.Exists(def.ScenePath) && _missingSceneReported.Add(kind))
				GD.PushError($"Build mode: missing building scene for {def.Name}: {def.ScenePath}");
		}
		var demolish = new Button { Name = "Demolish", Text = "Demolish  (X)" };
		demolish.Pressed += SelectDemolish;
		vbox.AddChild(demolish);
		_buildStatus = MakeHudLabel("", 16);
		_buildStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		vbox.AddChild(_buildStatus);
		_buildPalette.AddChild(vbox);
		GetNode<CanvasLayer>("UI").AddChild(_buildPalette);
		// The demolish hover outline lives in the world, under the
		// buildings, so it sits on the ground plane.
		_demolishOutline = new Polygon2D
		{
			Name = "DemolishOutline",
			Visible = false,
			Color = new Color(1f, 0.3f, 0.3f, 0.35f),
			ZIndex = 80
		};
		GetNode<Node2D>("World").AddChild(_demolishOutline);
	}

	// "{Name}  {W}×{D}  {wood}w {stone}s {ore}o" — zero-cost parts skipped.
	private static string BuildButtonLabel(BuildingDef def)
	{
		var costs = new List<string>();
		if (def.WoodCost > 0) costs.Add($"{def.WoodCost}w");
		if (def.StoneCost > 0) costs.Add($"{def.StoneCost}s");
		if (def.OreCost > 0) costs.Add($"{def.OreCost}o");
		var cost = costs.Count > 0 ? "  " + string.Join(" ", costs) : "";
		return $"{def.Name}  {def.Width}×{def.Depth}{cost}";
	}

	// Costs are static per definition, but the brief asks for a refresh
	// after every place/remove, so the labels are rewritten each time
	// (and unaffordable buttons grey out as materials change).
	private void RefreshBuildButtons()
	{
		foreach (var (kind, button) in _buildButtons)
		{
			var def = BuildingCatalog.Get(kind);
			button.Text = BuildButtonLabel(def);
			button.Disabled = !ResourceLoader.Exists(def.ScenePath)
				|| _wood < def.WoodCost || _stone < def.StoneCost || _ore < def.OreCost;
		}
	}

	private void OpenBuildMode()
	{
		BuildBuildModeUi();
		_buildModeOpen = true;
		_buildPalette!.Visible = true;
		SetBuildStatus("");
		RefreshBuildButtons();
		UpdateUi();
	}

	private void CloseBuildMode()
	{
		ClearBuildTool();
		_buildModeOpen = false;
		if (_buildPalette != null) _buildPalette.Visible = false;
	}

	private void SelectBuild(BuildingKind kind)
	{
		var def = BuildingCatalog.Get(kind);
		if (!ResourceLoader.Exists(def.ScenePath))
		{
			if (_missingSceneReported.Add(kind))
				GD.PushError($"Build mode: missing building scene for {def.Name}: {def.ScenePath}");
			SetBuildStatus($"{def.Name} is unavailable — its scene is missing.");
			return;
		}
		ClearBuildTool();
		_buildSelection = kind;
		var ghost = GD.Load<PackedScene>(def.ScenePath).Instantiate<Node2D>();
		ghost.Name = "BuildGhost";
		ghost.Position = IsoGrid.GridToWorld(0, 0);
		ghost.ZIndex = 80;
		SetGhostTint(ghost, new Color(1f, 1f, 1f, 0.6f));
		GetNode<Node2D>("World").AddChild(ghost);
		_buildGhost = ghost;
		SetBuildStatus($"Placing the {def.Name} — left click to build, right click or Esc to cancel.");
	}

	private void SelectDemolish()
	{
		FreeBuildGhost();
		_buildSelection = null;
		_demolishMode = true;
		SetBuildStatus("Demolish mode — left click a building to remove it for a half refund; right click or Esc to cancel.");
	}

	// Drop the current build/demolish tool without leaving build mode.
	private void ClearBuildTool()
	{
		FreeBuildGhost();
		_buildSelection = null;
		_demolishMode = false;
		if (_demolishOutline != null) _demolishOutline.Visible = false;
		SetBuildStatus("");
	}

	private void FreeBuildGhost()
	{
		if (_buildGhost == null) return;
		_buildGhost.QueueFree();
		_buildGhost = null;
	}

	private void SetBuildStatus(string text)
	{
		if (_buildStatus != null) _buildStatus.Text = text;
	}

	// Step 2: the ghost. Runs every frame while a build kind is
	// selected: snap to the hovered cell, tint green when the whole
	// footprint validates, red with the refusal reason otherwise. Also
	// drives the demolish hover outline (the brief only specifies the
	// build ghost here; the outline needs the same per-frame hover).
	private void UpdateBuildGhost()
	{
		if (!_buildModeOpen) return;
		if (_demolishMode)
		{
			UpdateDemolishOutline();
			return;
		}
		if (_buildSelection == null || _buildGhost == null) return;
		// Ignore the ghost while the mouse is over the palette, so it
		// does not chase the cursor across the UI.
		if (_buildPalette != null && _buildPalette.GetGlobalRect().HasPoint(GetGlobalMousePosition()))
			return;
		var grid = IsoGrid.WorldToGrid(GetGlobalMousePosition());
		var cell = new Vector2I(Mathf.RoundToInt(grid.X), Mathf.RoundToInt(grid.Y));
		_buildGhost.Position = IsoGrid.GridToWorld(cell.X, cell.Y);
		var def = BuildingCatalog.Get(_buildSelection.Value);
		if (CanPlaceBuilding(_buildSelection.Value, cell, out var reason))
		{
			SetGhostTint(_buildGhost, new Color(0.6f, 1f, 0.6f, 0.6f));
			SetBuildStatus($"Place the {def.Name} here ({def.Width}×{def.Depth}). Left click to build.");
		}
		else
		{
			SetGhostTint(_buildGhost, new Color(1f, 0.5f, 0.5f, 0.6f));
			SetBuildStatus(reason);
		}
	}

	// The ghost's scene is a Node2D root with Sprite2D children; modulate
	// and ZIndex do not inherit, so every CanvasItem in the tree is set.
	private static void SetGhostTint(Node2D ghost, Color tint)
	{
		if (ghost is CanvasItem root) root.Modulate = tint;
		foreach (var child in ghost.GetChildren())
			SetGhostTintCanvas(child, tint);
	}

	private static void SetGhostTintCanvas(Node node, Color tint)
	{
		if (node is CanvasItem item) item.Modulate = tint;
		foreach (var child in node.GetChildren())
			SetGhostTintCanvas(child, tint);
	}

	// The hovered building's footprint, outlined in red. The grid->world
	// map is affine, so a Width×Depth footprint's boundary is exactly the
	// parallelogram through the four corner grid points.
	private void UpdateDemolishOutline()
	{
		if (_demolishOutline == null) return;
		var cell = HoveredBuildCell();
		var building = cell.HasValue ? BuildingAt(cell.Value) : null;
		if (building == null)
		{
			_demolishOutline.Visible = false;
			return;
		}
		var def = BuildingCatalog.Get(building.Kind);
		var x0 = building.Origin.X - 0.5f;
		var y0 = building.Origin.Y - 0.5f;
		// Drop seats the outline on the visible ground diamond
		// (IsoGrid.TileDiamondDrop), same fix as the plot border.
		var drop = new Vector2(0, IsoGrid.TileDiamondDrop);
		_demolishOutline.Polygon = new Vector2[]
		{
			IsoGrid.GridToWorld(x0, y0) + drop,
			IsoGrid.GridToWorld(x0 + def.Width, y0) + drop,
			IsoGrid.GridToWorld(x0 + def.Width, y0 + def.Depth) + drop,
			IsoGrid.GridToWorld(x0, y0 + def.Depth) + drop
		};
		_demolishOutline.Visible = true;
		SetBuildStatus($"Demolish the {def.Name}? Left click for a half-cost refund.");
	}

	// The grid cell under the mouse, or null when the cursor is over
	// the palette (UI clicks are not world clicks).
	private Vector2I? HoveredBuildCell()
	{
		var mouse = GetGlobalMousePosition();
		if (_buildPalette != null && _buildPalette.GetGlobalRect().HasPoint(mouse))
			return null;
		var grid = IsoGrid.WorldToGrid(mouse);
		return new Vector2I(Mathf.RoundToInt(grid.X), Mathf.RoundToInt(grid.Y));
	}

	// Step 3: mouse handling. Clicks inside the palette are ignored —
	// they belong to the buttons. Left click places (build) or removes
	// (demolish); right click clears the tool, or closes the mode.
	private void HandleBuildModeMouse(InputEventMouseButton button)
	{
		if (!_buildModeOpen || _buildPalette == null) return;
		if (_buildPalette.GetGlobalRect().HasPoint(button.GlobalPosition)) return;
		if (button.ButtonIndex == MouseButton.Left)
		{
			var cell = HoveredBuildCell();
			if (cell == null) return;
			if (_buildSelection.HasValue)
			{
				var kind = _buildSelection.Value;
				var def = BuildingCatalog.Get(kind);
				if (CanPlaceBuilding(kind, cell.Value, out var reason))
				{
					// CanPlace passing does not guarantee placement:
					// SpendMaterials can still refuse (it flashes the exact
					// shortfall in the feed). Honor the return so the status
					// line never claims a build that did not happen.
					if (TryPlaceBuilding(kind, cell.Value))
					{
						RefreshBuildButtons();
						SetBuildStatus($"Built the {def.Name}. Mode stays open — click again to place more.");
					}
					else
					{
						SetBuildStatus("Not enough materials.");
					}
				}
				else
				{
					SetBuildStatus(reason);
				}
			}
			else if (_demolishMode)
			{
				if (TryRemoveBuildingAt(cell.Value, out var refund, out var removed))
				{
					Flash(RefundText(removed!, refund));
					RefreshBuildButtons();
					if (_demolishOutline != null) _demolishOutline.Visible = false;
					SetBuildStatus("Demolished. Mode stays open — click another building.");
				}
				else
				{
					SetBuildStatus("There is no building there.");
				}
			}
		}
		else if (button.ButtonIndex == MouseButton.Right)
		{
			if (_buildSelection.HasValue || _demolishMode)
				ClearBuildTool();
			else
				CloseBuildMode();
		}
	}

	// Step 4: keys. Esc clears the active tool, else closes the mode;
	// N closes; 1..5 select a catalog entry; X picks demolish. (X, not
	// D: D is the WASD-right movement key and the player can move
	// while building — task 9 ruling.)
	private void HandleBuildModeKey(Key key)
	{
		if (key == Key.Escape)
		{
			if (_buildSelection.HasValue || _demolishMode)
				ClearBuildTool();
			else
				CloseBuildMode();
		}
		else if (key == Key.N)
		{
			CloseBuildMode();
		}
		else if (key == Key.X)
		{
			SelectDemolish();
		}
		// Number row 1..5 -> catalog entries. Godot's Key enum names
		// the digit keys Key.Key1..Key.Key9.
		var digit = (int)key - (int)Key.Key1;
		if (digit >= 0 && digit < BuildingCatalog.All.Count && key >= Key.Key1 && key <= Key.Key9)
		{
			SelectBuild(BuildingCatalog.All[digit].Kind);
		}
	}
}