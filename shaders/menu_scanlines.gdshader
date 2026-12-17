// CRT overlay for the whole screen: a 1px dark line every 3px (the reference
// uses rgba(0,0,10,.22) on a 3px period) plus a soft vignette. Drawn as a
// full-rect ColorRect above everything, mouse-ignored.
shader_type canvas_item;
render_mode unshaded;

uniform float line_alpha : hint_range(0.0, 1.0) = 0.22;
uniform float line_spacing = 3.0;
uniform float viewport_height = 720.0;
uniform float vignette_strength = 0.35;

void fragment() {
	float band = step(0.5, fract(SCREEN_UV.y * viewport_height / line_spacing));
	float lines = line_alpha * (1.0 - band);

	vec2 c = (SCREEN_UV - 0.5) * vec2(1.0, 0.85);
	float vig = vignette_strength * dot(c, c) * 2.0;

	COLOR = vec4(0.0, 0.02, 0.04, clamp(lines + vig, 0.0, 0.85));
}
