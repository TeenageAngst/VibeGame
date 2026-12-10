using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Villagers: Mabel, Bram (trader) and Pip — wander, talk range,
/// tier-conditional dialogue, and the dialogue panel. Talking to Bram
/// opens the shop (Main.Shop.cs) instead of a dialogue.
public partial class Main : Node2D
{
	// A villager: cleaned placeholder sprite, slow wander in a small
	// home patch of the farm, a few dialogue lines, and (for Bram)
	// a shop. NPCs never leave the farm rect and never cross a plot.
	private class Npc
	{
		public Node2D Node = null!;
		public string Name = "";
		public string Role = "";
		public Vector2 Home;
		public Vector2 Target;
		public double WanderTimer;
		public float Speed = 25f;
		public float WanderRadius = 70f;
		public Rect2I HomeRect;
		public bool IsTrader;
		public int LineIndex;
	}

	// feat/villagers: the three cleaned villager sprites, each with a
	// distinct home patch spread across the farm so they stop reading
	// as one knot — Mabel by the house (grid (-2,-1), the planks
	// house sprite sits near (-1,0)), Bram by his old shop spot
	// east of the plots (5,3), Pip by the grove gate (4,6), two
	// cells east of the gate mouth (1..2,7). Homes are 500+px apart
	// (talk range is 150px, wander ±70px), so standing at one
	// villager can no longer put a neighbour in talk range. Every
	// home patch stays inside the farm rect, clear of the plots
	// (gx <= 2), the corridors, and the fences.
	private void BuildNpcs()
	{
		AddNpc("Mabel", "elder farmer", _texVillager1, -2, -1, false);
		AddNpc("Bram", "shopkeeper", _texVillager2, 5, 3, true);
		AddNpc("Pip", "gardener", _texVillager3, 4, 6, false);
	}

