#version 100
precision mediump float;
varying vec3 fragNormal;
varying vec4 fragColor;
varying vec2 fragTex;
varying vec2 fragTex2;
varying vec3 fragPosition;
varying vec3 fragWorld;
uniform vec3 sunDirection;
uniform vec3 sunColor;
uniform vec3 ambientColor;
uniform vec3 cameraPosition;
uniform vec3 cameraForward;
uniform vec3 headlampColor;
uniform float headlampRange;
uniform float headlampEnabled;
uniform sampler2D texture0;
uniform sampler2D texture1;
uniform sampler2D texture2;
uniform sampler2D texture3;
uniform sampler2D texture4;

vec2 hash22(vec2 p)
{
    vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.xx + p3.yz) * p3.zy);
}

vec2 tileUv(vec2 cell, vec2 local)
{
    vec2 h = hash22(cell);
    return clamp(0.5 + local * 0.34 + (h - 0.5) * 0.16, 0.04, 0.96);
}

vec3 sampleLod(int mapId, vec2 uv)
{
    if (mapId == 1) return texture2D(texture1, uv).rgb;
    if (mapId == 2) return texture2D(texture2, uv).rgb;
    if (mapId == 3) return texture2D(texture3, uv).rgb;
    if (mapId == 4) return texture2D(texture4, uv).rgb;
    return texture2D(texture0, uv).rgb;
}

vec3 plane(int mapId, vec2 uv)
{
    vec2 p = uv * 0.22;
    vec2 base = floor(p - 0.5);
    vec2 f = fract(p - 0.5);
    vec2 s = f * f * (3.0 - 2.0 * f);
    return sampleLod(mapId, tileUv(base, f)) * (1.0 - s.x) * (1.0 - s.y)
        + sampleLod(mapId, tileUv(base + vec2(1.0, 0.0), f - vec2(1.0, 0.0))) * s.x * (1.0 - s.y)
        + sampleLod(mapId, tileUv(base + vec2(0.0, 1.0), f - vec2(0.0, 1.0))) * (1.0 - s.x) * s.y
        + sampleLod(mapId, tileUv(base + vec2(1.0, 1.0), f - vec2(1.0, 1.0))) * s.x * s.y;
}

vec3 project(int mapId, vec3 position, vec3 normal)
{
    vec3 w = abs(normal);
    w = w * w * w * w;
    w /= w.x + w.y + w.z;
    vec3 color = vec3(0.0);
    if (w.x > 0.02) color += plane(mapId, position.zy) * w.x;
    if (w.y > 0.02) color += plane(mapId, position.xz) * w.y;
    if (w.z > 0.02) color += plane(mapId, position.xy) * w.z;
    return color;
}

vec2 findTileUv(vec2 local, float findId)
{
    float id = clamp(floor(findId * 4.0 + 0.5), 0.0, 4.0);
    float col = mod(id, 3.0);
    float row = floor(id / 3.0);
    return (vec2(col, row) + local) * vec2(1.0 / 3.0, 0.5);
}

vec3 planeFind(vec2 uv, float findId)
{
    vec2 p = uv * 0.22;
    vec2 base = floor(p - 0.5);
    vec2 f = fract(p - 0.5);
    vec2 s = f * f * (3.0 - 2.0 * f);
    return sampleLod(2, findTileUv(tileUv(base, f), findId)) * (1.0 - s.x) * (1.0 - s.y)
        + sampleLod(2, findTileUv(tileUv(base + vec2(1.0, 0.0), f - vec2(1.0, 0.0)), findId)) * s.x * (1.0 - s.y)
        + sampleLod(2, findTileUv(tileUv(base + vec2(0.0, 1.0), f - vec2(0.0, 1.0)), findId)) * (1.0 - s.x) * s.y
        + sampleLod(2, findTileUv(tileUv(base + vec2(1.0, 1.0), f - vec2(1.0, 1.0)), findId)) * s.x * s.y;
}

vec3 projectFind(vec3 position, vec3 normal, float findId)
{
    vec3 w = abs(normal);
    w = w * w * w * w;
    w /= w.x + w.y + w.z;
    vec3 color = vec3(0.0);
    if (w.x > 0.02) color += planeFind(position.zy, findId) * w.x;
    if (w.y > 0.02) color += planeFind(position.xz, findId) * w.y;
    if (w.z > 0.02) color += planeFind(position.xy, findId) * w.z;
    return color;
}

void main()
{
    vec3 n = normalize(fragNormal);
    // rock / dirt / grass weights come from height fallback or painted MaterialField
    float rockW = clamp(fragColor.a, 0.0, 1.0);
    float dirtW = clamp(fragTex.x, 0.0, 1.0);
    float findW = clamp(fragTex.y, 0.0, 1.0);
    float findId = clamp(fragTex2.x, 0.0, 1.0);
    float grassW = clamp(fragTex2.y, 0.0, 1.0);
    float plain = clamp(1.0 - rockW - dirtW - findW - grassW, 0.0, 1.0);
    vec3 albedo = fragColor.rgb * plain;
    if (rockW > 0.001) albedo += project(0, fragPosition, n) * rockW;
    if (dirtW > 0.001) albedo += project(1, fragPosition, n) * dirtW;
    if (findW > 0.001) albedo += projectFind(fragPosition, n, findId) * findW;
    if (grassW > 0.001) albedo += project(4, fragPosition, n) * grassW;
    float ndl = max(dot(n, normalize(sunDirection)), 0.0);
    vec3 toLight = cameraPosition - fragWorld;
    float dist = length(toLight);
    vec3 light = toLight / max(dist, 0.0001);
    float facing = max(dot(normalize(cameraForward), -light), 0.0);
    float cone = smoothstep(0.62, 0.97, facing);
    float atten = clamp(1.0 - dist / max(headlampRange, 0.001), 0.0, 1.0);
    atten = atten * atten;
    float lamp = max(dot(n, light), 0.0) * (cone * 0.85 + 0.18) * atten * headlampEnabled;
    gl_FragColor = vec4(albedo * (ambientColor + sunColor * ndl + headlampColor * lamp), 1.0);
}
