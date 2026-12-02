#version 450
layout(location = 0) in vec3 fUvq;

layout(push_constant) uniform PushConstants
{
    mat4 uMvp;
    vec4 uTintColor;
    float uPremultipliedInput; // テクスチャが premultiplied alpha で格納されているか (0 or 1)
};

layout(set = 0, binding = 0) uniform sampler2D uTexture0;

layout(location = 0) out vec4 FragColor;

void main()
{
    // 射影補間: 線形補間された (u * q, v * q, q) を q で割って UV に戻す
    vec4 c = texture(uTexture0, fUvq.xy / fUvq.z);

    // テクスチャとティントを premultiplied alpha にそろえてから掛け、premultiplied alpha で出力する
    if (uPremultipliedInput == 0.0) c.rgb *= c.a;
    FragColor = c * vec4(uTintColor.rgb * uTintColor.a, uTintColor.a);
}
