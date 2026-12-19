using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// <summary>
/// Isometric farm skeleton — core orchestrator (refactor/split-main).
/// Owns ALL game state (inventory, energy, gold, Influence, tuning
/// constants) plus the frame loop, input dispatch, movement and the
/// economy actions. The systems live in sibling partial-class files
/// (Main.Plots / .Critters / .Npcs / .Shop / .Crafting / .Gathering /
/// .World / .Ui); the pure helpers live in IsoGrid.cs and
/// Influence.cs. Behaviour is unchanged from fork master 65c87d1 —
/// this file was split mechanically, not rewritten.
/// Intentionally simple so the feel can be playtested and iterated on (DDT).
/// </summary>
public partial class Main : Node2D
{
	private const float Speed = 180f;
	private const int MaxEnergy = 100;
	private const int PlantEnergyCost = 5;
	private const int HarvestEnergyCost = 5;
	private const int GatherEnergyCost = 5;
	private const double GrowSeconds = 5.0; // placeholder; tune after playtesting

	// Economy tuning (first slice; tune after playtesting).
	private const int StartGold = 10;
	private const int SellCornGold = 8;
	private const int SellExoticGold = 24;
	private const int BuyCornGold = 10;

	// Critter tuning.
	private const float CritterWanderRadius = 100f;
	private const double CritterRespawnSeconds = 20.0;
	private const float SwingRange = 165f;
	private const double SwingCooldownSeconds = 0.4;
	private const double SwingArcSeconds = 0.25;

	// Reach tuning (fix/feel): every "am I close enough to touch
	// it" check shares one radius, 165px — plots, gather nodes,
	// fertilising and taming. It was 140px, which felt tight:
	// targets that looked in range read as out of range, and the
	// swing (120px) whiffed constantly. Plots are 143px apart, so
	// a 165px radius reaches a neighbouring plot from a plot
	// centre — but targeting scores by distance and facing (see
	// Main.Targeting.cs), so the plot you face and stand near wins,
	// and stickiness stops the pick flickering between two plots.
	// Talk range stays its own 150px: an NPC within 150px is a
	// normal tier-1 candidate, scored alongside plots and nodes.

	// Gather tuning.
	private const double GatherRespawnSeconds = 20.0;

	// Shared touch radius (fix/feel) — see the reach-tuning comment
	// above: plots, gather nodes, fertilising and taming all use it.
	private const float InteractRange = 165f;

	// Crafting tuning (feat/loop). Five recipes, all from resources
	// the player already gathers; crafted in the workbench panel (C).
	// 1: hearty meal — 1 corn + 2 berries, eaten with F for +60 energy
	//    (raw corn is +25). 2: strange fertiliser — 1 strange corn +
	//    1 ore, used with G near a growing plot: ready at once.
	// 3: sturdy hoe — 2 ore + 3 wood, one-time, every harvest +1.
	// 4 (feat/tier2): starlight preserves — 1 strange corn + 2
	//    berries, eaten with F for a FULL energy restore. Locked
	//    until Influence tier 2 (50); F eats preserves before meals.
	// 5 (fix/feel): stone mill — 2 stone + 2 wood, one-time; corn
	//    sells for +2g forever. This is stone's use: before the mill
	//    stone was sell-only (3g), the one gathered resource with no
	//    recipe. The mill is a grindstone, so it pays on corn, not on
	//    strange corn — milling the strange stuff feels wrong.
	private const int MealEnergy = 60;
	private const int HoeBonusYield = 1;

	// Automation tuning (feat/loop): tame a critter with T while
	// carrying a strange corn. One helper at a time; it walks to the
	// nearest ready plot and harvests it, at most once per 10s.
	// Tame reach is InteractRange, like every other touch check.
	private const double HelperHarvestCooldownSeconds = 10.0;
	private const float HelperSpeed = 120f;

	private readonly List<Plot> _plots = new();
	private readonly List<GroundTile> _groundTiles = new();
	private readonly HashSet<Vector2I> _groundCells = new();
	private readonly Dictionary<Vector2I, int> _cellArea = new();
	private readonly HashSet<Vector2I> _pathCells = new();
	// Farm expansion: shared occupancy. A reserved cell cannot be
	// tilled or built on (static decor, plots, every footprint cell of
	// a standing building); a solid cell also blocks the player
	// (building solid cells, village homes). Plots reserve but are
	// never solid. Task 1 stores the contracts only — no call sites yet.
	private readonly HashSet<Vector2I> _reservedCells = new();
	private readonly HashSet<Vector2I> _solidCells = new();
	private bool _buildModeOpen;
	private readonly List<Critter> _critters = new();
	private readonly List<GatherNode> _gatherNodes = new();
	private readonly List<Npc> _npcs = new();
	private readonly List<Sprite2D> _gateSprites = new();
	private double _gateFlashTimer;

