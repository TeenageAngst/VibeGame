// Fake chrome replicating the reference demo's painted equirect env map:
// vertical reflection gradient (0a2a7a -> 37c8ff -> ffffff -> 123a66 ->
// 04102e) with a sun blob, magenta/cyan accent streaks, and a fresnel rim.
shader_type spatial;
render_mode unshaded;

uniform vec3 stop_low : source_color = vec3(0.039, 0.165, 0.478);   // #0a2a7a
uniform vec3 stop_cyan : source_color = vec3(0.216, 0.784, 1.0);    // #37c8ff
uniform vec3 stop_white : source_color = vec3(1.0, 1.0, 1.0);       // #ffffff
uniform vec3 stop_deep : source_color = vec3(0.071, 0.227, 0.4);    // #123a66
uniform vec3 stop_night : source_color = vec3(0.016, 0.063, 0.18);  // #04102e
uniform vec3 accent_magenta : source_color = vec3(1.0, 0.18, 0.53); // rgba(255,46,136)
uniform vec3 accent_cyan : source_color = vec3(0.0, 0.898, 1.0);    // rgba(0,229,255)
uniform vec3 accent_tint : source_color = vec3(0.0, 0.898, 1.0);    // per-screen palette accent

varying vec3 v_normal_w;
varying vec3 v_view_w;

void vertex() {
	v_normal_w = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec4 wp = MODEL_MATRIX * vec4(VERTEX, 1.0);
	v_view_w = wp.xyz - INV_VIEW_MATRIX[3].xyz;
}

vec3 ramp(float t) {
	if (t < 0.42) return mix(stop_low, stop_cyan, t / 0.42);
	if (t < 0.52) return mix(stop_cyan, stop_white, (t - 0.42) / 0.10);
	if (t < 0.58) return mix(stop_white, stop_deep, (t - 0.52) / 0.06);
	return mix(stop_deep, stop_night, clamp((t - 0.58) / 0.42, 0.0, 1.0));
}

void fragment() {
	vec3 n = normalize(v_normal_w);
	vec3 v = normalize(v_view_w);
	vec3 r = reflect(v, n);
	float t = clamp(r.y * 0.5 + 0.5, 0.0, 1.0);
	vec3 col = ramp(t);

	// Sun blob high behind-left. Softened: at high contrast the blob sweeps
	// across curved chrome as the camera sways and reads as internal flicker.
	vec3 sunDir = normalize(vec3(-0.4, 0.65, 0.35));
	col += vec3(1.0) * pow(max(dot(r, sunDir), 0.0), 16.0) * 0.45;

	// Accent streaks, like the painted env's two colored bands.
	col += accent_magenta * smoothstep(0.05, 0.0, abs(r.y - 0.34)) * 0.3;
	col += accent_cyan * smoothstep(0.05, 0.0, abs(r.y + 0.18)) * 0.35;

	// Fresnel rim, tinted toward the screen's palette accent.
	float fres = pow(1.0 - abs(dot(n, v)), 3.0);
	col += mix(vec3(0.85, 0.95, 1.0), accent_tint, 0.5) * fres * 0.3;

	ALBEDO = col;
}
