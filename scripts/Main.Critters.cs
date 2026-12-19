using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Critters: wild wanderers, the swing, taming, and the tamed helper
/// that harvests ready plots. A tamed critter cannot be hit by swings.
public partial class Main : Node2D
{
	// A wild critter: a pre-rendered isometric sprite from the comfy
	// creature set (fitted by art/_scripts/fit_creature.py). A tamed
	// critter (feat/loop) is the farm's first helper: it walks to ready
	// plots and harvests them, on a cooldown, instead of wandering.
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
	}

	private void BuildSwingArc()
	{
		// Gold ring at swing range, shown briefly on every swing so the
		// player can see what the swing covers. Child of the player so
		// it follows them; hidden until TrySwingAt() shows it.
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
		// Farm critter: the thicket critter in the thicket.
		AddCritter("thicket critter", 3, 0, 3, 40f, 100f, _texCritterThicket, FarmRect);
		// Forest critter: the mossback, fast and fragile.
		AddCritter("mossback", -17, 2, 2, 55f, 120f, _texCritterMossback, ForestRect);
		// Mines critter: the pebbleback, slow and tough.
		AddCritter("pebbleback", 2, -15, 4, 30f, 120f, _texCritterPebbleback, MinesRect);
		// Exotic critter: the starling, fast and tough.
		AddCritter("starling", 2, 18, 5, 65f, 120f, _texCritterStarling, ExoticRect);
		// New comfy creature wanderers: the boar charges the forest
		// west, the cursed scarecrow haunts the forest edge, and the
		// rot-husk shuffles the mines. Slower/tougher than their faster
		// neighbours, per the critter HP/speed bands already in use.
		AddCritter("gnash-boar", -18, 1, 5, 60f, 110f, _texCritterBoar, ForestRect);
		AddCritter("cursed-scarecrow", -15, 3, 4, 35f, 80f, _texCritterScarecrow, ForestRect);
		AddCritter("rot-husk", 0, -16, 4, 30f, 90f, _texCritterRotHusk, MinesRect);
	}

	private void AddCritter(string name, int gx, int gy, int hp, float speed,
		float wanderRadius, Texture2D texture, Rect2I homeArea, float scale = 1f)
	{
		var home = IsoGrid.GridToWorld(gx, gy);
		var node = new Node2D { Name = $"Critter_{name}", Position = home };
		// Soft ground shadow: the critter sprites have none baked in.
		// Sits on the feet line (visible diamond center), not the node
		// origin, so the grounding cue stays under the critter.
		var shadow = new Polygon2D
		{
			Color = new Color(0, 0, 0, 0.2f),
			Polygon = ShadowEllipse(30f * scale, 13f * scale),
			Position = new Vector2(0, IsoGrid.TileDiamondDrop)
		};
		node.AddChild(shadow);
		// One side-on idle frame, 256x512 with feet at y=480; FootOffset
		// puts those feet on the visible diamond center (TileDiamondDrop
		// below the node origin, the logical tile anchor). Scale must
		// stay 1: a scaled sprite drifts its feet by (scale - 1) * 58.
		// FlipH turns the critter around as it walks.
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

	// Clamp a wild critter inside its fenced home area so it never escapes
	// into the void. Tamed helpers are not clamped: they steer along
	// corridor-lane waypoints (HelperSteerPoint) and every leg of that route
	// stays inside the walkable bounds, whereas nearest-point clamping a
	// straight line between rooms pins them against a fence.
	private Vector2 ClampCritterWorld(Critter critter, Vector2 worldPos)
	{
		if (critter.Tamed) return worldPos;
		var grid = IsoGrid.WorldToGrid(worldPos);
		var clamped = ClampToRoom(grid, critter.HomeArea);
		return IsoGrid.GridToWorld(clamped.X, clamped.Y);
	}

	// Walk a tamed helper toward a destination along the corridor route.
	private void StepHelper(Critter critter, Vector2 dest, float speed, float delta)
	{
		StepCritter(critter, HelperSteerPoint(critter.Node.Position, dest) - critter.Node.Position, speed, delta);
	}

	// Move a critter and face it the way it is walking. The sprite art
	// looks to the right, so a leftward step flips it.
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
				StepHelper(critter, plot.Sprite.Position, HelperSpeed, (float)delta);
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
			critter.HarvestCooldown = 1.0; // check again in a second
	}

	// T tames the highlighted wild critter, if you carry a strange
	// corn to feed it. One helper at a time; the tamed critter
	// harvests ready plots for you (see HandleCritters).
	private void TryTame()
	{
		if (HasHelper())
		{
			Flash("You already have a helper. One is enough for this farm.");
			return;
		}
		// Taming follows the highlight now: face the wild critter you
		// want, not merely the nearest one.
		Critter? best = _currentTarget != null && _currentTarget.Kind == TargetKind.Critter
			? _currentTarget.Critter
			: null;
		if (best == null)
		{
			Flash("Highlight a wild critter to tame.");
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

	private void TrySwingAt(Critter target)
	{
		if (_swingCooldown > 0) return;
		_swingCooldown = SwingCooldownSeconds;
		if (_swingArc != null)
		{
			_swingArc.Visible = true;
			_swingArcTimer = SwingArcSeconds;
		}
		// Strike the highlighted critter; every critter drops strange
		// corn. A tamed helper is never highlighted — it works for you.
		target.Hp--;
		// Knock the critter away from the player a little, keeping it inside bounds.
		var away = (target.Node.GlobalPosition - _player.GlobalPosition).Normalized();
		target.Node.Position = ClampCritterWorld(target, target.Node.Position + away * 30f);
		if (target.Hp <= 0)
		{
			target.Alive = false;
			target.Node.Visible = false;
			target.RespawnTimer = CritterRespawnSeconds;
			_exoticCorn++;
			Flash($"The {target.Name} drops strange corn! (Respawns in 20s.)");
		}
		else
		{
			Flash($"Hit the {target.Name}! ({target.Hp} HP left.)");
		}
	}
}
