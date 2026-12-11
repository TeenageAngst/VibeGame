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

		_targetLabel = new Label
		{
			Name = "TargetLabel",
			Position = new Vector2(-110, -110),
			Size = new Vector2(220, 30),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		_targetLabel.AddThemeFontSizeOverride("font_size", 18);
		_targetLabel.AddThemeConstantOverride("outline_size", 6);
		_targetLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
		_targetMarker.AddChild(_targetLabel);

		GetNode<Node2D>("World").AddChild(_targetMarker);
	}

	private void UpdateHighlight(double delta)
	{
		if (_targetMarker == null || !_highlightEnabled
			|| _currentTarget == null || _shopOpen)
		{
			if (_targetMarker != null) _targetMarker.Visible = false;
			return;
		}

		var target = _currentTarget;
		_targetMarker.Visible = true;
		_targetMarker.Position = target.GroundPos;
		_targetLabel.Text = TargetLabel(target, Input.IsKeyPressed(Key.Shift));
		_targetLabel.Position = target.Kind switch
		{
			TargetKind.Npc => new Vector2(-110, -520),
			TargetKind.Critter => new Vector2(-110, -140),
			_ => new Vector2(-110, -110)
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

	private void ToggleHighlight()
	{
		_highlightEnabled = !_highlightEnabled;
		if (!_highlightEnabled && _targetMarker != null)
			_targetMarker.Visible = false;
	}
}
