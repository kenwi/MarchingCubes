attribute vec3 vertexPosition;
attribute vec3 vertexNormal;
attribute vec4 vertexColor;
uniform mat4 mvp;
varying vec3 fragNormal;
varying vec4 fragColor;
varying vec3 fragPosition;
void main()
{
    fragNormal = vertexNormal;
    fragColor = vertexColor;
    fragPosition = vertexPosition;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