	// NPC talk/shop tuning (feat/npcs).
	private const float TalkRange = 150f;
	private const float DialogueCloseRange = 220f;
	private const int ShopStrangeCornGold = 30;
	private const int ShopSellWoodGold = 3;
	private const int ShopSellBerriesGold = 2;
	private const int ShopSellStoneGold = 3;
	private const int ShopSellOreGold = 6;

	private Npc? _talkingNpc;
	private bool _shopOpen;

	private int _energy = MaxEnergy;
	// Per-crop-kind counts (CropCatalog order). The harvest item IS the
	// seed for its kind (the corn model: harvest corn, plant corn), so
	// one counter drives planting, the bag, and every corn/strange-corn
	// consumer (eating, taming, crafting, quests, shop). _corn and
	// _exoticCorn stay as indexed views so those systems are unchanged.
	// Starts with the single starter corn, as before.
	private readonly int[] _cropCounts = { 1, 0, 0, 0, 0, 0, 0 };
	private int _corn { get => _cropCounts[(int)CropKind.Corn]; set => _cropCounts[(int)CropKind.Corn] = value; }
	private int _exoticCorn { get => _cropCounts[(int)CropKind.StrangeCorn]; set => _cropCounts[(int)CropKind.StrangeCorn] = value; }
	// The seed E plants; Z cycles the selection.
	private CropKind _selectedCrop = CropKind.Corn;
	private int _gold = StartGold;
	private int _influence;
	private int _influenceTier;
	private int _wood;
	private int _berries;
	private int _stone;
	private int _ore;
	// Crafting stock (feat/loop): hearty meals and strange fertiliser
	// are consumables; the sturdy hoe is a one-time permanent tool.
	// Starlight preserves (feat/tier2) are consumables too — F eats
	// them before meals, for a full energy restore.
	private int _meals;
	private int _fertiliser;
	private int _preserves;
	private bool _hasSturdyHoe;
	private bool _hasStoneMill; // fix/feel: stone mill, corn sells +2g
	// Quest state (feat/villagers): one simple quest per villager —
	// 0 not offered, 1 offered (active), 2 done. Mabel wants 3 corn
	// (reward 30g — the shop food price, 10g each, so delivering
	// beats selling at 8g); Pip wants 2 berries (reward 1 strange
	// corn); Bram wants the first strange corn sold (reward +10g
	// bonus on that sale). No friendship meter, no quest-log UI —
	// offers and completions ride on dialogue, the shop panel, and
	// Flash messages; the done state is how each NPC "remembers".
	private int _mabelQuest;
	private int _pipQuest;
	private int _bramQuest;

	private CharacterBody2D _player = null!;
	// The player is an animated 8-direction isometric sprite (Grab3D
	// Porcelain Android). _playerFacing indexes Grab3dCharacter.FacingNames
	// clockwise from east: 0 E, 1 SE, 2 S, 3 SW, 4 W, 5 NW, 6 N, 7 NE.
	private AnimatedSprite2D _playerBody = null!;
	private int _playerFacing = 2;
	private Node2D _ground = null!;
	private Sprite2D _homeSprite = null!;
	private Label _titleLabel = null!;
	private Label _energyLabel = null!;
	private Label _areaLabel = null!;
	private Label _influenceLabel = null!;
	private ProgressBar _influenceBar = null!;
	private Label _statusLabel = null!;
	private Label _seedLabel = null!;
	private Label _swingLabel = null!;
	// The fading message feed (one spot, top-right under the status
	// bar) and the tiny bottom-right menu affordance — the only
	// permanent instructional text on screen.
	private VBoxContainer _feedBox = null!;
	private readonly List<FeedEntry> _feedEntries = new();
	private Label _helpAffordance = null!;
	// Subtitle line and bag lines for the shop panel. The crafting
	// and help panels are gone: their content is a tab in the menu.
	private Label _shopSubtitle = null!;
	private Label _shopResources = null!;
	private Label _dialogueHint = null!;
	private PanelContainer _dialoguePanel = null!;
	private Label _dialogueName = null!;
	private Label _dialogueText = null!;
	private PanelContainer _shopPanel = null!;
	private Label _shopTitle = null!;
	private Label _shopItems = null!;
	private Label _shopGold = null!;
	private Label _shopMessage = null!;

	// One entry in the fading message feed: its label plus the
	// seconds left before it fades out (fix/ui-pass).
	private class FeedEntry
	{
		public Label Label = null!;
		public double Ttl;
	}

	private Polygon2D? _swingArc;
	private double _swingArcTimer;

