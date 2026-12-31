#version 330 core
layout(location = 0) in vec2 vPos;
layout(location = 1) in vec2 vUv;
layout(location = 2) in vec4 iModel0;
layout(location = 3) in vec4 iModel1;
layout(location = 4) in vec4 iModel2;
layout(location = 5) in vec4 iModel3;
layout(location = 6) in vec4 iTintColor;
layout(location = 7) in vec4 iUvRect; // xy = uvStart, zw = uvEnd

out vec2 promete_Uv;
out vec4 promete_TintColor;
flat out vec4 promete_UvRect;
flat out vec2 uTexelSize;

uniform mat4 uProjection;
uniform sampler2D uTexture0;

const float promete_Padding = float(${PADDING});

void main()
{
    vec2 cellSize = abs(iUvRect.zw - iUvRect.xy) * vec2(textureSize(uTexture0, 0));
    vec2 texelSize = 1.0 / cellSize;
    vec2 expansion = (vPos * 2.0 - 1.0) * promete_Padding * texelSize;

    mat4 model = mat4(iModel0, iModel1, iModel2, iModel3);
    gl_Position = uProjection * model * vec4(vPos + expansion, 0.0, 1.0);
    promete_Uv = vUv + expansion;
    promete_TintColor = iTintColor;
    promete_UvRect = iUvRect;
    uTexelSize = texelSize;
}
