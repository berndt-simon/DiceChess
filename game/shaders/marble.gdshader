shader_type spatial;

// Procedural polished marble: a base stone with cloudy mottling, a few strong veins and a web
// of fine cracks, all from domain-warped noise. Each node gets its own slab of the block.

#include "res://game/shaders/noise.gdshaderinc"

uniform vec3 base_color : source_color = vec3(0.92, 0.91, 0.88);
uniform vec3 cloud_color : source_color = vec3(0.80, 0.80, 0.80);
uniform vec3 vein_color : source_color = vec3(0.35, 0.36, 0.38);
uniform float vein_frequency = 1.4;
uniform float vein_warp = 2.2;
uniform float vein_sharpness = 18.0;
uniform float fine_vein_strength = 0.55;
uniform float halo_strength : hint_range(0.0, 1.0) = 0.3;
uniform float roughness_base : hint_range(0.0, 1.0) = 0.12;
uniform float pattern_scale = 1.0;

varying vec3 v_local;
// Flat: an interpolated constant picks up rounding noise, which the hash would amplify into
// per-pixel pattern jumps (stripes that crawl whenever the camera moves).
varying flat vec3 v_seed;
// Which part of the pattern this piece shows. Per instance, set once from code: a seed taken
// from NODE_POSITION_WORLD would re-roll the pattern whenever the board moves (the table flip).
instance uniform vec3 tile_seed = vec3(0.0);

void vertex() {
	v_local = VERTEX * pattern_scale;
	v_seed = tile_seed;
}

// Strength of a vein network at p: 1 on a vein, falling off to 0. A soft halo around each
// vein stains the stone next to it, as minerals bleed into real marble.
float veins(vec3 p, float frequency, float warp, float sharpness, int octaves, float halo_amount) {
	vec3 w = vec3(dc_fbm(p * 0.6, octaves), dc_fbm(p * 0.6 + vec3(5.2, 1.3, 2.8), octaves), 0.0);
	float field = sin((p.x * 0.8 + p.z * 0.5 + w.x * warp + w.y * warp * 0.6) * frequency * 3.14159);
	// Never thinner than about a pixel: a far, steep field would otherwise alias into moire.
	float width = max(1.0 / sharpness, fwidth(field) * 1.5);
	float core = exp(-abs(field) / width);
	float halo = exp(-abs(field) / (width * 5.5));
	return clamp(core + halo * halo_amount, 0.0, 1.0);
}

void fragment() {
	vec3 p = v_local + vec3(dc_hash13(v_seed) * 31.0, dc_hash13(v_seed + 3.0) * 17.0, dc_hash13(v_seed + 11.0) * 23.0);

	// Soft clouds in the base stone.
	float cloud = dc_fbm(p * 1.4, 5);
	vec3 albedo = mix(base_color, cloud_color, smoothstep(0.30, 0.80, cloud));
	// Faint large-scale tint drift, as between slabs of one quarry.
	albedo *= 0.95 + 0.1 * dc_fbm(p * 0.3 + 9.0, 2);

	// Main veins: few, long and meandering. Then a finer, fainter network rotated against them,
	// with more octaves so it breaks up into cracks.
	float main = veins(p, vein_frequency, vein_warp, vein_sharpness, 3, halo_strength);
	float fine = veins(vec3(p.z, p.y, -p.x) * 1.9 + 7.0, vein_frequency * 1.3, vein_warp * 1.4, vein_sharpness * 1.8, 5, halo_strength * 0.5);
	float vein = max(main, fine * fine_vein_strength);

	// Veins fade in and out along their length instead of running at constant strength.
	vein *= smoothstep(0.2, 0.6, dc_fbm(p * 0.5 + 2.0, 3));
	albedo = mix(albedo, vein_color, vein);

	ALBEDO = albedo;
	ROUGHNESS = roughness_base + vein * 0.08;
	SPECULAR = 0.6;
	CLEARCOAT = 0.6;
	CLEARCOAT_ROUGHNESS = 0.05;
}