	// Ground art families swap with the Influence tier (owner decision
	// 2026-12-16): tier 0 cute, 1 fantasy, 2 diablo, 3 scifi. One texture
	// bank indexed [family, terrain, variant]; variant 0 is the v1 keeper,
	// 1 the v2 alternation (null where no v2 file exists on disk — 19 of
	// the 20 banked pairs have one; only tilled-rows/scifi lacks it — and
	// pickers fall back to v1). BuildGround seeds each
	// cell with the current-tier texture at its checkerboard parity and
	// ApplyInfluenceVisuals() re-textures every ground cell live on tier
	// change, re-picking the SAME stored parity in the new family so the
	// v1/v2 pattern survives a tier-up. Visual only — no gameplay change.
	// The exotic grove has no family tile (keeps _texGroundExotic at every
	// tier). Tilled plots read the tilled-rows family from this bank too
	// (owner decision 2026-12-19, M1: Main.Plots.cs routes both plot
	// texture sites through GroundTexture). Grass exists on disk (v1 and
	// v2) but no cell maps to it yet, so it stays unbanked.
	private enum GroundTerrain { Farm, Path, Forest, Mine, Tilled, Exotic }

	private static readonly string[] GroundFamilyNames = { "cute", "fantasy", "diablo", "scifi" };
	private static readonly string[] GroundTerrainNames = { "farm", "gravel-path", "forest-floor", "mine-stone", "tilled-rows" };
	private const int GroundVariants = 2; // 0 = v1 keeper, 1 = v2 alternation
	// v2 slots stay null where no v2 file exists; GroundTexture falls back.
	private readonly Texture2D?[,,] _groundFamilyTex =
		new Texture2D?[GroundFamilyNames.Length, GroundTerrainNames.Length, GroundVariants];

	// Every crop kind's four fitted growth stages, [kind][stage] — the
	// comfy ladders in art/_generated/clean (comfy-crop-<stem>-stage1..4,
	// fitted to the 256x512 / feet-at-480 character contract by
	// art/_scripts/fit_sprite.py). Stem per kind comes from CropCatalog.
	private Texture2D[][] _cropStageTex = new Texture2D[CropCatalog.All.Count][];
	// Comfy fence set (owner-approved final rolls, fitted by
	// art/_scripts/fit_fence.py). The rail ships in two pre-mirrored
	// orientations: plain slope -0.5 for the NW/SE tile edges, mirrored
	// slope +0.5 for NE/SW, so a run reads continuous along either axis.
	// The four corner frames are composited from those pieces by
	// art/_scripts/make_corner.py: one apex post plus one beam arm per
	// missing edge, arms landing exactly on the neighbouring rails'
	// posts, so a 2-missing-neighbour cell gets one clean L instead of
	// two crossing rails. Orientations are named by the corner cell's
	// place on the ring (top/right/left/bottom).
	private Texture2D _texFenceRail = null!;
	private Texture2D _texFenceRailMirror = null!;
	private Texture2D _texFenceCornerBottom = null!;
	private Texture2D _texFenceCornerTop = null!;
	private Texture2D _texFenceCornerRight = null!;
	private Texture2D _texFenceCornerLeft = null!;
	private Texture2D _texHayBales = null!;
	private Texture2D _texSack = null!;
	private Texture2D _texLadder = null!;
	private Texture2D _texGateClosed = null!;
	private Texture2D _texGateOpen = null!;

	// Placeholder art (art/pass slice): cleaned AI-generated sprites in
	// art/_generated/clean/. The exotic grove floor has no art-family
	// equivalent and keeps its generated tile at every influence tier; the
	// exotic plant is a gatherable; the strange animal is the exotic
	// critter. The villagers got their roles in feat/npcs: Mabel, Bram
	// (trader) and Pip — see BuildNpcs(). (Forest/mine floors moved to the
	// per-tier family bank above.)
	private Texture2D _texGroundExotic = null!;
	private Texture2D _texVillager1 = null!;
	private Texture2D _texVillager2 = null!;
	private Texture2D _texVillager3 = null!;
	private Texture2D _texExoticPlant = null!;
	private Texture2D _texAnimalStrange = null!;
	// Critters: one side-on idle frame each, cleaned to the same
	// 256x512 / feet-at-480 contract as the villagers.
	// Comfy creature set (rolls in art/creatures/raw, fitted to the
	// 256x512 / feet-at-480 critter contract by art/_scripts/fit_creature.py):
	// four replace the old placeholder critter art, three are new wanderers.
	private Texture2D _texCritterThicket = null!;
	private Texture2D _texCritterMossback = null!;
	private Texture2D _texCritterPebbleback = null!;
	private Texture2D _texCritterStarling = null!;
	private Texture2D _texCritterScarecrow = null!;
	private Texture2D _texCritterBoar = null!;
	private Texture2D _texCritterRotHusk = null!;
	// Comfy objects (rolls in art/objects/raw, fitted by
	// art/_scripts/fit_objects.py): four trees as world decor and four
	// gatherable props replacing the Kenney node sprites. The roof rolls
	// stay study assets (no world target yet).
	private Texture2D _texTreeFarm = null!;
	private Texture2D _texTreeOak = null!;
	private Texture2D _texTreePine = null!;
	private Texture2D _texTreeExotic = null!;
	private Texture2D _texObjectWoodLogs = null!;
	private Texture2D _texObjectStonePile = null!;
	private Texture2D _texObjectOreNode = null!;
	private Texture2D _texObjectBerryBush = null!;

