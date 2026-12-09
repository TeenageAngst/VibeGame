using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Critters: wild wanderers, the swing, taming, and the tamed helper
/// that harvests ready plots. A tamed critter cannot be hit by swings.
public partial class Main : Node2D
{
	// A wild critter: polygon blob, except the exotic one, which uses
	// the cleaned strange-animal sprite. A tamed critter (feat/loop)
	// is the farm's first helper: it walks to ready plots and
	// harvests them, on a cooldown, instead of wandering.
	private class Critter
	{
		public Node2D Node = null!;
		public Node Visual = null!;
		public string Name = "";
		public Vector2 Home;
		public Vector2 Target;
		public double WanderTimer;
		public int Hp;
		public int MaxHp;
		public float Speed;
		public float WanderRadius;
		public bool Alive = true;
		public double RespawnTimer;
		public bool Tamed;
		public double HarvestCooldown;
		public Plot? TargetPlot;
	}

	private void BuildSwingArc()
	{
		// Gold ring at swing range, shown briefly on every swing so the
		// player can see what the swing covers. Child of the player so
		// it follows them; hidden until TrySwing() shows it.
		// Note: no repeated seam point — a duplicated vertex makes the
		// triangulator drop the whole polygon (found by playtest).
		var points = new List<Vector2>();
		const int segments = 48;
		for (var i = 0; i < segments; i++)
		{
			var a = Mathf.Tau * i / segments;
			points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * SwingRange);
		}
		for (var i = segments - 1; i >= 0; i--)
		{
			var a = Mathf.Tau * i / segments;
			points.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (SwingRange - 20f));
		}
		_swingArc = new Polygon2D
		{
			Name = "SwingArc",
			Polygon = points.ToArray(),
			Color = new Color(1f, 0.85f, 0.3f, 0.55f),
			Visible = false,
			// Draw over the ground tiles regardless of y-sort.
			ZIndex = 100
		};
		_player.AddChild(_swingArc);
	}

	private void BuildCritters()
	{
		// Farm critter, as before: dark purple blob in the thicket.
		AddCritter("thicket critter", 3, 0, 3, 40f, 100f,
			new Color(0.25f, 0.1f, 0.4f), false);
		// Forest critter: green, fast, fragile.
		AddCritter("mossback", -9, 2, 2, 55f, 120f,
			new Color(0.15f, 0.45f, 0.2f), false);
		// Mines critter: grey, slow, tough.
		AddCritter("pebbleback", 2, -9, 4, 30f, 120f,
			new Color(0.45f, 0.45f, 0.5f), false);
		// Exotic critter: the strange animal sprite, fast and tough.
		AddCritter("starling", 2, 12, 5, 65f, 120f,
			new Color(0.6f, 0.3f, 0.9f), true);
	}

	private void AddCritter(string name, int gx, int gy, int hp, float speed,
		float wanderRadius, Color color, bool useSprite)
	{
		var home = IsoGrid.GridToWorld(gx, gy) + new Vector2(40, 40);
		var node = new Node2D { Name = $"Critter_{name}", Position = home };
		Node visual;
		if (useSprite)
		{
			// The cleaned animal sprite is 256x512 with feet at y=480;
			// anchor its feet on the node position.
			var sprite = new Sprite2D
			{
				Texture = _texAnimalStrange,
				Centered = false,
				Offset = new Vector2(-128, -480)
			};
			node.AddChild(sprite);
			visual = sprite;
		}
		else
		{
			var body = new Polygon2D
			{
				Color = color,
				Polygon = new Vector2[]
				{
					new Vector2(0, -22), new Vector2(12, -10), new Vector2(16, 4),
					new Vector2(6, 16), new Vector2(-6, 16), new Vector2(-16, 4),
					new Vector2(-12, -10)
				}
			};
			// Two pale eyes so it reads as a creature, not a rock.
			var eyeColor = new Color(0.85f, 0.6f, 1f);
			var eyeL = new Polygon2D
			{
				Color = eyeColor,
				Polygon = new Vector2[]
				{
					new Vector2(-8, -8), new Vector2(-4, -8), new Vector2(-4, -4), new Vector2(-8, -4)
				}
			};
			var eyeR = new Polygon2D
			{
				Color = eyeColor,
				Polygon = new Vector2[]
				{
					new Vector2(4, -8), new Vector2(8, -8), new Vector2(8, -4), new Vector2(4, -4)
				}
			};
			node.AddChild(body);
			node.AddChild(eyeL);
			node.AddChild(eyeR);
			visual = body;
		}
		GetNode<Node2D>("World").AddChild(node);
		_critters.Add(new Critter
		{
			Node = node,
			Visual = visual,
			Name = name,
			Home = home,
			Target = home,
			Hp = hp,
			MaxHp = hp,
			Speed = speed,
			WanderRadius = wanderRadius
		});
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
					critter.Target = critter.Home;
					if (critter.Visual is CanvasItem visual) visual.Modulate = Colors.White;
					Flash($"Something stirs in the {critter.Name}'s haunt again...");
				}
				continue;
			}

			// A tamed helper does not wander: on its cooldown it
			// walks to the nearest ready plot and harvests it, then
			// heads home. It never needs the player to spend energy.
			if (critter.Tamed)
			{
				HandleHelper(critter, delta);
				continue;
			}

			// Wander: drift toward a target, pick a new one on arrival
			// or every few seconds.
			critter.WanderTimer -= delta;
			var toTarget = critter.Target - critter.Node.Position;
			if (toTarget.Length() < 8f || critter.WanderTimer <= 0)
			{
				critter.Target = critter.Home + new Vector2(
					(float)GD.RandRange(-critter.WanderRadius, critter.WanderRadius),
					(float)GD.RandRange(-critter.WanderRadius, critter.WanderRadius));
				critter.WanderTimer = GD.RandRange(2.0, 4.0);
			}
			else
			{
				critter.Node.Position += toTarget.Normalized() * critter.Speed * (float)delta;
			}
		}
	}

	private void HandleHelper(Critter critter, double delta)
	{
		// On a harvest run: walk to the plot, harvest on arrival.
		if (critter.TargetPlot != null)
		{
			var plot = critter.TargetPlot;
			if (plot.State != PlotState.Ready)
			{
				// Someone else got it first (or it was never ready).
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
				critter.Node.Position += toPlot.Normalized() * HelperSpeed * (float)delta;
			}
			return;
		}

		// Between runs: cooldown, then pick the nearest ready plot.
		// With nothing ready, drift home and wait there.
		if (critter.HarvestCooldown > 0)
		{
			critter.HarvestCooldown -= delta;
			var toHome = critter.Home - critter.Node.Position;
			if (toHome.Length() > 8f)
				critter.Node.Position += toHome.Normalized() * critter.Speed * (float)delta;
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
			critter.HarvestCooldown = 1.0; // check again in a second
	}

	// T tames the nearest living wild critter in range, if you carry
	// a strange corn to feed it. One helper at a time; the tamed
	// critter harvests ready plots for you (see HandleCritters).
	private void TryTame()
	{
		if (HasHelper())
		{
			Flash("You already have a helper. One is enough for this farm.");
			return;
		}
		Critter? best = null;
		var bestDist = InteractRange;
		foreach (var critter in _critters)
		{
			if (!critter.Alive || critter.Tamed) continue;
			var d = _player.GlobalPosition.DistanceTo(critter.Node.Position);
			if (d < bestDist)
			{
				bestDist = d;
				best = critter;
			}
		}
		if (best == null)
		{
			Flash("No wild critter close enough to tame.");
			return;
		}
		if (_exoticCorn <= 0)
		{
			Flash("Taming takes a strange corn — the wild ones can smell it. (Grow one first.)");
			return;
		}
		_exoticCorn--;
		best.Tamed = true;
		best.TargetPlot = null;
		best.HarvestCooldown = 0;
		// Gold tint so a tamed critter reads as yours, not wild.
		if (best.Visual is CanvasItem visual)
			visual.Modulate = new Color(1f, 0.85f, 0.3f);
		Flash($"The {best.Name} eats the strange corn... and stays. It will harvest ready plots for you.");
		GD.Print($"[helper] Tamed the {best.Name}. It now harvests ready plots.");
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

	private void TrySwing()
	{
		if (_swingCooldown > 0) return;
		_swingCooldown = SwingCooldownSeconds;
		if (_swingArc != null)
		{
			_swingArc.Visible = true;
			_swingArcTimer = SwingArcSeconds;
		}
		// Hit the nearest living wild critter in range, whichever
		// area it belongs to; every critter drops a strange seed.
		// A tamed helper cannot be hit — it works for you now.
		Critter? target = null;
		var bestDist = SwingRange;
		foreach (var critter in _critters)
		{
			if (!critter.Alive || critter.Tamed) continue;
			var d = _player.GlobalPosition.DistanceTo(critter.Node.GlobalPosition);
			if (d <= bestDist)
			{
				bestDist = d;
				target = critter;
			}
		}
		if (target == null)
		{
			Flash(_critters.Exists(c => c.Alive)
				? "Swung at empty air."
				: "The wild is quiet... for now.");
			return;
		}
		target.Hp--;
		// Knock the critter away from the player a little.
		var away = (target.Node.GlobalPosition - _player.GlobalPosition).Normalized();
		target.Node.Position += away * 30f;
		if (target.Hp <= 0)
		{
			target.Alive = false;
			target.Node.Visible = false;
			target.RespawnTimer = CritterRespawnSeconds;
			_strangeSeeds++;
			Flash($"The {target.Name} drops a strange seed! (Respawns in 20s.)");
		}
		else
		{
			Flash($"Hit the {target.Name}! ({target.Hp} HP left.)");
		}
	}
}
