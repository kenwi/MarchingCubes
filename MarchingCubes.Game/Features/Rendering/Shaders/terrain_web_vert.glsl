#version 100
attribute vec3 vertexPosition;
attribute vec3 vertexNormal;
attribute vec2 vertexTexCoord;
attribute vec2 vertexTexCoord2;
attribute vec4 vertexColor;
uniform mat4 mvp;
uniform mat4 matModel;
varying vec3 fragNormal;
varying vec4 fragColor;
varying vec2 fragTex;
varying vec2 fragTex2;
varying vec3 fragPosition;
varying vec3 fragWorld;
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
