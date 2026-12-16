using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Bakes menu tile face textures (label text on a dark Y2K glass panel with a
/// cyber-green accent bar) by rendering a tiny 2D SubViewport and grabbing the
/// image. Results are cached by label + layout. Prototype piece; the real
/// build bakes the same faces for the SubViewport-hosted menu world.
/// </summary>
public partial class MenuBaker : Node
{
	private static readonly Dictionary<string, ImageTexture> Cache = new();

	private readonly SubViewport _vp = new();
	private readonly CenterContainer _center = new();
	private readonly Label _label = new();

	public MenuBaker()
	{
		_vp.Size = new Vector2I(1024, 512);
		_vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;

		var bg = new ColorRect
		{
			Size = new Vector2(1024, 512),
			Color = new Color(0.05f, 0.06f, 0.14f),
		};
		_vp.AddChild(bg);

		var accent = new ColorRect
		{
			Size = new Vector2(1024, 8),
			Position = new Vector2(0, 504),
			Color = new Color(0.30f, 1.00f, 0.55f),
		};
		_vp.AddChild(accent);

		_vp.AddChild(_center);
		_center.SetAnchorsPreset(Control.LayoutPreset.FullRect);

		_label.AddThemeFontSizeOverride("font_size", 92);
		_label.AddThemeColorOverride("font_color", new Color(0.92f, 0.94f, 1.0f));
		// The CenterContainer centers the label - no alignment property needed.
		_center.AddChild(_label);

		AddChild(_vp);
	}

	/// <summary>Bake (and cache) a face texture for the given label. When
	/// iconLeft is true the text is shifted right to make room for an icon
	/// quad that will be overlaid in 3D.</summary>
	public async Task<ImageTexture> BakeAsync(string label, bool iconLeft = false)
	{
		string key = iconLeft ? label + "|i" : label;
		if (Cache.TryGetValue(key, out var cached))
			return cached;

		_label.Text = label;
		_center.OffsetLeft = iconLeft ? 280 : 0;

		// Two frames so the viewport has definitely rendered the new content.
		await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);
		await ToSignal(Engine.GetMainLoop(), SceneTree.SignalName.ProcessFrame);

		var tex = ImageTexture.CreateFromImage(_vp.GetTexture().GetImage());
		Cache[key] = tex;
		return tex;
	}
}
