#version 330 core
in vec2 fUv;

uniform sampler2D uContent;  // 子要素のテクスチャ
uniform sampler2D uMask;     // マスクテクスチャ
uniform vec4 uTintColor;
uniform bool uPremultipliedInput; // コンテンツが premultiplied alpha で格納されているか

out vec4 FragColor;

void main()
{
    vec4 content = texture(uContent, fUv);
    vec4 mask = texture(uMask, fUv);

    // マスクのRGB値の平均（濃淡）を計算
    float gray = (mask.r + mask.g + mask.b) / 3.0;

    // コンテンツとティントを premultiplied alpha にそろえて掛け、濃淡でアルファを調整する。
    // premultiplied alpha なので、RGB にも同じ濃淡を掛ける
    if (!uPremultipliedInput) content.rgb *= content.a;
    FragColor = content * vec4(uTintColor.rgb * uTintColor.a, uTintColor.a) * gray;
}
