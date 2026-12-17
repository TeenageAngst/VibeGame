// Painted Bryce sky: vertical gradient with a bright horizon band, adapted
// from the reference demo's dome shader (mix(horizon, top, pow(h, 0.75)) +
// horizon band term), plus sparkle stars in the upper sky only.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec3 top_color : source_color = vec3(0.024, 0.086, 0.29);    // 0x06164a
uniform vec3 horizon_color : source_color = vec3(0.122, 0.714, 1.0); // 0x1fb6ff
uniform float band_strength = 0.35;
uniform float sparkle_speed = 0.5;
uniform float sparkle_threshold = 0.986;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void fragment() {
	// h: 0 at the plane bottom (horizon line), 1 at the top.
	float h = clamp((v_world.y + 70.0) / 140.0, 0.0, 1.0);
	vec3 col = mix(horizon_color, top_color, pow(h, 0.75));

	// Bright band hugging the horizon.
	float band = smoothstep(0.06, 0.0, h) * band_strength;
	col += vec3(0.7, 0.95, 1.0) * band;

	// Sparkle stars, fading in above the horizon glow.
	if (h > 0.45) {
		vec2 gp = v_world.xy * 0.9;
		vec2 cell = floor(gp);
		float r = hash21(cell);
		if (r > sparkle_threshold) {
			vec2 f = fract(gp) - 0.5;
			float d = 1.0 - smoothstep(0.02, 0.10, length(f));
			float twinkle = 0.55 + 0.45 * sin(TIME * sparkle_speed * 6.28318 + r * 91.7);
			col += vec3(0.81, 0.92, 1.0) * d * twinkle * (h - 0.45) * 2.0;
		}
	}

	ALBEDO = col;
}
