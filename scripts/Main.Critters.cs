using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Wild critters, directional combat, impact VFX, and the tamed-helper
/// automation loop.
public partial class Main : Node2D
{
	private const float SwingArcDegrees = 115f;
	private const float KnockbackSpeed = 340f;
	private const double KnockbackDuration = 0.16;
	private const double HitFlashDuration = 0.10;
	private const double FloatingTextDuration = 0.65;
	private const double DeathPuffDuration = 0.25;

	private class Critter
	{
		public Node2D Node = null!;
		public Node Visual = null!;
		public Sprite2D Sprite = null!;
		public string Name = "";
		public Vector2 Home;
		public Vector2 Target;
		public double WanderTimer;
		public int Hp;
		public int MaxHp;
		public float Speed;
		public float WanderRadius;
		public Rect2I HomeArea;
		public bool Alive = true;
		public double RespawnTimer;
		public bool Tamed;
		public double HarvestCooldown;
		public Plot? TargetPlot;
		public Vector2 KnockbackVel;
		public double KnockbackTimer;
		public double HitFlashTimer;
	}

	private sealed class FloatingTextEntry
	{
		public Label Label = null!;
		public double Age;
		public double Duration;
	}

	private sealed class DeathPuffEntry
	{
		public Node2D Root = null!;
		public Sprite2D Ghost = null!;
		public List<(Polygon2D Puff, Vector2 Dir)> Puffs = new();
		public double Age;
		public double Duration;
	}

	private float _swingBaseAngle;
	private readonly List<FloatingTextEntry> _floatingTexts = new();
	private readonly List<DeathPuffEntry> _deathPuffs = new();

	private void BuildSwingArc()
	{
		// Directional slash crescent oriented along the swing vector.
		// Child of the player so it follows them; hidden until
		// TryDirectionalSwing() triggers it.
		_swingArc = new Node2D
		{
			Name = "SwingArc",
			Position = new Vector2(0, IsoGrid.TileDiamondDrop * 0.45f),
			Visible = false,
			ZIndex = 100,
			ZAsRelative = false
		};

		var halfRad = Mathf.DegToRad(SwingArcDegrees * 0.5f);
		const int segments = 16;
		var outerR = SwingRange;
		var innerR = SwingRange - 44f;
		var polyPoints = new List<Vector2>((segments + 1) * 2);
		var edgePoints = new Vector2[segments + 1];

		for (var i = 0; i <= segments; i++)
		{
			var t = (float)i / segments;
			var a = Mathf.Lerp(-halfRad, halfRad, t);
			var p = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * outerR;
			polyPoints.Add(p);
			edgePoints[i] = p;
		}
		for (var i = segments; i >= 0; i--)
		{
			var t = (float)i / segments;
			var a = Mathf.Lerp(-halfRad, halfRad, t);
			// Taper the inner arc slightly toward the tips for a crescent feel.
			var tipTaper = 1f - 0.18f * Mathf.Abs(t * 2f - 1f);
			var r = Mathf.Lerp(outerR - 6f, innerR, tipTaper);
			polyPoints.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
		}

		var poly = new Polygon2D
		{
			Name = "SlashFill",
			Polygon = polyPoints.ToArray(),
			Color = new Color(1f, 0.9f, 0.45f, 0.58f)
		};
		var edge = new Line2D
		{
			Name = "SlashEdge",
			Points = edgePoints,
			Width = 5.5f,
			DefaultColor = new Color(1f, 0.98f, 0.85f, 0.95f)
		};
		_swingArc.AddChild(poly);
		_swingArc.AddChild(edge);
		_player.AddChild(_swingArc);
	}

