// Shared value noise for the procedural board materials. Cheap, smooth enough at board scale,
// and deterministic, so every tile looks the same on every run.

float dc_hash13(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

float dc_noise(vec3 p) {
	vec3 i = floor(p);
	vec3 f = fract(p);
	vec3 u = f * f * (3.0 - 2.0 * f);

	return mix(
		mix(mix(dc_hash13(i + vec3(0, 0, 0)), dc_hash13(i + vec3(1, 0, 0)), u.x),
			mix(dc_hash13(i + vec3(0, 1, 0)), dc_hash13(i + vec3(1, 1, 0)), u.x), u.y),
		mix(mix(dc_hash13(i + vec3(0, 0, 1)), dc_hash13(i + vec3(1, 0, 1)), u.x),
			mix(dc_hash13(i + vec3(0, 1, 1)), dc_hash13(i + vec3(1, 1, 1)), u.x), u.y),
		u.z);
}

// Fractal sum of octaves, roughly in 0..1.
float dc_fbm(vec3 p, int octaves) {
	float sum = 0.0;
	float amplitude = 0.5;
	for (int i = 0; i < octaves; i++) {
		sum += amplitude * dc_noise(p);
		p = p * 2.03 + vec3(17.1, 9.7, 3.3);
		amplitude *= 0.5;
	}
	return sum;
}

// Band-limited fbm: octaves whose wavelength shrinks towards a pixel fade out instead of
// aliasing. `pixel` is the size of one screen pixel in p's units, e.g. length(fwidth(p)).
// Without this the finest octaves flicker whenever the camera moves or shakes.
float dc_fbm_aa(vec3 p, int octaves, float pixel) {
	float sum = 0.0;
	float amplitude = 0.5;
	float frequency = 1.0;
	for (int i = 0; i < octaves; i++) {
		// One noise cell per frequency unit: fade between 4 and 2 pixels per cell.
		float keep = 1.0 - smoothstep(0.25, 0.5, pixel * frequency);
		// A faded octave contributes its average (0.5) so brightness stays put.
		sum += amplitude * mix(0.5, dc_noise(p), keep);
		p = p * 2.03 + vec3(17.1, 9.7, 3.3);
		frequency *= 2.03;
		amplitude *= 0.5;
	}
	return sum;
}
