in vec3 fragNormal;
in vec4 fragColor;
out vec4 finalColor;
uniform vec3 sunDirection;
uniform vec3 sunColor;
uniform vec3 ambientColor;
void main()
{
    vec3 n = normalize(fragNormal);
    float ndl = max(dot(n, normalize(sunDirection)), 0.0);
    finalColor = vec4(fragColor.rgb * (ambientColor + sunColor * ndl), 1.0);
}