	private void BuildCritters()
	{
		AddCritter("thicket critter", 3, 0, 3, 40f, 100f, _texCritterThicket, FarmRect);
		AddCritter("mossback", -17, 2, 2, 55f, 120f, _texCritterMossback, ForestRect);
		AddCritter("pebbleback", 2, -15, 4, 30f, 120f, _texCritterPebbleback, MinesRect);
		AddCritter("starling", 2, 18, 5, 65f, 120f, _texCritterStarling, ExoticRect);
		AddCritter("gnash-boar", -18, 1, 5, 60f, 110f, _texCritterBoar, ForestRect);
		AddCritter("cursed-scarecrow", -15, 3, 4, 35f, 80f, _texCritterScarecrow, ForestRect);
		AddCritter("rot-husk", 0, -16, 4, 30f, 90f, _texCritterRotHusk, MinesRect);
	}

	private void AddCritter(string name, int gx, int gy, int hp, float speed,
		float wanderRadius, Texture2D texture, Rect2I homeArea, float scale = 1f)
	{
		var home = IsoGrid.GridToWorld(gx, gy);
		var node = new Node2D { Name = $"Critter_{name}", Position = home };
		var shadow = new Polygon2D
		{
			Color = new Color(0, 0, 0, 0.2f),
			Polygon = ShadowEllipse(30f * scale, 13f * scale),
			Position = new Vector2(0, IsoGrid.TileDiamondDrop)
		};
		node.AddChild(shadow);
		var sprite = new Sprite2D
		{
			Texture = texture,
			Centered = false,
			Offset = IsoGrid.FootOffset(),
			Scale = new Vector2(scale, scale)
		};
		node.AddChild(sprite);
		GetNode<Node2D>("World").AddChild(node);
		_critters.Add(new Critter
		{
			Node = node,
			Visual = sprite,
			Sprite = sprite,
			Name = name,
			Home = home,
			Target = home,
			Hp = hp,
			MaxHp = hp,
			Speed = speed,
			WanderRadius = wanderRadius,
			HomeArea = homeArea
		});
	}

	private static Vector2[] ShadowEllipse(float rx, float ry)
	{
		const int segments = 20;
		var points = new Vector2[segments];
		for (var i = 0; i < segments; i++)
		{
			var a = Mathf.Tau * i / segments;
			points[i] = new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
		}
		return points;
	}

	private Vector2 ClampCritterWorld(Critter critter, Vector2 worldPos)
	{
		if (critter.Tamed) return worldPos;
		var grid = IsoGrid.WorldToGrid(worldPos);
		var clamped = ClampToRoom(grid, critter.HomeArea);
		return IsoGrid.GridToWorld(clamped.X, clamped.Y);
	}

	private void StepHelper(Critter critter, Vector2 dest, float speed, float delta)
	{
		StepCritter(critter, HelperSteerPoint(critter.Node.Position, dest) - critter.Node.Position, speed, delta);
	}

	private void StepCritter(Critter critter, Vector2 direction, float speed, float delta)
	{
		var step = direction.Normalized() * speed * delta;
		critter.Node.Position = ClampCritterWorld(critter, critter.Node.Position + step);
		if (Mathf.Abs(step.X) > 0.01f)
			critter.Sprite.FlipH = step.X < 0;
	}

