using System.Collections.Generic;
using Godot;

namespace VibeGame;

/// Target highlight: a pulsing ground diamond and action label on the
/// exact thing E / Space will act on. Purely cosmetic — targeting lives
/// in Main.Targeting.cs, so turning this off never changes what E does.
public partial class Main : Node2D
{
	private const float HighlightPulseSpeed = 4f;
	private bool _highlightEnabled = true;
	private float _highlightPulse;
	private Node2D _targetMarker = null!;
	private Line2D _targetRing = null!;
	private PanelContainer _targetPill = null!;
	private Label _targetLabel = null!;

	private void BuildTargetHighlight()
	{
		_targetMarker = new Node2D
		{
			Name = "TargetMarker",
			Visible = false,
			// Draw over crops and critters regardless of y-sort.
			ZIndex = 90,
			ZAsRelative = false
		};

		_targetRing = new Line2D
		{
			Name = "TargetRing",
			Points = new Vector2[]
			{
				new(0, -64), new(128, 0), new(0, 64), new(-128, 0), new(0, -64)
			},
			Width = 4f,
			DefaultColor = new Color(1f, 0.85f, 0.3f, 0.8f)
		};
		_targetMarker.AddChild(_targetRing);

		var pillStyle = new StyleBoxFlat
		{
			BgColor = new Color(0.06f, 0.06f, 0.09f, 0.86f),
			BorderColor = new Color(0.55f, 0.55f, 0.65f, 0.6f)
		};
		pillStyle.SetBorderWidthAll(1);
		pillStyle.SetCornerRadiusAll(6);
		pillStyle.SetContentMargin(Side.Left, 10);
		pillStyle.SetContentMargin(Side.Right, 10);
		pillStyle.SetContentMargin(Side.Top, 4);
		pillStyle.SetContentMargin(Side.Bottom, 4);

		_targetPill = new PanelContainer { Name = "TargetPill" };
		_targetPill.AddThemeStyleboxOverride("panel", pillStyle);

		_targetLabel = new Label
		{
			Name = "TargetLabel",
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		_targetLabel.AddThemeFontSizeOverride("font_size", 22);
		_targetLabel.AddThemeConstantOverride("outline_size", 4);
		_targetLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
		_targetPill.AddChild(_targetLabel);
		_targetMarker.AddChild(_targetPill);

		GetNode<Node2D>("World").AddChild(_targetMarker);
	}

	private void UpdateHighlight(double delta)
	{
		if (_targetMarker == null || !_highlightEnabled
			|| _currentTarget == null || _shopOpen || _buildModeOpen)
		{
			if (_targetMarker != null) _targetMarker.Visible = false;
			return;
		}

		var target = _currentTarget;
		_targetMarker.Visible = true;
		_targetMarker.Position = target.GroundPos;
		_targetLabel.Text = TargetLabel(target);

		// The ring traces the target's footprint: the four ground corners
		// of HighlightBounds, mapped through IsoGrid and made marker-local
		// by subtracting the marker position. For a single-cell target this
		// is the classic diamond (0,-64) (128,0) (0,64) (-128,0). The drop
		// seats the ring on the VISIBLE tile diamond (tile art centers ~58px
		// below the logical GridToWorld center, see IsoGrid.TileDiamondDrop)
		// instead of hovering above it.
		var bounds = HighlightBounds(target);
		var min = bounds.Position;
		var max = bounds.End - Vector2I.One;
		var markerPos = _targetMarker.Position;
		var drop = new Vector2(0, IsoGrid.TileDiamondDrop);
		var north = IsoGrid.GridToWorld(min.X - 0.5f, min.Y - 0.5f) - markerPos + drop;
		_targetRing.Points = new Vector2[]
		{
			north,
			IsoGrid.GridToWorld(max.X + 0.5f, min.Y - 0.5f) - markerPos + drop,
			IsoGrid.GridToWorld(max.X + 0.5f, max.Y + 0.5f) - markerPos + drop,
			IsoGrid.GridToWorld(min.X - 0.5f, max.Y + 0.5f) - markerPos + drop,
			north
		};

		// Size the pill to its current text and centre it cleanly above the
		// target/player so it never overlaps sprites or fences.
		_targetPill.ResetSize();
		var halfW = _targetPill.Size.X * 0.5f;
		_targetPill.Position = target.Kind switch
		{
			TargetKind.Npc => new Vector2(-halfW, -256),
			TargetKind.Critter => new Vector2(-halfW, -155),
			TargetKind.Building => north + new Vector2(-halfW, -56),
			_ => new Vector2(-halfW, -180)
		};

		var color = target.Kind == TargetKind.Critter
			? new Color(1f, 0.35f, 0.3f)
			: !TargetIsActionable(target)
				? new Color(0.6f, 0.6f, 0.6f)
				: new Color(1f, 0.85f, 0.3f);

		_highlightPulse += (float)delta * HighlightPulseSpeed;
		var alpha = 0.55f + 0.25f * Mathf.Sin(_highlightPulse);
		_targetRing.DefaultColor = new Color(color.R, color.G, color.B, alpha);
		_targetLabel.AddThemeColorOverride("font_color", color);
	}

	// The target's footprint in grid cells: one cell for
	// plots / NPCs / gathers / critters (the cell nearest the target's
	// ground position), the building's full Width x Depth footprint for
	// buildings, and the tilled cell for dirt.
	private Rect2I HighlightBounds(InteractTarget target)
	{
		if (target.Kind == TargetKind.Building && target.Building != null)
		{
			var def = BuildingCatalog.Get(target.Building.Kind);
			var min = new Vector2I(int.MaxValue, int.MaxValue);
			var max = new Vector2I(int.MinValue, int.MinValue);
			foreach (var cell in def.Cells(target.Building.Origin))
			{
				min.X = Mathf.Min(min.X, cell.X);
				min.Y = Mathf.Min(min.Y, cell.Y);
				max.X = Mathf.Max(max.X, cell.X);
				max.Y = Mathf.Max(max.Y, cell.Y);
			}
			return new Rect2I(min, max - min + Vector2I.One);
		}
		if (target.Kind == TargetKind.Dirt)
			return new Rect2I(target.Cell, Vector2I.One);

		var grid = IsoGrid.WorldToGrid(target.GroundPos);
		return new Rect2I(
			new Vector2I(Mathf.RoundToInt(grid.X), Mathf.RoundToInt(grid.Y)),
			Vector2I.One);
	}

	private void ToggleHighlight()
	{
		_highlightEnabled = !_highlightEnabled;
		if (!_highlightEnabled && _targetMarker != null)
			_targetMarker.Visible = false;
	}
}
