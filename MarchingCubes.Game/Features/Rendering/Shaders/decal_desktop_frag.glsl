in vec3 fragPosition;
out vec4 finalColor;
uniform vec3 brushCenter;
uniform float brushRadius;
uniform float brushStrength;
uniform float brushFalloff;

void main()
{
    float radius = max(brushRadius, 0.001);
    float dist = distance(fragPosition, brushCenter);
    if (dist >= radius)
        discard;

    // Same curve as Brush.Weight: falloff 0 is even, falloff 1 fades to the rim.
    float t = 1.0 - dist / radius;
    float soft = t * t * (3.0 - 2.0 * t);
    float falloff = clamp(brushFalloff, 0.0, 1.0);
    float weight = 1.0 + (soft - 1.0) * falloff;
    float strength = clamp(brushStrength, 0.0, 1.0);
    float alpha = weight * (0.4 + 0.6 * strength);
    finalColor = vec4(1.0, 0.84, 0.38, alpha);
}
