shader_type spatial;

// Procedural hardwood: a plank sawn from a log whose axis runs along local X. Growth rings show
// as long bands on the top face and as arcs on the end grain; fine pores and medullary flecks
// sit on top. Each node samples its own part of the log, seeded from its world position.

#include "res://game/shaders/noise.gdshaderinc"

uniform vec3 early_wood : source_color = vec3(0.80, 0.62, 0.40);
uniform vec3 late_wood : source_color = vec3(0.55, 0.36, 0.20);
uniform vec3 pore_color : source_color = vec3(0.30, 0.18, 0.09);
uniform float ring_frequency = 7.0;
uniform float ring_warp = 0.45;
uniform float pore_strength = 0.25;
uniform float roughness_base : hint_range(0.0, 1.0) = 0.42;
uniform float clearcoat_amount : hint_range(0.0, 1.0) = 0.35;
// Rotates the grain in the XZ plane (radians); tiles of a parquet alternate it.
uniform float grain_angle = 0.0;
// Scale from mesh units to wood units; large frames want smaller values.
uniform float pattern_scale = 1.0;

varying vec3 v_local;
// Flat: an interpolated constant picks up rounding noise, which the hash would amplify into
// per-pixel pattern jumps (stripes that crawl whenever the camera moves).
varying flat vec3 v_seed;
// Which part of the pattern this piece shows. Per instance, set once from code: a seed taken
// from NODE_POSITION_WORLD would re-roll the pattern whenever the board moves (the table flip).
instance uniform vec3 tile_seed = vec3(0.0);
varying vec3 v_normal_local;

void vertex() {
	v_local = VERTEX * pattern_scale;
	v_normal_local = NORMAL;
	v_seed = tile_seed;
}

void fragment() {
	float c = cos(grain_angle);
	float s = sin(grain_angle);
	vec3 p = vec3(c * v_local.x - s * v_local.z, v_local.y, s * v_local.x + c * v_local.z);

	// Where in the log this plank was cut: off-centre, so rings sweep across rather than circle.
	vec3 offset = vec3(dc_hash13(v_seed) * 40.0, 1.8 + dc_hash13(v_seed + 7.0) * 2.5, 0.6 + dc_hash13(v_seed + 13.0) * 1.5);
	vec3 q = p + offset;

	// Size of one screen pixel in wood units: drives how much fine detail can be shown.
	float pixel = max(length(fwidth(q)), 1e-4);

	// Radial distance from the log's axis, wobbled by low-frequency noise so rings meander.
	float warp = dc_fbm_aa(vec3(q.x * 0.35, q.y * 1.5, q.z * 1.5), 4, pixel * 1.5) * ring_warp;
	float radius = length(q.yz) + warp;
	float ring = fract(radius * ring_frequency);
	// Rings closer than a few pixels blend to their average tone instead of shimmering.
	float ring_visible = 1.0 - smoothstep(0.15, 0.4, fwidth(radius * ring_frequency));

	// Asymmetric profile: slow light earlywood, quick dark latewood edge.
	float late = smoothstep(0.45, 0.9, ring) * (1.0 - smoothstep(0.9, 1.0, ring));
	late = mix(0.35, late, ring_visible);
	late = late * 0.75 + 0.25 * dc_fbm_aa(q * vec3(0.6, 6.0, 6.0), 3, pixel * 6.0);

	vec3 albedo = mix(early_wood, late_wood, late);

	// Pores: thin streaks stretched along the grain.
	float pores = dc_noise(q * vec3(1.2, 70.0, 70.0));
	// Pores are tiny: show them only where they span more than a couple of pixels.
	float pore_visible = 1.0 - smoothstep(0.2, 0.45, pixel * 70.0);
	pores = smoothstep(0.72, 0.95, pores) * pore_strength * pore_visible;
	albedo = mix(albedo, pore_color, pores);

	// Broad colour drift between and within boards.
	float drift = dc_fbm_aa(q * vec3(0.15, 0.8, 0.8) + 3.0, 3, pixel * 0.8);
	albedo *= 0.92 + 0.16 * drift;

	ALBEDO = albedo;
	ROUGHNESS = clamp(roughness_base + late * 0.12 + pores * 0.25, 0.0, 1.0);
	CLEARCOAT = clearcoat_amount;
	CLEARCOAT_ROUGHNESS = 0.2;
	SPECULAR = 0.45;
}
