#version 450
layout(push_constant) uniform PushConstants
{
    vec4 uTintColor;
};

layout(location = 0) out vec4 FragColor;

void main()
{
    // premultiplied alpha で出力する
    FragColor = vec4(uTintColor.rgb * uTintColor.a, uTintColor.a);
}
