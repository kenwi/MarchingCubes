attribute vec3 vertexPosition;
attribute vec3 vertexNormal;
attribute vec2 vertexTexCoord;
attribute vec2 vertexTexCoord2;
attribute vec4 vertexColor;
uniform mat4 mvp;
varying vec3 fragNormal;
varying vec4 fragColor;
varying vec2 fragTex;
varying vec2 fragTex2;
varying vec3 fragPosition;
void main()
{
    fragNormal = vertexNormal;
    fragColor = vertexColor;
    fragTex = vertexTexCoord;
    fragTex2 = vertexTexCoord2;
    fragPosition = vertexPosition;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
