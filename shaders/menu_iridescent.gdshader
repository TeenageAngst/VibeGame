// Y2K energy blobs: fresnel rim glowing through a slow bondi -> magenta ->
// lime hue shift, translucent in the middle, bright at the edges.
shader_type spatial;
render_mode unshaded, cull_disabled;

uniform float fresnel_power = 2.0;
uniform float hue_speed = 0.12;
uniform float base_alpha = 0.28;
uniform vec3 col_a : source_color = vec3(0.00, 0.58, 0.78); // bondi blue
uniform vec3 col_b : source_color = vec3(1.00, 0.25, 0.80); // magenta
uniform vec3 col_c : source_color = vec3(0.65, 0.95, 0.25); // lime

varying vec3 v_normal_w;
varying vec3 v_view_w;

void vertex() {
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec4 wp = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_view_w = wp.xyz - INV_VIEW_MATRIX[3].xyz;
}

void fragment() {
	vec3 n = normalize(v_normal_w);
	vec3 v = normalize(v_view_w);
	float f = pow(1.0 - abs(dot(n, v)), fresnel_power);

	float t = fract(TIME * hue_speed + f * 0.8 + v_normal_w.y * 0.15);
	vec3 iri = t < 0.5 ? mix(col_a, col_b, t * 2.0) : mix(col_b, col_c, (t - 0.5) * 2.0);

	ALBEDO = iri * (0.35 + 1.0 * f);
	ALPHA = base_alpha + (1.0 - base_alpha) * f;
}
