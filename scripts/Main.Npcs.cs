using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Villagers (recast feat/overwatch-villagers): Tracer (farmer), D.Va
/// (farmhand), Sombra (apothecary, trader), Mercy (healer) and
/// Widowmaker (seamstress) — wander, talk range, tier-conditional
/// dialogue, and the dialogue panel. Talking to Sombra opens the shop
/// (Main.Shop.cs) instead of a dialogue.
public partial class Main : Node2D
{
	// A villager: cleaned sprite set (one idle frame plus an optional
	// 4-frame walk strip), slow wander in a small home patch of the
	// village, a few dialogue lines, and (for Sombra) a shop. NPCs never
	// leave the village rect and never cross a plot.
	private class Npc
	{
		public Node2D Node = null!;
		public string Name = "";
		public string Role = "";
		public Sprite2D Sprite = null!;
		public Texture2D IdleTexture = null!;
		public Texture2D? WalkTexture;
		public double WalkClock;
		public bool FacingLeft;
		public Vector2 Home;
		public Vector2 Target;
		public double WanderTimer;
		public float Speed = 25f;
		public float WanderRadius = 70f;
		public Rect2I HomeRect;
		public bool IsTrader;
		public int LineIndex;
	}

	// Slugs in sheet/loop order: one idle frame per slug, plus a 4-frame
	// walk strip for every slug that passed the art review. A fallback
	// slug (Task 2 of the recast) has no walk file, so WalkTexture stays
	// null and it keeps the static anchor fit (idle only, facing right).
	private static readonly string[] VillagerSlugs = { "tracer", "dva", "sombra", "mercy", "widowmaker" };
	private const double WalkAnimFps = 8.0;

	// feat/overwatch-villagers: the five recast villagers, each with a
	// distinct home patch in the village west of the forest — Tracer by
	// (-29,3), D.Va by (-29,8), Sombra (apothecary, trader) by (-25,3),
	// Mercy by (-25,6) and Widowmaker by (-26,8). Homes are at least
	// 389px apart (worst case after ±70px wander ≈ 249px), so standing
	// at one villager never puts a neighbour in talk range (150px). Each
	// HomeRect stays inside VillageRect and clear of the three 2x2 home
	// footprints (a home covers two cells; the patch is three).
	private void BuildNpcs()
	{
		AddNpc("Tracer", "farmer", "tracer", -29, 3, false);
		AddNpc("D.Va", "farmhand", "dva", -29, 8, false);
		AddNpc("Sombra", "apothecary", "sombra", -25, 3, true);
		AddNpc("Mercy", "healer", "mercy", -25, 6, false);
		AddNpc("Widowmaker", "seamstress", "widowmaker", -26, 8, false);
	}

	// Lookup keys are the sprite slug (same key as _texVillagerIdle /
	// _texVillagerWalk); the node name uses the slug too, because a '.'
	// (D.Va) is illegal in a Godot node name.
	private void AddNpc(string name, string role, string slug,
		int homeGx, int homeGy, bool isTrader)
	{
		var idle = _texVillagerIdle[slug];
		var walk = _texVillagerWalk.TryGetValue(slug, out var w) ? w : null;
		var home = IsoGrid.GridToWorld(homeGx, homeGy);
		var node = new Node2D { Name = $"Npc_{slug}", Position = home };
		// Villager sprites are 256x512 with feet at y≈480; FootOffset
		// lands those feet on the visible diamond center, the same line
		// as crops, critters and the target ring.
		var sprite = new Sprite2D
		{
			Texture = idle,
			Centered = false,
			Offset = IsoGrid.FootOffset()
		};
		node.AddChild(sprite);
		// Floating name tag right above the head. Villager sprites are 256x512
		// with head top at y=250; FootOffset (-128, -422) puts head top at
		// node-local y=-172, so y=-210 seats the 30px label cleanly above the hat.
		var nameLabel = new Label
		{
			Text = name,
			Position = new Vector2(-60, -210),
			Size = new Vector2(120, 30),
			HorizontalAlignment = HorizontalAlignment.Center,
			ZIndex = 80,
			ZAsRelative = false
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
			Sprite = sprite,
			IdleTexture = idle,
			WalkTexture = walk,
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
			var moving = false;
			// Slow wander, same shape as the critters, but the target
			// is clamped into the NPC's home patch (itself inside the
			// village rect), so an NPC can never reach a fence or a
			// village home.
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
				moving = true;
				npc.FacingLeft = toTarget.X < 0;
				// Walk strip: 4 frames at WalkAnimFps, indexed off a clock
				// that only advances while walking (so the cycle resumes
				// where it left off instead of snapping to frame 0 on
				// every step). Texture/Hframes/Frame always switch together.
				if (npc.WalkTexture != null)
				{
					npc.WalkClock += delta;
					npc.Sprite.Texture = npc.WalkTexture;
					npc.Sprite.Hframes = 4;
					npc.Sprite.Frame = (int)(npc.WalkClock * WalkAnimFps) % 4;
				}
			}
			// Stopped: back to the single-frame idle so the 256x512 idle
			// is never sliced 4 ways (restores Hframes = 1, Frame = 0).
			// A fallback NPC (no walk strip) never left its idle.
			if (!moving && npc.WalkTexture != null)
			{
				npc.Sprite.Texture = npc.IdleTexture;
				npc.Sprite.Hframes = 1;
				npc.Sprite.Frame = 0;
			}
			// Walk strips face right; mirror for leftward travel. Fallback
			// NPCs stay unflipped (idle only, facing right).
			if (npc.WalkTexture != null)
				npc.Sprite.FlipH = npc.FacingLeft;
		}

