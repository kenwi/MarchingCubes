in vec3 vertexPosition;
uniform mat4 mvp;
out vec3 fragPosition;
void main()
{
    fragPosition = vertexPosition;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
    gl_Position.z -= 0.0008 * gl_Position.w;
}
