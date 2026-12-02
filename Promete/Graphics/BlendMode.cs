using System.Collections.Generic;

namespace Promete.Graphics;

/// <summary>
/// ノードを描画先に合成するときの、ブレンディングの方法を表します (v2.4~)。
/// </summary>
/// <remarks>
/// <para>
/// 係数は、シェーダーが premultiplied alpha (RGB にアルファを掛け済みの色) を出力する前提で指定します。
/// Promete の標準シェーダーはこの形式で出力します。
/// </para>
/// <para>
/// ストレートアルファを出力するカスタムシェーダー (<see cref="ShaderProgram.PremultipliedOutput"/> が false) で描くときは、
/// <see cref="ToStraightAlpha"/> で変換した係数が使われます。
/// このとき <see cref="Normal"/>・<see cref="Add"/>・<see cref="Subtract"/> は正確に合成されますが、
/// <see cref="Multiply"/>・<see cref="Screen"/> は正しく合成されません。透明なピクセルでも描画先の色が変わるため、
/// これらを使うシェーダーは premultiplied alpha で出力し、<see cref="ShaderProgram.WithPremultipliedOutput"/> を指定してください。
/// </para>
/// <para>
/// 透明な描画先 (FrameBuffer の透明な背景など) に <see cref="Multiply"/>・<see cref="Subtract"/> で描くと、
/// 色が黒になります。固定機能のブレンディングでは表現できない制約です。
/// </para>
/// </remarks>
/// <param name="ColorSrcFactor">ソースの RGB に掛ける係数。</param>
/// <param name="ColorDstFactor">デスティネーションの RGB に掛ける係数。</param>
/// <param name="ColorOperation">RGB の演算。</param>
/// <param name="AlphaSrcFactor">ソースのアルファに掛ける係数。</param>
/// <param name="AlphaDstFactor">デスティネーションのアルファに掛ける係数。</param>
/// <param name="AlphaOperation">アルファの演算。</param>
public sealed record BlendMode(
    BlendFactor ColorSrcFactor,
    BlendFactor ColorDstFactor,
    BlendOperation ColorOperation,
    BlendFactor AlphaSrcFactor,
    BlendFactor AlphaDstFactor,
    BlendOperation AlphaOperation
)
{
    private static readonly Dictionary<BlendMode, BlendMode> StraightCache = [];

    /// <summary>
    /// 通常の合成です。描画する色を、アルファに応じて描画先に重ねます。
    /// </summary>
    public static BlendMode Normal { get; } =
        new(
            BlendFactor.One,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add,
            BlendFactor.One,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add
        );

    /// <summary>
    /// 加算です。描画する色を描画先に足します。光や炎の表現に向いています。
    /// </summary>
    public static BlendMode Add { get; } =
        new(
            BlendFactor.One,
            BlendFactor.One,
            BlendOperation.Add,
            BlendFactor.One,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add
        );

    /// <summary>
    /// 乗算です。描画する色を描画先に掛けます。影の表現に向いています。
    /// </summary>
    public static BlendMode Multiply { get; } =
        new(
            BlendFactor.DstColor,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add,
            BlendFactor.One,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add
        );

    /// <summary>
    /// スクリーンです。描画する色と描画先を反転して掛け合わせ、再び反転します。加算より穏やかに明るくなります。
    /// </summary>
    public static BlendMode Screen { get; } =
        new(
            BlendFactor.One,
            BlendFactor.OneMinusSrcColor,
            BlendOperation.Add,
            BlendFactor.One,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add
        );

    /// <summary>
    /// 減算です。描画先から描画する色を引きます。
    /// </summary>
    public static BlendMode Subtract { get; } =
        new(
            BlendFactor.One,
            BlendFactor.One,
            BlendOperation.ReverseSubtract,
            BlendFactor.One,
            BlendFactor.OneMinusSrcAlpha,
            BlendOperation.Add
        );

    /// <summary>
    /// ストレートアルファを出力するシェーダー向けに変換したブレンディングの方法を取得します。
    /// </summary>
    /// <remarks>
    /// ソースの RGB の係数が <see cref="BlendFactor.One"/> なら <see cref="BlendFactor.SrcAlpha"/> に置き換えます。
    /// premultiplied alpha では RGB にアルファが掛け済みなので、その乗算をブレンディング側で補う形です。
    /// それ以外の係数は変換しません。
    /// </remarks>
    /// <returns>変換後のブレンディングの方法。変換が不要な場合は自身。</returns>
    public BlendMode ToStraightAlpha()
    {
        if (ColorSrcFactor != BlendFactor.One)
            return this;

        // 描画のたびに呼ばれるため、変換結果を使い回して割り当てを避ける
        lock (StraightCache)
        {
            if (!StraightCache.TryGetValue(this, out var straight))
            {
                straight = this with { ColorSrcFactor = BlendFactor.SrcAlpha };
                StraightCache[this] = straight;
            }

            return straight;
        }
    }

    /// <summary>
    /// シェーダーの出力形式に合わせて、実際に使うブレンディングの方法を取得します。
    /// </summary>
    /// <param name="premultipliedOutput">シェーダーが premultiplied alpha を出力するかどうか。</param>
    /// <returns>実際に使うブレンディングの方法。</returns>
    public BlendMode Resolve(bool premultipliedOutput) =>
        premultipliedOutput ? this : ToStraightAlpha();
}
