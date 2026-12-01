attribute vec3 vertexPosition;
uniform mat4 mvp;
void main()
{
    gl_Position = mvp * vec4(vertexPosition, 1.0);
    gl_Position.z -= 0.001 * gl_Position.w;
}