		// Walking away from a chat ends it. Never while Sombra's shop
		// is open: the shop rides on the same dialogue coupling, and
		// CloseShop is the one thing that tears it down.
		if (_talkingNpc != null
			&& !_shopOpen
			&& _player.GlobalPosition.DistanceTo(_talkingNpc.Node.GlobalPosition) > DialogueCloseRange)
			CloseDialogue();
	}

	// Clamp a world position into the village rect and the NPC's home
	// patch, in grid space (same continuous bounds as IsoGrid.ClampToRect).
	private static Vector2 ClampNpcPosition(Vector2 world, Rect2I homeRect)
	{
		var grid = IsoGrid.WorldToGrid(world);
		grid = IsoGrid.ClampToRect(grid, homeRect);
		grid = ClampToRoom(grid, VillageRect);
		return IsoGrid.GridToWorld(grid.X, grid.Y);
	}

	private void TalkTo(Npc npc)
	{
		_talkingNpc = npc;
		npc.LineIndex = 0;
		if (npc.IsTrader)
		{
			// Talking to the trader opens the shop, not a dialogue.
			// (Sombra's quest offer lives in OpenShop, Main.Shop.cs.)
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

	// feat/villagers: one-step fetch quests, paid on talk. Tracer
	// takes 3 corn for 30g; D.Va takes 2 berries for 1 strange corn.
	// The reward always beats selling (corn 8g, berries 2g), so a
	// delivery is never a loss — the quest is a reason to talk, not
	// a tax. Sombra's quest is the first-strange-corn sale bonus,
	// not a handover (claimed in Main.cs).
	private void CompleteQuestIfReady(Npc npc)
	{
		if (npc.Name == "Tracer" && _tracerQuest == 1 && _corn >= 3)
		{
			_corn -= 3;
			_gold += 30;
			_tracerQuest = 2;
			Flash("Tracer beams: \"Three good corn — pantry's stocked! You're quicker than me.\" +30g.");
			GD.Print("[quest] Tracer's quest done: 3 corn delivered, +30g.");
		}
		else if (npc.Name == "D.Va" && _dvaQuest == 1 && _berries >= 2)
		{
			_berries -= 2;
			_exoticCorn++;
			_dvaQuest = 2;
			Flash("D.Va grins: \"Fine berries! Here's the strange corn I saved — GG!\" +1 strange corn.");
			GD.Print("[quest] D.Va's quest done: 2 berries delivered, +1 strange corn.");
		}
	}

	private void OfferQuestIfNew(Npc npc)
	{
		if (npc.Name == "Tracer" && _tracerQuest == 0)
		{
			_tracerQuest = 1;
			GD.Print("[quest] Tracer's quest offered: bring 3 corn for 30g.");
		}
		else if (npc.Name == "D.Va" && _dvaQuest == 0)
		{
			_dvaQuest = 1;
			GD.Print("[quest] D.Va's quest offered: bring 2 berries for strange corn.");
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
	// each villager's opener changes once the farm starts changing
	// (tier 1, Influence 25 — the same threshold that opens the exotic
	// grove) and again at tier 2 (Influence 50 — the preserves tier).
	// feat/villagers: Tracer and D.Va also carry a quest line second —
	// the ask while the quest is open, the memory line once it is done.
	private List<string> DialogueLines(Npc npc)
	{
		if (npc.Name == "Tracer")
		{
			var opener = _influenceTier >= Influence.PreservesTier
				? "Tracer: \"That hum's everywhere now — like the farm's holding its breath for the drop. Whatever you're growing, don't slow down!\""
				: _influenceTier >= Influence.GateTier
					? "Tracer: \"Whoa — the whole farm's humming now. I ran a lap just to feel it. Something's waking up out there, so keep up!\""
					: "Tracer: \"You're the new farmer? Brilliant! I'm Tracer — fastest hands in the village. Keep those plots moving, yeah?\"";
			var lines = new List<string>
			{
				opener,
				_tracerQuest == 2
					? "Tracer: \"Three corn, just like that — pantry's stocked and you beat my record. Didn't think that was possible.\""
					: "Tracer: \"Running low on corn here — bring me 3 and I'll make it worth 30g. Quick as you like!\"",
				"Tracer: \"D.Va hauls the crates, Sombra keeps the shelves stocked with remedies, Mercy patches up whoever ignores them. Me? I keep everyone moving.\"",
				"Tracer: \"If the corn ever starts glowing purple, come find me first. I've got a feeling things are about to get interesting.\""
			};
			return lines;
		}
		if (npc.Name == "D.Va")
		{
			var lines = new List<string>
			{
				"D.Va: \"The grove to the south? It only unlocks when the farm itself changes. Grow something strange — the land will notice. Trust me, I've done the grind.\"",
				"D.Va: \"Starblooms fold into strange corn if you gather them gentle. Plant that, and the farm starts to hum — that's the good RNG.\""
			};
			if (_influenceTier >= Influence.GateTier)
				lines.Add("D.Va: \"See? Gate's open. Watch the starling — it bites, and it drops strange corn when it goes down.\"");
			if (_influenceTier >= Influence.PreservesTier)
				lines.Add("D.Va: \"Strange corn preserves now — mash it with berries and it glows like dusk. Eat it when your bar's fully empty.\"");
			lines.Add("D.Va: \"Water the strange corn twice and talk to it once. Or is it the other way round? Whatever — it works.\"");
			// feat/villagers: quest line second, right after the
			// opener — the ask while open, the memory once done.
			lines.Insert(1, _dvaQuest == 2
				? "D.Va: \"Those berries made great cuttings, thanks. The grove remembers kindness — and so do I. GG.\""
				: "D.Va: \"I'm low on berries for my cuttings — bring me 2 and the strange corn I saved is yours.\"");
			return lines;
		}
		if (npc.Name == "Mercy")
		{
			var opener = _influenceTier >= Influence.PreservesTier
				? "Mercy: \"The whole farm is humming and the night air feels charged. I'll keep my kit ready — and you keep an eye on your energy, yes?\""
				: _influenceTier >= Influence.GateTier
					? "Mercy: \"The farm hums now — I can feel it when I walk the rows. It isn't a sickness... but do rest. Even heroes need to recover.\""
					: "Mercy: \"Hold still — you look run ragged already. I'm Mercy, the village healer. Eat something and rest before you collapse, hm?\"";
			var lines = new List<string>
			{
				opener,
				"Mercy: \"Three good meals a day and an early night — that's the best medicine. Though I'll patch you up if you forget.\"",
				"Mercy: \"Tracer never slows down and D.Va never sits still. When either of them sends you to me, I'll know why.\"",
				"Mercy: \"Sombra's remedies work. Just ask what's in them before you drink — I'm a healer, not a detective.\""
			};
			return lines;
		}
		if (npc.Name == "Widowmaker")
		{
			var opener = _influenceTier >= Influence.PreservesTier
				? "Widowmaker: \"The dusk lingers purple over the fields now. I could cut a cloak that colour. The land is waiting — I know patience.\""
				: _influenceTier >= Influence.GateTier
					? "Widowmaker: \"The farm's influence has changed the light here. Tolerable. Even... interesting. Keep growing.\""
					: "Widowmaker: \"A new farmer. How rustic. I'm Widowmaker — the village's seamstress, for what it's worth.\"";
			var lines = new List<string>
			{
				opener,
				"Widowmaker: \"Tracer runs everywhere. Mercy worries over everyone. I watch. One of those is a proper use of time.\"",
				"Widowmaker: \"Bring me a strange-corn husk someday. The sheen would make a lovely lining — nothing more.\"",
				"Widowmaker: \"Sombra sells her little bottles and calls it medicine. I sell patience, cut to fit. Mine lasts longer.\""
			};
			return lines;
		}
		return new List<string> { $"{npc.Name}: \"...\"" };
	}
}
