attribute vec3 vertexPosition;
attribute vec4 vertexColor;
uniform mat4 mvp;
varying vec4 fragColor;
void main()
{
    fragColor = vertexColor;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
