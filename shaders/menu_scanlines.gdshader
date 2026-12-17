// CRT overlay for the whole screen: scanline bands (the reference uses
// rgba(0,0,10,.22) on a 3px period), a faint phosphor column mask, slow
// brightness flicker, and a soft curved-glass vignette. Drawn as a
// full-rect ColorRect above everything, mouse-ignored.
shader_type canvas_item;
render_mode unshaded;

uniform float line_alpha : hint_range(0.0, 1.0) = 0.22;
uniform float line_spacing = 3.0;
uniform float viewport_height = 720.0;
uniform float vignette_strength = 0.42;
uniform float mask_strength : hint_range(0.0, 1.0) = 0.10;
uniform float flicker_strength : hint_range(0.0, 0.2) = 0.03;

void fragment() {
	float band = step(0.5, fract(SCREEN_UV.y * viewport_height / line_spacing));
	float lines = line_alpha * (1.0 - band);

	// Phosphor column mask: darken every third column a touch.
	float col = mod(floor(SCREEN_UV.x * 1280.0), 3.0);
	float mask = mask_strength * step(1.5, col);

	// Slow CRT brightness flicker.
	float flick = 1.0 - flicker_strength * (0.5 + 0.5 * sin(TIME * 43.0) * sin(TIME * 7.3));

	// Curved-glass vignette (quartic so corners go darker than edges).
	vec2 c = (SCREEN_UV - 0.5) * vec2(1.0, 0.85);
	float d2 = dot(c, c);
	float vig = vignette_strength * d2 * d2 * 6.0;

	float a = clamp((lines + mask) * flick + vig, 0.0, 0.88);
	COLOR = vec4(0.0, 0.02, 0.04, a);
}