	private void HandleCritters(double delta)
	{
		foreach (var critter in _critters)
		{
			if (!critter.Alive)
			{
				critter.RespawnTimer -= delta;
				if (critter.RespawnTimer <= 0)
				{
					critter.Alive = true;
					critter.Hp = critter.MaxHp;
					critter.Node.Position = critter.Home;
					critter.Node.Visible = true;
					critter.Tamed = false;
					critter.TargetPlot = null;
					critter.HarvestCooldown = 0;
					critter.KnockbackTimer = 0;
					critter.KnockbackVel = Vector2.Zero;
					critter.HitFlashTimer = 0;
					critter.Target = critter.Home;
					if (critter.Visual is CanvasItem visual) visual.Modulate = Colors.White;
					Flash($"Something stirs in the {critter.Name}'s haunt again...");
				}
				continue;
			}

			// Hit-flash decay.
			if (critter.HitFlashTimer > 0)
			{
				critter.HitFlashTimer -= delta;
				if (critter.HitFlashTimer <= 0 && critter.Visual is CanvasItem visual)
				{
					visual.Modulate = critter.Tamed
						? new Color(1f, 0.85f, 0.3f)
						: Colors.White;
				}
			}

			// Smooth velocity-based knockback, clamped inside the critter's home area.
			if (critter.KnockbackTimer > 0)
			{
				critter.KnockbackTimer -= delta;
				var kbStep = critter.KnockbackVel * (float)delta;
				critter.Node.Position = ClampCritterWorld(critter, critter.Node.Position + kbStep);
				critter.KnockbackVel = critter.KnockbackVel.Lerp(Vector2.Zero, Mathf.Min(1f, 10f * (float)delta));
				if (critter.KnockbackTimer <= 0)
					critter.KnockbackVel = Vector2.Zero;
				continue;
			}

			if (critter.Tamed)
			{
				HandleHelper(critter, delta);
				continue;
			}

			critter.WanderTimer -= delta;
			var toTarget = critter.Target - critter.Node.Position;
			if (toTarget.Length() < 8f || critter.WanderTimer <= 0)
			{
				var pick = critter.Home + new Vector2(
					(float)GD.RandRange(-critter.WanderRadius, critter.WanderRadius),
					(float)GD.RandRange(-critter.WanderRadius, critter.WanderRadius));
				critter.Target = ClampCritterWorld(critter, pick);
				critter.WanderTimer = GD.RandRange(2.0, 4.0);
			}
			else
			{
				StepCritter(critter, toTarget, critter.Speed, (float)delta);
			}
		}
	}

	private void HandleHelper(Critter critter, double delta)
	{
		if (critter.TargetPlot != null)
		{
			var plot = critter.TargetPlot;
			if (plot.State != PlotState.Ready)
			{
				critter.TargetPlot = null;
				critter.Target = critter.Home;
				return;
			}
			var toPlot = plot.Sprite.Position - critter.Node.Position;
			if (toPlot.Length() < 25f)
			{
				HarvestPlot(plot, byHelper: true);
				critter.TargetPlot = null;
				critter.HarvestCooldown = HelperHarvestCooldownSeconds;
				critter.Target = critter.Home;
				GD.Print($"[helper] The tamed {critter.Name} harvested a plot. Next run in {HelperHarvestCooldownSeconds}s.");
			}
			else
			{
				StepHelper(critter, plot.Sprite.Position, HelperSpeed, (float)delta);
			}
			return;
		}

		if (critter.HarvestCooldown > 0)
		{
			critter.HarvestCooldown -= delta;
			var toHome = critter.Home - critter.Node.Position;
			if (toHome.Length() > 8f)
				StepHelper(critter, critter.Home, critter.Speed, (float)delta);
			return;
		}
		Plot? best = null;
		var bestDist = float.MaxValue;
		foreach (var plot in _plots)
		{
			if (plot.State != PlotState.Ready) continue;
			var d = critter.Node.Position.DistanceSquaredTo(plot.Sprite.Position);
			if (d < bestDist)
			{
				bestDist = d;
				best = plot;
			}
		}
		if (best != null)
			critter.TargetPlot = best;
		else
			critter.HarvestCooldown = 1.0;
	}

	private void TryTame()
	{
		if (HasHelper())
		{
			Flash("You already have a helper. One is enough for this farm.");
			return;
		}
		var best = FindBestTameCritter();
		if (best == null)
		{
			Flash("Move close to a wild critter to tame it.");
			return;
		}
		if (_exoticCorn <= 0)
		{
			Flash("Taming takes a strange corn — the wild ones can smell it. (Grow one first.)");
			return;
		}
		FaceToward(best.Node.GlobalPosition);
		_exoticCorn--;
		best.Tamed = true;
		best.TargetPlot = null;
		best.HarvestCooldown = 0;
		best.HitFlashTimer = 0;
		best.KnockbackTimer = 0;
		if (best.Visual is CanvasItem visual)
			visual.Modulate = new Color(1f, 0.85f, 0.3f);
		Flash($"The {best.Name} eats the strange corn... and stays. It will harvest ready plots for you.");
		GD.Print($"[helper] Tamed the {best.Name}. It now harvests ready plots.");
	}

