namespace Promete.Graphics;

/// <summary>
/// ブレンディングで、描画する色 (ソース) と描画先の色 (デスティネーション) に掛ける係数を表します。
/// </summary>
public enum BlendFactor
{
    /// <summary>0。</summary>
    Zero = 0,

    /// <summary>1。</summary>
    One = 1,

    /// <summary>ソースの色。</summary>
    SrcColor = 2,

    /// <summary>1 - ソースの色。</summary>
    OneMinusSrcColor = 3,

    /// <summary>デスティネーションの色。</summary>
    DstColor = 4,

    /// <summary>1 - デスティネーションの色。</summary>
    OneMinusDstColor = 5,

    /// <summary>ソースのアルファ。</summary>
    SrcAlpha = 6,

    /// <summary>1 - ソースのアルファ。</summary>
    OneMinusSrcAlpha = 7,

    /// <summary>デスティネーションのアルファ。</summary>
    DstAlpha = 8,

    /// <summary>1 - デスティネーションのアルファ。</summary>
    OneMinusDstAlpha = 9,
}
