// Fake Y2K chrome: banded studio sheen driven by normal + position, cool
// tint at the fresnel edges, hot white rim highlight. No envmap needed.
shader_type spatial;
render_mode unshaded;

uniform vec3 dark_band : source_color = vec3(0.16, 0.18, 0.24);
uniform vec3 light_band : source_color = vec3(0.85, 0.87, 0.92);
uniform vec3 tint : source_color = vec3(0.55, 0.78, 1.00);
uniform float band_scale = 2.4;
uniform float band_speed = 0.25;

varying vec3 v_normal_w;
varying vec3 v_view_w;
varying vec3 v_pos_w;

void vertex() {
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec4 wp = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_pos_w = wp.xyz;
	v_view_w = wp.xyz - CAMERA_POSITION;
}

void fragment() {
	vec3 n = normalize(v_normal_w);
	vec3 v = normalize(v_view_w);
	float ndv = abs(dot(n, v));
	float fres = pow(1.0 - ndv, 2.5);

	float band = sin(v_pos_w.y * band_scale + v_pos_w.x * 0.8 + n.x * 3.0
		+ TIME * band_speed * 6.28318) * 0.5 + 0.5;

	vec3 col = mix(dark_band, light_band, band * (0.35 + 0.65 * ndv));
	col = mix(col, tint, fres * 0.55);
	col += vec3(0.9, 0.95, 1.0) * pow(fres, 4.0);

	ALBEDO = col;
}
