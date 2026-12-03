precision mediump float;
varying vec3 fragNormal;
varying vec4 fragColor;
varying vec3 fragPosition;
uniform vec3 sunDirection;
uniform vec3 sunColor;
uniform vec3 ambientColor;
uniform vec3 cameraPosition;
uniform vec3 cameraForward;
uniform vec3 headlampColor;
uniform float headlampRange;
uniform float headlampEnabled;
uniform sampler2D texture0;

vec2 hash22(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.xx + p3.yz) * p3.zy);
}

vec3 rockCell(vec2 cell, vec2 local)
{
    vec2 h = hash22(cell);
    vec2 uv = clamp(0.5 + local * 0.34 + (h - 0.5) * 0.16, 0.04, 0.96);
    return texture2D(texture0, uv).rgb;
}

vec3 rockPlane(vec2 uv)
{
    vec2 p = uv * 0.22;
    vec2 base = floor(p - 0.5);
    vec2 f = fract(p - 0.5);
    vec2 s = f * f * (3.0 - 2.0 * f);
    return rockCell(base, f) * (1.0 - s.x) * (1.0 - s.y)
        + rockCell(base + vec2(1.0, 0.0), f - vec2(1.0, 0.0)) * s.x * (1.0 - s.y)
        + rockCell(base + vec2(0.0, 1.0), f - vec2(0.0, 1.0)) * (1.0 - s.x) * s.y
        + rockCell(base + vec2(1.0, 1.0), f - vec2(1.0, 1.0)) * s.x * s.y;
}

vec3 rockAlbedo(vec3 position, vec3 normal)
{
    vec3 w = abs(normal);
    w = w * w * w * w;
    w /= w.x + w.y + w.z;
    return rockPlane(position.zy) * w.x + rockPlane(position.xz) * w.y + rockPlane(position.xy) * w.z;
}

void main()
{
    vec3 n = normalize(fragNormal);
    vec3 albedo = mix(fragColor.rgb, rockAlbedo(fragPosition, n), fragColor.a);
    float ndl = max(dot(n, normalize(sunDirection)), 0.0);
    vec3 toLight = cameraPosition - fragPosition;
    float dist = length(toLight);
    vec3 light = toLight / max(dist, 0.0001);
    float facing = max(dot(normalize(cameraForward), -light), 0.0);
    float cone = smoothstep(0.62, 0.97, facing);
    float atten = clamp(1.0 - dist / max(headlampRange, 0.001), 0.0, 1.0);
    atten = atten * atten;
    float lamp = max(dot(n, light), 0.0) * (cone * 0.85 + 0.18) * atten * headlampEnabled;
    gl_FragColor = vec4(albedo * (ambientColor + sunColor * ndl + headlampColor * lamp), 1.0);
}