	private Critter? FindBestTameCritter()
	{
		Critter? best = null;
		var bestScore = float.MaxValue;
		var playerPos = _player.GlobalPosition;
		var facing = FacingVector(_playerFacing);
		foreach (var critter in _critters)
		{
			if (!critter.Alive || critter.Tamed) continue;
			var dist = playerPos.DistanceTo(critter.Node.GlobalPosition);
			if (dist > InteractRange) continue;
			var dot = dist > 0.001f
				? ((critter.Node.GlobalPosition - playerPos) / dist).Dot(facing)
				: 1f;
			var score = dist - TargetFrontBias * dot;
			if (score < bestScore)
			{
				bestScore = score;
				best = critter;
			}
		}
		return best;
	}

	private bool HasHelper()
	{
		foreach (var critter in _critters)
			if (critter.Tamed) return true;
		return false;
	}

	private Critter? TamedHelper()
	{
		foreach (var critter in _critters)
			if (critter.Tamed) return critter;
		return null;
	}

	private void TryDirectionalSwing(Vector2 swingDir)
	{
		if (_swingCooldown > 0)
		{
			_swingCooldownPulse = 0.16;
			return;
		}

		var dir = swingDir.LengthSquared() > 0.0001f
			? swingDir.Normalized()
			: FacingVector(_playerFacing);

		_swingCooldown = SwingCooldownSeconds;
		_swingBaseAngle = dir.Angle();
		if (_swingArc != null)
		{
			_swingArc.Visible = true;
			_swingArc.Rotation = _swingBaseAngle - 0.18f;
			_swingArc.Scale = new Vector2(0.88f, 0.88f);
			_swingArc.Modulate = Colors.White;
			_swingArcTimer = SwingArcSeconds;
		}

		var halfCos = Mathf.Cos(Mathf.DegToRad(SwingArcDegrees * 0.5f));
		var playerPos = _player.GlobalPosition;
		var hits = 0;

		foreach (var critter in _critters)
		{
			if (!critter.Alive || critter.Tamed) continue;
			var toCritter = critter.Node.GlobalPosition - playerPos;
			var dist = toCritter.Length();
			if (dist > SwingRange) continue;
			if (dist > 12f && (toCritter / dist).Dot(dir) < halfCos) continue;

			hits++;
			critter.Hp--;
			critter.HitFlashTimer = HitFlashDuration;
			critter.Sprite.Modulate = new Color(4f, 4f, 4f, 1f);
			var away = dist > 0.001f ? toCritter / dist : dir;
			critter.KnockbackVel = away * KnockbackSpeed;
			critter.KnockbackTimer = KnockbackDuration;
			SpawnDamageNumber(critter.Node.GlobalPosition, "-1");

			if (critter.Hp <= 0)
			{
				SpawnDeathPuff(critter);
				critter.Alive = false;
				critter.Node.Visible = false;
				critter.KnockbackTimer = 0;
				critter.KnockbackVel = Vector2.Zero;
				critter.HitFlashTimer = 0;
				critter.Sprite.Modulate = Colors.White;
				critter.RespawnTimer = CritterRespawnSeconds;
				_exoticCorn++;
				Flash($"The {critter.Name} drops strange corn! (Respawns in 20s.)");
			}
			else
			{
				Flash($"Hit the {critter.Name}! ({critter.Hp} HP left.)");
			}
		}

		if (hits > 0)
		{
			_hitstopTimer = HitstopSeconds;
			_shakeTimer = ShakeDuration;
		}
	}

	private void SpawnDamageNumber(Vector2 worldPos, string text)
	{
		var label = new Label
		{
			Text = text,
			Position = worldPos + new Vector2(-14f + (float)GD.RandRange(-8.0, 8.0), -110f),
			ZIndex = 120,
			ZAsRelative = false
		};
		label.AddThemeFontSizeOverride("font_size", 28);
		label.AddThemeColorOverride("font_color", new Color(1f, 0.92f, 0.35f));
		label.AddThemeColorOverride("font_outline_color", new Color(0.18f, 0.04f, 0.04f));
		label.AddThemeConstantOverride("outline_size", 6);
		GetNode<Node2D>("World").AddChild(label);
		_floatingTexts.Add(new FloatingTextEntry
		{
			Label = label,
			Age = 0,
			Duration = FloatingTextDuration
		});
	}

