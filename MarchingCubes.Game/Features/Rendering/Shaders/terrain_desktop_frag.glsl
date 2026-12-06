in vec3 fragNormal;
in vec4 fragColor;
in vec2 fragTex;
in vec2 fragTex2;
in vec3 fragPosition;
in vec3 fragWorld;
out vec4 finalColor;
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

vec3 sampleLod(sampler2D tex, vec2 uv)
{
    return textureLod(tex, uv, 0.0).rgb;
}

vec3 plane(sampler2D tex, vec2 uv)
{
    vec2 p = uv * 0.22;
    vec2 base = floor(p - 0.5);
    vec2 f = fract(p - 0.5);
    vec2 s = f * f * (3.0 - 2.0 * f);
    return sampleLod(tex, tileUv(base, f)) * (1.0 - s.x) * (1.0 - s.y)
        + sampleLod(tex, tileUv(base + vec2(1.0, 0.0), f - vec2(1.0, 0.0))) * s.x * (1.0 - s.y)
        + sampleLod(tex, tileUv(base + vec2(0.0, 1.0), f - vec2(0.0, 1.0))) * (1.0 - s.x) * s.y
        + sampleLod(tex, tileUv(base + vec2(1.0, 1.0), f - vec2(1.0, 1.0))) * s.x * s.y;
}

vec3 project(sampler2D tex, vec3 position, vec3 normal)
{
    vec3 w = abs(normal);
    w = w * w * w * w;
    w /= w.x + w.y + w.z;
    vec3 color = vec3(0.0);
    if (w.x > 0.02) color += plane(tex, position.zy) * w.x;
    if (w.y > 0.02) color += plane(tex, position.xz) * w.y;
    if (w.z > 0.02) color += plane(tex, position.xy) * w.z;
    return color;
}

// finds.png is a 3x2 atlas: gold silver coal / clay crystal _
vec2 findTileUv(vec2 local, float findId)
{
    float id = clamp(floor(findId * 4.0 + 0.5), 0.0, 4.0);
    float col = mod(id, 3.0);
    float row = floor(id / 3.0);
    return (vec2(col, row) + local) * vec2(1.0 / 3.0, 0.5);
}

vec3 planeFind(sampler2D tex, vec2 uv, float findId)
{
    vec2 p = uv * 0.22;
    vec2 base = floor(p - 0.5);
    vec2 f = fract(p - 0.5);
    vec2 s = f * f * (3.0 - 2.0 * f);
    return sampleLod(tex, findTileUv(tileUv(base, f), findId)) * (1.0 - s.x) * (1.0 - s.y)
        + sampleLod(tex, findTileUv(tileUv(base + vec2(1.0, 0.0), f - vec2(1.0, 0.0)), findId)) * s.x * (1.0 - s.y)
        + sampleLod(tex, findTileUv(tileUv(base + vec2(0.0, 1.0), f - vec2(0.0, 1.0)), findId)) * (1.0 - s.x) * s.y
        + sampleLod(tex, findTileUv(tileUv(base + vec2(1.0, 1.0), f - vec2(1.0, 1.0)), findId)) * s.x * s.y;
}

vec3 projectFind(sampler2D tex, vec3 position, vec3 normal, float findId)
{
    vec3 w = abs(normal);
    w = w * w * w * w;
    w /= w.x + w.y + w.z;
    vec3 color = vec3(0.0);
    if (w.x > 0.02) color += planeFind(tex, position.zy, findId) * w.x;
    if (w.y > 0.02) color += planeFind(tex, position.xz, findId) * w.y;
    if (w.z > 0.02) color += planeFind(tex, position.xy, findId) * w.z;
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
    if (rockW > 0.001) albedo += project(texture0, fragPosition, n) * rockW;
    if (dirtW > 0.001) albedo += project(texture1, fragPosition, n) * dirtW;
    if (findW > 0.001) albedo += projectFind(texture2, fragPosition, n, findId) * findW;
    if (grassW > 0.001) albedo += project(texture4, fragPosition, n) * grassW;
    float ndl = max(dot(n, normalize(sunDirection)), 0.0);
    vec3 toLight = cameraPosition - fragWorld;
    float dist = length(toLight);
    vec3 light = toLight / max(dist, 0.0001);
    float facing = max(dot(normalize(cameraForward), -light), 0.0);
    float cone = smoothstep(0.62, 0.97, facing);
    float atten = clamp(1.0 - dist / max(headlampRange, 0.001), 0.0, 1.0);
    atten = atten * atten;
    float lamp = max(dot(n, light), 0.0) * (cone * 0.85 + 0.18) * atten * headlampEnabled;
    finalColor = vec4(albedo * (ambientColor + sunColor * ndl + headlampColor * lamp), 1.0);
}