	private double _swingCooldown;

	public override void _Ready()
	{
		// Shot-driver runs (VIBE_MAIN_SHOTS set) stay windowed so the
		// capture never takes over the screen — same convention as
		// MenuDemo's VIBE_MENU_SHOTS gate.
		var shotsMode = OS.GetEnvironment("VIBE_MAIN_SHOTS") != "";
		if (shotsMode) DisplayServer.WindowSetSize(new Vector2I(1280, 720));
		DisplayServer.WindowSetMode(shotsMode
			? DisplayServer.WindowMode.Windowed
			: DisplayServer.WindowMode.Fullscreen);
		_player = GetNode<CharacterBody2D>("World/Player");
		_playerBody = GetNode<AnimatedSprite2D>("World/Player/Body");
		_playerBody.SpriteFrames = Grab3dCharacter.Build("android");
		_playerBody.Play($"idle_{Grab3dCharacter.FacingNames[_playerFacing]}");
		_ground = GetNode<Node2D>("World/Ground");
		_homeSprite = GetNode<Sprite2D>("World/Ground/Home");

		BuildDialoguePanel();
		BuildShopPanel();
		BuildMessageFeed();
		BuildHelpAffordance();
		BuildMenuUi();

		// fix/ui-pass: one consolidated status bar. The scene HUD
		// (a MarginContainer with a VBox of Title / Energy /
		// Status / Hint) is rebuilt in code so the scene file
		// stays untouched. Two rows now: Row A = title, area,
		// Influence (label + bar); Row B = energy, gold + plot
		// counts, swing. Resources / consumables / helper moved
		// into the menu's Bag tab, so the bar stays short and the
		// permanent hint line is just the bottom-right affordance.
		var hud = GetNode<MarginContainer>("UI/HUD");
		hud.SetAnchorsPreset(Control.LayoutPreset.TopWide);
		hud.OffsetLeft = 16;
		hud.OffsetTop = 16;
		hud.OffsetRight = -16;
		hud.OffsetBottom = 118;
		var vbox = GetNode<VBoxContainer>("UI/HUD/Panel/VBox");
		foreach (var child in vbox.GetChildren())
		{
			vbox.RemoveChild(child);
			child.QueueFree();
		}

		var rowA = new HBoxContainer();
		rowA.AddThemeConstantOverride("separation", 16);
		_titleLabel = MakeHudLabel("Sunny Acres", 22, new Color(1f, 0.9f, 0.55f));
		_areaLabel = MakeHudLabel("", 20);
		var spacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_influenceLabel = MakeHudLabel("", 20);
		_influenceBar = new ProgressBar
		{
			Name = "InfluenceBar",
			MinValue = 0,
			MaxValue = Influence.Max,
			Value = 0,
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(180, 18)
		};
		rowA.AddChild(_titleLabel);
		rowA.AddChild(_areaLabel);
		rowA.AddChild(spacer);
		rowA.AddChild(_influenceLabel);
		rowA.AddChild(_influenceBar);
		vbox.AddChild(rowA);

		var rowB = new HBoxContainer();
		rowB.AddThemeConstantOverride("separation", 28);
		_energyLabel = MakeHudLabel("", 20);
		_statusLabel = MakeHudLabel("", 20);
		var swingSpacer = new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
		_seedLabel = MakeHudLabel("", 20);
		_swingLabel = MakeHudLabel("", 20);
		rowB.AddChild(_energyLabel);
		rowB.AddChild(_statusLabel);
		rowB.AddChild(swingSpacer);
		rowB.AddChild(_seedLabel);
		var seedSpacer = new Control { CustomMinimumSize = new Vector2(28, 0) };
		rowB.AddChild(seedSpacer);
		rowB.AddChild(_swingLabel);
		vbox.AddChild(rowB);

		// Style the bar so the track reads on the dark panel and the
		// fill reads as Influence (violet, matching the exotic tint).
		var barBg = new StyleBoxFlat
		{
			BgColor = new Color(0.13f, 0.11f, 0.16f),
			BorderColor = new Color(0.62f, 0.56f, 0.72f)
		};
		barBg.SetBorderWidthAll(1);
		barBg.SetCornerRadiusAll(3);
		barBg.SetContentMarginAll(2);
		var barFill = new StyleBoxFlat { BgColor = new Color(0.72f, 0.45f, 0.95f) };
		barFill.SetCornerRadiusAll(3);
		_influenceBar.AddThemeStyleboxOverride("background", barBg);
		_influenceBar.AddThemeStyleboxOverride("fill", barFill);

		// Off-farm background reads as dark grass, never grey void.
		RenderingServer.SetDefaultClearColor(new Color(0.10f, 0.17f, 0.10f));

		// Corn's four growth stages: fitted derivatives of the keyed
		// art/objects/raw rolls (sources untouched), written to the
		// generated-clean folder by art/_scripts/fit_sprite.py.
		for (var k = 0; k < CropCatalog.All.Count; k++)
		{
			_cropStageTex[k] = new Texture2D[4];
			for (var s = 1; s <= 4; s++)
				_cropStageTex[k][s - 1] = GD.Load<Texture2D>(
					$"res://art/_generated/clean/{CropCatalog.Get(k).StageStem}-stage{s}.png");
		}
		// Comfy fence set: fitted derivatives of the keyed raw rolls
		// (sources untouched), written by art/_scripts/fit_fence.py;
		// corners composited from those pieces by art/_scripts/make_corner.py.
		_texFenceRail = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-rail.png");
		_texFenceRailMirror = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-rail-mirrored.png");
		_texFenceCornerBottom = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-corner.png");
		_texFenceCornerTop = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-corner-top.png");
		_texFenceCornerRight = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-corner-right.png");
		_texFenceCornerLeft = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-corner-left.png");
		_texHayBales = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/hayBales_E.png");
		_texSack = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/sack_E.png");
		_texLadder = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/ladderStand_E.png");
		// Comfy gates, pre-mirrored to lay along the corridor (gx) axis.
		_texGateClosed = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-gate-closed.png");
		_texGateOpen = GD.Load<Texture2D>("res://art/_generated/clean/comfy-fence-gate-open.png");

		// Ground art families (owner decision 2026-12-16): one texture per
		// [family, terrain], re-applied per cell on tier change
		// (ApplyInfluenceVisuals). Paths read as gravel, farm/village as
		// farm dirt; forest/mine areas their floors. Exotic keeps the
		// generated tile (no family equivalent).
		for (var f = 0; f < GroundFamilyNames.Length; f++)
			for (var t = 0; t < GroundTerrainNames.Length; t++)
			{
				_groundFamilyTex[f, t, 0] = GD.Load<Texture2D>(
					$"res://art/terrain/views/ground-{GroundTerrainNames[t]}-{GroundFamilyNames[f]}.png");
				// v2 alternation keeper where the file exists. Farm's v2 is
				// named ground-farm-dirt-<family>-v2.png (v1 is ground-farm-
				// <family>.png); every other type matches its v1 name plus
				// -v2. A missing v2 leaves null and pickers fall back to v1.
				var v2File = GroundTerrainNames[t] == "farm"
					? $"ground-farm-dirt-{GroundFamilyNames[f]}-v2.png"
					: $"ground-{GroundTerrainNames[t]}-{GroundFamilyNames[f]}-v2.png";
				var v2Path = $"res://art/terrain/views/{v2File}";
				_groundFamilyTex[f, t, 1] = ResourceLoader.Exists(v2Path)
					? GD.Load<Texture2D>(v2Path)
					: null;
			}
		_texGroundExotic = GD.Load<Texture2D>("res://art/_generated/clean/ground-exotic.png");
		_texVillager1 = GD.Load<Texture2D>("res://art/_generated/clean/villager-1.png");
		_texVillager2 = GD.Load<Texture2D>("res://art/_generated/clean/villager-2.png");
		_texVillager3 = GD.Load<Texture2D>("res://art/_generated/clean/villager-3.png");
		_texExoticPlant = GD.Load<Texture2D>("res://art/_generated/clean/exotic-plant.png");
		_texAnimalStrange = GD.Load<Texture2D>("res://art/_generated/clean/animal-strange.png");

		// The player's sprite is built from the Grab3D 2x sheets in
		// Grab3dCharacter.Build, so an art swap is a slug change.
		_texCritterThicket = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-thicket.png");
		_texCritterMossback = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-mossback.png");
		_texCritterPebbleback = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-pebbleback.png");
		_texCritterStarling = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-starling.png");
		_texCritterScarecrow = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-scarecrow.png");
		_texCritterBoar = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-boar.png");
		_texCritterRotHusk = GD.Load<Texture2D>("res://art/_generated/clean/comfy-critter-rothusk.png");
		_texTreeFarm = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-farm-tree.png");
		_texTreeOak = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-forest-oak.png");
		_texTreePine = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-forest-pine.png");
		_texTreeExotic = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-exotic-tree.png");
		_texObjectWoodLogs = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-wood-logs.png");
		_texObjectStonePile = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-stone-pile.png");
		_texObjectOreNode = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-ore-node.png");
		_texObjectBerryBush = GD.Load<Texture2D>("res://art/_generated/clean/comfy-object-berry-bush.png");

		BuildGround();
		BuildFences();
		BuildGate();
		BuildVillageHomes();
		BuildPlots();
		BuildThicket();
		BuildArtShowcase();
		BuildNpcs();
		BuildCritters();
		BuildGatherNodes();
		BuildDecor();
		BuildTrees();
		BuildSwingArc();
		BuildTargetHighlight();
		BuildBuildModeUi();
		SyncAllPlots();
		Flash("Forest lies west, mines north — and something stirs to the south.");
		ApplyInfluenceVisuals();
		UpdateUi();
		ApplyBootState();
		// One-shot capture driver for shot runs (VIBE_MAIN_SHOTS=1);
		// inert in normal runs. See MainShotDriver.cs.
		if (OS.GetEnvironment("VIBE_MAIN_SHOTS") != "")
		{
			AddChild(new MainShotDriver());
		}
	}