	private void SpawnDeathPuff(Critter critter)
	{
		var world = GetNode<Node2D>("World");
		var root = new Node2D
		{
			Name = $"DeathPuff_{critter.Name}",
			Position = critter.Node.Position,
			ZIndex = 95,
			ZAsRelative = false
		};
		var ghost = new Sprite2D
		{
			Texture = critter.Sprite.Texture,
			Centered = false,
			Offset = critter.Sprite.Offset,
			FlipH = critter.Sprite.FlipH,
			Scale = critter.Sprite.Scale,
			Modulate = new Color(2.5f, 2.5f, 2.5f, 0.95f)
		};
		root.AddChild(ghost);

		var puffs = new List<(Polygon2D Puff, Vector2 Dir)>(6);
		var blob = ShadowEllipse(18f, 14f);
		for (var i = 0; i < 6; i++)
		{
			var a = Mathf.Tau * i / 6f + 0.3f;
			var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.65f);
			var puff = new Polygon2D
			{
				Polygon = blob,
				Position = new Vector2(0, IsoGrid.TileDiamondDrop * 0.5f),
				Color = new Color(0.95f, 0.9f, 0.8f, 0.85f)
			};
			root.AddChild(puff);
			puffs.Add((puff, d));
		}

		world.AddChild(root);
		_deathPuffs.Add(new DeathPuffEntry
		{
			Root = root,
			Ghost = ghost,
			Puffs = puffs,
			Age = 0,
			Duration = DeathPuffDuration
		});
	}

	private void UpdateCombatVfx(double delta)
	{
		if (_swingArcTimer > 0 && _swingArc != null)
		{
			_swingArcTimer -= delta;
			if (_swingArcTimer <= 0)
			{
				_swingArc.Visible = false;
			}
			else
			{
				var t = 1f - (float)(_swingArcTimer / SwingArcSeconds);
				_swingArc.Rotation = _swingBaseAngle + Mathf.Lerp(-0.18f, 0.18f, t);
				var s = Mathf.Lerp(0.88f, 1.06f, t);
				_swingArc.Scale = new Vector2(s, s);
				_swingArc.Modulate = new Color(1f, 1f, 1f, 1f - t * t);
			}
		}

		for (var i = _floatingTexts.Count - 1; i >= 0; i--)
		{
			var entry = _floatingTexts[i];
			entry.Age += delta;
			if (entry.Age >= entry.Duration)
			{
				entry.Label.QueueFree();
				_floatingTexts.RemoveAt(i);
				continue;
			}
			var t = (float)(entry.Age / entry.Duration);
			entry.Label.Position += new Vector2(0f, -55f * (float)delta);
			entry.Label.Modulate = new Color(1f, 1f, 1f, 1f - t * t);
		}

		for (var i = _deathPuffs.Count - 1; i >= 0; i--)
		{
			var entry = _deathPuffs[i];
			entry.Age += delta;
			if (entry.Age >= entry.Duration)
			{
				entry.Root.QueueFree();
				_deathPuffs.RemoveAt(i);
				continue;
			}
			var t = (float)(entry.Age / entry.Duration);
			var shrink = Mathf.Lerp(1f, 0.25f, t);
			entry.Ghost.Scale = new Vector2(shrink, shrink);
			entry.Ghost.Modulate = new Color(2.5f, 2.5f, 2.5f, 1f - t);
			foreach (var (puff, dir) in entry.Puffs)
			{
				puff.Position += dir * 130f * (float)delta;
				var ps = Mathf.Lerp(0.75f, 1.4f, t);
				puff.Scale = new Vector2(ps, ps);
				puff.Modulate = new Color(1f, 1f, 1f, 1f - t);
			}
		}
	}
}
