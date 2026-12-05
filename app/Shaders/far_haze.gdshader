// The surface sky's far clusters (AD-107, LSKY-12; PlanetWorld.FarSky.cs): a soft camera-facing glow with a few faint lights,
// standing for far worlds too small or too close together to draw one by one (a click on it selects the system it stands for).
// One MultiMesh for every cluster; per instance COLOR (tint, alpha = strength: the layer's fade × how many it holds) and
// INSTANCE_CUSTOM.x (a seed from the system's folder id: its lights keep their places across frames and merges). The
// instance's scale is the glow's radius (the quad is 2 × 2).
// Why not overview_haze.gdshader: that haze has a bright rim at its ring's radius, which in the overview outlines a folded
// system; from the ground, dozens of rims over the nebula read as soap bubbles. Here there is no rim, the glow falls off
// smoothly, and the lights are the crowd seen from afar.
// What a change must preserve: the per-instance packing above (PlanetWorld.FarSky writes it); no depth write (a glow over
// the backdrop); at alpha 0 nothing is drawn.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

/// The most lights in one cluster (the loop bound): enough to read as a crowd, cheap on a quad that covers few pixels.
const int MAX_LIGHTS = 14;

varying float seed;

void vertex() {
	float s = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * s, INV_VIEW_MATRIX[1] * s, INV_VIEW_MATRIX[2] * s, MODEL_MATRIX[3]);
	MODELVIEW_NORMAL_MATRIX = mat3(MODELVIEW_MATRIX);
	seed = INSTANCE_CUSTOM.x * 1000.0;
}

float hash(float n) { return fract(sin(n) * 43758.5453); }

void fragment() {
	vec2 q = (UV - vec2(0.5)) * 2.0;
	float r = length(q);
	// A soft glow, brightest in the middle and gone at the edge (squared falloff: no visible boundary).
	float g = 1.0 - smoothstep(0.0, 1.0, r);
	float glow = g * g * 0.6;
	float lights = 0.0;
	int count = int(clamp(COLOR.a * 60.0, 3.0, float(MAX_LIGHTS)));
	for (int i = 0; i < MAX_LIGHTS; i++) {
		if (i >= count) break;
		float a = hash(seed + float(i) * 3.1) * 6.2832;
		float d = sqrt(hash(seed + float(i) * 7.7)) * 0.7;
		vec2 p = vec2(cos(a), sin(a)) * d;
		float size = 0.03 + 0.025 * hash(seed + float(i) * 1.9);
		lights += 1.0 - smoothstep(0.0, size, length(q - p));
	}
	float l = clamp(lights, 0.0, 1.0);
	ALBEDO = mix(COLOR.rgb, mix(COLOR.rgb, vec3(1.0), 0.6), l);
	ALPHA = clamp(COLOR.a * glow + l * COLOR.a * 2.0, 0.0, 1.0);
}
