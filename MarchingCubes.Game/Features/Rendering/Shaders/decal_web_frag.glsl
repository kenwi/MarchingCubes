#version 100
precision mediump float;
varying vec3 fragPosition;
uniform vec3 brushCenter;
uniform float brushRadius;
uniform float brushStrength;
uniform float brushFalloff;
uniform float brushShape;
uniform float brushBlend;
uniform float brushRemove;

void main()
{
    float radius = max(brushRadius, 0.001);
    float alpha;
    if (brushShape > 1.5)
    {
        vec3 q = abs(fragPosition - brushCenter);
        if (q.x > radius || q.y > radius || q.z > radius)
            discard;
        alpha = 0.72;
    }
    else if (brushShape > 0.5)
    {
        float dist = distance(fragPosition, brushCenter);
        float outer = radius + max(brushBlend, 0.0);
        if (dist >= outer)
            discard;
        alpha = dist <= radius ? 0.72 : 0.72 * (1.0 - (dist - radius) / max(brushBlend, 0.001));
    }
    else
    {
        float dist = distance(fragPosition, brushCenter);
        if (dist >= radius)
            discard;
        float t = 1.0 - dist / radius;
        float soft = t * t * (3.0 - 2.0 * t);
        float falloff = clamp(brushFalloff, 0.0, 1.0);
        float weight = 1.0 + (soft - 1.0) * falloff;
        float strength = clamp(brushStrength, 0.0, 1.0);
        alpha = weight * (0.4 + 0.6 * strength);
    }

    vec3 color = brushRemove > 0.5 ? vec3(0.95, 0.32, 0.26) : vec3(1.0, 0.84, 0.38);
    gl_FragColor = vec4(color, alpha);
}
