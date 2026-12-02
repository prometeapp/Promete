#version 330 core
uniform vec4 uTintColor;

out vec4 FragColor;

void main()
{
    // premultiplied alpha で出力する
    FragColor = vec4(uTintColor.rgb * uTintColor.a, uTintColor.a);
}
