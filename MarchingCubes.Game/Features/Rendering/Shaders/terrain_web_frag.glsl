precision mediump float;
varying vec3 fragNormal;
varying vec4 fragColor;
uniform vec3 sunDirection;
uniform vec3 sunColor;
uniform vec3 ambientColor;
void main()
{
    vec3 n = normalize(fragNormal);
    float ndl = max(dot(n, normalize(sunDirection)), 0.0);
    gl_FragColor = vec4(fragColor.rgb * (ambientColor + sunColor * ndl), 1.0);
}
