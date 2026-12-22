namespace Promete.Nodes;

/// <summary>
/// 全ての <see cref="Node" /> を入れ子にできる <see cref="Node" /> です。
/// </summary>
public class Container : TypedContainer<Node>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Container"/> class.
    /// Container の新しいインスタンスを初期化します。
    /// </summary>
    /// <param name="isTrimmable">範囲外に出た子ノードを描画しないかどうか。</param>
    public Container(bool isTrimmable = false)
        : base(isTrimmable) { }
}