	public override void _PhysicsProcess(double delta)
	{
		// Full-screen menu modes freeze the world explicitly — no
		// GetTree().Paused. Only the feed keeps fading so it is
		// current when the menu closes; swing cooldown and swing arc
		// stay frozen together, so resuming cannot leave one behind.
		if (WorldFrozen)
		{
			if (_targetMarker != null) _targetMarker.Visible = false;
			UpdateMessageFeed(delta);
			return;
		}

		HandleMove(delta);
		// Farm expansion: the build ghost hovers the mouse cell every
		// frame while build mode is open (UpdateBuildGhost no-ops when
		// it is closed). After HandleMove so the ghost reads the player's
		// current cell for the "under the player" placement refusal.
		UpdateBuildGhost();
		HandleGrowth(delta);
		UpdateTarget();
		UpdateHighlight(delta);
		HandleCritters(delta);
		HandleNpcs(delta);
		HandleGatherRespawn(delta);
		if (_swingCooldown > 0) _swingCooldown -= delta;
		if (_gateFlashTimer > 0) _gateFlashTimer -= delta;
		UpdateMessageFeed(delta);
		if (_swingArcTimer > 0)
		{
			_swingArcTimer -= delta;
			if (_swingArcTimer <= 0 && _swingArc != null)
				_swingArc.Visible = false;
		}
		UpdateUi();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		// Farm expansion: build mode owns the mouse. Left click
		// places / demolishes, right click cancels the tool or the
		// mode. Gated on Playing so a full-screen menu (which has
		// its own focus-driven mouse handling) never lets stray
		// clicks place buildings behind it.
		if (@event is InputEventMouseButton buildButton && _buildModeOpen
			&& _uiMode == UiMode.Playing)
		{
			HandleBuildModeMouse(buildButton);
			return;
		}
		if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;
		var code = key.Keycode;

		// Menu modes own every key first (start / pause / tabs /
		// slot picker / confirm). They never fall through to the
		// farm while open.
		if (_uiMode != UiMode.Playing)
		{
			HandleMenuKey(code);
			return;
		}

		// Farm expansion: while build mode is open it owns every key
		// (Esc closes/de-selects, N closes, X picks demolish, 1..5
		// select a catalog entry). The farm keys below — E/R/Q/B/F/
		// G/T/V/Space — must not fire while building.
		if (_buildModeOpen)
		{
			HandleBuildModeKey(code);
			return;
		}

		// Then the in-world panels: shop and dialogue. These do not
		// freeze the world; Esc closes them instead of quitting.
		if (code == Key.Escape)
		{
			if (_shopOpen) { CloseShop(); return; }
			if (_talkingNpc != null) { CloseDialogue(); return; }
			GetTree().Quit();
			return;
		}

		// While the shop is open it owns every key: number keys buy,
		// S sells, Esc closes. Q/B/R/E/Space must not fire their farm
		// actions until the shop is closed (and movement is blocked
		// in HandleMove for the same reason).
		if (_shopOpen)
		{
			if (code == Key.Key1) ShopBuy(1);
			else if (code == Key.Key2) ShopBuy(2);
			else if (code == Key.S) ShopSell();
			return;
		}

		// While a dialogue is open, E advances it and everything else
		// farm-related waits (movement still works; walking away
		// closes the chat, see HandleNpcs).
		if (_talkingNpc != null)
		{
			if (code == Key.E) AdvanceDialogue();
			return;
		}

		// Farm expansion: N opens build mode — only while playing
		// and the world is not frozen. (Every menu mode already
		// returned above, so this point is playing; the guard keeps
		// the rule explicit.) N while build mode is open was handled
		// by HandleBuildModeKey above, so it closes there.
		if (code == Key.N && !WorldFrozen)
		{
			OpenBuildMode();
			return;
		}

		// Menu entry points from the farm.
		if (code == Key.Tab) { OpenTabMenu(_menuTab); return; }
		if (code == Key.M) { OpenPauseMenu(); return; }
		if (code == Key.C) { OpenTabMenu(MenuTab.Craft); return; }
		if (code == Key.H) { OpenTabMenu(MenuTab.Help); return; }
		if (code == Key.V) { ToggleHighlight(); return; }

		// E acts on the highlighted target; Space is an alias. Shift
		// prefers strange corn when planting.
		if (code == Key.E) ActOnTarget();
		if (code == Key.Z) CycleSeed();
		if (code == Key.R) TryEat();
		if (code == Key.Q) TrySell();
		if (code == Key.B) TryBuyCorn();
		if (code == Key.F) TryEatMeal();
		if (code == Key.G) TryFertilise();
		if (code == Key.T) TryTame();
		if (code == Key.Space) ActOnTarget();
	}

