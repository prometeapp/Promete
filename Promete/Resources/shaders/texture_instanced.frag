#version 330 core
in vec2 fUv;
in vec4 fTintColor;

uniform sampler2D uTexture0;
uniform bool uPremultipliedInput; // テクスチャが premultiplied alpha で格納されているか

out vec4 FragColor;

void main()
{
    // テクスチャとティントを premultiplied alpha にそろえてから掛け、premultiplied alpha で出力する
    vec4 c = texture(uTexture0, fUv);
    if (!uPremultipliedInput) c.rgb *= c.a;
    FragColor = c * vec4(fTintColor.rgb * fTintColor.a, fTintColor.a);
}