	private void AddNpc(string name, string role, Texture2D texture,
		int homeGx, int homeGy, bool isTrader)
	{
		var home = IsoGrid.GridToWorld(homeGx, homeGy);
		var node = new Node2D { Name = $"Npc_{name}", Position = home };
		// Villager sprites are 256x512 with feet at y≈480; anchor the
		// feet on the tile, same as the exotic critter sprite.
		var sprite = new Sprite2D
		{
			Texture = texture,
			Centered = false,
			Offset = new Vector2(-128, -480)
		};
		node.AddChild(sprite);
		// Floating name tag above the head.
		var nameLabel = new Label
		{
			Text = name,
			Position = new Vector2(-60, -545),
			Size = new Vector2(120, 30),
			HorizontalAlignment = HorizontalAlignment.Center
		};
		nameLabel.AddThemeFontSizeOverride("font_size", 20);
		nameLabel.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.7f));
		nameLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
		nameLabel.AddThemeConstantOverride("outline_size", 6);
		node.AddChild(nameLabel);
		GetNode<Node2D>("World").AddChild(node);
		_npcs.Add(new Npc
		{
			Node = node,
			Name = name,
			Role = role,
			Home = home,
			Target = home,
			HomeRect = new Rect2I(homeGx - 1, homeGy - 1, 3, 3),
			IsTrader = isTrader
		});
	}

	// Dialogue panel (bottom-left) and shop panel (centred), built in
	// code like the rest of the HUD so the scene file stays untouched.
	// Both are labels-only — no buttons, so nothing ever takes input
	// focus away from _UnhandledInput.
	private void BuildDialoguePanel()
	{
		_dialoguePanel = new PanelContainer
		{
			Name = "DialoguePanel",
			Visible = false
		};
		// fix/ui-pass: dialogue is a distinct bottom-centre panel
		// now — same width and header style as shop / craft, but
		// docked low so it reads as a conversation, not a third
		// centred modal. Larger type, plus an in-panel key hint
		// (the old hint line used to carry this).
		_dialoguePanel.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
		_dialoguePanel.OffsetLeft = -360;
		_dialoguePanel.OffsetTop = -190;
		_dialoguePanel.OffsetRight = 360;
		_dialoguePanel.OffsetBottom = -16;
		_dialoguePanel.AddThemeStyleboxOverride("panel", PanelStyle());
		var vbox = new VBoxContainer();
		_dialogueName = new Label { Name = "DialogueName" };
		_dialogueName.AddThemeFontSizeOverride("font_size", 22);
		_dialogueName.AddThemeColorOverride("font_color", new Color(1f, 0.9f, 0.55f));
		_dialogueText = new Label
		{
			Name = "DialogueText",
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
			CustomMinimumSize = new Vector2(660, 0)
		};
		_dialogueText.AddThemeFontSizeOverride("font_size", 20);
		_dialogueHint = new Label { Name = "DialogueHint" };
		_dialogueHint.Text = "E — next line  ·  Esc — close";
		_dialogueHint.AddThemeFontSizeOverride("font_size", 16);
		_dialogueHint.AddThemeColorOverride("font_color", new Color(0.75f, 0.75f, 0.75f));
		vbox.AddChild(_dialogueName);
		vbox.AddChild(_dialogueText);
		vbox.AddChild(_dialogueHint);
		_dialoguePanel.AddChild(vbox);
		GetNode<CanvasLayer>("UI").AddChild(_dialoguePanel);
	}

	private void HandleNpcs(double delta)
	{
		foreach (var npc in _npcs)
		{
			// Slow wander, same shape as the critters, but the target
			// is clamped into the NPC's home patch (itself inside the
			// farm rect), so an NPC can never reach a fence, a plot
			// or a corridor.
			npc.WanderTimer -= delta;
			var toTarget = npc.Target - npc.Node.Position;
			if (toTarget.Length() < 8f || npc.WanderTimer <= 0)
			{
				var pick = npc.Home + new Vector2(
					(float)GD.RandRange(-npc.WanderRadius, npc.WanderRadius),
					(float)GD.RandRange(-npc.WanderRadius, npc.WanderRadius));
				npc.Target = ClampNpcPosition(pick, npc.HomeRect);
				npc.WanderTimer = GD.RandRange(2.0, 4.0);
			}
			else
			{
				npc.Node.Position = ClampNpcPosition(
					npc.Node.Position + toTarget.Normalized() * npc.Speed * (float)delta,
					npc.HomeRect);
			}
		}

		// Walking away from a chat ends it. Never while Bram's shop
		// is open: the shop rides on the same dialogue coupling, and
		// CloseShop is the one thing that tears it down.
		if (_talkingNpc != null
			&& !_shopOpen
			&& _player.GlobalPosition.DistanceTo(_talkingNpc.Node.GlobalPosition) > DialogueCloseRange)
			CloseDialogue();
	}

	// Clamp a world position into the farm rect and the NPC's home
	// patch, in grid space (same continuous bounds as IsoGrid.ClampToRect).
	private static Vector2 ClampNpcPosition(Vector2 world, Rect2I homeRect)
	{
		var grid = IsoGrid.WorldToGrid(world);
		grid = IsoGrid.ClampToRect(grid, FarmRect);
		grid = IsoGrid.ClampToRect(grid, homeRect);
		return IsoGrid.GridToWorld(grid.X, grid.Y);
	}

	private Npc? NearestNpc()
	{
		Npc? best = null;
		var bestDist = TalkRange;
		foreach (var npc in _npcs)
		{
			var d = _player.GlobalPosition.DistanceTo(npc.Node.GlobalPosition);
			if (d < bestDist)
			{
				bestDist = d;
				best = npc;
			}
		}
		return best;
	}

	private void TalkTo(Npc npc)
	{
		_talkingNpc = npc;
		npc.LineIndex = 0;
		if (npc.IsTrader)
		{
			// Talking to the trader opens the shop, not a dialogue.
			// (Bram's quest offer lives in OpenShop, Main.Shop.cs.)
			OpenShop();
			return;
		}
		// feat/villagers: delivering a quest happens on talk — if
		// the villager asked for something and the player carries
		// it, the handover happens now, before the dialogue shows,
		// so the lines already reflect the completed quest. The
		// first talk is the offer (OfferQuestIfNew), the next talk
		// with the goods is the delivery.
		CompleteQuestIfReady(npc);
		OfferQuestIfNew(npc);
		ShowDialogueLine(npc);
		GD.Print($"[npc] Talked to {npc.Name} ({npc.Role}).");
	}

	// feat/villagers: one-step fetch quests, paid on talk. Mabel
	// takes 3 corn for 30g; Pip takes 2 berries for a strange seed.
	// The reward always beats selling (corn 8g, berries 2g), so a
	// delivery is never a loss — the quest is a reason to talk, not
	// a tax. Bram's quest is a sale, not a handover (see
	// ClaimBramStrangeCornBonus, Main.cs).
	private void CompleteQuestIfReady(Npc npc)
	{
		if (npc.Name == "Mabel" && _mabelQuest == 1 && _corn >= 3)
		{
			_corn -= 3;
			_gold += 30;
			_mabelQuest = 2;
			Flash("Mabel beams: \"Three good corn — the pantry's full, dear.\" +30g.");
			GD.Print("[quest] Mabel's quest done: 3 corn delivered, +30g.");
		}
		else if (npc.Name == "Pip" && _pipQuest == 1 && _berries >= 2)
		{
			_berries -= 2;
			_strangeSeeds++;
			_pipQuest = 2;
			Flash("Pip grins: \"Fine cuttings, these. Here's the strange seed I saved.\" +1 strange seed.");
			GD.Print("[quest] Pip's quest done: 2 berries delivered, +1 strange seed.");
		}
	}

	private void OfferQuestIfNew(Npc npc)
	{
		if (npc.Name == "Mabel" && _mabelQuest == 0)
		{
			_mabelQuest = 1;
			GD.Print("[quest] Mabel's quest offered: bring 3 corn for 30g.");
		}
		else if (npc.Name == "Pip" && _pipQuest == 0)
		{
			_pipQuest = 1;
			GD.Print("[quest] Pip's quest offered: bring 2 berries for a strange seed.");
		}
	}

	private void ShowDialogueLine(Npc npc)
	{
		var lines = DialogueLines(npc);
		_dialogueName.Text = $"{npc.Name} — {npc.Role}";
		_dialogueText.Text = lines[npc.LineIndex];
		_dialoguePanel.Visible = true;
		GD.Print($"[npc] {npc.Name}: {lines[npc.LineIndex]}");
	}

	private void AdvanceDialogue()
	{
		var npc = _talkingNpc;
		if (npc == null) return;
		npc.LineIndex++;
		if (npc.LineIndex >= DialogueLines(npc).Count)
			CloseDialogue();
		else
			ShowDialogueLine(npc);
	}

	private void CloseDialogue()
	{
		_talkingNpc = null;
		_dialoguePanel.Visible = false;
	}

	// Dialogue is computed at talk time so it can react to Influence:
	// Mabel's opener and Pip's third line change once the farm starts
	// changing (tier 1, Influence 25 — the same threshold that opens
	// the exotic grove). feat/villagers: Mabel also gets a tier-2
	// opener (she remembers the farm changing again at 50), and each
	// villager carries a quest line second — the ask while the quest
	// is open, the memory line once it is done.
	private List<string> DialogueLines(Npc npc)
	{
		if (npc.Name == "Mabel")
		{
			var opener = _influenceTier >= 2
				? "Mabel: \"The farm hums different now — deeper, like a held breath. Whatever you're growing, dear, it's listening back.\""
				: _influenceTier >= 1
					? "Mabel: \"The farm hums at dusk now — I feel it in my knees before I hear it. Something's waking, dear. Mind what you feed it.\""
					: "Mabel: \"Sixty years I've tilled this dirt and it never once hummed. Mind what you plant, dear.\"";
			var lines = new List<string>
			{
				opener,
				_mabelQuest == 2
					? "Mabel: \"You brought the corn — the pantry's full, dear. This farm feeds us because you feed it.\""
					: "Mabel: \"The pantry's running low, dear. Bring me 3 corn and I'll pay you 30g for the trouble.\"",
				"Mabel: \"Your corn grows straight and true. Whatever else you grow... keep it fed, and keep it kind.\"",
				"Mabel: \"Bram overcharges for seed, but his coin is honest. Pip knows the grove better than any of us.\""
			};
			return lines;
		}
		if (npc.Name == "Pip")
		{
			var lines = new List<string>
			{
				"Pip: \"The grove to the south? The way only opens when the farm itself changes. Grow something strange — the land will notice.\"",
				"Pip: \"Starblooms fold into strange seeds if you gather them gentle. Plant those, and the farm starts to hum.\""
			};
			if (_influenceTier >= Influence.GateTier)
				lines.Add("Pip: \"See? The gate stands open. Mind the starling — it bites, and it drops a strange seed when it falls.\"");
			if (_influenceTier >= Influence.PreservesTier)
				lines.Add("Pip: \"The strange corn keeps now — mash it with berries and it glows like bottled dusk. Eat it when you're dead on your feet.\"");
			lines.Add("Pip: \"Water the strange corn twice and talk to it once. Or is it the other way round? I forget.\"");
			// feat/villagers: quest line second, right after the
			// opener — the ask while open, the memory once done.
			lines.Insert(1, _pipQuest == 2
				? "Pip: \"Those berries made fine cuttings, thanks. The grove remembers kindness, and so do I.\""
				: "Pip: \"I'm short on berries for my cuttings — bring me 2 and I'll trade you a strange seed I saved.\"");
			return lines;
		}
		return new List<string> { $"{npc.Name}: \"...\"" };
	}
}