	private void HandleMove(double delta)
	{
		// Full-screen menus and the shop block movement; dialogue
		// deliberately does not — walking away is how a chat ends
		// (HandleNpcs closes it past DialogueCloseRange).
		if (WorldFrozen || _shopOpen)
		{
			_player.Velocity = Vector2.Zero;
			return;
		}

		var dir = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
		// WASD fallback in case ui_* actions aren't mapped as expected.
		if (dir == Vector2.Zero)
		{
			var x = (Input.IsPhysicalKeyPressed(Key.D) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.A) ? 1 : 0);
			var y = (Input.IsPhysicalKeyPressed(Key.S) ? 1 : 0) - (Input.IsPhysicalKeyPressed(Key.W) ? 1 : 0);
			dir = new Vector2(x, y);
		}

		_player.Velocity = dir == Vector2.Zero ? Vector2.Zero : dir.Normalized() * Speed;
		if (dir != Vector2.Zero)
		{
			// Closest of the eight sprite facings (0 = east,
			// clockwise) to the movement vector.
			var facing = Mathf.RoundToInt(Mathf.Atan2(dir.Y, dir.X) / (Mathf.Pi / 4f));
			facing = ((facing % 8) + 8) % 8;
			_playerFacing = facing;
			PlayFacingAnimation(true);
		}
		else
		{
			PlayFacingAnimation(false);
		}
		// Capture the position BEFORE MoveAndSlide(): the player is a
		// CharacterBody2D with no world StaticBody2D colliders, so
		// MoveAndSlide integrates the full velocity*dt every frame and
		// the solid-cell restore below must assign back to the
		// pre-move position (capturing after the move would restore
		// the position to itself — a no-op — and the player would
		// tunnel through solid cells).
		var beforeMove = _player.Position;
		_player.MoveAndSlide();

