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
	private const int SellExoticGold = 25;
	private const int BuySeedGold = 5;

	// Critter tuning.
	private const float CritterWanderRadius = 100f;
	private const double CritterRespawnSeconds = 20.0;
	private const float SwingRange = 145f;
	private const double SwingCooldownSeconds = 0.4;
	private const double SwingArcSeconds = 0.25;

	// Reach tuning (fix/feel): every "am I close enough to touch
	// it" check shares one radius, 165px — plots (E), gather nodes
	// (E), fertilising (G) and taming (T). It was 140px, which felt
	// tight: targets that looked in range read as out of range, and
	// the swing (120px) whiffed constantly. Plots are 143px apart,
	// so a 165px radius reaches a neighbouring plot from a plot
	// centre — but NearestPlot() picks the *nearest*, and the plot
	// underfoot is ~0px away, so it always wins; the nearer plot is
	// still predictable, there is just no dead zone between plots
	// any more. Talk range stays its own 150px: E still checks the
	// NPC first, so a villager within 150px wins over a plot, and
	// between 150–165px from a villager the plot/gather wins.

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
	private readonly List<Critter> _critters = new();
	private readonly List<GatherNode> _gatherNodes = new();
	private readonly List<Npc> _npcs = new();
	private readonly List<Sprite2D> _gateSprites = new();
	private double _gateFlashTimer;

	// NPC talk/shop tuning (feat/npcs).
	private const float TalkRange = 150f;
	private const float DialogueCloseRange = 220f;
	private const int ShopStrangeSeedGold = 30;
	private const int ShopCornGold = 10;
	private const int ShopSellWoodGold = 3;
	private const int ShopSellBerriesGold = 2;
	private const int ShopSellStoneGold = 3;
	private const int ShopSellOreGold = 6;

	private Npc? _talkingNpc;
	private bool _shopOpen;
	private bool _craftOpen;

	private int _energy = MaxEnergy;
	private int _corn;
	private int _exoticCorn;
	private int _seeds = 1;
	private int _strangeSeeds;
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
	// seed); Bram wants the first strange corn sold (reward +10g
	// bonus on that sale). No friendship meter, no quest-log UI —
	// offers and completions ride on dialogue, the shop panel, and
	// Flash messages; the done state is how each NPC "remembers".
	private int _mabelQuest;
	private int _pipQuest;
	private int _bramQuest;

	private CharacterBody2D _player = null!;
	private Node2D _ground = null!;
	private Sprite2D _homeSprite = null!;
	private Label _titleLabel = null!;
	private Label _energyLabel = null!;
	private Label _areaLabel = null!;
	private Label _resourcesLabel = null!;
	private Label _helperLabel = null!;
	private Label _influenceLabel = null!;
	private ProgressBar _influenceBar = null!;
	private Label _statusLabel = null!;
	private Label _swingLabel = null!;
	private Label _hintLabel = null!;
	private PanelContainer _dialoguePanel = null!;
	private Label _dialogueName = null!;
	private Label _dialogueText = null!;
	private PanelContainer _shopPanel = null!;
	private Label _shopTitle = null!;
	private Label _shopItems = null!;
	private Label _shopGold = null!;
	private Label _shopMessage = null!;
	// Crafting panel (feat/loop): same modal shape as the shop —
	// labels only, no buttons, so nothing takes input focus.
	private PanelContainer _craftPanel = null!;
	private Label _craftTitle = null!;
	private Label _craftItems = null!;
	private Label _craftGold = null!;
	private Label _craftMessage = null!;
	private string _lastMessage = "";

	private Sprite2D? _thicketTile;
	private Polygon2D? _swingArc;
	private double _swingArcTimer;

	private Texture2D _texDirt = null!;
	private Texture2D _texFarmland = null!;
	private Texture2D _texYoung = null!;
	private Texture2D _texGrown = null!;
	private Texture2D _texYoungDouble = null!;
	private Texture2D _texGrownDouble = null!;
	private Texture2D _texFence = null!;
	private Texture2D _texFenceLow = null!;
	private Texture2D _texFenceLowN = null!;
	private Texture2D _texPlanks = null!;
	private Texture2D _texHay = null!;
	private Texture2D _texHayBales = null!;
	private Texture2D _texSack = null!;
	private Texture2D _texCrate = null!;
	private Texture2D _texLadder = null!;
	private Texture2D _texGateClosed = null!;
	private Texture2D _texGateOpen = null!;

	// Placeholder art (art/pass slice): cleaned AI-generated sprites in
	// art/_generated/clean/. The biome grounds are now real biome
	// floors; the exotic plant is a gatherable; the strange animal is
	// the exotic critter. The villagers got their roles in feat/npcs:
	// Mabel, Bram (trader) and Pip — see BuildNpcs().
	private Texture2D _texGroundForest = null!;
	private Texture2D _texGroundMine = null!;
	private Texture2D _texGroundExotic = null!;
	private Texture2D _texVillager1 = null!;
	private Texture2D _texVillager2 = null!;
	private Texture2D _texVillager3 = null!;
	private Texture2D _texExoticPlant = null!;
	private Texture2D _texAnimalStrange = null!;

	private double _swingCooldown;

	public override void _Ready()
	{
		_player = GetNode<CharacterBody2D>("World/Player");
		_ground = GetNode<Node2D>("World/Ground");
		_homeSprite = GetNode<Sprite2D>("World/Ground/Home");
		_titleLabel = GetNode<Label>("UI/HUD/Panel/VBox/Title");
		_energyLabel = GetNode<Label>("UI/HUD/Panel/VBox/Energy");
		_statusLabel = GetNode<Label>("UI/HUD/Panel/VBox/Status");
		_hintLabel = GetNode<Label>("UI/HUD/Panel/VBox/Hint");
		_hintLabel.Text = "Arrows/WASD move · E talk / plant / harvest / gather · Q sell · B buy seed (5g) · R eat · C craft · F eat · G fertilise · T tame · Space swing · Esc quit";

		BuildDialoguePanel();
		BuildShopPanel();
		BuildCraftPanel();

		// Extra HUD rows, built in code so the scene file stays untouched:
		// an area readout, an Influence label + bar, a resources line,
		// and a swing-cooldown readout.
		var vbox = GetNode<VBoxContainer>("UI/HUD/Panel/VBox");
		_areaLabel = new Label { Name = "Area" };
		_resourcesLabel = new Label { Name = "Resources" };
		_helperLabel = new Label { Name = "Helper" };
		_influenceLabel = new Label { Name = "Influence" };
		_influenceBar = new ProgressBar
		{
			Name = "InfluenceBar",
			MinValue = 0,
			MaxValue = Influence.Max,
			Value = 0,
			ShowPercentage = false,
			CustomMinimumSize = new Vector2(420, 14)
		};
		_swingLabel = new Label { Name = "Swing" };
		vbox.AddChild(_areaLabel);
		vbox.AddChild(_resourcesLabel);
		vbox.AddChild(_helperLabel);
		vbox.AddChild(_influenceLabel);
		vbox.AddChild(_influenceBar);
		vbox.AddChild(_swingLabel);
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
		// Order: Title, Energy, Area, Influence, InfluenceBar,
		// Resources, Helper, Status, Swing, Hint.
		vbox.MoveChild(_areaLabel, 2);
		vbox.MoveChild(_influenceLabel, 3);
		vbox.MoveChild(_influenceBar, 4);
		vbox.MoveChild(_resourcesLabel, 5);
		vbox.MoveChild(_helperLabel, 6);
		vbox.MoveChild(_swingLabel, 8);

		// Off-farm background reads as dark grass, never grey void.
		RenderingServer.SetDefaultClearColor(new Color(0.10f, 0.17f, 0.10f));

		_texDirt = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/dirt_E.png");
		_texFarmland = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/dirtFarmland_E.png");
		_texYoung = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/cornYoung_E.png");
		_texGrown = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/corn_E.png");
		_texYoungDouble = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/cornYoungDouble_E.png");
		_texGrownDouble = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/cornDouble_E.png");
		_texFence = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/fenceHigh_E.png");
		_texFenceLow = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/fenceLow_E.png");
		_texFenceLowN = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/fenceLow_N.png");
		_texPlanks = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/planks_E.png");
		_texHay = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/hay_E.png");
		_texHayBales = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/hayBales_E.png");
		_texSack = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/sack_E.png");
		_texCrate = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/sacksCrate_E.png");
		_texLadder = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/ladderStand_E.png");
		_texGateClosed = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/woodWallGateClosed_E.png");
		_texGateOpen = GD.Load<Texture2D>("res://art/_packs/kenney-isometric-miniature-farm/Isometric/woodWallGateOpen_E.png");

		// art/pass: cleaned generated placeholders (see NOTES.md).
		_texGroundForest = GD.Load<Texture2D>("res://art/_generated/clean/ground-forest.png");
		_texGroundMine = GD.Load<Texture2D>("res://art/_generated/clean/ground-mine.png");
		_texGroundExotic = GD.Load<Texture2D>("res://art/_generated/clean/ground-exotic.png");
		_texVillager1 = GD.Load<Texture2D>("res://art/_generated/clean/villager-1.png");
		_texVillager2 = GD.Load<Texture2D>("res://art/_generated/clean/villager-2.png");
		_texVillager3 = GD.Load<Texture2D>("res://art/_generated/clean/villager-3.png");
		_texExoticPlant = GD.Load<Texture2D>("res://art/_generated/clean/exotic-plant.png");
		_texAnimalStrange = GD.Load<Texture2D>("res://art/_generated/clean/animal-strange.png");

		BuildGround();
		BuildFences();
		BuildGate();
		BuildPlots();
		BuildThicket();
		BuildArtShowcase();
		BuildNpcs();
		BuildCritters();
		BuildGatherNodes();
		BuildDecor();
		BuildSwingArc();
		SyncAllPlots();
		_lastMessage = "Forest lies west, mines north — and something stirs to the south.";
		ApplyInfluenceVisuals();
		UpdateUi();
	}

	public override void _PhysicsProcess(double delta)
	{
		HandleMove();
		HandleGrowth(delta);
		HandleCritters(delta);
		HandleNpcs(delta);
		HandleGatherRespawn(delta);
		if (_swingCooldown > 0) _swingCooldown -= delta;
		if (_gateFlashTimer > 0) _gateFlashTimer -= delta;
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
		if (@event is not InputEventKey key || !key.Pressed || key.Echo) return;

		// Modal order: shop first, then crafting, then dialogue, then
		// the farm. Esc closes the open panel instead of quitting.
		if (key.Keycode == Key.Escape)
		{
			if (_shopOpen) { CloseShop(); return; }
			if (_craftOpen) { CloseCraft(); return; }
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
			if (key.Keycode == Key.Key1) ShopBuy(1);
			else if (key.Keycode == Key.Key2) ShopBuy(2);
			else if (key.Keycode == Key.Key3) ShopBuy(3);
			else if (key.Keycode == Key.S) ShopSell();
			return;
		}

		// The crafting panel is modal the same way: number keys
		// craft, Esc closes, everything farm-related waits.
		if (_craftOpen)
		{
			if (key.Keycode == Key.Key1) CraftRecipe(1);
			else if (key.Keycode == Key.Key2) CraftRecipe(2);
			else if (key.Keycode == Key.Key3) CraftRecipe(3);
			else if (key.Keycode == Key.Key4) CraftRecipe(4);
			else if (key.Keycode == Key.Key5) CraftRecipe(5);
			return;
		}

		// While a dialogue is open, E advances it and everything else
		// farm-related waits (movement still works; walking away
		// closes the chat, see _PhysicsProcess).
		if (_talkingNpc != null)
		{
			if (key.Keycode == Key.E) AdvanceDialogue();
			return;
		}

		// E priority: nearest NPC in talk range first, then the
		// nearest plot, then the nearest gather node. Talk range
		// (150px) is narrower than the touch radius (165px), but
		// the NPC check runs first, so a villager within 150px
		// still wins over a plot; only past 150px does the plot
		// take over.
		if (key.Keycode == Key.E)
		{
			var npc = NearestNpc();
			if (npc != null) TalkTo(npc);
			else if (IsNearPlot()) TryPlantOrHarvest();
			else TryGather();
		}
		if (key.Keycode == Key.R) TryEat();
		if (key.Keycode == Key.Q) TrySell();
		if (key.Keycode == Key.B) TryBuySeed();
		if (key.Keycode == Key.C) OpenCraft();
		if (key.Keycode == Key.F) TryEatMeal();
		if (key.Keycode == Key.G) TryFertilise();
		if (key.Keycode == Key.T) TryTame();
		if (key.Keycode == Key.Space) TrySwing();
	}

	private void HandleMove()
	{
		// The shop and the crafting panel are modal: no movement
		// while either is open.
		if (_shopOpen || _craftOpen)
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
		_player.MoveAndSlide();

		// World bounds: clamp the player inside the walkable union so
		// they can never walk off into the void.
		var attempted = IsoGrid.WorldToGrid(_player.Position);
		var clamped = ClampToWalkable(attempted);
		_player.Position = IsoGrid.GridToWorld(clamped.X, clamped.Y);

		// Pushing on the locked exotic gate: say why, throttled so it
		// does not spam the status line every frame.
		if (!ExoticGateOpen() && _gateFlashTimer <= 0
			&& attempted.Y > 6.5f && attempted.X >= 0.5f && attempted.X <= 2.5f
			&& dir.Y > 0)
		{
			Flash("A strange stillness bars the way south. The farm must change first (Influence 25).");
			_gateFlashTimer = 3.0;
		}
	}

	private void TryEat()
	{
		if (_corn <= 0) { Flash("No corn to eat."); return; }
		_corn--;
		_seeds++; // "using it yields seeds"
		_energy = Mathf.Min(MaxEnergy, _energy + 25);
		Flash("Ate corn (+energy, +1 seed).");
	}

	// fix/feel: the stone mill grinds corn into flour, so ordinary
	// corn sells for +2g. Strange corn is never milled. Shared by
	// the Q sell and the shop's S sell so both paths pay the same.
	private int CornSellPrice() => SellCornGold + (_hasStoneMill ? 2 : 0);

	private void TrySell()
	{
		// Normal corn sells first; exotic corn only sells once the
		// ordinary stock is gone, so you don't sell it by accident.
		if (_corn > 0)
		{
			_corn--;
			var price = CornSellPrice();
			_gold += price;
			Flash($"Sold corn for {price}g.");
		}
		else if (_exoticCorn > 0)
		{
			_exoticCorn--;
			// feat/villagers: Bram's quest pays +10g on the first
			// strange-corn sale after he asks for one.
			var bonus = BramStrangeCornBonus();
			_gold += SellExoticGold + bonus;
			Flash(bonus > 0
				? $"Sold strange corn for {SellExoticGold + bonus}g — Bram's bonus for the first of the season."
				: $"Sold strange corn for {SellExoticGold}g. The buyer does not ask questions.");
		}
		else
		{
			Flash("Nothing to sell.");
		}
	}

	private void TryBuySeed()
	{
		if (_gold < BuySeedGold)
		{
			Flash($"Not enough gold. A seed costs {BuySeedGold}g.");
			return;
		}
		_gold -= BuySeedGold;
		_seeds++;
		Flash("Bought a corn seed.");
	}

	// feat/villagers: Bram's quest — sell him the first strange corn
	// after he asks for one, and he pays +10g over the going rate.
	// Called from both sale paths (Q and the shop's S) so either one
	// completes it; flipping the quest to done here is also how Bram
	// "remembers" the sale afterwards (see ShopItemsText).
	private int BramStrangeCornBonus()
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

	private void Flash(string message) => _lastMessage = message;

}
