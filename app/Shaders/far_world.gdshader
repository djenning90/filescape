// The surface sky's far globes (AD-107, LSKY-11; PlanetWorld.FarSky.cs): the discovered universe drawn on a 2 km shell round the
// camera, one MultiMesh for every far body, so 1,500 bodies stay one draw. Each body wears its overview look (Core's
// OverviewWorldLook, the same patterns as overview_world.gdshader: 0 plain, 1 bands, 2 spots, 3 caps, 4 swirl) so a world reads
// as the same world from the ground and from the overview.
// Why not overview_world.gdshader: that one is lit by the scene's sun, so a far body a few pixels across shows mostly its night
// side and vanishes against the sky; here a body is self-lit with a soft limb (it reads as a ball at any size), its brightness
// ramps with its drawn size (the app premultiplies it into the colours, so faint bodies stay dimmer than the backdrop's bright
// stars), and it fades in and out by alpha (asynchronous discovery, flights).
// Per instance: COLOR.rgb = base colour × brightness, COLOR.a = fade (0..1); INSTANCE_CUSTOM.rgb = second colour × brightness,
// INSTANCE_CUSTOM.a = (pattern + phase) / 8 as overview_world.gdshader packs it. The pattern lives on the unit sphere's own
// points, so it turns with the instance's decorative spin (the instance basis). The pattern is leaned off that spin axis
// exactly as overview_world.gdshader leans it (the same uniform, default and expression), or bands and caps, drawn about the
// spin axis, would turn without anything visibly moving, and a world would show different band angles in the two views.
// What a change must preserve: the lean identical to overview_world.gdshader's (FarSkyTests checks the text); the per-instance packing above (PlanetWorld.FarSky writes it); depth tested against everything
// composed (all of which is nearer than the shell); no depth write (fading bodies blend, and the shell is behind everything).
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_back, shadows_disabled;

/// The limb's darkening: the rim of a body is this share of its centre's brightness (a ball, not a flat disc).
const float LIMB_SHARE = 0.45;

uniform float pattern_tilt_max = 0.349; // 20°, radians: the most a pattern leans off the spin axis (as overview_world.gdshader)

varying vec3 sphere_point;
varying vec4 look;

void vertex() {
	sphere_point = VERTEX;
	look = INSTANCE_CUSTOM;
}

float hash(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float value_noise(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i + vec3(0, 0, 0)), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void fragment() {
	float code = look.a * 8.0;
	float pattern = floor(code + 0.001);
	float phase = fract(code);
	vec3 p = normalize(sphere_point);
	// The lean: a fraction of the phase's own digits, so it does not follow the pattern's fineness.
	float lean = (fract(phase * 7.31 + 0.17) * 2.0 - 1.0) * pattern_tilt_max;
	float lc = cos(lean), ls = sin(lean);
	p = vec3(p.x, lc * p.y - ls * p.z, ls * p.y + lc * p.z);
	float n = value_noise(p * 3.0 + phase * 17.0);
	float m;
	if (pattern < 0.5) {
		m = smoothstep(0.5, 0.75, n) * 0.55;
	} else if (pattern < 1.5) {
		float f = 5.0 + phase * 6.0;
		m = smoothstep(-0.25, 0.55, sin((p.y + (n - 0.5) * 0.25) * f * 3.14159));
	} else if (pattern < 2.5) {
		m = smoothstep(0.6, 0.68, value_noise(p * (4.0 + phase * 3.0) + 5.0));
	} else if (pattern < 3.5) {
		m = smoothstep(0.62, 0.72, abs(p.y) + (n - 0.5) * 0.2);
	} else {
		float a = atan(p.z, p.x);
		m = smoothstep(-0.3, 0.5, sin(p.y * 7.0 + a * 2.0 + n * 2.5 + phase * 6.283));
	}

	float limb = mix(LIMB_SHARE, 1.0, clamp(dot(NORMAL, VIEW), 0.0, 1.0));
	ALBEDO = mix(COLOR.rgb, look.rgb, m) * limb;
	ALPHA = clamp(COLOR.a, 0.0, 1.0);
}
