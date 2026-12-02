#version 330 core
uniform vec4 uTintColor;

out vec4 FragColor;

void main()
{
    FragColor = vec4(uTintColor.rgb * uTintColor.a, uTintColor.a);
}
