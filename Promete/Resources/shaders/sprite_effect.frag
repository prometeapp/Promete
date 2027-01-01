#version 330 core
in vec2 promete_Uv;
in vec4 promete_TintColor;
flat in vec4 promete_UvRect;
flat in vec2 uTexelSize;

uniform sampler2D uTexture0;
uniform bool uPremultipliedInput; // テクスチャが premultiplied alpha で格納されているか

out vec4 promete_FragColor;

vec4 source(vec2 uv)
{
    if (any(lessThan(uv, vec2(0.0))) || any(greaterThan(uv, vec2(1.0))))
        return vec4(0.0);

    vec2 halfTexel = 0.5 / vec2(textureSize(uTexture0, 0));
    vec2 uvMin = min(promete_UvRect.xy, promete_UvRect.zw) + halfTexel;
    vec2 uvMax = max(promete_UvRect.xy, promete_UvRect.zw) - halfTexel;
    vec2 textureUv = clamp(mix(promete_UvRect.xy, promete_UvRect.zw, uv), uvMin, uvMax);

    vec4 c = textureLod(uTexture0, textureUv, 0.0);
    if (uPremultipliedInput && c.a > 0.0) c.rgb /= c.a;
    return c;
}

#line 1
${EFFECT}

void main()
{
    vec4 c = effect(promete_Uv) * promete_TintColor;
    promete_FragColor = vec4(c.rgb * c.a, c.a);
}