		// World bounds: clamp the player inside the walkable union so
		// they can never walk off into the void.
		var attempted = IsoGrid.WorldToGrid(_player.Position);
		var clamped = ClampToWalkable(attempted);
		var targetCell = new Vector2I(
			Mathf.RoundToInt(clamped.X), Mathf.RoundToInt(clamped.Y));
		if (IsSolidBlockedCell(targetCell))
		{
			_player.Position = beforeMove;
			_player.Velocity = Vector2.Zero;
			return; // stay where we were; do not snap into the building
		}
		_player.Position = IsoGrid.GridToWorld(clamped.X, clamped.Y);

		// Pushing on the locked exotic gate: say why, throttled so it
		// does not spam the status line every frame.
		if (!ExoticGateOpen() && _gateFlashTimer <= 0
			&& attempted.Y > 11.5f && attempted.X >= 0.5f && attempted.X <= 2.5f
			&& dir.Y > 0)
		{
			Flash("A strange stillness bars the way south. The farm must change first (Influence 25).");
			_gateFlashTimer = 3.0;
		}
	}

	private void PlayFacingAnimation(bool moving)
	{
		var name = (moving ? "walk_" : "idle_")
			+ Grab3dCharacter.FacingNames[_playerFacing];
		if (_playerBody.Animation.ToString() != name)
			_playerBody.Play(name);
	}

	private void TryEat()
	{
		if (_corn <= 0) { Flash("No corn to eat."); return; }
		_corn--;
		_energy = Mathf.Min(MaxEnergy, _energy + 25);
		Flash("Ate corn (+25 energy).");
	}

	// fix/feel: the stone mill grinds corn into flour, so ordinary
	// corn sells for +2g. Strange corn is never milled. Shared by
	// the Q sell and the shop's S sell so both paths pay the same.
	private int CornSellPrice() => SellCornGold + (_hasStoneMill ? 2 : 0);

	// Shared "sell one best item" rule for the Q key and the shop's S
	// sell. Priority is normal corn, then strange corn, then — only
	// when includeGathered is set (the shop) — wood, berries, stone,
	// ore. Decrements the item, pays the player, and reports what sold
	// so each caller can keep its own wording.
	private bool TrySellOne(bool includeGathered, out string what, out int price, out bool bramBonus)
	{
		what = "";
		price = 0;
		bramBonus = false;

		if (_corn > 0)
		{
			_corn--;
			what = "corn";
			price = CornSellPrice();
		}
		else if (_exoticCorn > 0)
		{
			_exoticCorn--;
			// feat/villagers: Bram's quest pays +10g on the first
			// strange-corn sale after he asks for one.
			var bonus = ClaimBramStrangeCornBonus();
			what = "strange corn";
			price = SellExoticGold + bonus;
			bramBonus = bonus > 0;
		}
		else if (includeGathered && _wood > 0) { _wood--; what = "wood"; price = ShopSellWoodGold; }
		else if (includeGathered && _berries > 0) { _berries--; what = "berries"; price = ShopSellBerriesGold; }
		else if (includeGathered && _stone > 0) { _stone--; what = "stone"; price = ShopSellStoneGold; }
		else if (includeGathered && _ore > 0) { _ore--; what = "ore"; price = ShopSellOreGold; }
		else
		{
			return false;
		}

		_gold += price;
		return true;
	}

	private void TrySell()
	{
		// Normal corn sells first; exotic corn only sells once the
		// ordinary stock is gone, so you don't sell it by accident.
		// Gatherables are shop-only, so the Q key never sells them.
		if (!TrySellOne(includeGathered: false, out var what, out var price, out var bramBonus))
		{
			Flash("Nothing to sell.");
			return;
		}

		if (what == "corn")
			Flash($"Sold corn for {price}g.");
		else
			Flash(bramBonus
				? $"Sold strange corn for {price}g — Bram's bonus for the first of the season."
				: $"Sold strange corn for {SellExoticGold}g. The buyer does not ask questions.");
	}

	private void TryBuyCorn()
	{
		if (_gold < BuyCornGold)
		{
			Flash($"Not enough gold. Corn costs {BuyCornGold}g.");
			return;
		}
		_gold -= BuyCornGold;
		_corn++;
		Flash("Bought corn.");
	}

	// feat/villagers: Bram's quest — sell him the first strange corn
	// after he asks for one, and he pays +10g over the going rate.
	// This *claims* the bonus: it flips the quest to done and prints,
	// so any positive return means this sale fired it. Both sale paths
	// (Q and the shop's S) call it via TrySellOne, so either one
	// completes it; flipping the quest is also how Bram "remembers"
	// the sale afterwards (see ShopItemsText).
	private int ClaimBramStrangeCornBonus()
	{
		if (_bramQuest != 1) return 0;
		_bramQuest = 2;
		GD.Print("[quest] Bram's quest done: first strange corn sold (+10g bonus).");
		return 10;
	}

	private void AddInfluence(int amount)
	{
		var oldTier = _influenceTier;
		_influence = Mathf.Min(Influence.Max, _influence + amount);
		_influenceTier = Influence.Tier(_influence);
		ApplyInfluenceVisuals();
		if (_influenceTier > oldTier)
		{
			// Reaching tier 1 opens the exotic gate — that is the
			// actionable news, so it wins over the tier flavour line.
			// Reaching tier 2 unlocks the starlight-preserves recipe
			// (feat/tier2) — same treatment: the unlock is the news,
			// the flavour line rides along with it.
			if (_influenceTier == Influence.GateTier)
				Flash("The way south stands open now — the exotic grove awaits.");
			else if (_influenceTier == Influence.PreservesTier)
				Flash($"{Influence.TierMessage(_influenceTier)} New recipe: starlight preserves (craft with C, key 4).");
			else
				Flash(Influence.TierMessage(_influenceTier));
		}
	}

	private bool SpendEnergy(int amount)
	{
		if (_energy < amount)
		{
			Flash("Too tired. Eat something to recover energy.");
			return false;
		}
		_energy -= amount;
		return true;
	}

	// Farm expansion: shared occupancy helpers. Callers reserve a cell
	// to keep it clear of tilling and building; blocking additionally
	// stops the player. Unblocking is the demolition/release path and
	// drops the cell from both sets.
	private void ReserveCell(Vector2I cell) => _reservedCells.Add(cell);

	private void ReleaseCell(Vector2I cell) => _reservedCells.Remove(cell);

	private bool IsCellReserved(Vector2I cell) => _reservedCells.Contains(cell);

	private void BlockCell(Vector2I cell)
	{
		_reservedCells.Add(cell);
		_solidCells.Add(cell);
	}

	private void UnblockCell(Vector2I cell)
	{
		_solidCells.Remove(cell);
		_reservedCells.Remove(cell);
	}

	private bool IsSolidBlockedCell(Vector2I cell) => _solidCells.Contains(cell);

}
