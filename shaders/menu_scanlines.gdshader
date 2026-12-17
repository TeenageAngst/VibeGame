// CRT scanline overlay (§5): repeating-linear-gradient(0deg,
// rgba(0,0,10,.22) 0 1px, transparent 1px 3px) at overall opacity .85 -
// horizontal scanlines only. The previous build's vertical phosphor-column
// mask rendered as a heavy mesh grid at 1080p and is gone; the reference
// vignette/flicker live elsewhere (vignette is a separate §5 overlay).
// POINT_COORD is in pixels, so the 3px period holds at any resolution.
shader_type canvas_item;
render_mode unshaded;

uniform float line_alpha : hint_range(0.0, 1.0) = 0.22;
uniform float line_spacing = 3.0;
uniform float overall_opacity : hint_range(0.0, 1.0) = 0.85;

void fragment() {
	float m = mod(POINT_COORD.y, line_spacing);
	float line = 1.0 - step(1.0, m); // first pixel of every 3px period
	float a = line_alpha * line * overall_opacity;
	COLOR = vec4(0.0, 0.039, 0.039, a); // rgba(0,0,10,.22) * .85 overall
}