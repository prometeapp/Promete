#version 450
layout(location = 0) in vec2 fUv;

layout(push_constant) uniform PushConstants
{
    mat4 uMvp;
    vec4 uTintColor;
    float uPremultipliedInput; // コンテンツが premultiplied alpha で格納されているか (0 or 1)
};

layout(set = 0, binding = 0) uniform sampler2D uContent; // 子要素のテクスチャ
layout(set = 1, binding = 0) uniform sampler2D uMask;    // マスクテクスチャ

layout(location = 0) out vec4 FragColor;

void main()
{
    vec4 content = texture(uContent, fUv);
    vec4 mask = texture(uMask, fUv);

    // マスクのRGB値の平均（濃淡）でコンテンツのアルファを調整
    float gray = (mask.r + mask.g + mask.b) / 3.0;

    if (uPremultipliedInput == 0.0) content.rgb *= content.a;
    FragColor = content * vec4(uTintColor.rgb * uTintColor.a, uTintColor.a) * gray;
}
