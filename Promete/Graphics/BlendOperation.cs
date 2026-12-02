namespace Promete.Graphics;

/// <summary>
/// ブレンディングで、係数を掛けたSourceとDestinationを組み合わせる演算を表します。
/// </summary>
public enum BlendOperation
{
    /// <summary>Source + Destination。</summary>
    Add = 0,

    /// <summary>Source - Destination。</summary>
    Subtract = 1,

    /// <summary>Destination - Source。</summary>
    ReverseSubtract = 2,

    /// <summary>SourceとDestinationの小さい方。係数は無視されます。</summary>
    Min = 3,

    /// <summary>SourceとDestinationの大きい方。係数は無視されます。</summary>
    Max = 4,
}
