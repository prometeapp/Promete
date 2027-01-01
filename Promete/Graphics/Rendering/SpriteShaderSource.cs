using System;
using System.Globalization;

namespace Promete.Graphics.Rendering;

/// <summary>
/// スプライト用シェーダーのソースコードを組み立てるヘルパーです。
/// </summary>
internal static class SpriteShaderSource
{
    private const string PaddingPlaceholder = "${PADDING}";
    private const string EffectPlaceholder = "${EFFECT}";

    /// <summary>頂点シェーダーのソースコードを組み立てます。</summary>
    /// <param name="padding">元の絵の上下左右に広げて描くテクセル数。</param>
    /// <returns></returns>
    public static string BuildVertex(int padding) =>
        EmbeddedResource
            .GetResourceAsString("Promete.Resources.shaders.sprite_effect.vert")
            .Replace(
                PaddingPlaceholder,
                padding.ToString(CultureInfo.InvariantCulture),
                StringComparison.Ordinal
            );

    /// <summary>フラグメントシェーダーのソースコードを組み立てます。</summary>
    /// <param name="effectSource"><c>effect</c> 関数を含む GLSL のソースコード。</param>
    /// <returns></returns>
    public static string BuildFragment(string effectSource) =>
        EmbeddedResource
            .GetResourceAsString("Promete.Resources.shaders.sprite_effect.frag")
            .Replace(EffectPlaceholder, effectSource, StringComparison.Ordinal);
}
