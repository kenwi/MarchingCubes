#version 100
precision mediump float;
varying vec3 fragPosition;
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

    float t = 1.0 - dist / radius;
    float soft = t * t * (3.0 - 2.0 * t);
    float falloff = clamp(brushFalloff, 0.0, 1.0);
    float weight = 1.0 + (soft - 1.0) * falloff;
    float strength = clamp(brushStrength, 0.0, 1.0);
    float alpha = weight * (0.4 + 0.6 * strength);
    gl_FragColor = vec4(1.0, 0.84, 0.38, alpha);
}
