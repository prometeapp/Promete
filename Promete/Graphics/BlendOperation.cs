namespace Promete.Graphics;

/// <summary>
/// ブレンディングで、係数を掛けたソースとデスティネーションを組み合わせる演算を表します。
/// </summary>
public enum BlendOperation
{
    /// <summary>ソース + デスティネーション。</summary>
    Add = 0,

    /// <summary>ソース - デスティネーション。</summary>
    Subtract = 1,

    /// <summary>デスティネーション - ソース。</summary>
    ReverseSubtract = 2,

    /// <summary>ソースとデスティネーションの小さい方。係数は無視されます。</summary>
    Min = 3,

    /// <summary>ソースとデスティネーションの大きい方。係数は無視されます。</summary>
    Max = 4,
}
