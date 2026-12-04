in vec3 vertexPosition;
in vec3 vertexNormal;
in vec2 vertexTexCoord;
in vec2 vertexTexCoord2;
in vec4 vertexColor;
uniform mat4 mvp;
uniform mat4 matModel;
out vec3 fragNormal;
out vec4 fragColor;
out vec2 fragTex;
out vec2 fragTex2;
out vec3 fragPosition;
out vec3 fragWorld;
void main()
{
    vec3 axisX = (matModel * vec4(1.0, 0.0, 0.0, 0.0)).xyz;
    vec3 axisY = (matModel * vec4(0.0, 1.0, 0.0, 0.0)).xyz;
    vec3 axisZ = (matModel * vec4(0.0, 0.0, 1.0, 0.0)).xyz;
    fragNormal = axisX * vertexNormal.x + axisY * vertexNormal.y + axisZ * vertexNormal.z;
    fragColor = vertexColor;
    fragTex = vertexTexCoord;
    fragTex2 = vertexTexCoord2;
    fragPosition = vertexPosition;
    fragWorld = (matModel * vec4(vertexPosition, 1.0)).xyz;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
