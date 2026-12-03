in vec3 vertexPosition;
in vec3 vertexNormal;
in vec2 vertexTexCoord;
in vec2 vertexTexCoord2;
in vec4 vertexColor;
uniform mat4 mvp;
out vec3 fragNormal;
out vec4 fragColor;
out vec2 fragTex;
out vec2 fragTex2;
out vec3 fragPosition;
void main()
{
    fragNormal = vertexNormal;
    fragColor = vertexColor;
    fragTex = vertexTexCoord;
    fragTex2 = vertexTexCoord2;
    fragPosition = vertexPosition;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
