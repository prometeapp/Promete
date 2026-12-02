#version 450
layout(location = 0) in vec2 fUv;
layout(location = 1) in vec4 fTintColor;

layout(set = 0, binding = 0) uniform sampler2D uTexture0;

layout(push_constant) uniform PushConstants
{
    layout(offset = 64) float uPremultipliedInput; // テクスチャが premultiplied alpha で格納されているか (0 or 1)
};

layout(location = 0) out vec4 FragColor;

void main()
{
    // テクスチャとティントを premultiplied alpha にそろえてから掛け、premultiplied alpha で出力する
    vec4 c = texture(uTexture0, fUv);
    if (uPremultipliedInput == 0.0) c.rgb *= c.a;
    FragColor = c * vec4(fTintColor.rgb * fTintColor.a, fTintColor.a);
}
