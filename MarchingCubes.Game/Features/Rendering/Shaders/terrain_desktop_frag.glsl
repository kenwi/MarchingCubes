in vec3 fragNormal;
in vec4 fragColor;
in vec3 fragPosition;
out vec4 finalColor;
uniform vec3 sunDirection;
uniform vec3 sunColor;
uniform vec3 ambientColor;
uniform vec3 cameraPosition;
uniform vec3 cameraForward;
uniform vec3 headlampColor;
uniform float headlampRange;
uniform float headlampEnabled;
void main()
{
    vec3 n = normalize(fragNormal);
    float ndl = max(dot(n, normalize(sunDirection)), 0.0);
    vec3 toLight = cameraPosition - fragPosition;
    float dist = length(toLight);
    vec3 light = toLight / max(dist, 0.0001);
    float facing = max(dot(normalize(cameraForward), -light), 0.0);
    float cone = smoothstep(0.62, 0.97, facing);
    float atten = clamp(1.0 - dist / max(headlampRange, 0.001), 0.0, 1.0);
    atten = atten * atten;
    float lamp = max(dot(n, light), 0.0) * (cone * 0.85 + 0.18) * atten * headlampEnabled;
    finalColor = vec4(fragColor.rgb * (ambientColor + sunColor * ndl + headlampColor * lamp), 1.0);
}
