// Y2K menu floor: scrolling cyber-green grid lines fading into the navy
// horizon, with a faint glow band where the grid meets the distance.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec3 line_color : source_color = vec3(0.30, 1.00, 0.55);
uniform vec3 base_color : source_color = vec3(0.01, 0.03, 0.06);
uniform float cell_size = 2.0;
uniform float scroll_speed = 0.35;
uniform float fade_near = 18.0;
uniform float fade_far = 70.0;

varying vec3 v_world;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 gp = v_world.xz / cell_size;
	gp.y += TIME * scroll_speed;

	vec2 w = fwidth(gp);
	vec2 grid = abs(fract(gp - 0.5) - 0.5) / max(w, vec2(0.0001));
	float line = 1.0 - clamp(min(grid.x, grid.y), 0.0, 1.0);

	float dist = length(v_world.xz - vec2(0.0, 8.0));
	float fade = 1.0 - smoothstep(fade_near, fade_far, dist);
	float horizon_glow = smoothstep(fade_far * 0.7, fade_far, dist) * 0.25;

	vec3 col = base_color + line_color * (line * fade * 0.9 + horizon_glow);
	ALBEDO = col;
}
