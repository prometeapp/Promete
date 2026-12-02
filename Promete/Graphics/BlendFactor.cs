namespace Promete.Graphics;

/// <summary>
/// ブレンディングで、描画元の色・描画先の色に掛ける係数を表します。
/// </summary>
public enum BlendFactor
{
    /// <summary>0。</summary>
    Zero = 0,

    /// <summary>1。</summary>
    One = 1,

    /// <summary>描画元の色。</summary>
    SrcColor = 2,

    /// <summary>1 - 描画元の色。</summary>
    OneMinusSrcColor = 3,

    /// <summary>描画先の色。</summary>
    DstColor = 4,

    /// <summary>1 - 描画先の色。</summary>
    OneMinusDstColor = 5,

    /// <summary>描画元のアルファ。</summary>
    SrcAlpha = 6,

    /// <summary>1 - 描画元のアルファ。</summary>
    OneMinusSrcAlpha = 7,

    /// <summary>描画先のアルファ。</summary>
    DstAlpha = 8,

    /// <summary>1 - 描画先のアルファ。</summary>
    OneMinusDstAlpha = 9,
}
