#version 330 core
in vec3 fUvq;

uniform sampler2D uTexture0;
uniform vec4 uTintColor;
uniform bool uPremultipliedInput; // テクスチャが premultiplied alpha で格納されているか

out vec4 FragColor;

void main()
{
    // 射影補間: 線形補間された (u * q, v * q, q) を q で割って UV に戻す
    vec4 c = texture(uTexture0, fUvq.xy / fUvq.z);

    // テクスチャとティントを premultiplied alpha にそろえてから掛け、premultiplied alpha で出力する
    if (!uPremultipliedInput) c.rgb *= c.a;
    FragColor = c * vec4(uTintColor.rgb * uTintColor.a, uTintColor.a);
}
